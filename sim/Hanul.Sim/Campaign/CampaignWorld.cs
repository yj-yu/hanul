using Hanul.Sim.Campaign.People;
using Hanul.Sim.Content;
using Hanul.Sim.Core;
using Hanul.Sim.Hashing;
using Hanul.Sim.Numerics;
using Hanul.Sim.Serialization;

namespace Hanul.Sim.Campaign;

/// <summary>
/// The campaign map: a graph of content-defined regions over which armies march, eat, tire, meet and take
/// ground. It steps at the zone rate (two ticks a second, 3,600 ticks a day). When two hostile armies meet the
/// world freezes them in a <see cref="PendingBattle"/> and the host fights it, live or headless, with the battle
/// simulation and reports a <see cref="BattleOutcome"/> back through <see cref="ResolveBattle"/>. Like every
/// world it is integer and <see cref="Fix64"/> math in a fixed order, so servers and replays agree tick by tick.
/// </summary>
public sealed partial class CampaignWorld : SimWorld
{
    public const int TicksPerDay = SimClock.CampaignTicksPerDay;
    public const int TicksPerHour = SimClock.CampaignTicksPerHour;
    public const int MaxFoodDays = 10;
    public const int MaxMorale = 100;
    public const int MaxFatigue = 100;
    private const int MaxArmyRestHours = 6;

    /// <summary>A beaten army scatters and cannot be engaged for half a day while it falls back, hurrying the whole way.</summary>
    public const int RetreatGraceTicks = 12 * TicksPerHour;

    /// <summary>Hours an uncontested army needs per wall level to take a region (a capital with walls 3 takes half a day).</summary>
    public const int CaptureHoursPerWall = 4;

    /// <summary>Recruits a region needs before they take up arms against an intruder.</summary>
    public const int MilitiaMinimum = 20;

    /// <summary>Soldiers an army needs to take a region; a smaller remnant can only hold the road.</summary>
    public const int MinCaptureStrength = 20;

    /// <summary>Days of food a raiding army carries off from the region each hour; what it cannot carry spoils.</summary>
    public const int RaidFoodPerHour = 2;

    /// <summary>A raided region loses this share of its recruits each hour, as a divisor (one tenth, at least one man).</summary>
    public const int RaidRecruitLossDivisor = 10;

    /// <summary>A region raises one recruit a day per this much of its food capacity, and keeps at most half its capacity waiting.</summary>
    public const int FoodPerRecruitPerDay = 30;

    /// <summary>Battle speed (tiles per second) of a marching foot soldier; armies at this speed cover <see cref="MarchUnitsPerDay"/>.</summary>
    private static readonly Fix64 ReferenceUnitSpeed = Fix64.FromFraction(3, 2);
    private static readonly Fix64 MarchUnitsPerDay = Fix64.FromInt(40);
    private static readonly Fix64 RoadFactor = Fix64.Two;
    private static readonly Fix64 RetreatSpeedFactor = Fix64.FromFraction(3, 2);
    private static readonly Fix64 EncounterDistance = Fix64.One;
    private static readonly Fix64 StarvationMoralePerDay = Fix64.FromInt(10);
    private static readonly Fix64 RestMoralePerHour = Fix64.One;
    private static readonly Fix64 MarchFatiguePerHour = Fix64.One;
    private static readonly Fix64 RestFatiguePerHour = Fix64.Two;
    private static readonly Fix64 VictoryMorale = Fix64.FromInt(10);
    private static readonly Fix64 DefeatMorale = Fix64.FromInt(20);
    private static readonly Fix64 CaptureMorale = Fix64.FromInt(5);
    private static readonly Fix64 StartingMorale = Fix64.FromInt(70);
    private static readonly Fix64 RaidMoralePerHour = Fix64.One;

    private readonly ContentDatabase _content;
    private readonly Region[] _regionData;
    private readonly RegionState[] _regions;
    private readonly Dictionary<ContentId, int> _regionIndex = new();
    private readonly int[][] _links;
    private readonly bool[][] _roads;
    private readonly Fix64[][] _lengths;
    private readonly Faction[] _factions;
    private readonly Calendar? _calendar;
    private readonly int _daysBeforeStart;
    private readonly List<Army> _armies = new();
    private readonly List<PendingBattle> _battles = new();
    private readonly List<CampaignEvent> _events = new();
    // Rebuilt from the armies each step. Keep the existing region order for militia and captures.
    private readonly bool[] _occupied;
    private readonly int[] _occupier;
    private int _nextArmyId;
    private int _nextBattleId;

    private CampaignWorld(CampaignSetup setup)
        : base(setup.Seed)
    {
        _content = setup.Content;
        _regionData = setup.Regions.ToArray();
        _regions = new RegionState[_regionData.Length];
        _occupied = new bool[_regionData.Length];
        _occupier = new int[_regionData.Length];
        for (int i = 0; i < _regionData.Length; i++)
        {
            _regionIndex[_regionData[i].Id] = i;
            _regions[i] = new RegionState { Food = _regionData[i].Food };
        }

        _links = new int[_regionData.Length][];
        _roads = new bool[_regionData.Length][];
        _lengths = new Fix64[_regionData.Length][];
        for (int i = 0; i < _regionData.Length; i++)
        {
            // Links to regions outside the scenario are dropped; the content lists them from both sides, so the
            // links that remain stay symmetric.
            IReadOnlyList<RegionLink> neighbours = _regionData[i].Neighbours;
            var inPlay = new List<int>(neighbours.Count);
            for (int k = 0; k < neighbours.Count; k++)
            {
                if (_regionIndex.ContainsKey(neighbours[k].Region))
                {
                    inPlay.Add(k);
                }
            }

            _links[i] = new int[inPlay.Count];
            _roads[i] = new bool[inPlay.Count];
            _lengths[i] = new Fix64[inPlay.Count];
            for (int j = 0; j < inPlay.Count; j++)
            {
                RegionLink link = neighbours[inPlay[j]];
                int other = _regionIndex[link.Region];
                _links[i][j] = other;
                _roads[i][j] = link.Road;
                _lengths[i][j] = FixVec2.Distance(_regionData[i].Position.ToFixVec2(), _regionData[other].Position.ToFixVec2());
            }
        }

        _factions = new Faction[setup.Factions.Count];
        for (int f = 0; f < _factions.Length; f++)
        {
            _factions[f] = new Faction(f, setup.Factions[f].Culture, setup.Factions[f].Names);
            if (setup.Factions[f].Seat is { } seat && _regionIndex.TryGetValue(seat, out int seatIndex))
            {
                _factions[f].Seat = seatIndex;
            }
        }

        _calendar = setup.Calendar;
        for (int s = 0; _calendar is not null && s < setup.StartSeason; s++)
        {
            _daysBeforeStart += _calendar.Seasons[s].Days;
        }

        InitSea();
        InitSeasonalCrossings();
        InitExploration(setup.Seed, setup.Legacy);
        InitWilds(setup.Seed);
        InitSouls(setup.Seed, setup.Drifters);
        InitStratagems(setup.Seed);
    }

    public ContentDatabase Content => _content;

    public IReadOnlyList<Faction> Factions => _factions;

    public int RegionCount => _regionData.Length;

    /// <summary>Who holds each region, by region index (the ascending id order of the content).</summary>
    public IReadOnlyList<RegionState> Regions => _regions;

    /// <summary>Armies in ascending id order, destroyed ones included.</summary>
    public IReadOnlyList<Army> Armies => _armies;

    /// <summary>Battles waiting for the host to fight them, oldest first.</summary>
    public IReadOnlyList<PendingBattle> PendingBattles => _battles;

    /// <summary>Things that happened since <see cref="ClearEvents"/>; derived from state and not hashed.</summary>
    public IReadOnlyList<CampaignEvent> Events => _events;

    public int Day => Tick / TicksPerDay;

    public int HourOfDay => Tick % TicksPerDay / TicksPerHour;

    /// <summary>The calendar the seasons turn on, or null when they never change.</summary>
    public Calendar? Calendar => _calendar;

    /// <summary>The season of the current day, or null without a calendar.</summary>
    public Season? CurrentSeason => SeasonOf(Day).Season;

    /// <summary>Day within the current season, counted from 1.</summary>
    public int DayOfSeason => SeasonOf(Day).Day + 1;

    /// <summary>The season a day of the war falls in and the day within it (from 0); the season is null without a calendar.</summary>
    public (Season? Season, int Day) SeasonOf(int day)
    {
        if (_calendar is null || day < 0)
        {
            return (null, day);
        }

        int yearDay = (_daysBeforeStart + day) % _calendar.YearDays;
        for (int i = 0; i < _calendar.Seasons.Count; i++)
        {
            Season season = _calendar.Seasons[i];
            if (yearDay < season.Days)
            {
                return (season, yearDay);
            }

            yearDay -= season.Days;
        }

        return (_calendar.Seasons[^1], 0);
    }

    /// <summary>The season a tick of the war falls in, for chronicles.</summary>
    public (Season? Season, int Day) SeasonAt(int tick) => SeasonOf(tick / TicksPerDay);

    public static CampaignWorld Create(CampaignSetup setup)
    {
        ArgumentNullException.ThrowIfNull(setup);
        var world = new CampaignWorld(setup);
        for (int i = 0; i < world._regionData.Length; i++)
        {
            // A minor lord's listed land first, else the first main court of the region's culture.
            int owner = -1;
            for (int f = 0; f < world._factions.Length && owner < 0; f++)
            {
                if (setup.Factions[f].Holds is { } holds && holds.Contains(world._regionData[i].Id))
                {
                    owner = f;
                }
            }

            for (int f = 0; f < world._factions.Length && owner < 0; f++)
            {
                if (!world._factions[f].Minor && world._factions[f].Culture == world._regionData[i].Culture)
                {
                    owner = f;
                }
            }

            if (owner >= 0)
            {
                world._regions[i].Owner = owner;
                world._regions[i].Recruits = world.RecruitCap(i) * setup.LevyPercent / 100;
            }
        }

        foreach (ArmyPlacement placement in setup.Armies)
        {
            world.AddArmy(placement);
        }

        world.OpenWars(setup.Wars);
        world.SeedSea();
        world.CreatePeople(setup);
        world.StartOpeningRegency(setup);
        if (setup.Hero is { } hero)
        {
            world.CreateHero(hero);
        }

        world.EnsureSouls();
        world.SeedStanding();
        world.InitRealm(setup);
        world.InitManors();
        world.InitTowns();
        world.InitCities();
        world.InitSaga(setup);
        world.InitFaith();
        world.InitState();
        world.InitCulture();
        world.InitBooks();
        world.SetStoryteller(setup.Storyteller);
        return world;
    }

    public Region RegionData(int index) => _regionData[index];

    public int RegionIndexOf(ContentId region) =>
        _regionIndex.TryGetValue(region, out int index) ? index : throw new KeyNotFoundException($"Region {region} is not on this map.");

    public bool TryGetRegionIndex(ContentId region, out int index) => _regionIndex.TryGetValue(region, out index);

    public Army? ArmyById(int id)
    {
        int lo = 0;
        int hi = _armies.Count - 1;
        while (lo <= hi)
        {
            int mid = (lo + hi) >> 1;
            int found = _armies[mid].Id;
            if (found == id)
            {
                return _armies[mid];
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


    /// <summary>Where an army is drawn: its region, or the point along the link it has reached.</summary>
    public FixVec2 PositionOf(Army army)
    {
        ArgumentNullException.ThrowIfNull(army);
        if (army.Node >= 0)
        {
            return _regionData[army.Node].Position.ToFixVec2();
        }

        FixVec2 from = _regionData[army.EdgeFrom].Position.ToFixVec2();
        FixVec2 to = _regionData[army.EdgeTo].Position.ToFixVec2();
        Fix64 length = LinkLength(army.EdgeFrom, army.EdgeTo);
        return length.Sign <= 0 ? from : FixVec2.Lerp(from, to, Fix64.Clamp01(army.Progress / length));
    }

    /// <summary>The region an army counts as being in: its node, or the nearer end of its link.</summary>
    public int RegionOf(Army army)
    {
        ArgumentNullException.ThrowIfNull(army);
        if (army.Node >= 0)
        {
            return army.Node;
        }

        return army.Progress * 2 < LinkLength(army.EdgeFrom, army.EdgeTo) ? army.EdgeFrom : army.EdgeTo;
    }

    public Fix64 LinkLength(int from, int to)
    {
        int[] links = _links[from];
        for (int k = 0; k < links.Length; k++)
        {
            if (links[k] == to)
            {
                return _lengths[from][k];
            }
        }

        if (_seasonalCrossings.TryGetValue((from, to), out var crossing))
        {
            return crossing.Length;
        }

        throw new ArgumentException($"Regions {from} and {to} are not linked.");
    }

    public bool IsRoad(int from, int to)
    {
        int[] links = _links[from];
        for (int k = 0; k < links.Length; k++)
        {
            if (links[k] == to)
            {
                return _roads[from][k];
            }
        }

        return false;
    }

    /// <summary>Slowest unit's battle speed; a column moves at the pace of its slowest block.</summary>
    public Fix64 SlowestSpeed(Army army)
    {
        ArgumentNullException.ThrowIfNull(army);
        Fix64 slowest = Fix64.MaxValue;
        for (int i = 0; i < army.Squads.Count; i++)
        {
            Fix64 speed = _content.GetUnit(army.Squads[i].Unit).Stats.Speed;
            if (speed < slowest)
            {
                slowest = speed;
            }
        }

        return slowest == Fix64.MaxValue ? ReferenceUnitSpeed : slowest;
    }

    /// <summary>Map units an army covers per tick while entering <paramref name="to"/> from <paramref name="from"/>.</summary>
    public Fix64 MarchPerTick(Army army, int from, int to) => MarchPerTick(army, MarchUnitsPerDay * SlowestSpeed(army) / ReferenceUnitSpeed, from, to);

    /// <summary>As <see cref="MarchPerTick(Army, int, int)"/> with the army's march a day on plain ground already worked out; a link that touches the sea is sailed at the fleet's pace.</summary>
    private Fix64 MarchPerTick(Army army, Fix64 perDay, int from, int to, int? seasonalDeparture = null) =>
        MarchPace(perDay, from, to,
            seasonalDeparture is int departure ? SeasonAt(departure).Season : CurrentSeason,
            seasonalDeparture is null && army.GraceTicks > 0);

    private Fix64 MarchPace(Fix64 perDay, int from, int to, Season? season, bool retreating)
    {
        if (_sea[from] || _sea[to])
        {
            return SailUnitsPerDay / TicksPerDay;
        }

        Fix64 factor = Region.MarchFactor(_regionData[to].Terrain);
        if (IsRoad(from, to))
        {
            factor *= RoadFactor;
        }

        if (season is not null)
        {
            factor *= season.March;
        }

        if (retreating)
        {
            factor *= RetreatSpeedFactor;
        }

        return perDay * factor / TicksPerDay;
    }

    /// <summary>
    /// Quickest route for <paramref name="army"/> from <paramref name="from"/> to <paramref name="to"/>, as the regions to
    /// pass after <paramref name="from"/>; empty when already there, null when unreachable. Ties break on the lower index.
    /// </summary>
    public List<int>? FindPath(Army army, int from, int to) => MarchTable(army, from).PathTo(to);

    /// <summary>Regions an army can march to directly from <paramref name="region"/>, in the content's link order.</summary>
    public IReadOnlyList<int> LinksOf(int region) => _links[region];

    /// <summary>Ticks of march to <paramref name="to"/>, or null when unreachable.</summary>
    public Fix64? MarchCost(Army army, int from, int to)
    {
        MarchTable table = MarchTable(army, from);
        return table.Reaches(to) ? table.Cost[to] : null;
    }

    /// <summary>The chosen road via one waypoint, with travel cost for both legs.</summary>
    public (List<int> Path, Fix64 Cost)? MarchThrough(Army army, int from, int waypoint, int target)
    {
        MarchTable first = MarchTable(army, from);
        if (first.PathTo(waypoint) is not { } path)
        {
            return null;
        }

        MarchTable second = from == waypoint ? first : MarchTable(army, waypoint);
        if (second.PathTo(target) is not { } onward)
        {
            return null;
        }

        path.AddRange(onward);
        return (path, first.Cost[waypoint] + second.Cost[target]);
    }

    /// <summary>Rations that fall due over the coming ticks, before taking any future resupply into account.</summary>
    public Fix64 MarchRationsNeeded(int ticks) => ForecastMarchRations(Tick, Tick + (long)Math.Max(0, ticks), Fix64.MaxValue).Needed;

    private (Fix64 Needed, int? Shortfall) ForecastMarchRations(int fromTick, long throughTick, Fix64 carried)
    {
        long endDay = throughTick / TicksPerDay;
        Fix64 needed = Fix64.Zero;
        int? shortfall = null;
        for (int day = fromTick / TicksPerDay; day < endDay; day++)
        {
            // The daily charge runs on the final step of the departing day, before Tick increments.
            needed += ArmyRation(SeasonOf(day).Season);
            if (shortfall is null && needed > carried)
                shortfall = (day + 1) * TicksPerDay;
        }
        return (needed, shortfall);
    }

    /// <summary>Whether a new route makes the army turn back on the link it is already crossing.</summary>
    public static bool MarchTurnsBack(Army army, IReadOnlyList<int> path) =>
        army.Node < 0 && path.Count > 0 && path[0] == army.EdgeFrom;

    /// <summary>Whether the army can retrace the part of a permanent land link it has already covered.</summary>
    public bool CanTurnMarchBack(Army army) =>
        army is { IsAlive: true, State: ArmyState.Marching, Node: < 0, Militia: false, AtSea: false } && !IsDazed(army)
        && (uint)army.EdgeFrom < (uint)RegionCount && (uint)army.EdgeTo < (uint)RegionCount
        && !IsSea(army.EdgeFrom) && !IsSea(army.EdgeTo)
        && Array.IndexOf(_links[army.EdgeTo], army.EdgeFrom) >= 0 && CanEnter(army, army.EdgeTo, army.EdgeFrom)
        && army.Progress.Sign > 0 && army.Progress < LinkLength(army.EdgeFrom, army.EdgeTo);

    /// <summary>Whether a halted army can follow the exact route it had before a supply stop.</summary>
    public bool CanResumeMarch(Army army, IReadOnlyList<int> path) =>
        army is { Node: >= 0, State: ArmyState.Idle, IsAlive: true } && !army.Militia && !IsDazed(army)
        && path.Count > 0 && path.Count <= 2 * RegionCount && path.All(region => (uint)region < (uint)RegionCount)
        && ForecastMarch(army, path) is not null;

    /// <summary>Arrival and ration needs for a fixed route, assuming the army's orders and strength hold.</summary>
    public ArmyMarchForecast? ForecastMarch(Army army, IReadOnlyList<int> path, bool newOrder = false)
    {
        ArgumentNullException.ThrowIfNull(army);
        ArgumentNullException.ThrowIfNull(path);
        return ForecastMarch(army, path, newOrder, Tick, army.Fatigue, army.Food);
    }

    private ArmyMarchForecast? ForecastMarch(Army army, IReadOnlyList<int> path, bool newOrder,
        int departure, Fix64 fatigueAtDeparture, Fix64 foodAtDeparture)
    {
        int arrival = departure;
        int from = army.Node;
        int nextLeg = 0;
        Fix64 perDay = MarchUnitsPerDay * SlowestSpeed(army) / ReferenceUnitSpeed;
        if (from < 0)
        {
            bool turnBack = newOrder && MarchTurnsBack(army, path);
            int edgeFrom = turnBack ? army.EdgeTo : army.EdgeFrom;
            int edgeTo = turnBack ? army.EdgeFrom : army.EdgeTo;
            Fix64 length = LinkLength(army.EdgeFrom, army.EdgeTo);
            Fix64 left = turnBack ? army.Progress : length - army.Progress;
            if (ForecastLinkArrival(army, perDay, edgeFrom, edgeTo, left, arrival) is not int edgeArrival)
                return null;

            arrival = edgeArrival;
            from = edgeTo;
            if (path.Count > 0 && path[0] == edgeTo)
                nextLeg++;
        }

        for (int i = nextLeg; i < path.Count; i++)
        {
            int to = path[i];
            if (!IsLinked(from, to) || !CanEnterTerrain(army, from, to))
                return null;

            Fix64 length = LinkLength(from, to);
            Fix64 crossingPace = MarchPace(perDay, from, to, SeasonAt(arrival).Season, retreating: false);
            if (SeasonalCrossingSeason(from, to) is not null
                && !CanCompleteSeasonalCrossing(from, to, arrival, (length / crossingPace).FloorToInt() + 1))
                return null;
            if (ForecastLinkArrival(army, perDay, from, to, length, arrival) is not int legArrival)
                return null;

            arrival = legArrival;
            from = to;
        }

        (Fix64 rations, int? shortfall) = ForecastMarchRations(departure, arrival, foodAtDeparture);
        int hours = arrival / TicksPerHour - departure / TicksPerHour;
        bool arrivesOnTheHour = arrival > departure && arrival % TicksPerHour == 0;
        // The final march step changes the army to Idle before hourly upkeep.
        int marchingHours = hours - (arrivesOnTheHour ? 1 : 0);
        Fix64 fatigue = Fix64.Min(Fix64.FromInt(MaxFatigue), fatigueAtDeparture + MarchFatiguePerHour * marchingHours);
        if (arrivesOnTheHour)
            fatigue = RecoverArmyFatigue(fatigue, 1);
        return new ArmyMarchForecast(arrival, rations, shortfall, fatigue);
    }

    /// <summary>Compares halting at the first refuge with following the enemy along its next road.</summary>
    public ArmyPursuitForecast? ForecastPursuit(Army pursuer, Army quarry, int? firstRally = null) =>
        ForecastPursuit(pursuer, quarry, firstRally, rest: null);

    /// <summary>Compares resting first under the assumption that the quarry stays on its current orders.</summary>
    public ArmyPursuitRestForecast? ForecastPursuitAfterRest(Army pursuer, Army quarry, int firstRally, int hours)
    {
        if (ForecastArmyRest(pursuer, hours) is not { } rest || ForecastPursuit(pursuer, quarry, firstRally)?.Chase is null)
            return null;

        return new ArmyPursuitRestForecast(rest, ForecastPursuit(pursuer, quarry, firstRally, rest));
    }

    private ArmyPursuitForecast? ForecastPursuit(Army pursuer, Army quarry, int? firstRally, ArmyCampRest? rest)
    {
        if (pursuer is not { IsAlive: true, Militia: false, State: ArmyState.Idle or ArmyState.Marching }
            || quarry is not { IsAlive: true, State: ArmyState.Idle or ArmyState.Marching }
            || IsDazed(pursuer) || !Hostile(pursuer, quarry))
            return null;

        int from = pursuer.Node >= 0 ? pursuer.Node : pursuer.EdgeTo;
        int current = quarry.Node >= 0 ? quarry.Node : quarry.EdgeTo;
        int rally = firstRally ?? current;
        if (current != rally && (quarry.Node >= 0 || quarry.EdgeFrom != rally))
            return null;

        int depart = rest?.UntilTick ?? Tick;
        Fix64 food = pursuer.Food;
        if (rest.HasValue)
            food = Fix64.Max(Fix64.Zero, food - ForecastMarchRations(Tick, depart, food).Needed);

        ArmyMarchForecast? advance = null;
        if ((from != rally || pursuer.Pursuing >= 0 || pursuer.Path.Any(stop => stop != rally))
            && RouteTo(rally) is { } advancePath)
            advance = ForecastApproach(advancePath, newOrder: true);

        int region = current;
        bool keepRoute = from != region && pursuer.Path.Count > 0 && pursuer.Path[^1] == region;
        IReadOnlyList<int>? chasePath = keepRoute ? pursuer.Path : RouteTo(region);
        ArmyMarchForecast? chase = chasePath is null ? null : ForecastApproach(chasePath, newOrder: !keepRoute);
        ArmyMarchForecast? retreat = ForecastMarch(quarry, Array.Empty<int>());

        // Show only the next ordered leg. Following the enemy after that still depends on what it does.
        int onward = firstRally.HasValue && current == rally ? quarry.Path.FirstOrDefault(stop => stop != rally, -1) : -1;
        if (chase.HasValue && onward >= 0 && ForecastMarch(quarry, [onward]) is { } onwardRetreat
            && (from == onward ? [] : MarchThrough(pursuer, from, rally, onward)?.Path) is { } onwardPath
            && ForecastMarch(pursuer, onwardPath, newOrder: true) is { } immediateOnward)
        {
            region = onward;
            chase = rest.HasValue ? ForecastApproach(onwardPath, newOrder: true) : immediateOnward;
            retreat = onwardRetreat;
        }

        if (chase is null && advance is null)
            return null;

        long protectedUntil = (long)Tick + Math.Max(pursuer.GraceTicks, quarry.GraceTicks);
        int? clash = chase is { } hunter && retreat is { } quarryArrival
            ? (int)Math.Min(int.MaxValue, Math.Max(protectedUntil, Math.Max(hunter.ArrivalTick, quarryArrival.ArrivalTick)))
            : null;
        return new ArmyPursuitForecast(chase, region, rally, clash, advance);

        List<int>? RouteTo(int target) => from == target ? [] : FindPath(pursuer, from, target);
        ArmyMarchForecast? ForecastApproach(IReadOnlyList<int> path, bool newOrder) =>
            ForecastMarch(pursuer, path, newOrder, depart, rest?.FatigueAfter ?? pursuer.Fatigue, food);
    }

    /// <summary>Forecasts a rest through up to the next six hourly recovery steps at the army's current camp.</summary>
    public ArmyCampRest? ForecastArmyRest(Army army, int hours)
    {
        ArgumentNullException.ThrowIfNull(army);
        if (hours is < 1 or > MaxArmyRestHours || army is not { IsAlive: true, State: ArmyState.Idle, Node: >= 0, Pursuing: < 0 }
            || IsSea(army.Node) || army.Fatigue <= Fix64.Zero)
        {
            return null;
        }

        int sustainableHours = Math.Min(hours, Fix64.Ceiling(army.Fatigue / RestFatiguePerHour).FloorToInt());
        int until = (Tick / TicksPerHour + sustainableHours) * TicksPerHour;
        var (_, shortfall) = ForecastMarchRations(Tick, until, army.Food);
        return new ArmyCampRest(until, RecoverArmyFatigue(army.Fatigue, sustainableHours), shortfall);
    }

    /// <summary>Plans the shortest rest until the army reaches its fatigue before the wounded returned, up to one camp wait.</summary>
    public BattleRecoveryRest? ForecastBattleRecovery(Army army, BattleWoundImpact impact)
    {
        ArgumentNullException.ThrowIfNull(army);
        int remaining = army.Fatigue.FloorToInt() - impact.FatigueBefore;
        if (impact.FatigueGain <= 0 || remaining <= 0)
            return null;

        int hours = Math.Min(MaxArmyRestHours, Fix64.Ceiling(Fix64.FromInt(remaining) / RestFatiguePerHour).FloorToInt());
        return ForecastArmyRest(army, hours) is { } camp
            ? new BattleRecoveryRest(hours, camp, camp.FatigueAfter.FloorToInt() <= impact.FatigueBefore)
            : null;
    }

    private static Fix64 RecoverArmyFatigue(Fix64 fatigue, int hours) =>
        Fix64.Max(Fix64.Zero, fatigue - RestFatiguePerHour * hours);

    private int? ForecastLinkArrival(Army army, Fix64 perDay, int from, int to, Fix64 distance, int start)
    {
        // March takes at least one tick per link. Speed changes only at a season boundary or when retreat grace expires.
        int tick = start;
        do
        {
            var (season, dayOfSeason) = SeasonAt(tick);
            long untilChange = season is null ? int.MaxValue : (long)(season.Days - dayOfSeason) * TicksPerDay - tick % TicksPerDay;
            int retreatLeft = army.GraceTicks - (tick - Tick) - 1;
            Fix64 pace = MarchPace(perDay, from, to, season, retreatLeft > 0);
            if (pace.Sign <= 0)
                return null;

            if (retreatLeft > 0)
                untilChange = Math.Min(untilChange, retreatLeft);
            long needed = distance.Sign <= 0 ? 1 : (distance.Raw - 1) / pace.Raw + 1;
            int segment = (int)Math.Min(Math.Min(needed, untilChange), int.MaxValue);
            if (segment > int.MaxValue - tick)
                return null;

            tick += segment;
            if (segment == needed)
                return tick;
            distance -= pace * Fix64.FromInt(segment);
        } while (distance.Sign > 0);

        return tick;
    }

    private static Fix64 ArmyRation(Season? season) => season?.FoodUse ?? Fix64.One;

    /// <summary>
    /// The army's quickest march from <paramref name="from"/> to every region at once (one search instead of one per
    /// target), for commanders weighing many destinations. Ties break on the lower index.
    /// </summary>
    public MarchTable MarchTable(Army army, int from) =>
        MarchTable(army, from, new MarchSearchWorkspace(_regionData.Length));

    // Callers that own a workspace consume the table before starting another search.
    internal MarchTable MarchTable(Army army, int from, MarchSearchWorkspace workspace)
    {
        ArgumentNullException.ThrowIfNull(army);
        Fix64 perDay = MarchUnitsPerDay * SlowestSpeed(army) / ReferenceUnitSpeed;
        Season? season = CurrentSeason;
        if (workspace.Reusable(this, from, perDay, army.GraceTicks > 0, season))
        {
            return workspace.Last!;
        }
        workspace.Begin(this, perDay, army.GraceTicks > 0, season);
        Fix64[] cost = workspace.Cost;
        int[] previous = workspace.Previous;
        bool[] done = workspace.Done;
        RegionHeap open = workspace.Open;
        Array.Fill(cost, Fix64.MaxValue);
        Array.Fill(previous, -1);
        Array.Clear(done);
        open.Clear();

        cost[from] = Fix64.Zero;
        open.Push(Fix64.Zero, from);
        while (open.Count > 0)
        {
            // The heap orders by cost and then by the lower index, so regions settle in the same order as a plain scan would settle them.
            (Fix64 settled, int current) = open.Pop();
            if (done[current] || settled != cost[current])
            {
                continue;
            }

            done[current] = true;
            IReadOnlyList<int> links = TravelLinksOf(current);
            for (int k = 0; k < links.Count; k++)
            {
                int next = links[k];
                if (done[next] || !CanEnterTerrain(army, current, next))
                {
                    continue;
                }

                // TravelLinksOf appends the seasonal links to the permanent ones.
                Fix64 ticks;
                if (k < _lengths[current].Length)
                {
                    ticks = _lengths[current][k] / MarchPace(perDay, current, next, season, army.GraceTicks > 0);
                }
                else
                {
                    int departure = Tick + cost[current].FloorToInt();
                    ticks = LinkLength(current, next) / MarchPerTick(army, perDay, current, next, departure);
                    int duration = ticks.FloorToInt() + 1;
                    bool available = CanCompleteSeasonalCrossing(current, next, departure, duration);
                    workspace.RememberCrossing(current, next, departure, duration, available);
                    if (!available)
                    {
                        continue;
                    }
                }

                Fix64 total = cost[current] + ticks;
                if (total < cost[next])
                {
                    cost[next] = total;
                    previous[next] = current;
                    open.Push(total, next);
                }
            }
        }

        return workspace.Finish(from);
    }

    /// <summary>Applies a fought battle: survivors replace the squads, the loser falls back and the winner takes heart.</summary>
    public void ResolveBattle(int battleId, BattleOutcome outcome)
    {
        ArgumentNullException.ThrowIfNull(outcome);
        int index = _battles.FindIndex(b => b.Id == battleId);
        if (index < 0)
        {
            throw new ArgumentException($"No pending battle {battleId}.", nameof(battleId));
        }

        PendingBattle battle = _battles[index];
        Army a = ArmyById(battle.ArmyA) ?? throw new InvalidOperationException($"Army {battle.ArmyA} vanished.");
        Army b = ArmyById(battle.ArmyB) ?? throw new InvalidOperationException($"Army {battle.ArmyB} vanished.");
        if (_kitchens.Count != 0)
            _kitchens.RemoveAll(k => k.Army == a.Id || k.Army == b.Id || k.Commander == a.General || k.Commander == b.General);
        int generalA = a.General;
        int generalB = b.General;
        PledgeOffer? offer = outcome.Pledge is { } selected ? PledgeFor(battle, selected) : null;
        int fullA = a.FullStrength;
        int fullB = b.FullStrength;
        IReadOnlyList<int> survivorsA = TakeGarrisonSurvivors(battle, a, outcome.SurvivorsA);
        IReadOnlyList<int> survivorsB = TakeGarrisonSurvivors(battle, b, outcome.SurvivorsB);
        int woundsA = ReturningArmyWounds(a, outcome.SurvivorsA, outcome.SevereWoundsA);
        int woundsB = ReturningArmyWounds(b, outcome.SurvivorsB, outcome.SevereWoundsB);
        int seasonedA = NewlySeasoned(a, survivorsA);
        int seasonedB = NewlySeasoned(b, survivorsB);
        ApplySurvivors(a, survivorsA);
        ApplySurvivors(b, survivorsB);
        int returnees = outcome.Pledge?.Army == a.Id ? a.Strength : b.Strength;
        if (seasonedA > 0)
        {
            _events.Add(new CampaignEvent(Tick, CampaignEventKind.Seasoned, battle.Region, a.Id, -1, a.Faction, generalA, Amount: seasonedA));
        }

        if (seasonedB > 0)
        {
            _events.Add(new CampaignEvent(Tick, CampaignEventKind.Seasoned, battle.Region, b.Id, -1, b.Faction, generalB, Amount: seasonedB));
        }

        a.Battles++;
        b.Battles++;
        if (a.IsAlive)
        {
            a.State = a.Node >= 0 ? ArmyState.Idle : ArmyState.Marching;
        }

        if (b.IsAlive)
        {
            b.State = b.Node >= 0 ? ArmyState.Idle : ArmyState.Marching;
        }

        Army? winner = outcome.Winner == 0 ? a : outcome.Winner == 1 ? b : null;
        Army? loser = outcome.Winner == 0 ? b : outcome.Winner == 1 ? a : null;
        _armyWithdrawals.Remove(a.Id);
        _armyWithdrawals.Remove(b.Id);
        if (winner is not null && loser is not null)
        {
            winner.Victories++;
            winner.Morale = Fix64.Min(Fix64.FromInt(MaxMorale), winner.Morale + VictoryMorale);
            loser.Morale = Fix64.Max(Fix64.Zero, loser.Morale - DefeatMorale);
            if (loser.IsAlive && loser.Militia)
            {
                Disband(loser);
            }
            else if (loser.IsAlive && loser.Outlaw)
            {
                // A beaten outlaw band does not fall back in order; it scatters into the hills.
                Destroy(loser);
            }
            else if (loser.IsAlive)
            {
                Retreat(loser);
            }
        }
        else
        {
            a.GraceTicks = RetreatGraceTicks;
            b.GraceTicks = RetreatGraceTicks;
        }

        _battles.RemoveAt(index);
        int retreatTo = -1;
        if (loser is { IsAlive: true, State: ArmyState.Marching })
        {
            retreatTo = loser.Node < 0 ? loser.EdgeTo : loser.Path.Count > 0 ? loser.Path[0] : -1;
        }

        if (loser is not null && retreatTo >= 0 && !IsSea(retreatTo))
            _armyWithdrawals[loser.Id] = new ArmyWithdrawal(battle.Region, retreatTo);

        var resolution = new LandBattleResolution(battle.Id, winner?.Id ?? -1, a.Strength, b.Strength, retreatTo)
        {
            TechniqueUses = outcome.TechniqueUses,
            WoundsA = ApplyBattleWoundBurden(a, woundsA),
            WoundsB = ApplyBattleWoundBurden(b, woundsB),
        };
        _events.Add(new CampaignEvent(Tick, CampaignEventKind.BattleResolved, battle.Region, a.Id, b.Id, winner is null ? -1 : SideOf(winner),
            LandBattle: resolution));
        if (offer is { } terms && outcome.Pledge is { } choice)
        {
            SettlePledge(choice, terms, battle.Region, returnees, winner?.Id == choice.Army);
        }
        RecordBattleWoundBurden(a, generalA, battle.Region, resolution.WoundsA);
        RecordBattleWoundBurden(b, generalB, battle.Region, resolution.WoundsB);
        BattleOnWays(battle.Region);
        SpendAmbushes(battle.Region, a, b, generalA, generalB);
        ApplyBattleTechniquePractice(battle.Region, generalA, generalB, a.Culture, b.Culture, outcome.TechniquePractice);
        AfterBattle(a, b, generalA, generalB, winner, loser, battle.Region);
        if (winner is not null && loser is not null)
        {
            LegendsAfterBattle(winner == a ? generalA : generalB, winner == a ? generalB : generalA, battle.Region);
            SpoilsAfterBattle(winner, loser, battle.Region);
            HauntAfterBattle(loser, battle.Region);
        }

        ReconcileKitchenBattle(a.Id, b.Id);
        ResolvePassClash(battle, loser);
        if (winner is not null && loser is not null && offer.HasValue && outcome.Pledge?.Army == loser.Id)
            OfferPassCommand(battle, winner, loser, retreatTo);
        if (offer is { } signed && outcome.Pledge is { } order)
        {
            bool left = order.Army == a.Id;
            OpenKitchen(battle, signed, left ? a : b, left ? resolution.WoundsA : resolution.WoundsB);
        }

        if (winner is not null && loser is not null && loser.Outlaw && !loser.IsAlive)
        {
            ScatterOutlaws(loser, loser == a ? fullA : fullB, winner, winner == a ? generalA : generalB, loser == a ? generalA : generalB, battle.Region);
        }
    }

    public void ClearEvents()
    {
        _events.Clear();
        _eventScan = 0;
    }

    public override void WriteHash(StateHasher hasher)
    {
        ArgumentNullException.ThrowIfNull(hasher);
        hasher.Add(_factions.Length);
        for (int f = 0; f < _factions.Length; f++)
        {
            hasher.Add(_factions[f].Culture.Value);
            hasher.Add(_factions[f].Seat);
        }

        hasher.Add(_regions.Length);
        for (int i = 0; i < _regions.Length; i++)
        {
            RegionState region = _regions[i];
            hasher.Add(region.Owner);
            hasher.Add(region.Food);
            hasher.Add(region.CapturingFaction);
            hasher.Add(region.CaptureTicks);
            hasher.Add(region.Recruits);
        }

        hasher.Add(_armies.Count);
        for (int i = 0; i < _armies.Count; i++)
        {
            Army army = _armies[i];
            hasher.Add(army.Id);
            hasher.Add(army.Faction);
            hasher.Add(army.Culture.Value);
            hasher.Add(army.Squads.Count);
            for (int s = 0; s < army.Squads.Count; s++)
            {
                hasher.Add(army.Squads[s].Unit.Value);
                hasher.Add(army.Squads[s].Count);
                hasher.Add(army.Squads[s].Full);
                hasher.Add(army.Squads[s].People);
                hasher.Add(army.Squads[s].Veterans);
            }

            hasher.Add(army.Node);
            hasher.Add(army.EdgeFrom);
            hasher.Add(army.EdgeTo);
            hasher.Add(army.Progress);
            hasher.Add(army.Path.Count);
            for (int p = 0; p < army.Path.Count; p++)
            {
                hasher.Add(army.Path[p]);
            }

            hasher.Add((int)army.State);
            hasher.Add(army.Food);
            hasher.Add(army.Morale);
            hasher.Add(army.Fatigue);
            hasher.Add(army.GraceTicks);
            hasher.Add(army.Delegated);
            hasher.Add(army.Battles);
            hasher.Add(army.Victories);
            hasher.Add(army.Militia ? 1 : 0);
            hasher.Add(army.Pursuing);
            hasher.Add(army.Raiding ? 1 : 0);
            hasher.Add(army.General);
            hasher.Add(army.Outlaw ? 1 : 0);
            hasher.Add(army.Employer);
            hasher.Add(army.ContractUntil);
            hasher.Add(army.Loot);
            hasher.Add(army.Plundered);
            hasher.Add(army.PlunderCarry);
            hasher.Add(army.Ships);
        }

        hasher.Add(_battles.Count);
        for (int i = 0; i < _battles.Count; i++)
        {
            PendingBattle battle = _battles[i];
            hasher.Add(battle.Id);
            hasher.Add(battle.ArmyA);
            hasher.Add(battle.ArmyB);
            hasher.Add(battle.Region);
            hasher.Add(battle.Tick);
        }

        WritePeopleHash(hasher);
        WriteStandingHash(hasher);
        WriteHouseHash(hasher);
        WriteItemHash(hasher);
        WriteDiplomacyHash(hasher);
        WriteBandsHash(hasher);
        WriteServiceHash(hasher);
        WriteRealmHash(hasher);
        WriteSeaHash(hasher);
        WriteIntrigueHash(hasher);
        WriteScarHash(hasher);
        WriteStoryHash(hasher);
        WriteBloodHash(hasher);
        WriteChainHash(hasher);
        WriteLifeHash(hasher);
        WriteNemesisHash(hasher);
        WriteBackgroundHash(hasher);
        WriteOathHash(hasher);
        WriteMonsterHash(hasher);
        WriteCompanionStoryHash(hasher);
        WriteCardHash(hasher);
        WriteWantedHash(hasher);
        WriteHorseHash(hasher);
        WriteFortuneHash(hasher);
        WriteRaceBetHash(hasher);
        WriteDojoHash(hasher);
        WriteTreasureHash(hasher);
        WriteArtifactHash(hasher);
        WriteHallChallengeHash(hasher);
        WriteCockfightHash(hasher);
        WriteWrestlingHash(hasher);
        WriteProclamationHash(hasher);
        WriteSpoilsHash(hasher);
        WriteGratitudeHash(hasher);
        WriteHauntHash(hasher);
        WriteCampGameHash(hasher);
        WritePoetryHash(hasher);
        WriteDailyHash(hasher);
        WriteLineageHash(hasher);
        WriteStratagemHash(hasher);
        WriteExploreHash(hasher);
        WriteManorHash(hasher);
        WriteConsignmentHash(hasher);
        WriteCampProvisionHash(hasher);
        WriteTownHash(hasher);
        WriteCityHash(hasher);
        WriteLooksHash(hasher);
        WriteAgendaHash(hasher);
        WriteStateHash(hasher);
        WriteFaithHash(hasher);
        WriteCultureHash(hasher);
        WriteLegendSpreadHash(hasher);
        WriteBooksHash(hasher);
        WriteSoulHash(hasher);
        WriteSagaHash(hasher);
        WriteWildsHash(hasher);
        hasher.Add(_nextArmyId);
        hasher.Add(_nextBattleId);
        HashChildhood(hasher);
        WriteReinforcementPriorityHash(hasher);
        WriteRoadMemoryHash(hasher);
        HashMarketHouseWatches(hasher);
        WriteAspirationHash(hasher);
        HashRegencies(hasher);
        HashHouseConnections(hasher);
        HashHouseSettlements(hasher);
        if (HousePeaceBlock() is { } peace)
        {
            hasher.Add(HousePeaceTag);
            hasher.Add(peace.WrittenMemory.Span);
        }
        HashGeneralTraining(hasher);
        HashArmyWithdrawals(hasher);
        HashBanditClearances(hasher);
        if (RoadRestStoryLinks() is { } restLinks)
        {
            hasher.Add(RoadRestStoryLinksTag);
            hasher.Add(restLinks.WrittenMemory.Span);
        }
        if (BanditRoadNoticeBlock() is { } notices)
        {
            hasher.Add(BanditRoadNoticeTag);
            hasher.Add(notices.WrittenMemory.Span);
        }
        if (FieldKitchenBlock() is { } kitchen)
        {
            hasher.Add(FieldKitchenTag);
            hasher.Add(kitchen.WrittenMemory.Span);
        }
        if (HomecomingBlock() is { } homecomings)
        {
            hasher.Add(HomecomingTag);
            hasher.Add(homecomings.WrittenMemory.Span);
        }
        if (KitchenVisitBlock() is { } visits)
        {
            hasher.Add(KitchenVisitTag);
            hasher.Add(visits.WrittenMemory.Span);
        }
        if (HearthBlock() is { } fires)
        {
            hasher.Add(HearthTag);
            hasher.Add(fires.WrittenMemory.Span);
        }
        if (FruitBlock() is { } fruit)
        {
            hasher.Add(FruitTag);
            hasher.Add(fruit.WrittenMemory.Span);
        }
        if (LetterBlock() is { } notes)
        {
            hasher.Add(LetterTag);
            hasher.Add(notes.WrittenMemory.Span);
        }
        if (SpouseVisitBlock() is { } familyVisits)
        {
            hasher.Add(SpouseVisitTag);
            hasher.Add(familyVisits.WrittenMemory.Span);
        }
        if (TestimonyBlock() is { } accounts)
        {
            hasher.Add(TestimonyTag);
            hasher.Add(accounts.WrittenMemory.Span);
        }
        if (GrainHearthBlock() is { } pots)
        {
            hasher.Add(GrainHearthTag);
            hasher.Add(pots.WrittenMemory.Span);
        }
        if (HeirSealBlock() is { } handprints)
        {
            hasher.Add(HeirSealTag);
            hasher.Add(handprints.WrittenMemory.Span);
        }
        if (ArchiveMealBlock() is { } slips)
        {
            hasher.Add(ArchiveMealsTag);
            hasher.Add(slips.WrittenMemory.Span);
        }
        if (EmberBlock() is { } embers)
        {
            hasher.Add(EmberTag);
            hasher.Add(embers.WrittenMemory.Span);
        }
        if (SwallowBlock() is { } birds)
        {
            hasher.Add(SwallowTag);
            hasher.Add(birds.WrittenMemory.Span);
        }
        if (FishRackBlock() is { } racks)
        {
            hasher.Add(FishRackTag);
            hasher.Add(racks.WrittenMemory.Span);
        }
        if (FishSupperBlock() is { } suppers)
        {
            hasher.Add(FishSupperTag);
            hasher.Add(suppers.WrittenMemory.Span);
        }
        if (RallyBlock(out uint rallyTag) is { } rallies)
        {
            hasher.Add(rallyTag);
            hasher.Add(rallies.WrittenMemory.Span);
        }
        if (LocalWatchBlock() is { } patrols)
        {
            hasher.Add(LocalWatchTag);
            hasher.Add(patrols.WrittenMemory.Span);
        }
        if (HearthWageBlock() is { } pay)
        {
            hasher.Add(HearthWageTag);
            hasher.Add(pay.WrittenMemory.Span);
        }
        if (PassCommandBlock() is { } orders)
        {
            hasher.Add(PassCommandTag);
            hasher.Add(orders.WrittenMemory.Span);
            if (PassExileBlock() is { } exiles)
            {
                hasher.Add(PassExileTag);
                hasher.Add(exiles.WrittenMemory.Span);
            }
        }
    }

    public override void Save(SimWriter writer)
    {
        ArgumentNullException.ThrowIfNull(writer);
        SaveHeader(writer);
        writer.WriteInt32(_regions.Length);
        for (int i = 0; i < _regions.Length; i++)
        {
            writer.WriteString(_regionData[i].Id.Value);
            writer.WriteInt32(_regions[i].Owner);
            writer.WriteInt32(_regions[i].Food);
            writer.WriteInt32(_regions[i].CapturingFaction);
            writer.WriteInt32(_regions[i].CaptureTicks);
            writer.WriteInt32(_regions[i].Recruits);
        }

        writer.WriteInt32(_armies.Count);
        for (int i = 0; i < _armies.Count; i++)
        {
            Army army = _armies[i];
            writer.WriteInt32(army.Id);
            writer.WriteInt32(army.Faction);
            writer.WriteString(army.Culture.Value);
            writer.WriteInt32(army.Squads.Count);
            for (int s = 0; s < army.Squads.Count; s++)
            {
                writer.WriteString(army.Squads[s].Unit.Value);
                writer.WriteInt32(army.Squads[s].Count);
                writer.WriteInt32(army.Squads[s].Full);
                writer.WriteInt32(army.Squads[s].People);
                writer.WriteInt32(army.Squads[s].Veterans);
            }

            writer.WriteInt32(army.Node);
            writer.WriteInt32(army.EdgeFrom);
            writer.WriteInt32(army.EdgeTo);
            writer.WriteFix64(army.Progress);
            writer.WriteInt32(army.Path.Count);
            for (int p = 0; p < army.Path.Count; p++)
            {
                writer.WriteInt32(army.Path[p]);
            }

            writer.WriteInt32((int)army.State);
            writer.WriteFix64(army.Food);
            writer.WriteFix64(army.Morale);
            writer.WriteFix64(army.Fatigue);
            writer.WriteInt32(army.GraceTicks);
            writer.WriteBool(army.Delegated);
            writer.WriteInt32(army.Battles);
            writer.WriteInt32(army.Victories);
            writer.WriteInt32(army.Militia ? 1 : 0);
            writer.WriteInt32(army.Pursuing);
            writer.WriteInt32(army.Raiding ? 1 : 0);
            writer.WriteInt32(army.General);
            writer.WriteInt32(army.Outlaw ? 1 : 0);
            writer.WriteInt32(army.Employer);
            writer.WriteInt32(army.ContractUntil);
            writer.WriteInt32(army.Loot);
            writer.WriteInt32(army.Plundered);
            writer.WriteInt32(army.PlunderCarry);
            writer.WriteInt32(army.Ships);
        }

        writer.WriteInt32(_battles.Count);
        for (int i = 0; i < _battles.Count; i++)
        {
            PendingBattle battle = _battles[i];
            writer.WriteInt32(battle.Id);
            writer.WriteInt32(battle.ArmyA);
            writer.WriteInt32(battle.ArmyB);
            writer.WriteInt32(battle.Region);
            writer.WriteInt32(battle.Tick);
        }

        SavePeople(writer);
        SaveStanding(writer);
        SaveHouses(writer);
        SaveItems(writer);
        SaveDiplomacy(writer);
        SaveBands(writer);
        SaveService(writer);
        SaveRealm(writer);
        SaveSea(writer);
        SaveIntrigue(writer);
        SaveScars(writer);
        SaveStory(writer);
        SaveBlood(writer);
        SaveChains(writer);
        SaveLife(writer);
        SaveNemesis(writer);
        SaveBackgrounds(writer);
        SaveOaths(writer);
        SaveMonsters(writer);
        SaveCompanionStories(writer);
        SaveCards(writer);
        SaveWanted(writer);
        SaveHorses(writer);
        SaveFortunes(writer);
        SaveRaceBets(writer);
        SaveDojos(writer);
        SaveTreasures(writer);
        SaveArtifacts(writer);
        SaveHallChallenges(writer);
        SaveCockfights(writer);
        SaveWrestling(writer);
        SaveProclamations(writer);
        SaveSpoils(writer);
        SaveGratitude(writer);
        SaveHaunts(writer);
        SaveCampGames(writer);
        SavePoetry(writer);
        SaveDaily(writer);
        SaveLineage(writer);
        SaveStratagems(writer);
        SaveExplore(writer);
        SaveManors(writer);
        SaveTowns(writer);
        SaveCities(writer);
        SaveLooks(writer);
        SaveAgendas(writer);
        SaveSouls(writer);
        SaveSagaState(writer);
        SaveState(writer);
        SaveFaith(writer);
        SaveCulture(writer);
        SaveLegendSpread(writer);
        SaveWilds(writer);
        SaveBooks(writer);
        writer.WriteInt32(_nextArmyId);
        writer.WriteInt32(_nextBattleId);
        SaveChildhood(writer);
        SaveConsignments(writer);
        SaveCampProvisions(writer);
        SaveReinforcementPriorities(writer);
        SaveRoadMemory(writer);
        SaveMarketHouseWatches(writer);
        SaveAspirations(writer);
        SaveSagaSubjects(writer);
        SaveRegencies(writer);
        SaveHouseConnections(writer);
        SaveHouseSettlements(writer);
        if (HousePeaceBlock() is { } peace)
        {
            writer.WriteUInt32(HousePeaceTag);
            writer.WriteBytes(peace.WrittenMemory.Span);
        }
        SaveGeneralTraining(writer);
        SaveArmyWithdrawals(writer);
        SaveBanditClearances(writer);
        if (RoadRestStoryLinks() is { } restLinks)
        {
            writer.WriteUInt32(RoadRestStoryLinksTag);
            writer.WriteBytes(restLinks.WrittenMemory.Span);
        }
        if (BanditRoadNoticeBlock() is { } notices)
        {
            writer.WriteUInt32(BanditRoadNoticeTag);
            writer.WriteBytes(notices.WrittenMemory.Span);
        }
        if (FieldKitchenBlock() is { } kitchen)
        {
            writer.WriteUInt32(FieldKitchenTag);
            writer.WriteBytes(kitchen.WrittenMemory.Span);
        }
        if (HomecomingBlock() is { } homecomings)
        {
            writer.WriteUInt32(HomecomingTag);
            writer.WriteBytes(homecomings.WrittenMemory.Span);
        }
        if (KitchenVisitBlock() is { } visits)
        {
            writer.WriteUInt32(KitchenVisitTag);
            writer.WriteBytes(visits.WrittenMemory.Span);
        }
        if (PassCommandBlock() is { } orders)
        {
            writer.WriteUInt32(PassCommandTag);
            writer.WriteBytes(orders.WrittenMemory.Span);
            if (PassExileBlock() is { } exiles)
            {
                writer.WriteUInt32(PassExileTag);
                writer.WriteBytes(exiles.WrittenMemory.Span);
            }
        }
        if (HearthBlock() is { } fires)
        {
            writer.WriteUInt32(HearthTag);
            writer.WriteBytes(fires.WrittenMemory.Span);
        }
        if (HearthWageBlock() is { } pay)
        {
            writer.WriteUInt32(HearthWageTag);
            writer.WriteBytes(pay.WrittenMemory.Span);
        }
        if (FruitBlock() is { } fruit)
        {
            writer.WriteUInt32(FruitTag);
            writer.WriteBytes(fruit.WrittenMemory.Span);
        }
        if (LetterBlock() is { } notes)
        {
            writer.WriteUInt32(LetterTag);
            writer.WriteBytes(notes.WrittenMemory.Span);
        }
        if (SpouseVisitBlock() is { } familyVisits)
        {
            writer.WriteUInt32(SpouseVisitTag);
            writer.WriteBytes(familyVisits.WrittenMemory.Span);
        }
        if (TestimonyBlock() is { } accounts)
        {
            writer.WriteUInt32(TestimonyTag);
            writer.WriteBytes(accounts.WrittenMemory.Span);
        }
        if (GrainHearthBlock() is { } pots)
        {
            writer.WriteUInt32(GrainHearthTag);
            writer.WriteBytes(pots.WrittenMemory.Span);
        }
        if (HeirSealBlock() is { } handprints)
        {
            writer.WriteUInt32(HeirSealTag);
            writer.WriteBytes(handprints.WrittenMemory.Span);
        }
        if (ArchiveMealBlock() is { } slips)
        {
            writer.WriteUInt32(ArchiveMealsTag);
            writer.WriteBytes(slips.WrittenMemory.Span);
        }
        if (EmberBlock() is { } embers)
        {
            writer.WriteUInt32(EmberTag);
            writer.WriteBytes(embers.WrittenMemory.Span);
        }
        if (SwallowBlock() is { } birds)
        {
            writer.WriteUInt32(SwallowTag);
            writer.WriteBytes(birds.WrittenMemory.Span);
        }
        if (FishRackBlock() is { } racks)
        {
            writer.WriteUInt32(FishRackTag);
            writer.WriteBytes(racks.WrittenMemory.Span);
        }
        if (FishSupperBlock() is { } suppers)
        {
            writer.WriteUInt32(FishSupperTag);
            writer.WriteBytes(suppers.WrittenMemory.Span);
        }
        if (RallyBlock(out uint rallyTag) is { } rallies)
        {
            writer.WriteUInt32(rallyTag);
            writer.WriteBytes(rallies.WrittenMemory.Span);
        }
        if (LocalWatchBlock() is { } patrols)
        {
            writer.WriteUInt32(LocalWatchTag);
            writer.WriteBytes(patrols.WrittenMemory.Span);
        }
    }

    public override void Load(SimReader reader) => LoadSnapshot(reader, null);

    internal void LoadSnapshot(SimReader reader, Func<SimReader, MemoryKind>? readMemoryKind)
    {
        ArgumentNullException.ThrowIfNull(reader);
        LoadHeader(reader);
        int regionCount = reader.ReadInt32();
        if (regionCount != _regions.Length)
        {
            throw new InvalidDataException($"Snapshot has {regionCount} regions, this map has {_regions.Length}.");
        }

        for (int i = 0; i < regionCount; i++)
        {
            string id = reader.ReadString();
            if (id != _regionData[i].Id.Value)
            {
                throw new InvalidDataException($"Snapshot region {id} does not match map region {_regionData[i].Id}.");
            }

            _regions[i].Owner = reader.ReadInt32();
            _regions[i].Food = reader.ReadInt32();
            _regions[i].CapturingFaction = reader.ReadInt32();
            _regions[i].CaptureTicks = reader.ReadInt32();
            _regions[i].Recruits = reader.ReadInt32();
        }

        _armies.Clear();
        int armyCount = reader.ReadInt32();
        for (int i = 0; i < armyCount; i++)
        {
            int id = reader.ReadInt32();
            int faction = reader.ReadInt32();
            ContentId culture = ContentId.Parse(reader.ReadString());
            int squadCount = reader.ReadInt32();
            var squads = new List<ArmySquad>(squadCount);
            for (int s = 0; s < squadCount; s++)
            {
                ContentId unit = ContentId.Parse(reader.ReadString());
                int count = reader.ReadInt32();
                int full = reader.ReadInt32();
                int people = reader.ReadInt32();
                squads.Add(new ArmySquad(unit, count, full, people, reader.ReadInt32()));
            }

            var army = new Army(id, faction, culture, squads)
            {
                Node = reader.ReadInt32(),
                EdgeFrom = reader.ReadInt32(),
                EdgeTo = reader.ReadInt32(),
                Progress = reader.ReadFix64(),
            };
            int pathCount = reader.ReadInt32();
            for (int p = 0; p < pathCount; p++)
            {
                army.Path.Add(reader.ReadInt32());
            }

            army.State = (ArmyState)reader.ReadInt32();
            army.Food = reader.ReadFix64();
            army.Morale = reader.ReadFix64();
            army.Fatigue = reader.ReadFix64();
            army.GraceTicks = reader.ReadInt32();
            army.Delegated = reader.ReadBool();
            army.Battles = reader.ReadInt32();
            army.Victories = reader.ReadInt32();
            army.Militia = reader.ReadInt32() != 0;
            army.Pursuing = reader.ReadInt32();
            army.Raiding = reader.ReadInt32() != 0;
            army.General = reader.ReadInt32();
            army.Outlaw = reader.ReadInt32() != 0;
            army.Employer = reader.ReadInt32();
            army.ContractUntil = reader.ReadInt32();
            army.Loot = reader.ReadInt32();
            army.Plundered = reader.ReadInt32();
            army.PlunderCarry = reader.ReadInt32();
            army.Ships = reader.ReadInt32();
            _armies.Add(army);
        }

        _battles.Clear();
        int battleCount = reader.ReadInt32();
        for (int i = 0; i < battleCount; i++)
        {
            _battles.Add(new PendingBattle(reader.ReadInt32(), reader.ReadInt32(), reader.ReadInt32(), reader.ReadInt32(), reader.ReadInt32()));
        }

        LoadPeople(reader);
        LoadStanding(reader);
        LoadHouses(reader);
        LoadItems(reader);
        LoadDiplomacy(reader);
        LoadBands(reader);
        LoadService(reader);
        LoadRealm(reader);
        LoadSea(reader);
        LoadIntrigue(reader);
        LoadScars(reader);
        LoadStory(reader);
        LoadBlood(reader);
        LoadChains(reader);
        LoadLife(reader);
        LoadNemesis(reader);
        LoadBackgrounds(reader);
        LoadOaths(reader);
        LoadMonsters(reader);
        LoadCompanionStories(reader);
        LoadCards(reader);
        LoadWanted(reader);
        LoadHorses(reader);
        LoadFortunes(reader);
        LoadRaceBets(reader);
        LoadDojos(reader);
        LoadTreasures(reader);
        LoadArtifacts(reader);
        LoadHallChallenges(reader);
        LoadCockfights(reader);
        LoadWrestling(reader);
        LoadProclamations(reader);
        LoadSpoils(reader);
        LoadGratitude(reader);
        LoadHaunts(reader);
        LoadCampGames(reader);
        LoadPoetry(reader);
        LoadDaily(reader);
        LoadLineage(reader);
        LoadStratagems(reader);
        LoadExplore(reader);
        LoadManors(reader);
        LoadTowns(reader);
        LoadCities(reader);
        LoadLooks(reader);
        LoadAgendas(reader);
        LoadSouls(reader, readMemoryKind);
        LoadSagaState(reader);
        LoadState(reader);
        LoadFaith(reader);
        LoadCulture(reader);
        LoadLegendSpread(reader);
        LoadWilds(reader);
        LoadBooks(reader);
        _nextArmyId = reader.ReadInt32();
        _nextBattleId = reader.ReadInt32();
        LoadChildhood(reader);
        LoadConsignments(reader);
        LoadCampProvisions(reader);
        LoadReinforcementPriorities(reader);
        LoadRoadMemory(reader);
        LoadMarketHouseWatches(reader);
        LoadAspirations(reader);
        LoadSagaSubjects(reader);
        LoadRegencies(reader);
        LoadHouseConnections(reader);
        LoadHouseSettlements(reader);
        LoadHousePeace(reader);
        LoadGeneralTraining(reader);
        LoadArmyWithdrawals(reader);
        LoadBanditClearances(reader);
        LoadRoadRestStoryLinks(reader);
        LoadBanditRoadNotices(reader);
        LoadFieldKitchens(reader);
        LoadHomecomings(reader);
        LoadKitchenVisits(reader);
        LoadPassCommands(reader);
        LoadPassExiles(reader);
        LoadHearths(reader);
        LoadHearthWages(reader);
        LoadFruit(reader);
        LoadLetters(reader);
        LoadSpouseVisits(reader);
        LoadTestimonies(reader);
        LoadGrainHearths(reader);
        LoadHeirSeals(reader);
        LoadArchiveMeals(reader);
        LoadEmbers(reader);
        LoadSwallows(reader);
        LoadFishRacks(reader);
        LoadFishSuppers(reader);
        LoadRallies(reader);
        LoadLocalWatches(reader);
        if (!reader.EndOfData)
        {
            throw new InvalidDataException("Unexpected campaign snapshot section.");
        }
        _events.Clear();
        RestoreMarketMovementNews();
        _appliedCityOrders.Clear();
        _cityOrderTick = -1;
    }

    protected override void Apply(SimCommand command)
    {
        switch (command)
        {
            case StandWatchCommand watch:
                StandWatch(watch);
                break;
            case AnswerTestimonyCommand answer:
                AnswerTestimony(answer);
                break;
            case SendHearthLetterCommand letter:
                SendHearthLetter(letter);
                break;
            case DecideLetterCommand seal:
                DecideLetter(seal);
                break;
            case CarryHearthFruitCommand fruit:
                CarryHearthFruit(fruit);
                break;
            case HearthCommand hearth:
                VisitHearth(hearth);
                break;
            case PassDecisionCommand pass:
                DecideAtPass(pass);
                break;
            case ArmyMoveCommand move:
            {
                Army? army = CommandedArmy(move.ArmyId, move.PlayerId);
                if (army is null || army.Militia || IsDazed(army) || !_regionIndex.TryGetValue(move.Target, out int target))
                {
                    return;
                }

                int from = army.Node >= 0 ? army.Node : army.EdgeTo;
                List<int>? path;
                if (move.FixedPath is { } fixedPath)
                {
                    // From the far end the quickest route home can take a detour. Only an explicit one-leg return bypasses it.
                    bool turnBack = move.Via is null && fixedPath.Count == 1 && target == army.EdgeFrom && CanTurnMarchBack(army);
                    if (fixedPath.Count == 0 || fixedPath[^1] != target || (!turnBack && !CanResumeMarch(army, fixedPath)))
                    {
                        return;
                    }
                    path = fixedPath.ToList();
                }
                else if (move.Via is { } via)
                {
                    if (!_regionIndex.TryGetValue(via, out int waypoint))
                    {
                        return;
                    }
                    path = MarchThrough(army, from, waypoint, target)?.Path;
                }
                else
                {
                    path = FindPath(army, from, target);
                }
                if (path is null)
                {
                    return;
                }

                RecallPassCommand(army.Id);
                _armyWithdrawals.Remove(army.Id);
                army.Pursuing = -1;
                army.Raiding = false;
                SetPath(army, path);
                break;
            }

            case BattleResultCommand result:
            {
                if (_battles.Exists(b => b.Id == result.BattleId))
                {
                    ResolveBattle(result.BattleId, new BattleOutcome(result.Winner, result.SurvivorsA, result.SurvivorsB)
                        {
                            TechniquePractice = result.TechniquePractice,
                        TechniqueUses = result.TechniqueUses,
                            Pledge = result.Pledge,
                            SevereWoundsA = result.SevereWoundsA,
                            SevereWoundsB = result.SevereWoundsB,
                        });
                }

                break;
            }

            case ArmyReinforcementPriorityCommand priority:
                SetReinforcementPriority(priority);
                break;

            case HomecomingCommand homecoming:
                MusterHomecoming(homecoming);
                break;

            case ArmyHaltCommand halt:
            {
                Army? army = CommandedArmy(halt.ArmyId, halt.PlayerId);
                if (army is null)
                {
                    return;
                }

                RecallPassCommand(army.Id);
                _armyWithdrawals.Remove(army.Id);
                army.Pursuing = -1;
                army.Raiding = false;
                army.Path.Clear();
                if (army.Node >= 0)
                {
                    army.State = ArmyState.Idle;
                }

                break;
            }

            case ArmyPursueCommand pursue:
            {
                Army? army = CommandedArmy(pursue.ArmyId, pursue.PlayerId);
                Army? quarry = ArmyById(pursue.TargetArmyId);
                if (army is null || army.Militia || IsDazed(army) || quarry is null || !quarry.IsAlive || !Hostile(army, quarry))
                {
                    return;
                }

                RecallPassCommand(army.Id);
                _armyWithdrawals.Remove(army.Id);
                army.Raiding = false;
                army.Pursuing = quarry.Id;
                Chase(army);
                break;
            }

            case ChooseLifestyleCommand lifestyle:
                ChooseLifestyle(lifestyle);
                break;

            case TakeAspirationCommand aspiration:
                TakeAspiration(aspiration);
                break;

            case DelegateArmyCommand handover:
            {
                Army? army = CommandedArmy(handover.ArmyId, handover.PlayerId);
                if (army is not null && !army.Militia && !army.Free)
                {
                    if (!handover.Delegated)
                        RecallPassCommand(army.Id);
                    army.Delegated = handover.Delegated;
                }

                break;
            }

            case ArmyRaidCommand raid:
            {
                Army? army = CommandedArmy(raid.ArmyId, raid.PlayerId);
                if (army is null || army.Militia || IsDazed(army) || army.Node < 0 || army.Raiding || !HostileToLand(army, _regions[army.Node].Owner))
                {
                    // Only an enemy's land is raided; a court at peace keeps its hands off, and so does a band without a contract.
                    return;
                }

                RecallPassCommand(army.Id);
                _armyWithdrawals.Remove(army.Id);
                army.Pursuing = -1;
                army.Path.Clear();
                army.State = ArmyState.Idle;
                army.Raiding = true;
                _events.Add(new CampaignEvent(Tick, CampaignEventKind.RaidBegun, army.Node, army.Id, -1, army.Faction));
                break;
            }

            case ArmyMergeCommand merge:
            {
                Army? army = CommandedArmy(merge.ArmyId, merge.PlayerId);
                Army? into = ArmyById(merge.IntoArmyId);
                if (army is null || into is null || into.Id == army.Id || !into.IsAlive || into.Militia || into.Faction != army.Faction
                    || army.Free || into.State == ArmyState.InBattle || army.Node < 0 || into.Node != army.Node)
                {
                    // Free bands do not merge: each is its captain's own.
                    return;
                }

                RecallPassCommand(army.Id);
                RecallPassCommand(into.Id);
                Merge(army, into);
                break;
            }

            case HireBandCommand hire:
                HireBand(hire);
                break;
            case DismissBandCommand dismiss:
                DismissBand(dismiss);
                break;
            case RecruitCharacterCommand recruit:
                Recruit(recruit);
                break;

            case AppointCommand appoint:
                Appoint(appoint);
                break;

            case ProposeMarriageCommand marriage:
                ProposeMarriage(marriage);
                break;

            case EducateCommand educate:
                Educate(educate);
                break;

            case PrisonerCommand prisoner:
                DecidePrisoner(prisoner);
                break;
            case NameHeirCommand heir:
                NameHeir(heir);
                break;
            case GiveItemCommand gift:
                GiveItem(gift);
                break;
            case SellLocalCraftCommand sale:
                SellLocalCraft(sale);
                break;
            case SetGeneralTechniqueCommand loadout:
                SetGeneralTechnique(loadout);
                break;
            case TeaHouseLessonCommand lesson:
                TakeTeaHouseLesson(lesson);
                break;
            case EquipItemCommand equip:
                EquipItem(equip);
                break;
            case DiplomacyCommand diplomacy:
                Diplomacy(diplomacy);
                break;
            case AnswerOfferCommand answer:
                AnswerOffer(answer);
                break;
            case ClaimHeroCommand claim:
                ClaimHero(claim);
                break;
            case RaiseBandCommand raise:
                RaiseBand(raise);
                break;
            case ContractCommand contract:
                Contract(contract);
                break;
            case EnterServiceCommand enter:
                EnterService(enter);
                break;
            case LeaveServiceCommand leave:
                LeaveService(leave);
                break;
            case AcceptLetterCommand dispatch:
                AcceptLetter(dispatch);
                break;
            case HandInLetterCommand delivery:
                HandInLetter(delivery);
                break;
            case TakeMissionCommand take:
                TakeMission(take);
                break;
            case AbandonMissionCommand abandon:
                AbandonMission(abandon);
                break;
            case StartSchemeCommand scheme:
                StartScheme(scheme);
                break;
            case ChildhoodLessonCommand lesson:
                TeachChildhoodLesson(lesson);
                break;
            case AskSiblingRoadCommand directions:
                AskSiblingRoad(directions);
                break;
            case RememberSiblingOnRoadCommand roadReunion:
                RememberSiblingOnRoad(roadReunion);
                break;
            case RevisitSiblingLessonCommand reunion:
                RevisitSiblingLesson(reunion);
                break;
            case SupportPilgrimCommand patronage:
                SupportPilgrim(patronage);
                break;
            case HearPilgrimAccountCommand account:
                HearPilgrimAccount(account);
                break;
            case RumourInquiryCommand inquiry:
                ApplyRumourInquiry(inquiry);
                break;
            case HearMemorialStoryCommand memorialStory:
                HearMemorialStory(memorialStory);
                break;
            case DiscussRumourAftermathCommand discussion:
                DiscussRumourAftermath(discussion);
                break;

            case StratagemCommand stratagem:
                TryStratagem(stratagem);
                break;
            case AbandonPlotCommand abandonPlot:
                AbandonPlot(abandonPlot);
                break;
            case AbandonSchemeCommand abandonScheme:
                AbandonScheme(abandonScheme);
                break;
            case AppointSpymasterCommand spymaster:
                AppointSpymaster(spymaster);
                break;
            case AppointMinisterCommand minister:
                AppointMinister(minister);
                break;
            case SetDutyCommand duty:
                SetDuty(duty);
                break;
            case ReformCommand reform:
                Reform(reform);
                break;
            case HoldRiteCommand rite:
                HoldRite(rite);
                break;
            case PilgrimageCommand pilgrimage:
                GoOnPilgrimage(pilgrimage);
                break;
            case HolyWarCommand holyWar:
                CallHolyWar(holyWar);
                break;
            case AtoneCommand atone:
                Atone(atone);
                break;
            case AdoptFaithCommand adopt:
                AdoptFaith(adopt);
                break;
            case AdoptTraditionCommand tradition:
                AdoptTradition(tradition);
                break;
            case DropTraditionCommand drop:
                DropTradition(drop);
                break;
            case UseHookCommand hook:
                UseHook(hook);
                break;
            case ExposeSecretCommand expose:
                ExposeSecret(expose);
                break;
            case PressClaimCommand press:
                PressClaim(press);
                break;
            case AnswerFactionCommand answerFaction:
                AnswerFaction(answerFaction);
                break;
            case UnlockLegacyCommand legacy:
                UnlockLegacy(legacy);
                break;
            case ChooseCourtEventCommand courtEvent:
                ChooseCourtEvent(courtEvent);
                break;
            case DiscussHouseTieCommand discuss:
                DiscussHouseTie(discuss);
                break;
            case ShareHousePeaceMealCommand peaceMeal:
                ShareHousePeaceMeal(peaceMeal);
                break;
            case RequestHouseAidCommand aid:
                RequestHouseAid(aid);
                break;
            case ChooseSagaCommand saga:
                ChooseSaga(saga);
                break;
            case GrantFiefCommand grant:
                GrantFief(grant);
                break;
            case BuildCommand build:
                Build(build);
                break;
            case CancelBuildCommand cancel:
                CancelBuild(cancel);
                break;
            case HurryBuildCommand hurry:
                HurryBuild(hurry);
                break;
            case ReliefCommand relief:
                GiveRelief(relief);
                break;
            case SetFocusCommand focus:
                SetFocus(focus);
                break;
            case ResearchCommand research:
                Research(research);
                break;
            case EdictCommand edict:
                Edict(edict);
                break;
            case TaxCommand tax:
                SetTax(tax);
                break;
            case AnswerAffairCommand answer:
                AnswerAffair(answer);
                break;
            case RaiseArmyCommand raise:
                RaiseArmy(raise);
                break;
            case HireWondersCommand wonders:
                HireWonders(wonders);
                break;
            case ExploreCommand explore:
                Explore(explore);
                break;
            case RaiseFleetCommand fleet:
                RaiseFleet(fleet);
                break;
            case TurnOutlawCommand outlaw:
                TurnOutlaw(outlaw);
                break;
            case HireCompanionCommand hireCompanion:
                HireCompanion(hireCompanion);
                break;
            case RedeemCompanionCommand redeemCompanion:
                RedeemCompanion(redeemCompanion);
                break;
            case AcceptCompanionRescueCommand rescue:
                AcceptCompanionRescue(rescue);
                break;
            case DismissCompanionCommand dismissCompanion:
                DismissCompanion(dismissCompanion);
                break;
            case HeroProposeCommand propose:
                HeroPropose(propose);
                break;
            case HaltOnWayCommand halt:
                HaltOnWay(halt);
                break;
            case ReturnOnRoadCommand returnOnRoad:
                ReturnOnRoad(returnOnRoad);
                break;
            case TakeTideStonesCommand stones:
                TakeTideStones(stones);
                break;
            case ChooseRoadCampCommand camp:
                ChooseRoadCamp(camp);
                break;
            case HuntWildCommand hunt:
                HuntWild(hunt);
                break;
            case CookTrailMealCommand meal:
                CookTrailMeal(meal);
                break;
            case GatherWildCommand gather:
                GatherWild(gather);
                break;
            case SellCatchCommand sell:
                SellCatch(sell);
                break;
            case DonateFrontierFoodCommand aid:
                DonateFrontierFood(aid);
                break;
            case BuyMarketFoodCommand buyMarketFood:
                BuyMarketFood(buyMarketFood);
                break;
            case ResolveRallyCommand rally:
                ResolveRally(rally);
                break;
            case SendFrontierReliefWagonCommand reliefWagon:
                SendFrontierReliefWagon(reliefWagon);
                break;
            case MeetPasserCommand meet:
                MeetPasser(meet);
                break;
            case GreetRoadRiderCommand greet:
                GreetRoadRider(greet);
                break;
            case GiveRoadFoodCommand giveRoadFood:
                GiveRoadFood(giveRoadFood);
                break;
            case AcceptRoadFoodRepaymentCommand acceptRoadFood:
                AcceptRoadFoodRepayment(acceptRoadFood);
                break;
            case AcceptGateGuideCommand gateGuide:
                AcceptGateGuide(gateGuide);
                break;
            case RestAtRoadStopCommand restAtStop:
                RestAtRoadStop(restAtStop);
                break;
            case RenewTeaWelcomeCommand welcome:
                RenewTeaWelcome(welcome);
                break;
            case TellRoadFoodReunionCommand foodReunion:
                TellRoadFoodReunion(foodReunion);
                break;
            case TellRoadDirectionsReunionCommand directionsReunion:
                TellRoadDirectionsReunion(directionsReunion);
                break;
            case TellRoadGuideOnTheWayCommand guideReunion:
                TellRoadGuideOnTheWay(guideReunion);
                break;
            case TurnBackOnRoadReportCommand retreat:
                TurnBackOnRoadReport(retreat);
                break;
            case FaceBanditsCommand face:
                FaceBandits(face);
                break;
            case SetTollCommand toll:
                RecordCityOrder(toll, SetToll(toll));
                break;
            case PostRewardCommand reward:
                PostReward(reward);
                break;

            case SubmitBanditComplaintCommand complaint:
                SubmitBanditComplaint(complaint);
                break;
            case PostBanditRoadNoticeCommand notice:
                PostBanditRoadNotice(notice);
                break;
            case ExploreSiteCommand explore:
                ExploreSite(explore);
                break;
            case SearchRegionCommand search:
                SearchRegion(search);
                break;
            case BrowseBooksCommand browse:
                BrowseBooks(browse);
                break;
            case HireGuideCommand guide:
                HireGuide(guide);
                break;
            case BuyChartCommand chart:
                BuyChart(chart);
                break;
            case MarkMapCommand mark:
                MarkMap(mark);
                break;
            case TravelCommand travel:
                Travel(travel);
                break;
            case SleepCommand sleep:
                Sleep(sleep);
                break;
            case LodgeCommand lodge:
                Lodge(lodge);
                break;
            case DineCommand dine:
                Dine(dine);
                break;
            case PackCommand pack:
                Pack(pack);
                break;
            case BuyHomeCommand buyHome:
                BuyHome(buyHome);
                break;
            case RetireCommand retire:
                Retire(retire);
                break;
            case TakeDiscipleCommand takeDisciple:
                TakeDisciple(takeDisciple);
                break;
            case TeachCommand teach:
                Teach(teach);
                break;
            case DrillCommand drill:
                Drill(drill);
                break;
            case NameSuccessorCommand nameSuccessor:
                NameSuccessor(nameSuccessor);
                break;
            case DoActivityCommand activity:
                DoActivity(activity);
                break;
            case AnswerEncounterCommand answerEncounter:
                AnswerEncounter(answerEncounter);
                break;
            case InteractCommand interact:
                Interact(interact);
                break;
            case GambleCommand gamble:
                Gamble(gamble);
                break;
            case FoundVentureCommand found:
                FoundVenture(found);
                break;
            case RaiseVentureCommand raiseVenture:
                RaiseVenture(raiseVenture);
                break;
            case SellVentureCommand sell:
                SellVenture(sell);
                break;

            case WelcomeInnGuestCommand welcome:
                WelcomeInnGuest(welcome);
                break;
            case AcceptMarketWelcomeCommand welcome:
                AcceptMarketWelcome(welcome);
                break;
            case ShowMarketHomeRoadCommand homeRoad:
                ShowMarketHomeRoad(homeRoad);
                break;
            case TakeCallingCommand takeCalling:
                TakeCalling(takeCalling);
                break;
            case CallingExamCommand exam:
                CallingExam(exam);
                break;
            case LeaveCallingCommand leaveCalling:
                LeaveCalling(leaveCalling);
                break;

            case FoundManorCommand foundManor:
                FoundManor(foundManor);
                break;
            case PlaceEstateCommand place:
                PlaceEstate(place);
                break;
            case DemolishEstateCommand demolish:
                DemolishEstate(demolish);
                break;
            case AssignCommonerCommand assign:
                AssignCommoner(assign);
                break;
            case MusterCommand muster:
                Muster(muster);
                break;
            case PromoteCommonerCommand promote:
                PromoteCommoner(promote);
                break;
            case CityBuildCommand cityBuild:
                RecordCityOrder(cityBuild, CityBuild(cityBuild));
                _cityDirty = true;
                break;
            case CityCancelCommand cityCancel:
                RecordCityOrder(cityCancel, CityCancel(cityCancel));
                _cityDirty = true;
                break;
            case CityAppointCommand cityAppoint:
                RecordCityOrder(cityAppoint, CityAppoint(cityAppoint));
                _cityDirty = true;
                break;
            case CityPolicyCommand cityPolicy:
                RecordCityOrder(cityPolicy, CityPolicy(cityPolicy));
                _cityDirty = true;
                break;
            case CityTaxCommand cityTax:
                RecordCityOrder(cityTax, CityTax(cityTax));
                break;
            case CityRunCommand cityRun:
                RecordCityOrder(cityRun, CityRun(cityRun));
                _cityDirty = true;
                break;
            case CityFundCommand cityFund:
                RecordCityOrder(cityFund, CityFund(cityFund));
                _cityDirty = true;
                break;
            case CityGuildCommand cityGuild:
                RecordCityOrder(cityGuild, CityGuildOrder(cityGuild));
                _cityDirty = true;
                break;
            case RecordMarketHouseCommand houseLedger:
                RecordMarketHouse(houseLedger);
                break;
            case CityHouseCommand cityHouse:
                RecordCityOrder(cityHouse, CityHouseOrder(cityHouse));
                _cityDirty = true;
                break;
            case ManorPolicyCommand policy:
                ManorPolicy(policy);
                break;
            case BuildInTownCommand build:
                BuildInTown(build);
                break;
            case SearchTownSpotCommand search:
                SearchTownSpot(search);
                break;
            case MoveInTownCommand moveInTown:
                MoveInTown(moveInTown);
                break;
            case ClearInTownCommand clearInTown:
                ClearInTown(clearInTown);
                break;
            case PaveInTownCommand pave:
                PaveInTown(pave);
                break;
            case StoreManorFishCommand fish:
                StoreManorFish(fish);
                break;
            case TradeWareCommand trade:
                TradeWare(trade);
                break;
            case DispatchManorConsignmentCommand dispatch:
                DispatchConsignment(dispatch);
                break;
            case CollectManorConsignmentCommand collect:
                CollectConsignment(collect);
                break;
            case SwearKinshipCommand swear:
                SwearKinship(swear);
                break;

            case SwearOathCommand oath:
                SwearOath(oath);
                break;
            case SetAgendaCommand agenda:
                SetAgenda(agenda);
                break;

            case ActNowCommand now:
                ActNow(now);
                break;

            case TakeFieldCommand field:
                TakeField(field);
                break;

            case StandDownCommand stand:
                StandDown(stand);
                break;

            case HuntMonsterCommand hunt:
                HuntMonster(hunt);
                break;

            case AnswerStoryCommand answer:
                AnswerStory(answer);
                break;

            case TellLegendCommand legend:
                TellLegend(legend);
                break;

            case PlayCardsCommand cards:
                PlayCardsCommanded(cards);
                break;

            case BuyHorseCommand buyHorse:
                BuyHorseCommanded(buyHorse);
                break;

            case BreedHorsesCommand breedHorses:
                BreedHorsesCommanded(breedHorses);
                break;

            case AskFortuneCommand fortune:
                AskFortuneCommanded(fortune);
                break;

            case BetOnRaceCommand bet:
                BetOnRaceCommanded(bet);
                break;

            case TrainAtDojoCommand train:
                TrainAtDojoCommanded(train);
                break;

            case BuyMapPieceCommand buyPiece:
                BuyMapPieceCommanded(buyPiece);
                break;

            case DigTreasureCommand dig:
                DigTreasureCommanded(dig);
                break;
            case CommissionArtifactCommand commission:
                CommissionArtifact(commission);
                break;
            case NameArtifactCommand naming:
                NameArtifact(naming);
                break;

            case ChallengeHallCommand challenge:
                ChallengeHallCommanded(challenge);
                break;

            case BuyRoosterCommand buyRooster:
                BuyRoosterCommanded(buyRooster);
                break;

            case FeedRoosterCommand feed:
                FeedRoosterCommanded(feed);
                break;

            case FightRoosterCommand fight:
                FightRoosterCommanded(fight);
                break;

            case HonorMemorialCommand honor:
                HonorMemorialCommanded(honor);
                break;
            case MournFieldCommand mourn:
                MournFieldCommanded(mourn);
                break;
            case CarryHeirSealCommand carrySeal:
                RecordCityOrder(carrySeal, CarryHeirSeal(carrySeal));
                break;
            case ReceiveHeirRiceCommand receiveSeal:
                RecordCityOrder(receiveSeal, ReceiveHeirRice(receiveSeal));
                break;
            case OpenKeeperGateCommand knock:
                RecordCityOrder(knock, OpenKeeperGate(knock));
                break;
            case SendSwallowCommand sendBird:
                RecordCityOrder(sendBird, SendSwallow(sendBird));
                break;
            case DryFishCommand dryFish:
                RecordCityOrder(dryFish, DryFish(dryFish));
                break;
            case CollectFishCommand collectFish:
                RecordCityOrder(collectFish, CollectFish(collectFish));
                break;
            case CookSideHearthCommand cook:
                RecordCityOrder(cook, CookSideHearth(cook));
                break;
            case ArchiveMealCommand mealSlip:
                RecordCityOrder(mealSlip, ShareArchiveMeal(mealSlip));
                break;
            case GuestGrainCommand grain:
                RecordCityOrder(grain, TradeGuestGrain(grain));
                break;
            case FieldKitchenCommand kitchen:
                ServeFieldKitchen(kitchen);
                break;
            case DoKindnessCommand kindness:
                DoKindnessCommanded(kindness);
                break;
            case RequestCampProvisionsCommand provisions:
                RequestCampProvisions(provisions);
                break;

            case CallVolunteersCommand volunteers:
                CallVolunteersCommanded(volunteers);
                break;
            case SettleNpcSpoilsCommand settleSpoils:
                SettleNpcSpoils(settleSpoils);
                break;

            case BuySpoilsRationsCommand buyRations:
                BuySpoilsRations(buyRations);
                break;

            case ShareSpoilsCommand share:
                ShareSpoilsCommanded(share);
                break;
            case ProclaimCommand proclaim:
                ProclaimCommanded(proclaim);
                break;
            case WrestleCommand wrestle:
                WrestleCommanded(wrestle);
                break;

            case BreedRoostersCommand breed:
                BreedRoostersCommanded(breed);
                break;

            case HoldCampGameCommand campGame:
                HoldCampGameCommanded(campGame);
                break;

            case ComposePoemCommand poem:
                ComposePoemCommanded(poem);
                break;

            case CallOfficerCommand officer:
                CallOfficer(officer);
                break;

            default:
                break;
        }
    }

    protected override void Step()
    {
        int firstEvent = _events.Count;
        for (int i = 0; i < _armies.Count; i++)
        {
            Army army = _armies[i];
            if (army.GraceTicks > 0 && --army.GraceTicks == 0)
                _armyWithdrawals.Remove(army.Id);

            if (army.Pursuing >= 0 && army.IsAlive && army.State != ArmyState.InBattle)
            {
                Chase(army);
            }

            if (army.State == ArmyState.Marching)
            {
                March(army);
            }
        }

        if ((Tick + 1) % TicksPerHour == 0)
        {
            if (_anySea)
            {
                RevealAroundArmies();
                SeaIntercepts();
            }

            HourlyUpkeep();
            RaidUpkeep();
            DisbandRemnants();
            DailyHourly();
            AgendaHourly();
            if ((Tick + 1) % TicksPerDay == MarketCrewHour * TicksPerHour)
            {
                StartLocalMarketCrews();
            }
        }

        StepReliefShifts();
        if ((Tick + 1) % TicksPerDay == 0)
        {
            DailyUpkeep();
            HauntsDaily();
            PruneHomecomings();
        }

        Array.Clear(_occupied);
        foreach (Army army in _armies)
        {
            if (army is { Node: >= 0, State: ArmyState.Idle, GraceTicks: 0 } && army.Strength >= MinCaptureStrength)
            {
                _occupied[army.Node] = true;
            }
        }

        for (int r = 0; r < _regions.Length; r++)
        {
            if (_occupied[r])
            {
                RaiseMilitia(r);
            }
        }

        DropLostBattles();
        DetectEncounters();
        if (_sagaMarchArrivals.Count > 0)
        {
            SettleSagaMarchArrivals();
        }
        UpdateCaptures();
        StepCampProvisions();
        TravellersStep();
        ExplorationStep();
        SoulsStep();
        RevalidateReinforcementPriorities();
        ForgetAbandonedRoadLegs();
        CloseDepartedKitchens();
        StepKitchenVisits();
        StepPassCommands();
        StepHearthJourneys();
        StepHearthFruit();
        StepLetters();
        StepSpouseVisits();
        StepHearthRiders(firstEvent);
        if (_swallows.Count > 0) StepSwallows(firstEvent);
        if (_fishSuppers.Count > 0) StepFishSuppers();
        if ((Tick + 1) % TicksPerDay == 0 && _letters.Count != 0)
            HearReturningOfficers(firstEvent);
    }

    /// <summary>The army a command may move: a faction's own army for a faction player, the army a hero leads for a hero player.</summary>
    private Army? CommandedArmy(int armyId, int playerId)
    {
        Army? army = ArmyById(armyId);
        if (army is null || !army.IsAlive || army.State == ArmyState.InBattle)
        {
            return null;
        }

        int hero = HeroOf(playerId);
        if (hero >= 0)
        {
            return army.General == hero ? army : null;
        }

        return army.Faction == playerId ? army : null;
    }

    private void AddArmy(ArmyPlacement placement)
    {
        int region = RegionIndexOf(placement.Region);
        var squads = new List<ArmySquad>(placement.Squads.Count);
        foreach (ArmySquad squad in placement.Squads)
        {
            if (squad.Count <= 0)
            {
                throw new ArgumentException($"Squad of {squad.Unit} has no soldiers.", nameof(placement));
            }

            _content.GetUnit(squad.Unit);
            squads.Add(squad.Full >= squad.Count ? squad : squad with { Full = squad.Count });
        }

        var army = new Army(_nextArmyId++, placement.Faction, _factions[placement.Faction].Culture, squads)
        {
            Node = region,
            EdgeFrom = region,
            Food = Fix64.FromInt(Math.Clamp(placement.FoodDays, 0, MaxFoodDays)),
            Morale = StartingMorale,
        };
        _armies.Add(army);
    }

    // A pursuit follows the column in front, even when retreat protection
    // lets a faster army pass through it. Leave the lead company free to
    // escape, turn or reach its town. A halt releases this pace immediately.
    private static readonly Fix64 PursuitInterval = EncounterDistance * Fix64.FromFraction(3, 4);

    private Fix64 PursuitStep(Army army, Fix64 step)
    {
        if (army.AtSea || ArmyById(army.Pursuing) is not
            { Node: < 0, State: ArmyState.Marching, AtSea: false } leader
            || army.EdgeFrom != leader.EdgeFrom || army.EdgeTo != leader.EdgeTo
            || (army.GraceTicks == 0 && leader.GraceTicks == 0)
            || leader.Progress < army.Progress)
            return step;

        // A loaded tie has no front file. Break a mutual pursuit by army
        // id so two companies cannot both wait for the other to move.
        if (leader.Progress == army.Progress && leader.Pursuing == army.Id && army.Id < leader.Id)
            return step;

        // Hold inside the ordinary engagement distance. Do not rewind a
        // closer save, grant extra speed or bypass CanFight on either side.
        var room = leader.Progress - army.Progress - PursuitInterval;
        return Fix64.Min(step, Fix64.Max(Fix64.Zero, room));
    }

    private void March(Army army)
    {
        if (army.Node >= 0)
        {
            if (army.Path.Count == 0)
            {
                army.State = ArmyState.Idle;
                return;
            }

            int next = army.Path[0];
            if (!IsLinked(army.Node, next) || !CanMarchSeasonalCrossing(army, army.Node, next)
                || !Embark(army, army.Node, next))
            {
                army.Path.Clear();
                army.State = ArmyState.Idle;
                return;
            }

            army.EdgeFrom = army.Node;
            army.EdgeTo = next;
            army.Node = -1;
            army.Progress = Fix64.Zero;
        }

        var step = MarchPerTick(army, army.EdgeFrom, army.EdgeTo);
        army.Progress += army.Pursuing >= 0 ? PursuitStep(army, step) : step;
        if (army.Progress >= LinkLength(army.EdgeFrom, army.EdgeTo))
        {
            army.Node = army.EdgeTo;
            army.Progress = Fix64.Zero;
            Disembark(army, army.Node);
            if (CharacterById(army.General) is { } general)
            {
                ReliefDeliveryArrived(general, army.Node);
            }

            if (army.Path.Count > 0 && army.Path[0] == army.EdgeTo)
            {
                army.Path.RemoveAt(0);
            }

            if (army.Path.Count == 0)
            {
                army.State = ArmyState.Idle;
                if (IsHero(army.General) && !_sea[army.EdgeFrom] && !_sea[army.Node] && _arrivalBeats.ContainsKey(army.Node))
                {
                    _sagaMarchArrivals.Add((army.General, army.Node));
                }
                if (CharacterById(army.General) is { } rider && ExplorerOf(rider.Id) is { } explorer)
                {
                    ConsiderCaptiveGuidance(rider, explorer, army.Node);
                }
            }
        }
    }

    private bool IsLinked(int from, int to)
    {
        return Array.IndexOf(_links[from], to) >= 0 || _seasonalCrossings.ContainsKey((from, to));
    }

    private void HourlyUpkeep()
    {
        Dictionary<int, int>? bannerBonuses = EquippedWarBannerBonuses();
        for (int i = 0; i < _armies.Count; i++)
        {
            Army army = _armies[i];
            if (!army.IsAlive)
            {
                continue;
            }

            if (army.State == ArmyState.Marching)
            {
                army.Fatigue = Fix64.Min(Fix64.FromInt(MaxFatigue), army.Fatigue + MarchFatiguePerHour);
            }
            else if (army.State == ArmyState.Idle)
            {
                army.Fatigue = RecoverArmyFatigue(army.Fatigue, 1);
                if (Resting(army))
                {
                    int bonus = bannerBonuses?.GetValueOrDefault(army.General) ?? 0;
                    Fix64 recovery = bonus == 0 ? RestMoralePerHour : RestMoralePerHour * Fix64.FromFraction(100 + bonus, 100);
                    army.Morale = Fix64.Min(Fix64.FromInt(MaxMorale), army.Morale + recovery);
                }
            }
        }
    }

    /// <summary>An army too small to take or hold ground that rests in a friendly region hands its men to the region as recruits.</summary>
    private void DisbandRemnants()
    {
        for (int i = 0; i < _armies.Count; i++)
        {
            Army army = _armies[i];
            if (!army.IsAlive || army.State != ArmyState.Idle || army.Node < 0 || army.Strength >= MinCaptureStrength
                || !AtHome(army) || HostileArmyAt(army.Node, army) || IsHero(army.General))
            {
                // A hero's remnant is theirs to keep; a free band is its captain's business.
                continue;
            }

            Disband(army);
        }
    }

    /// <summary>The army's men go into the region's recruits and the army is struck off.</summary>
    private void Disband(Army army)
    {
        _armyWithdrawals.Remove(army.Id);
        Character? captain = CharacterById(army.General);
        UnseatGeneral(army);
        int region = RegionOf(army);
        int returned = region >= 0 ? army.Strength : 0;
        if (region >= 0)
        {
            _regions[region].Recruits += returned;
        }

        army.Squads.Clear();
        army.State = ArmyState.Destroyed;
        army.Path.Clear();
        army.Pursuing = -1;
        army.Raiding = false;
        _events.Add(new CampaignEvent(Tick, CampaignEventKind.ArmyDisbanded, region, army.Id, -1, army.Faction, Amount: returned));
        ReleaseContract(army, captain);
    }

    private void DailyUpkeep()
    {
        Season? season = CurrentSeason;
        Fix64 harvest = season?.Harvest ?? Fix64.One;
        Fix64 ration = ArmyRation(season);
        for (int i = 0; i < _regions.Length; i++)
        {
            int max = FoodCap(i);
            int regrown = Math.Max(1, (Fix64.FromInt(Math.Max(1, max / 10)) * harvest).FloorToInt() * HardshipFood(i) / 100);
            _regions[i].Food = Math.Min(max, _regions[i].Food + regrown);
            if (_regions[i].Owner >= 0)
            {
                _regions[i].Recruits = Math.Min(RecruitCap(i), _regions[i].Recruits + RecruitsPerDay(i) * HardshipRecruits(i) / 100 * MemoryRecruits(i) / 100);
            }
        }
        MusterReliefShifts();

        for (int i = 0; i < _armies.Count; i++)
        {
            Army army = _armies[i];
            if (army.IsAlive && army.State == ArmyState.Idle && AtHome(army))
            {
                if (!army.Militia)
                {
                    Reinforce(army, _regions[army.Node]);
                }
            }
        }

        for (int i = 0; i < _armies.Count; i++)
        {
            Army army = _armies[i];
            if (!army.IsAlive)
            {
                continue;
            }

            int larder = AtHome(army) && army.State != ArmyState.InBattle ? army.Node : _anySea ? SupplyPort(army) : -1;
            if (larder >= 0)
            {
                // At home, or keeping station off an own harbour that sends out the victuals.
                int need = MaxFoodDays - army.Food.FloorToInt();
                int taken = Math.Clamp(Math.Min(need, _regions[larder].Food), 0, MaxFoodDays);
                _regions[larder].Food -= taken;
                army.Food += Fix64.FromInt(taken);
            }
            else
            {
                // Abroad, the court buys grain at its nearest own town's market and carts it to the camp.
                SupplyFromTown(army);
            }

            army.Food -= ration;
            if (army.Food.Sign >= 0)
            {
                continue;
            }

            army.Food = Fix64.Zero;
            army.Morale = Fix64.Max(Fix64.Zero, army.Morale - StarvationMoralePerDay);
            _events.Add(new CampaignEvent(Tick, CampaignEventKind.ArmyStarving, RegionOf(army), army.Id, -1, army.Faction));
            for (int s = army.Squads.Count - 1; s >= 0; s--)
            {
                ArmySquad squad = army.Squads[s];
                int lost = Math.Max(1, squad.Count / 20);
                int left = squad.Count - lost;
                if (left <= 0)
                {
                    army.Squads.RemoveAt(s);
                }
                else
                {
                    army.Squads[s] = squad.Shrunk(left);
                }
            }

            if (army.Squads.Count == 0)
            {
                Destroy(army);
            }
        }

        SeaDaily();
        RaidStanding();
        PeopleDaily(Day);
        DiplomacyDaily(Day);
        BandsDaily();
        ServiceDaily();
        CompanionsDaily();
        StoriesDaily();
        LegendsDaily();
        StorytellerDaily();
        ChainsDaily();
        NemesisDaily();
        OathsDaily();
        IntrigueDaily(Day);
        HouseMattersDaily();
        StratagemsDaily();
        FaithDaily();
        CultureDaily();
        StateDaily();
        RealmDaily();
        ManorDaily();
        TownDaily();
        CityDaily();
        TournamentDaily(Day);
        FestivalsDaily(Day);
        FeastsDaily(Day);
        HuntsDaily(Day);
        DojosDaily(Day + 1);
        DropDeadOwnersRoosters();
        ArtifactsDaily();
        MonstersDaily(Day);
        WantedDaily();
        HorsesDaily();
        RoadEventsDaily();
        LifeDaily();
        SoulsDaily();
        CommanderPracticeDaily();
        DailyNeeds();
        AgendaDaily();
        SagaDaily();
        WildsDaily();
    }

    /// <summary>
    /// A battle whose army starved, deserted or sank before it could be fought is a walkover: it is dropped and the side
    /// still standing is free to move again.
    /// </summary>
    private void DropLostBattles()
    {
        for (int i = _battles.Count - 1; i >= 0; i--)
        {
            PendingBattle battle = _battles[i];
            Army? a = ArmyById(battle.ArmyA);
            Army? b = ArmyById(battle.ArmyB);
            bool aStands = a is not null && a.IsAlive && a.Squads.Count > 0;
            bool bStands = b is not null && b.IsAlive && b.Squads.Count > 0;
            if (aStands && bStands)
            {
                continue;
            }

            _battles.RemoveAt(i);
            Army? standing = aStands ? a : bStands ? b : null;
            if (standing is not null && standing.State == ArmyState.InBattle)
            {
                standing.State = standing.Node >= 0 ? ArmyState.Idle : ArmyState.Marching;
            }

            _events.Add(new CampaignEvent(Tick, CampaignEventKind.BattleResolved, battle.Region, battle.ArmyA, battle.ArmyB, standing is null ? -1 : SideOf(standing)));
            BattleOnWays(battle.Region);
        }
    }

    private void DetectEncounters()
    {
        for (int i = 0; i < _armies.Count; i++)
        {
            Army a = _armies[i];
            if (!CanFight(a))
            {
                continue;
            }

            for (int j = i + 1; j < _armies.Count; j++)
            {
                Army b = _armies[j];
                if (!CanFight(b))
                {
                    continue;
                }

                int region = MeetingRegion(a, b);
                if (region < 0 || !Hostile(a, b))
                {
                    continue;
                }

                if (_sea[region] || (a.AtSea && b.AtSea))
                {
                    // Fleets fight it out on the water at once; no battlefield is laid out at sea.
                    NavalBattle(a, b, region);
                    if (!CanFight(a))
                    {
                        break;
                    }

                    continue;
                }

                a.State = ArmyState.InBattle;
                b.State = ArmyState.InBattle;
                var battle = new PendingBattle(_nextBattleId++, a.Id, b.Id, region, Tick);
                _battles.Add(battle);
                _events.Add(new CampaignEvent(Tick, CampaignEventKind.BattleOpened, region, a.Id, b.Id, -1));
                break;
            }
        }
    }

    private static bool CanFight(Army army) =>
        army.IsAlive && army.State != ArmyState.InBattle && army.GraceTicks == 0;

    /// <summary>Region where two armies stand on the same ground, or -1 when they do not.</summary>
    private int MeetingRegion(Army a, Army b)
    {
        if (a.Node >= 0 && b.Node >= 0)
        {
            return a.Node == b.Node ? a.Node : -1;
        }

        if (a.Node >= 0)
        {
            return AtNodeEnd(b, a.Node) ? a.Node : -1;
        }

        if (b.Node >= 0)
        {
            return AtNodeEnd(a, b.Node) ? b.Node : -1;
        }

        bool sameWay = a.EdgeFrom == b.EdgeFrom && a.EdgeTo == b.EdgeTo;
        bool opposite = a.EdgeFrom == b.EdgeTo && a.EdgeTo == b.EdgeFrom;
        if (!sameWay && !opposite)
        {
            return -1;
        }

        Fix64 other = sameWay ? b.Progress : LinkLength(a.EdgeFrom, a.EdgeTo) - b.Progress;
        return Fix64.Abs(a.Progress - other) < EncounterDistance ? RegionOf(a) : -1;
    }

    private bool AtNodeEnd(Army marching, int node)
    {
        if (marching.EdgeFrom == node)
        {
            return marching.Progress < EncounterDistance;
        }

        return marching.EdgeTo == node && LinkLength(marching.EdgeFrom, marching.EdgeTo) - marching.Progress < EncounterDistance;
    }

    private void IndexOccupiers()
    {
        // -1 means no qualifying side. -2 means the gate is contested.
        Array.Fill(_occupier, -1);
        foreach (Army army in _armies)
        {
            if (army.Node < 0 || !army.IsAlive || army.State == ArmyState.InBattle || army.Raiding
                || army.Strength < MinCaptureStrength)
            {
                continue;
            }

            int side = SideOf(army);
            if (side < 0)
            {
                continue;
            }

            ref int present = ref _occupier[army.Node];
            if (present == -1)
            {
                present = side;
            }
            else if (present != side)
            {
                present = -2;
            }
        }
    }

    private void UpdateCaptures()
    {
        IndexOccupiers();
        for (int r = 0; r < _regions.Length; r++)
        {
            if (_sea[r])
            {
                continue;
            }

            RegionState region = _regions[r];
            // An army left behind by a treaty (including a hired band) is not an occupier.
            // Clear stale progress even if a relief battle had suspended the siege.
            if (region.CaptureTicks > 0 && MayOccupy(region.CapturingFaction, region.Owner)
                && HasInterruptedSiege(r, region.CapturingFaction))
            {
                continue;
            }

            int faction = _occupier[r];
            if (!MayOccupy(faction, region.Owner))
            {
                region.CapturingFaction = -1;
                region.CaptureTicks = 0;
                continue;
            }

            if (region.CapturingFaction != faction)
            {
                region.CapturingFaction = faction;
                region.CaptureTicks = 0;
            }

            region.CaptureTicks++;
            if (region.CaptureTicks < CaptureTicksRequired(r))
            {
                continue;
            }

            RecordHearthCapture(r, faction);
            OnRegionCaptured(r, faction);
            region.Owner = faction;
            region.CapturingFaction = -1;
            region.CaptureTicks = 0;
            for (int i = 0; i < _armies.Count; i++)
            {
                Army army = _armies[i];
                if (army.IsAlive && army.Node == r && SideOf(army) == faction)
                {
                    army.Morale = Fix64.Min(Fix64.FromInt(MaxMorale), army.Morale + CaptureMorale);
                }
            }

            _events.Add(new CampaignEvent(Tick, CampaignEventKind.RegionCaptured, r, -1, -1, faction));
            // Changing ruler can alter contracts or forces at other gates during this same step.
            IndexOccupiers();
        }
    }

    private bool MayOccupy(int side, int owner) =>
        side >= 0 && (owner < 0 || side != owner && AtWar(side, owner));

    private bool HasInterruptedSiege(int region, int faction)
    {
        // Once the relief army engages, siege works already built stay in place until that battle is decided.
        foreach (PendingBattle battle in _battles)
        {
            if (battle.Region == region && CampaignBattles.AssaultOf(this, battle) is { } assault
                && ArmyById(assault.Attacker)?.Faction == faction)
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>Men a held region raises a day: one per thirty food, and a governor adds one per twenty points of governance.</summary>
    public int RecruitsPerDay(int region) => RealmRecruits(region, Math.Max(1, _regionData[region].Food / FoodPerRecruitPerDay) + (GovernorOf(region)?.Governance ?? 0) / 20);

    public int RecruitCap(int region) => Math.Max(RecruitsPerDay(region), _regionData[region].Food / 2);

    /// <summary>An army resting at home fills its blocks back toward their establishment from the region's recruits, first block first (never its circle or beasts).</summary>
    private void Reinforce(Army army, RegionState region)
    {
        if (_reinforcementPriorities.Count > 0 && region.Recruits > 0)
        {
            ReinforcePriorityFirst(army, region);
        }

        for (int s = 0; s < army.Squads.Count && region.Recruits > 0; s++)
        {
            FillRegularSquad(army, s, region);
        }
    }

    private int FillRegularSquad(Army army, int index, RegionState region)
    {
        ArmySquad squad = army.Squads[index];
        if (!CanRefill(squad))
        {
            // Mercenary bands, circles and beasts do not receive levies.
            return 0;
        }

        int taken = Math.Min(region.Recruits, squad.Full - squad.Count);
        region.Recruits -= taken;
        army.Squads[index] = squad with { Count = squad.Count + taken };
        return taken;
    }

    /// <summary>An uncontested army of at least <see cref="MinCaptureStrength"/> men needs one hour per wall level, and at least one hour, to take a region.</summary>
    /// <summary>
    /// When a hostile army stands idle in an owned region with no army of the owner's to meet it, the region's
    /// recruits (if <see cref="MilitiaMinimum"/> or more) take up arms as a militia army and the encounter follows.
    /// </summary>
    private void RaiseMilitia(int r)
    {
        RegionState region = _regions[r];
        int owner = region.Owner;
        if (owner < 0 || region.Recruits < MilitiaMinimum)
        {
            return;
        }

        bool intruder = false;
        for (int i = 0; i < _armies.Count; i++)
        {
            Army army = _armies[i];
            if (!army.IsAlive || army.Node != r)
            {
                continue;
            }

            if (SideOf(army) == owner)
            {
                // The court's own men, or a band in its pay, stand here: no need for the villagers to rise.
                return;
            }

            if (army.State == ArmyState.Idle && army.GraceTicks == 0 && army.Strength >= MinCaptureStrength && HostileToLand(army, owner))
            {
                intruder = true;
            }
        }

        if (!intruder)
        {
            return;
        }

        ContentId culture = _factions[owner].Culture;
        IReadOnlyList<UnitType> units = _content.UnitsOf(culture);
        UnitType? infantry = units.FirstOrDefault(u => u.Role == UnitRole.Infantry);
        UnitType? spear = units.FirstOrDefault(u => u.Role == UnitRole.Spear);
        var squads = new List<ArmySquad>();
        int men = region.Recruits;
        if (infantry is not null && spear is not null)
        {
            int spears = men * 2 / 5;
            squads.Add(new ArmySquad(infantry.Id, men - spears));
            if (spears > 0)
            {
                squads.Add(new ArmySquad(spear.Id, spears));
            }
        }
        else
        {
            UnitType? unit = infantry ?? spear ?? units.FirstOrDefault();
            if (unit is null)
            {
                return;
            }

            squads.Add(new ArmySquad(unit.Id, men));
        }

        var militia = new Army(_nextArmyId++, owner, culture, squads)
        {
            Node = r,
            EdgeFrom = r,
            Food = Fix64.FromInt(MaxFoodDays),
            Morale = StartingMorale,
            Militia = true,
        };
        _armies.Add(militia);
        region.Recruits = 0;
        _events.Add(new CampaignEvent(Tick, CampaignEventKind.MilitiaRaised, r, militia.Id, -1, owner));
    }

    public int CaptureTicksRequired(int region) => Math.Max(1, WallsOf(region)) * CaptureHoursPerWall * TicksPerHour;

    /// <summary>How many of an army's survivors were green before the battle: the veterans it is about to gain.</summary>
    private static int NewlySeasoned(Army army, IReadOnlyList<int> survivors)
    {
        int seasoned = 0;
        for (int s = 0; s < army.Squads.Count && s < survivors.Count; s++)
        {
            int left = Math.Clamp(survivors[s], 0, army.Squads[s].Count);
            seasoned += Math.Max(0, left - army.Squads[s].Veterans);
        }

        return seasoned;
    }

    private void ApplySurvivors(Army army, IReadOnlyList<int> survivors)
    {
        if (survivors.Count != army.Squads.Count)
        {
            throw new ArgumentException($"Army {army.Id} has {army.Squads.Count} squads but the outcome lists {survivors.Count}.");
        }

        for (int s = army.Squads.Count - 1; s >= 0; s--)
        {
            int left = Math.Clamp(survivors[s], 0, army.Squads[s].Count);
            if (left == 0)
            {
                if (army.Squads[s].Mercenary)
                {
                    BandFell(army, army.Squads[s]);
                }

                army.Squads.RemoveAt(s);
            }
            else
            {
                army.Squads[s] = army.Squads[s].Seasoned(left);
            }
        }

        if (army.Squads.Count == 0)
        {
            Destroy(army);
        }
    }

    private void Destroy(Army army)
    {
        _armyWithdrawals.Remove(army.Id);
        Character? captain = CharacterById(army.General);
        UnseatGeneral(army);
        army.State = ArmyState.Destroyed;
        army.Path.Clear();
        army.Pursuing = -1;
        army.Raiding = false;
        AddWeariness(SideOf(army), 8);
        _events.Add(new CampaignEvent(Tick, CampaignEventKind.ArmyDestroyed, RegionOf(army), army.Id, -1, army.Faction));
        ReleaseContract(army, captain);
    }

    /// <summary>A beaten army turns back along its link, or leaves for the nearest friendly neighbour.</summary>
    private void Retreat(Army army)
    {
        army.GraceTicks = RetreatGraceTicks;
        army.Pursuing = -1;
        army.Raiding = false;
        army.Path.Clear();
        if (army.Node < 0)
        {
            TurnAround(army);
            army.State = ArmyState.Marching;
            return;
        }

        int[] links = _links[army.Node];
        int fallback = -1;
        int side = SideOf(army);
        for (int k = 0; k < links.Length && side >= 0; k++)
        {
            if (_regions[links[k]].Owner == side)
            {
                fallback = links[k];
                break;
            }
        }

        if (fallback < 0)
        {
            for (int k = 0; k < links.Length; k++)
            {
                if (!HostileArmyAt(links[k], army) && (_sea[army.Node] || !_sea[links[k]]))
                {
                    // A beaten army ashore runs for the hills, not for the boats.
                    fallback = links[k];
                    break;
                }
            }
        }

        if (fallback < 0)
        {
            army.State = ArmyState.Idle;
            return;
        }

        army.Path.Add(fallback);
        army.State = ArmyState.Marching;
    }

    /// <summary>Gives an army a route to follow, turning it around on its link when the route leads back the way it came.</summary>
    private void SetPath(Army army, List<int> path)
    {
        army.Path.Clear();
        army.Path.AddRange(path);
        if (MarchTurnsBack(army, path))
        {
            TurnAround(army);
        }

        army.State = army.Node >= 0 && path.Count == 0 ? ArmyState.Idle : ArmyState.Marching;
    }

    /// <summary>
    /// Keeps a pursuing army on its quarry's heels: it heads for the region the quarry stands in or marches toward,
    /// re-planning only when that changes, and waits where the quarry is bound for. The chase ends when the quarry
    /// is gone, no longer hostile or out of reach; the encounter itself follows the ordinary rules.
    /// </summary>
    private void Chase(Army army)
    {
        Army? quarry = ArmyById(army.Pursuing);
        if (quarry is null || !quarry.IsAlive || !Hostile(army, quarry))
        {
            army.Pursuing = -1;
            return;
        }

        int goal = quarry.Node >= 0 ? quarry.Node : quarry.EdgeTo;
        int from = army.Node >= 0 ? army.Node : army.EdgeTo;
        if (from == goal)
        {
            if (army.Path.Count > 0 || army.Node >= 0 && army.State == ArmyState.Marching)
                SetPath(army, []);

            return;
        }

        if (army.Path.Count > 0 && army.Path[^1] == goal)
        {
            return;
        }

        List<int>? path = FindPath(army, from, goal);
        if (path is null)
        {
            army.Pursuing = -1;
            return;
        }

        SetPath(army, path);
    }

    /// <summary>Every raiding army takes its hourly share of the region it stands in.</summary>
    private void RaidUpkeep()
    {
        for (int i = 0; i < _armies.Count; i++)
        {
            Army army = _armies[i];
            if (army.IsAlive && army.Raiding)
            {
                Raid(army);
            }
        }
    }

    /// <summary>
    /// A raiding army carries off the region's food (filling its own stores; the rest spoils) and scatters a share of
    /// its recruits each hour, until the region has nothing left or changes hands.
    /// </summary>
    private void Raid(Army army)
    {
        if (army.Node < 0)
        {
            army.Raiding = false;
            return;
        }

        if (army.State != ArmyState.Idle)
        {
            return;
        }

        RegionState region = _regions[army.Node];
        if (!HostileToLand(army, region.Owner))
        {
            // Peace was made, or the band's contract ran out: the raid ends.
            army.Raiding = false;
            return;
        }

        int taken = Math.Min(region.Food, RaidFoodPerHour);
        region.Food -= taken;
        army.Food = Fix64.Min(Fix64.FromInt(MaxFoodDays), army.Food + Fix64.FromInt(taken));
        int fled = Math.Min(region.Recruits, Math.Max(region.Recruits > 0 ? 1 : 0, region.Recruits / RaidRecruitLossDivisor));
        region.Recruits -= fled;
        if (taken > 0)
        {
            army.Morale = Fix64.Min(Fix64.FromInt(MaxMorale), army.Morale + RaidMoralePerHour);
        }

        PlunderMarket(army);
        if (army.Outlaw && ValidFaction(region.Owner))
        {
            // Outlaws rob the holder's purse as well as the granary and carry the silver with them.
            int silver = Math.Min(_factions[region.Owner].Silver, OutlawSilverPerHour);
            _factions[region.Owner].Silver -= silver;
            army.Loot += silver;
        }

        if (region.Food == 0 && region.Recruits == 0)
        {
            army.Raiding = false;
            ChangeOpinion(region.Owner, SideOf(army), -8);
            _events.Add(new CampaignEvent(Tick, CampaignEventKind.RegionPlundered, army.Node, army.Id, -1, SideOf(army)));
        }
    }

    /// <summary>
    /// Marches one army's men into another standing in the same region: blocks of the same unit fill up to their
    /// establishment first and the rest join as new blocks. Food and morale are averaged by heads; the army that
    /// joined is struck off.
    /// </summary>
    private void Merge(Army source, Army into)
    {
        int joining = source.Strength;
        int standing = into.Strength;
        for (int s = 0; s < source.Squads.Count; s++)
        {
            ArmySquad squad = source.Squads[s];
            int left = squad.Count;
            for (int t = 0; t < into.Squads.Count && left > 0; t++)
            {
                ArmySquad block = into.Squads[t];
                if (block.Unit != squad.Unit || block.People != squad.People || block.Count >= block.Full)
                {
                    continue;
                }

                int taken = Math.Min(left, block.Full - block.Count);
                int seasoned = Math.Min(taken, squad.Veterans * taken / squad.Count);
                into.Squads[t] = block with { Count = block.Count + taken, Veterans = block.Veterans + seasoned };
                left -= taken;
            }

            if (left > 0)
            {
                into.Squads.Add(new ArmySquad(squad.Unit, left, left, squad.People, Math.Min(left, squad.Veterans)));
            }
        }

        int total = joining + standing;
        if (total > 0)
        {
            Fix64 heads = Fix64.FromInt(total);
            into.Food = Fix64.Min(Fix64.FromInt(MaxFoodDays), (into.Food * standing + source.Food * joining) / heads);
            into.Morale = (into.Morale * standing + source.Morale * joining) / heads;
            into.Fatigue = Fix64.Max(into.Fatigue, source.Fatigue);
        }

        int region = source.Node;
        into.Ships += source.Ships;
        source.Ships = 0;
        MergeGenerals(source, into);
        source.Squads.Clear();
        source.Path.Clear();
        source.Pursuing = -1;
        source.Raiding = false;
        _armyWithdrawals.Remove(source.Id);
        source.State = ArmyState.Destroyed;
        _events.Add(new CampaignEvent(Tick, CampaignEventKind.ArmyMerged, region, source.Id, into.Id, into.Faction));
    }

    /// <summary>Reverses an army on its link so it heads back where it came from.</summary>
    private void TurnAround(Army army)
    {
        Fix64 length = LinkLength(army.EdgeFrom, army.EdgeTo);
        (army.EdgeFrom, army.EdgeTo) = (army.EdgeTo, army.EdgeFrom);
        army.Progress = Fix64.Clamp(length - army.Progress, Fix64.Zero, length);
    }

    private bool HostileArmyAt(int region, Army army)
    {
        for (int i = 0; i < _armies.Count; i++)
        {
            Army other = _armies[i];
            if (other.IsAlive && other.Id != army.Id && other.Node == region && Hostile(other, army))
            {
                return true;
            }
        }

        return false;
    }
}
