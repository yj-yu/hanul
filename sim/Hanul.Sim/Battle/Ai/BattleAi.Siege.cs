using Hanul.Sim.Content;
using Hanul.Sim.Core;
using Hanul.Sim.Numerics;

namespace Hanul.Sim.Battle.Ai;

public sealed partial class BattleAi
{
    private const int CounterattackTicks = 8 * SimClock.BattleTicksPerSecond;
    private const int GateBraceDiversionTicks = 4 * SimClock.BattleTicksPerSecond;
    private const int MaximumRamWaitSeconds = 30;
    private static readonly Fix64 MaximumTowerArcherMarchSquared = Fix64.FromInt(18 * 18);
    private static readonly Fix64 EngineEscortRangeSquared = Fix64.FromInt(18 * 18);
    private readonly List<SiegeLane> _siegeLanes = new();
    private readonly HashSet<int> _endangeredAssaultBridges = new();
    private readonly Dictionary<int, AssaultAssignment> _assaultLanes = new();
    private readonly List<int> _occupiedGateRows = new();
    private readonly List<(Squad Guard, Fix64 Seconds)> _marchingSiegeGuards = new();
    private int _defenseRow = -1;
    private int _garrisonReserve = -1;
    private int? _gateBraceThreatSince;
    private int _counterUntil = -1;
    private bool _counterUsed;
    private bool _mountedAtClosedGate;
    private int? _ramBreachTicks;
    private int _gateBreachLead = -1;
    private (int Squad, int Sortie)? _engineEscort;
    private int _ramArcherId = -1;
    private int _ramVolleyEngineId = -1;
    private FixVec2 _ramArcherPost;
    private readonly Dictionary<int, int> _towerVolleys = new();
    private readonly List<TowerVolley> _towerVolleyCandidates = new();
    private readonly HashSet<int> _assignedVolleyTowers = new();
    private readonly HashSet<int> _checkedVolleySquads = new();

    private readonly record struct TowerVolley(int SquadId, int EngineId, Fix64 Cost);

    private readonly record struct AssaultAssignment(int EngineId, int Row, bool Crossing, FixVec2? Withdrawal = null,
        bool GateLane = false, FixVec2? InlandPost = null);

    private readonly record struct SiegeLane(int Row, int Face, SiegeEngine? Engine, Fix64 DockSeconds = default)
    {
        public bool Gate => Engine is null;
        public int EngineId => Engine?.Id ?? -1;
        public FixVec2 Approach => FixVec2.FromInts(Face - 5, Row) + new FixVec2(Fix64.Zero, Fix64.Half);
    }

    private void PlanSiege(BattleWorld world)
    {
        _siegeLanes.Clear();
        _endangeredAssaultBridges.Clear();
        int gateRow = world.GateCentre.Y.FloorToInt();
        _siegeLanes.Add(new SiegeLane(gateRow, world.WallFaceX(gateRow), null));
        foreach (SiegeEngine engine in world.Engines)
        {
            if (!engine.Stands || engine.Kind == SiegeEngineKind.Ram
                || engine.State == SiegeEngineState.Holding || engine.HasReleasedApproach || AwaitingEquipmentRedeployment(engine))
            {
                continue;
            }

            if (_side == 0 && world.IncomingArrowsCanDestroy(engine))
            {
                _endangeredAssaultBridges.Add(engine.Id);
                continue;
            }

            int row = engine.Dock.Y.FloorToInt();
            Fix64 dockSeconds = Fix64.Zero;
            if (engine.Kind == SiegeEngineKind.Tower && engine.State == SiegeEngineState.Moving)
            {
                if (_side == 1 && !world.TowerThreatensWall(engine))
                    dockSeconds = Fix64.MaxValue;
                else if (!world.PreviewEngineTravel(engine, row, _engineRoute, out dockSeconds))
                {
                    if (_side == 0)
                        continue;
                    dockSeconds = Fix64.MaxValue;
                }
            }

            _siegeLanes.Add(new SiegeLane(row, world.WallFaceX(row), engine, dockSeconds));
        }

        if (_side == 0)
        {
            PlanEngineEscort(world);
            SiegeEngine? ram = _siegeLanes.Count > 1 && world.GateStands
                ? world.Engines.FirstOrDefault(engine => engine.Kind == SiegeEngineKind.Ram
                    && !AwaitingEquipmentRedeployment(engine) && engine.State is SiegeEngineState.Moving or SiegeEngineState.Docked)
                : null;
            _ramBreachTicks = ram is null ? null : EstimateRamBreach(world, ram);
            foreach (Squad squad in world.Squads)
            {
                if (!_assaultLanes.TryGetValue(squad.Id, out AssaultAssignment assignment) || !assignment.Crossing
                    || !squad.IsFighting || world.InsideWalls(squad.Anchor)
                    || (world.GroundAt(squad.Anchor) != Ground.Wall && !world.SquadHasTroopsOnSiegeWall(squad)))
                {
                    continue;
                }

                if (world.EngineById(assignment.EngineId) is not { State: SiegeEngineState.Docked } bridge
                    || bridge.Dock.Y.FloorToInt() != assignment.Row)
                {
                    _assaultLanes[squad.Id] = assignment with { Crossing = false, Withdrawal = world.SquadWallWithdrawalPoint(squad) };
                }
            }

            PlanGateBreachLead(world);
            PlanVisibleSiegeGuardMarches(world);
        }
        else
        {
            if (_reserveId != -1 && (_garrisonReserve < 0 || !world.Squads[_garrisonReserve].IsFighting))
            {
                Squad[] foot = world.Squads.Where(s => s.Side == 1 && s.IsFighting && IsFootMelee(world, s)).ToArray();
                _garrisonReserve = foot.Length > 1
                    ? foot.OrderByDescending(s => s.Anchor.X).ThenByDescending(s => Fix64.Abs(s.Anchor.Y - world.GateCentre.Y))
                        .ThenByDescending(s => s.Alive).First().Id
                    : -1;
            }

            if (world.GateBraceBuilder is null)
            {
                _gateBraceThreatSince = null;
            }

            SiegeEngine? ram = world.GateRamThreat();
            int? breachTicks = ram is null ? null : EstimateRamBreach(world, ram);
            SelectThreatenedSector(world, ram, breachTicks);
            PlanSecondReserve(world, breachTicks);
            SiegeEngine? ramForArchers = ram is not null && world.IncomingArrowsCanDestroy(ram) ? null : ram;
            PlanRamArchers(world, ramForArchers);
            PlanTowerVolleys(world, ramForArchers);
            _mountedAtClosedGate = world.GateStands && !world.Engines.Any(e => e.Kind == SiegeEngineKind.Ram && e.Stands)
                && SectorStrength(world, 0, gateRow, 13) > 0
                && world.Squads.Where(s => s.Side == 0 && s.IsFighting).All(s =>
                    (world.UnitTypeOf(s).Traits & (UnitTraits.Mounted | UnitTraits.Elephant | UnitTraits.Giant)) == UnitTraits.Mounted
                    && !world.InsideWalls(s.Anchor));
        }
    }

    private bool TrySiegeOrder(BattleWorld world, Squad squad, int tick, out SimCommand? order)
    {
        if (_side == 1)
        {
            order = DefendSiege(world, squad, tick);
            return true;
        }

        order = null;
        if (world.InsideWalls(squad.Anchor))
        {
            if (_assaultLanes.TryGetValue(squad.Id, out AssaultAssignment entry)
                && TryBridgeheadOrder(world, squad, entry, tick, out order))
                return true;

            _assaultLanes.Remove(squad.Id);
            return false;
        }

        if (_assaultLanes.TryGetValue(squad.Id, out AssaultAssignment current) && current.Withdrawal is { } rally)
        {
            if (!world.OutsideSiegeWall(squad.Anchor) || world.SquadHasTroopsOnSiegeWall(squad))
            {
                order = squad.Anchor == rally ? null : MoveOrder(squad, rally, tick);
                return true;
            }

            _assaultLanes.Remove(squad.Id);
        }

        if (_engineEscort is { } escort && escort.Squad == squad.Id)
        {
            _assaultLanes.Remove(squad.Id);
            Squad sortie = world.Squads[escort.Sortie];
            order = squad.Order == SquadOrderKind.Attack && squad.TargetSquadId == sortie.Id ? null : FieldAttack(squad, sortie, tick);
            return true;
        }

        UnitType unit = world.UnitTypeOf(squad);
        if (unit.Stats.IsRanged && world.HasAmmunition(squad))
        {
            // Keep bow fire on the defenders while the assault squads close.
            if (squad.Order != SquadOrderKind.Attack)
            {
                order = FieldAttack(squad, null, tick);
            }

            return true;
        }

        if (_assaultLanes.TryGetValue(squad.Id, out AssaultAssignment assignment) && assignment.Crossing
            && world.EngineById(assignment.EngineId) is { State: SiegeEngineState.Docked } crossing
            && crossing.Dock.Y.FloorToInt() == assignment.Row
            && (!_endangeredAssaultBridges.Contains(crossing.Id) || world.GroundAt(squad.Anchor) == Ground.Wall
                || world.SquadHasTroopsOnSiegeWall(squad))
            && Math.Abs(squad.Anchor.Y.FloorToInt() - assignment.Row) <= (crossing.Kind == SiegeEngineKind.Tower
                ? SiegeRules.TowerReach : SiegeRules.LadderReach))
        {
            // Formation drift during a crossing must not send the vanguard back outside.
            order = MoveOrder(squad, BridgeLanding(world, assignment.Row), tick);
            return true;
        }

        SiegeLane lane = SelectAssaultLane(world, squad, unit);
        if (lane.Gate)
        {
            bool open = !world.GateStands;
            int row = open ? OpenGateLane(world, squad) : lane.Row;
            _assaultLanes[squad.Id] = new AssaultAssignment(lane.EngineId, row, Crossing: false, GateLane: open);
            FixVec2 target = InnerPosition(world, row, 7);
            order = MoveOrder(squad, open ? target + new FixVec2(Fix64.Zero, Fix64.Half) : target, tick);
            return true;
        }

        Fix64 setback = BridgeQueueSetback(world, squad, lane);
        FixVec2 approach = lane.Approach;
        if (setback > Fix64.Zero)
        {
            approach = new FixVec2(Fix64.Max(Fix64.One, approach.X - setback), approach.Y);
        }

        // Align outside the wall before crossing. A diagonal order from afar would send the pathfinder to the gate.
        bool aligned = setback == Fix64.Zero && lane.Engine!.State == SiegeEngineState.Docked
            && squad.Anchor.X >= Fix64.FromInt(lane.Face - 7) && Fix64.Abs(squad.Anchor.Y - approach.Y) <= Fix64.Half;
        _assaultLanes[squad.Id] = new AssaultAssignment(lane.EngineId, lane.Row, aligned);
        if (aligned || squad.Order != SquadOrderKind.Hold || FixVec2.DistanceSquared(squad.Anchor, approach) > Fix64.FromFraction(1, 4))
        {
            order = MoveOrder(squad, aligned ? BridgeLanding(world, lane.Row) : approach, tick);
        }
        return true;
    }

    private void PlanEngineEscort(BattleWorld world)
    {
        var previous = _engineEscort;
        _engineEscort = null;
        var best = (Approach: Fix64.MaxValue, Response: Fix64.MaxValue);
        foreach (Squad sortie in world.Squads)
        {
            if (sortie.Side != 1 || !sortie.IsFighting || sortie.Hidden || sortie.Order != SquadOrderKind.SabotageEngine
                || !world.OutsideSiegeWall(sortie.Anchor) || world.EngineById(sortie.TargetSquadId) is not { Stands: true } engine
                || engine.Kind == SiegeEngineKind.Ladder || _endangeredAssaultBridges.Contains(engine.Id))
            {
                continue;
            }

            Fix64 approach = FixVec2.DistanceSquared(sortie.Anchor, engine.Position);
            if (approach > EngineEscortRangeSquared)
            {
                continue;
            }

            foreach (Squad squad in world.Squads)
            {
                if (squad.Side != 0 || !squad.IsFighting || squad.Morale < ReadyMorale || !world.OutsideSiegeWall(squad.Anchor)
                    || (_assaultLanes.TryGetValue(squad.Id, out AssaultAssignment task) && (task.Crossing || task.Withdrawal.HasValue)))
                {
                    continue;
                }

                UnitType unit = world.UnitTypeOf(squad);
                Fix64 response = FixVec2.DistanceSquared(squad.Anchor, sortie.Anchor);
                if (unit.Stats.IsRanged || (unit.Traits & (UnitTraits.Elephant | UnitTraits.Giant)) != 0
                    || unit.Stats.Speed <= Fix64.Zero || response > EngineEscortRangeSquared || world.SquadHasTroopsOnSiegeWall(squad))
                {
                    continue;
                }

                var score = (Approach: approach, Response: previous == (squad.Id, sortie.Id) ? Fix64.Zero
                    : response / (unit.Stats.Speed * unit.Stats.Speed));
                if (score.CompareTo(best) < 0)
                {
                    best = score;
                    _engineEscort = (squad.Id, sortie.Id);
                }
            }
        }
    }

    private int OpenGateLane(BattleWorld world, Squad squad)
    {
        if (_assaultLanes.TryGetValue(squad.Id, out AssaultAssignment previous) && previous.GateLane)
        {
            return previous.Row;
        }

        _occupiedGateRows.Clear();
        foreach ((int id, AssaultAssignment assignment) in _assaultLanes)
        {
            Squad other = world.Squads[id];
            if (assignment.GateLane && other.IsFighting && !world.InsideWalls(other.Anchor))
            {
                _occupiedGateRows.Add(assignment.Row);
            }
        }

        return world.GateAssaultRow(squad.Anchor, _occupiedGateRows);
    }

    private Fix64 BridgeQueueSetback(BattleWorld world, Squad squad, SiegeLane lane)
    {
        Fix64 setback = Fix64.Zero;
        Fix64 distance = FixVec2.DistanceSquared(squad.Anchor, lane.Approach);
        foreach ((int id, AssaultAssignment other) in _assaultLanes)
        {
            Squad ahead = world.Squads[id];
            if (id == squad.Id || other.EngineId < 0 || !ahead.IsFighting || world.InsideWalls(ahead.Anchor)
                || (other.EngineId != lane.EngineId && other.Row != lane.Row))
            {
                continue;
            }

            if (other.Withdrawal.HasValue)
            {
                if (other.Row == lane.Row && (!world.OutsideSiegeWall(ahead.Anchor) || world.SquadHasTroopsOnSiegeWall(ahead)))
                {
                    setback += SiegeRules.AssaultQueueSpacing(ahead);
                }

                continue;
            }

            Fix64 otherDistance = FixVec2.DistanceSquared(ahead.Anchor, lane.Approach);
            bool alreadyCrossing = other.Crossing && other.Row == lane.Row
                && world.EngineById(other.EngineId) is { State: SiegeEngineState.Docked } bridge
                && bridge.Dock.Y.FloorToInt() == lane.Row;
            if (alreadyCrossing || otherDistance < distance || (otherDistance == distance && id < squad.Id))
            {
                setback += SiegeRules.AssaultQueueSpacing(ahead);
            }
        }

        return setback;
    }

    private void PlanGateBreachLead(BattleWorld world)
    {
        bool NeedsGate(Squad squad) => squad.Side == 0 && squad.IsFighting
            && (world.UnitTypeOf(squad).Traits & (UnitTraits.Mounted | UnitTraits.Elephant | UnitTraits.Giant)) == UnitTraits.Mounted
            && world.OutsideSiegeWall(squad.Anchor);
        if (!world.GateStands || _siegeLanes.Count <= 1
            || world.Engines.Any(engine => engine.Kind == SiegeEngineKind.Ram && engine.Stands)
            || !world.Squads.Any(NeedsGate))
        {
            _gateBreachLead = -1;
            return;
        }

        bool Available(Squad squad) => squad.Side == 0 && squad.IsFighting && squad.Id != _engineEscort?.Squad
            && IsFootMelee(world, squad) && world.OutsideSiegeWall(squad.Anchor) && !world.SquadHasTroopsOnSiegeWall(squad)
            && (!_assaultLanes.TryGetValue(squad.Id, out AssaultAssignment assignment)
                || (!assignment.Crossing && !assignment.Withdrawal.HasValue));
        if (_gateBreachLead >= 0 && Available(world.Squads[_gateBreachLead]))
        {
            return;
        }

        // Keep a foot squad pressing the gate so the mounted wing can follow the assault through.
        Squad? lead = world.Squads.Where(Available)
            .MinBy(squad => FixVec2.DistanceSquared(squad.Anchor, world.GateCentre) / Math.Max(1, squad.Alive));
        _gateBreachLead = lead?.Id ?? -1;
    }

    private void PlanVisibleSiegeGuardMarches(BattleWorld world)
    {
        _marchingSiegeGuards.Clear();
        if (_siegeLanes.Count < 2)
            return;

        foreach (Squad guard in world.Squads)
        {
            if (guard.Side != 1 || guard.Hidden || !guard.IsFighting || guard.Order != SquadOrderKind.MoveTo
                || !world.InsideWalls(guard.Anchor) || !world.InsideWalls(guard.TargetPosition)
                || !guard.Path.Skip(guard.PathIndex).All(world.InsideWalls))
                continue;

            Fix64 seconds = world.SiegeReinforcementTravelSeconds(guard, guard.TargetPosition, followCurrentPath: true);
            _marchingSiegeGuards.Add((guard, seconds));
        }
    }

    private int IncomingSiegeGuardStrength(BattleWorld world, SiegeLane lane, Fix64 approachDistance, Fix64 pace)
    {
        if (_marchingSiegeGuards.Count == 0 || pace <= Fix64.Zero)
            return 0;

        Fix64 ready = lane.DockSeconds;
        if (lane.Gate && world.GateStands)
        {
            if (_ramBreachTicks is not int gateTicks || gateTicks > SimClock.BattleTicks(MaximumRamWaitSeconds))
                return 0;
            ready = Fix64.FromFraction(gateTicks, SimClock.BattleTicksPerSecond);
        }

        FixVec2 wall = InnerPosition(world, lane.Row, 0);
        int inner = world.WallInsideX(lane.Row);
        Fix64 crossing = Fix64.FromInt(Math.Max(6, inner + 3 - lane.Approach.X.FloorToInt())) / pace;
        Fix64 arrival = Fix64.Max(ready, approachDistance / pace) + crossing;
        Fix64 postRange = Fix64.FromInt(12 * 12);
        Fix64 visibleMarchRange = Fix64.FromInt(26 * 26);
        int incoming = 0;
        foreach (var (guard, seconds) in _marchingSiegeGuards)
        {
            Fix64 from = FixVec2.DistanceSquared(guard.Anchor, wall);
            if (seconds <= arrival && from > postRange && from <= visibleMarchRange
                && FixVec2.DistanceSquared(guard.TargetPosition, wall) <= postRange)
                incoming += guard.Alive;
        }
        return incoming;
    }

    private SiegeLane SelectAssaultLane(BattleWorld world, Squad squad, UnitType unit)
    {
        SiegeLane best = _siegeLanes[0];
        if (squad.Id == _gateBreachLead)
        {
            return best;
        }

        Fix64 bestCost = Fix64.MaxValue;
        bool mounted = (unit.Traits & UnitTraits.Mounted) != 0;
        bool breaker = (unit.Traits & (UnitTraits.Elephant | UnitTraits.Giant)) != 0;
        bool sapper = (unit.Traits & UnitTraits.StoneFooted) != 0;
        int ramWaitSeconds = int.MaxValue;
        if (_ramBreachTicks is int breachTicks)
        {
            ramWaitSeconds = SecondsAfterSquadArrival(world, squad, best.Approach, breachTicks);
        }

        bool ramSupportsAssault = ramWaitSeconds <= MaximumRamWaitSeconds;
        int ramBonus = ramSupportsAssault ? 12 - Math.Max(0, ramWaitSeconds - 12) / 4 : 0;
        int gateDamagePercent = ramSupportsAssault || breaker || sapper ? 100 : world.OrdinaryGateDamagePercent;
        int gateEffort = (int)((long)world.GateResistance * 100 / (1300 * gateDamagePercent));
        bool hasPrevious = _assaultLanes.TryGetValue(squad.Id, out AssaultAssignment previous);
        Fix64 pace = SiegeApproachPace(world, squad, unit);
        foreach (SiegeLane lane in _siegeLanes)
        {
            if (!lane.Gate && (mounted || breaker))
            {
                continue;
            }

            bool dockedTower = lane.Engine is { Kind: SiegeEngineKind.Tower, State: SiegeEngineState.Docked };
            bool damaged = dockedTower && lane.Engine!.BridgeDamaged;
            Fix64 bridgeDelay = damaged ? DamagedBridgeDelay(world, lane) : Fix64.Zero;
            int entryCost = lane.Gate ? (world.GateStands ? 8 + gateEffort - ramBonus - (breaker ? 14 : 0) : -15)
                : dockedTower ? 4 : 11;
            int defenders = SectorStrength(world, side: 1, lane.Row, within: 12);
            int congestion = _assaultLanes.Count(entry => entry.Key != squad.Id && world.Squads[entry.Key].IsFighting
                && (entry.Value.EngineId == lane.EngineId || entry.Value.Row == lane.Row));
            FixVec2 toward = lane.Approach - squad.Anchor;
            Fix64 approachDistance = toward.Length;
            // Uncommitted troops see reinforcements heading for the landing, while a crossing in progress stays locked.
            defenders += IncomingSiegeGuardStrength(world, lane, approachDistance, pace);
            // A bridge that will still be rolling when the troops reach the wall leaves them waiting under fire.
            Fix64 waitDistance = Fix64.Max(Fix64.Zero, lane.DockSeconds * pace - approachDistance);
            int stay = hasPrevious && previous.EngineId == lane.EngineId ? damaged ? 5 : 12 : 0;
            Fix64 cost = approachDistance + Fix64.FromInt(entryCost + defenders / 6 + congestion * 9 - stay)
                + bridgeDelay * (2 + congestion) + Fix64.Min(Fix64.FromInt(24), waitDistance / 2);
            for (int sample = 1; sample <= 3; sample++)
            {
                Ground ground = world.GroundAt(squad.Anchor + toward * Fix64.FromFraction(sample, 3));
                cost += (Fix64.One - Battlefield.SpeedFactor(ground, unit.Traits, mounted)) * 10;
            }

            if (cost < bestCost)
            {
                best = lane;
                bestCost = cost;
            }
        }

        return best;
    }

    // Extra time on the wall measured in equivalent tiles of ordinary marching.
    private static Fix64 DamagedBridgeDelay(BattleWorld world, SiegeLane lane)
    {
        int width = world.WallInsideX(lane.Row) - lane.Face;
        Fix64 intact = SiegeRules.TowerWallPace(damaged: false);
        Fix64 damaged = SiegeRules.TowerWallPace(damaged: true);
        return Fix64.FromInt(width) * (Fix64.One / damaged - Fix64.One / intact);
    }

    private void PlanRamArchers(BattleWorld world, SiegeEngine? ram)
    {
        _ramArcherId = -1;
        _ramVolleyEngineId = -1;
        if (ram is null)
        {
            return;
        }

        bool focus = FireRules.Burns(world.Weather)
            && (ram.State == SiegeEngineState.Docked || world.GateResistance <= world.GateStartingHp / 3)
            && SectorStrength(world, 0, world.GateCentre.Y.FloorToInt(), within: 17) == 0;
        Fix64 shortestMarch = Fix64.MaxValue;
        foreach (Squad squad in world.Squads)
        {
            if (squad.Side != 1 || !squad.IsFighting || squad.BlindTicks > 0)
            {
                continue;
            }

            UnitType unit = world.UnitTypeOf(squad);
            if (!unit.Stats.IsRanged || !world.HasAmmunition(squad)
                || NearbySiegeEnemy(world, squad, inside: true, reach: 9) is not null)
            {
                continue;
            }

            Fix64 range = unit.Stats.Range * Battlefield.RangeFactor(Ground.Wall) * WeatherRules.RangeFactor(world.Weather);
            if (world.GroundAt(squad.Anchor) == Ground.Wall
                && FixVec2.DistanceSquared(squad.Anchor, ram.Dock) <= range * range / 2)
            {
                // Reuse the squad already covering the gate and leave the rest of the wall manned.
                _ramArcherId = -1;
                Fix64 firingRange = world.IsBastionTile(squad.Anchor) ? range * SiegeRules.BastionEngineRange : range;
                if (focus && FixVec2.DistanceSquared(squad.Anchor, ram.Position) <= firingRange * firingRange / 2)
                {
                    _ramArcherId = squad.Id;
                    _ramVolleyEngineId = ram.Id;
                }

                return;
            }

            FixVec2 post = world.EngineFiringPost(ram.Dock, squad.Anchor);
            Fix64 march = FixVec2.DistanceSquared(squad.Anchor, post);
            Fix64 postRange = world.IsBastionTile(post) ? range * SiegeRules.BastionEngineRange : range;
            if (march < shortestMarch && world.GroundAt(post) == Ground.Wall
                && FixVec2.DistanceSquared(post, ram.Dock) <= postRange * postRange)
            {
                _ramArcherId = squad.Id;
                _ramArcherPost = post;
                shortestMarch = march;
            }
        }
    }

    private void PlanTowerVolleys(BattleWorld world, SiegeEngine? ram)
    {
        _towerVolleys.Clear();
        _towerVolleyCandidates.Clear();
        _assignedVolleyTowers.Clear();
        if (!FireRules.Burns(world.Weather))
        {
            return;
        }

        foreach (SiegeLane lane in _siegeLanes)
        {
            if (lane.Engine is not { } tower || !world.TowerThreatensWall(tower) || world.IncomingArrowsCanDestroy(tower))
            {
                continue;
            }

            foreach (Squad squad in world.Squads)
            {
                if (squad.Side != 1 || squad.Id == _ramArcherId || squad.BlindTicks > 0 || squad.Morale < ReadyMorale
                    || !world.CanTargetEngine(squad, tower, SquadOrderKind.BurnEngine)
                    || NearbySiegeEnemy(world, squad, inside: true, reach: 9) is not null)
                {
                    continue;
                }

                Fix64 range = world.UnitTypeOf(squad).Stats.Range * Battlefield.RangeFactor(Ground.Wall)
                    * WeatherRules.RangeFactor(world.Weather);
                Fix64 rangeSquared = range * range;
                if (ram is not null && world.GroundAt(squad.Anchor) == Ground.Wall
                    && FixVec2.DistanceSquared(squad.Anchor, ram.Dock) <= rangeSquared / 2)
                {
                    continue;
                }

                FixVec2 post = world.EngineFiringPost(tower.Dock, squad.Anchor);
                Fix64 march = FixVec2.DistanceSquared(squad.Anchor, post);
                Fix64 postRange = world.IsBastionTile(post) ? range * SiegeRules.BastionEngineRange : range;
                if (march > MaximumTowerArcherMarchSquared || world.GroundAt(post) != Ground.Wall
                    || FixVec2.DistanceSquared(post, tower.Dock) > postRange * postRange)
                {
                    continue;
                }

                bool alreadyTargeting = squad.Order == SquadOrderKind.BurnEngine && squad.TargetSquadId == tower.Id;
                Fix64 cost = march + FixVec2.DistanceSquared(tower.Position, tower.Dock) / 2
                    + Fix64.FromInt(tower.Hp / 30 - (alreadyTargeting ? 40 : 0));
                _towerVolleyCandidates.Add(new TowerVolley(squad.Id, tower.Id, cost));
            }
        }

        _towerVolleyCandidates.Sort(static (a, b) => (a.Cost, a.EngineId, a.SquadId).CompareTo((b.Cost, b.EngineId, b.SquadId)));
        foreach (TowerVolley volley in _towerVolleyCandidates)
        {
            if (_assignedVolleyTowers.Add(volley.EngineId))
            {
                _checkedVolleySquads.Clear();
                AssignTowerVolley(volley.EngineId);
            }
        }
    }

    private bool AssignTowerVolley(int engineId)
    {
        foreach (TowerVolley candidate in _towerVolleyCandidates)
        {
            if (candidate.EngineId == engineId && !_checkedVolleySquads.Contains(candidate.SquadId)
                && _towerVolleys.TryAdd(candidate.SquadId, engineId))
            {
                return true;
            }
        }

        // Move a current assignment only when it lets another tower receive its own squad.
        foreach (TowerVolley candidate in _towerVolleyCandidates)
        {
            if (candidate.EngineId == engineId && _checkedVolleySquads.Add(candidate.SquadId)
                && _towerVolleys.TryGetValue(candidate.SquadId, out int otherEngine) && AssignTowerVolley(otherEngine))
            {
                _towerVolleys[candidate.SquadId] = engineId;
                return true;
            }
        }

        return false;
    }

    private static int SecondsAfterSquadArrival(BattleWorld world, Squad squad, FixVec2 target, int breachTicks)
    {
        Fix64 pace = SiegeApproachPace(world, squad, world.UnitTypeOf(squad));
        Fix64 arrival = pace > Fix64.Zero ? FixVec2.Distance(squad.Anchor, target) / pace : Fix64.Zero;
        Fix64 remaining = Fix64.FromFraction(breachTicks, SimClock.BattleTicksPerSecond) - arrival;
        return Fix64.Ceiling(Fix64.Max(Fix64.Zero, remaining)).FloorToInt();
    }

    private static Fix64 SiegeApproachPace(BattleWorld world, Squad squad, UnitType unit) =>
        unit.Stats.Speed * WeatherRules.SpeedFactor(world.Weather, (unit.Traits & UnitTraits.Mounted) != 0)
        * Flanking.SpeedFactor(squad.Formation);

    private void SelectThreatenedSector(BattleWorld world, SiegeEngine? ram, int? gateBreachTicks)
    {
        int bestRow = -1;
        int bestThreat = 0;
        int gateThreat = 0;
        if (ram is not null && gateBreachTicks is int breachTicks)
        {
            int gateRow = world.GateCentre.Y.FloorToInt();
            int seconds = _garrisonReserve >= 0
                ? SecondsAfterSquadArrival(world, world.Squads[_garrisonReserve], InnerPosition(world, gateRow, 5), breachTicks)
                : Fix64.Ceiling(Fix64.FromFraction(breachTicks, SimClock.BattleTicksPerSecond)).FloorToInt();
            // Dispatch before the gate falls, even if the ram is still finishing its approach.
            int imminent = Math.Max(0, 12 - seconds);
            gateThreat = (ram.State == SiegeEngineState.Docked ? 30 : 18) + imminent * 3;
        }

        foreach (SiegeLane lane in _siegeLanes)
        {
            int attackers = SectorStrength(world, side: 0, lane.Row, within: 23);
            int ramThreat = lane.Gate ? gateThreat : 0;
            int towerThreat = lane.Engine is { } tower && world.TowerThreatensWall(tower)
                ? tower.State == SiegeEngineState.Docked ? 28 : 16
                : 0;
            if (attackers == 0 && ramThreat == 0 && towerThreat == 0)
            {
                continue;
            }

            int opening = lane.Gate ? !world.GateStands ? 30 : world.GateResistance <= world.GateStartingHp / 3 ? 17 : 0
                : lane.Engine!.Kind == SiegeEngineKind.Ladder ? 12 : 0;
            int score = attackers + opening + ramThreat + towerThreat - SectorStrength(world, side: 1, lane.Row, within: 9, exclude: _garrisonReserve) / 2
                + (lane.Row == _defenseRow ? 9 : 0);
            if (score > bestThreat)
            {
                bestThreat = score;
                bestRow = lane.Row;
            }
        }

        // A breach also matters after the attackers leave its row.
        foreach (Squad intruder in world.Squads)
        {
            if (intruder.Side == 0 && intruder.IsFighting && !intruder.Hidden && world.InsideWalls(intruder.Anchor))
            {
                int row = intruder.Anchor.Y.FloorToInt();
                int score = 45 + intruder.Alive - SectorStrength(world, side: 1, row, within: 9, exclude: _garrisonReserve) / 2
                    + (row == _defenseRow ? 9 : 0);
                if (score > bestThreat)
                {
                    bestThreat = score;
                    bestRow = row;
                }
            }
        }

        // A separate threat can draw fresh reserves without stripping the current breach.
        if (_garrisonReserve >= 0 && _defenseRow >= 0 && bestRow >= 0 && Math.Abs(bestRow - _defenseRow) >= SeparateBreachRows
            && NeededAtBreach(world, world.Squads[_garrisonReserve], _defenseRow))
            return;

        _defenseRow = bestRow;
    }

    private bool FlankNeedsReserve(BattleWorld world, Squad reserve) => _siegeLanes.Any(lane =>
        !lane.Gate && lane.Engine is { State: SiegeEngineState.Docked }
        && SectorStrength(world, 0, lane.Row, 15)
            > SectorStrength(world, 1, lane.Row, 15, exclude: reserve.Id) + reserve.Alive / 2);

    private bool ShouldBraceGate(BattleWorld world, Squad squad)
    {
        if (squad.Morale < ReadyMorale || !world.CanBuildGateBrace(squad) || world.GateBraceUnderThreat
            || FlankNeedsReserve(world, squad))
        {
            return false;
        }

        SiegeEngine? ram = world.Engines.FirstOrDefault(engine => engine.Kind == SiegeEngineKind.Ram
            && engine.State == SiegeEngineState.Moving);
        if (ram is null)
        {
            return false;
        }

        Fix64 approach = FixVec2.Distance(ram.Position, ram.Dock);
        if (approach > Fix64.FromInt(42))
        {
            return false;
        }

        Fix64 footSpeed = world.UnitTypeOf(squad).Stats.Speed * WeatherRules.SpeedFactor(world.Weather, mounted: false);
        Fix64 work = Fix64.FromFraction(BattleWorld.GateBraceDuration, SimClock.BattleTicksPerSecond);
        Fix64 timeToBrace = FixVec2.Distance(squad.Anchor, world.GateBracePost) / footSpeed + work;
        Fix64 ramSpeed = SiegeRules.SpeedPerTick * SimClock.BattleTicksPerSecond;
        return timeToBrace + Fix64.FromInt(2) < approach / ramSpeed;
    }

    private SimCommand? DefendSiege(BattleWorld world, Squad squad, int tick)
    {
        int gateRow = world.GateCentre.Y.FloorToInt();
        bool reserve = squad.Id == _garrisonReserve;
        bool ranged = world.UnitTypeOf(squad).Stats.IsRanged && world.HasAmmunition(squad);
        Reinforcement? aid = _secondReserve is { } task && task.SquadId == squad.Id ? task : null;
        FixVec2? guardedPost = aid?.Post;
        if (reserve && _defenseRow >= 0 && NeededAtBreach(world, squad, _defenseRow))
            guardedPost = InnerPosition(world, _defenseRow, 5);
        Squad? inside = NearbySiegeEnemy(world, squad, inside: true, reach: ranged ? 9 : 28, protecting: guardedPost);
        if (world.GateBraceBuilder == squad && inside is null)
        {
            if (!world.GateBraceUnderThreat && !FlankNeedsReserve(world, squad))
            {
                _gateBraceThreatSince = null;
                return null;
            }

            _gateBraceThreatSince ??= tick;
            return tick - _gateBraceThreatSince.Value >= GateBraceDiversionTicks
                ? FieldCommand(squad, SquadOrderKind.Hold, tick) : null;
        }

        if (reserve && TryEquipmentSortie(world, squad, inside, tick, out SimCommand? sortie))
        {
            return sortie;
        }

        if (inside is not null)
        {
            return squad.Order == SquadOrderKind.Attack && squad.TargetSquadId == inside.Id ? null : FieldAttack(squad, inside, tick);
        }

        if (aid is { } reinforcement)
        {
            return SecondReserveOrder(squad, reinforcement, tick);
        }

        if (reserve && ShouldBraceGate(world, squad))
        {
            return FieldCommand(squad, SquadOrderKind.BraceGate, tick);
        }

        if (squad.Id == _ramArcherId && _ramVolleyEngineId < 0)
        {
            return MoveOrder(squad, _ramArcherPost, tick);
        }

        int volleyTarget = squad.Id == _ramArcherId ? _ramVolleyEngineId
            : _towerVolleys.GetValueOrDefault(squad.Id, -1);
        if (volleyTarget >= 0)
        {
            return squad.Order == SquadOrderKind.BurnEngine && squad.TargetSquadId == volleyTarget ? null
                : FieldCommand(squad, SquadOrderKind.BurnEngine, tick, volleyTarget);
        }

        if (ranged && _mountedAtClosedGate)
        {
            // Riders stranded at a closed gate are within reach from the gatehouse wings.
            int row = gateRow + (squad.Anchor.Y < world.GateCentre.Y ? -8 : 8);
            FixVec2 battlement = InnerPosition(world, row, 0);
            if (world.GroundAt(battlement) == Ground.Wall && FixVec2.DistanceSquared(squad.Anchor, battlement) > Fix64.One)
            {
                return MoveOrder(squad, battlement, tick);
            }
        }

        if (reserve && !world.GateStands)
        {
            Squad? exposed = NearbySiegeEnemy(world, squad, inside: false, reach: 22);
            bool fresh = squad.Morale >= ReadyMorale && squad.Alive * 2 >= squad.SoldierCount;
            if (!_counterUsed && fresh && exposed is not null
                && Fix64.Abs(exposed.Anchor.Y - world.GateCentre.Y) <= Fix64.FromInt(9)
                && SectorStrength(world, 1, gateRow, 19) * 5 >= SectorStrength(world, 0, gateRow, 23) * 6)
            {
                _counterUsed = true;
                _counterUntil = tick + CounterattackTicks;
            }

            if (tick < _counterUntil && fresh && exposed is not null)
            {
                return squad.Order == SquadOrderKind.Attack && squad.TargetSquadId == exposed.Id ? null : FieldAttack(squad, exposed, tick);
            }

            if (!world.InsideWalls(squad.Anchor))
            {
                // Return through the gate before answering a threat further along the wall.
                return MoveOrder(squad, InnerPosition(world, gateRow, 5), tick);
            }
        }

        if (reserve && _defenseRow >= 0 && !ranged)
        {
            int? gatePressure = _defenseRow == gateRow ? world.OpenGatePressureRow() : null;
            FixVec2 station = InnerPosition(world, gatePressure ?? _defenseRow, 5);
            Fix64 tolerance = gatePressure.HasValue ? Fix64.One : WingDriftSquared;
            if (FixVec2.DistanceSquared(squad.Anchor, station) > tolerance)
            {
                return squad.Order == SquadOrderKind.MoveTo && FixVec2.DistanceSquared(squad.TargetPosition, station) <= tolerance
                    ? null : MoveOrder(squad, station, tick);
            }
        }

        return squad.Order == SquadOrderKind.Hold ? null : FieldCommand(squad, SquadOrderKind.Hold, tick);
    }

    private static Squad? NearbySiegeEnemy(BattleWorld world, Squad squad, bool inside, int reach, FixVec2? protecting = null)
    {
        Squad? best = null;
        Fix64 distance = Fix64.FromInt(reach * reach);
        foreach (Squad foe in world.Squads)
        {
            if (foe.Side == squad.Side || !foe.IsFighting || foe.Hidden)
            {
                continue;
            }

            bool overWall = world.InsideWalls(foe.Anchor) || world.GroundAt(foe.Anchor) == Ground.Wall;
            if (overWall != inside)
            {
                continue;
            }

            Fix64 next = FixVec2.DistanceSquared(squad.Anchor, foe.Anchor);
            // A posted reserve only intercepts near its breach or in immediate self-defense.
            if (protecting is { } post && next > ImmediateDefenseSquared
                && Fix64.Abs(foe.Anchor.Y - post.Y) > Fix64.FromInt(ImmediateDefenseRange))
            {
                continue;
            }

            if (next < distance)
            {
                distance = next;
                best = foe;
            }
        }

        return best;
    }

    private static FixVec2 InnerPosition(BattleWorld world, int row, int depth) =>
        new(world.GateCentre.X + Fix64.FromInt(depth), Fix64.FromInt(row));

    private static FixVec2 BridgeLanding(BattleWorld world, int row) =>
        InnerPosition(world, row, 5) + new FixVec2(Fix64.Zero, Fix64.Half);

    private static int SectorStrength(BattleWorld world, int side, int row, int within, int exclude = -1)
    {
        int total = 0;
        FixVec2 centre = InnerPosition(world, row, 0);
        foreach (Squad squad in world.Squads)
        {
            if (squad.Id != exclude && squad.Side == side && squad.IsFighting && !squad.Hidden
                && FixVec2.DistanceSquared(squad.Anchor, centre) <= Fix64.FromInt(within * within))
            {
                total += squad.Alive;
            }
        }

        return total;
    }
}
