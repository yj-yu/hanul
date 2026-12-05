namespace Hanul.Shared.Presentation;

/// <summary>Visual-only pacing around an estate workplace. Rest poses keep both feet at a fixed ground position.</summary>
public static class EstateWalkerPace
{
    private const float TurnPoint = 0.8f;

    /// <summary>Keep the visual stride within the 24-pixel WalkPose cycle, even in long-running estates.</summary>
    public static float AdvanceStride(float previous, float step, bool moving, float maxStep)
    {
        float phase = float.IsFinite(previous) && previous >= 0f ? previous % 24f : 0f;
        // A rest pose or a discontinuous sample must not advance the walking animation.
        if (!moving || !float.IsFinite(step) || step < 0f || step > maxStep)
        {
            return phase;
        }

        return (phase + step) % 24f;
    }

    public static (float Offset, bool Moving, bool Left) Sample(float phase, float reach)
    {
        float sway = MathF.Sin(phase);
        // Hold at each end of the path before turning. Match the moving flag to the actual path,
        // rather than continuing to slide while an idle sprite is displayed.
        float travel = Math.Clamp(sway / TurnPoint, -1f, 1f);
        // Ease into the planted rest pose: the cubic has zero slope at either end,
        // unlike a clipped sine, which stops with a non-zero walking velocity.
        float offset = travel * (1.5f - 0.5f * travel * travel) * reach;
        bool moving = MathF.Abs(sway) < TurnPoint && reach > 0f;
        return (offset, moving, MathF.Cos(phase) < 0f);
    }
}
