using Hanul.Sim.Battle;
using Hanul.Sim.Numerics;

namespace Hanul.Shared.Command;

public enum WithdrawalDepth { Near, Deep }

public sealed record WithdrawalPlan(IReadOnlyList<PlannedMove> Guards, IReadOnlyList<PlannedMove> FirstWave, int TravelSeconds);

public static partial class BattlePlanner
{
    public static WithdrawalPlan? PlanCoveredWithdrawal(BattleWorld world, IReadOnlyList<PlanSquad> squads,
        FixVec2 enemy, WithdrawalDepth depth)
    {
        if (world.IsSiege || squads.Count < 2)
            return null;

        FixVec2 centre = Centre(squads);
        FixVec2 axis = enemy - centre;
        FixVec2 forward = axis.IsZero
            ? world.Squads[squads[0].Id].Side == 0 ? FixVec2.UnitX : -FixVec2.UnitX
            : axis.Normalized();
        var across = new FixVec2(-forward.Y, forward.X);
        var guardIds = squads.Where(squad => squad.Group == PlanGroup.Foot && world.Squads[squad.Id].State == SquadState.Steady)
            .OrderByDescending(squad => FixVec2.Dot(squad.Anchor - centre, forward).Raw)
            .ThenBy(squad => squad.Id).Take(Math.Min(3, (squads.Count + 1) / 3)).Select(squad => squad.Id).ToHashSet();
        if (guardIds.Count == 0)
            return null;

        var guards = new List<PlannedMove>();
        var firstWave = new List<PlannedMove>();
        var reserved = new HashSet<(int X, int Y)>();
        var route = new List<FixVec2>();
        Fix64 longest = Fix64.Zero;
        int preferred = depth == WithdrawalDepth.Deep ? 18 : 9;
        foreach (PlanSquad squad in squads.OrderBy(squad => squad.Id))
        {
            if (!TryLanding(squad, out PlannedMove move, out Fix64 seconds))
                return null;

            reserved.Add((move.Target.X.FloorToInt(), move.Target.Y.FloorToInt()));
            if (guardIds.Contains(squad.Id))
                guards.Add(move);
            else
            {
                firstWave.Add(move);
                longest = Fix64.Max(longest, seconds);
            }
        }

        return new WithdrawalPlan(guards, firstWave, Fix64.Ceiling(longest).FloorToInt());

        bool TryLanding(PlanSquad squad, out PlannedMove move, out Fix64 seconds)
        {
            for (int distance = preferred; distance >= preferred - 4; distance -= 2)
            {
                foreach (int offset in new[] { 0, -3, 3, -6, 6 })
                {
                    FixVec2 target = squad.Anchor - forward * distance + across * offset;
                    if (world.GroundAt(target) is Ground.Water or Ground.Cliff or Ground.Gate or Ground.Wall
                        || reserved.Contains((target.X.FloorToInt(), target.Y.FloorToInt()))
                        || !world.TryPlotFieldMarch(world.Squads[squad.Id], squad.Anchor, target, route, out seconds)
                        || route.Any(point => FixVec2.Dot(point - squad.Anchor, forward) > Fix64.One))
                    {
                        continue;
                    }

                    move = new PlannedMove(squad.Id, target, (enemy - target).Angle());
                    return true;
                }
            }

            move = default;
            seconds = Fix64.Zero;
            return false;
        }
    }
}
