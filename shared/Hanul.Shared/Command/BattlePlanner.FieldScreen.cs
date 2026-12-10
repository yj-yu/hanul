using Hanul.Sim.Battle;
using Hanul.Sim.Content;
using Hanul.Sim.Numerics;

namespace Hanul.Shared.Command;

public sealed record FieldScreenPlan(FieldScreenApproach Approach, int Reserve, Fix64 MarchSeconds, IReadOnlyList<FixVec2> Route)
{
    public bool CanDispatch => Reserve >= 0;
}

public sealed record FieldScreenReturn(IReadOnlyList<FixVec2> Route, Fix64 Seconds);
public sealed record FieldScreenTransfer(FieldScreenPlan Plan, bool LeavesThreatenedSquad);

public static partial class BattlePlanner
{
    private static readonly Fix64 ScreenReserveRangeSquared = Fix64.FromInt(18 * 18);
    private static readonly Fix64 ReserveContactSquared = Fix64.FromInt(4 * 4);

    /// <summary>Plots the return to a reserve's original post using the ground as it is now.</summary>
    public static FieldScreenReturn? PlanFieldScreenReturn(BattleWorld world, Squad reserve, FixVec2 home)
    {
        if (!reserve.IsFighting || world.Fires.IsBurning(home) || world.Squads.Any(enemy =>
            enemy.Side != reserve.Side && enemy.IsFighting && !enemy.Hidden
            && FixVec2.DistanceSquared(enemy.Anchor, home) <= ReserveContactSquared))
        {
            return null;
        }

        var route = new List<FixVec2>();
        return world.TryPlotFieldMarch(reserve, reserve.Anchor, home, route, out Fix64 seconds)
            ? new FieldScreenReturn(route, seconds)
            : null;
    }

    /// <summary>Estimates the outstanding moves of an issued screen or recall, including the active path.</summary>
    public static FieldScreenReturn? ForecastFieldScreenMarch(BattleWorld world, OrderQueue queue, Squad reserve, FixVec2 destination)
    {
        if (reserve.State != SquadState.Steady || world.Fires.IsBurning(destination))
            return null;

        var route = new List<FixVec2>();
        if (queue.Running(reserve.Id) is { Kind: QueuedStepKind.Move } active)
        {
            if (reserve.Order == SquadOrderKind.MoveTo && reserve.TargetPosition == active.Target && reserve.PathGoal == active.Target)
            {
                for (int i = reserve.PathIndex; i < reserve.Path.Count; i++)
                    route.Add(reserve.Path[i]);
            }
            if (route.Count == 0 || route[^1] != active.Target)
                route.Add(active.Target);
        }
        route.AddRange(queue.Waiting(reserve.Id).Where(step => step.Kind == QueuedStepKind.Move).Select(step => step.Target));
        if (route.Count == 0 || route[^1] != destination
            || world.EstimateFieldMarchSeconds(reserve, reserve.Anchor, route) is not { } seconds)
            return null;

        return new FieldScreenReturn(route, seconds);
    }

    /// <summary>Finds the earliest visible mounted threat and a spare formation that can reach its screen first.</summary>
    public static FieldScreenPlan? PlanFieldScreen(BattleWorld world, Squad guarded, Func<int, bool> canDispatch)
    {
        if (world.IsSiege || !guarded.IsFighting)
            return null;

        FieldScreenApproach? first = null;
        foreach (Squad enemy in world.Squads)
        {
            if (world.FieldScreenAgainst(enemy, guarded) is { } approach
                && (first is null || approach.EnemySeconds < first.Value.EnemySeconds))
            {
                first = approach;
            }
        }

        if (first is not { } threat)
            return null;

        var plan = new FieldScreenPlan(threat, -1, Fix64.Zero, []);
        if (threat.EnemySeconds <= Fix64.Zero || world.Fires.IsBurning(threat.Post))
            return plan;

        var route = new List<FixVec2>();
        Fix64 latest = threat.EnemySeconds;
        bool hasSpears = false;
        foreach (Squad reserve in world.Squads)
        {
            if (reserve.Order != SquadOrderKind.Hold || !canDispatch(reserve.Id)
                || !TryPlotFieldScreen(world, reserve, threat, route, out Fix64 march))
                continue;

            bool spears = (world.UnitTypeOf(reserve).Traits & UnitTraits.AntiCavalry) != 0;
            if (march > latest || (plan.CanDispatch && march == latest && (!spears || hasSpears)))
                continue;

            plan = new FieldScreenPlan(threat, reserve.Id, march, route.ToArray());
            latest = march;
            hasSpears = spears;
        }

        return plan;
    }

    /// <summary>Replots a committed reserve toward another formation and reports any visible threat it leaves behind.</summary>
    public static FieldScreenTransfer? PlanFieldScreenTransfer(BattleWorld world, Squad reserve, FieldScreenApproach approach,
        Squad previousGuard)
    {
        if ((uint)approach.Attacker >= (uint)world.Squads.Count || (uint)approach.Guarded >= (uint)world.Squads.Count
            || approach.Guarded == previousGuard.Id || reserve.Side != previousGuard.Side
            || reserve.Order is not (SquadOrderKind.Hold or SquadOrderKind.MoveTo)
            || world.FieldScreenAgainst(world.Squads[approach.Attacker], world.Squads[approach.Guarded]) != approach
            || approach.EnemySeconds <= Fix64.Zero || world.Fires.IsBurning(approach.Post))
            return null;

        var route = new List<FixVec2>();
        if (!TryPlotFieldScreen(world, reserve, approach, route, out Fix64 seconds) || seconds > approach.EnemySeconds)
            return null;

        bool exposed = world.Squads.Any(enemy => world.FieldScreenAgainst(enemy, previousGuard) is not null);
        return new FieldScreenTransfer(new FieldScreenPlan(approach, reserve.Id, seconds, route), exposed);
    }

    private static bool TryPlotFieldScreen(BattleWorld world, Squad reserve, FieldScreenApproach threat,
        List<FixVec2> route, out Fix64 seconds)
    {
        seconds = Fix64.Zero;
        if (reserve.Side != world.Squads[threat.Guarded].Side || reserve.Id == threat.Guarded
            || reserve.State != SquadState.Steady || reserve.Alive * 2 < reserve.SoldierCount
            || FixVec2.DistanceSquared(reserve.Anchor, threat.Post) > ScreenReserveRangeSquared)
            return false;

        UnitType unit = world.UnitTypeOf(reserve);
        return !unit.Stats.IsRanged && unit.Spell is null && (unit.Traits & UnitTraits.Mounted) == 0
            && !world.Squads.Any(enemy => enemy.Side != reserve.Side && enemy.IsFighting && !enemy.Hidden
                && FixVec2.DistanceSquared(enemy.Anchor, reserve.Anchor) <= ReserveContactSquared)
            && world.TryPlotFieldMarch(reserve, reserve.Anchor, threat.Post, route, out seconds);
    }
}
