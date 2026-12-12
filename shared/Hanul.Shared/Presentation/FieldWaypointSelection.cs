namespace Hanul.Shared.Presentation;

/// <summary>Advance past reached field path points without spending a movement frame.</summary>
public static class FieldWaypointSelection
{
    /// <summary>Clear a completed route and return true once, or retain its first unreached target.</summary>
    public static bool SkipReached<T>(T position, ref T? target, Queue<T> pending,
        Func<T, T, float> distanceSquared) where T : struct
    {
        while (target is { } point && distanceSquared(position, point) < 0.0001f)
        {
            if (pending.TryDequeue(out T next))
            {
                target = next;
            }
            else
            {
                target = null;
                return true;
            }
        }

        return false;
    }
}
