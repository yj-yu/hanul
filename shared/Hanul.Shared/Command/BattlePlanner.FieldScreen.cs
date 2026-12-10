using Hanul.Sim.Battle;
using Hanul.Sim.Content;
using Hanul.Sim.Numerics;

namespace Hanul.Shared.Command;

public sealed record FieldScreenPlan(FieldScreenApproach Approach, int Reserve, Fix64 MarchSeconds, IReadOnlyList<FixVec2> Route)
{
    public bool CanDispatch => Reserve >= 0;
}

public sealed record FieldScreenReturn(IReadOnlyList<FixVec2> Route, Fix64 Seconds);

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
            if (reserve.Side != guarded.Side || reserve.Id == guarded.Id || reserve.State != SquadState.Steady
                || reserve.Order != SquadOrderKind.Hold || reserve.Alive * 2 < reserve.SoldierCount
                || FixVec2.DistanceSquared(reserve.Anchor, threat.Post) > ScreenReserveRangeSquared
                || !canDispatch(reserve.Id))
            {
                continue;
            }

            UnitType unit = world.UnitTypeOf(reserve);
            if (unit.Stats.IsRanged || unit.Spell is not null || (unit.Traits & UnitTraits.Mounted) != 0
                || world.Squads.Any(enemy => enemy.Side != guarded.Side && enemy.IsFighting && !enemy.Hidden
                    && FixVec2.DistanceSquared(enemy.Anchor, reserve.Anchor) <= ReserveContactSquared)
                || !world.TryPlotFieldMarch(reserve, reserve.Anchor, threat.Post, route, out Fix64 march))
            {
                continue;
            }

            bool spears = (unit.Traits & UnitTraits.AntiCavalry) != 0;
            if (march > latest || (plan.CanDispatch && march == latest && (!spears || hasSpears)))
                continue;

            plan = new FieldScreenPlan(threat, reserve.Id, march, route.ToArray());
            latest = march;
            hasSpears = spears;
        }

        return plan;
    }
}
