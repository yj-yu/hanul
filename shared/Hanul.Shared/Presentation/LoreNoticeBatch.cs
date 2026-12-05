namespace Hanul.Shared.Presentation;

/// <summary>Presentation-only lifetime and one-shot sound for a coalesced lore notice.</summary>
public sealed class LoreNoticeBatch
{
    public const float ShowSeconds = 4.5f;
    public const float FadeSeconds = 0.6f;

    public bool Covered { get; private set; }
    public int Extra { get; private set; }
    public float Remaining { get; private set; }
    public bool Visible => !Covered && Remaining > 0f;
    public float Opacity => Math.Clamp(Remaining / FadeSeconds, 0f, 1f);

    /// <summary>Extends the notice and returns true only for the first discovery of a visible batch.</summary>
    public bool Announce()
    {
        bool fresh = Remaining <= 0f;
        Extra = fresh ? 0 : Extra + 1;
        Remaining = ShowSeconds;
        return fresh && !Covered;
    }

    public void SetCovered(bool covered) => Covered = covered;

    public void Dismiss() => Remaining = 0f;

    public void Advance(float delta)
    {
        if (Visible)
        {
            Remaining = Math.Max(0f, Remaining - Math.Max(0f, delta));
        }
    }
}
