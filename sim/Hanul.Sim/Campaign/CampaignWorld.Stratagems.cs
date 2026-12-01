using Hanul.Sim.Campaign.People;
using Hanul.Sim.Content;
using Hanul.Sim.Core;
using Hanul.Sim.Hashing;
using Hanul.Sim.Numerics;
using Hanul.Sim.Serialization;

namespace Hanul.Sim.Campaign;

/// <summary>A covert plot (암계) under way: who, against what, and since when; it ripens after its stratagem's days.</summary>
public sealed class Plot
{
    public Plot(int id, WileKind kind, int owner, int target, int other, int region, int startDay, int days, int payer)
    {
        Id = id;
        Kind = kind;
        Owner = owner;
        Target = target;
        Other = other;
        Region = region;
        StartDay = startDay;
        Days = days;
        Payer = payer;
    }

    public int Id { get; }

    public WileKind Kind { get; }

    /// <summary>The plotter.</summary>
    public int Owner { get; }

    /// <summary>A person (discord, defection), an army (sabotage, false orders) or a region (ambush).</summary>
    public int Target { get; }

    /// <summary>Kept for the screens: the court the target served when the plot began, or -1.</summary>
    public int Other { get; }

    /// <summary>Where the plot was hatched.</summary>
    public int Region { get; }

    public int StartDay { get; }

    public int Days { get; }

    /// <summary>The court whose treasury paid, or -1 when the plotter paid from their own purse.</summary>
    public int Payer { get; }

    public int ReadyDay => StartDay + Days;
}

/// <summary>Soldiers a court has hidden along the roads of a region; the next battle there against its foes opens with a surprise.</summary>
public sealed record Ambush(int Faction, int Owner, int Region, int Until);

/// <summary>An army deceived by false orders: it stands and takes no new orders until the given day.</summary>
public sealed record Daze(int Army, int Until, int By);

/// <summary>
/// 계책: the cunning of a person (계책력) and what they do with it. Rumour ploys plant talk that runs through the towns
/// and works where it is told (slander, a name spread, a war stirred, unrest sown); covert plots (암계) ripen over
/// days and then work or fail on a roll of cunning against the target's wits: discord between a general and their
/// lord, a defector won over, an army's supplies fired, false orders that halt an army, an ambush that turns the next
/// battle in a region. Battles feel it too: an ambush and the sharper general both lift an army's spirit. Everything
/// here draws from its own random stream so the rest of the world's sequence is left alone.
/// </summary>
public sealed partial class CampaignWorld
{
    /// <summary>Plots one person can run at once.</summary>
    public const int MaxPlotsPerPerson = 2;

    /// <summary>Days between two rumour ploys by the same person.</summary>
    public const int PloyCooldownDays = 10;

    /// <summary>Days soldiers stay hidden for an ambush.</summary>
    public const int AmbushDays = 20;

    /// <summary>Morale an ambush gives the army that springs it.</summary>
    public const int AmbushSpirit = 3;

    /// <summary>Morale an ambush takes from the army caught in it.</summary>
    public const int AmbushShock = 4;

    /// <summary>Regions from the plotter within which an enemy army can be reached by sabotage or false orders.</summary>
    public const int PlotReach = 3;

    /// <summary>Cunning a person gains from plots that work, at most.</summary>
    public const int MaxWiles = 20;

    /// <summary>Fame a rumour can take from (or give) its subject at most.</summary>
    public const int MaxPloyFame = 6;

    /// <summary>Most a provocation can sour one court against another.</summary>
    public const int MaxProvocation = 20;

    /// <summary>Most order a tale of hard times can take from a court's towns, all told.</summary>
    public const int MaxUnrest = 12;

    /// <summary>Cunning from which a person smells a planted rumour.</summary>
    public const int SeeThroughCunning = 55;

    private const ulong PlotSeedSalt = 0x7A1E_5B0D_C0C0_A5E5UL;

    private readonly List<Plot> _plots = new();
    private readonly List<Ambush> _ambushes = new();
    private readonly List<Daze> _dazes = new();
    private readonly SortedDictionary<int, int> _wiles = new();
    private readonly SortedDictionary<int, int> _lastPloy = new();
    private DeterministicRandom _plotRandom = new(PlotSeedSalt);
    private StratagemDef?[]? _stratagemByKind;
    private RumourTwistDef[]? _twists;
    private int _nextPlotId;

    /// <summary>Plots under way, oldest first.</summary>
    public IReadOnlyList<Plot> Plots => _plots;

    /// <summary>Ambushes waiting, oldest first.</summary>
    public IReadOnlyList<Ambush> Ambushes => _ambushes;

    /// <summary>Armies deceived by false orders, oldest first.</summary>
    public IReadOnlyList<Daze> Dazes => _dazes;

    /// <summary>The rumour twists of the loaded content, in id order.</summary>
    public IReadOnlyList<RumourTwistDef> RumourTwists => _twists ??= Content.RumourTwists.ToArray();

    /// <summary>The content of a stratagem kind, or null when the loaded packs have none.</summary>
    public StratagemDef? StratagemOf(WileKind kind)
    {
        if (_stratagemByKind is null)
        {
            _stratagemByKind = new StratagemDef?[Enum.GetValues<WileKind>().Length];
            foreach (StratagemDef def in Content.Stratagems)
            {
                _stratagemByKind[(int)def.Kind] = def;
            }
        }

        int at = (int)kind;
        return at >= 0 && at < _stratagemByKind.Length ? _stratagemByKind[at] : null;
    }

    /// <summary>Cunning learned from plots that worked.</summary>
    public int WilesOf(int person) => _wiles.TryGetValue(person, out int wiles) ? wiles : 0;

    /// <summary>
    /// 계책력, 0 to 100: wits and a way with people first, then the house's craft of intrigue, a nature that bends the
    /// truth (little honour, much ambition), the spymaster's seat and what past plots have taught.
    /// </summary>
    public int CunningOf(Character person)
    {
        ArgumentNullException.ThrowIfNull(person);
        int cunning = (person.Wisdom * 2 + person.Charm) / 3;
        cunning += 6 * LegacyOf(person, LegacyTrack.Intrigue);
        if (SoulOf(person.Id) is { Tempered: true } soul)
        {
            cunning += -soul.FacetOf(Facet.Honor) / 10 + soul.FacetOf(Facet.Ambition) / 20;
        }

        cunning += person.HasTrait(CharacterTrait.Ambitious) ? 4 : 0;
        cunning += person.HasTrait(CharacterTrait.Cautious) ? 3 : 0;
        cunning -= person.HasTrait(CharacterTrait.Kind) ? 4 : 0;
        cunning -= person.HasTrait(CharacterTrait.Pious) ? 3 : 0;
        cunning -= person.Has(Affliction.Drink) ? 6 : 0;
        if (ValidFaction(person.Faction) && SpymasterOf(person.Faction)?.Id == person.Id)
        {
            cunning += 5;
        }

        return Math.Clamp(cunning + WilesOf(person.Id), 0, 100);
    }

    /// <summary>Whether the person would smell that the rumour was planted: they planted it, or they are cunning enough.</summary>
    public bool SeesThrough(Character person, Rumour rumour)
    {
        ArgumentNullException.ThrowIfNull(person);
        ArgumentNullException.ThrowIfNull(rumour);
        return rumour.Planted && (rumour.Planter == person.Id || CunningOf(person) >= SeeThroughCunning);
    }

    /// <summary>The ambush a court has laid in the region, or null.</summary>
    public Ambush? AmbushOf(int faction, int region)
    {
        for (int i = 0; i < _ambushes.Count; i++)
        {
            if (_ambushes[i].Faction == faction && _ambushes[i].Region == region)
            {
                return _ambushes[i];
            }
        }

        return null;
    }

    /// <summary>Whether the army stands fooled by false orders today.</summary>
    public bool IsDazed(Army army)
    {
        ArgumentNullException.ThrowIfNull(army);
        return DazedUntil(army.Id) > Day;
    }

    /// <summary>Day the army's false orders wear off, or 0.</summary>
    public int DazedUntil(int army)
    {
        for (int i = 0; i < _dazes.Count; i++)
        {
            if (_dazes[i].Army == army)
            {
                return _dazes[i].Until;
            }
        }

        return 0;
    }

    public int PlotsOf(int owner)
    {
        int count = 0;
        for (int i = 0; i < _plots.Count; i++)
        {
            if (_plots[i].Owner == owner)
            {
                count++;
            }
        }

        return count;
    }

    public Plot? PlotById(int id)
    {
        for (int i = 0; i < _plots.Count; i++)
        {
            if (_plots[i].Id == id)
            {
                return _plots[i];
            }
        }

        return null;
    }

    /// <summary>Who pays for a stratagem: the court's treasury when its player gives the order, otherwise the plotter's purse.</summary>
    private static int PayingCourt(int playerId, Character owner) => playerId >= 0 && playerId == owner.Faction ? playerId : -1;

    private int SilverOf(int court, Character owner) => court >= 0 ? _factions[court].Silver : owner.Silver;

    /// <summary>Why the person may not try the stratagem (paying from the court's treasury when <paramref name="court"/> is one), or null when they may.</summary>
    public string? StratagemObstacle(Character owner, WileKind kind, int target, int other = -1, int court = -1)
    {
        ArgumentNullException.ThrowIfNull(owner);
        StratagemDef? def = StratagemOf(kind);
        if (def is null)
        {
            return "unknown";
        }

        if (!owner.IsAlive || owner.Post is CharacterPost.Child or CharacterPost.Prisoner || !owner.IsAdultAt(Day, DaysPerYear))
        {
            return "unable";
        }

        int here = LocationOf(owner);
        if (here < 0)
        {
            return "unable";
        }

        if (CunningOf(owner) < def.Cunning)
        {
            return "cunning";
        }

        if (court >= 0 ? !ValidFaction(court) || _factions[court].Silver < def.Cost : owner.Silver < def.Cost)
        {
            return "silver";
        }

        if (def.Ploy)
        {
            if (_lastPloy.TryGetValue(owner.Id, out int last) && Day - last < PloyCooldownDays)
            {
                return "cooldown";
            }
        }
        else if (PlotsOf(owner.Id) >= MaxPlotsPerPerson)
        {
            return "busy";
        }

        for (int i = 0; i < _plots.Count; i++)
        {
            if (_plots[i].Owner == owner.Id && _plots[i].Kind == kind && _plots[i].Target == target)
            {
                return "already";
            }
        }

        switch (kind)
        {
            case WileKind.Slander:
            case WileKind.Praise:
            {
                Character? subject = CharacterById(target);
                if (subject is null || !subject.IsAlive || subject.Post == CharacterPost.Child || (kind == WileKind.Slander && subject.Id == owner.Id))
                {
                    return "target";
                }

                return null;
            }

            case WileKind.Provoke:
                return !ValidFaction(target) || !ValidFaction(other) || target == other || RulerOf(target) is null || RulerOf(other) is null ? "target" : null;

            case WileKind.Unrest:
                return !ValidFaction(target) || target == owner.Faction || RulerOf(target) is null ? "target" : null;

            case WileKind.Discord:
            {
                Character? victim = CharacterById(target);
                Character? lord = victim is null ? null : RulerOf(victim.Faction);
                if (victim is null || !victim.IsAlive || lord is null || victim.Id == lord.Id || victim.Id == owner.Id || victim.Faction == owner.Faction
                    || !AdultPost(victim.Post) || IsHero(victim.Id))
                {
                    return "target";
                }

                return null;
            }

            case WileKind.Defect:
            {
                Character? victim = CharacterById(target);
                Character? lord = victim is null ? null : RulerOf(victim.Faction);
                if (!ValidFaction(owner.Faction) || victim is null || !victim.IsAlive || lord is null || victim.Id == lord.Id || victim.Faction == owner.Faction
                    || !AdultPost(victim.Post) || IsHero(victim.Id) || AreKin(victim, lord))
                {
                    return "target";
                }

                return null;
            }

            case WileKind.Sabotage:
            case WileKind.FalseOrders:
            {
                Army? army = ArmyById(target);
                if (army is null || !army.IsAlive || army.Militia || army.State == ArmyState.InBattle || !PlotFoe(owner, army))
                {
                    return "target";
                }

                int there = army.Node >= 0 ? army.Node : army.EdgeTo;
                if (there < 0 || Hops(here, there) > PlotReach)
                {
                    return "far";
                }

                return kind == WileKind.FalseOrders && IsDazed(army) ? "already" : null;
            }

            case WileKind.Ambush:
            {
                if (target < 0 || target >= _regions.Length || !ValidFaction(owner.Faction) || Hops(here, target) > 1 || !CourtAtWar(owner.Faction))
                {
                    return target < 0 || target >= _regions.Length ? "target" : !CourtAtWar(owner.Faction) ? "peace" : "far";
                }

                if (!CourtArmyNear(owner.Faction, target, 1))
                {
                    return "far";
                }

                return AmbushOf(owner.Faction, target) is not null ? "already" : null;
            }
        }

        return null;
    }

    /// <summary>Percent chance a plot works when it ripens (rumour ploys always go out).</summary>
    public int StratagemOdds(Character owner, WileKind kind, int target)
    {
        ArgumentNullException.ThrowIfNull(owner);
        if (kind <= WileKind.Unrest)
        {
            return 100;
        }

        int power = CunningOf(owner);
        if (ValidFaction(owner.Faction))
        {
            Character? spymaster = SpymasterOf(owner.Faction);
            if (spymaster is not null && spymaster.Id != owner.Id)
            {
                power += CunningOf(spymaster) / 5;
            }
        }

        int resistance;
        switch (kind)
        {
            case WileKind.Discord:
            {
                Character? victim = CharacterById(target);
                Character? lord = victim is null ? null : RulerOf(victim.Faction);
                if (victim is null || lord is null)
                {
                    return 0;
                }

                power += HasNetwork(owner.Faction, victim.Faction) ? 10 : 0;
                resistance = 15 + victim.Wisdom / 3 + Math.Max(0, victim.RelationWith(lord.Id)) / 3 + (victim.HasTrait(CharacterTrait.Loyal) ? 25 : 0)
                    + (victim.HasTrait(CharacterTrait.Stubborn) ? 10 : 0) + (SpymasterOf(victim.Faction) is { } watcher ? CunningOf(watcher) / 4 : 0);
                break;
            }

            case WileKind.Defect:
            {
                Character? victim = CharacterById(target);
                Character? lord = victim is null ? null : RulerOf(victim.Faction);
                if (victim is null || lord is null)
                {
                    return 0;
                }

                power += HasNetwork(owner.Faction, victim.Faction) ? 10 : 0;
                resistance = 10 + victim.Loyalty / 2 + Math.Max(0, victim.RelationWith(lord.Id)) / 4 + (victim.HasTrait(CharacterTrait.Loyal) ? 40 : 0)
                    - (victim.HasTrait(CharacterTrait.Ambitious) ? 10 : 0) - (victim.HasTrait(CharacterTrait.Greedy) ? 10 : 0)
                    + (SpymasterOf(victim.Faction) is { } watcher ? CunningOf(watcher) / 4 : 0);
                break;
            }

            case WileKind.Sabotage:
            case WileKind.FalseOrders:
            {
                Army? army = ArmyById(target);
                if (army is null)
                {
                    return 0;
                }

                int wits = CharacterById(army.General) is { IsAlive: true } general ? CunningOf(general) / 2 : 10;
                resistance = (kind == WileKind.Sabotage ? 20 : 30) + wits;
                break;
            }

            case WileKind.Ambush:
                resistance = target >= 0 && target < _regions.Length ? 35 - AmbushGround(target) : 100;
                break;
            default:
                return 0;
        }

        return Math.Clamp(50 + (power - resistance) / 2, 5, 95);
    }

    /// <summary>How well the ground of a region hides soldiers: woods and hills best, open steppe worst.</summary>
    public int AmbushGround(int region) => RegionData(region).Terrain switch
    {
        Terrain.Forest or Terrain.Jungle or Terrain.Hills or Terrain.Mountain => 15,
        Terrain.River or Terrain.Coast => 5,
        _ => -5,
    };

    /// <summary>An army the person may plot against: their court is at war with its court, or it is an outlaw band.</summary>
    private bool PlotFoe(Character owner, Army army) =>
        army.Outlaw || (ValidFaction(owner.Faction) && ValidFaction(army.Faction) && army.Faction != owner.Faction && AtWar(owner.Faction, army.Faction));

    private bool CourtAtWar(int faction)
    {
        for (int g = 0; g < _factions.Length; g++)
        {
            if (g != faction && AtWar(faction, g))
            {
                return true;
            }
        }

        return false;
    }

    private bool CourtArmyNear(int faction, int region, int hops)
    {
        for (int i = 0; i < _armies.Count; i++)
        {
            Army army = _armies[i];
            if (army.IsAlive && army.Faction == faction && !army.Militia && army.Node >= 0 && Hops(army.Node, region) <= hops)
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>A court acts through its ruler or any grown member it has not lost to the road; a hero acts for themselves.</summary>
    private bool PlotActsAs(int playerId, Character person) =>
        ActsAs(playerId, person) || (ValidFaction(playerId) && person.Faction == playerId && AdultPost(person.Post) && !IsHero(person.Id));

    // ---------------------------------------------------------------- commands

    private void TryStratagem(StratagemCommand command)
    {
        Character? owner = CharacterById(command.OwnerId);
        if (owner is null || !PlotActsAs(command.PlayerId, owner))
        {
            return;
        }

        int court = PayingCourt(command.PlayerId, owner);
        if (StratagemObstacle(owner, command.Kind, command.Target, command.Other, court) is not null)
        {
            return;
        }

        BeginStratagem(owner, command.Kind, command.Target, command.Other, court);
    }

    private void AbandonPlot(AbandonPlotCommand command)
    {
        Plot? plot = PlotById(command.PlotId);
        Character? owner = plot is null ? null : CharacterById(plot.Owner);
        if (plot is not null && owner is not null && PlotActsAs(command.PlayerId, owner))
        {
            _plots.Remove(plot);
        }
    }

    /// <summary>Pays and starts it: a ploy's rumour goes out at once where the plotter stands; a plot begins to ripen.</summary>
    internal void BeginStratagem(Character owner, WileKind kind, int target, int other, int court)
    {
        StratagemDef def = StratagemOf(kind)!;
        if (court >= 0)
        {
            _factions[court].Silver -= def.Cost;
        }
        else
        {
            owner.Silver -= def.Cost;
        }

        int here = LocationOf(owner);
        if (def.Ploy)
        {
            _lastPloy[owner.Id] = Day;
            PlantRumour(owner, kind, target, other, here, def);
            return;
        }

        int was = kind switch
        {
            WileKind.Discord or WileKind.Defect => CharacterById(target)?.Faction ?? -1,
            WileKind.Sabotage or WileKind.FalseOrders => ArmyById(target)?.Faction ?? -1,
            _ => -1,
        };
        _plots.Add(new Plot(_nextPlotId++, kind, owner.Id, target, was, here, Day, def.Days, court));
        bool armyTarget = kind is WileKind.Sabotage or WileKind.FalseOrders;
        _events.Add(new CampaignEvent(Tick, CampaignEventKind.StratagemStarted, kind == WileKind.Ambush ? target : here, -1, armyTarget ? target : -1, owner.Faction,
            owner.Id, kind is WileKind.Discord or WileKind.Defect ? target : -1, Value: (int)kind));
    }

    private void PlantRumour(Character owner, WileKind kind, int target, int other, int here, StratagemDef def)
    {
        int reach = def.Reach + CunningOf(owner) / 25;
        RumourKind rumourKind;
        int subject;
        int second = -1;
        int faction;
        int works = -1;
        switch (kind)
        {
            case WileKind.Slander:
                rumourKind = RumourKind.Slander;
                subject = target;
                faction = CharacterById(target)?.Faction ?? -1;
                break;
            case WileKind.Praise:
                rumourKind = RumourKind.Praise;
                subject = target;
                faction = CharacterById(target)?.Faction ?? -1;
                break;
            case WileKind.Provoke:
                // The tale: the ruler of the other court insulted the target court.
                rumourKind = RumourKind.Provoke;
                subject = RulerOf(other)?.Id ?? -1;
                second = RulerOf(target)?.Id ?? -1;
                faction = other;
                works = target;
                break;
            default:
                rumourKind = RumourKind.Unrest;
                subject = RulerOf(target)?.Id ?? -1;
                faction = target;
                works = target;
                break;
        }

        Rumour? rumour = StartRumour(rumourKind, subject, second, here, faction, Math.Clamp(reach, 1, 8), owner.Id);
        if (rumour is null)
        {
            return;
        }

        rumour.Target = works;
        _events.Add(new CampaignEvent(Tick, CampaignEventKind.RumourPlanted, here, -1, -1, owner.Faction, owner.Id, subject, Value: (int)kind, Amount: works));
        PloyReached(rumour, here);
    }

    // ---------------------------------------------------------------- the daily round

    private void InitStratagems(ulong seed)
    {
        _plotRandom = new DeterministicRandom(seed ^ PlotSeedSalt);
    }

    /// <summary>Plots ripen and work or fail; ambushes and false orders wear off; now and then someone with a grudge plants a slander.</summary>
    private void StratagemsDaily()
    {
        _ambushes.RemoveAll(a => a.Until <= Day || !ValidFaction(a.Faction));
        _dazes.RemoveAll(d => d.Until <= Day || ArmyById(d.Army) is not { IsAlive: true });
        var ids = new List<int>(_plots.Count);
        for (int i = 0; i < _plots.Count; i++)
        {
            ids.Add(_plots[i].Id);
        }

        for (int k = 0; k < ids.Count; k++)
        {
            Plot? plot = PlotById(ids[k]);
            if (plot is null)
            {
                continue;
            }

            Character? owner = CharacterById(plot.Owner);
            if (owner is null || !owner.IsAlive || PlotStale(plot, owner))
            {
                _plots.Remove(plot);
                continue;
            }

            if (owner.Post == CharacterPost.Prisoner || Day < plot.ReadyDay)
            {
                continue;
            }

            _plots.Remove(plot);
            int odds = StratagemOdds(owner, plot.Kind, plot.Target);
            if (_plotRandom.NextInt(100) < odds)
            {
                SpringPlot(plot, owner);
            }
            else if (_plotRandom.NextInt(100) < Math.Clamp(60 - CunningOf(owner) / 2, 10, 60))
            {
                ExposeStratagem(owner, plot.Kind, plot.Kind is WileKind.Discord or WileKind.Defect ? plot.Target : ArmyById(plot.Target)?.General ?? -1, plot.Other);
            }
            else
            {
                _events.Add(new CampaignEvent(Tick, CampaignEventKind.StratagemFailed, LocationOf(owner), -1, PlotArmy(plot), owner.Faction, owner.Id, PlotPerson(plot), Value: (int)plot.Kind));
            }
        }

        GrudgePloys();
        WitnessesInvestigateRumours();
    }

    private static int PlotArmy(Plot plot) => plot.Kind is WileKind.Sabotage or WileKind.FalseOrders ? plot.Target : -1;

    private static int PlotPerson(Plot plot) => plot.Kind is WileKind.Discord or WileKind.Defect ? plot.Target : -1;

    /// <summary>A plot whose ground is gone: the target dead, gone over, out of reach, or the war over.</summary>
    private bool PlotStale(Plot plot, Character owner)
    {
        switch (plot.Kind)
        {
            case WileKind.Discord:
            case WileKind.Defect:
            {
                Character? victim = CharacterById(plot.Target);
                return victim is null || !victim.IsAlive || !ValidFaction(victim.Faction) || victim.Faction == owner.Faction || victim.Post == CharacterPost.Ruler;
            }

            case WileKind.Sabotage:
            case WileKind.FalseOrders:
            {
                Army? army = ArmyById(plot.Target);
                if (army is null || !army.IsAlive || !PlotFoe(owner, army))
                {
                    return true;
                }

                int there = army.Node >= 0 ? army.Node : army.EdgeTo;
                int here = LocationOf(owner);
                return there < 0 || here < 0 || Hops(here, there) > PlotReach + 1;
            }

            case WileKind.Ambush:
                return !ValidFaction(owner.Faction) || !CourtAtWar(owner.Faction);
        }

        return false;
    }

    private void SpringPlot(Plot plot, Character owner)
    {
        int where = LocationOf(owner);
        _wiles[owner.Id] = Math.Min(MaxWiles, WilesOf(owner.Id) + 2);
        switch (plot.Kind)
        {
            case WileKind.Discord:
            {
                Character victim = CharacterById(plot.Target)!;
                Character? lord = RulerOf(victim.Faction);
                if (lord is null)
                {
                    return;
                }

                victim.ChangeRelation(lord.Id, -35);
                lord.ChangeRelation(victim.Id, -20);
                victim.Loyalty = Math.Max(0, victim.Loyalty - 25);
                where = Math.Max(0, LocationOf(victim));
                StartRumour(RumourKind.Discord, victim.Id, lord.Id, where, victim.Faction, 3);
                break;
            }

            case WileKind.Defect:
            {
                Character victim = CharacterById(plot.Target)!;
                int old = victim.Faction;
                Leave(victim, Day);
                if (!owner.IsAlive || !ValidFaction(owner.Faction))
                {
                    return;
                }

                victim.Faction = owner.Faction;
                victim.Post = CharacterPost.Courtier;
                victim.Loyalty = 55;
                victim.Region = Math.Max(0, LocationOf(owner) >= 0 ? LocationOf(owner) : CapitalOf(owner.Faction));
                victim.ChangeRelation(owner.Id, 20);
                if (RulerOf(owner.Faction) is { } ruler && ruler.Id != owner.Id)
                {
                    victim.ChangeRelation(ruler.Id, 10);
                }

                ChangeOpinion(old, owner.Faction, -10);
                where = victim.Region;
                _events.Add(new CampaignEvent(Tick, CampaignEventKind.Defected, where, -1, -1, owner.Faction, victim.Id, owner.Id, Amount: old));
                StartRumour(RumourKind.Defected, victim.Id, -1, where, owner.Faction, 4);
                break;
            }

            case WileKind.Sabotage:
            {
                Army army = ArmyById(plot.Target)!;
                army.Food = army.Food / 2;
                army.Morale = Fix64.Max(Fix64.Zero, army.Morale - Fix64.FromInt(10));
                where = army.Node >= 0 ? army.Node : army.EdgeTo;
                StartRumour(RumourKind.Burned, army.General, -1, Math.Max(0, where), army.Faction, 3);
                break;
            }

            case WileKind.FalseOrders:
            {
                Army army = ArmyById(plot.Target)!;
                army.Pursuing = -1;
                army.Raiding = false;
                army.Path.Clear();
                if (army.Node >= 0)
                {
                    army.State = ArmyState.Idle;
                }

                _dazes.RemoveAll(d => d.Army == army.Id);
                _dazes.Add(new Daze(army.Id, Day + 3 + CunningOf(owner) / 25, owner.Id));
                where = army.Node >= 0 ? army.Node : army.EdgeTo;
                StartRumour(RumourKind.Misled, army.General, -1, Math.Max(0, where), army.Faction, 3);
                break;
            }

            case WileKind.Ambush:
                _ambushes.Add(new Ambush(owner.Faction, owner.Id, plot.Target, Day + AmbushDays));
                where = plot.Target;
                break;
        }

        Record(owner, DeedKind.SchemeDone, PlotPerson(plot));
        _events.Add(new CampaignEvent(Tick, CampaignEventKind.StratagemSucceeded, where, -1, PlotArmy(plot), owner.Faction, owner.Id, PlotPerson(plot), Value: (int)plot.Kind,
            Amount: plot.Kind == WileKind.Ambush ? plot.Target : -1));
    }

    /// <summary>The trail leads back: the plotter's name suffers, the one plotted against bears a grudge, and so does their court.</summary>
    private void ExposeStratagem(Character owner, WileKind kind, int victim, int court)
    {
        owner.Fame = Math.Max(0, owner.Fame - 3);
        Character? target = CharacterById(victim);
        if (target is not null && target.IsAlive)
        {
            target.ChangeRelation(owner.Id, kind == WileKind.Defect ? -40 : -30);
            if (court < 0)
            {
                court = target.Faction;
            }
        }

        if (ValidFaction(court) && ValidFaction(owner.Faction) && court != owner.Faction)
        {
            ChangeOpinion(court, owner.Faction, -10);
        }

        Record(owner, DeedKind.PlotExposed, victim);
        _events.Add(new CampaignEvent(Tick, CampaignEventKind.StratagemExposed, LocationOf(owner), -1, -1, owner.Faction, owner.Id, victim, Value: (int)kind, Amount: court));
    }

    /// <summary>
    /// Someone with a nemesis and the wits for it now and then pays to have them slandered: a few people a day are
    /// looked at, each about once a season.
    /// </summary>
    private void GrudgePloys()
    {
        StratagemDef? def = StratagemOf(WileKind.Slander);
        if (def is null)
        {
            return;
        }

        for (int i = Day % 97; i < _people.Count; i += 97)
        {
            Character person = _people[i];
            if (!person.IsAlive || IsHero(person.Id) || person.Nemesis < 0 || person.Silver < def.Cost * 2 || !person.IsAdultAt(Day, DaysPerYear)
                || !AdultPost(person.Post) || person.Post == CharacterPost.Ruler)
            {
                continue;
            }

            Character? foe = CharacterById(person.Nemesis);
            if (foe is null || !foe.IsAlive || _plotRandom.NextInt(3) != 0 || StratagemObstacle(person, WileKind.Slander, foe.Id) is not null)
            {
                continue;
            }

            BeginStratagem(person, WileKind.Slander, foe.Id, -1, -1);
        }
    }

    // ---------------------------------------------------------------- planted talk at work

    /// <summary>A planted rumour reaches a region: unless someone there sees through it, it does its work.</summary>
    private void PloyReached(Rumour rumour, int region)
    {
        Character? planter = CharacterById(rumour.Planter);
        int cunning = planter is null ? 30 : CunningOf(planter);
        int guard = PloyGuard(rumour, region);
        // Per mille: sharp eyes where it is told catch it often, idle tongues elsewhere seldom, and never a master's lie.
        int chance = guard > 0 ? Math.Clamp(100 + (guard - cunning) * 5, 20, 600) : Math.Clamp(15 - cunning / 5, 0, 10);
        if (rumour.Regions.Count > 1 && chance > 0 && _plotRandom.NextInt(1000) < chance)
        {
            DebunkRumour(rumour, region, planter, cunning, guard);
            return;
        }

        int twist = TwistAt(rumour, region);
        int weight = 2 + twist;
        Character? subject = CharacterById(rumour.Subject);
        switch (rumour.Kind)
        {
            case RumourKind.Slander:
            case RumourKind.Praise:
            {
                if (subject is null || !subject.IsAlive)
                {
                    return;
                }

                int sign = rumour.Kind == RumourKind.Praise ? 1 : -1;
                if (rumour.Regions.Count % 2 == 0 && rumour.Effect < MaxPloyFame)
                {
                    subject.Fame = Math.Max(0, subject.Fame + sign);
                    rumour.Effect++;
                }

                if (LifeOf(subject.Id) is not null || IsHero(subject.Id))
                {
                    AddRepute(subject, region, sign * 2 * weight);
                }

                break;
            }

            case RumourKind.Provoke:
            {
                if (_regions[region].Owner != rumour.Target || rumour.Effect >= MaxProvocation)
                {
                    return;
                }

                int sour = Math.Min(1 + twist, MaxProvocation - rumour.Effect);
                ChangeOpinion(rumour.Target, rumour.Faction, -sour);
                rumour.Effect += sour;
                break;
            }

            case RumourKind.Unrest:
            {
                if (_regions[region].Owner != rumour.Target || rumour.Effect >= MaxUnrest || region >= _regionRealm.Length)
                {
                    return;
                }

                int shake = Math.Min(1 + twist, MaxUnrest - rumour.Effect);
                RegionRealm realm = _regionRealm[region];
                realm.Order = Math.Max(0, realm.Order - shake);
                rumour.Effect += shake;
                break;
            }
        }
    }

    /// <summary>How sharp the eyes are in the region that a planted rumour must get past (0 when nobody there cares).</summary>
    private int PloyGuard(Rumour rumour, int region)
    {
        switch (rumour.Kind)
        {
            case RumourKind.Slander:
                return CharacterById(rumour.Subject) is { IsAlive: true } subject && LocationOf(subject) == region ? subject.Wisdom : 0;
            case RumourKind.Provoke:
            case RumourKind.Unrest:
            {
                if (!ValidFaction(rumour.Target) || CapitalOf(rumour.Target) != region)
                {
                    return 0;
                }

                Character? ruler = RulerOf(rumour.Target);
                Character? spymaster = SpymasterOf(rumour.Target);
                return (ruler?.Wisdom ?? 0) / 2 + (spymaster is null ? 0 : CunningOf(spymaster) / 2);
            }
        }

        return 0;
    }

    private void DebunkRumour(Rumour rumour, int region, Character? planter, int cunning, int guard)
    {
        rumour.Debunked = true;
        WileKind kind = PlantedWile(rumour.Kind);
        _events.Add(new CampaignEvent(Tick, CampaignEventKind.RumourDebunked, region, -1, -1, planter?.Faction ?? -1, rumour.Planter, rumour.Subject, Value: (int)kind,
            Amount: rumour.Target));
        if (planter is not null && planter.IsAlive && _plotRandom.NextInt(100) < Math.Clamp(50 - cunning / 3 + guard / 4, 10, 80))
        {
            ExposeRumourPlanter(rumour, planter, kind);
        }
    }

    private static WileKind PlantedWile(RumourKind kind) => kind switch
    {
        RumourKind.Praise => WileKind.Praise,
        RumourKind.Provoke => WileKind.Provoke,
        RumourKind.Unrest => WileKind.Unrest,
        _ => WileKind.Slander,
    };

    private void ExposeRumourPlanter(Rumour rumour, Character planter, WileKind kind)
    {
        int victim = kind == WileKind.Provoke ? RulerOf(rumour.Target)?.Id ?? -1 : rumour.Subject;
        ExposeStratagem(planter, kind, kind == WileKind.Praise ? -1 : victim, kind == WileKind.Praise ? -1 : rumour.Target);
    }

    // ---------------------------------------------------------------- war

    /// <summary>
    /// What stratagems add to an army's spirit in a battle: an ambush its court laid in the region lifts it, one the foe
    /// laid there shakes it, and a general clearly sharper than the foe's finds an opening (one or two points).
    /// </summary>
    public int WilesSpirit(Army army, int enemy, int region, Army? foe)
    {
        ArgumentNullException.ThrowIfNull(army);
        if (army.Free || army.Militia || !ValidFaction(army.Faction))
        {
            return 0;
        }

        int wiles = 0;
        if (AmbushOf(army.Faction, region) is not null && (enemy < 0 || AtWar(army.Faction, enemy)))
        {
            wiles += AmbushSpirit;
        }

        if (ValidFaction(enemy) && AmbushOf(enemy, region) is not null && AtWar(army.Faction, enemy))
        {
            wiles -= AmbushShock;
        }

        if (foe is not null && CharacterById(army.General) is { IsAlive: true } general)
        {
            int theirs = CharacterById(foe.General) is { IsAlive: true } other ? CunningOf(other) : 20;
            int edge = CunningOf(general) - theirs;
            wiles += edge >= 30 ? 2 : edge >= 15 ? 1 : 0;
        }

        return wiles;
    }

    /// <summary>After a battle in a region, an ambush either side's court laid there against the other is spent.</summary>
    private void SpendAmbushes(int region, Army a, Army b, int generalA, int generalB)
    {
        SpendAmbush(region, a, b, generalA, generalB);
        SpendAmbush(region, b, a, generalB, generalA);
    }

    private void SpendAmbush(int region, Army layer, Army caught, int layerGeneral, int caughtGeneral)
    {
        if (!ValidFaction(layer.Faction) || !ValidFaction(caught.Faction) || !AtWar(layer.Faction, caught.Faction))
        {
            return;
        }

        Ambush? ambush = AmbushOf(layer.Faction, region);
        if (ambush is null)
        {
            return;
        }

        _ambushes.Remove(ambush);
        int ambusher = layerGeneral >= 0 ? layerGeneral : ambush.Owner;
        _events.Add(new CampaignEvent(Tick, CampaignEventKind.AmbushSprung, region, caught.Id, layer.Id, layer.Faction, ambusher, caughtGeneral));
        StartRumour(RumourKind.Ambushed, caughtGeneral, ambusher, region, caught.Faction, 4);
    }

    // ---------------------------------------------------------------- hash and snapshot

    private void WriteStratagemHash(StateHasher hasher)
    {
        hasher.Add(_plots.Count);
        for (int i = 0; i < _plots.Count; i++)
        {
            Plot plot = _plots[i];
            hasher.Add(plot.Id);
            hasher.Add((int)plot.Kind);
            hasher.Add(plot.Owner);
            hasher.Add(plot.Target);
            hasher.Add(plot.Other);
            hasher.Add(plot.Region);
            hasher.Add(plot.StartDay);
            hasher.Add(plot.Days);
            hasher.Add(plot.Payer);
        }

        hasher.Add(_ambushes.Count);
        for (int i = 0; i < _ambushes.Count; i++)
        {
            hasher.Add(_ambushes[i].Faction);
            hasher.Add(_ambushes[i].Owner);
            hasher.Add(_ambushes[i].Region);
            hasher.Add(_ambushes[i].Until);
        }

        hasher.Add(_dazes.Count);
        for (int i = 0; i < _dazes.Count; i++)
        {
            hasher.Add(_dazes[i].Army);
            hasher.Add(_dazes[i].Until);
            hasher.Add(_dazes[i].By);
        }

        hasher.Add(_wiles.Count);
        foreach ((int person, int wiles) in _wiles)
        {
            hasher.Add(person);
            hasher.Add(wiles);
        }

        hasher.Add(_lastPloy.Count);
        foreach ((int person, int day) in _lastPloy)
        {
            hasher.Add(person);
            hasher.Add(day);
        }

        hasher.Add(_nextPlotId);
        RandomState state = _plotRandom.State;
        hasher.Add((long)state.S0);
        hasher.Add((long)state.S1);
        hasher.Add((long)state.S2);
        hasher.Add((long)state.S3);
    }

    private void SaveStratagems(SimWriter writer)
    {
        writer.WriteInt32(_plots.Count);
        for (int i = 0; i < _plots.Count; i++)
        {
            Plot plot = _plots[i];
            writer.WriteInt32(plot.Id);
            writer.WriteInt32((int)plot.Kind);
            writer.WriteInt32(plot.Owner);
            writer.WriteInt32(plot.Target);
            writer.WriteInt32(plot.Other);
            writer.WriteInt32(plot.Region);
            writer.WriteInt32(plot.StartDay);
            writer.WriteInt32(plot.Days);
            writer.WriteInt32(plot.Payer);
        }

        writer.WriteInt32(_ambushes.Count);
        for (int i = 0; i < _ambushes.Count; i++)
        {
            writer.WriteInt32(_ambushes[i].Faction);
            writer.WriteInt32(_ambushes[i].Owner);
            writer.WriteInt32(_ambushes[i].Region);
            writer.WriteInt32(_ambushes[i].Until);
        }

        writer.WriteInt32(_dazes.Count);
        for (int i = 0; i < _dazes.Count; i++)
        {
            writer.WriteInt32(_dazes[i].Army);
            writer.WriteInt32(_dazes[i].Until);
            writer.WriteInt32(_dazes[i].By);
        }

        writer.WriteInt32(_wiles.Count);
        foreach ((int person, int wiles) in _wiles)
        {
            writer.WriteInt32(person);
            writer.WriteInt32(wiles);
        }

        writer.WriteInt32(_lastPloy.Count);
        foreach ((int person, int day) in _lastPloy)
        {
            writer.WriteInt32(person);
            writer.WriteInt32(day);
        }

        writer.WriteInt32(_nextPlotId);
        RandomState state = _plotRandom.State;
        writer.WriteUInt64(state.S0);
        writer.WriteUInt64(state.S1);
        writer.WriteUInt64(state.S2);
        writer.WriteUInt64(state.S3);
    }

    private void LoadStratagems(SimReader reader)
    {
        _plots.Clear();
        int plots = reader.ReadInt32();
        for (int i = 0; i < plots; i++)
        {
            int id = reader.ReadInt32();
            var kind = (WileKind)reader.ReadInt32();
            _plots.Add(new Plot(id, kind, reader.ReadInt32(), reader.ReadInt32(), reader.ReadInt32(), reader.ReadInt32(), reader.ReadInt32(), reader.ReadInt32(), reader.ReadInt32()));
        }

        _ambushes.Clear();
        int ambushes = reader.ReadInt32();
        for (int i = 0; i < ambushes; i++)
        {
            _ambushes.Add(new Ambush(reader.ReadInt32(), reader.ReadInt32(), reader.ReadInt32(), reader.ReadInt32()));
        }

        _dazes.Clear();
        int dazes = reader.ReadInt32();
        for (int i = 0; i < dazes; i++)
        {
            _dazes.Add(new Daze(reader.ReadInt32(), reader.ReadInt32(), reader.ReadInt32()));
        }

        _wiles.Clear();
        int wiles = reader.ReadInt32();
        for (int i = 0; i < wiles; i++)
        {
            _wiles[reader.ReadInt32()] = reader.ReadInt32();
        }

        _lastPloy.Clear();
        int ploys = reader.ReadInt32();
        for (int i = 0; i < ploys; i++)
        {
            _lastPloy[reader.ReadInt32()] = reader.ReadInt32();
        }

        _nextPlotId = reader.ReadInt32();
        _plotRandom = DeterministicRandom.FromState(new RandomState(reader.ReadUInt64(), reader.ReadUInt64(), reader.ReadUInt64(), reader.ReadUInt64()));
    }
}
