using Hanul.Sim.Content;
using Hanul.Sim.Core;
using Hanul.Sim.Numerics;

namespace Hanul.Sim.Battle.Ai;

public sealed partial class BattleAi
{
    private static readonly Fix64 BridgeheadSupportSquared = Fix64.FromInt(16 * 16);
    private static readonly Fix64 BridgeheadFightSquared = Fix64.FromInt(12 * 12);
    private static readonly Fix64 BridgeheadScreenSquared = Fix64.FromInt(8 * 8);
    private readonly List<FixVec2> _bridgeheadMarch = new();

    private bool TryBridgeheadOrder(BattleWorld world, Squad squad, AssaultAssignment entry, int tick, out SimCommand? order)
    {
        order = null;
        bool committed = entry.InlandPost.HasValue;
        if (entry.InlandPost is { } inland && (squad.Order != SquadOrderKind.MoveTo || squad.TargetPosition != inland
            || FixVec2.DistanceSquared(squad.Anchor, inland) <= WingDriftSquared))
            return false;

        bool supportComing = EntryStillOpen(world, entry) && HasApproachingFollower(world, squad, entry);
        if (!committed && !supportComing)
            return false;

        int row = squad.Anchor.Y.FloorToInt();
        int depth = squad.Anchor.X.FloorToInt() - world.WallInsideX(row);
        if (!committed && depth > 9)
            return false;

        if (!world.SquadFullyInsideWalls(squad))
        {
            // Leave enough ground behind the inner face for the whole formation on thick walls.
            int inner = world.WallInsideX(row);
            if (squad.Order == SquadOrderKind.MoveTo && squad.TargetPosition.X >= Fix64.FromInt(inner + 6)
                && FixVec2.DistanceSquared(squad.Anchor, squad.TargetPosition) > WingDriftSquared)
                return true;

            int landingX = Math.Clamp(squad.Anchor.X.FloorToInt() + 3, inner + 6, inner + 9);
            FixVec2 landing = new(Fix64.FromInt(landingX), squad.Anchor.Y);
            if (landing.X > squad.Anchor.X && TryBridgeheadMarch(world, squad, landing))
            {
                order = MoveOrder(squad, landing, tick);
                return true;
            }
            return squad.Order == SquadOrderKind.MoveTo && world.InsideWalls(squad.TargetPosition);
        }

        int friendly = squad.Alive;
        int defenders = 0;
        foreach (Squad other in world.Squads)
        {
            if (other.Id == squad.Id || !other.IsFighting || !world.InsideWalls(other.Anchor)
                || FixVec2.DistanceSquared(other.Anchor, squad.Anchor) > BridgeheadFightSquared)
                continue;
            if (other.Side == squad.Side && world.SquadFullyInsideWalls(other))
                friendly += other.Alive;
            else if (other.Side != squad.Side && !other.Hidden && other.Anchor.X >= squad.Anchor.X)
                defenders += other.Alive;
        }

        int tolerance = friendly + friendly / 3;
        if (!committed && defenders > tolerance)
            return HoldBridgehead(squad, entry, tick, out order);

        FixVec2 forward = entry.InlandPost ?? new FixVec2(
            Fix64.FromInt(Math.Max(squad.Anchor.X.FloorToInt() + 4, world.WallInsideX(row) + 12)), squad.Anchor.Y);
        if (TryBridgeheadAdvance(world, squad, forward, entry.Row, tolerance, committed, out FixVec2 post, out bool hasRoute))
        {
            if (entry.InlandPost != post)
            {
                _assaultLanes[squad.Id] = entry with { InlandPost = post };
                order = MoveOrder(squad, post, tick);
            }
            return true;
        }

        return hasRoute && supportComing && HoldBridgehead(squad, entry, tick, out order);
    }

    private bool HoldBridgehead(Squad squad, AssaultAssignment entry, int tick, out SimCommand? order)
    {
        _assaultLanes[squad.Id] = entry with { InlandPost = null };
        order = squad.Order == SquadOrderKind.Hold ? null : FieldCommand(squad, SquadOrderKind.Hold, tick);
        return true;
    }

    private bool TryBridgeheadAdvance(BattleWorld world, Squad squad, FixVec2 forward, int entryRow, int tolerance, bool committed,
        out FixVec2 best, out bool hasRoute)
    {
        best = default;
        hasRoute = false;
        int bestPressure = int.MaxValue;
        // Compare short lateral routes from the same landing area. A committed squad changes course only if screened.
        ReadOnlySpan<int> offsets = [0, -6, 6, -10, 10];
        foreach (int offset in offsets)
        {
            FixVec2 post = forward + FixVec2.FromInts(0, offset);
            if (post.X < squad.Anchor.X || Math.Abs(post.Y.FloorToInt() - entryRow) > 15
                || !TryBridgeheadMarch(world, squad, post))
                continue;

            hasRoute = true;
            int pressure = BridgeheadRoutePressure(world, squad.Anchor);
            if (offset == 0 && pressure <= (committed ? tolerance : tolerance / 4))
            {
                best = forward;
                return true;
            }
            if (pressure <= tolerance && (bestPressure == int.MaxValue || pressure + 4 <= bestPressure))
            {
                best = post;
                bestPressure = pressure;
            }
        }
        return bestPressure < int.MaxValue;
    }

    private int BridgeheadRoutePressure(BattleWorld world, FixVec2 from)
    {
        int pressure = 0;
        foreach (Squad guard in world.Squads)
        {
            if (guard.Side == _side || guard.Hidden || !guard.IsFighting || !world.InsideWalls(guard.Anchor))
                continue;

            UnitType unit = world.UnitTypeOf(guard);
            bool shooting = unit.Stats.IsRanged && guard.BlindTicks == 0 && world.HasAmmunition(guard);
            Fix64 range = unit.Stats.Range * Battlefield.RangeFactor(world.GroundAt(guard.Anchor)) * WeatherRules.RangeFactor(world.Weather);
            Fix64 limit = shooting ? range * range : BridgeheadScreenSquared;
            FixVec2 previous = from;
            foreach (FixVec2 step in _bridgeheadMarch)
            {
                if (DistanceToLegSquared(guard.Anchor, previous, step) <= limit)
                {
                    pressure += shooting ? (guard.Alive + 1) / 2 : guard.Alive;
                    break;
                }
                previous = step;
            }
        }
        return pressure;
    }

    private bool TryBridgeheadMarch(BattleWorld world, Squad squad, FixVec2 post)
    {
        if (!world.InsideWalls(post) || world.GroundAt(post) == Ground.Cliff)
            return false;

        world.PreviewMarchRoute(squad, post, _bridgeheadMarch);
        return _bridgeheadMarch.Count > 0 && _bridgeheadMarch[^1] == post && _bridgeheadMarch.All(world.InsideWalls);
    }

    private static bool EntryStillOpen(BattleWorld world, AssaultAssignment entry) => entry.GateLane
        ? !world.GateStands
        : world.EngineById(entry.EngineId) is { Stands: true, State: SiegeEngineState.Docked, HasReleasedApproach: false } engine
            && engine.Dock.Y.FloorToInt() == entry.Row;

    private bool HasApproachingFollower(BattleWorld world, Squad squad, AssaultAssignment entry)
    {
        FixVec2 approach = FixVec2.FromInts(world.WallFaceX(entry.Row) - 3, entry.Row);
        foreach (var (id, other) in _assaultLanes)
        {
            Squad follower = world.Squads[id];
            bool sameEntry = entry.GateLane ? other.GateLane && Math.Abs(entry.Row - other.Row) <= 3 : other.EngineId == entry.EngineId;
            if (id != squad.Id && sameEntry && !other.Withdrawal.HasValue && follower.IsFighting
                && FixVec2.DistanceSquared(follower.Anchor, approach) <= BridgeheadSupportSquared
                && !world.SquadFullyInsideWalls(follower))
                return true;
        }
        return false;
    }
}
