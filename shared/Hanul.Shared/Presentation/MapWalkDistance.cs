using System.Numerics;

namespace Hanul.Shared.Presentation;

/// <summary>Walking distance in base-map pixels, independent of the player's camera zoom.</summary>
public static class MapWalkDistance
{
    /// <summary>Only an uninterrupted land journey should show a walking pose.</summary>
    public static bool ShouldWalk(bool travelling, bool fromSea, bool toSea, bool halted, bool resting) =>
        !fromSea && !toSea && ShouldWalkOnLand(travelling, halted, resting);

    /// <summary>Shared by the map and field riders; a live journey can be stopped for the night.</summary>
    public static bool ShouldWalkOnLand(bool moving, bool halted, bool resting) =>
        moving && !halted && !resting;

    public static float AtProgress(float distance, float fitScale, float progress = 1f) =>
        Math.Max(0f, distance) * Math.Max(0f, fitScale) * Math.Clamp(progress, 0f, 1f);
    /// <summary>Approximate the distance travelled along the same quadratic curve used by the map.
    /// Fixed chord subdivisions keep the distance monotonic and independent of camera zoom.</summary>
    public static float AlongCurve(Vector2 start, Vector2 control, Vector2 end, float progress)
    {
        const int segments = 16;
        float steps = Math.Clamp(progress, 0f, 1f) * segments;
        float distance = 0f;
        Vector2 previous = start;
        for (int i = 1; i <= segments && i - 1 < steps; i++)
        {
            float t = i / (float)segments;
            float u = 1f - t;
            Vector2 point = u * u * start + 2f * u * t * control + t * t * end;
            distance += Vector2.Distance(previous, point) * Math.Min(1f, steps - (i - 1));
            previous = point;
        }

        return distance;
    }
}
