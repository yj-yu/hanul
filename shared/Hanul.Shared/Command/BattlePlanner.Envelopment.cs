using Hanul.Sim.Battle;
using Hanul.Sim.Numerics;

namespace Hanul.Shared.Command;

public readonly record struct FlankMarch(int Id, IReadOnlyList<FixVec2> Waypoints, Fix64 Facing, Fix64 Seconds)
{
    public FixVec2 Target => Waypoints[^1];
}

public static partial class BattlePlanner
{
    private static readonly Fix64 FlankApproachDepth = Fix64.FromInt(7);
    private static readonly Fix64 FlankOpenGap = Fix64.FromInt(2);
    private static readonly Fix64 FlankSearchOut = Fix64.FromInt(7);

    /// <summary>Stages riders outside the enemy line before bringing them behind it on firm ground.</summary>
    public static IReadOnlyList<FlankMarch> PlanFieldEnvelopment(BattleWorld world, IReadOnlyList<PlanSquad> squads,
        FixVec2 home, FixVec2 enemy, Fix64 enemyFrontage)
    {
        ArgumentNullException.ThrowIfNull(world);
        ArgumentNullException.ThrowIfNull(squads);
        var orders = new List<FlankMarch>();
        if (world.IsSiege)
        {
            return orders;
        }

        FixVec2 toEnemy = enemy - home;
        FixVec2 ahead = toEnemy.IsZero ? FixVec2.UnitX : toEnemy.Normalized();
        var across = new FixVec2(-ahead.Y, ahead.X);
        Fix64 flankEdge = enemyFrontage / 2 + FlankOpenGap;
        var first = new List<FixVec2>();
        var last = new List<FixVec2>();
        var used = new Fix64[2];
        var assigned = new int[2];
        foreach (PlanSquad rider in squads.Where(squad => squad.Group == PlanGroup.Horse).OrderBy(squad => squad.Id))
        {
            FlankMarch? best = null;
            Fix64 quickest = Fix64.MaxValue;
            int bestSide = -1;
            Fix64 bestExtra = Fix64.Zero;
            for (int side = 0; side < 2; side++)
            {
                FixVec2 outward = side == 0 ? -across : across;
                Fix64 reach = enemyFrontage / 2 + EnvelopOut + used[side] + rider.Frontage / 2;
                for (int extra = 0; extra < 2; extra++)
                {
                    Fix64 extraReach = FlankSearchOut * extra;
                    FixVec2 offset = outward * (reach + extraReach);
                    FixVec2 approach = enemy - ahead * FlankApproachDepth + offset;
                    FixVec2 landing = enemy + ahead * EnvelopBehind + offset;
                    if (!Battlefield.AllowsCharge(world.GroundAt(landing)))
                    {
                        continue;
                    }

                    Squad unit = world.Squads[rider.Id];
                    first.Clear();
                    Fix64 seconds = Fix64.Zero;
                    FixVec2 from = rider.Anchor;
                    if (FixVec2.Dot(from - enemy, outward) < flankEdge)
                    {
                        if (FixVec2.Dot(from - enemy, ahead) > -FlankOpenGap
                            || !world.TryPlotFieldMarch(unit, from, approach, first, out seconds)
                            || first.Any(point => FixVec2.Dot(point - enemy, ahead) > -FlankOpenGap))
                        {
                            continue;
                        }
                        from = approach;
                    }

                    if (!world.TryPlotFieldMarch(unit, from, landing, last, out Fix64 finalSeconds)
                        || last.Any(point => FixVec2.Dot(point - enemy, outward) < flankEdge))
                    {
                        continue;
                    }

                    Fix64 march = seconds + finalSeconds;
                    Fix64 cost = march + Fix64.FromInt(assigned[side] * 6);
                    if (cost >= quickest)
                    {
                        continue;
                    }

                    quickest = cost;
                    bestSide = side;
                    bestExtra = extraReach;
                    best = new FlankMarch(rider.Id, first.Concat(last).ToArray(), (enemy - landing).Angle(), march);
                }
            }

            if (best is FlankMarch plan)
            {
                orders.Add(plan);
                assigned[bestSide]++;
                used[bestSide] += bestExtra + rider.Frontage + Gap;
            }
        }
        return orders;
    }
}
