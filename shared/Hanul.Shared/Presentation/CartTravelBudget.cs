namespace Hanul.Shared.Presentation;

/// <summary>One frame's movement allowance for a decorative cart following street waypoints.</summary>
public struct CartTravelBudget
{
    public CartTravelBudget(float distance)
    {
        Remaining = float.IsFinite(distance) && distance > 0f ? distance : 0f;
    }

    public float Remaining { get; private set; }

    /// <summary>Spend only the distance actually travelled; a coincident waypoint costs nothing.</summary>
    public float Take(float distance, out bool reached)
    {
        reached = false;
        if (!float.IsFinite(distance) || distance < 0f)
        {
            return 0f;
        }

        reached = distance <= Remaining;
        float travel = Math.Min(distance, Remaining);
        Remaining -= travel;
        return travel;
    }
}
