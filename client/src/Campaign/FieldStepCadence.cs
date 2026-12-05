namespace Hanul.Client.Campaign;

/// <summary>Presentation-only stride phase; one foot contact per half gait cycle.</summary>
internal static class FieldStepCadence
{
    // A moving vessel carries its passenger; only ground movement uses the walking poses.
    internal static bool IsWalking(bool moving, bool atSea) => moving && !atSea;

    internal static bool Advance(ref float phase, float distance, bool onLand)
    {
        if (!float.IsFinite(phase) || phase < 0f || phase >= 24f)
        {
            phase = 0f;
        }
        if (!float.IsFinite(distance) || distance <= 0f)
        {
            return false;
        }

        // Keep the remainder before adding it to the phase, even after an unusually long step.
        float next = phase + distance % 24f;
        bool contact = distance >= 12f || (phase < 12f && next >= 12f) || next >= 24f;
        phase = next % 24f;
        // A long frame may cross several contacts, but never queue a burst of sounds.
        return onLand && contact;
    }
}
