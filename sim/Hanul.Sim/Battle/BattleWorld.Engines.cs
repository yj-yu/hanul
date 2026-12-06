using Hanul.Sim.Content;
using Hanul.Sim.Core;
using Hanul.Sim.Hashing;
using Hanul.Sim.Numerics;
using Hanul.Sim.Serialization;

namespace Hanul.Sim.Battle;

/// <summary>The siege engines of an assault: placing them, pushing them to the wall, what they do there and how they die.</summary>
public sealed partial class BattleWorld
{
    private static readonly Fix64 EngineAlignmentTolerance = Fix64.FromFraction(1, 16);
    private static readonly Fix64 HackRadiusSquared = SiegeRules.HackRadius * SiegeRules.HackRadius;
    private static readonly Fix64 MobileEngineWorkRadiusSquared = Fix64.FromInt(9);
    private static readonly Fix64 DemolitionAssemblyRadiusSquared = Fix64.FromInt(25);
    private static readonly Fix64 EngineShotImpactRadiusSquared = Fix64.FromFraction(25, 4);
    private static readonly Fix64 EngineWarningRadiusSquared = Fix64.FromInt(18 * 18);
    private const uint EngineShotSnapshotTag = 0x544F4853; // SHOT
    private const int EngineWithdrawalDistance = 22;
    private const int EngineWithdrawalSearchRadius = 8;

    private readonly List<SiegeEngine> _engines;
    private EngineRoutes? _engineRoutes;
    private readonly int[] _posternRows;

    /// <summary>The besiegers' engines, in id order; empty in a field battle or an assault without a kit.</summary>
    public IReadOnlyList<SiegeEngine> Engines => _engines;

    /// <summary>The unopposed ram closest to reaching the intact gate, once it is near enough to threaten it.</summary>
    public SiegeEngine? GateRamThreat()
    {
        if (!GateStands)
        {
            return null;
        }

        SiegeEngine? threat = null;
        Fix64 nearest = EngineWarningRadiusSquared;
        foreach (SiegeEngine engine in _engines)
        {
            if (engine.Kind != SiegeEngineKind.Ram
                || engine.State is not (SiegeEngineState.Moving or SiegeEngineState.Docked))
            {
                continue;
            }

            Fix64 distance = engine.State == SiegeEngineState.Docked
                ? Fix64.Zero : FixVec2.DistanceSquared(engine.Position, engine.Dock);
            if (distance <= nearest && (threat is null || distance < nearest) && !IsEngineContested(engine))
            {
                threat = engine;
                nearest = distance;
            }
        }

        return threat;
    }

    /// <summary>True when a tower is lowering its bridge or can still roll to a nearby wall approach.</summary>
    public bool TowerThreatensWall(SiegeEngine tower) => tower.Kind == SiegeEngineKind.Tower
        && (tower.State == SiegeEngineState.Docked || (tower.State == SiegeEngineState.Moving
            && FixVec2.DistanceSquared(tower.Position, tower.Dock) <= EngineWarningRadiusSquared && !IsEngineContested(tower)));

    /// <summary>Engines the defenders destroyed.</summary>
    public int EnginesDestroyed
    {
        get
        {
            int count = 0;
            foreach (SiegeEngine engine in _engines)
            {
                count += engine.Stands ? 0 : 1;
            }

            return count;
        }
    }

    /// <summary>The column of the wall's outer face on a row, or -1 when the row has no wall.</summary>
    public int WallFaceX(int row) =>
        (uint)row < (uint)_wallSpans.Length ? _wallSpans[row].Outer : -1;

    /// <summary>First tile behind the wall's inner face on this row.</summary>
    public int WallInsideX(int row) =>
        (uint)row < (uint)_wallSpans.Length ? _wallSpans[row].Inner : -1;

    /// <summary>Detects the projecting part of a bastion from the wall layout.</summary>
    public bool IsBastionTile(FixVec2 point) => IsSiege && point.X.FloorToInt() < WallFaceX(_fieldSize / 2)
        && _field.At(point) == Ground.Wall;

    public SiegeEngine? EngineById(int id) => id >= 0 && id < _engines.Count ? _engines[id] : null;

    /// <summary>Ticks until an unopposed ram breaches the gate, optionally including a previewed march to the gate.</summary>
    public int? PreviewRamBreachTicks(SiegeEngine ram, int? approachTicks = null)
    {
        if (IsOver || !GateStands || ram.Kind != SiegeEngineKind.Ram || !ram.Stands || IsEngineContested(ram)
            || approachTicks is < 0 || (approachTicks is null && ram.State != SiegeEngineState.Docked))
        {
            return null;
        }

        int firstEligibleTick = Tick + Math.Max(0, approachTicks.GetValueOrDefault() - 1);
        int period = SimClock.BattleTicksPerSecond;
        int wait = (period - firstEligibleTick % period) % period;
        // The ram can strike on the same tick it reaches the gate. Damage is visible after that tick.
        return firstEligibleTick - Tick + wait + (SiegeRules.RamBlowsToBreach(GateResistance) - 1) * period + 1;
    }

    /// <summary>Living besiegers on the battlements reached by this tower's lowered bridge.</summary>
    public int TowerCrossingOccupants(SiegeEngine tower)
    {
        if (tower.Kind != SiegeEngineKind.Tower || tower.State != SiegeEngineState.Docked)
        {
            return 0;
        }

        int row = tower.Dock.Y.FloorToInt();
        int count = 0;
        foreach (ref readonly Soldier soldier in _soldiers.AsSpan())
        {
            if (soldier.Side == 0 && soldier.IsAlive
                && Math.Abs(soldier.Position.Y.FloorToInt() - row) <= SiegeRules.TowerReach
                && GroundAt(soldier.Position) == Ground.Wall)
            {
                count++;
            }
        }

        return count;
    }

    /// <summary>Choose a part of the open gate that keeps assault formations from all converging on the centre.</summary>
    public int GateAssaultRow(FixVec2 anchor, IReadOnlyList<int> assignedRows)
    {
        int middle = GateCentre.Y.FloorToInt();
        if (GateStands || !IsSiege)
        {
            return middle;
        }

        bool IsGate(int row)
        {
            int face = WallFaceX(row);
            return face >= 0 && _field.At(face, row) == Ground.Gate;
        }

        int north = middle;
        while (north > 0 && IsGate(north - 1))
        {
            north--;
        }

        int south = middle;
        while (south + 1 < _fieldSize && IsGate(south + 1))
        {
            south++;
        }

        int best = middle;
        Fix64 bestCost = Fix64.MaxValue;
        for (int row = north + 1; row < south; row++)
        {
            Fix64 cost = Fix64.Abs(anchor.Y - Fix64.FromInt(row)) + Fix64.FromFraction(Math.Abs(row - middle), 4);
            foreach (int assigned in assignedRows)
            {
                cost += Fix64.FromInt(3 * Math.Max(0, 3 - Math.Abs(row - assigned)));
            }

            if (cost < bestCost)
            {
                bestCost = cost;
                best = row;
            }
        }

        return best;
    }

    /// <summary>The gate lane nearest the visible mass of attackers about to enter.</summary>
    public int? OpenGatePressureRow()
    {
        if (!IsSiege || GateStands)
        {
            return null;
        }

        int fighters = 0;
        Fix64 weightedRow = Fix64.Zero;
        foreach (Squad squad in Squads)
        {
            if (squad.Side != 0 || !squad.IsFighting || squad.Hidden || InsideWalls(squad.Anchor)
                || squad.Anchor.X < GateCentre.X - Fix64.FromInt(18)
                || Fix64.Abs(squad.Anchor.Y - GateCentre.Y) > Fix64.FromInt(9))
            {
                continue;
            }

            fighters += squad.Alive;
            weightedRow += squad.Anchor.Y * squad.Alive;
        }

        return fighters > 0 ? GateAssaultRow(new FixVec2(GateCentre.X, weightedRow / fighters), Array.Empty<int>()) : null;
    }

    public bool TryEngineDock(SiegeEngine engine, int row, out FixVec2 dock)
    {
        dock = default;
        if (!engine.Stands || engine.Kind == SiegeEngineKind.Ladder || (engine.Kind == SiegeEngineKind.Ram && !GateStands))
        {
            return false;
        }

        return TryDockGeometry(engine.Kind, row, out dock)
            && EngineTerrain.CanReach(engine.Position, dock)
            && !TowerLaneInUse(engine, row);
    }

    /// <summary>Whether the proposed crossing overlaps the lane assigned to another surviving tower.</summary>
    public bool TowerLaneInUse(SiegeEngine engine, int row)
    {
        if (engine.Kind != SiegeEngineKind.Tower)
        {
            return false;
        }

        foreach (SiegeEngine other in _engines)
        {
            if (other.Id != engine.Id && other.Stands && other.Kind == SiegeEngineKind.Tower && !other.HasReleasedApproach
                && Math.Abs(other.Dock.Y.FloorToInt() - row) <= 2 * SiegeRules.TowerReach)
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>Sample dock rows while keeping at least one choice in each contiguous reachable section.</summary>
    public void CollectEngineDockRows(SiegeEngine engine, int first, int last, int stride, List<int> rows,
        IReadOnlyList<int>? reservedTowerRows = null)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(stride, 1);
        bool Available(int row)
        {
            if (engine.Kind == SiegeEngineKind.Tower && reservedTowerRows is not null)
            {
                foreach (int reserved in reservedTowerRows)
                {
                    if (Math.Abs(reserved - row) <= 2 * SiegeRules.TowerReach)
                    {
                        return false;
                    }
                }
            }

            return TryEngineDock(engine, row, out _);
        }

        rows.Clear();
        first = Math.Max(first, 2);
        last = Math.Min(last, _fieldSize - 3);
        int current = engine.Dock.Y.FloorToInt();
        int runStart = -1;
        int optionsBeforeRun = 0;
        for (int row = first; row <= last + 1; row++)
        {
            if (row <= last && Available(row))
            {
                if (runStart < 0)
                {
                    runStart = row;
                    optionsBeforeRun = rows.Count;
                }

                if (row == current || (row - first) % stride == 0)
                {
                    rows.Add(row);
                }
            }
            else if (runStart >= 0)
            {
                if (rows.Count == optionsBeforeRun)
                {
                    rows.Add(runStart + (row - 1 - runStart) / 2);
                }

                runStart = -1;
            }
        }

        if ((current < first || current > last) && Available(current))
        {
            rows.Add(current);
            rows.Sort();
        }
    }

    public bool EngineHasRoute(SiegeEngine engine) => engine.Kind == SiegeEngineKind.Ladder
        || (IsSiege && EngineTerrain.CanReach(engine.Position, engine.Dock));

    private EngineRoutes EngineTerrain => _engineRoutes ??= new EngineRoutes(_field, WallFaceX);

    public bool PreviewEngineRoute(SiegeEngine engine, int row, List<FixVec2> waypoints)
    {
        waypoints.Clear();
        if (!TryEngineDock(engine, row, out FixVec2 dock))
        {
            return false;
        }

        FixVec2 at = engine.Position;
        for (int i = 0; at != dock && i < 2 * _fieldSize * _fieldSize; i++)
        {
            FixVec2 next = EngineWaypoint(at, dock, out _);
            if (next == at)
            {
                break;
            }

            waypoints.Add(next);
            at = next;
        }

        return at == dock;
    }

    /// <summary>Previews unopposed travel using the same steering and terrain speed as the battle.</summary>
    public bool PreviewEngineTravel(SiegeEngine engine, int row, List<FixVec2> waypoints, out Fix64 seconds)
    {
        waypoints.Clear();
        seconds = Fix64.Zero;
        return TryEngineDock(engine, row, out FixVec2 dock)
            && PreviewEngineTravel(engine.Position, dock, waypoints, out seconds);
    }

    public bool CanWithdrawEngine(SiegeEngine engine) => engine.State != SiegeEngineState.Withdrawing
        && EngineWithdrawalPoint(engine) is { } rally && engine.Position.X > rally.X;

    public bool PreviewEngineWithdrawal(SiegeEngine engine, List<FixVec2> waypoints, out Fix64 seconds)
    {
        waypoints.Clear();
        seconds = Fix64.Zero;
        return EngineWithdrawalPoint(engine) is { } rally
            && PreviewEngineTravel(engine.Position, rally, waypoints, out seconds);
    }

    private FixVec2? EngineWithdrawalPoint(SiegeEngine engine)
    {
        if (!engine.Stands || engine.Kind == SiegeEngineKind.Ladder)
        {
            return null;
        }

        int row = engine.Dock.Y.FloorToInt();
        int face = WallFaceX(row);
        return face > 0
            ? EngineTerrain.NearestReachable(engine.Position,
                FixVec2.FromInts(Math.Max(1, face - EngineWithdrawalDistance), row), EngineWithdrawalSearchRadius)
            : null;
    }

    private bool PreviewEngineTravel(FixVec2 from, FixVec2 dock, List<FixVec2> waypoints, out Fix64 seconds)
    {
        seconds = Fix64.Zero;
        FixVec2 at = from;
        FixVec2 previousTarget = at;
        int ticks = 0;
        int limit = 2 * _fieldSize * _fieldSize;
        bool clearLane = false;
        bool finishing = false;
        while (at != dock && ticks < limit)
        {
            bool aligned = Fix64.Abs(at.Y - dock.Y) <= EngineAlignmentTolerance;
            FixVec2 target = previousTarget;
            // A proven apron leg remains clear until reaching the bend or entering direct docking range.
            if (!finishing && (!clearLane || at == target || aligned))
            {
                target = EngineWaypoint(at, dock, out clearLane);
                finishing = target == dock && at.Y == dock.Y;
            }

            FixVec2 next = EngineStep(at, target, out _);
            if (next == at)
            {
                break;
            }

            if (ticks > 0 && previousTarget != target)
            {
                waypoints.Add(at);
            }

            at = next;
            previousTarget = target;
            ticks++;
        }

        if (at != dock)
        {
            waypoints.Clear();
            return false;
        }

        if (ticks > 0)
        {
            waypoints.Add(dock);
            seconds = Fix64.FromFraction(ticks, SimClock.BattleTicksPerSecond);
        }

        return true;
    }

    private bool TryDockGeometry(SiegeEngineKind kind, int row, out FixVec2 dock)
    {
        dock = default;
        if (row < 2 || row > _fieldSize - 3)
        {
            return false;
        }

        int face = WallFaceX(row);
        if (face < 2)
        {
            return false;
        }

        Ground wall = _field.At(face, row);
        if (kind == SiegeEngineKind.Ram ? wall != Ground.Gate : wall != Ground.Wall)
        {
            return false;
        }

        // A tower needs a straight section for the full width of its bridge.
        if (kind == SiegeEngineKind.Tower)
        {
            for (int y = row - SiegeRules.TowerReach; y <= row + SiegeRules.TowerReach; y++)
            {
                if (_field.At(face - 1, y) == Ground.Wall || _field.At(face, y) != Ground.Wall)
                {
                    return false;
                }
            }
        }

        dock = FixVec2.FromInts(face - (kind == SiegeEngineKind.Ladder ? 1 : 2), row);
        return true;
    }

    private void ApplyEngineOrder(SiegeEngineOrderCommand order)
    {
        if (IsOver || EngineById(order.EngineId) is not { Stands: true, Kind: not SiegeEngineKind.Ladder } engine)
        {
            return;
        }

        if (order.Order == SiegeEngineOrderKind.Hold)
        {
            engine.State = engine.HasReleasedApproach ? SiegeEngineState.Withdrawn : SiegeEngineState.Holding;
        }
        else if (order.Order == SiegeEngineOrderKind.Withdraw && CanWithdrawEngine(engine))
        {
            engine.State = SiegeEngineState.Withdrawing;
        }
        else if (order.Order == SiegeEngineOrderKind.Deploy && TryEngineDock(engine, order.Row, out FixVec2 dock))
        {
            engine.Dock = dock;
            engine.State = engine.Position == dock ? SiegeEngineState.Docked : SiegeEngineState.Moving;
        }
    }


    public bool CanTargetEngine(Squad squad, SiegeEngine engine, SquadOrderKind order)
    {
        if (IsOver || squad.Side != 1 || !squad.IsFighting || !engine.Stands)
        {
            return false;
        }

        UnitType unit = UnitTypeOf(squad);
        return order switch
        {
            SquadOrderKind.BurnEngine => unit.Stats.IsRanged && engine.Kind != SiegeEngineKind.Ladder && HasAmmunition(squad),
            SquadOrderKind.SabotageEngine => !unit.Stats.IsRanged
                && (!GateStands || OutsideSiegeWall(squad.Anchor) || CanUsePostern(unit)),
            _ => false,
        };
    }

    private void ApplyEngineTarget(Squad squad, SquadOrderKind order, int engineId, int exitRow)
    {
        if (EngineById(engineId) is not { } engine || !CanTargetEngine(squad, engine, order)
            || (order == SquadOrderKind.SabotageEngine && exitRow != -1 && !CanChooseSortieExit(squad, exitRow)))
        {
            return;
        }

        squad.SortiePassageRow = order == SquadOrderKind.SabotageEngine
            ? exitRow != -1 ? exitRow : (HasSortieOrder(squad) ? squad.SortiePassageRow : null) ?? PreviewSortieExitRow(squad, engine)
            : null;
        if (squad.Order != order && (squad.Order != SquadOrderKind.RecallSortie || order != SquadOrderKind.SabotageEngine))
        {
            squad.TargetPosition = squad.Anchor;
        }

        squad.Order = order;
        squad.TargetSquadId = engineId;
        squad.ClearPath();
    }

    private void UpdateEngineTarget(Squad squad, UnitType unit, bool mounted, Fix64 speed)
    {
        SiegeEngine? engine = EngineById(squad.TargetSquadId);
        bool bombard = squad.Order == SquadOrderKind.BurnEngine;
        bool returning = squad.Order == SquadOrderKind.RecallSortie
            || engine is not { Stands: true } || (bombard && !HasAmmunition(squad));
        FixVec2 goal = squad.TargetPosition;
        if (!returning)
        {
            FixVec2 target = engine!.Position;
            if (bombard)
            {
                bool inside = !OutsideSiegeWall(squad.TargetPosition);
                goal = inside ? EngineFiringPost(target, squad.Anchor) : squad.Anchor;
                Ground footing = GroundAt(squad.Anchor);
                Fix64 range = unit.Stats.Range * Battlefield.RangeFactor(footing) * WeatherRules.RangeFactor(_weather);
                if (HasEngineFiringPosition(squad.Anchor, footing)
                    && FixVec2.DistanceSquared(squad.Anchor, target) <= range * range * Fix64.FromFraction(2, 3))
                {
                    squad.Facing = (target - squad.Anchor).Angle();
                    return;
                }
            }
            else
            {
                goal = SortieEquipmentApproach(target);
            }
        }

        FixVec2 gateStep = default;
        int? exit = null;
        if (!bombard && engine is not null)
        {
            // Legacy snapshots may have an active sortie without a passage assignment.
            exit = squad.SortiePassageRow ??= CanUsePostern(unit) && AtPostern(squad.Anchor, out int occupiedRow)
                ? occupiedRow : SortieExitRow(unit, squad.TargetPosition, engine);
        }

        FixVec2 apron = default;
        bool returnApproach = returning && !bombard && InsideWalls(goal) && exit is int returnRow
            && TrySortieReturnApproach(squad, returnRow, out apron);
        bool gateway = !returnApproach && exit is int exitRow && SortieGateWaypoint(squad.Anchor, goal, exitRow, out gateStep);
        if (returnApproach)
        {
            goal = apron;
        }
        else if (gateway)
        {
            goal = gateStep;
            if (exit != GateCentre.Y.FloorToInt() && AtPostern(squad.Anchor))
            {
                speed = unit.Stats.SpeedPerTick * Battlefield.SpeedFactor(Ground.Road, unit.Traits, mounted)
                    * WeatherRules.SpeedFactor(_weather, mounted) * Flanking.SpeedFactor(squad.Formation);
            }
        }

        FixVec2 delta = goal - squad.Anchor;
        if (!gateway && !returnApproach && delta.LengthSquared <= ArrivalTolerance * ArrivalTolerance)
        {
            if (returning && (bombard || exit is null || !SortieHasStragglers(squad)))
            {
                squad.Order = SquadOrderKind.Hold;
                squad.TargetSquadId = -1;
                squad.ClearPath();
            }

            return;
        }

        FixVec2 heading = (gateway ? goal : Steer(squad, goal, mounted)) - squad.Anchor;
        Fix64 leg = heading.Length;
        if (leg.Raw > 0)
        {
            squad.Facing = heading.Angle();
            squad.Anchor = ClampToField(squad.Anchor + heading * (Fix64.Min(speed, leg) / leg));
        }
    }

    /// <summary>True in front of the outer face, including in front of a projecting turret.</summary>
    public bool OutsideSiegeWall(FixVec2 at) => at.X < Fix64.FromInt(WallFaceX(at.Y.FloorToInt()));

    /// <summary>The apron below this position on the wall, on the same row as the squad.</summary>
    public FixVec2 WallWithdrawalPoint(FixVec2 position) =>
        new(Fix64.FromInt(WallFaceX(position.Y.FloorToInt()) - 4), position.Y);

    /// <summary>Whether any fighting member of the formation is still on the battlements.</summary>
    public bool SquadHasTroopsOnSiegeWall(Squad squad)
    {
        ReadOnlySpan<Soldier> soldiers = _soldiers.AsSpan(squad.FirstSoldier, squad.SoldierCount);
        foreach (ref readonly Soldier soldier in soldiers)
        {
            if (soldier.State == SoldierState.Fighting && GroundAt(soldier.Position) == Ground.Wall)
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>True once the fighting ranks have all reached the far side of the wall.</summary>
    public bool SquadFullyInsideWalls(Squad squad)
    {
        if (!squad.IsFighting || !InsideWalls(squad.Anchor))
            return false;

        foreach (ref readonly Soldier soldier in _soldiers.AsSpan(squad.FirstSoldier, squad.SoldierCount))
        {
            if (soldier.State == SoldierState.Fighting && !InsideWalls(soldier.Position))
                return false;
        }
        return true;
    }

    /// <summary>Pick a fixed rally point far enough back to turn the entire formation away from the wall.</summary>
    public FixVec2 SquadWallWithdrawalPoint(Squad squad)
    {
        FixVec2 apron = WallWithdrawalPoint(squad.Anchor);
        return ClampToField(new FixVec2(Fix64.Min(apron.X, squad.Anchor.X - Fix64.FromInt(2)), apron.Y));
    }

    private SiegeEngine? DemolitionTarget(Squad squad, FixVec2 soldierAt)
    {
        if (squad.Order != SquadOrderKind.SabotageEngine || EngineById(squad.TargetSquadId) is not { Stands: true } engine
            || !OutsideSiegeWall(soldierAt) || !OutsideSiegeWall(squad.Anchor))
        {
            return null;
        }

        return FixVec2.DistanceSquared(squad.Anchor, engine.Position) <= DemolitionAssemblyRadiusSquared ? engine : null;
    }

    private static Fix64 DemolitionReachSquared(SiegeEngineKind kind) =>
        kind == SiegeEngineKind.Ladder ? HackRadiusSquared : MobileEngineWorkRadiusSquared;

    private bool SortieGateWaypoint(FixVec2 from, FixVec2 goal, int row, out FixVec2 waypoint)
    {
        bool towardOutside = OutsideSiegeWall(goal);
        waypoint = default;
        if (towardOutside ? OutsideSiegeWall(from) : InsideWalls(from))
        {
            return false;
        }

        // The gate's real faces mark the exit and entry. A target on the outer apron can be closer
        // to the wall than the approach lane, so the latter cannot serve as the crossing test.
        int outer = WallFaceX(row) - 1;
        int inner = WallInsideX(row);
        bool aligned = Fix64.Abs(from.Y - Fix64.FromInt(row)) <= Fix64.Half;
        int column = aligned == towardOutside ? outer : inner;
        waypoint = FixVec2.FromInts(column, row);
        return true;
    }

    private FixVec2 EngineWaypoint(FixVec2 from, FixVec2 dock, out bool clearLane)
    {
        clearLane = false;
        if (Fix64.Abs(from.Y - dock.Y) <= EngineAlignmentTolerance && EngineLineClear(from, dock))
        {
            return dock;
        }

        // Bring wheels off the wall before changing lanes. Keep that approach whenever the
        // whole lane is safe, so an engine does not shortcut across the front of a different sector.
        Fix64 apron = Fix64.FromInt(GateCentre.X.FloorToInt() - 8);
        Fix64 turnX = Fix64.Min(from.X, apron);
        FixVec2 turn = new(turnX, from.Y);
        FixVec2 alignment = new(turnX, dock.Y);
        if (EngineLineClear(from, turn) && EngineLineClear(turn, alignment) && EngineLineClear(alignment, dock))
        {
            clearLane = true;
            return from != turn ? turn : alignment != from ? alignment : dock;
        }

        return EngineLineClear(from, dock) ? dock : EngineTerrain.NextWaypoint(from, dock);
    }

    private bool EngineLineClear(FixVec2 a, FixVec2 b) => _paths.LineIsClear(a, b, mounted: false);

    private List<SiegeEngine> PlaceEngines(SiegeKit kit)
    {
        var engines = new List<SiegeEngine>();
        if (!IsSiege || kit.IsEmpty)
        {
            return engines;
        }

        int gateRow = GateCentre.Y.FloorToInt();
        void Add(SiegeEngineKind kind, int row)
        {
            row = System.Math.Clamp(row, 2, _fieldSize - 3);
            if (!TryDockGeometry(kind, row, out FixVec2 dock))
            {
                int firstRow = Math.Max(2, row - 8);
                int lastRow = Math.Min(_fieldSize - 3, row + 8);
                int? alternate = Enumerable.Range(firstRow, lastRow - firstRow + 1).OrderBy(y => Math.Abs(y - row))
                    .Where(y => TryDockGeometry(kind, y, out _) && !engines.Any(e => e.Kind == kind && Math.Abs(e.Dock.Y.FloorToInt() - y) <= 4))
                    .Select(y => (int?)y).FirstOrDefault();
                if (alternate is not { } chosen || !TryDockGeometry(kind, chosen, out dock))
                {
                    return;
                }

                row = chosen;
            }

            int face = WallFaceX(row);
            FixVec2? start = kind == SiegeEngineKind.Ladder ? dock
                : EngineTerrain.OnDryGround(FixVec2.FromInts(Math.Max(1, face - SiegeRules.StartDistance), row));
            if (start is { } position)
            {
                SiegeEngine engine = new(engines.Count, kind, position, dock);
                if (!EngineHasRoute(engine))
                {
                    engine.State = SiegeEngineState.Holding;
                }

                engines.Add(engine);
            }
        }

        for (int i = 0; i < kit.Rams && i < 1; i++)
        {
            Add(SiegeEngineKind.Ram, gateRow);
        }

        for (int i = 0; i < kit.Towers && i < SiegeRules.TowerOffsets.Length; i++)
        {
            Add(SiegeEngineKind.Tower, gateRow + SiegeRules.TowerOffsets[i]);
        }

        for (int i = 0; i < kit.Ladders && i < SiegeRules.LadderOffsets.Length; i++)
        {
            Add(SiegeEngineKind.Ladder, gateRow + SiegeRules.LadderOffsets[i]);
        }

        return engines;
    }

    /// <summary>
    /// Every tick the engines roll on towards their docks, pushed by their own crews, unless a defender's blade is on
    /// them; once a second the defenders' blades bite into engines in reach and a ram at the gate swings.
    /// </summary>
    private void UpdateEngines()
    {
        if (_engines.Count == 0)
        {
            return;
        }

        bool second = Tick % SimClock.BattleTicksPerSecond == 0;
        foreach (SiegeEngine engine in _engines)
        {
            if (!engine.Stands)
            {
                continue;
            }

            bool blocked = IsEngineContested(engine);
            if (engine.State == SiegeEngineState.Moving && !blocked)
            {
                if (!EngineHasRoute(engine))
                {
                    engine.State = SiegeEngineState.Holding;
                }
                else
                {
                    AdvanceEngine(engine, engine.Dock, SiegeEngineState.Docked);
                }
            }
            else if (engine.State == SiegeEngineState.Withdrawing && !blocked)
            {
                if (EngineWithdrawalPoint(engine) is { } rally)
                {
                    AdvanceEngine(engine, rally, SiegeEngineState.Withdrawn);
                }
                else
                {
                    engine.State = SiegeEngineState.Withdrawn;
                }
            }

            if (!second)
            {
                continue;
            }

            HitSiegeEngine(engine, DemolitionDamage(engine));
            if (!engine.Stands)
            {
                continue;
            }

            if (engine.Kind == SiegeEngineKind.Ram && engine.State == SiegeEngineState.Docked && !blocked && _gateHp > 0)
            {
                _pendingGateDamage += SiegeRules.RamBlow;
                engine.GateDamage += SiegeRules.RamBlow;
            }
        }
    }

    private FixVec2 EngineStep(FixVec2 from, FixVec2 waypoint, out Fix64 distance)
    {
        FixVec2 delta = waypoint - from;
        distance = delta.Length;
        Fix64 speed = SiegeRules.SpeedPerTick * Battlefield.SpeedFactor(GroundAt(from), UnitTraits.None, mounted: true);
        return distance <= speed ? waypoint : from + delta * (speed / distance);
    }

    private FixVec2 StepEngineTowards(FixVec2 from, FixVec2 destination, out Fix64 distance) =>
        EngineStep(from, EngineWaypoint(from, destination, out _), out distance);

    private void AdvanceEngine(SiegeEngine engine, FixVec2 destination, SiegeEngineState arrival)
    {
        engine.Position = StepEngineTowards(engine.Position, destination, out Fix64 distance);
        if (engine.Position == destination)
        {
            engine.State = arrival;
        }

        if (distance > Fix64.Zero)
        {
            _lastHurtTick = Tick;
        }
    }

    private void HitSiegeEngine(SiegeEngine engine, int damage)
    {
        if (damage <= 0)
        {
            return;
        }

        engine.Hp = Math.Max(0, engine.Hp - damage);
        _lastHurtTick = Tick;
        if (engine.Hp == 0)
        {
            engine.State = SiegeEngineState.Destroyed;
        }
    }

    /// <summary>True when a defender's blade is on the engine: its crew stops pushing or swinging to fight.</summary>
    public bool IsEngineContested(SiegeEngine engine)
    {
        if (!engine.Stands)
        {
            return false;
        }

        for (int i = 0; i < _soldiers.Length; i++)
        {
            ref readonly Soldier s = ref _soldiers[i];
            if (s.Side == 1 && s.State == SoldierState.Fighting && !_unitTypes[s.UnitIndex].Stats.IsRanged
                && FixVec2.DistanceSquared(s.Position, engine.Position) <= HackRadiusSquared)
            {
                return true;
            }
        }

        return false;
    }

    private int DemolitionDamage(SiegeEngine engine)
    {
        int damage = 0;
        int demolitionSlots = SiegeRules.DemolitionCapacity(engine.Kind);
        for (int i = 0; i < _soldiers.Length; i++)
        {
            ref Soldier s = ref _soldiers[i];
            if (s.Side != 1 || s.State != SoldierState.Fighting || _unitTypes[s.UnitIndex].Stats.IsRanged)
            {
                continue;
            }

            Squad squad = _squads[s.SquadId];
            if (IsSortieReturning(squad))
            {
                continue;
            }

            Fix64 d2 = FixVec2.DistanceSquared(s.Position, engine.Position);
            if (squad.Order == SquadOrderKind.SabotageEngine)
            {
                if (squad.TargetSquadId == engine.Id && demolitionSlots > 0 && s.Cooldown == 0
                    && d2 <= DemolitionReachSquared(engine.Kind) && DemolitionTarget(squad, s.Position) is not null)
                {
                    damage += SiegeRules.FocusedHackDamage;
                    demolitionSlots--;
                    s.Cooldown = MeleeCooldownTicks;
                }
            }
            else if (d2 <= HackRadiusSquared)
            {
                damage += SiegeRules.HackDamage;
            }
        }

        return damage;
    }

    private bool HasEngineFiringPosition(FixVec2 at, Ground footing) =>
        footing == Ground.Wall || OutsideSiegeWall(at);

    internal FixVec2 EngineFiringPost(FixVec2 target, FixVec2 archer)
    {
        int row = target.Y.FloorToInt();
        int direction = archer.Y < target.Y ? -1 : 1;
        for (int offset = 0; offset < _fieldSize; offset++)
        {
            if (TryBattlement(row + direction * offset, out FixVec2 post)
                || (offset > 0 && TryBattlement(row - direction * offset, out post)))
            {
                return BastionFiringPost(target, post);
            }
        }

        return archer;
    }

    private FixVec2 BastionFiringPost(FixVec2 target, FixVec2 fallback)
    {
        FixVec2 best = fallback;
        Fix64 nearest = FixVec2.DistanceSquared(target, fallback);
        int targetRow = target.Y.FloorToInt();
        for (int row = targetRow - 3; row <= targetRow + 3; row++)
        {
            FixVec2 post = FixVec2.FromInts(WallFaceX(row), row) + new FixVec2(Fix64.Half, Fix64.Half);
            if (!IsBastionTile(post))
            {
                continue;
            }

            Fix64 distance = FixVec2.DistanceSquared(post, target);
            if (distance < nearest)
            {
                nearest = distance;
                best = post;
            }
        }

        return best;
    }

    /// <summary>Damage from arrows already in flight if the stopped engine stays in place.</summary>
    public int IncomingEngineArrowDamage(SiegeEngine engine, int withinTicks = int.MaxValue)
    {
        if (engine.State is not (SiegeEngineState.Docked or SiegeEngineState.Holding or SiegeEngineState.Withdrawn))
        {
            return 0;
        }

        int damage = 0;
        foreach (Projectile arrow in _projectiles)
        {
            if (arrow.Side == 1 && arrow.TargetEngineId == engine.Id && arrow.TicksLeft <= withinTicks
                && FixVec2.DistanceSquared(engine.Position, arrow.Target) <= EngineShotImpactRadiusSquared)
            {
                damage += arrow.Attack;
            }
        }

        return damage;
    }

    /// <summary>Damage from arrows already in flight if the engine immediately follows its unopposed withdrawal.</summary>
    public int? PreviewEngineWithdrawalArrowDamage(SiegeEngine engine)
    {
        if (EngineWithdrawalPoint(engine) is not { } rally || engine.Position.X <= rally.X
            || IsEngineContested(engine))
        {
            return null;
        }

        int lastImpact = 0;
        foreach (Projectile arrow in _projectiles)
        {
            if (arrow.Side == 1 && arrow.TargetEngineId == engine.Id)
            {
                lastImpact = Math.Max(lastImpact, arrow.TicksLeft);
            }
        }

        if (lastImpact == 0)
        {
            return 0;
        }

        var positions = new FixVec2[lastImpact];
        positions[0] = engine.Position;
        for (int tick = 1; tick < positions.Length; tick++)
        {
            FixVec2 from = positions[tick - 1];
            positions[tick] = from == rally ? from : StepEngineTowards(from, rally, out _);
        }

        int damage = 0;
        foreach (Projectile arrow in _projectiles)
        {
            // The tick resolves arrows before the crew can push the engine again.
            if (arrow.Side == 1 && arrow.TargetEngineId == engine.Id
                && FixVec2.DistanceSquared(positions[Math.Max(0, arrow.TicksLeft - 1)], arrow.Target) <= EngineShotImpactRadiusSquared)
            {
                damage += arrow.Attack;
            }
        }

        return damage;
    }

    internal bool IncomingArrowsCanDestroy(SiegeEngine engine) => engine.Stands && IncomingEngineArrowDamage(engine) >= engine.Hp;

    /// <summary>Whether a concentrated volley has at least one archer in range with arrows and a clear firing position.</summary>
    public bool EngineVolleyInRange(Squad squad, SiegeEngine engine) =>
        squad.Order == SquadOrderKind.BurnEngine && squad.TargetSquadId == engine.Id && CanVolleyReachEngine(squad, engine);

    /// <summary>Whether this squad has an archer in position to fire at the equipment.</summary>
    public bool CanVolleyReachEngine(Squad squad, SiegeEngine engine)
    {
        if (squad.BlindTicks > 0 || !CanTargetEngine(squad, engine, SquadOrderKind.BurnEngine))
        {
            return false;
        }

        Fix64 baseRange = UnitTypeOf(squad).Stats.Range;
        Fix64 weather = WeatherRules.RangeFactor(_weather);
        int end = squad.FirstSoldier + squad.SoldierCount;
        for (int i = squad.FirstSoldier; i < end; i++)
        {
            ref readonly Soldier archer = ref _soldiers[i];
            Ground footing = GroundAt(archer.Position);
            if (archer.State != SoldierState.Fighting || archer.Ammo <= 0 || !HasEngineFiringPosition(archer.Position, footing))
            {
                continue;
            }

            Fix64 range = baseRange * Battlefield.RangeFactor(footing) * weather;
            if (footing == Ground.Wall && IsBastionTile(archer.Position))
            {
                range *= SiegeRules.BastionEngineRange;
            }

            if (FixVec2.DistanceSquared(archer.Position, engine.Position) <= range * range)
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>Bastion tiles that this archer squad could use to cover the engine's planned dock.</summary>
    public IEnumerable<FixVec2> EngineBastionPosts(Squad squad, SiegeEngine engine)
    {
        if (!CanTargetEngine(squad, engine, SquadOrderKind.BurnEngine) || OutsideSiegeWall(squad.Anchor))
        {
            yield break;
        }

        Fix64 range = UnitTypeOf(squad).Stats.Range * Battlefield.RangeFactor(Ground.Wall)
            * WeatherRules.RangeFactor(_weather) * SiegeRules.BastionEngineRange;
        Fix64 rangeSquared = range * range;
        int reach = range.FloorToInt() + 1;
        int dockRow = engine.Dock.Y.FloorToInt();
        int curtain = WallFaceX(_fieldSize / 2);
        for (int row = Math.Max(0, dockRow - reach); row <= Math.Min(_fieldSize - 1, dockRow + reach); row++)
        {
            for (int x = WallFaceX(row); x >= 0 && x < curtain; x++)
            {
                FixVec2 post = FixVec2.FromInts(x, row) + new FixVec2(Fix64.Half, Fix64.Half);
                if (IsBastionTile(post) && FixVec2.DistanceSquared(post, engine.Dock) <= rangeSquared)
                {
                    yield return post;
                }
            }
        }
    }

    private bool TryBattlement(int row, out FixVec2 position)
    {
        int wallTop = WallInsideX(row) - 1;
        position = FixVec2.FromInts(wallTop, row) + new FixVec2(Fix64.Half, Fix64.Half);
        return wallTop >= 0 && _field.At(wallTop, row) == Ground.Wall;
    }

    private bool TryFireAtEngine(ref Soldier archer, Squad squad, UnitType unit, Ground footing, Fix64 range, bool urgentOnly = false)
    {
        if (_engines.Count == 0 || archer.Side != 1 || !unit.Stats.IsRanged || archer.Ammo <= 0 || archer.Cooldown > 0
            || squad.BlindTicks > 0 || squad.Order == SquadOrderKind.Retreat || !HasEngineFiringPosition(archer.Position, footing))
        {
            return false;
        }

        bool focused = squad.Order == SquadOrderKind.BurnEngine;
        SiegeEngine? target = focused ? EngineById(squad.TargetSquadId) : null;
        bool bastion = footing == Ground.Wall && IsBastionTile(archer.Position);
        if (bastion)
        {
            range *= SiegeRules.BastionEngineRange;
        }

        Fix64 rangeSquared = range * range;
        if (!focused)
        {
            Fix64 nearest = rangeSquared;
            foreach (SiegeEngine engine in _engines)
            {
                if (engine.Stands && engine.Kind != SiegeEngineKind.Ladder
                    && (!urgentOnly || (engine.Kind == SiegeEngineKind.Ram && engine.State == SiegeEngineState.Docked && GateStands)))
                {
                    Fix64 distance = FixVec2.DistanceSquared(archer.Position, engine.Position);
                    if (distance <= nearest && (target is null || distance < nearest))
                    {
                        nearest = distance;
                        target = engine;
                    }
                }
            }
        }

        if (target is not { Stands: true, Kind: not SiegeEngineKind.Ladder }
            || FixVec2.DistanceSquared(archer.Position, target.Position) > rangeSquared)
        {
            return false;
        }

        bool flaming = (focused || squad.FireArrows) && archer.Ammo >= 2 && FireRules.Burns(_weather);
        int damage = flaming ? (focused ? SiegeRules.FocusedFireDamage : SiegeRules.FireArrowDamage) : SiegeRules.ArrowDamage;
        if (bastion)
        {
            damage += flaming ? SiegeRules.BastionFireArrowBonus : SiegeRules.BastionArrowBonus;
        }

        squad.Springing |= squad.Hidden;
        LaunchArrow(in archer, target.Position, damage, flaming, target.Id);
        archer.Ammo -= flaming ? 2 : 1;
        archer.Cooldown = RangedCooldownTicks;
        return true;
    }

    /// <summary>
    /// The best climbing speed a ladder or tower gives an attacker at this wall tile, relative to the bare wall.
    /// </summary>
    private Fix64 ClimbFactor(int side, FixVec2 at, Ground footing)
    {
        if (side != 0 || footing != Ground.Wall || _engines.Count == 0)
        {
            return Fix64.One;
        }

        return Fix64.FromInt(ClimbAt(at));
    }

    private int ClimbAt(FixVec2 at)
    {
        int row = at.Y.FloorToInt();
        int best = 1;
        foreach (SiegeEngine engine in _engines)
        {
            if (engine.State != SiegeEngineState.Docked)
            {
                continue;
            }

            int distance = System.Math.Abs(engine.Dock.Y.FloorToInt() - row);
            if (engine.Kind == SiegeEngineKind.Tower && distance <= SiegeRules.TowerReach)
            {
                int climb = engine.BridgeDamaged ? SiegeRules.DamagedTowerClimb : SiegeRules.TowerClimb;
                best = System.Math.Max(best, climb);
            }
            else if (engine.Kind == SiegeEngineKind.Ladder && distance <= SiegeRules.LadderReach)
            {
                best = System.Math.Max(best, SiegeRules.LadderClimb);
            }
        }

        return best;
    }

    /// <summary>
    /// True when a besieging squad marches over the wall on a row where a ladder stands or a tower's bridge is down,
    /// heading for a point on much the same row.
    /// </summary>
    private bool OverTheEngines(int side, FixVec2 from, FixVec2 goal)
    {
        if (side != 0 || _engines.Count == 0 || Fix64.Abs(goal.Y - from.Y) > Fix64.FromInt(4))
        {
            return false;
        }

        int row = from.Y.FloorToInt();
        int face = WallFaceX(row);
        bool across = face >= 0 && from.X.FloorToInt() < WallInsideX(row) && goal.X.FloorToInt() >= face;
        return across && ClimbAt(from) > 1;
    }

    /// <summary>
    /// The footing malus of a blow struck up onto the battlements, cancelled for giants, who stand as tall as the
    /// wall, and for besiegers crossing an intact, docked tower's bridge.
    /// </summary>
    private int WallReachRelief(UnitType unit, int side, FixVec2 at, Ground footing, Ground target)
    {
        bool upOntoWall = target is Ground.Wall or Ground.Gate && footing is not (Ground.Wall or Ground.Gate);
        if (!upOntoWall)
        {
            return 0;
        }

        if ((unit.Traits & UnitTraits.Giant) != 0 || (side == 0 && ClimbAt(at) >= SiegeRules.TowerClimb))
        {
            return Battlefield.WallReachMalus;
        }

        return 0;
    }

    private void HashEngines(StateHasher hasher)
    {
        hasher.Add(_engines.Count);
        foreach (SiegeEngine engine in _engines)
        {
            hasher.Add((byte)engine.Kind);
            hasher.Add((byte)engine.State);
            hasher.Add(engine.Position);
            hasher.Add(engine.Dock);
            hasher.Add(engine.Hp);
            hasher.Add(engine.GateDamage);
        }
    }

    private void WriteEngines(SimWriter writer)
    {
        writer.WriteInt32(_engines.Count);
        foreach (SiegeEngine engine in _engines)
        {
            writer.WriteByte((byte)engine.Kind);
            writer.WriteByte((byte)engine.State);
            writer.WriteFixVec2(engine.Position);
            writer.WriteFixVec2(engine.Dock);
            writer.WriteInt32(engine.Hp);
            writer.WriteInt32(engine.GateDamage);
        }
    }

    private void ReadEngines(SimReader reader)
    {
        int count = reader.ReadInt32();
        _engines.Clear();
        for (int i = 0; i < count; i++)
        {
            var kind = (SiegeEngineKind)reader.ReadByte();
            var state = (SiegeEngineState)reader.ReadByte();
            FixVec2 position = reader.ReadFixVec2();
            FixVec2 dock = reader.ReadFixVec2();
            _engines.Add(new SiegeEngine(i, kind, position, dock)
            {
                State = state,
                Hp = reader.ReadInt32(),
                GateDamage = reader.ReadInt32(),
            });
        }
    }

    private int EngineShotCount() => _engines.Count == 0 ? 0 : _projectiles.Count(p => p.TargetEngineId.HasValue);

    private void HashEngineShots(StateHasher hasher)
    {
        int count = EngineShotCount();
        if (count == 0)
        {
            return;
        }

        hasher.Add(EngineShotSnapshotTag);
        hasher.Add(count);
        for (int i = 0; i < _projectiles.Count; i++)
        {
            if (_projectiles[i].TargetEngineId is { } engineId)
            {
                hasher.Add(i);
                hasher.Add(engineId);
            }
        }
    }

    // A trailing block keeps existing snapshots, including those with ordinary arrows in flight, readable.
    private void WriteEngineShots(SimWriter writer)
    {
        int count = EngineShotCount();
        if (count == 0)
        {
            return;
        }

        writer.WriteUInt32(EngineShotSnapshotTag);
        writer.WriteInt32(count);
        for (int i = 0; i < _projectiles.Count; i++)
        {
            if (_projectiles[i].TargetEngineId is { } engineId)
            {
                writer.WriteInt32(i);
                writer.WriteInt32(engineId);
            }
        }
    }

    private void ReadEngineShots(SimReader reader)
    {
        int count = reader.ReadInt32();
        if (count <= 0 || count > _projectiles.Count)
        {
            throw new InvalidDataException("Invalid siege volley count in battle snapshot.");
        }

        int previous = -1;
        for (int i = 0; i < count; i++)
        {
            int index = reader.ReadInt32();
            int engineId = reader.ReadInt32();
            if (index <= previous || index >= _projectiles.Count || EngineById(engineId) is null)
            {
                throw new InvalidDataException("Invalid siege volley target in battle snapshot.");
            }

            Projectile projectile = _projectiles[index];
            projectile.TargetEngineId = engineId;
            _projectiles[index] = projectile;
            previous = index;
        }
    }
}
