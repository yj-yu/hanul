using Hanul.Sim.Content;
using Hanul.Sim.Core;
using Hanul.Sim.Numerics;

namespace Hanul.Sim.Battle.Ai;

public sealed partial class BattleAi
{
    private const int CounterattackTicks = 8 * SimClock.BattleTicksPerSecond;
    private static readonly Fix64 MaximumTowerArcherMarchSquared = Fix64.FromInt(18 * 18);
    private readonly List<SiegeLane> _siegeLanes = new();
    private readonly Dictionary<int, int> _assaultRows = new();
    private int _defenseRow = -1;
    private int _garrisonReserve = -1;
    private int _counterUntil = -1;
    private bool _counterUsed;
    private bool _mountedAtClosedGate;
    private int _ramArcherId = -1;
    private FixVec2 _ramArcherPost;
    private (int SquadId, int EngineId)? _towerVolley;

    private readonly record struct SiegeLane(int Row, int Face, SiegeEngine? Engine)
    {
        public bool Gate => Engine is null;
        public FixVec2 Approach => FixVec2.FromInts(Face - 5, Row) + new FixVec2(Fix64.Zero, Fix64.Half);
    }

    private void PlanSiege(BattleWorld world)
    {
        _siegeLanes.Clear();
        int gateRow = world.GateCentre.Y.FloorToInt();
        _siegeLanes.Add(new SiegeLane(gateRow, world.WallFaceX(gateRow), null));
        foreach (SiegeEngine engine in world.Engines)
        {
            if (!engine.Stands || engine.State == SiegeEngineState.Holding || engine.Kind == SiegeEngineKind.Ram)
            {
                continue;
            }

            int row = engine.Dock.Y.FloorToInt();
            _siegeLanes.Add(new SiegeLane(row, world.WallFaceX(row), engine));
        }

        if (_side == 1)
        {
            if (_reserveId != -1 && (_garrisonReserve < 0 || !world.Squads[_garrisonReserve].IsFighting))
            {
                Squad[] foot = world.Squads.Where(s => s.Side == 1 && s.IsFighting && IsFootMelee(world, s)).ToArray();
                _garrisonReserve = foot.Length > 1
                    ? foot.OrderByDescending(s => s.Anchor.X).ThenByDescending(s => Fix64.Abs(s.Anchor.Y - world.GateCentre.Y))
                        .ThenByDescending(s => s.Alive).First().Id
                    : -1;
            }

            SiegeEngine? ram = world.GateRamThreat();
            SelectThreatenedSector(world, ram);
            PlanRamArchers(world, ram);
            PlanTowerVolley(world, ram);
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
            _assaultRows.Remove(squad.Id);
            return false;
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

        SiegeLane lane = SelectAssaultLane(world, squad, unit);
        _assaultRows[squad.Id] = lane.Row;
        FixVec2 inside = InnerPosition(world, lane.Row, lane.Gate ? 7 : 5);
        if (lane.Gate)
        {
            // Aim beyond the gate. The formation stops at the shut leaves and its vanguard batters them.
            order = MoveOrder(squad, inside, tick);
            return true;
        }

        // Align outside the wall before crossing. A diagonal order from afar would send the pathfinder to the gate.
        bool aligned = lane.Engine!.State == SiegeEngineState.Docked && squad.Anchor.X >= Fix64.FromInt(lane.Face - 7)
            && Fix64.Abs(squad.Anchor.Y - lane.Approach.Y) <= Fix64.Half;
        order = MoveOrder(squad, aligned ? inside + new FixVec2(Fix64.Zero, Fix64.Half) : lane.Approach, tick);
        return true;
    }

    private SiegeLane SelectAssaultLane(BattleWorld world, Squad squad, UnitType unit)
    {
        SiegeLane best = _siegeLanes[0];
        Fix64 bestCost = Fix64.MaxValue;
        bool ram = world.Engines.Any(e => e.Kind == SiegeEngineKind.Ram
            && e.State is SiegeEngineState.Moving or SiegeEngineState.Docked);
        bool mounted = (unit.Traits & UnitTraits.Mounted) != 0;
        bool breaker = (unit.Traits & (UnitTraits.Elephant | UnitTraits.Giant)) != 0;
        bool sapper = (unit.Traits & UnitTraits.StoneFooted) != 0;
        int gateDamagePercent = ram || breaker || sapper ? 100 : world.OrdinaryGateDamagePercent;
        int gateEffort = (int)((long)world.GateHp * 100 / (1300 * gateDamagePercent));
        int previous = _assaultRows.GetValueOrDefault(squad.Id, -1);
        foreach (SiegeLane lane in _siegeLanes)
        {
            if (!lane.Gate && (mounted || breaker))
            {
                continue;
            }

            int entryCost = lane.Gate ? (world.GateStands ? 8 + gateEffort - (ram ? 12 : 0) - (breaker ? 14 : 0) : -15)
                : lane.Engine is { Kind: SiegeEngineKind.Tower, State: SiegeEngineState.Docked } tower
                    ? tower.BridgeDamaged ? 9 : 4
                    : 11;
            int defenders = SectorStrength(world, side: 1, lane.Row, within: 12);
            int congestion = _assaultRows.Count(entry => entry.Key != squad.Id && entry.Value == lane.Row && world.Squads[entry.Key].IsFighting);
            FixVec2 toward = lane.Approach - squad.Anchor;
            Fix64 cost = toward.Length + Fix64.FromInt(entryCost + defenders / 6 + congestion * 9 - (previous == lane.Row ? 12 : 0));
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

    private void PlanRamArchers(BattleWorld world, SiegeEngine? ram)
    {
        _ramArcherId = -1;
        if (ram is null)
        {
            return;
        }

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
                // An archer already covers the gate. Leave the rest of the wall manned.
                _ramArcherId = -1;
                return;
            }

            FixVec2 post = world.EngineFiringPost(ram.Dock, squad.Anchor);
            Fix64 march = FixVec2.DistanceSquared(squad.Anchor, post);
            if (march < shortestMarch && world.GroundAt(post) == Ground.Wall
                && FixVec2.DistanceSquared(post, ram.Dock) <= range * range)
            {
                _ramArcherId = squad.Id;
                _ramArcherPost = post;
                shortestMarch = march;
            }
        }
    }

    private void PlanTowerVolley(BattleWorld world, SiegeEngine? ram)
    {
        _towerVolley = null;
        if (!FireRules.Burns(world.Weather))
        {
            return;
        }

        Fix64 bestCost = Fix64.MaxValue;
        foreach (SiegeLane lane in _siegeLanes)
        {
            if (lane.Engine is not { } tower || !world.TowerThreatensWall(tower))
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
                if (march > MaximumTowerArcherMarchSquared || world.GroundAt(post) != Ground.Wall
                    || FixVec2.DistanceSquared(post, tower.Dock) > rangeSquared)
                {
                    continue;
                }

                bool alreadyTargeting = squad.Order == SquadOrderKind.BurnEngine && squad.TargetSquadId == tower.Id;
                Fix64 cost = march + FixVec2.DistanceSquared(tower.Position, tower.Dock) / 2
                    + Fix64.FromInt(tower.Hp / 30 - (alreadyTargeting ? 40 : 0));
                if (cost < bestCost)
                {
                    _towerVolley = (squad.Id, tower.Id);
                    bestCost = cost;
                }
            }
        }
    }

    private void SelectThreatenedSector(BattleWorld world, SiegeEngine? ram)
    {
        int bestRow = -1;
        int bestThreat = 0;
        foreach (SiegeLane lane in _siegeLanes)
        {
            int attackers = SectorStrength(world, side: 0, lane.Row, within: 23);
            int ramThreat = lane.Gate && ram is not null
                ? ram.State == SiegeEngineState.Docked ? 36 : 22
                : 0;
            int towerThreat = lane.Engine is { } tower && world.TowerThreatensWall(tower)
                ? tower.State == SiegeEngineState.Docked ? 28 : 16
                : 0;
            if (attackers == 0 && ramThreat == 0 && towerThreat == 0)
            {
                continue;
            }

            int opening = lane.Gate ? !world.GateStands ? 30 : world.GateHp <= world.GateStartingHp / 3 ? 17 : 0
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

        _defenseRow = bestRow;
    }

    private SimCommand? DefendSiege(BattleWorld world, Squad squad, int tick)
    {
        int gateRow = world.GateCentre.Y.FloorToInt();
        bool reserve = squad.Id == _garrisonReserve;
        bool ranged = world.UnitTypeOf(squad).Stats.IsRanged && world.HasAmmunition(squad);
        Squad? inside = NearbySiegeEnemy(world, squad, inside: true, reach: ranged ? 9 : 28);
        if (inside is not null)
        {
            return squad.Order == SquadOrderKind.Attack && squad.TargetSquadId == inside.Id ? null : FieldAttack(squad, inside, tick);
        }

        if (squad.Id == _ramArcherId)
        {
            return MoveOrder(squad, _ramArcherPost, tick);
        }

        if (_towerVolley is { } volley && squad.Id == volley.SquadId)
        {
            return squad.Order == SquadOrderKind.BurnEngine && squad.TargetSquadId == volley.EngineId ? null
                : new SquadOrderCommand
                {
                    Tick = tick,
                    PlayerId = _playerId,
                    Sequence = _sequence++,
                    SquadId = squad.Id,
                    Order = SquadOrderKind.BurnEngine,
                    TargetSquadId = volley.EngineId,
                };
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
            FixVec2 station = InnerPosition(world, _defenseRow, 5);
            if (FixVec2.DistanceSquared(squad.Anchor, station) > WingDriftSquared)
            {
                return squad.Order == SquadOrderKind.MoveTo && FixVec2.DistanceSquared(squad.TargetPosition, station) <= WingDriftSquared
                    ? null : MoveOrder(squad, station, tick);
            }
        }

        return squad.Order == SquadOrderKind.Hold ? null : FieldCommand(squad, SquadOrderKind.Hold, tick);
    }

    private static Squad? NearbySiegeEnemy(BattleWorld world, Squad squad, bool inside, int reach)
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
