using Hanul.Sim.Content;
using Hanul.Sim.Core;

namespace Hanul.Sim.Campaign.Ai;

/// <summary>
/// The court's stewardship, once a day: answer the affairs before it, set the tax by its order and treasury, pick the
/// next doctrine (leaning toward its culture's crowning one), keep edicts that fit the moment, and spend what silver it
/// can spare on the works that pay best for what they cost.
/// </summary>
public sealed partial class CampaignAi
{
    /// <summary>Silver kept back from works at peace, enough for errands, gifts and a tournament's purse; at war the court keeps twice this for mercenaries and ransoms.</summary>
    public const int BuildReserve = CampaignWorld.TournamentPurse * 2 + 20;

    /// <summary>Works a court starts in one day at most.</summary>
    public const int WorksPerDay = 2;

    private void Realm(CampaignWorld world, List<SimCommand> commands)
    {
        if (world.RegionsHeld(Faction) == 0)
        {
            return;
        }

        FactionRealm realm = world.RealmOfFaction(Faction);
        int silver = world.Factions[Faction].Silver;
        int order = world.AverageOrder(Faction);
        bool war = world.AtWarWithAnyone(Faction);

        Affairs(world, commands, order, silver);
        // A court whose day ends in the red taxes harder unless its land is near revolt.
        int balance = realm.LastIncome - realm.LastUpkeep - realm.LastWages;
        int lowTaxOrder = Steward?.LowTaxOrder ?? 38;
        TaxLevel tax = order < lowTaxOrder ? TaxLevel.Low
            : (silver < 120 && order > 50) || (balance < 0 && order > 45) || (order > 64 && silver < 400) ? TaxLevel.High
            : TaxLevel.Normal;
        if (tax != realm.Tax)
        {
            commands.Add(new TaxCommand { Tick = world.Tick, PlayerId = PlayerId, Sequence = _sequence++, Level = tax });
            if (Steward.HasValue)
                LatestStewardAdvice = new StewardAdvice(StewardAdviceKind.Tax, world.Tick, -1, order, lowTaxOrder, tax);
        }

        if (realm.Researching < 0)
        {
            int pick = PickDoctrine(world, order, silver, war);
            if (pick >= 0)
            {
                commands.Add(new ResearchCommand { Tick = world.Tick, PlayerId = PlayerId, Sequence = _sequence++, Doctrine = world.DoctrineList[pick].Id });
            }
        }

        Edicts(world, commands, order, silver, war);
        silver -= Levy(world, commands, silver, war);
        silver -= Wonders(world, commands, silver, war);
        silver -= Relief(world, commands, silver);
        silver -= Hurry(world, commands, silver);
        Focuses(world, commands, war);
        Works(world, commands, silver, war);
        Legends(world, commands, world.Factions[Faction].Silver);
    }

    private void Affairs(CampaignWorld world, List<SimCommand> commands, int order, int silver)
    {
        IReadOnlyList<PendingAffair> pending = world.PendingAffairs;
        for (int i = 0; i < pending.Count; i++)
        {
            PendingAffair affair = pending[i];
            if (affair.Faction != Faction)
            {
                continue;
            }

            AffairDef def = world.AffairList[affair.Affair];
            int best = 0;
            int bestScore = int.MinValue;
            for (int o = 0; o < def.Options.Count; o++)
            {
                AffairOption option = def.Options[o];
                if (!world.CanAfford(Faction, option) || -option.Effect.Silver > silver / 2 + 20)
                {
                    continue;
                }

                int score = option.Ai * 10 + Worth(world, option.Effect, affair.Region, order, silver);
                if (score > bestScore)
                {
                    best = o;
                    bestScore = score;
                }
            }

            commands.Add(new AnswerAffairCommand { Tick = world.Tick, PlayerId = PlayerId, Sequence = _sequence++, AffairId = affair.Id, Option = best });
        }
    }

    /// <summary>What an answer is worth to the court, in rough silver, its chance of going wrong weighed in.</summary>
    private int Worth(CampaignWorld world, AffairEffect effect, int region, int order, int silver)
    {
        int Plain(AffairEffect e)
        {
            int regionOrder = region >= 0 ? world.RealmOf(region).Order : order;
            int orderWeight = regionOrder < 35 ? 6 : regionOrder < 55 ? 3 : 1;
            int silverWeight = silver < 150 ? 2 : 1;
            int w = e.Silver * silverWeight / 2
                + e.Order * orderWeight
                + e.RealmOrder * world.RegionsHeld(Faction) * (order < 45 ? 4 : 2)
                + e.Development * 40
                + e.Learning / 2
                + e.Recruits / 2
                + e.Food / 4
                + e.Prestige
                - e.Weariness * 3
                - (e.Rebels ? 80 : 0)
                + (e.Building is not null ? 60 : 0);
            for (int k = 0; k < e.Modifiers.Count; k++)
            {
                w += e.Modifiers[k].Value * e.Days / 8;
            }

            return w;
        }

        int worth = Plain(effect);
        return effect.Otherwise is null ? worth : (worth * effect.Chance + Plain(effect.Otherwise) * (100 - effect.Chance)) / 100;
    }

    private int PickDoctrine(CampaignWorld world, int order, int silver, bool war)
    {
        ContentId culture = world.Factions[Faction].Culture;
        IReadOnlyList<DoctrineDef> doctrines = world.DoctrineList;

        // The doctrines on the road to the culture's crown: its own and what they ask for.
        var wanted = new HashSet<ContentId>();
        for (int d = 0; d < doctrines.Count; d++)
        {
            if (doctrines[d].Culture == culture)
            {
                wanted.Add(doctrines[d].Id);
                foreach (ContentId need in doctrines[d].Requires)
                {
                    wanted.Add(need);
                }
            }
        }

        int best = -1;
        int bestScore = int.MinValue;
        for (int d = 0; d < doctrines.Count; d++)
        {
            if (!world.CanResearch(Faction, d))
            {
                continue;
            }

            DoctrineDef def = doctrines[d];
            int score = 100 - def.Cost / 4 + (wanted.Contains(def.Id) ? 40 : 0) + (def.Apex ? 60 : 0);
            score += def.Branch switch
            {
                DoctrineBranch.War => war ? 30 : 0,
                DoctrineBranch.Statecraft => order < 50 ? 30 : 5,
                DoctrineBranch.Economy => silver < 200 ? 30 : 10,
                _ => 10,
            };
            if (score > bestScore)
            {
                best = d;
                bestScore = score;
            }
        }

        return best;
    }

    private void Edicts(CampaignWorld world, List<SimCommand> commands, int order, int silver, bool war)
    {
        FactionRealm realm = world.RealmOfFaction(Faction);
        IReadOnlyList<EdictDef> edicts = world.EdictList;
        for (int i = 0; i < realm.Edicts.Count; i++)
        {
            EdictDef def = edicts[realm.Edicts[i]];
            bool hurtsOrder = OrderOf(def.Effects) < 0 && order < 40;
            if ((silver < 40 && def.Upkeep > 0) || hurtsOrder || (def.Effects.Any(m => m.Stat == RealmStat.Recruits) && !war && OrderOf(def.Effects) < 0))
            {
                commands.Add(new EdictCommand { Tick = world.Tick, PlayerId = PlayerId, Sequence = _sequence++, Edict = def.Id, Enact = false });
                return;
            }
        }

        if (realm.Edicts.Count >= world.EdictSlotsOf(Faction))
        {
            return;
        }

        int best = -1;
        int bestScore = 0;
        for (int e = 0; e < edicts.Count; e++)
        {
            EdictDef def = edicts[e];
            if (!world.CanEnact(Faction, e) || def.Upkeep * 15 > silver)
            {
                continue;
            }

            int orderGain = OrderOf(def.Effects);
            if (orderGain < 0 && order < 50)
            {
                continue;
            }

            int score = orderGain * (order < 45 ? 6 : order < 60 ? 2 : 1) - def.Upkeep * 2;
            foreach (RealmModifier m in def.Effects)
            {
                score += m.Stat switch
                {
                    RealmStat.Income => m.Value / 2,
                    RealmStat.Silver => m.Value * 2,
                    RealmStat.Growth => m.Value * 8,
                    RealmStat.Learning => m.Value * 5,
                    RealmStat.Recruits => war ? m.Value / 3 : 0,
                    RealmStat.Rest => war ? m.Value * 3 : 0,
                    RealmStat.Food => m.Value / 4,
                    RealmStat.Walls => war ? m.Value * 6 : 1,
                    _ => 0,
                };
            }

            if (score > bestScore)
            {
                best = e;
                bestScore = score;
            }
        }

        if (best >= 0)
        {
            commands.Add(new EdictCommand { Tick = world.Tick, PlayerId = PlayerId, Sequence = _sequence++, Edict = edicts[best].Id, Enact = true });
        }
    }

    private static int OrderOf(IReadOnlyList<RealmModifier> effects)
    {
        int sum = 0;
        for (int i = 0; i < effects.Count; i++)
        {
            sum += effects[i].Stat == RealmStat.Order && effects[i].Terrain is null ? effects[i].Value : 0;
        }

        return sum;
    }

    /// <summary>Silver above which a court at peace still fills its army cap rather than let the treasury sit idle.</summary>
    private const int RichCourt = 3000;

    /// <summary>A court with room under its cap raises a new army where the most recruits wait: at once when it has none, at war or when rich when it can spare the silver.</summary>
    private int Levy(CampaignWorld world, List<SimCommand> commands, int silver, bool war)
    {
        int armies = world.FieldArmiesOf(Faction);
        if (armies >= world.ArmyCapOf(Faction) || (!war && armies > 0 && silver < RichCourt))
        {
            return 0;
        }

        int best = -1;
        for (int r = 0; r < world.RegionCount; r++)
        {
            if (world.CanRaiseArmy(Faction, r) && (best < 0 || world.Regions[r].Recruits > world.Regions[best].Recruits))
            {
                best = r;
            }
        }

        if (best < 0)
        {
            return 0;
        }

        int price = world.RaisePrice(Faction, best);
        if (armies > 0 && silver - price < BuildReserve + world.WagesOf(Faction) * 10)
        {
            return 0;
        }

        commands.Add(new RaiseArmyCommand { Tick = world.Tick, PlayerId = PlayerId, Sequence = _sequence++, Region = best });
        return price;
    }

    /// <summary>
    /// At war, every sixth day, the court brings one field army's circle or beasts up to strength: its strongest army
    /// first, a circle before beasts, and only with a reserve left behind for wages and works.
    /// </summary>
    private int Wonders(CampaignWorld world, List<SimCommand> commands, int silver, bool war)
    {
        if (!war || world.Day % 6 != Faction % 6)
        {
            return 0;
        }

        Army? pick = null;
        bool beasts = false;
        IReadOnlyList<Army> armies = world.Armies;
        for (int i = 0; i < armies.Count; i++)
        {
            Army army = armies[i];
            if (army.Faction != Faction || (pick is not null && army.Strength <= pick.Strength))
            {
                continue;
            }

            if (world.WonderObstacleOf(army, beasts: false) is null)
            {
                pick = army;
                beasts = false;
            }
            else if (world.WonderObstacleOf(army, beasts: true) is null)
            {
                pick = army;
                beasts = true;
            }
        }

        if (pick is null)
        {
            return 0;
        }

        int price = world.WonderPrice(pick, beasts);
        if (silver - price < BuildReserve + world.WagesOf(Faction) * 10)
        {
            return 0;
        }

        commands.Add(new HireWondersCommand { Tick = world.Tick, PlayerId = PlayerId, Sequence = _sequence++, ArmyId = pick.Id, Beasts = beasts });
        return price;
    }

    /// <summary>Silver a court keeps back before it opens its granaries to a stricken region.</summary>
    private const int ReliefReserve = 250;

    /// <summary>
    /// A court with silver to spare relieves, at most once a day, the stricken region it holds whose order has fallen
    /// lowest (passing over one it has relieved already unless revolt is near, since that land will be grateful anyway);
    /// one in revolt's reach is relieved even from a thinner purse.
    /// </summary>
    private int Relief(CampaignWorld world, List<SimCommand> commands, int silver)
    {
        int best = -1;
        int lowest = int.MaxValue;
        for (int r = 0; r < world.RegionCount; r++)
        {
            int price = world.ReliefPrice(r);
            if (price == 0 || world.Regions[r].Owner != Faction)
            {
                continue;
            }

            int order = world.RealmOf(r).Order;
            if (world.ReliefReached(Faction, r) && order >= CampaignWorld.RebelOrder + 10)
            {
                // Its grain is already on the way and the land will remember it; spend on the next one.
                continue;
            }

            int baseReserve = order < CampaignWorld.RebelOrder + 10 ? ReliefReserve / 2 : ReliefReserve;
            int reserve = Steward?.ReliefReserve(baseReserve) ?? baseReserve;
            if (silver - price >= reserve && order < lowest)
            {
                best = r;
                lowest = order;
            }
        }

        if (best < 0)
        {
            return 0;
        }

        commands.Add(new ReliefCommand { Tick = world.Tick, PlayerId = PlayerId, Sequence = _sequence++, Region = best });
        if (Steward.HasValue)
            LatestStewardAdvice ??= new StewardAdvice(StewardAdviceKind.Relief, world.Tick, best, lowest, CampaignWorld.RebelOrder + 10);
        return world.ReliefPrice(best);
    }

    /// <summary>A rich court pays to finish one work a day, its great work first and then the work with most days left, keeping a rich court's purse behind.</summary>
    private int Hurry(CampaignWorld world, List<SimCommand> commands, int silver)
    {
        if (silver <= RichCourt)
        {
            return 0;
        }

        int best = -1;
        int bestKey = 0;
        for (int r = 0; r < world.RegionCount; r++)
        {
            if (!world.CanHurry(Faction, r) || world.HurryPrice(r) > silver - RichCourt)
            {
                continue;
            }

            RegionRealm realm = world.RealmOf(r);
            int key = (world.BuildingList[realm.Project].Wonder ? 1000 : 0) + realm.ProjectDays;
            if (key > bestKey)
            {
                best = r;
                bestKey = key;
            }
        }

        if (best < 0)
        {
            return 0;
        }

        int price = world.HurryPrice(best);
        commands.Add(new HurryBuildCommand { Tick = world.Tick, PlayerId = PlayerId, Sequence = _sequence++, Region = best });
        return price;
    }

    /// <summary>Points a new focus must beat the region's present one by before the court turns it.</summary>
    private const int FocusMargin = 25;

    /// <summary>Turns at most two regions a day to the focus that pays best there now: levies on a threatened frontier, walls where order fails, markets in rich towns.</summary>
    private void Focuses(CampaignWorld world, List<SimCommand> commands, bool war)
    {
        IReadOnlyList<FocusDef> focuses = world.FocusList;
        int turned = 0;
        for (int r = 0; r < world.RegionCount && turned < 2; r++)
        {
            if (world.Regions[r].Owner != Faction || world.FocusWait(r) > 0)
            {
                continue;
            }

            int current = world.RealmOf(r).Focus;
            int currentValue = current >= 0 ? EffectsValue(world, r, focuses[current].Effects, war) : 0;
            int best = current;
            int bestValue = currentValue + FocusMargin;
            for (int f = 0; f < focuses.Count; f++)
            {
                if (f == current || world.FocusObstacle(Faction, r, f) is not null)
                {
                    continue;
                }

                int value = EffectsValue(world, r, focuses[f].Effects, war);
                if (value > bestValue)
                {
                    best = f;
                    bestValue = value;
                }
            }

            if (best != current)
            {
                commands.Add(new SetFocusCommand { Tick = world.Tick, PlayerId = PlayerId, Sequence = _sequence++, Region = r, Focus = focuses[best].Id });
                turned++;
            }
        }
    }

    private void Works(CampaignWorld world, List<SimCommand> commands, int silver, bool war)
    {
        int baseReserve = war ? BuildReserve * 2 : BuildReserve;
        int reserve = Math.Max(Steward?.BuildReserve(baseReserve) ?? baseReserve, world.WagesOf(Faction) * 10);
        int budget = silver - reserve;
        IReadOnlyList<BuildingDef> buildings = world.BuildingList;
        var picks = new List<(int Score, int Region, int Building, int Price)>();
        for (int r = 0; r < world.RegionCount; r++)
        {
            if (world.Regions[r].Owner != Faction || world.RealmOf(r).Project >= 0)
            {
                continue;
            }

            int bestScore = 0;
            int best = -1;
            int bestPrice = 0;
            for (int b = 0; b < buildings.Count; b++)
            {
                BuildCheck check = world.CanBuild(Faction, r, b);
                if (check is not (BuildCheck.Ok or BuildCheck.Silver))
                {
                    continue;
                }

                int price = world.BuildPrice(Faction, b);
                if (buildings[b].Wonder)
                {
                    // The great work is the crown of the court: it saves for it before anything else.
                    best = b;
                    bestPrice = price;
                    bestScore = 100000;
                    break;
                }

                int value = WorkValue(world, r, buildings[b], war);
                int score = value * 1000 / Math.Max(20, price);
                if (value > 0 && score > bestScore)
                {
                    bestScore = score;
                    best = b;
                    bestPrice = price;
                }
            }

            if (best >= 0)
            {
                picks.Add((bestScore, r, best, bestPrice));
            }
        }

        picks.Sort((a, b) => a.Score != b.Score ? b.Score.CompareTo(a.Score) : a.Region.CompareTo(b.Region));
        int started = 0;
        for (int i = 0; i < picks.Count && started < WorksPerDay; i++)
        {
            (int score, int region, int building, int price) = picks[i];
            if (price > budget)
            {
                if (score >= 100000)
                {
                    // Save for the great work rather than spend on lesser ones.
                    return;
                }

                continue;
            }

            commands.Add(new BuildCommand { Tick = world.Tick, PlayerId = PlayerId, Sequence = _sequence++, Region = region, Building = buildings[building].Id });
            if (Steward.HasValue)
                LatestStewardAdvice ??= new StewardAdvice(StewardAdviceKind.Work, world.Tick, region, price, reserve);
            budget -= price;
            started++;
        }
    }

    /// <summary>A rough worth, in tenths of silver a day, of what a building would bring to one region.</summary>
    private int WorkValue(CampaignWorld world, int region, BuildingDef def, bool war)
    {
        int value = -def.Upkeep * 10;
        if (def.Upgrades is { } from)
        {
            // An upgrade replaces what stood; only what it adds counts.
            value -= WorkValue(world, region, world.BuildingList[world.BuildingIndexOf(from)], war) + world.BuildingList[world.BuildingIndexOf(from)].Upkeep * 10;
        }

        return value + EffectsValue(world, region, def.Effects, war);
    }

    /// <summary>What a set of region modifiers is worth to the court here, in rough silver-a-day-times-ten.</summary>
    private int EffectsValue(CampaignWorld world, int region, IReadOnlyList<RealmModifier> effects, bool war)
    {
        Region data = world.RegionData(region);
        RegionRealm realm = world.RealmOf(region);
        bool seat = world.IsSeat(region);
        int baseIncome = data.Food / 10 + realm.Development;
        bool frontier = false;
        foreach (int next in world.LinksOf(region))
        {
            int owner = world.Regions[next].Owner;
            frontier |= owner >= 0 && owner != Faction && world.Hostile(owner, Faction);
        }

        int value = 0;
        foreach (RealmModifier m in effects)
        {
            if ((m.Terrain is { } t && t != data.Terrain) || (m.Seat && !seat))
            {
                continue;
            }

            value += m.Stat switch
            {
                RealmStat.Income => m.Value * baseIncome / 10,
                RealmStat.Silver => m.Value * 10,
                RealmStat.Order => m.Value * (realm.Order < 40 ? 8 : realm.Order < 60 ? 4 : 1),
                RealmStat.Growth => m.Value * (realm.Development < CampaignWorld.MaxDevelopment ? 15 : 0),
                RealmStat.Learning => m.Value * 12,
                RealmStat.Recruits => m.Value * world.RecruitsPerDay(region) * (war ? 3 : 1) / 20,
                RealmStat.Food => m.Value * data.Food / 200,
                RealmStat.Walls => m.Value * (frontier ? 25 : seat ? 10 : 3),
                RealmStat.Rest => m.Value * (war ? 6 : 1),
                RealmStat.BuildCost => m.Value * 3,
                RealmStat.Slots => m.Value * 20,
                RealmStat.Authority => m.Value * 16,
                RealmStat.Council => m.Value,
                RealmStat.Reform => m.Value / 5,
                RealmStat.ForeignOrder => m.Value * world.ForeignShare(Faction) / 12,
                RealmStat.Sprawl => m.Value * (world.RegionsHeld(Faction) >= world.SprawlFreeOf(Faction) ? 12 : 2),
                RealmStat.Conversion => m.Value * (world.ConversionTargetOf(Faction) >= 0 ? 4 : 0),
                RealmStat.Piety => m.Value * 8,
                RealmStat.Tolerance => m.Value * world.OtherFaithShare(Faction) / 20,
                _ => 0,
            };
        }

        return value;
    }
}
