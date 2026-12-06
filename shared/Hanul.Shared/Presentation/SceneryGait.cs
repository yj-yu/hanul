using System;

namespace Hanul.Shared.Presentation;

/// <summary>Distance-driven scenery gait, independent of wall-clock pauses and render rate.</summary>
public static class SceneryGait
{
    /// <summary>Keep facing stable near vertical travel, independent of frame step length.</summary>
    public static bool FaceLeftAlong(float horizontal, float distance, bool previous)
    {
        if (!float.IsFinite(horizontal) || !float.IsFinite(distance) || distance <= 0f ||
            MathF.Abs(horizontal) <= distance * 0.05f)
        {
            return previous;
        }

        return horizontal < 0f;
    }

    /// <summary>Convert actual movement into the atlas's nominal playback seconds, wrapped to one cycle.</summary>
    public static float LoopSeconds(double distance, float speed, float phase, float duration)
    {
        if (!double.IsFinite(distance) || distance < 0d || !float.IsFinite(speed) || speed <= 0f ||
            !float.IsFinite(phase) || !float.IsFinite(duration) || duration <= 0f)
        {
            return 0f;
        }

        // Reduce the distance before adding the individual phase; otherwise very long
        // journeys can lose that offset to floating-point rounding.
        double cycle = (double)speed * duration;
        double seconds = ((distance % cycle) / speed + (double)phase % duration) % duration;
        if (seconds < 0d)
        {
            seconds += duration;
        }

        // Rounding to float must not turn the last instant of a cycle into its end.
        return Math.Min((float)seconds, MathF.BitDecrement(duration));
    }
}
