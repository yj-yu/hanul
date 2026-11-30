using Godot;

namespace Hanul.Client;

/// <summary>
/// The shadows the soldiers stand on, drawn as one layer behind the battle scene and the crowd of sprites, so a
/// shadow never covers a man's legs whichever way the host is being drawn.
/// </summary>
public sealed partial class FootLayer : Node2D
{
    private readonly List<(Texture2D Texture, Vector2 At, Color Tint)> _marks = new();

    /// <summary>Forgets last frame's shadows.</summary>
    public void Begin() => _marks.Clear();

    /// <summary>Adds one shadow with its top-left corner at <paramref name="at"/>.</summary>
    public void Add(Texture2D texture, Vector2 at, Color tint) => _marks.Add((texture, at, tint));

    /// <summary>Draws this frame's shadows.</summary>
    public void End() => QueueRedraw();

    public override void _Draw()
    {
        foreach ((Texture2D texture, Vector2 at, Color tint) in _marks)
        {
            DrawTexture(texture, at, tint);
        }
    }
}
