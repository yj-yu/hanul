using Hanul.Sim.Content;
using Hanul.Sim.Numerics;

namespace Hanul.Sim.Battle;

public sealed partial class BattleWorld
{
    /// <summary>The time estimate for an unengaged garrison squad to reach an interior post over the intervening ground.</summary>
    public Fix64 SiegeReinforcementTravelSeconds(Squad squad, FixVec2 post, bool followCurrentPath = false)
    {
        ArgumentNullException.ThrowIfNull(squad);
        UnitType unit = UnitTypeOf(squad);
        bool mounted = (unit.Traits & UnitTraits.Mounted) != 0;
        Fix64 speed = unit.Stats.Speed * WeatherRules.SpeedFactor(Weather, mounted) * Flanking.SpeedFactor(squad.Formation);
        if (speed <= Fix64.Zero)
        {
            return Fix64.MaxValue;
        }

        FixVec2 from = squad.Anchor;
        Fix64 travel = Fix64.Zero;
        if (followCurrentPath && squad.Order == SquadOrderKind.MoveTo && squad.PathGoal == post)
        {
            for (int i = squad.PathIndex; i < squad.Path.Count; i++)
            {
                FixVec2 waypoint = squad.Path[i];
                travel += ReinforcementLegSeconds(from, waypoint, unit, mounted, speed);
                from = waypoint;
            }
        }

        return travel + ReinforcementLegSeconds(from, post, unit, mounted, speed);
    }

    private Fix64 ReinforcementLegSeconds(FixVec2 from, FixVec2 to, UnitType unit, bool mounted, Fix64 speed)
    {
        FixVec2 march = to - from;
        Fix64 segment = march.Length / 3;
        Fix64 travel = Fix64.Zero;
        for (int i = 0; i < 3; i++)
        {
            Ground ground = GroundAt(from + march * Fix64.FromFraction(2 * i + 1, 6));
            travel += segment / (speed * Battlefield.SpeedFactor(ground, unit.Traits, mounted));
        }

        return travel;
    }
}
