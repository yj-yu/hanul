namespace Hanul.Shared.Presentation;

/// <summary>Keep the quiet edge of a waterfall loop from repeatedly restarting.</summary>
public static class WaterfallAmbiencePolicy
{
    // Linear gains: about -40 dB to start and -54 dB to stop, before the mix offset.
    public const float StartGain = 0.01f;
    public const float StopGain = 0.002f;

    public static bool ShouldPlay(float gain, bool playing) =>
        float.IsFinite(gain) && gain >= (playing ? StopGain : StartGain);
}
