namespace Hanul.Shared.Presentation;

/// <summary>Walking distance in base-map pixels, independent of the player's camera zoom.</summary>
public static class MapWalkDistance
{
    /// <summary>Only an uninterrupted land journey should show a walking pose.</summary>
    public static bool ShouldWalk(bool travelling, bool fromSea, bool toSea, bool halted, bool resting) =>
        travelling && !fromSea && !toSea && !halted && !resting;

    public static float AtProgress(float distance, float fitScale, float progress = 1f) =>
        Math.Max(0f, distance) * Math.Max(0f, fitScale) * Math.Clamp(progress, 0f, 1f);
}
