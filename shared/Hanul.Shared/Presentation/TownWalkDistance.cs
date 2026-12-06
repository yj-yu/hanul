namespace Hanul.Shared.Presentation;

/// <summary>Held direction is a unit vector, not a one-pixel click destination.</summary>
public static class TownWalkDistance
{
    /// <summary>Only a click waypoint is consumed by a collision substep; held input stays active.</summary>
    public static float RemainingAfterStep(float remaining, float distance, bool heldDirection) =>
        heldDirection ? remaining : Math.Max(0f, remaining - distance);

    public static float Step(float speed, float delta, float remaining, bool heldDirection)
    {
        if (remaining <= 0f || speed <= 0f || delta <= 0f)
        {
            return 0f;
        }

        // Collision is sampled at the end of each axis step. Bound both input modes
        // to four town pixels (a quarter tile) after a long frame. Click movement
        // must also stop at its actual waypoint; held input has no waypoint.
        float limit = heldDirection ? 4f : Math.Min(4f, remaining);
        return Math.Min(speed * delta, limit);
    }
}
