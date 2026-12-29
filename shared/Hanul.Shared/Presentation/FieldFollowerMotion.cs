using Hanul.Sim.Campaign;

namespace Hanul.Shared.Presentation;

/// <summary>Distance sampling and independent walking phase for visual field companions.</summary>
public static class FieldFollowerMotion
{
    // Keep the same length before and after stopping to save an escort.
    // Drop the oldest point first so a full restored list never has to grow.
    public static void PushFootprint<T>(List<T> trail, T point)
    {
        const int keep = SavedEscortPost.MaxTrail - 1;
        if (trail.Count > keep) trail.RemoveRange(keep, trail.Count - keep);
        trail.Insert(0, point);
    }

    /// <summary>Keep reached corners even inside the usual six-pixel sample spacing.</summary>
    public static void RecordLocalLeg<T>(List<T> trail, T from, T to, bool corner, Func<T, T, float> distanceSquared)
    {
        if (trail.Count == 0) trail.Add(from);
        float spacing = distanceSquared(trail[0], to);
        if (spacing > 36f || (corner && spacing > 0.000001f))
        {
            PushFootprint(trail, to);
        }
    }

    // Samples run from the current leader position through the newest to oldest retained points.
    // Clamp to the oldest point until there is enough history; skip coincident samples.
    public static (T Feet, int Index) Sample<T>(T leader, IReadOnlyList<T> trail, float behind,
        Func<T, T, float> distance, Func<T, T, float, T> lerp)
    {
        T newer = leader;
        for (int i = 0; i < trail.Count; i++)
        {
            T older = trail[i];
            float length = distance(newer, older);
            if (length > 0f && behind <= length)
            {
                return (lerp(newer, older, behind / length), i);
            }
            behind -= length;
            newer = older;
        }
        return (newer, trail.Count - 1);
    }

    /// <summary>Share short retained trails between the visible companions without inventing off-path positions.</summary>
    public static float Spacing<T>(T leader, IReadOnlyList<T> trail, int followers, float preferred,
        Func<T, T, float> distance)
    {
        if (followers <= 0)
        {
            return 0f;
        }

        float available = 0f;
        float needed = followers * preferred;
        T newer = leader;
        foreach (T older in trail)
        {
            available += distance(newer, older);
            if (available >= needed)
            {
                return preferred;
            }
            newer = older;
        }
        return available / followers;
    }

    /// <summary>Record accepted manual ground movement without cutting meaningful turns or blocked shortcuts.</summary>
    public static void RecordManualStep<T, TContext>(List<T> trail, T from, T to,
        Func<T, T, float> distance, TContext context, Func<TContext, T, T, bool> canWalkStraight)
    {
        const float epsilon = 0.001f;
        float outgoing = distance(from, to);
        if (outgoing <= epsilon)
        {
            return;
        }

        if (trail.Count == 0)
        {
            trail.Add(from);
        }
        else
        {
            T latest = trail[0];
            float incoming = distance(latest, from);
            if (incoming > epsilon)
            {
                float chord = distance(latest, to);
                // Law of cosines: at least a 45-degree turn after one pixel of travel.
                // Do not fill the trail with tiny steering corrections at high frame rates.
                bool turn = incoming >= 1f && chord * chord <= incoming * incoming
                    + outgoing * outgoing + 1.41421356f * incoming * outgoing;
                // Even a smaller turn matters if its shortcut is blocked. Straight steps
                // need no extra collision query; the caller already accepted the actual leg.
                if (turn || (incoming + outgoing - chord > epsilon && !canWalkStraight(context, latest, to)))
                {
                    Push(from);
                }
            }
        }

        if (distance(trail[0], to) > 6f)
        {
            Push(to);
        }

        void Push(T point)
        {
            if (distance(trail[0], point) <= epsilon)
            {
                return;
            }
            PushFootprint(trail, point);
        }
    }

    /// <summary>Preserve road corners crossed between visual frames in a bounded, newest-first trail.</summary>
    public static void RecordRoadStep<T>(List<T> trail, IReadOnlyList<T> road, float fromIndex, float toIndex,
        T from, T to, Func<T, T, float> distance)
    {
        if (trail.Count == 0 && fromIndex == toIndex && distance(from, to) <= 0.001f)
        {
            return;
        }

        // Endpoints have already been checked against the road by the caller.
        int first = toIndex >= fromIndex ? (int)MathF.Floor(fromIndex) + 1 : (int)MathF.Ceiling(fromIndex) - 1;
        int direction = toIndex >= fromIndex ? 1 : -1;
        bool Crosses(int i) => direction > 0 ? i <= toIndex : i >= toIndex;

        if (trail.Count == 0 || Crosses(first))
        {
            Push(from);
        }
        for (int i = first; i >= 0 && i < road.Count && Crosses(i); i += direction)
        {
            Push(road[i]);
        }
        if (distance(trail[0], to) > 6f)
        {
            Push(to);
        }

        void Push(T point)
        {
            if (trail.Count > 0 && distance(trail[0], point) <= 0.001f)
            {
                return;
            }
            PushFootprint(trail, point);
        }
    }

    /// <summary>Measure a follower's step along its retained trail, including crossed corners.
    /// Return null when the previous feet are no longer on the retained path or the arc exceeds the allowed step.</summary>
    public static float? TravelledOnTrail<T>(T feet, int index, T previous, IReadOnlyList<T> trail,
        Func<T, T, float> distance, float maxDistance = float.PositiveInfinity)
    {
        if (distance(feet, previous) <= 0.001f)
        {
            return 0f;
        }

        float travelled = 0f;
        T newer = feet;
        for (int i = Math.Max(0, index); i < trail.Count; i++)
        {
            T older = trail[i];
            float length = distance(newer, older);
            float fromNewer = distance(newer, previous);
            float toOlder = distance(previous, older);
            // The previous point must lie on this segment, not on its extension.
            if (MathF.Abs(fromNewer + toOlder - length) <= 0.001f)
            {
                float arc = travelled + fromNewer;
                return arc <= maxDistance + 0.001f ? arc : null;
            }

            travelled += length;
            newer = older;
        }

        return null;
    }

    /// <summary>One visible slot's bounded phase; replacing the occupant never inherits movement.</summary>
    public struct Gait
    {
        private float _x;
        private float _y;
        public int? Person { get; private set; }
        public float Phase { get; private set; }
        public bool Moving { get; private set; }

        public bool Update(int person, float x, float y, float? pathDistance = null)
        {
            if (Person != person)
            {
                Person = person;
                _x = x;
                _y = y;
                Phase = 0f;
                Moving = false;
                return true;
            }

            float dx = x - _x;
            float dy = y - _y;
            float squared = dx * dx + dy * dy;
            bool wasMoving = Moving;
            Moving = squared > 0.000001f;
            if (Moving)
            {
                // Same 24-pixel cycle as FieldStepCadence, but followers never emit extra footstep sounds.
                float chord = MathF.Sqrt(squared);
                float travelled = pathDistance is { } along && float.IsFinite(along)
                    ? MathF.Max(chord, along) : chord;
                Phase = (Phase + travelled % 24f) % 24f;
            }
            _x = x;
            _y = y;
            return squared > 0f || wasMoving != Moving;
        }
    }
}
