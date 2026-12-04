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

        // Keep a held-key collision step short after a long frame (four town pixels).
        // Click movement still stops at its actual destination.
        return Math.Min(speed * delta, heldDirection ? 4f : remaining);
    }
}
