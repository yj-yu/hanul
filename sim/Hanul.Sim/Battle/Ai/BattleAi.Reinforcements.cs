using Hanul.Sim.Core;
using Hanul.Sim.Numerics;

namespace Hanul.Sim.Battle.Ai;

public sealed partial class BattleAi
{
    private const int SeparateBreachRows = 23;
    private const int CallsForSupport = 10;
    private const int ApproachingBreachSeconds = 12;
    private const int ApproachingBreachPenalty = 5;
    private const int MinimumReadyGarrison = 4;
    private const int ImmediateDefenseRange = 9;
    private static readonly Fix64 ImmediateDefenseSquared = Fix64.FromInt(ImmediateDefenseRange * ImmediateDefenseRange);
    private static readonly Fix64 RearDistance = Fix64.FromInt(5);

    private Reinforcement? _secondReserve;
    private readonly List<FixVec2> _reserveMarch = new();

    private readonly record struct Reinforcement(int SquadId, FixVec2 Home, FixVec2? Post, int ClearSince = -1);

    private void PlanSecondReserve(BattleWorld world, int? gateBreachTicks)
    {
        if (_secondReserve is { } old && (!world.Squads[old.SquadId].IsFighting || old.SquadId == _garrisonReserve))
        {
            _secondReserve = null;
        }

        if (_garrisonReserve >= 0 && _defenseRow >= 0 && PrimaryBreachNeedsSupport(world, gateBreachTicks)
            && SecondaryBreach(world, gateBreachTicks) is { } post)
        {
            if (_secondReserve is { } moving)
            {
                if (TryMaintainSecondReserve(world, moving, post))
                    return;
            }
            else if (ChooseSecondReserve(world, post) is { } reserve)
            {
                _secondReserve = new Reinforcement(reserve.Id, reserve.Anchor, post);
                return;
            }
        }

        if (_secondReserve is not { } current)
            return;

        int clearSince = current.ClearSince < 0 ? world.Tick : current.ClearSince;
        if (world.Tick - clearSince < SimClock.BattleTicks(3))
        {
            _secondReserve = current with { ClearSince = clearSince };
        }
        else if (FixVec2.DistanceSquared(world.Squads[current.SquadId].Anchor, current.Home) <= WingDriftSquared)
        {
            _secondReserve = null;
        }
        else
        {
            _secondReserve = current with { Post = null, ClearSince = clearSince };
        }
    }

    private bool TryMaintainSecondReserve(BattleWorld world, Reinforcement moving, FixVec2 post)
    {
        Squad assigned = world.Squads[moving.SquadId];
        if (moving.Post is { } station
            && (FixVec2.DistanceSquared(station, post) <= WingDriftSquared
                || (Fix64.Abs(station.Y - post.Y) >= Fix64.FromInt(SeparateBreachRows)
                    && (NeededAtBreach(world, assigned, station.Y.FloorToInt())
                        || (FixVec2.DistanceSquared(station, assigned.Anchor) <= Fix64.FromInt(13 * 13)
                            && InteriorShortfall(world, station) >= CallsForSupport)))))
        {
            _secondReserve = moving with { ClearSince = -1 };
            return true;
        }

        if (ReserveMarchSeconds(world, assigned, post) == Fix64.MaxValue)
            return false;

        _secondReserve = moving with { Post = post, ClearSince = -1 };
        return true;
    }

    private Squad? ChooseSecondReserve(BattleWorld world, FixVec2 post)
    {
        Squad[] ready = world.Squads.Where(s => s.Side == 1 && s.IsFighting && IsFootMelee(world, s)
            && s.Morale >= ReadyMorale && s.Alive * 2 >= s.SoldierCount && world.InsideWalls(s.Anchor)).ToArray();
        if (ready.Length < MinimumReadyGarrison)
            return null;

        return ready.Where(s => s.Id != _garrisonReserve && s.Order == SquadOrderKind.Hold && s != world.GateBraceBuilder
                && s.Anchor.X >= Fix64.FromInt(world.WallInsideX(s.Anchor.Y.FloorToInt())) + RearDistance
                && NearbySiegeEnemy(world, s, inside: true, reach: ImmediateDefenseRange) is null
                && !_siegeLanes.Any(lane => NeededAtBreach(world, s, lane.Row))
                && world.Squads.Any(guard => guard.Side == 1 && guard.Id != s.Id && guard.Id != _garrisonReserve
                    && guard.IsFighting && IsFootMelee(world, guard)
                    && FixVec2.DistanceSquared(guard.Anchor, world.GateCentre) <= Fix64.FromInt(15 * 15)))
            .Select(squad => (Squad: squad, Travel: ReserveMarchSeconds(world, squad, post)))
            .Where(candidate => candidate.Travel != Fix64.MaxValue)
            .OrderBy(candidate => candidate.Travel).ThenByDescending(candidate => candidate.Squad.Alive)
            .ThenBy(candidate => candidate.Squad.Id).Select(candidate => candidate.Squad).FirstOrDefault();
    }

    private Fix64 ReserveMarchSeconds(BattleWorld world, Squad squad, FixVec2 post)
    {
        world.PreviewMarchRoute(squad, post, _reserveMarch);
        return _reserveMarch.Count > 0 && _reserveMarch[^1] == post
            ? world.SiegeReinforcementTravelSeconds(squad, post, plannedRoute: _reserveMarch) : Fix64.MaxValue;
    }

    private bool PrimaryBreachNeedsSupport(BattleWorld world, int? gateBreachTicks) => BreachIsActive(world, _defenseRow)
        || _siegeLanes.Any(lane => Math.Abs(lane.Row - _defenseRow) <= 7
            && ApproachingBreach(lane, gateBreachTicks)
            && SectorStrength(world, 0, lane.Row, 13) >= CallsForSupport);

    private bool BreachIsActive(BattleWorld world, int row) =>
        _siegeLanes.Any(lane => Math.Abs(lane.Row - row) <= 7 && OpenBreach(world, lane)
            && SectorStrength(world, 0, lane.Row, 13) >= CallsForSupport)
        || world.Squads.Any(enemy => enemy.Side == 0 && enemy.IsFighting && !enemy.Hidden
            && Math.Abs(enemy.Anchor.Y.FloorToInt() - row) <= 8 && world.InsideWalls(enemy.Anchor));

    private bool NeededAtBreach(BattleWorld world, Squad guard, int row) =>
        FixVec2.DistanceSquared(guard.Anchor, InnerPosition(world, row, 0)) <= Fix64.FromInt(13 * 13)
        && BreachIsActive(world, row)
        && SectorStrength(world, 1, row, 13, exclude: guard.Id) < SectorStrength(world, 0, row, 13);

    // Damage slows a crossing. A bridge still in place remains open to an attacking squad.
    private static bool OpenBreach(BattleWorld world, SiegeLane lane) =>
        lane.Gate ? !world.GateStands : lane.Engine is { State: SiegeEngineState.Docked };

    private static bool ApproachingBreach(SiegeLane lane, int? gateBreachTicks) =>
        lane.Gate ? gateBreachTicks is int ticks && ticks <= SimClock.BattleTicks(ApproachingBreachSeconds)
            : lane.Engine is { Kind: SiegeEngineKind.Tower, State: SiegeEngineState.Moving }
                && lane.DockSeconds <= Fix64.FromInt(ApproachingBreachSeconds);

    private FixVec2? SecondaryBreach(BattleWorld world, int? gateBreachTicks)
    {
        FixVec2? target = null;
        int highest = CallsForSupport - 1;
        foreach (SiegeLane lane in _siegeLanes)
        {
            bool open = OpenBreach(world, lane);
            if (Math.Abs(lane.Row - _defenseRow) < SeparateBreachRows
                || (!open && !ApproachingBreach(lane, gateBreachTicks)))
            {
                continue;
            }

            int threatened = SectorStrength(world, 0, lane.Row, 13);
            if (threatened < CallsForSupport)
            {
                continue;
            }

            int guards = SectorStrength(world, 1, lane.Row, 13, exclude: _garrisonReserve);
            if (_secondReserve is { } reserve && world.Squads[reserve.SquadId] is { } assigned
                && !assigned.Hidden && FixVec2.DistanceSquared(assigned.Anchor, InnerPosition(world, lane.Row, 0)) <= Fix64.FromInt(13 * 13))
            {
                guards -= assigned.Alive;
            }

            // An approaching engine can still be stopped. Give an existing crossing the edge at equal strength.
            int need = threatened - guards - (open ? 0 : ApproachingBreachPenalty);
            int insideX = world.WallInsideX(lane.Row);
            if (need > highest && insideX >= 0)
            {
                FixVec2 post = FixVec2.FromInts(insideX + 2, lane.Row);
                if (world.InsideWalls(post))
                {
                    highest = need;
                    target = post;
                }
            }
        }

        foreach (Squad intruder in world.Squads)
        {
            if (!VisibleIntruder(world, intruder))
                continue;

            int row = intruder.Anchor.Y.FloorToInt();
            if (Math.Abs(row - _defenseRow) < SeparateBreachRows)
                continue;

            int shortage = InteriorShortfall(world, intruder.Anchor);
            int insideX = world.WallInsideX(row);
            if (shortage < CallsForSupport || insideX < 0)
                continue;

            // An enemy already inside is more urgent than the same shortfall outside a crossing.
            int need = shortage + CallsForSupport;
            int x = Math.Min(world.FieldSize - 2, Math.Clamp(intruder.Anchor.X.FloorToInt() + 4, insideX + 2, insideX + 19));
            FixVec2 post = FixVec2.FromInts(x, row);
            if (need > highest && world.InsideWalls(post) && world.GroundAt(post) != Ground.Cliff)
            {
                highest = need;
                target = post;
            }
        }

        return target;
    }

    private int InteriorShortfall(BattleWorld world, FixVec2 centre)
    {
        int attackers = 0, guards = 0;
        foreach (Squad squad in world.Squads)
        {
            if (FixVec2.DistanceSquared(squad.Anchor, centre) > Fix64.FromInt(13 * 13))
                continue;

            if (VisibleIntruder(world, squad))
                attackers += squad.Alive;
            else if (squad.Side == 1 && squad.IsFighting && squad.Id != _garrisonReserve
                && squad.Id != _secondReserve?.SquadId)
                guards += squad.Alive;
        }
        return attackers - guards;
    }

    private static bool VisibleIntruder(BattleWorld world, Squad squad) =>
        squad.Side == 0 && squad.IsFighting && !squad.Hidden && world.InsideWalls(squad.Anchor);

    private SimCommand? SecondReserveOrder(Squad squad, Reinforcement reinforcement, int tick)
    {
        FixVec2 target = reinforcement.Post ?? reinforcement.Home;
        if (FixVec2.DistanceSquared(squad.Anchor, target) <= WingDriftSquared)
        {
            return squad.Order == SquadOrderKind.Hold ? null : FieldCommand(squad, SquadOrderKind.Hold, tick);
        }

        return squad.Order == SquadOrderKind.MoveTo && FixVec2.DistanceSquared(squad.TargetPosition, target) <= WingDriftSquared
            ? null : MoveOrder(squad, target, tick);
    }
}
