using Hanul.Sim.Content;
using Hanul.Sim.Numerics;

namespace Hanul.Sim.Battle;

/// <summary>Two waypoints that reduce exposure to observed archers at the cost of a longer march.</summary>
public readonly record struct MarchDetour(FixVec2 Entry, FixVec2 Exit, FixVec2 Destination, Fix64 ExtraDistance, Fix64 ExposureReduction);

public sealed partial class BattleWorld
{
    private static readonly Fix64 MinimumDetourGain = Fix64.FromInt(2);
    private static readonly Fix64 DetourEndRoom = Fix64.FromInt(6);

    /// <summary>Finds a worthwhile detour using visible threats and direct, traversable legs only.</summary>
    public MarchDetour? PreviewMarchDetour(Squad squad, FixVec2 from, IReadOnlyList<FixVec2> route,
        EngineRouteThreats threats, IReadOnlyList<EngineRouteThreats.Span> exposedSpans, Fix64 exposure)
    {
        if (route.Count == 0 || exposedSpans.Count == 0 || exposure < MinimumDetourGain)
            return null;

        FixVec2 goal = route[^1];
        FixVec2 forward = (goal - from).Normalized();
        if (forward.IsZero)
            return null;

        Fix64 straightLength = (goal - from).Length;
        Fix64 first = FixVec2.Dot(exposedSpans[0].From - from, forward);
        Fix64 last = FixVec2.Dot(exposedSpans[^1].To - from, forward);
        FixVec2 entry = from + forward * Fix64.Clamp(Fix64.Min(first, last) - DetourEndRoom, Fix64.Zero, straightLength);
        FixVec2 exit = from + forward * Fix64.Clamp(Fix64.Max(first, last) + DetourEndRoom, Fix64.Zero, straightLength);
        FixVec2 lateral = new(-forward.Y, forward.X);

        Fix64 directDistance = Fix64.Zero;
        FixVec2 previous = from;
        foreach (FixVec2 point in route)
        {
            directDistance += (point - previous).Length;
            previous = point;
        }

        MarchDetour? best = null;
        Fix64 bestCost = directDistance + exposure * 2;
        var spans = new List<EngineRouteThreats.Span>();
        var waypoints = new FixVec2[] { entry, exit, goal };
        ReadOnlySpan<int> offsets = [6, -6, 8, -8, 10, -10, 12, -12, 16, -16, 24, -24, 32, -32, 40, -40];
        foreach (int offset in offsets)
        {
            FixVec2 viaIn = entry + lateral * Fix64.FromInt(offset);
            FixVec2 viaOut = exit + lateral * Fix64.FromInt(offset);
            Fix64 distance = (viaIn - from).Length + (viaOut - viaIn).Length + (goal - viaOut).Length;
            if (distance >= bestCost)
                continue;

            var detour = new MarchDetour(viaIn, viaOut, goal, Fix64.Max(Fix64.Zero, distance - directDistance), Fix64.Zero);
            if (!CanFollowMarchDetour(squad, from, detour))
                continue;

            waypoints[0] = viaIn;
            waypoints[1] = viaOut;
            Fix64 risk = threats.CollectMarchExposedSpans(from, waypoints, spans);
            Fix64 gain = exposure - risk;
            Fix64 cost = distance + risk * 2;
            if (gain < MinimumDetourGain || cost >= bestCost)
                continue;

            best = detour with { ExposureReduction = gain };
            bestCost = cost;
        }

        return best;
    }

    /// <summary>Checks that every leg still leads directly to its displayed waypoint.</summary>
    public bool CanFollowMarchDetour(Squad squad, FixVec2 from, MarchDetour detour)
    {
        bool mounted = (UnitTypeOf(squad).Traits & UnitTraits.Mounted) != 0;
        return Passes(from, detour.Entry) && Passes(detour.Entry, detour.Exit) && Passes(detour.Exit, detour.Destination);

        bool Passes(FixVec2 origin, FixVec2 target) =>
            GroundAt(target) != Ground.Gate && MarchDestination(target, origin) == target
            && (DirectSiegeMarch(squad.Side, origin, target, mounted) || _paths.LineIsClear(origin, target, mounted));
    }
}
