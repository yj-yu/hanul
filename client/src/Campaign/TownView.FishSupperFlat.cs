using Godot;
using Hanul.Client.Ui;

namespace Hanul.Client.Campaign;

public partial class TownView
{
    // Use the street's depth order and canvas tint, even when the 3D viewport is disabled.
    private void DrawFlatFishSupper(Node2D canvas, Vector2 at, int count, bool carried, bool left, bool waiting = false)
    {
        count = Math.Clamp(count, 0, 3);
        carried &= count > 0;
        bool table = count > 0 && !carried && !waiting;
        Vector2 origin = at.Round();
        Color ink = new("#362536"), red = new("#a33926"), silk = new("#f54c2d"),
            straw = new("#ffda87"), rim = new("#eaa24d"), ivory = new("#fff3cd");
        void Box(int x, int y, int w, int h, Color color) =>
            canvas.DrawRect(new Rect2(origin.X + x, origin.Y + y, w, h), color);

        if (table)
        {
            WorldContactShadow.Draw(canvas, origin, 3f);
            Box(-14, -17, 2, 16, ink);
            Box(-16, -18, 6, 7, ink);
            Box(-15, -17, 4, 5, rim);
            Box(-14, -17, 2, 5, ivory);
            Box(-10, -6, 20, 8, ink);
            Box(-9, -5, 18, 6, red);
            Box(-11, -10, 22, 9, ink);
            Box(-10, -9, 20, 7, red);
            Box(-10, -2, 20, 1, rim);
            Box(-4, -10, 13, 7, new Color("#aad6bc"));
            for (int i = 0; i < count; i++)
            {
                int y = -7 + i * 2 - count + 1;
                Box(-3, y, 9, 2, ink);
                Box(-2, y, 8, 1, rim);
                Box(1, y, 1, 1, ivory);
                Box(4, y, 1, 1, ivory);
                Box(6, y, 2, 2, rim);
            }
            for (int i = 0; i < Math.Min(count, 2); i++)
            {
                int y = -6 - 4 * i;
                Box(-10, y, 6, 3, ink);
                Box(-9, y, 4, 2, new Color("#61beba"));
                Box(-9, y - 1, 4, 1, ivory);
            }
            int drift = UiFx.Still || GameOptions.LowGraphics ? 0 : Mathf.RoundToInt(Mathf.Sin(_time * 2.6f));
            Box(-7, -13, 1, 3, new Color(ivory, 0.7f));
            Box(-7 + drift, -15, 1, 2, new Color(ivory, 0.5f));
            Box(11, -6, 8, 6, ink);
            Box(12, -3, 6, 2, red);
            Box(12, -6, 2, 2, silk);
            Box(15, -6, 2, 2, straw);
            origin += new Vector2(-15, 3);
            count = 0;
        }
        if (carried) origin += new Vector2(left ? -3 : 3, -4);
        else WorldContactShadow.Draw(canvas, origin, 1.25f);
        int half = table ? 5 : 7;
        Box(-half, -5, 2 * half, 4, ink);
        Box(1 - half, -2, 2 * half - 2, 3, ink);
        Box(1 - half, -3, 2 * half - 2, 2, rim);
        Box(2 - half, -1, 2 * half - 4, 1, straw);
        for (int i = 0; i < count; i++)
        {
            int x = (2 * i - count + 1) * 2;
            int y = -8 + (i & 1);
            Box(x - 1, y, 3, 5, new Color("#297b92"));
            Box(x, y, 2, 5, new Color("#9de9ef"));
            Box(x, y + 1, 1, 1, ink);
            Box(x - 1, y, 3, 1, ivory);
        }
        Box(-half, -4, 2 * half, 1, straw);
        int knot = carried ? -3 : -10;
        if (!carried) Box(-half + 1, knot - 2, 1, 8, rim);
        Box(-half, knot - 1, 5, 3, silk);
        Box(-half + 1, knot, 1, 1, ivory);
        Box(-half + 5, knot - 1, 2, 1, silk);
        Box(-half + 5, knot + 1, 2, 1, silk);
    }
}
