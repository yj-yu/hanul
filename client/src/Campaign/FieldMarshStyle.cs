using Godot;

namespace Hanul.Client.Campaign;

internal static class FieldMarshStyle
{
    internal static readonly Color Peat = new("#40584d");
    internal static readonly Color Silt = new("#777356");
    internal static readonly Color Shelf = new("#586252");
    internal static readonly Color Ripple = new("#929b86");

    internal static float Phase(Vector2 centre) => centre.X * 0.042f + centre.Y * 0.030f;

    internal static float SiltAt(float angle, float phase) => Mathf.SmoothStep(-0.65f, 0.74f,
        Mathf.Sin(2f * angle + phase) + Mathf.Sin(5f * angle - phase) * 0.34f);

    internal static float EdgeAt(float angle, float phase) => Mathf.Sin(angle * 11f + phase) * 0.6f;
}
