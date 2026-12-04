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
                travel += MarchLegSeconds(from, waypoint, unit, mounted, speed);
                from = waypoint;
            }
        }

        return travel + MarchLegSeconds(from, post, unit, mounted, speed);
    }

    /// <summary>Plots an open route for a field tactic without changing the squad's orders or path.</summary>
    public bool TryPlotFieldMarch(Squad squad, FixVec2 from, FixVec2 to, List<FixVec2> route, out Fix64 seconds)
    {
        ArgumentNullException.ThrowIfNull(squad);
        ArgumentNullException.ThrowIfNull(route);
        route.Clear();
        seconds = Fix64.Zero;
        UnitType unit = UnitTypeOf(squad);
        bool mounted = (unit.Traits & UnitTraits.Mounted) != 0;
        Fix64 speed = unit.Stats.Speed * WeatherRules.SpeedFactor(Weather, mounted) * Flanking.SpeedFactor(squad.Formation);
        if (IsSiege || speed <= Fix64.Zero || ClampToField(from) != from || ClampToField(to) != to)
        {
            return false;
        }

        if (_paths.LineIsClear(from, to, mounted))
        {
            route.Add(to);
        }
        else if (!_paths.Find(from, to, mounted, route))
        {
            return false;
        }

        foreach (FixVec2 point in route)
        {
            if (!_paths.LineIsClear(from, point, mounted))
            {
                route.Clear();
                seconds = Fix64.Zero;
                return false;
            }

            seconds += MarchLegSeconds(from, point, unit, mounted, speed);
            from = point;
        }
        return true;
    }

    private Fix64 MarchLegSeconds(FixVec2 from, FixVec2 to, UnitType unit, bool mounted, Fix64 speed)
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
