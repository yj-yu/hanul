namespace Hanul.Shared.Presentation;

/// <summary>Visual-only pacing around an estate workplace. Rest poses keep both feet at a fixed ground position.</summary>
public static class EstateWalkerPace
{
    private const float TurnPoint = 0.8f;

    public static (float Offset, bool Moving, bool Left) Sample(float phase, float reach)
    {
        float sway = MathF.Sin(phase);
        // Hold at each end of the path before turning. Match the moving flag to the actual path,
        // rather than continuing to slide while an idle sprite is displayed.
        float offset = Math.Clamp(sway / TurnPoint, -1f, 1f) * reach;
        bool moving = MathF.Abs(sway) < TurnPoint && reach > 0f;
        return (offset, moving, MathF.Cos(phase) < 0f);
    }
}
