using Hanul.Sim.Battle;
using Hanul.Sim.Core;
using Hanul.Sim.Numerics;

namespace Hanul.Shared.Command;

/// <summary>A garrison counterattack has a bounded approach and a separate fighting window.</summary>
public readonly record struct SiegeCounterattack(int Until, bool InContact)
{
    private const int ApproachTicks = 24 * SimClock.BattleTicksPerSecond;
    private const int StrikeTicks = 10 * SimClock.BattleTicksPerSecond;
    private static readonly Fix64 ContactSquared = Fix64.FromInt(3 * 3);
    private static readonly Fix64 PursuitSquared = Fix64.FromInt(26 * 26);

    public static SiegeCounterattack Start(int tick) => new(tick + ApproachTicks, InContact: false);

    public static bool CanTarget(BattleWorld world, Squad enemy, SiegeSector sector, FixVec2 post) =>
        SiegeOrders.ThreatIn(world, enemy, sector) && enemy.Order != SquadOrderKind.Retreat
        && FixVec2.DistanceSquared(post, enemy.Anchor) <= PursuitSquared;

    /// <summary>Returns the updated counterattack, or null when the squad should return to its post.</summary>
    public SiegeCounterattack? Advance(BattleWorld world, Squad squad, Squad enemy, SiegeSector sector, FixVec2 post)
    {
        if (!CanTarget(world, enemy, sector, post))
        {
            return null;
        }

        if (!InContact && FixVec2.DistanceSquared(squad.Anchor, enemy.Anchor) <= ContactSquared)
        {
            return new SiegeCounterattack(world.Tick + StrikeTicks, InContact: true);
        }

        return world.Tick < Until ? this : null;
    }
}
