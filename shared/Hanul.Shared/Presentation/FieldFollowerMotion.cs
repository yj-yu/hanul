namespace Hanul.Shared.Presentation;

/// <summary>Distance sampling and independent walking phase for visual field companions.</summary>
public static class FieldFollowerMotion
{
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

    /// <summary>One visible slot's bounded phase; replacing the occupant never inherits movement.</summary>
    public struct Gait
    {
        private float _x;
        private float _y;
        public int? Person { get; private set; }
        public float Phase { get; private set; }
        public bool Moving { get; private set; }

        public bool Update(int person, float x, float y)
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
                Phase = (Phase + MathF.Sqrt(squared) % 24f) % 24f;
            }
            _x = x;
            _y = y;
            return squared > 0f || wasMoving != Moving;
        }
    }
}
