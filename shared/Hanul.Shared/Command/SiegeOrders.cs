using Hanul.Sim.Battle;
using Hanul.Sim.Content;
using Hanul.Sim.Core;
using Hanul.Sim.Numerics;

namespace Hanul.Shared.Command;

public enum SiegeSector { North, Gate, South }

public enum SiegeOpeningKind { GateBreach, TowerDocking }

public enum SiegeReliefTiming { Unknown, BeforeOpening, NearOpening, AfterOpening }

public readonly record struct SiegeOpening(SiegeOpeningKind Kind, int Ticks)
{
    public int Seconds => Math.Max(1, (Ticks + SimClock.BattleTicksPerSecond - 1) / SimClock.BattleTicksPerSecond);

    public SiegeReliefTiming Compare(int reliefSeconds)
    {
        if (reliefSeconds <= 0)
            return SiegeReliefTiming.Unknown;

        long margin = MarginTicks(reliefSeconds);
        return margin > SimClock.BattleTicksPerSecond ? SiegeReliefTiming.BeforeOpening
            : margin < -SimClock.BattleTicksPerSecond ? SiegeReliefTiming.AfterOpening : SiegeReliefTiming.NearOpening;
    }

    /// <summary>Approximate seconds the reserve would gain before the opening, or lose afterward.</summary>
    public int MarginSeconds(int reliefSeconds)
    {
        long margin = MarginTicks(reliefSeconds);
        long seconds = (Math.Abs(margin) + SimClock.BattleTicksPerSecond / 2) / SimClock.BattleTicksPerSecond;
        return (int)(Math.Sign(margin) * seconds);
    }

    internal bool ReachedBy(int reliefSeconds) => reliefSeconds > 0 && MarginTicks(reliefSeconds) >= 0;

    private long MarginTicks(int reliefSeconds) => (long)Ticks - (long)reliefSeconds * SimClock.BattleTicksPerSecond;
}

public readonly record struct SiegeReliefRisk(SiegeSector Sector, int DefendersLeft, int Attackers);
public readonly record struct SiegeReliefNeed(SiegeSector Sector, SiegeOpening? Opening, int CommittedSeconds = -1)
{
    public bool RequireAdditionalDefenders { get; init; }
    public int OpeningShortfall { get; init; }
    public int RemainingShortfall { get; init; }

    internal int ShortfallAfter(SiegeReliefDispatch option) => Opening is { } deadline && deadline.ReachedBy(option.Seconds)
        ? Math.Max(0, OpeningShortfall - option.Squad.Alive) : OpeningShortfall;

    internal bool Accepts(BattleWorld world, SiegeReliefDispatch option) =>
        (CommittedSeconds <= 0 || option.Seconds <= CommittedSeconds - 2 || ShortfallAfter(option) < OpeningShortfall)
        && (!RequireAdditionalDefenders || !SiegeOrders.CanHoldReliefPost(world, Sector, option.Squad.Anchor));
}
public readonly record struct SiegeReliefDispatch(Squad Squad, SiegeSector Sector, FixVec2 Post, int Seconds);
public readonly record struct SiegeReliefCommitment(Squad Squad, FixVec2 Post, int Seconds, bool Marching, bool ReinforcesWall)
{
    public int? LeavesWallAt { get; init; }
}
public readonly record struct SiegeReliefCoverage(int Holding, int Needed, int Incoming, int CoveredSeconds)
{
    public int? OpeningShortfall { get; init; }
    public int Outgoing { get; init; }
    public int? LosesCoverageAt { get; init; }
    public int Shortfall => Math.Max(0, Needed - Holding);
    public int RemainingShortfall => Math.Max(0, Needed - (Holding + Incoming - Outgoing));
}
public readonly record struct SiegeSplitRelief(SiegeReliefDispatch First, SiegeReliefDispatch Second);
public readonly record struct SiegeReliefCoverageChange(SiegeReliefCoverage Before, SiegeReliefCoverage After);
public readonly record struct SiegeReliefExchange(SiegeReliefDispatch ToSelectedWall, SiegeReliefDispatch ToOriginalWall,
    int SelectedWallBefore, int OriginalWallBefore, SiegeReliefCoverageChange SelectedCoverage,
    SiegeReliefCoverageChange OriginalCoverage);

public readonly record struct SiegeInteriorBlock(SiegeReliefDispatch Dispatch, SiegeInteriorThreat Threat,
    Fix64? EnemyTravel, bool DeeperPost)
{
    public int? EnemySeconds => EnemyTravel is { } travel ? Fix64.Ceiling(travel).FloorToInt() : null;
    public SiegeReliefTiming Timing => SiegeOrders.CompareInteriorArrival(EnemyTravel, Dispatch.Seconds);
}
public readonly record struct SiegeInteriorThreat(int SquadId, SiegeSector Sector, FixVec2 Post)
{
    public bool HasMoved(SiegeSector sector, FixVec2 previousPost) =>
        Sector != sector || FixVec2.DistanceSquared(previousPost, Post) > Fix64.FromInt(36);
}

/// <summary>A usable crossing for a formation outside, with separate times for staging and entering.</summary>
public readonly record struct SiegeAssaultFallback(SiegeSector Sector, SiegeEngine? Engine, FixVec2 Approach,
    Fix64 ApproachSeconds, Fix64 EntrySeconds, Fix64 LaneFreeSeconds, int VisibleDefendersAtEntry);
public readonly record struct SiegeAssaultRace(Fix64 AttackSeconds, Fix64? GuardSeconds, int VisibleDefendersAtEntry)
{
    public bool GuardFirst => GuardSeconds is { } arrival && arrival + Fix64.One < AttackSeconds;
    public bool AttackFirst => GuardSeconds is { } arrival && AttackSeconds + Fix64.One < arrival;
}
public enum SiegeBridgeheadDirection { Forward, North, South }

public readonly record struct SiegeWallLanding(FixVec2 InsideEdge, FixVec2 Landing, int FriendlySquads, int VisibleDefenders);

public readonly record struct SiegeBridgeheadAdvance(Squad Squad, FixVec2 Destination, Fix64 Seconds)
{
    public IReadOnlyList<FixVec2> Path { get; init; } = [];
}

public sealed record SiegeBridgeheadRoute(SiegeBridgeheadDirection Direction, IReadOnlyList<SiegeBridgeheadAdvance> Advances,
    int VisibleDefenders)
{
    public int Seconds => Advances.Count == 0 ? 0 : Math.Max(1, Fix64.Ceiling(Advances.Max(advance => advance.Seconds)).FloorToInt());
}

public readonly record struct SiegePressure(int Attackers, int Defenders, int Intruders, bool Open, SiegeEngine? ThreateningEngine)
{
    public bool Critical => Intruders > 0 || ThreateningEngine?.State == SiegeEngineState.Docked
        || (Open && Attackers > 0) || Attackers > Defenders;

    /// <summary>Ranks simultaneous threats using only visible pressure and troops already on station.</summary>
    public int Urgency => 3 * Intruders + 2 * Math.Max(0, Attackers - Defenders)
        + (Open && Attackers > 0 ? 12 : 0)
        + (ThreateningEngine?.State == SiegeEngineState.Docked ? 8 : ThreateningEngine is not null ? 4 : 0);
}

/// <summary>Projects visible forces onto the wall and provides destinations for the player's siege orders.</summary>
public static class SiegeOrders
{
    /// <summary>When the main visible engine will open its passage if it keeps working unopposed.</summary>
    public static SiegeOpening? EstimateOpening(BattleWorld world, SiegePressure pressure, List<FixVec2> route)
    {
        // A ladder elsewhere in the sector does not mean this tower is already connected.
        if (pressure.Intruders > 0 || pressure.ThreateningEngine is not { } engine)
            return null;

        if (engine.Kind == SiegeEngineKind.Ram && engine.State == SiegeEngineState.Docked)
            return world.PreviewRamBreachTicks(engine) is int ticks ? new(SiegeOpeningKind.GateBreach, ticks) : null;

        if (engine.State != SiegeEngineState.Moving || world.IsEngineContested(engine)
            || !world.PreviewEngineTravel(engine, engine.Dock.Y.FloorToInt(), route, out Fix64 seconds))
            return null;

        int approach = Fix64.Ceiling(seconds * SimClock.BattleTicksPerSecond).FloorToInt();
        return engine.Kind switch
        {
            SiegeEngineKind.Ram when world.PreviewRamBreachTicks(engine, approach) is int breach =>
                new(SiegeOpeningKind.GateBreach, breach),
            SiegeEngineKind.Tower => new(SiegeOpeningKind.TowerDocking, Math.Max(1, approach)),
            _ => null,
        };
    }

    public static int DefencePriority(SiegePressure pressure, SiegeOpening? opening, int scheduledSeconds, bool posted)
    {
        const int urgentWindow = 12;
        return !posted && opening is { Seconds: <= urgentWindow } deadline
            && deadline.Compare(scheduledSeconds) != SiegeReliefTiming.BeforeOpening
            ? pressure.Urgency + 4 + (urgentWindow - deadline.Seconds) / 2
            : pressure.Urgency;
    }

    /// <summary>A threatened sector needs a reserve when none is posted and scheduled help would arrive late.</summary>
    public static SiegeReliefNeed? UrgentReliefNeed(SiegeSector sector, SiegePressure pressure, SiegeOpening? opening,
        int committedSeconds, bool posted, int? openingShortfall = null)
    {
        if (posted || !(pressure.Critical || opening is { Seconds: <= 12 }))
            return null;

        bool alreadyBreached = pressure.Intruders > 0 || pressure.Open && pressure.Attackers > 0;
        return committedSeconds <= 0 || (alreadyBreached && committedSeconds > 2)
            || openingShortfall is > 0 || opening?.Compare(committedSeconds) == SiegeReliefTiming.AfterOpening
            ? new SiegeReliefNeed(sector, opening, committedSeconds) { OpeningShortfall = openingShortfall ?? 0 } : null;
    }

    /// <summary>Allow a reserve to follow a new crossing in the same broad section of wall.</summary>
    public static bool CanShiftReliefPost(BattleWorld world, SiegeSector sector, FixVec2 from, FixVec2 to) =>
        Fix64.Abs(to.Y - from.Y) >= Fix64.FromInt(6)
        && (ThreateningEngine(world, sector) is not null || world.Squads.Any(enemy => ThreatIn(world, enemy, sector)));

    public static SiegeSector SectorOf(BattleWorld world, FixVec2 point)
    {
        int row = point.Y.FloorToInt();
        int face = world.WallFaceX(row);
        if (face >= 0 && world.Field.At(face, row) == Ground.Gate)
        {
            return SiegeSector.Gate;
        }

        return point.Y < world.GateCentre.Y ? SiegeSector.North : SiegeSector.South;
    }

    public static int GateWidth(BattleWorld world)
    {
        int x = world.GateCentre.X.FloorToInt();
        int centre = world.GateCentre.Y.FloorToInt();
        if (!world.IsSiege || world.Field.At(x, centre) != Ground.Gate)
        {
            return 0;
        }

        int north = centre;
        while (north > 0 && world.Field.At(x, north - 1) == Ground.Gate)
        {
            north--;
        }

        int south = centre;
        while (south + 1 < world.FieldSize && world.Field.At(x, south + 1) == Ground.Gate)
        {
            south++;
        }

        return south - north + 1;
    }

    public static int? PosternIn(BattleWorld world, SiegeSector sector)
    {
        int gate = world.GateCentre.Y.FloorToInt();
        foreach (int row in world.PosternRows)
        {
            if (sector == (row < gate ? SiegeSector.North : SiegeSector.South))
            {
                return row;
            }
        }

        return null;
    }

    public static FixVec2 Post(BattleWorld world, SiegeSector sector, int depth = 5)
    {
        int offset = sector == SiegeSector.North ? -17 : sector == SiegeSector.South ? 17 : 0;
        return world.GateCentre + FixVec2.FromInts(depth, offset);
    }

    public static FixVec2 ReinforcementPost(BattleWorld world, SiegeSector sector, int depth)
    {
        Squad? leadingThreat = world.Squads.Where(s => AtWall(world, s) && SectorOf(world, s.Anchor) == sector)
            .OrderByDescending(s => OnOrInsideWall(world, s.Anchor)).ThenByDescending(s => s.Alive).FirstOrDefault();
        FixVec2 post = Post(world, sector, depth);
        if (leadingThreat is not null && OnOrInsideWall(world, leadingThreat.Anchor))
        {
            return new FixVec2(post.X, leadingThreat.Anchor.Y);
        }

        if (sector == SiegeSector.Gate && world.OpenGatePressureRow() is int gateRow)
        {
            return new FixVec2(post.X, Fix64.FromInt(gateRow));
        }

        SiegeEngine? threat = ThreateningEngine(world, sector);
        return new FixVec2(post.X, threat?.Dock.Y ?? leadingThreat?.Anchor.Y ?? post.Y);
    }

    /// <summary>A line ahead of visible enemies already well past the wall, separate from the crossing guard.</summary>
    public static SiegeInteriorThreat? InteriorThreatIn(BattleWorld world, SiegeSector sector)
    {
        foreach (Squad enemy in world.Squads.Where(enemy => enemy.Side == 0 && !enemy.Hidden && enemy.IsFighting
            && SectorOf(world, enemy.Anchor) == sector).OrderByDescending(enemy => enemy.Alive)
            .ThenByDescending(enemy => enemy.Anchor.X).ThenBy(enemy => enemy.Id))
        {
            if (InteriorThreat(world, enemy.Id) is { } threat)
                return threat;
        }
        return null;
    }

    public static SiegeInteriorThreat? InteriorThreat(BattleWorld world, int squadId)
    {
        if ((uint)squadId >= (uint)world.Squads.Count || world.Squads[squadId] is not { Side: 0, IsFighting: true, Hidden: false } enemy
            || !world.InsideWalls(enemy.Anchor)
            || enemy.Anchor.X < Fix64.FromInt(world.WallInsideX(enemy.Anchor.Y.FloorToInt()) + 12))
            return null;

        int x = Math.Min(world.FieldSize - 2, Math.Max(enemy.Anchor.X.FloorToInt() + 4, world.GateCentre.X.FloorToInt() + 21));
        FixVec2 post = new(Fix64.FromInt(x), enemy.Anchor.Y);
        return post.X > enemy.Anchor.X && world.InsideWalls(post) && world.GroundAt(post) != Ground.Cliff
            ? new SiegeInteriorThreat(squadId, SectorOf(world, post), post) : null;
    }

    /// <summary>Finds the first squad that can cover the interior without opening a crossing behind it.</summary>
    public static SiegeReliefDispatch? PlanInteriorRelief(BattleWorld world, SiegeSector sector, FixVec2 post,
        IReadOnlyList<SiegePressure> pressure, IEnumerable<Squad> candidates, IReadOnlyList<(Squad Squad, FixVec2 Post)> leaving,
        bool reposition = false)
    {
        foreach (var (squad, travel) in RankedReserves(world, post, counter: reposition, candidates.Where(squad => InGarrison(world, squad))))
        {
            if (!ReserveDepartureRisk(world, squad, post, pressure, leaving).HasValue
                && !NeededAtOpenCrossing(world, squad, post, leaving))
                return new SiegeReliefDispatch(squad, sector, post, Math.Max(1, Fix64.Ceiling(travel).FloorToInt()));
        }
        return null;
    }

    /// <summary>Prefer the nearest post a reserve can reach before the visible advance. If none can be won cleanly, keep the nearest possible position.</summary>
    public static SiegeInteriorBlock? PlanInteriorBlock(BattleWorld world, SiegeInteriorThreat threat,
        IReadOnlyList<SiegePressure> pressure, IEnumerable<Squad> candidates, IReadOnlyList<(Squad Squad, FixVec2 Post)> leaving,
        bool reposition = false)
    {
        Squad[] reserves = candidates.ToArray();
        if (reserves.Length == 0)
            return null;

        Squad[] approaching = world.Squads.Where(enemy => enemy.Side == 0 && enemy.IsFighting && !enemy.Hidden
            && world.InsideWalls(enemy.Anchor) && Fix64.Abs(enemy.Anchor.Y - threat.Post.Y) <= Fix64.FromInt(12)).ToArray();
        var route = new List<FixVec2>();
        SiegeInteriorBlock? nearest = null;
        foreach (int depth in new[] { 0, 6, 12 })
        {
            FixVec2 post = threat.Post + FixVec2.FromInts(depth, 0);
            if (post.X >= Fix64.FromInt(world.FieldSize - 1) || !world.InsideWalls(post) || world.GroundAt(post) == Ground.Cliff
                || PlanInteriorRelief(world, threat.Sector, post, pressure, reserves, leaving, reposition) is not { } dispatch)
                continue;

            Fix64 enemyTravel = Fix64.MaxValue;
            foreach (Squad enemy in approaching)
            {
                if (enemy.Anchor.X >= post.X)
                {
                    enemyTravel = Fix64.Zero;
                    break;
                }

                world.PreviewMarchRoute(enemy, post, route);
                if (route.Count > 0 && route[^1] == post && route.All(world.InsideWalls))
                    enemyTravel = Fix64.Min(enemyTravel, world.SiegeReinforcementTravelSeconds(enemy, post, plannedRoute: route));
            }

            var block = new SiegeInteriorBlock(dispatch, threat, enemyTravel < Fix64.MaxValue ? enemyTravel : null, depth > 0);
            nearest ??= block;
            if (block.Timing == SiegeReliefTiming.BeforeOpening)
                return block;
        }

        return nearest;
    }

    /// <summary>Finds a second line when an exposed crossing is likely to open before relief reaches it.</summary>
    public static SiegeReliefDispatch? PlanFallbackRelief(BattleWorld world, SiegeSector sector, SiegeOpening? opening,
        int wallArrival, IReadOnlyList<SiegePressure> pressure, IEnumerable<Squad> candidates,
        IReadOnlyList<(Squad Squad, FixVec2 Post)> leaving)
    {
        const int minimumLead = 2;
        SiegePressure current = pressure[(int)sector];
        bool imminent = opening is { Seconds: <= 12 } forecast
            && (wallArrival < 0 || forecast.Compare(wallArrival) == SiegeReliefTiming.AfterOpening);
        if (!world.IsSiege || !imminent && !(current.Open && current.Attackers > 0)
            || InteriorThreatIn(world, sector).HasValue)
            return null;

        int row = ReinforcementPost(world, sector, depth: 0).Y.FloorToInt();
        int depth = Math.Max(world.WallInsideX(row) + 14, world.GateCentre.X.FloorToInt() + 21);
        if (depth >= world.FieldSize - 1)
            return null;

        FixVec2 post = FixVec2.FromInts(depth, row);
        if (!world.InsideWalls(post) || world.GroundAt(post) == Ground.Cliff)
            return null;

        SiegeReliefDispatch? fallback = PlanInteriorRelief(world, sector, post, pressure,
            candidates.Where(squad => FixVec2.DistanceSquared(squad.Anchor, post) > Fix64.One), leaving);
        return fallback is { } plan && (wallArrival < 0 || plan.Seconds <= wallArrival - minimumLead)
            ? plan : null;
    }

    public static SiegeReliefTiming CompareInteriorArrival(Fix64? enemyTravel, int reliefSeconds) =>
        enemyTravel is not { } arrival ? SiegeReliefTiming.Unknown
        : arrival == Fix64.Zero || arrival + Fix64.One < Fix64.FromInt(reliefSeconds) ? SiegeReliefTiming.AfterOpening
        : arrival > Fix64.FromInt(reliefSeconds + 1) ? SiegeReliefTiming.BeforeOpening : SiegeReliefTiming.NearOpening;

    /// <summary>Estimates when a visible attacker in the threatened sector could reach the inner line.</summary>
    public static Fix64? ForecastEnemyArrivalAtFallback(BattleWorld world, SiegeReliefDispatch fallback, List<FixVec2> route)
    {
        Fix64 earliest = Fix64.MaxValue;
        foreach (Squad enemy in world.Squads)
        {
            if (!AtWall(world, enemy) || SectorOf(world, enemy.Anchor) != fallback.Sector)
                continue;

            FixVec2 from = enemy.Anchor;
            Fix64 arrival = Fix64.Zero;
            if (world.OutsideSiegeWall(from))
            {
                if (ForecastAssaultLanding(world, fallback.Sector, enemy, route) is not { } landing)
                    continue;
                (from, arrival) = landing;
            }
            if (!world.InsideWalls(from))
                continue;
            if (from.X >= fallback.Post.X && Fix64.Abs(from.Y - fallback.Post.Y) <= Fix64.FromInt(12))
            {
                earliest = Fix64.Min(earliest, arrival);
                continue;
            }

            world.PreviewMarchRoute(enemy, from, fallback.Post, route);
            if (route.Count == 0 || route[^1] != fallback.Post || !route.All(world.InsideWalls))
                continue;
            Fix64 advance = world.SiegeReinforcementTravelSeconds(enemy, fallback.Post, plannedRoute: route, origin: from);
            if (advance < Fix64.MaxValue)
                earliest = Fix64.Min(earliest, arrival + advance);
        }
        return earliest == Fix64.MaxValue ? null : earliest;
    }

    private static bool NeededAtOpenCrossing(BattleWorld world, Squad guard, FixVec2 post,
        IReadOnlyList<(Squad Squad, FixVec2 Post)> leaving)
    {
        // The interior threat may be on a different row from the crossing that it came through.
        IEnumerable<int> rows = world.Engines
            .Where(engine => engine.Kind != SiegeEngineKind.Ram && engine.State == SiegeEngineState.Docked
                && engine.Stands && !engine.HasReleasedApproach)
            .Select(engine => engine.Dock.Y.FloorToInt());
        if (!world.GateStands)
            rows = rows.Prepend(world.GateAssaultRow(guard.Anchor, Array.Empty<int>()));

        foreach (int row in rows)
        {
            FixVec2 opening = FixVec2.FromInts(world.WallInsideX(row), row);
            if (!Near(guard.Anchor) || Near(post))
                continue;
            int attackers = world.Squads.Where(squad => squad.Side == 0 && squad.IsFighting && !squad.Hidden && Near(squad.Anchor))
                .Sum(squad => squad.Alive);
            if (attackers == 0)
                continue;
            int remaining = world.Squads.Where(squad => squad.Id != guard.Id && squad.IsFighting && squad.Side == 1
                && OnOrInsideWall(world, squad.Anchor) && Near(squad.Anchor)
                && !leaving.Any(move => move.Squad.Id == squad.Id && !Near(move.Post))).Sum(squad => squad.Alive);
            if (remaining < attackers)
                return true;

            bool Near(FixVec2 point) => FixVec2.DistanceSquared(point, opening) <= Fix64.FromInt(13 * 13);
        }
        return false;
    }

    public static SiegeEngine? ThreateningEngine(BattleWorld world, SiegeSector sector) => sector == SiegeSector.Gate
        ? world.GateRamThreat()
        : WallEngines(world, sector).Where(world.TowerThreatensWall)
            .OrderBy(e => e.State != SiegeEngineState.Docked)
            .ThenBy(e => FixVec2.DistanceSquared(e.Position, e.Dock)).FirstOrDefault();

    public static SiegePressure[] Inspect(BattleWorld world)
    {
        var attackers = new int[3];
        var defenders = new int[3];
        var intruders = new int[3];
        var defendedRows = new Fix64[3];
        for (int i = 0; i < defendedRows.Length; i++)
        {
            defendedRows[i] = ReinforcementPost(world, (SiegeSector)i, depth: 0).Y;
        }

        foreach (Squad squad in world.Squads)
        {
            if (!squad.IsFighting || (squad.Side == 0 && squad.Hidden))
            {
                continue;
            }

            int sector = (int)SectorOf(world, squad.Anchor);
            if (AtWall(world, squad))
            {
                attackers[sector] += squad.Alive;
                if (OnOrInsideWall(world, squad.Anchor))
                {
                    intruders[sector] += squad.Alive;
                }
            }
            else if (squad.Side == 1 && CoversWall(world, squad.Anchor, defendedRows[sector]))
            {
                defenders[sector] += squad.Alive;
            }
        }

        SiegePressure[] sectors = new SiegePressure[3];
        for (int i = 0; i < sectors.Length; i++)
        {
            SiegeSector sector = (SiegeSector)i;
            bool open = sector == SiegeSector.Gate
                ? !world.GateStands
                : WallEngines(world, sector).Any(e => e.State == SiegeEngineState.Docked);
            sectors[i] = new SiegePressure(attackers[i], defenders[i], intruders[i], open, ThreateningEngine(world, sector));
        }

        return sectors;
    }

    /// <summary>Estimates when enough steady defenders will hold the threatened part of this wall.</summary>
    public static SiegeReliefCoverage ForecastReliefCoverage(BattleWorld world, SiegeSector sector, SiegePressure pressure,
        IReadOnlyDictionary<int, SiegeReliefCommitment> commitments, SiegeReliefCommitment? reassignment = null,
        SiegeReliefCommitment? secondReassignment = null, SiegeOpening? opening = null)
    {
        Fix64 row = ReinforcementPost(world, sector, depth: 0).Y;
        int holding = 0;
        var changes = new List<(int Seconds, int Troops)>();
        foreach (Squad squad in world.Squads)
        {
            if (squad.Side != 1 || squad.State != SquadState.Steady || squad.Alive <= 0)
                continue;

            bool committed = commitments.TryGetValue(squad.Id, out SiegeReliefCommitment order);
            if (reassignment is { } changed && changed.Squad.Id == squad.Id)
            {
                order = changed;
                committed = true;
            }
            else if (secondReassignment is { } second && second.Squad.Id == squad.Id)
            {
                order = second;
                committed = true;
            }
            bool covers = SectorOf(world, squad.Anchor) == sector && CoversWall(world, squad.Anchor, row);
            bool coversAfterMarch = committed && SectorOf(world, order.Post) == sector && CoversWall(world, order.Post, row);
            if (covers && (!order.Marching || coversAfterMarch) && (order.LeavesWallAt != 0 || coversAfterMarch))
            {
                holding += squad.Alive;
                if (!coversAfterMarch && order.LeavesWallAt is > 0 and int leaves)
                    changes.Add((leaves, -squad.Alive));
            }
            else if (coversAfterMarch && order.ReinforcesWall && order.Seconds > 0)
                changes.Add((order.Seconds, squad.Alive));
        }

        int needed = Math.Max(1, pressure.Attackers);
        int coveredAt = holding >= needed ? 0 : -1;
        int incoming = 0, outgoing = 0, atOpening = holding, projected = holding;
        int? losesCoverageAt = null;
        // Troops can take over a post in the same second the old guard leaves.
        foreach (var exchange in changes.GroupBy(change => change.Seconds).OrderBy(group => group.Key))
        {
            int net = 0;
            foreach (var change in exchange)
            {
                net += change.Troops;
                incoming += Math.Max(0, change.Troops);
                outgoing += Math.Max(0, -change.Troops);
            }
            projected += net;
            if (opening is { } forecast && forecast.ReachedBy(exchange.Key))
                atOpening += net;
            if (coveredAt < 0 && projected >= needed)
                coveredAt = exchange.Key;
            else if (coveredAt >= 0 && projected < needed)
            {
                losesCoverageAt ??= exchange.Key;
                coveredAt = -1;
            }
        }
        return new SiegeReliefCoverage(holding, needed, incoming, coveredAt)
        {
            OpeningShortfall = opening.HasValue ? Math.Max(0, needed - atOpening) : null,
            Outgoing = outgoing,
            LosesCoverageAt = losesCoverageAt,
        };
    }

    /// <summary>Reports the exposed sector if withdrawing this squad takes needed defenders off the wall.</summary>
    public static SiegeReliefRisk? ReserveDepartureRisk(BattleWorld world, Squad squad, FixVec2 destination,
        IReadOnlyList<SiegePressure> pressure, IEnumerable<(Squad Squad, FixVec2 Post)>? leaving = null,
        Func<Squad, bool>? staying = null)
    {
        if (!world.IsSiege || squad.Side != 1 || !squad.IsFighting)
            return null;

        SiegeSector sector = SectorOf(world, squad.Anchor);
        SiegePressure current = pressure[(int)sector];
        if (current.Attackers == 0 && current.ThreateningEngine is null)
            return null;

        Fix64 row = ReinforcementPost(world, sector, depth: 0).Y;
        if (!CoversWall(world, squad.Anchor, row)
            || (SectorOf(world, destination) == sector && CoversWall(world, destination, row)))
            return null;

        if (staying is not null)
            return HandoffDepartureRisk(world, squad, sector, current, staying);

        int departing = leaving?.Where(move => move.Squad.Id != squad.Id && move.Squad.Side == 1 && move.Squad.IsFighting
            && SectorOf(world, move.Squad.Anchor) == sector && CoversWall(world, move.Squad.Anchor, row)
            && (SectorOf(world, move.Post) != sector || !CoversWall(world, move.Post, row)))
            .Sum(move => move.Squad.Alive) ?? 0;
        int left = Math.Max(0, current.Defenders - squad.Alive - departing);
        return left < current.Attackers || left == 0 ? new SiegeReliefRisk(sector, left, current.Attackers) : null;
    }

    /// <summary>Only steady troops assigned to stay and already at the wall can take over a posted guard's duty.</summary>
    public static SiegeReliefRisk? HandoffDepartureRisk(BattleWorld world, Squad guard, SiegeSector sector,
        SiegePressure pressure, Func<Squad, bool> staying)
    {
        Fix64 row = ReinforcementPost(world, sector, depth: 0).Y;
        int ready = world.Squads.Where(squad => squad.Id != guard.Id && squad.Side == 1 && squad.State == SquadState.Steady
            && squad.Alive > 0 && SectorOf(world, squad.Anchor) == sector && CoversWall(world, squad.Anchor, row) && staying(squad))
            .Sum(squad => squad.Alive);
        return ready < Math.Max(1, pressure.Attackers) ? new SiegeReliefRisk(sector, ready, pressure.Attackers) : null;
    }

    /// <summary>An incoming squad must be marching to the threatened part of the wall and close the current shortfall.</summary>
    public static bool CanCoverReserveTransfer(BattleWorld world, SiegeReliefRisk risk, Squad replacement, FixVec2 post)
    {
        if (!InGarrison(world, replacement) || replacement.State != SquadState.Steady || !CanHoldReliefPost(world, risk.Sector, post))
            return false;

        Fix64 row = ReinforcementPost(world, risk.Sector, depth: 0).Y;
        return !CoversWall(world, replacement.Anchor, row)
            && risk.DefendersLeft + replacement.Alive >= Math.Max(1, risk.Attackers);
    }

    /// <summary>Checks a committed replacement without counting soldiers already covering the wall twice.</summary>
    public static bool CanFinishReserveTransfer(BattleWorld world, SiegeReliefRisk risk, Squad replacement, FixVec2 post,
        bool? alreadyCounted = null)
    {
        if (!InGarrison(world, replacement) || replacement.State != SquadState.Steady || !CanHoldReliefPost(world, risk.Sector, post))
            return false;

        Fix64 row = ReinforcementPost(world, risk.Sector, depth: 0).Y;
        int incoming = (alreadyCounted ?? CoversWall(world, replacement.Anchor, row)) ? 0 : replacement.Alive;
        return risk.DefendersLeft + incoming >= Math.Max(1, risk.Attackers);
    }

    /// <summary>Finds a fresh relief formation that can cover the outgoing guard without leaving another wall short.</summary>
    public static SiegeReliefDispatch? PlanReliefReplacement(BattleWorld world, SiegeReliefRisk risk,
        IReadOnlyList<SiegePressure> pressure, Func<Squad, bool> available, IReadOnlyList<(Squad Squad, FixVec2 Post)> leaving)
    {
        FixVec2 post = ReinforcementPost(world, risk.Sector, 5);
        return PlanWallRelief(world, risk.Sector, pressure,
            squad => available(squad) && CanCoverReserveTransfer(world, risk, squad, post), leaving);
    }

    /// <summary>Time to reach the next sector if the replacement can take position on schedule.</summary>
    public static int ReliefHandoffArrival(int replacementSeconds, int travelSeconds) =>
        replacementSeconds < 0 || travelSeconds <= 0 ? -1 : (int)Math.Min(int.MaxValue, (long)replacementSeconds + travelSeconds);

    public static bool CanHoldReliefPost(BattleWorld world, SiegeSector sector, FixVec2 post) =>
        SectorOf(world, post) == sector && CoversWall(world, post, ReinforcementPost(world, sector, depth: 0).Y);

    private static bool CoversWall(BattleWorld world, FixVec2 position, Fix64 row) =>
        OnOrInsideWall(world, position) && position.X <= world.GateCentre.X + Fix64.FromInt(20)
        && Fix64.Abs(position.Y - row) <= Fix64.FromInt(13);

    public static IEnumerable<SiegeEngine> WallEngines(BattleWorld world, SiegeSector sector) =>
        world.Engines.Where(e => e.Stands && e.Kind != SiegeEngineKind.Ram
            && !e.HasReleasedApproach && SectorOf(world, e.Dock) == sector);

    public static SiegeEngine? WallEngineFor(BattleWorld world, SiegeSector sector, Squad squad) =>
        WallEngines(world, sector).OrderBy(engine => engine.State != SiegeEngineState.Docked)
            .ThenBy(engine => FixVec2.DistanceSquared(squad.Anchor, engine.Dock)).FirstOrDefault();

    /// <summary>Estimates entry time and the number of visible defenders that can meet the formation there.</summary>
    public static SiegeAssaultRace? ForecastAssaultRace(BattleWorld world, SiegeSector sector, Squad squad,
        IReadOnlyList<SiegeGuardMarch> marches, List<FixVec2> route) =>
        ForecastAssaultLanding(world, sector, squad, route) is { } landing
            ? ForecastVisibleEntryDefenders(world, landing.Post.Y.FloorToInt(), landing.Seconds, marches) : null;

    private static (FixVec2 Post, Fix64 Seconds)? ForecastAssaultLanding(BattleWorld world, SiegeSector sector, Squad squad,
        List<FixVec2> route)
    {
        if (squad.Side != 0 || !squad.IsFighting || !world.OutsideSiegeWall(squad.Anchor)
            || world.SquadHasTroopsOnSiegeWall(squad))
            return null;

        UnitType unit = world.UnitTypeOf(squad);
        bool gate = sector == SiegeSector.Gate;
        if (gate ? !CanStormGate(world, unit) : !CanClimb(unit))
            return null;

        SiegeEngine? engine = gate ? world.GateRamThreat() : WallEngineFor(world, sector, squad);
        if (!gate && engine is null)
            return null;

        int row = gate ? world.GateAssaultRow(squad.Anchor, Array.Empty<int>()) : engine!.Dock.Y.FloorToInt();
        bool open = gate ? !world.GateStands : engine!.State == SiegeEngineState.Docked;
        Fix64 ready = Fix64.Zero;
        if (!open)
        {
            if (EstimateOpening(world, new SiegePressure(0, 0, 0, false, engine), route) is not { } opening)
                return null;
            ready = Fix64.FromFraction(opening.Ticks, SimClock.BattleTicksPerSecond);
        }

        FixVec2 staging = Staging(world, row);
        if (!world.OutsideSiegeWall(staging))
            return null;
        world.PreviewMarchRoute(squad, staging, route);
        if (squad.Anchor != staging && (route.Count == 0 || route[^1] != staging))
            return null;

        Fix64 approach = world.SiegeReinforcementTravelSeconds(squad, staging, plannedRoute: route);
        int inside = world.WallInsideX(row);
        if (inside < 0 || approach == Fix64.MaxValue)
            return null;
        FixVec2 landing = new(Fix64.FromInt(inside + 3), staging.Y);
        if (!world.InsideWalls(landing))
            return null;

        Fix64 crossing = world.SiegeCrossingSeconds(squad, staging, landing.X, gate ? null : engine);
        if (crossing == Fix64.MaxValue)
            return null;

        return (landing, Fix64.Max(ready, approach) + crossing);
    }

    private static SiegeAssaultRace ForecastVisibleEntryDefenders(BattleWorld world, int row, Fix64 attackSeconds,
        IReadOnlyList<SiegeGuardMarch> marches)
    {
        FixVec2 wall = new(world.GateCentre.X, Fix64.FromInt(row));
        var (guards, firstRelief) = world.SiegeEntryDefendersAt(wall, attackSeconds, marches);
        return new SiegeAssaultRace(attackSeconds, firstRelief, guards);
    }

    public static bool CanClimb(UnitType unit) =>
        (unit.Traits & (UnitTraits.Mounted | UnitTraits.Elephant | UnitTraits.Giant)) == 0;

    public static bool CanStormGate(BattleWorld world, UnitType unit) => !world.GateStands
        || (!unit.Stats.IsRanged && ((unit.Traits & UnitTraits.Mounted) == 0
            || (unit.Traits & (UnitTraits.Elephant | UnitTraits.Giant)) != 0));

    /// <summary>Align outside the chosen opening, then cross straight and leave space behind the gate.</summary>
    public static (int Row, QueuedStep[] Steps) GateEntry(BattleWorld world, Squad squad, IReadOnlyList<int> assignedRows, int depth)
    {
        int row = world.Field.At(squad.Anchor) == Ground.Gate ? squad.Anchor.Y.FloorToInt()
            : world.GateAssaultRow(squad.Anchor, assignedRows);
        Fix64 y = Fix64.FromInt(row) + Fix64.Half;
        int rear = Math.Max(world.WallInsideX(row) + 3, world.GateCentre.X.FloorToInt() + depth);
        QueuedStep landing = QueuedStep.MoveTo(new FixVec2(Fix64.FromInt(rear), y));
        Fix64 front = Fix64.FromInt(Math.Max(0, world.WallFaceX(row) - 2)) + Fix64.Half;
        if (!world.OutsideSiegeWall(squad.Anchor) || (squad.Anchor.Y.FloorToInt() == row && squad.Anchor.X >= front))
        {
            return (row, new[] { landing });
        }

        QueuedStep align = QueuedStep.MoveTo(new FixVec2(front, y));
        return (row, new[] { align, landing });
    }

    public static FixVec2 Staging(BattleWorld world, SiegeEngine engine, Fix64 setback = default) =>
        Staging(world, engine.Dock.Y.FloorToInt(), setback);

    public static FixVec2 Staging(BattleWorld world, int row, Fix64 setback = default)
    {
        Fix64 x = Fix64.Max(Fix64.One, Fix64.FromInt(world.WallFaceX(row) - 3) - setback);
        return new FixVec2(x, Fix64.FromInt(row) + Fix64.Half);
    }

    public static FixVec2 Landing(BattleWorld world, SiegeEngine engine) => Landing(world, engine.Dock.Y.FloorToInt());

    public static FixVec2 Landing(BattleWorld world, int row) =>
        new(Post(world, SiegeSector.Gate).X, Fix64.FromInt(row) + Fix64.Half);

    public static SiegeWallLanding InspectWallLanding(BattleWorld world, int row)
    {
        FixVec2 landing = Landing(world, row);
        var edge = new FixVec2(Fix64.FromInt(world.WallInsideX(row)) + Fix64.Half, landing.Y);
        FixVec2[] route = [landing];
        int friendly = 0, defenders = 0;
        foreach (Squad squad in world.Squads)
        {
            if (squad.Side == 0 && squad.IsFighting && world.InsideWalls(squad.Anchor)
                && FixVec2.DistanceToSegmentSquared(squad.Anchor, edge, landing) <= Fix64.FromInt(16))
            {
                friendly++;
            }
            else if (world.BridgeheadThreatensRoute(squad, edge, route, out _))
            {
                defenders += squad.Alive;
            }
        }
        return new SiegeWallLanding(edge, landing, friendly, defenders);
    }

    public static bool AtBridgehead(BattleWorld world, Squad squad, SiegeSector sector)
    {
        int row = squad.Anchor.Y.FloorToInt();
        int inner = world.WallInsideX(row);
        int depth = squad.Anchor.X.FloorToInt() - inner;
        return world.IsSiege && squad.Side == 0 && inner >= 0 && depth is >= 1 and <= 9
            && SectorOf(world, squad.Anchor) == sector && world.SquadFullyInsideWalls(squad);
    }

    /// <summary>Move fully landed formations clear of the crossing without sending them back out through the gate.</summary>
    public static List<SiegeBridgeheadAdvance> PlanBridgeheadAdvance(BattleWorld world, SiegeSector sector,
        IEnumerable<Squad> candidates, List<FixVec2> route) =>
        PlanBridgeheadRoute(world, sector, candidates, route).Advances.ToList();

    public static SiegeBridgeheadRoute PlanBridgeheadRoute(BattleWorld world, SiegeSector sector,
        IEnumerable<Squad> candidates, List<FixVec2> route, SiegeBridgeheadDirection direction = SiegeBridgeheadDirection.Forward)
    {
        var plans = new List<SiegeBridgeheadAdvance>();
        var covering = new HashSet<int>();
        ReadOnlySpan<int> offsets = direction switch
        {
            SiegeBridgeheadDirection.North => [-8, -12, -6],
            SiegeBridgeheadDirection.South => [8, 12, 6],
            _ => [0, -4, 4, -8, 8],
        };
        foreach (Squad squad in candidates.Where(squad => AtBridgehead(world, squad, sector)).OrderBy(squad => squad.Id))
        {
            int row = squad.Anchor.Y.FloorToInt();
            foreach (int offset in offsets)
            {
                int targetRow = row + offset;
                int inner = world.WallInsideX(targetRow);
                if (inner < 0)
                    continue;

                int x = Math.Max(squad.Anchor.X.FloorToInt() + 6, inner + 15);
                FixVec2 destination = new(Fix64.FromInt(x), Fix64.FromInt(targetRow) + Fix64.Half);
                if (x >= world.FieldSize - 1 || !world.InsideWalls(destination) || world.GroundAt(destination) == Ground.Cliff
                    || direction == SiegeBridgeheadDirection.Forward && SectorOf(world, destination) != sector
                    || plans.Any(plan => FixVec2.DistanceSquared(plan.Destination, destination) < Fix64.FromInt(16)))
                    continue;

                world.PreviewMarchRoute(squad, destination, route);
                if (route.Count == 0 || route[^1] != destination || route.Any(point => !world.InsideWalls(point)))
                    continue;

                Fix64 seconds = world.SiegeReinforcementTravelSeconds(squad, destination, plannedRoute: route);
                if (seconds < Fix64.MaxValue)
                {
                    plans.Add(new SiegeBridgeheadAdvance(squad, destination, seconds) { Path = route.ToArray() });
                    foreach (Squad guard in world.Squads)
                    {
                        if (world.BridgeheadThreatensRoute(guard, squad.Anchor, route, out _))
                            covering.Add(guard.Id);
                    }
                    break;
                }
            }
        }
        return new SiegeBridgeheadRoute(direction, plans, covering.Sum(id => world.Squads[id].Alive));
    }

    /// <summary>Time for the front rank to traverse only the wall section, at its current formation pace.</summary>
    public static Fix64? EstimateTowerCrossingSeconds(BattleWorld world, Squad squad, int row, bool damaged)
    {
        UnitType unit = world.UnitTypeOf(squad);
        int width = world.WallInsideX(row) - world.WallFaceX(row);
        if (!CanClimb(unit) || width <= 0)
        {
            return null;
        }

        Fix64 speed = unit.Stats.Speed * SiegeRules.TowerWallPace(damaged)
            * WeatherRules.SpeedFactor(world.Weather, mounted: false) * Flanking.SpeedFactor(squad.Formation);
        return speed > Fix64.Zero ? Fix64.FromInt(width) / speed : null;
    }

    public static bool InGarrison(BattleWorld world, Squad squad) =>
        squad.Side == 1 && squad.IsFighting && world.InsideWalls(squad.Anchor) && !world.UnitTypeOf(squad).Stats.IsRanged;

    public static IEnumerable<Squad> Reserves(BattleWorld world) => AvailableReserves(world)
        .OrderByDescending(s => s.Anchor.X).ThenByDescending(s => s.Morale);

    private static IEnumerable<Squad> AvailableReserves(BattleWorld world) => world.Squads
        .Where(s => InGarrison(world, s) && s.Order == SquadOrderKind.Hold && s != world.GateBraceBuilder
            && !world.Squads.Any(foe => ThreatIn(world, foe, SectorOf(world, s.Anchor))
                && FixVec2.DistanceSquared(foe.Anchor, s.Anchor) <= Fix64.FromInt(64)));

    /// <summary>Ranks available reserves by estimated travel time to the post.</summary>
    public static IEnumerable<Squad> ReservesFor(BattleWorld world, FixVec2 post, bool counter) =>
        RankedReserves(world, post, counter, AvailableReserves(world)).Select(candidate => candidate.Squad);

    private static IEnumerable<(Squad Squad, Fix64 Travel)> RankedReserves(BattleWorld world, FixVec2 post,
        bool counter, IEnumerable<Squad> reserves)
    {
        var route = new List<FixVec2>();
        var ranked = new List<(Squad Squad, Fix64 Travel)>();
        foreach (Squad squad in reserves)
        {
            if (!counter && FixVec2.DistanceSquared(squad.Anchor, post) <= Fix64.FromInt(9))
                continue;

            world.PreviewMarchRoute(squad, post, route);
            if (route.Count == 0 || route[^1] != post)
                continue;

            Fix64 travel = world.SiegeReinforcementTravelSeconds(squad, post, plannedRoute: route);
            if (travel < Fix64.MaxValue)
                ranked.Add((squad, travel));
        }

        return ranked.OrderBy(candidate => candidate.Travel)
            .ThenByDescending(candidate => candidate.Squad.Alive)
            .ThenByDescending(candidate => candidate.Squad.Morale)
            .ThenBy(candidate => candidate.Squad.Id);
    }

    /// <summary>Finds the quickest reserve that can reinforce a sector without exposing its previous post.</summary>
    public static SiegeReliefDispatch? PlanWallRelief(BattleWorld world, SiegeSector sector,
        IReadOnlyList<SiegePressure> pressure, Func<Squad, bool> available, IReadOnlyList<(Squad Squad, FixVec2 Post)> leaving) =>
        PlanWallRelief(world, new SiegeReliefNeed(sector, null), pressure, available, leaving);

    public static SiegeReliefDispatch? PlanWallRelief(BattleWorld world, SiegeReliefNeed need,
        IReadOnlyList<SiegePressure> pressure, Func<Squad, bool> available, IReadOnlyList<(Squad Squad, FixVec2 Post)> leaving)
    {
        return WallReliefOptions(world, need.Sector, pressure, AvailableReserves(world).Where(available), leaving)
            .Where(option => need.Accepts(world, option)).OrderBy(need.ShortfallAfter)
            .ThenBy(option => option.Squad.Alive < need.RemainingShortfall)
            .Select(option => (SiegeReliefDispatch?)option).FirstOrDefault();
    }

    private static IEnumerable<SiegeReliefDispatch> WallReliefOptions(BattleWorld world, SiegeSector sector,
        IReadOnlyList<SiegePressure> pressure, IEnumerable<Squad> reserves, IReadOnlyList<(Squad Squad, FixVec2 Post)> leaving)
    {
        FixVec2 post = ReinforcementPost(world, sector, 5);
        foreach (var (squad, travel) in RankedReserves(world, post, counter: false, reserves))
        {
            if (!ReserveDepartureRisk(world, squad, post, pressure, leaving).HasValue)
                yield return new SiegeReliefDispatch(squad, sector, post, Math.Max(1, Fix64.Ceiling(travel).FloorToInt()));
        }
    }

    /// <summary>Exchange two marching reserves when it improves the selected wall's arrival while preserving support at the other wall.</summary>
    public static SiegeReliefExchange? PlanReliefExchange(BattleWorld world, SiegeReliefDispatch current,
        SiegeSector target, IEnumerable<SiegeReliefDispatch> marching, IReadOnlyList<SiegePressure> pressure,
        IReadOnlyList<SiegeOpening?> openings, IReadOnlyList<(Squad Squad, FixVec2 Post)> leaving,
        IReadOnlyDictionary<int, SiegeReliefCommitment> commitments)
    {
        if (current.Sector == target || !Eligible(current)
            || !(pressure[(int)target].Critical || openings[(int)target] is { Seconds: <= 12 }))
            return null;

        SiegePressure original = pressure[(int)current.Sector];
        SiegePressure selected = pressure[(int)target];
        SiegeOpening? sourceOpening = openings[(int)current.Sector];
        SiegeOpening? targetOpening = openings[(int)target];
        SiegeReliefCoverage sourceBefore = ForecastReliefCoverage(world, current.Sector, original, commitments, opening: sourceOpening);
        SiegeReliefCoverage targetBefore = ForecastReliefCoverage(world, target, selected, commitments, opening: targetOpening);
        if (targetBefore.CoveredSeconds == 0)
            return null;

        SiegeReliefExchange? best = null;
        var route = new List<FixVec2>();
        foreach (SiegeReliefDispatch other in marching)
        {
            if (other.Sector != target || other.Squad.Id == current.Squad.Id || !Eligible(other))
                continue;

            int targetEta = MarchSeconds(current.Squad, other.Post);
            int originalEta = MarchSeconds(other.Squad, current.Post);
            if (targetEta <= 0 || originalEta <= 0)
                continue;

            var toTarget = new SiegeReliefCommitment(current.Squad, other.Post, targetEta, Marching: true, ReinforcesWall: true);
            var toSource = new SiegeReliefCommitment(other.Squad, current.Post, originalEta, Marching: true, ReinforcesWall: true);
            SiegeReliefCoverage targetAfter = ForecastReliefCoverage(world, target, selected, commitments, toTarget, toSource, targetOpening);
            SiegeReliefCoverage sourceAfter = ForecastReliefCoverage(world, current.Sector, original, commitments, toTarget, toSource, sourceOpening);
            int gain = targetBefore.CoveredSeconds > 0 && targetAfter.CoveredSeconds >= 0
                ? targetBefore.CoveredSeconds - targetAfter.CoveredSeconds : other.Seconds - targetEta;
            bool reducesShortfall = targetAfter.RemainingShortfall < targetBefore.RemainingShortfall
                || targetAfter.OpeningShortfall < targetBefore.OpeningShortfall;
            if (targetAfter.RemainingShortfall > targetBefore.RemainingShortfall || targetAfter.OpeningShortfall > targetBefore.OpeningShortfall
                || gain < 2 && !(gain >= 0 && reducesShortfall))
                continue;

            bool sourceThreatened = original.Attackers > 0 || original.ThreateningEngine is not null || sourceOpening.HasValue;
            if (sourceThreatened && (sourceAfter.RemainingShortfall > sourceBefore.RemainingShortfall
                || sourceAfter.OpeningShortfall > sourceBefore.OpeningShortfall))
                continue;

            int delay = sourceBefore.CoveredSeconds >= 0 && sourceAfter.CoveredSeconds >= 0
                ? sourceAfter.CoveredSeconds - sourceBefore.CoveredSeconds : originalEta - current.Seconds;
            if (sourceThreatened && delay > 0 && (delay >= gain
                || (original.Critical || sourceOpening.HasValue)
                    && sourceOpening?.Compare(sourceAfter.CoveredSeconds) != SiegeReliefTiming.BeforeOpening))
                continue;

            var updated = leaving.Where(move => move.Squad.Id != current.Squad.Id && move.Squad.Id != other.Squad.Id)
                .Append((current.Squad, other.Post)).Append((other.Squad, current.Post)).ToArray();
            if (ReserveDepartureRisk(world, current.Squad, other.Post, pressure, updated).HasValue
                || ReserveDepartureRisk(world, other.Squad, current.Post, pressure, updated).HasValue)
                continue;

            var option = new SiegeReliefExchange(new(current.Squad, target, other.Post, targetEta),
                new(other.Squad, current.Sector, current.Post, originalEta),
                other.Seconds, current.Seconds, new(targetBefore, targetAfter), new(sourceBefore, sourceAfter));
            if (best is { } previous && Priority(option).CompareTo(Priority(previous)) >= 0)
                continue;

            best = option;
        }

        return best;

        static (int OpeningShortfall, int Shortfall, int SelectedEta, int OriginalEta, int Id) Priority(SiegeReliefExchange plan) =>
            (plan.SelectedCoverage.After.OpeningShortfall ?? 0, plan.SelectedCoverage.After.RemainingShortfall,
                plan.SelectedCoverage.After.CoveredSeconds >= 0 ? plan.SelectedCoverage.After.CoveredSeconds : plan.ToSelectedWall.Seconds,
                plan.OriginalCoverage.After.CoveredSeconds >= 0 ? plan.OriginalCoverage.After.CoveredSeconds : plan.ToOriginalWall.Seconds,
                plan.ToOriginalWall.Squad.Id);

        bool Eligible(SiegeReliefDispatch order) => order.Seconds > 0 && order.Squad.State == SquadState.Steady
            && InGarrison(world, order.Squad) && CanHoldReliefPost(world, order.Sector, order.Post)
            && FixVec2.DistanceSquared(order.Squad.Anchor, order.Post) > Fix64.FromFraction(1, 16);

        int MarchSeconds(Squad squad, FixVec2 post)
        {
            if (FixVec2.DistanceSquared(squad.Anchor, post) <= Fix64.FromFraction(1, 16))
                return 1;

            world.PreviewMarchRoute(squad, post, route);
            if (route.Count == 0 || route[^1] != post)
                return -1;

            Fix64 time = world.SiegeReinforcementTravelSeconds(squad, post, plannedRoute: route);
            return time == Fix64.MaxValue ? -1 : Math.Max(1, Fix64.Ceiling(time).FloorToInt());
        }
    }

    /// <summary>Finds two distinct reserves that can reach the given posts without stripping a threatened wall.</summary>
    public static SiegeSplitRelief? PlanSplitRelief(BattleWorld world, SiegeReliefNeed first, SiegeReliefNeed second,
        IReadOnlyList<SiegePressure> pressure, Func<Squad, bool> available, IReadOnlyList<(Squad Squad, FixVec2 Post)> leaving)
    {
        var plan = PlanJointRelief(world, [first, second], pressure, available, leaving);
        return plan.Count == 2 ? new SiegeSplitRelief(plan[0], plan[1]) : null;
    }

    /// <summary>Reinforces all requested sectors if possible, otherwise the first feasible pair in priority order.</summary>
    public static IReadOnlyList<SiegeReliefDispatch> PlanJointRelief(BattleWorld world, IReadOnlyList<SiegeReliefNeed> needs,
        IReadOnlyList<SiegePressure> pressure, Func<Squad, bool> available, IReadOnlyList<(Squad Squad, FixVec2 Post)> leaving) =>
        JointReliefOptions(world, needs, pressure, available, leaving, allPairs: false).FirstOrDefault() ?? [];

    /// <summary>Returns the full relief plan, or one safe assignment for each feasible pair in priority order.</summary>
    public static IReadOnlyList<SiegeReliefDispatch[]> JointReliefOptions(BattleWorld world, IReadOnlyList<SiegeReliefNeed> needs,
        IReadOnlyList<SiegePressure> pressure, Func<Squad, bool> available, IReadOnlyList<(Squad Squad, FixVec2 Post)> leaving) =>
        JointReliefOptions(world, needs, pressure, available, leaving, allPairs: true);

    private static IReadOnlyList<SiegeReliefDispatch[]> JointReliefOptions(BattleWorld world, IReadOnlyList<SiegeReliefNeed> needs,
        IReadOnlyList<SiegePressure> pressure, Func<Squad, bool> available, IReadOnlyList<(Squad Squad, FixVec2 Post)> leaving, bool allPairs)
    {
        if (needs.Count is < 2 or > 3 || needs.Select(need => need.Sector).Distinct().Count() != needs.Count)
            return [];

        Squad[] reserves = AvailableReserves(world).Where(available).ToArray();
        if (reserves.Length < 2)
            return [];

        SiegeReliefDispatch[][] options = needs.Select(need =>
            WallReliefOptions(world, need.Sector, pressure, reserves, leaving)
                .Where(option => need.Accepts(world, option)).OrderBy(need.ShortfallAfter).ToArray()).ToArray();
        if (needs.Count == 3 && reserves.Length >= 3 && Assign([0, 1, 2]) is { } full)
            return [full];

        var pairs = new List<SiegeReliefDispatch[]>(3);
        for (int first = 0; first < needs.Count - 1; first++)
        {
            for (int second = first + 1; second < needs.Count; second++)
            {
                if (Assign([first, second]) is not { } pair)
                    continue;
                if (!allPairs)
                    return [pair];
                pairs.Add(pair);
            }
        }

        return pairs;

        SiegeReliefDispatch[]? Assign(int[] sectors)
        {
            if (sectors.Any(index => options[index].Length == 0))
                return null;

            var departures = new List<(Squad Squad, FixVec2 Post)>(leaving);
            var chosen = new SiegeReliefDispatch[sectors.Length];
            SiegeReliefDispatch[]? best = null;
            var bestScore = (First: (int.MaxValue, 0), Second: (0, 0), Third: (0, 0), LastArrival: 0, Total: 0);
            Search(0, ((0, 0), (0, 0), (0, 0), 0, 0));
            return best;

            void Search(int depth, ((int Gap, int Delay) First, (int Gap, int Delay) Second,
                (int Gap, int Delay) Third, int LastArrival, int Total) score)
            {
                if (depth == chosen.Length)
                {
                    best = (SiegeReliefDispatch[])chosen.Clone();
                    bestScore = score;
                    return;
                }

                int sector = sectors[depth];
                foreach (SiegeReliefDispatch candidate in options[sector])
                {
                    var next = score;
                    SiegeReliefNeed need = needs[sector];
                    var arrival = (need.ShortfallAfter(candidate), Delay(need, candidate.Seconds));
                    switch (depth)
                    {
                        case 0: next.First = arrival; break;
                        case 1: next.Second = arrival; break;
                        default: next.Third = arrival; break;
                    }
                    next.LastArrival = Math.Max(next.LastArrival, candidate.Seconds);
                    next.Total += candidate.Seconds;
                    // Unassigned sectors can only increase this lower bound.
                    if (next.CompareTo(bestScore) >= 0)
                        break;

                    bool used = false;
                    for (int i = 0; i < depth; i++)
                        used |= chosen[i].Squad.Id == candidate.Squad.Id;
                    if (used || ReserveDepartureRisk(world, candidate.Squad, candidate.Post, pressure, departures).HasValue)
                        continue;

                    chosen[depth] = candidate;
                    departures.Add((candidate.Squad, candidate.Post));
                    Search(depth + 1, next);
                    departures.RemoveAt(departures.Count - 1);
                }
            }
        }

        int Delay(SiegeReliefNeed need, int seconds)
        {
            SiegePressure sector = pressure[(int)need.Sector];
            if (sector.Intruders > 0 || (sector.Open && sector.Attackers > 0))
                return seconds;
            return need.Opening is { } deadline ? Math.Max(0, seconds - deadline.Seconds) : 0;
        }
    }

    /// <summary>Prefer lighter resistance among similarly quick entries, or the nearest staging point when holding outside.</summary>
    public static SiegeAssaultFallback? FindAssaultFallback(BattleWorld world, Squad squad, List<FixVec2> route,
        bool entryHeld = false, IReadOnlyDictionary<int, Fix64>? laneAvailability = null,
        IReadOnlyList<SiegeGuardMarch>? guardMarches = null)
    {
        if (!world.IsSiege || squad.Side != 0 || !squad.IsFighting || !world.OutsideSiegeWall(squad.Anchor)
            || world.SquadHasTroopsOnSiegeWall(squad))
            return null;

        var options = new List<SiegeAssaultFallback>();
        if (!entryHeld && guardMarches is null)
        {
            var observed = new List<SiegeGuardMarch>();
            world.ObserveSiegeGuardMarches(observed);
            guardMarches = observed;
        }

        if (!world.GateStands)
        {
            int row = world.GateAssaultRow(squad.Anchor, Array.Empty<int>());
            FixVec2 approach = Staging(world, row);
            if (!entryHeld)
            {
                var gate = GateEntry(world, squad, [], depth: 7);
                approach = gate.Steps.Length > 1 ? gate.Steps[0].Target : squad.Anchor;
            }
            Consider(row, approach, SiegeSector.Gate, null);
        }

        if (CanClimb(world.UnitTypeOf(squad)))
        {
            foreach (SiegeEngine engine in world.Engines)
            {
                if (!engine.Stands || engine.Kind == SiegeEngineKind.Ram || engine.State != SiegeEngineState.Docked
                    || engine.HasReleasedApproach || engine.Hp <= 0)
                    continue;

                Consider(engine.Dock.Y.FloorToInt(), Staging(world, engine), SectorOf(world, engine.Dock), engine);
            }
        }

        if (options.Count == 0)
            return null;
        if (entryHeld)
            return options.MinBy(option => option.ApproachSeconds);

        Fix64 latestComparable = options.Min(option => option.EntrySeconds) + Fix64.FromInt(4);
        return options.Where(option => option.EntrySeconds <= latestComparable)
            .OrderBy(option => option.VisibleDefendersAtEntry).ThenBy(option => option.EntrySeconds).First();

        void Consider(int row, FixVec2 approach, SiegeSector sector, SiegeEngine? engine)
        {
            if (!world.OutsideSiegeWall(approach) || world.GroundAt(approach) == Ground.Cliff)
                return;

            Fix64 available = engine is null ? Fix64.Zero : laneAvailability?.GetValueOrDefault(row, Fix64.Zero) ?? Fix64.Zero;
            if (!entryHeld && available == Fix64.MaxValue)
                return;

            Fix64 travel = Fix64.Zero;
            if (squad.Anchor != approach)
            {
                world.PreviewMarchRoute(squad, approach, route);
                if (route.Count == 0 || route[^1] != approach)
                    return;
                travel = world.SiegeReinforcementTravelSeconds(squad, approach, plannedRoute: route);
            }
            int inside = world.WallInsideX(row);
            if (inside < 0 || travel == Fix64.MaxValue)
                return;

            Fix64 start = Fix64.Max(available, travel);
            FixVec2 crossingStart = new(approach.X, Fix64.FromInt(row) + Fix64.Half);
            Fix64 crossing = world.SiegeCrossingSeconds(squad, crossingStart, Fix64.FromInt(inside) + Fix64.Half, engine);
            if (crossing == Fix64.MaxValue)
                return;
            Fix64 laneFree = engine is null ? Fix64.Zero
                : start + world.SiegeCrossingSeconds(squad, crossingStart, Landing(world, engine).X, engine);
            Fix64 entry = start + crossing;
            int defenders = entryHeld ? 0 : ForecastVisibleEntryDefenders(world, row, entry, guardMarches!).VisibleDefendersAtEntry;
            options.Add(new SiegeAssaultFallback(sector, engine, approach, travel, entry, laneFree, defenders));
        }
    }

    public static bool ThreatIn(BattleWorld world, Squad enemy, SiegeSector sector) =>
        enemy.Side == 0 && enemy.IsFighting && !enemy.Hidden && SectorOf(world, enemy.Anchor) == sector
        && enemy.Anchor.X >= world.GateCentre.X - Fix64.FromInt(18)
        && (OnOrInsideWall(world, enemy.Anchor) || (sector == SiegeSector.Gate && !world.GateStands));

    private static bool OnOrInsideWall(BattleWorld world, FixVec2 at) =>
        world.InsideWalls(at) || world.GroundAt(at) == Ground.Wall;

    private static bool AtWall(BattleWorld world, Squad squad) =>
        squad.Side == 0 && squad.IsFighting && !squad.Hidden
        && squad.Anchor.X >= Fix64.FromInt(world.WallFaceX(squad.Anchor.Y.FloorToInt()) - 24);
}
