using Hanul.Sim.Content;
using Hanul.Sim.Numerics;

namespace Hanul.Sim.Battle;

public sealed partial class BattleWorld
{
    /// <summary>The time estimate for an unengaged garrison squad to reach an interior post over the intervening ground.</summary>
    public Fix64 SiegeReinforcementTravelSeconds(Squad squad, FixVec2 post, bool followCurrentPath = false,
        IReadOnlyList<FixVec2>? plannedRoute = null)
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
        bool following = followCurrentPath && squad.Order == SquadOrderKind.MoveTo && squad.PathGoal == post && squad.Path.Count > 0;
        IReadOnlyList<FixVec2>? route = following ? squad.Path : plannedRoute;
        if (route is not null)
        {
            for (int i = following ? squad.PathIndex : 0; i < route.Count; i++)
            {
                FixVec2 waypoint = route[i];
                travel += MarchLegSeconds(from, waypoint, unit, mounted, speed);
                from = waypoint;
            }
        }

        return travel + MarchLegSeconds(from, post, unit, mounted, speed);
    }

    /// <summary>Whether a visible defender can cover any part of an interior advance.</summary>
    public bool BridgeheadThreatensRoute(Squad guard, FixVec2 from, IReadOnlyList<FixVec2> route, out bool shooting)
    {
        shooting = false;
        if (guard.Side != 1 || guard.Hidden || !guard.IsFighting || !InsideWalls(guard.Anchor))
            return false;

        UnitType unit = UnitTypeOf(guard);
        shooting = unit.Stats.IsRanged && guard.BlindTicks == 0 && HasAmmunition(guard);
        Fix64 range = shooting
            ? unit.Stats.Range * Battlefield.RangeFactor(GroundAt(guard.Anchor)) * WeatherRules.RangeFactor(Weather)
            : Fix64.FromInt(8);
        Fix64 limit = range * range;
        foreach (FixVec2 step in route)
        {
            if (FixVec2.DistanceToSegmentSquared(guard.Anchor, from, step) <= limit)
                return true;
            from = step;
        }
        return false;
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
        if (segment == Fix64.Zero)
            return Fix64.Zero;

        Fix64 travel = Fix64.Zero;
        for (int i = 0; i < 3; i++)
        {
            Ground ground = GroundAt(from + march * Fix64.FromFraction(2 * i + 1, 6));
            Fix64 pace = speed * Battlefield.SpeedFactor(ground, unit.Traits, mounted);
            if (pace <= Fix64.Zero)
                return Fix64.MaxValue;

            travel += segment / pace;
        }

        return travel;
    }
}
