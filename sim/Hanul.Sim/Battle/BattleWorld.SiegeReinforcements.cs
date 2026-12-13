using Hanul.Sim.Content;
using Hanul.Sim.Numerics;

namespace Hanul.Sim.Battle;

/// <summary>A visible defender already marching toward a spot from which it can hold a siege entry.</summary>
public readonly record struct SiegeGuardMarch(Squad Guard, Fix64 Seconds)
{
    public bool Reinforces(FixVec2 wall)
    {
        Fix64 postRange = Fix64.FromInt(12 * 12);
        Fix64 from = FixVec2.DistanceSquared(Guard.Anchor, wall);
        return from > postRange && from <= Fix64.FromInt(26 * 26)
            && FixVec2.DistanceSquared(Guard.TargetPosition, wall) <= postRange;
    }
}

public sealed partial class BattleWorld
{
    public void ObserveSiegeGuardMarches(List<SiegeGuardMarch> marches)
    {
        marches.Clear();
        foreach (Squad guard in Squads)
        {
            if (guard.Side != 1 || guard.Hidden || !guard.IsFighting || guard.Order != SquadOrderKind.MoveTo
                || !InsideWalls(guard.Anchor) || !InsideWalls(guard.TargetPosition)
                || !guard.Path.Skip(guard.PathIndex).All(InsideWalls))
                continue;

            Fix64 seconds = SiegeReinforcementTravelSeconds(guard, guard.TargetPosition, followCurrentPath: true);
            if (seconds < Fix64.MaxValue)
                marches.Add(new SiegeGuardMarch(guard, seconds));
        }
    }

    /// <summary>Visible defenders who can hold a siege entry at the given arrival time, and the first relief ETA.</summary>
    public (int Defenders, Fix64? FirstRelief) SiegeEntryDefendersAt(FixVec2 wall, Fix64 arrival, IReadOnlyList<SiegeGuardMarch> marches)
    {
        Fix64 postRange = Fix64.FromInt(12 * 12);
        int defenders = 0;
        foreach (Squad guard in Squads)
        {
            if (guard.Side != 1 || guard.Hidden || !guard.IsFighting
                || (!InsideWalls(guard.Anchor) && GroundAt(guard.Anchor) != Ground.Wall)
                || FixVec2.DistanceSquared(guard.Anchor, wall) > postRange)
                continue;

            bool leaving = marches.Any(march => march.Guard.Id == guard.Id && march.Seconds <= arrival
                && FixVec2.DistanceSquared(guard.TargetPosition, wall) > postRange);
            if (!leaving)
                defenders += guard.Alive;
        }

        Fix64? firstRelief = null;
        foreach (SiegeGuardMarch march in marches)
        {
            if (march.Guard.Side != 1 || march.Guard.Hidden || !march.Guard.IsFighting || !march.Reinforces(wall))
                continue;

            firstRelief = firstRelief is { } first ? Fix64.Min(first, march.Seconds) : march.Seconds;
            if (march.Seconds <= arrival)
                defenders += march.Guard.Alive;
        }
        return (defenders, firstRelief);
    }

    /// <summary>The time estimate for an unengaged garrison squad to reach an interior post over the intervening ground.</summary>
    public Fix64 SiegeReinforcementTravelSeconds(Squad squad, FixVec2 post, bool followCurrentPath = false,
        IReadOnlyList<FixVec2>? plannedRoute = null, FixVec2? origin = null)
    {
        ArgumentNullException.ThrowIfNull(squad);
        UnitType unit = UnitTypeOf(squad);
        bool mounted = (unit.Traits & UnitTraits.Mounted) != 0;
        Fix64 speed = unit.Stats.Speed * WeatherRules.SpeedFactor(Weather, mounted) * Flanking.SpeedFactor(squad.Formation);
        if (speed <= Fix64.Zero)
        {
            return Fix64.MaxValue;
        }

        FixVec2 from = origin ?? squad.Anchor;
        Fix64 travel = Fix64.Zero;
        bool following = origin is null && followCurrentPath && squad.Order == SquadOrderKind.MoveTo && squad.PathGoal == post && squad.Path.Count > 0;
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

    /// <summary>Estimates a straight siege crossing once the gate or bridge has opened.</summary>
    public Fix64 SiegeCrossingSeconds(Squad squad, FixVec2 from, Fix64 landingX, SiegeEngine? bridge)
    {
        UnitType unit = UnitTypeOf(squad);
        bool mounted = (unit.Traits & UnitTraits.Mounted) != 0;
        Fix64 speed = unit.Stats.Speed * WeatherRules.SpeedFactor(Weather, mounted) * Flanking.SpeedFactor(squad.Formation);
        if (speed <= Fix64.Zero)
            return Fix64.MaxValue;

        Fix64 seconds = Fix64.Zero;
        for (Fix64 x = from.X; x < landingX;)
        {
            Fix64 next = Fix64.Min(landingX, Fix64.FromInt(x.FloorToInt() + 1));
            FixVec2 sample = new((x + next) / 2, from.Y);
            Ground ground = GroundAt(sample);
            if (bridge is null && ground == Ground.Gate)
                ground = Ground.Road;

            Fix64 pace = speed * Battlefield.SpeedFactor(ground, unit.Traits, mounted);
            if (ground == Ground.Wall && bridge is not null)
            {
                int climb = bridge.Kind == SiegeEngineKind.Ladder ? SiegeRules.LadderClimb
                    : bridge.BridgeDamaged ? SiegeRules.DamagedTowerClimb : SiegeRules.TowerClimb;
                pace *= Fix64.Max(Fix64.FromInt(climb), ClimbFactor(squad.Side, sample, ground));
            }
            if (pace <= Fix64.Zero)
                return Fix64.MaxValue;

            seconds += (next - x) / pace;
            x = next;
        }
        return seconds;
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
        bool mounted = (UnitTypeOf(squad).Traits & UnitTraits.Mounted) != 0;
        if (IsSiege || ClampToField(from) != from || ClampToField(to) != to)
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

        if (EstimateFieldMarchSeconds(squad, from, route) is { } estimate)
        {
            seconds = estimate;
            return true;
        }

        route.Clear();
        return false;
    }

    /// <summary>Measures the specified field waypoints without substituting a different route.</summary>
    public Fix64? EstimateFieldMarchSeconds(Squad squad, FixVec2 from, IReadOnlyList<FixVec2> route)
    {
        UnitType unit = UnitTypeOf(squad);
        bool mounted = (unit.Traits & UnitTraits.Mounted) != 0;
        Fix64 speed = unit.Stats.Speed * WeatherRules.SpeedFactor(Weather, mounted) * Flanking.SpeedFactor(squad.Formation);
        if (IsSiege || speed <= Fix64.Zero || ClampToField(from) != from)
            return null;

        Fix64 seconds = Fix64.Zero;
        foreach (FixVec2 point in route)
        {
            if (ClampToField(point) != point || !_paths.LineIsClear(from, point, mounted))
                return null;

            Fix64 leg = MarchLegSeconds(from, point, unit, mounted, speed);
            if (leg == Fix64.MaxValue)
                return null;
            seconds += leg;
            from = point;
        }
        return seconds;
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
