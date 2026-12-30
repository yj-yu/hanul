using Godot;

namespace Hanul.Client;

/// <summary>
/// The shadows the soldiers stand on, drawn as one layer behind the battle scene and the crowd of sprites, so a
/// shadow never covers a man's legs whichever way the host is being drawn.
/// </summary>
public sealed partial class FootLayer : Node2D
{
    // Across and Reach are in world space so the same cutout fits a sloping 3D tile and a flat canvas.
    internal readonly record struct SunShadow(Texture2D Mask, Vector2 Across, Vector2 Reach, Color Ink);
    private const int Width = 12;
    private const int Height = 16;
    private readonly List<(Texture2D Texture, Vector2 At, Color Tint)> _marks = new();
    private readonly List<(Rect2 Rect, float Alpha)> _casts = new();
    private ImageTexture? _mask;
    private Transform2D _basis;
    private Transform2D _inverse;
    private SunShadow? _shadow;

    /// <summary>Orient the whole canvas batch once, including when the player turns the camera.</summary>
    internal SunShadow? Begin(BattleLighting? lighting, Vector2 right, Vector2 depth)
    {
        _marks.Clear();
        _casts.Clear();
        _shadow = null;
        if (lighting is not { } light) return null;

        Vector2 away = new(-light.Direction.X, -light.Direction.Z);
        Vector2 axis = away.Normalized();
        // Match the trees' sun projection in the terrain's stretched rest space.
        Vector2 reach = axis * Mathf.Clamp(18f * away.Length() / light.Direction.Y, 9f, 22f);
        Vector2 across = new Vector2(axis.Y, -axis.X) * 13f;
        reach.Y /= BattleRelief.MeshStretch;
        across.Y /= BattleRelief.MeshStretch;
        _basis = new Transform2D(Screen(across) / Width, -Screen(reach) / Height, Vector2.Zero);
        _inverse = _basis.AffineInverse();
        Color ink = new(0.095f, 0.073f, 0.16f, 0.40f * light.Strength);
        return _shadow = new SunShadow(_mask ??= MakeMask(), across, reach, ink);

        Vector2 Screen(Vector2 v) => new(v.Dot(right), v.Dot(depth));
    }

    // A broken edge below the helmet and shoulders reads even at half size.
    private static ImageTexture MakeMask()
    {
        string[] silhouette =
        [
            "....++++....", "...+####+...", "...######...", "...+####+...",
            ".++######++.", "+##########+", "+##########+", ".##########.",
            ".+########+.", "..########..", "..+######+..", "...######...",
            "...######...", "...##++##...", "...##..##...", "...++..++...",
        ];
        using var image = Image.CreateEmpty(Width, Height, false, Image.Format.Rgba8);
        for (int y = 0; y < Height; y++)
        {
            for (int x = 0; x < Width; x++)
            {
                float opacity = silhouette[y][x] switch { '#' => 1f, '+' => 0.48f, _ => 0f };
                image.SetPixel(x, y, new Color(Colors.White, opacity * (0.67f + 0.022f * y)));
            }
        }
        return ImageTexture.CreateFromImage(image);
    }

    internal void Cast(Vector2 feet, float scale, float opacity)
    {
        if (_shadow is null) return;
        Vector2 size = new(Width * scale, Height * scale);
        _casts.Add((new Rect2(_inverse * feet - new Vector2(size.X * 0.5f, size.Y), size), opacity));
    }

    /// <summary>Adds one shadow with its top-left corner at <paramref name="at"/>.</summary>
    public void Add(Texture2D texture, Vector2 at, Color tint) => _marks.Add((texture, at, tint));

    /// <summary>Draws this frame's shadows.</summary>
    public void End() => QueueRedraw();

    public override void _Draw()
    {
        if (_shadow is { } shade && _casts.Count > 0)
        {
            DrawSetTransformMatrix(_basis);
            foreach ((Rect2 rect, float opacity) in _casts)
            {
                DrawTextureRect(shade.Mask, rect, false, new Color(shade.Ink, shade.Ink.A * opacity));
            }
            DrawSetTransformMatrix(Transform2D.Identity);
        }
        foreach ((Texture2D texture, Vector2 at, Color tint) in _marks)
        {
            DrawTexture(texture, at, tint);
        }
    }
}
