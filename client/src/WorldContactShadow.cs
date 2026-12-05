using Godot;

namespace Hanul.Client;

/// <summary>Anchors upright sprites to the ground with a small north-west-lit pixel shadow.</summary>
internal static class WorldContactShadow
{
    private static readonly Color Cast = new(0.08f, 0.10f, 0.18f, 0.25f);
    private static readonly Color Contact = new(0.04f, 0.04f, 0.09f, 0.50f);

    public static void Draw(CanvasItem canvas, Vector2 feet, float scale = 1f)
    {
        feet = feet.Round();
        if (!GameOptions.LowGraphics)
        {
            canvas.DrawRect(new Rect2(feet + new Vector2(-3f, -1f) * scale, new Vector2(11f, 3f) * scale), Cast);
        }
        canvas.DrawRect(new Rect2(feet + new Vector2(-5f, -1f) * scale, new Vector2(10f, 2f) * scale), Contact);
    }
}
