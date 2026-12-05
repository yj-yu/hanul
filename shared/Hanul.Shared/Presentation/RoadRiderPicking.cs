namespace Hanul.Shared.Presentation;

/// <summary>Pointer selection for named road travellers, separate from nearest-person keyboard interaction.</summary>
public static class RoadRiderPicking
{
    public const float ReachSquared = 32f * 32f;

    public static bool CanReach(float distanceSquared) => distanceSquared >= 0f && distanceSquared < ReachSquared;

    // A smaller depth is in front in either renderer. Keep the first candidate on an exact tie.
    public static bool PreferHit(bool hit, float distanceSquared, float depth, float bestDepth) =>
        hit && CanReach(distanceSquared) && float.IsFinite(depth) && depth < bestDepth;
}
