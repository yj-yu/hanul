namespace Hanul.Shared.Presentation;

/// <summary>Walking distance in base-map pixels, independent of the player's camera zoom.</summary>
public static class MapWalkDistance
{
    public static float AtProgress(float distance, float fitScale, float progress = 1f) =>
        Math.Max(0f, distance) * Math.Max(0f, fitScale) * Math.Clamp(progress, 0f, 1f);
}
