namespace Hanul.Shared.Presentation;

/// <summary>Chooses a discrete pixel-art pose from a projected heading.</summary>
public static class ProjectedSpriteFacing
{
    public static (bool Left, bool Rear) Resolve(float x, float y, bool left, bool rear)
    {
        float horizontal = Math.Abs(x);
        float vertical = Math.Abs(y);
        return (horizontal > Math.Max(0.001f, vertical * 0.22f) ? x < 0f : left,
            vertical > Math.Max(0.001f, horizontal * 0.20f) ? y < 0f : rear);
    }
}
