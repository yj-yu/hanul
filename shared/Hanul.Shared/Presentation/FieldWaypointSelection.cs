namespace Hanul.Shared.Presentation;

/// <summary>Advance past reached field path points without spending a movement frame.</summary>
public static class FieldWaypointSelection
{
    public enum RouteResult { Pending, Arrived, Blocked }

    /// <summary>Spend one local walking frame along individual collision-checked legs.
    /// Speed is sampled at each leg's start, and arrival is reported without invoking game callbacks.</summary>
    public static RouteResult Advance<T, TContext>(ref T position, ref T? target, Queue<T> pending,
        float seconds, TContext context, Func<T, T, float> distanceSquared,
        Func<T, T, float, T> moveToward, Func<TContext, T, float> speedAt,
        Func<TContext, T, T, bool> canWalk, Action<TContext, T, T, bool> recordLeg,
        out float travelled) where T : struct
    {
        travelled = 0f;
        if (SkipReached(position, ref target, pending, distanceSquared))
        {
            return RouteResult.Arrived;
        }

        while (target is { } point && float.IsFinite(seconds) && seconds > 0f)
        {
            float speed = speedAt(context, position);
            if (!float.IsFinite(speed) || speed <= 0f)
            {
                break;
            }

            float length = MathF.Sqrt(distanceSquared(position, point));
            var budget = new WaypointTravelBudget(speed * seconds);
            float step = budget.Take(length, out bool reached);
            if (step <= 0f)
            {
                break;
            }

            T from = position;
            T next = reached ? point : moveToward(from, point, step);
            if (!canWalk(context, from, next))
            {
                return RouteResult.Blocked;
            }

            float actual = MathF.Sqrt(distanceSquared(from, next));
            if (!float.IsFinite(actual) || actual <= 0f)
            {
                break;
            }

            position = next;
            travelled += actual;
            recordLeg(context, from, next, reached && pending.Count > 0);
            if (!reached)
            {
                break;
            }

            seconds = Math.Max(0f, seconds - step / speed);
            if (SkipReached(position, ref target, pending, distanceSquared))
            {
                return RouteResult.Arrived;
            }
        }

        return RouteResult.Pending;
    }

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
