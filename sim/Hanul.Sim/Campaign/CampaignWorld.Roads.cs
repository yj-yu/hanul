using Hanul.Sim.Campaign.People;
using Hanul.Sim.Content;
using Hanul.Sim.Core;
using Hanul.Sim.Hashing;
using Hanul.Sim.Serialization;

namespace Hanul.Sim.Campaign;

/// <summary>
/// The folk of the road (길손) and what they make of the ways. Peddlers, caravans, pilgrims, hunters, couriers and
/// refugees set out every day along the wild ways, each kind keeping to the ways that suit it, and the merchants carry
/// goods from the market where they are cheap to the one where they are dear, so the towns' stocks flow along the roads
/// that are actually walked. Their feet wear the ways; a way worn hard for long enough hardens into a highway (큰길) that
/// is quicker, safer and busier still, and a highway nobody walks goes back to the wilds as an old road (옛길).
/// Bandits make camp on busy ways that are still wild and lie in unruly country; they rob the folk who pass (fewer
/// dare the road after), grow bolder as they do, starve and break up when the road gives them nothing, scatter before
/// a column on the march, and bar the hero's road until paid, fought or slipped by. A hero may trade with the folk on
/// the road, hear their news, walk with a caravan as its guard, or give alms. All of it draws from its own random
/// stream.
/// </summary>
public sealed partial class CampaignWorld
{
    /// <summary>Most folk on all the roads at once.</summary>
    public const int MaxPassers = 240;

    /// <summary>Most folk on one way at once.</summary>
    public const int PassersPerWay = 3;

    /// <summary>Wear a caravan's carts add to the way it crossed (others add <see cref="CrossingWear"/>).</summary>
    public const int CaravanWear = 18;

    /// <summary>A way at least this worn, day after day, hardens into a highway.</summary>
    public const int HighwayWorn = 850;

    /// <summary>Days of hard wear a way needs to become a highway.</summary>
    public const int HighwayDays = 40;

    /// <summary>Days a highway may lie below <see cref="WildWorn"/> before the wilds take it back.</summary>
    public const int HighwayFadeDays = 120;

    /// <summary>Per mille of its time a highway takes, on top of its wear.</summary>
    public const int HighwayPace = 850;

    /// <summary>Strongest a bandit camp grows.</summary>
    public const int MaxCamp = 12;

    /// <summary>Days a camp lasts without robbing anyone before it breaks up.</summary>
    public const int CampStarveDays = 30;

    /// <summary>Per cent of its worth a peddler pays for the catch.</summary>
    public const int PeddlerPricePercent = 70;

    /// <summary>Per cent over the market price of the town they left a traveller asks for their goods.</summary>
    public const int RoadMarkupPercent = 125;

    private const ulong RoadSeedSalt = 0x5A1E_7EA7_0FF1_CE11UL;

    private readonly List<Passer> _passers = new();
    private PasserDef[] _passerDefs = Array.Empty<PasserDef>();
    private int _banditKind = -1;
    private int _nextPasserId;
    private DeterministicRandom _roadRandom = new(1);

    /// <summary>Kinds of folk on the road, in content order (travellers name theirs by index).</summary>
    public IReadOnlyList<PasserDef> PasserList => _passerDefs;

    /// <summary>Everyone walking the ways now, in id order.</summary>
    public IReadOnlyList<Passer> Passers => _passers;

    /// <summary>The bandits' kind (their lines and gang names), or null when the content has none.</summary>
    public PasserDef? Bandits => _banditKind >= 0 ? _passerDefs[_banditKind] : null;

    public PasserDef PasserKindOf(Passer passer)
    {
        ArgumentNullException.ThrowIfNull(passer);
        return _passerDefs[passer.Kind];
    }

    /// <summary>The traveller with the id, or null when they have arrived or never were.</summary>
    public Passer? PasserById(int id)
    {
        int lo = 0;
        int hi = _passers.Count - 1;
        while (lo <= hi)
        {
            int mid = (lo + hi) >> 1;
            int found = _passers[mid].Id;
            if (found == id)
            {
                return _passers[mid];
            }

            if (found < id)
            {
                lo = mid + 1;
            }
            else
            {
                hi = mid - 1;
            }
        }

        return null;
    }

    /// <summary>Whether the traveller is on their way now (set out and not yet arrived).</summary>
    public bool OnTheRoad(Passer passer)
    {
        ArgumentNullException.ThrowIfNull(passer);
        return Tick >= passer.Start && Tick < passer.Arrive;
    }

    /// <summary>The first completed midnight step at which the roadside arrival is processed.</summary>
    public static int RoadPostingTick(int arrivalTick) => (arrivalTick / TicksPerDay + 1) * TicksPerDay;

    public static int RoadPostingTick(Passer passer)
    {
        ArgumentNullException.ThrowIfNull(passer);
        return RoadPostingTick(passer.Arrive);
    }

    /// <summary>How far along the way from their start the traveller is, per mille.</summary>
    public int PasserProgress(Passer passer)
    {
        ArgumentNullException.ThrowIfNull(passer);
        if (Tick <= passer.Start)
        {
            return 0;
        }

        if (passer.Kind == _reliefWagonKind && CharacterById(passer.Escort) is { } guard
            && TravelsWith(guard, passer) && RecordedRoadProgress(guard) is int progress)
            return progress;

        return passer.Arrive <= passer.Start ? 1000 : (int)Math.Min(1000L, (long)(Tick - passer.Start) * 1000 / (passer.Arrive - passer.Start));
    }

    private void InitRoads()
    {
        // Passer kind indices are saved. Keep the new, player-ordered kind after existing kinds and packs.
        _passerDefs = _content.Passers.OrderBy(def => def.Id == ReliefWagonKind).ToArray();
        _banditKind = Array.FindIndex(_passerDefs, d => d.Role == "bandit");
        _reliefWagonKind = Array.FindIndex(_passerDefs, d => d.Id == ReliefWagonKind);
        _roadRandom = new DeterministicRandom(_wildSeed ^ RoadSeedSalt);
    }

    // ---------------------------------------------------------------- the day

    /// <summary>At the day's end: folk arrive (robbed on a camp's way, or delivering their goods), new ones set out, camps rise, grow and break up, and hard-worn ways become highways.</summary>
    private void RoadsDaily()
    {
        if (_ways.Count == 0 || _passerDefs.Length == 0)
        {
            return;
        }

        ArrivePassers();
        for (int i = 0; i < _ways.Count; i++)
        {
            Way way = _ways[i];
            way.Passed = way.Passed * 9 / 10;
            Highway(i, way);
            Camp(i, way);
            TollsAndRewards(i, way);
        }

        ExpireBanditClearances();
        ExpireBanditRoadNotices();
        SetOutPassers();
    }

    private void ArrivePassers()
    {
        for (int i = 0; i < _passers.Count; i++)
        {
            Passer passer = _passers[i];
            if (passer.Arrive > Tick)
            {
                continue;
            }

            Way way = _ways[passer.Way];
            PasserDef def = _passerDefs[passer.Kind];
            FrontierReliefCargo? reliefCargo = ReliefCargoOf(passer);
            bool relief = reliefCargo.HasValue;
            bool arrivingWithRelief = false;
            if (relief && CharacterById(passer.Escort) is { IsAlive: true } travelling
                && TravelsWith(travelling, passer) && MayTravel(travelling))
            {
                if (travelling.ArriveTick > Tick || RoadRestUntil(travelling).HasValue
                    || WayfarerOf(travelling.Id) is { Held: true } or { Halted: true })
                {
                    passer.Arrive = Math.Max(Tick + 1, travelling.ArriveTick);
                    continue;
                }

                // Midnight's market runs before TravellersStep. This rider reaches the gate on the same tick as the wagon.
                arrivingWithRelief = true;
            }

            if (def.Role != "hunter" && passer.Goods >= 0 && passer.Units > 0
                && CityAt(passer.From) is { } origin
                && (relief ? origin.Peril >= 2 || CityAt(passer.To) is { Peril: >= 2 } : WartimeTradeBlocked(passer.From, passer.To)))
            {
                // The carts turn back at the gates. Restore the actual consignment to its source.
                origin.Stock[passer.Goods] += passer.Units * 1000L;
                _cityDirty = true;
                PostMarketCargo(passer, 0, reliefCargo);
                _passers.RemoveAt(i--);
                continue;
            }

            way.Traffic += relief || def.Role == "caravan" ? CaravanWear : CrossingWear;
            way.Passed += 10;
            int robberyRoll = -1;
            bool guarded = false;
            bool robbed = false;
            if (way.Camp > 0)
            {
                Character? escort = passer.Escort >= 0 ? CharacterById(passer.Escort) : null;
                guarded = escort is { IsAlive: true } && (TravelsWith(escort, passer) || FinishedGuardingRoad(escort, passer));
                int odds = PasserRobberyOdds(passer, def.Guards, guarded);
                robberyRoll = _roadRandom.NextInt(100);
                robbed = robberyRoll < odds;
            }

            City? market = passer.Goods >= 0 && passer.Units > 0 ? CityAt(passer.To) : null;
            FrontierReliefImpact? impact = null;
            if (robbed)
            {
                way.Loot += passer.Silver + (passer.Units * 2);
                way.LastRobbed = Day;
                way.Camp = Math.Min(MaxCamp, way.Camp + (_roadRandom.NextInt(3) == 0 ? 1 : 0));
            }
            else
            {
                if (!relief)
                {
                    PayToll(way, passer, def);
                }
                MarketFoodStatus before = relief && market is not null ? FoodStatus(market, 0) : default;
                if (market is not null)
                {
                    market.Stock[passer.Goods] += passer.Units * 1000L;
                    _cityDirty = true;
                    RecordCargoSavedByBanditNotice(passer, robberyRoll, def.Guards, guarded);
                }

                int paidEscort = -1;
                if (passer.Escort >= 0 && CharacterById(passer.Escort) is { IsAlive: true } guard
                    && (arrivingWithRelief || WaitingForEscortedPasser(guard, passer)))
                {
                    int pay = relief ? passer.Silver : EscortPay(passer.Silver);
                    guard.Silver += pay;
                    guard.Fame += 1;
                    if (relief && market is not null)
                    {
                        paidEscort = guard.Id;
                        int points = Math.Min(MaxGratitude, GratitudeOf(guard.Id, passer.To) + Math.Min(6, passer.Units));
                        SetGratitude(new Gratitude(guard.Id, passer.To, points, Day));
                        if (IsHero(guard.Id))
                        {
                            if (arrivingWithRelief)
                                _settledReliefAtGate.Add((guard.Id, passer.From, passer.To));
                            else
                                RecordEscortedRelief(guard, passer.From, passer.To);
                        }
                    }
                    _events.Add(new CampaignEvent(Tick, CampaignEventKind.EscortPaid, passer.To, -1, -1, -1, guard.Id,
                        Value: passer.Id, Amount: pay, ReliefCargo: reliefCargo));
                }

                if (relief && market is not null)
                {
                    MarketFoodStatus after = FoodStatus(market, 0);
                    bool restored = !before.HasRoomToFeedReturnees && after.HasRoomToFeedReturnees;
                    int favor = restored ? RecognizeReliefArrival(market, passer, paidEscort, after.Coverage) : 0;
                    if (after.Demand > 0)
                    {
                        impact = new FrontierReliefImpact(before.Coverage, after.Coverage, restored, favor);
                        ReportReliefMarket(passer, paidEscort, after);
                    }
                }
            }

            if (market is not null)
            {
                PostMarketCargo(passer, robbed ? -passer.Units : passer.Units, reliefCargo, impact);
            }
            _passers.RemoveAt(i);
            i--;
        }
    }

    private FrontierReliefCargo? ReliefCargoOf(Passer passer) => passer.Kind == _reliefWagonKind
        ? new FrontierReliefCargo(passer.From, passer.Goods) : null;

    private void PostMarketCargo(Passer passer, int units, FrontierReliefCargo? relief, FrontierReliefImpact? impact = null) =>
        _events.Add(new CampaignEvent(Tick, CampaignEventKind.MarketCargoPosted, passer.To, -1, -1, -1,
            passer.ReliefSponsor, Value: passer.Id, Amount: units, ReliefCargo: relief, ReliefImpact: impact));

    private void SetOutPassers()
    {
        for (int i = 0; i < _ways.Count && _passers.Count < MaxPassers; i++)
        {
            Way way = _ways[i];
            int chance = 20 + (way.Worn / 5) + (way.Paved ? 150 : 0) + (way.Remains > 0 ? 120 : 0);
            if (way.Camp > 0)
            {
                chance /= 3;
            }

            chance = chance * (100 - (way.Toll * 20)) / 100;

            if (_roadRandom.NextInt(1000) >= chance || CountOnWay(i) >= PassersPerWay)
            {
                continue;
            }

            int kind = PickPasser(way);
            if (kind < 0)
            {
                continue;
            }

            bool forward = _roadRandom.NextInt(2) == 0;
            int from = forward ? way.A : way.B;
            int to = way.Other(from);
            PasserDef def = _passerDefs[kind];
            var passer = new Passer(_nextPasserId++, kind, i, from, to)
            {
                Silver = def.Silver,
                Line = _roadRandom.NextInt(Math.Max(1, def.Lines.Count)),
            };
            passer.Start = Tick + 1 + (_roadRandom.NextInt(20) * TicksPerHour);
            passer.Arrive = passer.Start + PasserTravelTicks(way, from, to, def);
            Load(passer, def, way);
            _passers.Add(passer);
        }
    }

    private int PasserTravelTicks(Way way, int from, int to, PasserDef def) =>
        Math.Max(TicksPerHour * 2, (int)((long)TravelTicks(from, to) * WayPace(way) / 1000 * def.Speed / 1000));

    private int CountOnWay(int way)
    {
        int count = 0;
        for (int i = 0; i < _passers.Count; i++)
        {
            if (_passers[i].Way == way)
            {
                count++;
            }
        }

        return count;
    }

    /// <summary>A kind of traveller for the way, by weight among those whose needs it meets; -1 when none.</summary>
    private int PickPasser(Way way)
    {
        int total = 0;
        for (int k = 0; k < _passerDefs.Length; k++)
        {
            total += PasserFits(_passerDefs[k], way) ? _passerDefs[k].Weight : 0;
        }

        if (total == 0)
        {
            return -1;
        }

        int roll = _roadRandom.NextInt(total);
        for (int k = 0; k < _passerDefs.Length; k++)
        {
            int w = PasserFits(_passerDefs[k], way) ? _passerDefs[k].Weight : 0;
            if (roll < w)
            {
                return k;
            }

            roll -= w;
        }

        return -1;
    }

    private bool PasserFits(PasserDef def, Way way)
    {
        if (def.Role is "bandit" or "relief")
        {
            return false;
        }

        foreach (string need in def.Needs)
        {
            bool met = need switch
            {
                "road" => way.Paved || IsTrodden(way) || IsRoad(way.A, way.B),
                "wild" => IsWild(way),
                "war" => way.Remains > 0,
                _ => false,
            };
            if (!met)
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>A merchant takes from the market they leave the goods dearest at the other end; a hunter carries the way's game.</summary>
    private void Load(Passer passer, PasserDef def, Way way)
    {
        if (def.Units <= 0)
        {
            return;
        }

        if (def.Role == "hunter")
        {
            WildDef kind = WildOf(way);
            passer.Goods = CommodityIndexOf(kind.Creatures[0].Commodity);
            passer.Units = passer.Goods >= 0 ? def.Units : 0;
            return;
        }

        if (CityAt(passer.From) is not { } origin || CityAt(passer.To) is not { } dest
            || WartimeTradeBlocked(passer.From, passer.To))
        {
            return;
        }

        int best = -1;
        int bestGain = 0;
        for (int c = 0; c < _commodityDefs.Length; c++)
        {
            if (origin.Stock[c] < def.Units * 2000L)
            {
                continue;
            }

            int gain = PriceOf(dest, c) - PriceOf(origin, c);
            if (gain > bestGain)
            {
                best = c;
                bestGain = gain;
            }
        }

        if (best < 0)
        {
            return;
        }

        passer.Goods = best;
        passer.Units = def.Units;
        origin.Stock[best] -= def.Units * 1000L;
        _cityDirty = true;
    }

    /// <summary>A way worn hard day after day hardens into a highway; a highway left to the grass for long goes back to the wilds.</summary>
    private void Highway(int index, Way way)
    {
        if (!way.Paved)
        {
            way.PaveDays = way.Worn >= HighwayWorn ? way.PaveDays + 1 : Math.Max(0, way.PaveDays - 2);
            if (way.PaveDays >= HighwayDays)
            {
                way.Paved = true;
                way.OldRoad = false;
                way.PaveDays = 0;
                way.Camp = 0;
                way.Loot = 0;
                _events.Add(new CampaignEvent(Tick, CampaignEventKind.HighwayLaid, way.A, -1, -1, -1, Value: index));
            }

            return;
        }

        way.PaveDays = IsWild(way) ? way.PaveDays + 1 : 0;
        if (way.PaveDays >= HighwayFadeDays)
        {
            way.Paved = false;
            way.OldRoad = true;
            way.PaveDays = 0;
            _events.Add(new CampaignEvent(Tick, CampaignEventKind.HighwayLost, way.A, -1, -1, -1, Value: index));
        }
    }

    /// <summary>Bandits make camp on a busy way that is still wild and runs through unruly country; a camp starves without prey and scatters before a column.</summary>
    private void Camp(int index, Way way)
    {
        if (way.Camp > 0)
        {
            if (ArmyOnWay(index))
            {
                way.Camp = 0;
                way.Loot = 0;
                _events.Add(new CampaignEvent(Tick, CampaignEventKind.BanditsGone, way.A, -1, -1, -1, Value: index, Amount: 1));
            }
            else if (Day - Math.Max(way.LastRobbed, 0) > CampStarveDays && _roadRandom.NextInt(4) == 0)
            {
                way.Camp--;
                if (way.Camp == 0)
                {
                    way.Loot = 0;
                    _events.Add(new CampaignEvent(Tick, CampaignEventKind.BanditsGone, way.A, -1, -1, -1, Value: index, Amount: 0));
                }
            }

            return;
        }

        if (_banditKind < 0 || way.Paved || way.Toll > 0 || IsTrodden(way) || way.Passed < 20)
        {
            return;
        }

        int order = Math.Min(RealmOf(way.A).Order, RealmOf(way.B).Order);
        if (order >= 60)
        {
            return;
        }

        int chance = 2 + ((60 - order) / 6) + (way.Passed / 20);
        if (_roadRandom.NextInt(1000) >= chance)
        {
            return;
        }

        _banditClearances.Remove(index);
        _banditRoadNotices.Remove((index, way.A));
        _banditRoadNotices.Remove((index, way.B));
        way.Camp = 3 + _roadRandom.NextInt(3);
        way.Gang = _roadRandom.NextInt(Math.Max(1, _passerDefs[_banditKind].Gangs.Count));
        way.Loot = 0;
        way.LastRobbed = Day;
        _events.Add(new CampaignEvent(Tick, CampaignEventKind.BanditsCamped, way.A, -1, -1, -1, Value: index, Amount: way.Gang));
    }

    private bool ArmyOnWay(int index)
    {
        for (int i = 0; i < _armies.Count; i++)
        {
            Army army = _armies[i];
            if (army.IsAlive && army.EdgeFrom >= 0 && army.EdgeTo >= 0 && WayBetween(army.EdgeFrom, army.EdgeTo) == index)
            {
                return true;
            }
        }

        return false;
    }

    // ---------------------------------------------------------------- the hero meets them

    /// <summary>
    /// Why the hero cannot deal with the traveller so: "self", "passer" (gone or not yet on the road), "far" (not on
    /// the same way), "busy", "offer" (their kind does not do it), "done" (news or alms already had of them), "goods"
    /// (nothing left to sell), "empty" (no catch to sell them), "full" (satchel full), "silver" (cannot pay), "way"
    /// (an escort must walk the same way as the caravan), "food" (no food and no silver for alms),
    /// or "rations_full" (the ration pouch is full); null when they can.
    /// </summary>
    public string? PasserObstacle(Character hero, int passerId, PasserAct act)
    {
        ArgumentNullException.ThrowIfNull(hero);
        if (!hero.IsAlive || !IsHero(hero.Id))
        {
            return "self";
        }

        if (PasserById(passerId) is not { } passer || !OnTheRoad(passer))
        {
            return "passer";
        }

        if (WayOfTraveller(hero) != passer.Way)
        {
            return "far";
        }

        if (IsBusy(hero))
        {
            return "busy";
        }

        if (act == PasserAct.HearBanditWarning)
            return MayTravel(hero) && !IsAsleep(hero) && UnheardPasserWarning(hero, passer).HasValue ? null : "offer";

        PasserDef def = _passerDefs[passer.Kind];
        string offer = act switch
        {
            PasserAct.Buy or PasserAct.Sell or PasserAct.Provisions => "trade",
            PasserAct.News => "news",
            PasserAct.Escort => "escort",
            _ => "alms",
        };
        if (!def.Offers.Contains(offer))
        {
            return "offer";
        }

        if ((passer.Done & (1 << (int)act)) != 0 && act is PasserAct.News or PasserAct.Alms or PasserAct.Escort)
        {
            return "done";
        }

        Wayfarer? wayfarer = WayfarerOf(hero.Id);
        switch (act)
        {
            case PasserAct.Buy:
                if (passer.Goods < 0 || passer.Units <= 0)
                {
                    return "goods";
                }

                if (wayfarer is { Carried: >= Wayfarer.SatchelSize })
                {
                    return "full";
                }

                return hero.Silver < RoadPrice(passer) ? "silver" : null;
            case PasserAct.Provisions:
                if (!PasserHasProvisions(passer))
                {
                    return "goods";
                }

                if (DailyOf(hero.Id) is { Rations: >= MaxRations })
                {
                    return "rations_full";
                }

                return hero.Silver < RoadPrice(passer) ? "silver" : null;
            case PasserAct.Sell:
                return wayfarer is not { Carried: > 0 } ? "empty" : null;
            case PasserAct.Escort:
                return hero.TravelTo != passer.To ? "way" : null;
            case PasserAct.Alms:
                return FoodInSatchel(wayfarer) < 0 && hero.Silver < 2 ? "food" : null;
            default:
                return null;
        }
    }

    /// <summary>A portion of this traveller's actual food shipment can be packed as a ration.</summary>
    public bool PasserHasProvisions(Passer passer) =>
        passer.Units > 0 && passer.Goods >= 0 && passer.Goods < _commodityDefs.Length &&
        _commodityDefs[passer.Goods].Kind == CommodityKind.Food;

    /// <summary>Silver a traveller asks for one unit of their goods.</summary>
    public int RoadPrice(Passer passer)
    {
        ArgumentNullException.ThrowIfNull(passer);
        if (passer.Goods < 0)
        {
            return 0;
        }

        int fen = CityAt(passer.From) is { } city ? PriceOf(city, passer.Goods) : _commodityDefs[passer.Goods].Price;
        return Math.Max(1, ((fen * RoadMarkupPercent / 100) + 99) / 100);
    }

    /// <summary>Silver a peddler pays for the whole satchel: less than a market, and no more than their purse.</summary>
    public int PeddlerOffer(Character hero, Passer passer)
    {
        ArgumentNullException.ThrowIfNull(hero);
        ArgumentNullException.ThrowIfNull(passer);
        if (WayfarerOf(hero.Id) is not { } wayfarer)
        {
            return 0;
        }

        City? city = CityAt(passer.To) ?? CityAt(passer.From);
        long fen = 0;
        for (int c = 0; c < wayfarer.Satchel.Length; c++)
        {
            int price = city is null ? _commodityDefs[c].Price : PriceOf(city, c);
            fen += (long)wayfarer.Satchel[c] * price * PeddlerPricePercent / 100;
        }

        return (int)Math.Min(passer.Silver, fen / 100);
    }

    private static int FoodInSatchel(Wayfarer? wayfarer, IReadOnlyList<CommodityDef> defs)
    {
        if (wayfarer is null)
        {
            return -1;
        }

        for (int c = 0; c < wayfarer.Satchel.Length; c++)
        {
            if (wayfarer.Satchel[c] > 0 && defs[c].Kind == CommodityKind.Food)
            {
                return c;
            }
        }

        return -1;
    }

    private int FoodInSatchel(Wayfarer? wayfarer) => FoodInSatchel(wayfarer, _commodityDefs);

    private void MeetPasser(MeetPasserCommand command)
    {
        if (CharacterById(HeroOf(command.PlayerId)) is not { } hero || PasserObstacle(hero, command.Passer, command.Act) is not null)
        {
            return;
        }

        Passer passer = PasserById(command.Passer)!;
        if (command.Act == PasserAct.HearBanditWarning)
        {
            HearPasserBanditWarning(hero, passer);
            return;
        }

        Way way = _ways[passer.Way];
        Wayfarer wayfarer = WayfarerFor(hero);
        int silver = 0;
        switch (command.Act)
        {
            case PasserAct.Buy:
            case PasserAct.Provisions:
                silver = RoadPrice(passer);
                hero.Silver -= silver;
                passer.Silver += silver;
                passer.Units--;
                if (command.Act == PasserAct.Provisions)
                {
                    Daily(hero).Rations++;
                }
                else
                {
                    Put(wayfarer, _commodityDefs[passer.Goods].Id, 1);
                }
                break;
            case PasserAct.Sell:
                silver = PeddlerOffer(hero, passer);
                City? market = CityAt(passer.To);
                for (int c = 0; c < wayfarer.Satchel.Length; c++)
                {
                    if (market is not null)
                    {
                        market.Stock[c] += wayfarer.Satchel[c] * 1000L;
                    }

                    wayfarer.Satchel[c] = 0;
                }

                _cityDirty |= market is not null;
                passer.Silver -= silver;
                hero.Silver += silver;
                break;
            case PasserAct.News:
                Busy(hero, 1);
                News(hero, passer);
                AddStress(hero, -2);
                break;
            case PasserAct.Escort:
                AttachRoadEscort(hero, passer);
                break;
            case PasserAct.Alms:
                int food = FoodInSatchel(wayfarer);
                if (food >= 0)
                {
                    wayfarer.Satchel[food]--;
                }
                else
                {
                    hero.Silver -= 2;
                    silver = 2;
                }

                hero.Fame += 1;
                AddStress(hero, -4);
                if (_passerDefs[passer.Kind].Role == "pilgrim")
                {
                    AddPiety(hero, 2);
                }

                break;
        }

        passer.Done |= 1 << (int)command.Act;
        way.Passed += 2;
        _events.Add(new CampaignEvent(Tick, CampaignEventKind.PasserMet, LocationOf(hero), -1, -1, -1, hero.Id,
            People: silver, Value: passer.Id, Amount: (int)command.Act,
            ReliefCargo: command.Act == PasserAct.Escort ? ReliefCargoOf(passer) : null));
    }

    /// <summary>Travelers share a road warning and, when they know of one, their market's shortage.</summary>
    private void News(Character hero, Passer passer)
    {
        int camp = -1;
        int spirit = -1;
        int game = -1;
        int highway = -1;
        int bestGame = 0;
        foreach (int end in new[] { passer.From, passer.To })
        {
            int[] ways = _wayOf[end];
            for (int k = 0; k < ways.Length; k++)
            {
                int w = ways[k];
                if (w < 0)
                {
                    continue;
                }

                Way way = _ways[w];
                if (camp < 0 && way.Camp > 0)
                {
                    camp = w;
                }

                if (spirit < 0 && SpiritAbout(w))
                {
                    spirit = w;
                }

                if (way.Game > bestGame && w != passer.Way)
                {
                    game = w;
                    bestGame = way.Game;
                }

                if (highway < 0 && way.Paved)
                {
                    highway = w;
                }
            }
        }

        (PasserNewsKind kind, int about) = camp >= 0 ? (PasserNewsKind.Bandits, camp)
            : spirit >= 0 ? (PasserNewsKind.Spirit, spirit)
            : game >= 0 && bestGame >= 500 ? (PasserNewsKind.Game, game)
            : highway >= 0 ? (PasserNewsKind.Highway, highway)
            : (PasserNewsKind.Nothing, -1);
        int where = LocationOf(hero);
        if (camp >= 0)
        {
            if (ExplorerOf(hero.Id) is { } explorer)
            {
                AddJournal(explorer, JournalKind.BanditReport, where, value: camp);
            }
        }
        if (_passerDefs[passer.Kind].Role is "peddler" or "caravan" or "refugee"
            && MarketFoodAt(passer.From) is { InCrisis: true } food)
        {
            if (camp >= 0)
                Report(kind, about);

            kind = food.BlockedRoads > 0 ? PasserNewsKind.MarketShortageWithClosures : PasserNewsKind.MarketShortage;
            about = passer.From;
            if (ExplorerOf(hero.Id) is { } explorer)
            {
                AddJournal(explorer, JournalKind.MarketShortageReport, about, value: food.Coverage);
            }
        }

        Report(kind, about);

        void Report(PasserNewsKind report, int location) =>
            _events.Add(new CampaignEvent(Tick, CampaignEventKind.PasserNews, where, -1, -1, -1, hero.Id, passer.Id,
                Value: location, Amount: (int)report));
    }

    // A road is bidirectional. An old escort assignment alone does not put the two travellers together.
    private static bool TravelsWith(Character hero, Passer passer) =>
        hero.Region == passer.From && hero.TravelTo == passer.To;

    // ---------------------------------------------------------------- bandits

    /// <summary>Silver the bandits of the way ask for letting the hero by.</summary>
    public int BanditToll(int wayIndex) => wayIndex < 0 || wayIndex >= _ways.Count ? 0 : 5 + (_ways[wayIndex].Camp * 4);

    /// <summary>Per cent odds the hero beats the bandits of the way (or, with <paramref name="sneak"/>, slips by them unseen).</summary>
    public int BanditOdds(Character hero, int wayIndex, bool sneak = false)
    {
        ArgumentNullException.ThrowIfNull(hero);
        if (wayIndex < 0 || wayIndex >= _ways.Count)
        {
            return 0;
        }

        int camp = _ways[wayIndex].Camp;
        if (sneak)
        {
            return BanditSneakOdds(hero, camp, IsNight);
        }

        int guards = 0;
        for (int i = 0; i < _passers.Count; i++)
        {
            if (_passers[i].Escort == hero.Id && _passers[i].Way == wayIndex && OnTheRoad(_passers[i])
                && TravelsWith(hero, _passers[i]))
            {
                guards += _passerDefs[_passers[i].Kind].Guards;
            }
        }

        var companions = new List<Character>();
        int riders = CompanionsOf(hero.Id, companions);
        return Math.Clamp(50 + EffectiveAbility(hero, Ability.Valour) - 50 - (camp * 4) + (guards * 6) + (riders * 8), 5, 95);
    }

    private int BanditSneakOdds(Character hero, int camp, bool atNight) =>
        Math.Clamp(40 + EffectiveAbility(hero, Ability.Wisdom) - 50 - (camp * 3) + (atNight ? 15 : 0), 5, 90);

    /// <summary>When darkness reaches this road and the chance to slip through if the situation stays the same.</summary>
    public (int OpensAt, int Odds)? ForecastBanditDusk(Character hero, int wayIndex)
    {
        if (IsNight || BanditObstacle(hero, wayIndex, BanditAnswer.Sneak) is not null)
        {
            return null;
        }
        int dusk = Tick - Tick % TicksPerDay + NightBegins * TicksPerHour;
        return (dusk, BanditSneakOdds(hero, _ways[wayIndex].Camp, atNight: true));
    }

    /// <summary>Walking time back to the original stop, with time spent waiting at the camp excluded.</summary>
    public int? BanditRetreatTicks(Character hero, int wayIndex) =>
        BanditObstacle(hero, wayIndex, BanditAnswer.TurnBack) is null ? RetreatTicks(hero) : null;

    /// <summary>Walk back from a voluntary stop on land once the hero has finished working.</summary>
    public RoadReturn? QuoteRoadReturn(Character hero)
    {
        int way = WayOfTraveller(hero);
        if (way < 0 || CharacterById(hero.Id) != hero || !IsHero(hero.Id) || RoadHaltStamp(hero) is not { Walked: > 0 } stop
            || IsBusy(hero) || IsAsleep(hero) || IsAfloat(hero) || hero.ArriveTick <= Tick
            || TravelObstacle(hero, hero.Region) is not null)
            return null;

        int back = RetreatTicks(hero);
        return (long)Tick + back <= int.MaxValue ? new RoadReturn(way, stop.Departure, hero.Region, back) : null;
    }

    private void ReturnOnRoad(ReturnOnRoadCommand command)
    {
        if (CharacterById(HeroOf(command.PlayerId)) is { } hero && QuoteRoadReturn(hero) == command.Return)
            ReverseRoadTrip(hero, command.Return.ReturnTicks);
    }

    /// <summary>Time to turn back on a recorded report before reaching the dangerous stretch.</summary>
    public ReportedRoadRetreat? QuoteReportedRoadRetreat(Character hero)
    {
        int way = WayOfTraveller(hero);
        if (way < 0 || !IsHero(hero.Id) || !MayTravel(hero) || IsBusy(hero) || IsAsleep(hero) || IsAfloat(hero)
            || WayfarerOf(hero.Id) is { Held: true } || !_roadDepartures.TryGetValue(hero.Id, out RoadLeg leg)
            || !OnRecordedLeg(hero, leg) || leg.RetreatLeadTicks > 0 || RecordedRoadProgress(hero) is not < 500
            || ExplorerOf(hero.Id) is not { } explorer || !KnownBanditReports(explorer).TryGetValue(way, out int reportDay))
            return null;

        int back = RetreatTicks(hero);
        return (long)Tick + back <= int.MaxValue ? new ReportedRoadRetreat(way, leg.Departure, reportDay, back) : null;
    }

    private void TurnBackOnRoadReport(TurnBackOnRoadReportCommand command)
    {
        if (CharacterById(HeroOf(command.PlayerId)) is not { } hero || QuoteReportedRoadRetreat(hero) is not { } quote
            || quote.Way != command.Way || quote.Departure != command.Departure || quote.ReportDay != command.ReportDay)
            return;

        int home = hero.Region;
        ReverseRoadTrip(hero, quote.ReturnTicks);
        AddJournal(ExplorerFor(hero), JournalKind.BanditReportRetreat, home, site: Tick, value: quote.Way);
        _events.Add(new CampaignEvent(Tick, CampaignEventKind.TurnedBackOnBanditReport, home, -1, -1, -1, hero.Id,
            Value: quote.Way, Amount: quote.ReturnTicks));
    }

    private int RetreatTicks(Character hero)
    {
        if (_roadDepartures.TryGetValue(hero.Id, out RoadLeg leg) && OnRecordedLeg(hero, leg))
            return Math.Max(1, Tick - leg.Departure - leg.HaltedTicks);

        // A save from before road progress was recorded still knows the remaining time from the midpoint.
        return Math.Max(1, hero.ArriveTick - Tick);
    }

    /// <summary>Why the hero cannot face the bandits of the way: a <see cref="WayObstacle"/> (other than "busy" while held), "camp" (none there), "silver" (cannot pay the toll), "held" (sneaking or paying needs them to bar the road first); null when they can.</summary>
    public string? BanditObstacle(Character hero, int wayIndex, BanditAnswer answer)
    {
        ArgumentNullException.ThrowIfNull(hero);
        Wayfarer? wayfarer = WayfarerOf(hero.Id);
        bool held = wayfarer is { Held: true } && WayOfTraveller(hero) == wayIndex;
        if (WayObstacle(hero, wayIndex) is { } why && !(why == "busy" && held))
        {
            return why;
        }

        if (IsReturningOnRoad(hero))
            return "travel";

        if (answer is < BanditAnswer.Pay or > BanditAnswer.TurnBack)
            return "way";

        if (_ways[wayIndex].Camp <= 0)
        {
            return "camp";
        }

        if (answer != BanditAnswer.Fight && !held)
        {
            return "held";
        }

        return answer == BanditAnswer.Pay && hero.Silver < BanditToll(wayIndex) ? "silver" : null;
    }

    /// <summary>The hero reaches the camp halfway over the way: the bandits bar the road.</summary>
    private void BanditsBar(Character hero, Wayfarer wayfarer)
    {
        wayfarer.CampAt = -1;
        int w = WayOfTraveller(hero);
        if (w < 0 || _ways[w].Camp <= 0 || wayfarer.BlessedUntil > Day)
        {
            return;
        }

        wayfarer.Held = true;
        wayfarer.Halted = true;
        RecordBanditEncounter(hero, w);
        _events.Add(new CampaignEvent(Tick, CampaignEventKind.BanditsBarred, LocationOf(hero), -1, -1, -1, hero.Id, Value: w, Amount: _ways[w].Camp));
    }

    private void FaceBandits(FaceBanditsCommand command)
    {
        if (CharacterById(HeroOf(command.PlayerId)) is not { } hero || BanditObstacle(hero, command.Way, command.Answer) is not null)
        {
            return;
        }

        Way way = _ways[command.Way];
        Wayfarer wayfarer = WayfarerFor(hero);
        bool held = wayfarer.Held;
        if (!held)
            RecordBanditEncounter(hero, command.Way);
        wayfarer.Held = false;
        if (held)
        {
            wayfarer.Halted = false;
        }

        switch (command.Answer)
        {
            case BanditAnswer.Pay:
                int toll = BanditToll(command.Way);
                hero.Silver -= toll;
                way.Loot += toll;
                way.LastRobbed = Day;
                _events.Add(new CampaignEvent(Tick, CampaignEventKind.BanditsPaid, LocationOf(hero), -1, -1, -1, hero.Id, Value: command.Way, Amount: toll));
                return;
            case BanditAnswer.Sneak:
                if (_roadRandom.NextInt(100) < BanditOdds(hero, command.Way, sneak: true))
                {
                    _events.Add(new CampaignEvent(Tick, CampaignEventKind.BanditsSlipped, LocationOf(hero), -1, -1, -1, hero.Id, Value: command.Way));
                    return;
                }

                Fight(hero, wayfarer, command.Way, -10);
                return;
            case BanditAnswer.TurnBack:
                TurnBackFromBandits(hero, command.Way);
                return;
            case BanditAnswer.Fight:
                Fight(hero, wayfarer, command.Way, 0);
                return;
        }
    }

    private void TurnBackFromBandits(Character hero, int way)
    {
        int home = hero.Region;
        int away = hero.TravelTo;
        int back = RetreatTicks(hero);
        ReverseRoadTrip(hero, back);
        Explorer explorer = ExplorerFor(hero);
        See(explorer, away, RegionKnowledge.Known);
        AddJournal(explorer, JournalKind.BanditRetreat, home, site: Tick, value: way);
        _events.Add(new CampaignEvent(Tick, CampaignEventKind.TurnedBackFromBandits, home, -1, -1, -1, hero.Id,
            Value: way, Amount: back));
    }

    private void ReverseRoadTrip(Character hero, int back)
    {
        if (WayfarerOf(hero.Id) is { } wayfarer)
        {
            wayfarer.Halted = false;
            wayfarer.CampAt = -1;
        }

        int home = hero.Region;
        int away = hero.TravelTo;
        int lead = Math.Max(1, hero.ArriveTick - Tick);
        bool cliff = IsFollowingCliffDetour(hero);
        ReleaseReliefEscort(hero);
        hero.Region = away;
        hero.TravelTo = home;
        hero.ArriveTick = Tick + back;
        _roadDepartures[hero.Id] = new RoadLeg(away, home, Tick, back, -1, CliffPath: cliff) { RetreatLeadTicks = lead };
    }

    private void Fight(Character hero, Wayfarer wayfarer, int wayIndex, int edge)
    {
        Way way = _ways[wayIndex];
        if (hero.TravelTo >= 0)
        {
            hero.ArriveTick += 2 * TicksPerHour;
        }
        else
        {
            Busy(hero, 4);
        }

        if (_roadRandom.NextInt(100) < BanditOdds(hero, wayIndex) + edge)
        {
            int prize = way.Loot + (way.Camp * 8) + way.Reward;
            if (way.Reward > 0)
                PostBanditClearance(wayIndex, hero.Id);
            way.Reward = 0;
            way.RewardBy = -1;
            hero.Silver += prize;
            hero.Fame += 2 + (way.Camp / 3);
            wayfarer.Camps++;
            way.Camp = 0;
            way.Loot = 0;
            if (DailyOf(hero.Id) is { } tired)
            {
                tired.Fatigue = Math.Min(MaxNeed, tired.Fatigue + 10);
            }

            int here = LocationOf(hero);
            DelayReliefEscort(hero);
            AddJournal(ExplorerFor(hero), JournalKind.BanditCampCleared, here, value: wayIndex);
            _events.Add(new CampaignEvent(Tick, CampaignEventKind.BanditsBroken, here, -1, -1, -1, hero.Id, Value: wayIndex, Amount: prize));
            return;
        }

        int taken = hero.Silver / 3;
        hero.Silver -= taken;
        way.Loot += taken;
        way.LastRobbed = Day;
        Array.Clear(wayfarer.Satchel);
        AddStress(hero, 12);
        if (DailyOf(hero.Id) is { } record)
        {
            record.Fatigue = Math.Min(MaxNeed, record.Fatigue + 20);
        }

        _events.Add(new CampaignEvent(Tick, CampaignEventKind.BanditsBeatHero, LocationOf(hero), -1, -1, -1, hero.Id, Value: wayIndex, Amount: taken));
        ReleaseReliefEscort(hero, defeated: true);
    }

    // ---------------------------------------------------------------- hash, save, load

    private const int ReliefSponsorTag = 0x4E505352; // RSPN

    private void WriteRoadsHash(StateHasher hasher)
    {
        for (int i = 0; i < _ways.Count; i++)
        {
            Way way = _ways[i];
            hasher.Add(way.Camp);
            hasher.Add(way.Gang);
            hasher.Add(way.Loot);
            hasher.Add(way.LastRobbed);
            hasher.Add(way.Passed);
            hasher.Add(way.Paved ? 1 : 0);
            hasher.Add(way.PaveDays);
            hasher.Add(way.OldRoad ? 1 : 0);
            hasher.Add(way.Toll);
            hasher.Add(way.TollBy);
            hasher.Add(way.TollTaken);
            hasher.Add(way.Reward);
            hasher.Add(way.RewardBy);
        }

        for (int i = 0; i < _wayfarers.Count; i++)
        {
            Wayfarer x = _wayfarers[i];
            hasher.Add(x.Held ? 1 : 0);
            hasher.Add(x.CampAt);
            hasher.Add(x.Camps);
        }

        hasher.Add(_passers.Count);
        for (int i = 0; i < _passers.Count; i++)
        {
            Passer p = _passers[i];
            hasher.Add(p.Id);
            hasher.Add(p.Kind);
            hasher.Add(p.Way);
            hasher.Add(p.From);
            hasher.Add(p.To);
            hasher.Add(p.Start);
            hasher.Add(p.Arrive);
            hasher.Add(p.Goods);
            hasher.Add(p.Units);
            hasher.Add(p.Silver);
            hasher.Add(p.Escort);
            hasher.Add(p.Done);
            hasher.Add(p.Line);
            if (p.ReliefSponsor >= 0)
            {
                hasher.Add(ReliefSponsorTag);
                hasher.Add(p.ReliefSponsor);
            }
        }

        hasher.Add(_nextPasserId);
        RandomState state = _roadRandom.State;
        hasher.Add(state.S0);
        hasher.Add(state.S1);
        hasher.Add(state.S2);
        hasher.Add(state.S3);
    }

    private void SaveRoads(SimWriter writer)
    {
        for (int i = 0; i < _ways.Count; i++)
        {
            Way way = _ways[i];
            writer.WriteInt32(way.Camp);
            writer.WriteInt32(way.Gang);
            writer.WriteInt32(way.Loot);
            writer.WriteInt32(way.LastRobbed);
            writer.WriteInt32(way.Passed);
            writer.WriteBool(way.Paved);
            writer.WriteInt32(way.PaveDays);
            writer.WriteBool(way.OldRoad);
            writer.WriteInt32(way.Toll);
            writer.WriteInt32(way.TollBy);
            writer.WriteInt32(way.TollTaken);
            writer.WriteInt32(way.Reward);
            writer.WriteInt32(way.RewardBy);
        }

        writer.WriteInt32(_wayfarers.Count);
        for (int i = 0; i < _wayfarers.Count; i++)
        {
            Wayfarer x = _wayfarers[i];
            writer.WriteBool(x.Held);
            writer.WriteInt32(x.CampAt);
            writer.WriteInt32(x.Camps);
        }

        writer.WriteInt32(_passers.Count);
        for (int i = 0; i < _passers.Count; i++)
        {
            Passer p = _passers[i];
            writer.WriteInt32(p.Id);
            writer.WriteInt32(p.Kind);
            writer.WriteInt32(p.Way);
            writer.WriteInt32(p.From);
            writer.WriteInt32(p.To);
            writer.WriteInt32(p.Start);
            writer.WriteInt32(p.Arrive);
            writer.WriteInt32(p.Goods);
            writer.WriteInt32(p.Units);
            writer.WriteInt32(p.Silver);
            writer.WriteInt32(p.Escort);
            writer.WriteInt32(p.Done);
            writer.WriteInt32(p.Line);
        }

        writer.WriteInt32(_nextPasserId);
        RandomState state = _roadRandom.State;
        writer.WriteUInt64(state.S0);
        writer.WriteUInt64(state.S1);
        writer.WriteUInt64(state.S2);
        writer.WriteUInt64(state.S3);
        Passer[] shipments = _passers.Where(passer => passer.ReliefSponsor >= 0).ToArray();
        if (shipments.Length > 0)
        {
            writer.WriteInt32(ReliefSponsorTag);
            writer.WriteInt32(shipments.Length);
            foreach (Passer shipment in shipments)
            {
                writer.WriteInt32(shipment.Id);
                writer.WriteInt32(shipment.ReliefSponsor);
            }
        }
    }

    private void LoadRoads(SimReader reader)
    {
        for (int i = 0; i < _ways.Count; i++)
        {
            Way way = _ways[i];
            way.Camp = reader.ReadInt32();
            way.Gang = reader.ReadInt32();
            way.Loot = reader.ReadInt32();
            way.LastRobbed = reader.ReadInt32();
            way.Passed = reader.ReadInt32();
            way.Paved = reader.ReadBool();
            way.PaveDays = reader.ReadInt32();
            way.OldRoad = reader.ReadBool();
            way.Toll = reader.ReadInt32();
            way.TollBy = reader.ReadInt32();
            way.TollTaken = reader.ReadInt32();
            way.Reward = reader.ReadInt32();
            way.RewardBy = reader.ReadInt32();
        }

        int people = reader.ReadInt32();
        for (int i = 0; i < people; i++)
        {
            bool held = reader.ReadBool();
            int campAt = reader.ReadInt32();
            int camps = reader.ReadInt32();
            if (i < _wayfarers.Count)
            {
                _wayfarers[i].Held = held;
                _wayfarers[i].CampAt = campAt;
                _wayfarers[i].Camps = camps;
            }
        }

        _passers.Clear();
        int count = reader.ReadInt32();
        for (int i = 0; i < count; i++)
        {
            int id = reader.ReadInt32();
            int kind = reader.ReadInt32();
            int way = reader.ReadInt32();
            int from = reader.ReadInt32();
            int to = reader.ReadInt32();
            _passers.Add(new Passer(id, kind, way, from, to)
            {
                Start = reader.ReadInt32(),
                Arrive = reader.ReadInt32(),
                Goods = reader.ReadInt32(),
                Units = reader.ReadInt32(),
                Silver = reader.ReadInt32(),
                Escort = reader.ReadInt32(),
                Done = reader.ReadInt32(),
                Line = reader.ReadInt32(),
            });
        }

        _nextPasserId = reader.ReadInt32();
        _roadRandom = DeterministicRandom.FromState(new RandomState(reader.ReadUInt64(), reader.ReadUInt64(), reader.ReadUInt64(), reader.ReadUInt64()));
        if (!reader.TryReadTag(ReliefSponsorTag))
        {
            return;
        }

        int sponsors = reader.ReadInt32();
        if (sponsors <= 0 || sponsors > _passers.Count)
        {
            throw new InvalidDataException("Invalid relief sponsor count.");
        }

        for (int i = 0; i < sponsors; i++)
        {
            int id = reader.ReadInt32();
            int sponsor = reader.ReadInt32();
            if (PasserById(id) is not { ReliefSponsor: < 0 } shipment || shipment.Kind != _reliefWagonKind
                || sponsor < 0 || CharacterById(sponsor) is null)
            {
                throw new InvalidDataException("Invalid relief sponsor record.");
            }

            shipment.ReliefSponsor = sponsor;
        }
    }
}
