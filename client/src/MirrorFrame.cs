using Godot;

namespace Hanul.Client;

internal static class MirrorFrame
{
    // Godot flips within the selected 2D atlas region. Moving X selects a different frame.
    internal static Rect2 Horizontal(Rect2 rect) => new(rect.Position, new Vector2(-rect.Size.X, rect.Size.Y));
}
