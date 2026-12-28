using Hanul.Sim.Core;
using Hanul.Sim.Numerics;

namespace Hanul.Sim.Battle;

public sealed partial class BattleWorld
{
    private const uint CartTag = 0x31545243; // CRT1
    private const uint DamagedCartTag = 0x32545243; // CRT2
    public static readonly FixVec2 CartPosition = FixVec2.FromInts(81, 100);
    public const int CartHoldTicks = 30 * SimClock.BattleTicksPerSecond;
    public const int CartLossTicks = 5 * SimClock.BattleTicksPerSecond;
    public const int CartDamageTicks = 2 * SimClock.BattleTicksPerSecond;
    public const int MaxCartDamage = 2;
    public bool GuardCart { get; private set; }
    public int CartDangerTicks { get; private set; }
    public int CartDamage { get; private set; }

    // The guard can push out to the bend, but cannot leave the wagon behind.
    // A raider who gets right up to the cart must be challenged at close range.
    private void CheckCart()
    {
        bool covered = false, close = false, raider = false;
        foreach (ref readonly var soldier in _soldiers.AsSpan())
            if (soldier.State == SoldierState.Fighting && _squads[soldier.SquadId].IsFighting)
                Count(soldier.Side, soldier.Position);
        foreach (var general in _generals)
            if (general.IsAlive) Count(general.Side, general.Position);

        CartDangerTicks = !covered || (raider && !close) ? CartDangerTicks + 1 : 0;
        // Returning to the wagon interrupts the next theft, but it cannot
        // recover a sack already lost during this or an earlier breach.
        if (CartDangerTicks > 0 && CartDangerTicks % CartDamageTicks == 0 && CartDamage < MaxCartDamage)
            CartDamage++;
        if (CartDangerTicks >= CartLossTicks)
            _winner = 1;
        else if (Tick + 1 >= CartHoldTicks && CartDangerTicks == 0)
            _winner = 0;
        if (_winner >= 0) _endTick = Tick;

        void Count(int side, FixVec2 position)
        {
            Fix64 distance = FixVec2.DistanceSquared(CartPosition, position);
            if (side == 0)
            {
                covered |= distance <= Fix64.FromInt(14 * 14);
                close |= distance <= Fix64.FromInt(5 * 5);
            }
            else raider |= distance <= Fix64.FromInt(5 * 5);
        }
    }
}
