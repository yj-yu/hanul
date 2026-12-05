namespace Hanul.Shared.Presentation;

/// <summary>Held direction is a unit vector, not a one-pixel click destination.</summary>
public static class TownWalkDistance
{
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
