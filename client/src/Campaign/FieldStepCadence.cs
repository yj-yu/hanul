namespace Hanul.Client.Campaign;

/// <summary>Presentation-only stride phase; one foot contact per half gait cycle.</summary>
internal static class FieldStepCadence
{
    // A moving vessel carries its passenger; only ground movement uses the walking poses.
    internal static bool IsWalking(bool moving, bool atSea) => moving && !atSea;

    internal static bool Advance(ref float phase, float distance, bool onLand)
    {
        if (distance <= 0f)
        {
            return false;
        }

        float next = phase + distance;
        bool contact = (int)(next / 12f) != (int)(phase / 12f);
        phase = next % 24f;
        // A long frame may cross several contacts, but never queue a burst of sounds.
        return onLand && contact;
    }
}
