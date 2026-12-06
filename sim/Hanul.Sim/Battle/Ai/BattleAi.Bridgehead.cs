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

        if (!EntryStillOpen(world, entry) || !HasApproachingFollower(world, squad, entry))
            return false;

        int row = squad.Anchor.Y.FloorToInt();
        int depth = squad.Anchor.X.FloorToInt() - world.WallInsideX(row);
        if (depth > 9)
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

        if (defenders > friendly + friendly / 3)
        {
            // Keep the landing under control while the rest of the assault comes through.
            order = squad.Order == SquadOrderKind.Hold ? null : FieldCommand(squad, SquadOrderKind.Hold, tick);
            return true;
        }

        // Clear the landing with a short move so the vanguard stays close enough to support the next squad.
        int x = Math.Max(squad.Anchor.X.FloorToInt() + 4, world.WallInsideX(row) + 12);
        FixVec2 post = new(Fix64.FromInt(x), squad.Anchor.Y);
        if (x >= world.FieldSize - 1 || !TryBridgeheadMarch(world, squad, post))
            return false;

        _assaultLanes[squad.Id] = entry with { InlandPost = post };
        order = MoveOrder(squad, post, tick);
        return true;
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
