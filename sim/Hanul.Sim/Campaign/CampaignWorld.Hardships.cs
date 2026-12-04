using Hanul.Sim.Campaign.People;
using Hanul.Sim.Content;
using Hanul.Sim.Core;
using Hanul.Sim.Hashing;
using Hanul.Sim.Numerics;
using Hanul.Sim.Serialization;

namespace Hanul.Sim.Campaign;

/// <summary>
/// Hard times that ripple through the land: a drought in summer, a famine after it, a plague after a flood, unrest and
/// bandits after a famine. While one lasts its region regrows less food (so armies there go hungry and lose heart),
/// gives fewer levies, keeps less order, breeds outlaws and sends its drifters fleeing to the neighbours, where hard
/// times may spread in turn. Relief work by a hero shortens them.
/// </summary>
public sealed partial class CampaignWorld
{
    private const ulong HardshipStream = 0x4841_5244_5348_4950UL;

    private readonly List<Hardship> _hardships = new();
    private HardshipDef[]? _hardshipDefs;

    // Hard times draw from their own stream, so adding them does not shift the draws of the rest of the world.
    private DeterministicRandom? _hardshipRandom;

    private DeterministicRandom HardRandom => _hardshipRandom ??= new DeterministicRandom(Seed ^ HardshipStream);

    /// <summary>Hard times in content order.</summary>
    public IReadOnlyList<HardshipDef> HardshipList => _hardshipDefs ??= _content.Hardships.ToArray();

    /// <summary>Every hard time lasting now, in the order they broke out.</summary>
    public IReadOnlyList<Hardship> Hardships => _hardships;

    /// <summary>The hard times the region suffers now, in the order they broke out.</summary>
    public IEnumerable<Hardship> HardshipsIn(int region) => _hardships.Where(h => h.Region == region);

    /// <summary>Whether the region suffers the hard time (by its index in the hardship list).</summary>
    public bool Suffers(int region, int def)
    {
        for (int i = 0; i < _hardships.Count; i++)
        {
            if (_hardships[i].Region == region && _hardships[i].Def == def)
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>Whether the region suffers the hard time of the id.</summary>
    public bool SuffersHardship(int region, ContentId id)
    {
        for (int i = 0; i < _hardships.Count; i++)
        {
            if (_hardships[i].Region == region && HardshipList[_hardships[i].Def].Id == id)
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>Percent of the usual food regrowth the region keeps through its hard times (the worst one rules).</summary>
    public int HardshipFood(int region) => HardshipRules(region, d => d.Food, worstIsLow: true);

    /// <summary>Percent of the usual recruits the region still gives through its hard times (the worst one rules).</summary>
    public int HardshipRecruits(int region) => HardshipRules(region, d => d.Recruits, worstIsLow: true);

    /// <summary>Percent of the usual prices the region's markets and inns ask through its hard times (the dearest one rules).</summary>
    public int HardshipPrices(int region) => HardshipRules(region, d => d.Prices, worstIsLow: false);

    /// <summary>Morale an army standing in the region loses a day to its hard times (sickness, hunger, dread).</summary>
    public int HardshipMorale(int region)
    {
        int morale = 0;
        for (int i = 0; i < _hardships.Count; i++)
        {
            if (_hardships[i].Region == region)
            {
                morale += HardshipList[_hardships[i].Def].Morale;
            }
        }

        return morale;
    }

    /// <summary>What the region's hard times add to the order it tends toward.</summary>
    public int HardshipOrder(int region)
    {
        int order = 0;
        for (int i = 0; i < _hardships.Count; i++)
        {
            if (_hardships[i].Region == region)
            {
                order += HardshipList[_hardships[i].Def].Order;
            }
        }

        HardMemory? memory = MemoryOf(region);
        if (memory is { } held)
        {
            order += held.Grateful ? GratitudeOrder : GrievanceOrder;
        }

        return order;
    }

    /// <summary>
    /// The percent the region's times set for a number: the worst hard time rules when any makes it worse than usual,
    /// else the best good time (a bumper harvest), else 100.
    /// </summary>
    private int HardshipRules(int region, Func<HardshipDef, int> pick, bool worstIsLow)
    {
        int worst = 100;
        int best = 100;
        for (int i = 0; i < _hardships.Count; i++)
        {
            if (_hardships[i].Region != region)
            {
                continue;
            }

            int value = pick(HardshipList[_hardships[i].Def]);
            if (worstIsLow)
            {
                worst = Math.Min(worst, value);
                best = Math.Max(best, value);
            }
            else
            {
                worst = Math.Max(worst, value);
                best = Math.Min(best, value);
            }
        }

        return Math.Max(0, worst != 100 ? worst : best);
    }

    /// <summary>Starts the hard time in the region for its days (tests call it directly); nothing when it already suffers it.</summary>
    internal void BreakOut(int region, int def)
    {
        if (def < 0 || def >= HardshipList.Count || region < 0 || region >= _regions.Length || _sea[region] || Suffers(region, def))
        {
            return;
        }

        HardshipDef d = HardshipList[def];
        int days = d.MinDays == d.MaxDays ? d.MinDays : HardRandom.NextInt(d.MinDays, d.MaxDays + 1);
        _hardships.Add(new Hardship(def, region, Day, Day + days));
        Note(new LifeNote(Tick, -1, LifeNoteKind.Hardship, def, true, Region: region));
    }

    /// <summary>The first hard time (index into <see cref="Hardships"/>) lasting in the region or a land linked to it; -1 when none.</summary>
    private int NearHardship(int region)
    {
        for (int i = 0; i < _hardships.Count; i++)
        {
            if (_hardships[i].Region == region)
            {
                return i;
            }
        }

        for (int i = 0; i < _hardships.Count; i++)
        {
            if (Array.IndexOf(_links[region], _hardships[i].Region) >= 0)
            {
                return i;
            }
        }

        return -1;
    }

    /// <summary>Days the court's relief takes off every hard time of the region.</summary>
    public const int ReliefDays = 10;

    /// <summary>Order the region gains toward its holder when relief comes.</summary>
    public const int ReliefOrder = 4;

    /// <summary>Part (1 in this many) of the relief silver spent at the town's own market on grain and medicine.</summary>
    public const int ReliefMarketShare = 2;

    /// <summary>Days more relief takes off when the town's market has the grain and medicine for at least half of it.</summary>
    public const int ReliefGranaryDays = 5;

    /// <summary>
    /// Relief buys grain and what the hard times call for (medicine, herbs) at the town's own market with half its
    /// silver, leaving the market a quarter of what it wants; the silver goes to the town's coffer. Returns the 푼 spent.
    /// </summary>
    internal int ReliefFromMarket(int region, int price)
    {
        if (_cityRules is null || region < 0 || region >= _cities.Length || _cities[region] is not City city)
        {
            return 0;
        }

        long budget = (long)price * 100 / ReliefMarketShare;
        long spent = 0;
        // Grain first with half the purse, then the medicine, herbs and salt the hard times call for, then grain again.
        for (int pass = 0; pass < 3 && spent < budget; pass++)
        {
            long limit = pass == 0 ? budget / 2 : budget;
            for (int c = 0; c < CommodityList.Count && spent < limit; c++)
            {
                bool staple = _cityRules.Kind[c] == (int)CommodityKind.Staple;
                if (pass == 1 ? staple || _cityRules.HardWant[c] <= 0 : !staple)
                {
                    continue;
                }

                long spare = Math.Max(0, city.Stock[c] - city.Desired[c] / 4);
                int unit = PriceOf(city, c);
                long take = Math.Min(spare, (limit - spent) * 1000 / unit);
                if (take <= 0)
                {
                    continue;
                }

                city.Stock[c] -= take;
                spent += take * unit / 1000;
            }
        }

        if (spent > 0)
        {
            city.Coffer += spent;
            _cityDirty = true;
        }

        return (int)Math.Min(int.MaxValue, spent);
    }

    /// <summary>Silver relief of the region costs: a base and more for every day its hard times have yet to run; 0 when it is spared.</summary>
    public int ReliefPrice(int region)
    {
        int days = 0;
        for (int i = 0; i < _hardships.Count; i++)
        {
            if (_hardships[i].Region == region && !HardshipList[_hardships[i].Def].Boon)
            {
                days += Math.Max(0, _hardships[i].Until - Day);
            }
        }

        return days == 0 ? 0 : 40 + days * 4;
    }

    /// <summary>Why the court cannot relieve the region now, or null when it can.</summary>
    public string? ReliefObstacle(int faction, int region)
    {
        if (!ValidFaction(faction) || region < 0 || region >= _regions.Length || _regions[region].Owner != faction)
        {
            return "held";
        }

        int price = ReliefPrice(region);
        if (price == 0)
        {
            return "spared";
        }

        return _factions[faction].Silver < price ? "silver" : null;
    }

    private void GiveRelief(ReliefCommand command)
    {
        int f = command.PlayerId;
        if (ReliefObstacle(f, command.Region) is not null)
        {
            return;
        }

        int price = ReliefPrice(command.Region);
        _factions[f].Silver -= price;
        int bought = ReliefFromMarket(command.Region, price);
        if (Relieve(command.Region, ReliefDays + (bought >= price * 100 / ReliefMarketShare / 2 ? ReliefGranaryDays : 0), f)
            && RulerOf(f) is { } ruler)
        {
            WitnessChildhood(ruler, command.Region, ChildhoodExample.Relief);
        }
        RegionRealm realm = _regionRealm[command.Region];
        realm.Order = Math.Min(MaxOrder, realm.Order + ReliefOrder);
        _events.Add(new CampaignEvent(Tick, CampaignEventKind.ReliefGiven, command.Region, -1, -1, f, Amount: price, Value: bought / 100));
    }

    /// <summary>
    /// Shortens hard times in the region. If <paramref name="target"/> is set, only that active hardship is shortened.
    /// <paramref name="by"/> names the court credited when the hard time ends, or -1 for none.
    /// </summary>
    internal bool Relieve(int region, int days, int by = -1, ContentId? target = null)
    {
        bool shortened = false;
        for (int i = 0; i < _hardships.Count; i++)
        {
            Hardship hardship = _hardships[i];
            HardshipDef definition = HardshipList[hardship.Def];
            if (hardship.Region == region && !definition.Boon &&
                (target is null || (hardship.Until > Day && definition.Id == target)))
            {
                shortened |= RelieveHardship(i, days, by);
            }
        }

        return shortened;
    }

    private bool RelieveHardship(int index, int days, int by)
    {
        Hardship hardship = _hardships[index];
        _hardships[index] = hardship with
        {
            Until = Math.Max(Day, hardship.Until - Math.Max(1, days)),
            Relieved = by >= 0 ? by : hardship.Relieved,
        };
        return _hardships[index].Until < hardship.Until;
    }

    /// <summary>Ends what ran its course (and maybe starts what follows), breaks out the new, then lets the hard times bite.</summary>
    private void HardshipsDaily()
    {
        if (HardshipList.Count == 0)
        {
            return;
        }

        ForgetMemories();
        EndHardships();
        BreakOutHardships();
        HardshipsBite();
    }

    private void EndHardships()
    {
        for (int i = 0; i < _hardships.Count; i++)
        {
            Hardship ended = _hardships[i];
            if (ended.Until > Day)
            {
                continue;
            }

            _hardships.RemoveAt(i);
            i--;
            Note(new LifeNote(Tick, -1, LifeNoteKind.Hardship, ended.Def, false, Region: ended.Region));
            Remember(ended);
            ContentId was = HardshipList[ended.Def].Id;
            for (int d = 0; d < HardshipList.Count; d++)
            {
                foreach (HardshipFollow follow in HardshipList[d].Follows)
                {
                    if (follow.Hardship != was || follow.Chance <= 0)
                    {
                        continue;
                    }

                    int risk = ended.Relieved >= 0 && !HardshipList[d].Boon ? DeliveryProfile(ended.Def).FollowRiskPercent : 100;
                    if (HardRandom.NextInt(1000) < follow.Chance * risk / 100)
                    {
                        BreakOut(ended.Region, d);
                    }
                }
            }
        }
    }

    private void BreakOutHardships()
    {
        string? season = CurrentSeason?.Id;
        for (int r = 0; r < _regions.Length; r++)
        {
            if (_sea[r])
            {
                continue;
            }

            bool war = WarIn(r);
            for (int d = 0; d < HardshipList.Count; d++)
            {
                HardshipDef def = HardshipList[d];
                if (Suffers(r, d))
                {
                    continue;
                }

                int chance = (season is not null && def.Seasons.Contains(season) ? def.Chance : 0) + (war ? def.War : 0);
                if (def.Spread > 0)
                {
                    foreach (int link in LinksOf(r))
                    {
                        if (Suffers(link, d))
                        {
                            chance += def.Spread;
                        }
                    }
                }

                if (def.Order < 0 && !def.Boon && MemoryOf(r) is { Grateful: false })
                {
                    chance *= GrievanceUnrest;
                }

                if (chance > 0 && HardRandom.NextInt(1000) < chance)
                {
                    BreakOut(r, d);
                }
            }
        }
    }

    /// <summary>Whether an army raids the region or stands in it at war with its holder.</summary>
    private bool WarIn(int region)
    {
        int owner = _regions[region].Owner;
        for (int i = 0; i < _armies.Count; i++)
        {
            Army army = _armies[i];
            if (army.IsAlive && army.Node == region && (army.Raiding || army.State == ArmyState.InBattle || (owner >= 0 && army.Faction != owner && army.Faction >= 0 && AtWar(army.Faction, owner))))
            {
                return true;
            }
        }

        return false;
    }

    private void HardshipsBite()
    {
        for (int i = 0; i < _hardships.Count; i++)
        {
            Hardship hard = _hardships[i];
            HardshipDef def = HardshipList[hard.Def];
            if (def.Outlaws > 0 && HardRandom.NextInt(1000) < def.Outlaws && !ArmyStandsAt(hard.Region) && OutlawBandsAlive() < Math.Max(1, _regionData.Length / RegionsPerOutlawBand))
            {
                SpawnOutlaws(hard.Region);
            }

            if (def.Flight > 0)
            {
                Flee(hard.Region, hard.Def, def.Flight);
            }

            if (def.Morale != 0)
            {
                Dishearten(hard.Region, def.Morale);
            }

            if (def.Draw > 0)
            {
                DrawIn(hard.Region, def.Draw);
            }

            // The holder's men standing in the region put down what can be put down (an uprising, banditry).
            if (def.Suppress > 0 && HolderArmyAt(hard.Region))
            {
                _hardships[i] = hard with { Until = Math.Max(Day, hard.Until - def.Suppress) };
            }
        }
    }

    /// <summary>Every army standing in the region (outlaws too) loses heart by the amount (gains it when the amount is below zero, a feast in the camp).</summary>
    private void Dishearten(int region, int amount)
    {
        Fix64 loss = Fix64.FromInt(amount);
        Fix64 most = Fix64.FromInt(MaxMorale);
        for (int i = 0; i < _armies.Count; i++)
        {
            Army army = _armies[i];
            if (army.IsAlive && army.Node == region && army.EdgeTo < 0)
            {
                army.Morale = Fix64.Min(most, Fix64.Max(Fix64.Zero, army.Morale - loss));
            }
        }
    }

    /// <summary>Drifters standing in the land regions linked to the region come to it, each with the chance (good times draw folk in).</summary>
    private void DrawIn(int region, int chance)
    {
        IReadOnlyList<int> links = LinksOf(region);
        for (int i = 0; i < _people.Count; i++)
        {
            Character person = _people[i];
            if (person.IsAlive && person.Post == CharacterPost.Drifter && person.Region >= 0 && person.Region != region && person.Army < 0
                && person.TravelTo < 0 && person.HeldBy < 0 && !IsHero(person.Id) && !_sea[person.Region] && Contains(links, person.Region)
                && HardRandom.NextInt(1000) < chance)
            {
                if (MayTravel(person) && !SoulSteers(person) && !IsBusy(person) && MissionOf(person.Id) is null
                    && (person.Spouse < 0 || !IsHero(person.Spouse))
                    && (SoulOf(person.Id) is not { } soul || !InnStaysOrReturns(soul)))
                {
                    person.TravelTo = region;
                    person.ArriveTick = Tick + TravelTicks(person.Region, region);
                }
            }
        }
    }

    private static bool Contains(IReadOnlyList<int> list, int value)
    {
        for (int i = 0; i < list.Count; i++)
        {
            if (list[i] == value)
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>Whether a living, idle or besieging army of the region's holder stands in it.</summary>
    private bool HolderArmyAt(int region)
    {
        int owner = _regions[region].Owner;
        if (owner < 0)
        {
            return false;
        }

        for (int i = 0; i < _armies.Count; i++)
        {
            Army army = _armies[i];
            if (army.IsAlive && army.Faction == owner && !army.Outlaw && army.Node == region && army.EdgeTo < 0)
            {
                return true;
            }
        }

        return false;
    }

    private int OutlawBandsAlive()
    {
        int alive = 0;
        for (int i = 0; i < _armies.Count; i++)
        {
            if (_armies[i].IsAlive && _armies[i].Outlaw)
            {
                alive++;
            }
        }

        return alive;
    }

    /// <summary>Drifters in the stricken region may flee by an open road to a sheltered neighbour.</summary>
    private void Flee(int region, int def, int chance)
    {
        int refuge = -1;
        foreach (int link in LinksOf(region))
        {
            if (!_sea[link] && !Suffers(link, def) && !WarIn(link) && RefugePassageOpen(region, link))
            {
                refuge = link;
                break;
            }
        }

        if (refuge < 0)
        {
            return;
        }

        for (int i = 0; i < _people.Count; i++)
        {
            Character person = _people[i];
            if (person.Post != CharacterPost.Drifter || person.Region != region || person.TravelTo >= 0
                || IsHero(person.Id) || !MayTravel(person) || IsBusy(person) || HardRandom.NextInt(1000) >= chance)
            {
                continue;
            }

            person.TravelTo = refuge;
            person.ArriveTick = Tick + TravelTicks(region, refuge);
            SoulOf(person.Id)?.Remember(new Memory(Day, MemoryKind.DisplacedByHardship, -1, region, def));
        }
    }

    private void HashHardships(StateHasher hasher)
    {
        RandomState state = HardRandom.State;
        hasher.Add(state.S0);
        hasher.Add(state.S1);
        hasher.Add(state.S2);
        hasher.Add(state.S3);
        hasher.Add(_hardships.Count);
        for (int i = 0; i < _hardships.Count; i++)
        {
            hasher.Add(_hardships[i].Def);
            hasher.Add(_hardships[i].Region);
            hasher.Add(_hardships[i].Since);
            hasher.Add(_hardships[i].Until);
            hasher.Add(_hardships[i].Relieved);
        }

        hasher.Add(_memories.Count);
        for (int i = 0; i < _memories.Count; i++)
        {
            hasher.Add(_memories[i].Region);
            hasher.Add(_memories[i].Faction);
            hasher.Add(_memories[i].Def);
            hasher.Add(_memories[i].Grateful);
            hasher.Add(_memories[i].Until);
        }
    }

    private void SaveHardships(SimWriter writer)
    {
        RandomState state = HardRandom.State;
        writer.WriteUInt64(state.S0);
        writer.WriteUInt64(state.S1);
        writer.WriteUInt64(state.S2);
        writer.WriteUInt64(state.S3);
        writer.WriteInt32(_hardships.Count);
        for (int i = 0; i < _hardships.Count; i++)
        {
            writer.WriteInt32(_hardships[i].Def);
            writer.WriteInt32(_hardships[i].Region);
            writer.WriteInt32(_hardships[i].Since);
            writer.WriteInt32(_hardships[i].Until);
            writer.WriteInt32(_hardships[i].Relieved);
        }

        writer.WriteInt32(_memories.Count);
        for (int i = 0; i < _memories.Count; i++)
        {
            writer.WriteInt32(_memories[i].Region);
            writer.WriteInt32(_memories[i].Faction);
            writer.WriteInt32(_memories[i].Def);
            writer.WriteBool(_memories[i].Grateful);
            writer.WriteInt32(_memories[i].Until);
        }
    }

    private void LoadHardships(SimReader reader)
    {
        _hardshipRandom = DeterministicRandom.FromState(new RandomState(reader.ReadUInt64(), reader.ReadUInt64(), reader.ReadUInt64(), reader.ReadUInt64()));
        _hardships.Clear();
        int count = reader.ReadInt32();
        for (int i = 0; i < count; i++)
        {
            _hardships.Add(new Hardship(reader.ReadInt32(), reader.ReadInt32(), reader.ReadInt32(), reader.ReadInt32(), reader.ReadInt32()));
        }

        _memories.Clear();
        count = reader.ReadInt32();
        for (int i = 0; i < count; i++)
        {
            _memories.Add(new HardMemory(reader.ReadInt32(), reader.ReadInt32(), reader.ReadInt32(), reader.ReadBool(), reader.ReadInt32()));
        }
    }
}

/// <summary>A hard time lasting in a region: which (index into the hardship list), where, since which day and until which.</summary>
/// <summary>
/// A hard time lasting in a region: which (index into the hardship list), where, since which day and until which, and
/// the court whose relief reached it (-1 when none did).
/// </summary>
public readonly record struct Hardship(int Def, int Region, int Since, int Until, int Relieved = -1);

/// <summary>
/// How a region remembers a hard time its court lived through with it: grateful for relief given, aggrieved when it was
/// left to suffer; whose court it holds it against (or owes it to), which hard time, and until which day.
/// </summary>
public readonly record struct HardMemory(int Region, int Faction, int Def, bool Grateful, int Until);
