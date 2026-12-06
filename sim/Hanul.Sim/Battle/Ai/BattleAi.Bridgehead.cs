using Hanul.Sim.Core;
using Hanul.Sim.Numerics;

namespace Hanul.Sim.Battle.Ai;

public sealed partial class BattleAi
{
    private static readonly Fix64 BridgeheadSupportSquared = Fix64.FromInt(16 * 16);
    private static readonly Fix64 BridgeheadFightSquared = Fix64.FromInt(12 * 12);
    private readonly List<FixVec2> _bridgeheadMarch = new();

    private bool TryBridgeheadOrder(BattleWorld world, Squad squad, AssaultAssignment entry, int tick, out SimCommand? order)
    {
        order = null;
        if (entry.InlandPost is { } destination)
            return squad.Order == SquadOrderKind.MoveTo && squad.TargetPosition == destination
                && FixVec2.DistanceSquared(squad.Anchor, destination) > WingDriftSquared;

        if (!EntryStillOpen(world, entry))
            return false;

        if (!world.SquadFullyInsideWalls(squad))
            return squad.Order == SquadOrderKind.MoveTo && world.InsideWalls(squad.TargetPosition);

        int row = squad.Anchor.Y.FloorToInt();
        int depth = squad.Anchor.X.FloorToInt() - world.WallInsideX(row);
        if (depth > 9 || !HasApproachingFollower(world, squad, entry))
            return false;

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

        if (defenders > friendly + friendly / 3)
        {
            // Keep the landing under control while the rest of the assault comes through.
            order = squad.Order == SquadOrderKind.Hold ? null : FieldCommand(squad, SquadOrderKind.Hold, tick);
            return true;
        }

        int x = Math.Max(squad.Anchor.X.FloorToInt() + 6, world.WallInsideX(row) + 15);
        FixVec2 post = new(Fix64.FromInt(x), squad.Anchor.Y);
        if (x >= world.FieldSize - 1 || world.GroundAt(post) == Ground.Cliff)
            return false;

        world.PreviewMarchRoute(squad, post, _bridgeheadMarch);
        if (_bridgeheadMarch.Count == 0 || _bridgeheadMarch[^1] != post
            || _bridgeheadMarch.Any(point => !world.InsideWalls(point)))
            return false;

        _assaultLanes[squad.Id] = entry with { InlandPost = post };
        order = MoveOrder(squad, post, tick);
        return true;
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
