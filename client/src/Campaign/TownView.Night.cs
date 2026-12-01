using Godot;
using Hanul.Sim.Campaign;
using Hanul.Sim.Content;

namespace Hanul.Client.Campaign;

/// <summary>
/// The town at night: the streets fall into a deep blue, and the houses light their windows at dusk. Late in the night
/// the windows go dark one by one (each house keeps its own hours), and a few light again before dawn. Presentation only.
/// </summary>
public sealed partial class TownView
{
    /// <summary>The streets' light: the full blue of the night, the warm dusk and dawn, plain day.</summary>
    private static Color TownTint(float hour)
    {
        Color tint = Daylight.Tint(hour);

        // Deeper than the map's night, so the lit windows and lamps carry the scene.
        return Daylight.IsNight(hour) ? tint * new Color(0.86f, 0.88f, 1f) : tint;
    }

    /// <summary>How many houses in a hundred still have a light on at this hour.</summary>
    internal static int LitShare(float hour) => hour switch
    {
        >= 17.5f and < 22f => 90,
        >= 22f => 60,
        < 1.5f => 40,
        < 4f => 14,
        < 6.5f => 35,
        _ => 0,
    };

    /// <summary>Warm windows along a house's front, each on or off by the house's own late hours.</summary>
    private void PaintWindows(Node2D canvas, Placed placed, float hour, float strength)
    {
        if (placed.Lot is not { } lot || placed.Flat || _defs[lot.Structure].Decor || _defs[lot.Structure].Shape is StructureShape.Field or StructureShape.Tree)
        {
            return;
        }

        int share = LitShare(hour);
        if (share <= 0)
        {
            return;
        }

        float w = placed.Sprite.Width;
        int windows = Math.Clamp((int)(w / 22f), 1, 4);
        float y = placed.Position.Y + placed.Sprite.Feet - Math.Min(placed.Sprite.Feet * 0.35f, 14f);
        for (int i = 0; i < windows; i++)
        {
            if (TownGround.Hash(lot.Id, i, 0x71dUL) % 100 >= share)
            {
                continue;
            }

            float x = placed.Position.X + w * (i + 1) / (windows + 1);
            Vector2 at = PlacedVisualPoint(placed, new Vector2(x, y));
            float flicker = 1f + 0.05f * Mathf.Sin(_time * 2.3f + lot.Id * 1.7f + i);
            float r = 9f * flicker;
            canvas.DrawTextureRect(_glowTexture!, new Rect2(at - new Vector2(r, r), new Vector2(r * 2, r * 2)), false, new Color(_light, 0.5f * strength));
            canvas.DrawRect(new Rect2(at - new Vector2(1.5f, 2f), new Vector2(3f, 4f)), new Color(_light.Lightened(0.35f), 0.55f * strength));
        }
    }
}
