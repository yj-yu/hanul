using Hanul.Sim.Content;
using Hanul.Sim.Numerics;

namespace Hanul.Sim.Battle;

public sealed partial class BattleWorld
{
    /// <summary>The time estimate for an unengaged garrison squad to reach an interior post over the intervening ground.</summary>
    public Fix64 SiegeReinforcementTravelSeconds(Squad squad, FixVec2 post)
    {
        ArgumentNullException.ThrowIfNull(squad);
        UnitType unit = UnitTypeOf(squad);
        bool mounted = (unit.Traits & UnitTraits.Mounted) != 0;
        Fix64 speed = unit.Stats.Speed * WeatherRules.SpeedFactor(Weather, mounted) * Flanking.SpeedFactor(squad.Formation);
        if (speed <= Fix64.Zero)
        {
            return Fix64.MaxValue;
        }

        FixVec2 march = post - squad.Anchor;
        Fix64 segment = march.Length / 3;
        Fix64 travel = Fix64.Zero;
        for (int i = 0; i < 3; i++)
        {
            Ground ground = GroundAt(squad.Anchor + march * Fix64.FromFraction(2 * i + 1, 6));
            travel += segment / (speed * Battlefield.SpeedFactor(ground, unit.Traits, mounted));
        }

        return travel;
    }
}
