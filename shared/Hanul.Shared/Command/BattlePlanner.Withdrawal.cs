using Hanul.Sim.Battle;
using Hanul.Sim.Content;
using Hanul.Sim.Core;
using Hanul.Sim.Numerics;

namespace Hanul.Shared.Command;

public enum WithdrawalDepth { Near, Deep }

public sealed record WithdrawalPlan(IReadOnlyList<PlannedMove> Guards, IReadOnlyList<PlannedMove> FirstWave, int TravelSeconds, IReadOnlyDictionary<int, IReadOnlyList<FixVec2>> Routes);

public static partial class BattlePlanner
{
    private static readonly int[] WithdrawalOffsets = [0, -3, 3, -6, 6];
    private static readonly Fix64 ShelterDetourSeconds = Fix64.FromInt(2);

    public static WithdrawalPlan? PlanCoveredWithdrawal(BattleWorld world, IReadOnlyList<PlanSquad> squads,
        FixVec2 enemy, WithdrawalDepth depth, int? soloGuard = null)
    {
        if (world.IsSiege || squads.Count < 2)
            return null;

        FixVec2 centre = Centre(squads);
        FixVec2 axis = enemy - centre;
        FixVec2 forward = axis.IsZero
            ? world.Squads[squads[0].Id].Side == 0 ? FixVec2.UnitX : -FixVec2.UnitX
            : axis.Normalized();
        var across = new FixVec2(-forward.Y, forward.X);
        var eligible = squads.Where(squad => squad.Group == PlanGroup.Foot && world.Squads[squad.Id].State == SquadState.Steady);
        var guardsToUse = soloGuard is int id ? eligible.Where(squad => squad.Id == id)
            : eligible.OrderByDescending(squad => FixVec2.Dot(squad.Anchor - centre, forward).Raw)
                .ThenBy(squad => squad.Id).Take(Math.Min(3, (squads.Count + 1) / 3));
        var guardIds = guardsToUse.Select(squad => squad.Id).ToHashSet();
        if (guardIds.Count == 0)
            return null;

        var guards = new List<PlannedMove>();
        var firstWave = new List<PlannedMove>();
        var reserved = new HashSet<(int X, int Y)>();
        var route = new List<FixVec2>();
        var routes = new Dictionary<int, IReadOnlyList<FixVec2>>();
        Fix64 longest = Fix64.Zero;
        int preferred = depth == WithdrawalDepth.Deep ? 18 : 9;
        Ground opposingGround = world.GroundAt(enemy);
        foreach (PlanSquad squad in squads.OrderBy(squad => squad.Id))
        {
            if (!TryLanding(squad, out PlannedMove move, out Fix64 seconds, out FixVec2[] path))
                return null;

            routes.Add(move.Id, path);
            reserved.Add((move.Target.X.FloorToInt(), move.Target.Y.FloorToInt()));
            if (guardIds.Contains(squad.Id))
                guards.Add(move);
            else
            {
                firstWave.Add(move);
                longest = Fix64.Max(longest, seconds);
            }
        }

        return new WithdrawalPlan(guards, firstWave, Fix64.Ceiling(longest).FloorToInt(), routes);

        bool TryLanding(PlanSquad squad, out PlannedMove move, out Fix64 seconds, out FixVec2[] path)
        {
            Squad formation = world.Squads[squad.Id];
            move = default;
            seconds = Fix64.Zero;
            path = [];
            for (int distance = preferred; distance >= preferred - 4; distance -= 2)
            {
                Fix64 baseline = Fix64.Zero;
                Fix64 bestShelter = Fix64.Zero;
                foreach (int offset in WithdrawalOffsets)
                {
                    FixVec2 target = squad.Anchor - forward * distance + across * offset;
                    if (!SafeWithdrawalGround(world, target) || reserved.Contains((target.X.FloorToInt(), target.Y.FloorToInt())))
                        continue;

                    Fix64 shelter = WithdrawalShelter(world, formation, target, opposingGround);
                    if ((path.Length > 0 && (depth != WithdrawalDepth.Near || shelter <= bestShelter))
                        || !world.TryPlotFieldMarch(formation, squad.Anchor, target, route, out Fix64 travel)
                        || route.Any(point => FixVec2.Dot(point - squad.Anchor, forward) > Fix64.One)
                        || (path.Length > 0 && travel > baseline + ShelterDetourSeconds))
                    {
                        continue;
                    }

                    if (path.Length == 0)
                        baseline = travel;
                    move = new PlannedMove(squad.Id, target, (enemy - target).Angle());
                    seconds = travel;
                    bestShelter = shelter;
                    path = route.ToArray();
                    if (depth == WithdrawalDepth.Deep)
                        return true;
                }

                if (path.Length > 0)
                    return true;
            }

            return false;
        }
    }

    private static bool SafeWithdrawalGround(BattleWorld world, FixVec2 post) =>
        world.GroundAt(post) is not (Ground.Water or Ground.Cliff or Ground.Gate or Ground.Wall)
        && !world.Fires.IsBurning(post);

    internal static int? PendingWithdrawalArrival(BattleWorld world, Squad squad, FixVec2 post, List<FixVec2> route)
    {
        if (!SafeWithdrawalGround(world, post))
            return null;

        if (squad.Order == SquadOrderKind.MoveTo && squad.TargetPosition == post
            && squad.PathIndex < squad.Path.Count && squad.Path[^1] == post)
        {
            route.Clear();
            for (int i = squad.PathIndex; i < squad.Path.Count; i++)
                route.Add(squad.Path[i]);
            return world.EstimateFieldMarchSeconds(squad, squad.Anchor, route) is { } travel
                ? Fix64.Ceiling(travel * Fix64.FromInt(SimClock.BattleTicksPerSecond)).FloorToInt() : null;
        }

        return world.TryPlotFieldMarch(squad, squad.Anchor, post, route, out Fix64 seconds)
            ? Fix64.Ceiling(seconds * Fix64.FromInt(SimClock.BattleTicksPerSecond)).FloorToInt() : null;
    }

    internal static PlannedMove? CloserWithdrawalPost(BattleWorld world, Squad squad, FixVec2 original, FixVec2 guard,
        FixVec2 enemy, int ticksLeft, HashSet<(int X, int Y)> occupied, List<FixVec2> route)
    {
        FixVec2 axis = enemy - guard;
        if (axis.IsZero)
            return null;

        FixVec2 forward = axis.Normalized();
        var across = new FixVec2(-forward.Y, forward.X);
        Ground opposing = world.GroundAt(enemy);
        Fix64 bestShelter = Fix64.Zero;
        int bestTime = int.MaxValue;
        PlannedMove? best = null;
        for (int depth = 6; depth >= 2; depth -= 2)
        {
            foreach (int offset in WithdrawalOffsets)
            {
                FixVec2 target = squad.Anchor - forward * depth + across * offset;
                if (FixVec2.Dot(target - guard, forward) > Fix64.FromInt(-4)
                    || FixVec2.Dot(target - original, forward) <= Fix64.Zero
                    || occupied.Contains((target.X.FloorToInt(), target.Y.FloorToInt()))
                    || PendingWithdrawalArrival(world, squad, target, route) is not int arrival || arrival > ticksLeft
                    || route.Any(point => FixVec2.Dot(point - squad.Anchor, forward) > Fix64.One))
                    continue;

                Fix64 shelter = WithdrawalShelter(world, squad, target, opposing);
                if (best.HasValue && (shelter < bestShelter || shelter == bestShelter && arrival >= bestTime))
                    continue;

                best = new PlannedMove(squad.Id, target, (enemy - target).Angle());
                bestShelter = shelter;
                bestTime = arrival;
            }
        }
        return best;
    }

    /// <summary>How many plotted posts offer better protection from arrows than open ground.</summary>
    public static int ShelteredWithdrawalPosts(BattleWorld world, WithdrawalPlan plan, FixVec2 enemy)
    {
        Ground opposingGround = world.GroundAt(enemy);
        return plan.Guards.Concat(plan.FirstWave)
            .Count(move => WithdrawalShelter(world, world.Squads[move.Id], move.Target, opposingGround) > Fix64.Zero);
    }

    private static Fix64 WithdrawalShelter(BattleWorld world, Squad squad, FixVec2 target, Ground opposingGround)
    {
        if (world.Fires.IsBurning(target))
            return Fix64.Zero;

        UnitTraits traits = world.UnitTypeOf(squad).Traits;
        return Battlefield.CoverFactor(opposingGround, Ground.Open, traits)
            - Battlefield.CoverFactor(opposingGround, world.GroundAt(target), traits);
    }

    /// <summary>Rechecks the same plotted destinations after formations have had time to move.</summary>
    public static int? RecheckCoveredWithdrawal(BattleWorld world, WithdrawalPlan plan, FixVec2 enemy)
    {
        if (world.IsSiege || plan.Guards.Any(move => world.Squads[move.Id].State != SquadState.Steady))
            return null;

        var route = new List<FixVec2>();
        Fix64 longest = Fix64.Zero;
        foreach (var (move, first) in plan.FirstWave.Select(move => (move, true)).Concat(plan.Guards.Select(move => (move, false))))
        {
            Squad squad = world.Squads[move.Id];
            FixVec2 forward = (enemy - squad.Anchor).Normalized();
            if (!squad.IsFighting || world.Fires.IsBurning(move.Target) || FixVec2.Dot(move.Target - squad.Anchor, forward) > Fix64.Zero
                || !world.TryPlotFieldMarch(squad, squad.Anchor, move.Target, route, out Fix64 seconds)
                || route.Any(point => FixVec2.Dot(point - squad.Anchor, forward) > Fix64.One))
                return null;
            if (first)
                longest = Fix64.Max(longest, seconds);
        }
        return Fix64.Ceiling(longest).FloorToInt();
    }
}
