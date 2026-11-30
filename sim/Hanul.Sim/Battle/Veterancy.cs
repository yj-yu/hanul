using Hanul.Sim.Numerics;

namespace Hanul.Sim.Battle;

/// <summary>
/// What soldiers who have lived through a battle bring to the next one. A squad's veterans are its first slots
/// (the front ranks); a squad with none fights exactly as its unit type says, so fresh armies and the balance sweeps
/// are untouched.
/// </summary>
public static class Veterancy
{
    /// <summary>Extra hit points of a veteran soldier, in percent of the unit's.</summary>
    public const int HpPercent = 10;

    /// <summary>How much of the casualty shock a fully veteran squad shrugs off, in percent.</summary>
    public const int ShockResistPercent = 40;

    /// <summary>The shock of <paramref name="shock"/> losses to a squad of <paramref name="soldiers"/> of which <paramref name="veterans"/> are seasoned, scaled by <paramref name="scale"/>.</summary>
    public static Fix64 Shock(long scale, int shock, int soldiers, int veterans)
    {
        if (veterans <= 0)
        {
            return Fix64.FromFraction(scale * shock, soldiers);
        }

        long resist = (long)Math.Min(veterans, soldiers) * ShockResistPercent;
        return Fix64.FromFraction(scale * shock * (100L * soldiers - resist), 100L * soldiers * soldiers);
    }
}
