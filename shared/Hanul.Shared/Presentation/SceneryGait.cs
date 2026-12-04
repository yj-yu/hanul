using System;

namespace Hanul.Shared.Presentation;

/// <summary>Distance-driven scenery gait, independent of wall-clock pauses and render rate.</summary>
public static class SceneryGait
{
    /// <summary>Convert actual movement into the atlas's nominal playback seconds, wrapped to one cycle.</summary>
    public static float LoopSeconds(double distance, float speed, float phase, float duration)
    {
        if (speed <= 0f || duration <= 0f)
        {
            return 0f;
        }

        return (float)((distance / speed + phase) % duration);
    }
}
