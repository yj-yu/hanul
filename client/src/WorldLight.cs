using Godot;

namespace Hanul.Client;

/// <summary>A shared radial falloff for windows, lanterns and fires in the pixel world.</summary>
internal static class WorldLight
{
    private static Texture2D? _glow;

    public static Texture2D Glow => _glow ??= CreateGlow();

    public static void Draw(CanvasItem canvas, Vector2 origin, float radius, Color tint)
    {
        var size = new Vector2(radius * 2f, radius * 2f);
        canvas.DrawTextureRect(Glow, new Rect2(origin.Round() - size / 2f, size), false, tint);
    }

    private static Texture2D CreateGlow()
    {
        var gradient = new Gradient();
        gradient.SetColor(0, Colors.White);
        gradient.SetColor(1, new Color(1f, 1f, 1f, 0f));
        gradient.AddPoint(0.4f, new Color(1f, 1f, 1f, 0.45f));
        return new GradientTexture2D
        {
            Gradient = gradient,
            Width = 64,
            Height = 64,
            Fill = GradientTexture2D.FillEnum.Radial,
            FillFrom = new Vector2(0.5f, 0.5f),
            FillTo = new Vector2(1f, 0.5f),
        };
    }
}
