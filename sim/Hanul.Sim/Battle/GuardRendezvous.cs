using Hanul.Sim.Numerics;

namespace Hanul.Sim.Battle;

/// <summary>A read-only sighting of the escort. No cached observations enter the battle state.</summary>
public readonly record struct GuardRendezvous(int Present, int Needed, bool Engaged, FixVec2 MeetingPoint)
{
    private const int GuardSize = 3;
    private static readonly Fix64 RadiusSquared = Fix64.FromInt(16);

    public bool Joined => Needed > 0 && Present >= Needed;

    public static GuardRendezvous Assess(BattleWorld world, Squad squad, General leader)
    {
        var empty = new GuardRendezvous(0, 0, false, leader.Position);
        if (!leader.IsAlive || !squad.IsFighting || squad.Side != leader.Side)
            return empty;

        var stats = world.UnitTypeOf(squad).Stats;
        if (stats.IsRanged)
            return empty;

        Fix64 reachSquared = stats.Range * stats.Range;
        bool following = squad.Order == SquadOrderKind.Follow && squad.TargetSquadId == leader.Id;
        Fix64 bound = Fix64.FromInt(world.FieldSize);
        FixVec2 goal = Clamp(leader.Position + squad.TargetPosition, bound);
        int present = 0, count = 0, slots = 0;
        bool engaged = false;
        Span<(Fix64 Distance, FixVec2 At)> nearest = stackalloc (Fix64, FixVec2)[GuardSize];
        ReadOnlySpan<Soldier> soldiers = world.Soldiers;
        foreach (ref readonly Soldier guard in soldiers.Slice(squad.FirstSoldier, squad.SoldierCount))
        {
            if (guard.State != SoldierState.Fighting)
                continue;

            Fix64 distance = FixVec2.DistanceSquared(leader.Position, guard.Position);
            if (distance <= RadiusSquared)
                present++;

            // A loose formation three tiles behind the leader can fit only two of its front rank.
            // Use slots only to cap the quorum. A vacant slot never counts as a guard.
            if (following && slots < GuardSize)
            {
                FixVec2 offset = squad.SlotPosition(guard.SlotIndex) - squad.Anchor;
                if (FixVec2.DistanceSquared(leader.Position, Clamp(goal + offset, bound)) <= RadiusSquared)
                    slots++;
            }

            // A remembered target may have withdrawn into cover, and a fresh unit already has a cooldown.
            if (!engaged && (uint)guard.TargetId < (uint)soldiers.Length)
            {
                ref readonly Soldier target = ref soldiers[guard.TargetId];
                engaged = target.Side != squad.Side && target.IsAlive && !world.Squads[target.SquadId].Hidden
                    && FixVec2.DistanceSquared(guard.Position, target.Position) <= reachSquared;
            }

            // Stable insertion into three slots. Equal distances retain the original soldier order.
            int i = count;
            while (i > 0 && distance < nearest[i - 1].Distance)
            {
                if (i < GuardSize)
                    nearest[i] = nearest[i - 1];
                i--;
            }
            if (i < GuardSize)
            {
                nearest[i] = (distance, guard.Position);
                count = Math.Min(GuardSize, count + 1);
            }
        }

        if (count == 0)
            return empty;

        // Point to the last guard needed. A single fast runner cannot draw the leader away from the others.
        int needed = slots > 0 ? Math.Min(slots, count) : count;
        return new GuardRendezvous(present, needed, engaged, nearest[needed - 1].At);
    }

    private static FixVec2 Clamp(FixVec2 at, Fix64 bound) =>
        new(Fix64.Clamp(at.X, Fix64.Zero, bound), Fix64.Clamp(at.Y, Fix64.Zero, bound));
}
