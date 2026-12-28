using Godot;

namespace Hanul.Client.Campaign;

public partial class FieldView
{
    private void DrawSwallowRipples(Vector2[] piers, bool still, bool tower)
    {
        float t = still ? 0 : _time;
        float hour = FieldHour;
        float day = Mathf.Clamp(Mathf.Min(hour - 6.8f, 18 - hour) / 3.5f, 0, 1);
        Color sky = new Color("#f6ba9a").Lerp(new Color("#b1ebe5"), day);
        Color shade = new("#16182a");
        Color bank = new("#102b37"), moss = new("#1d4946"), grass = new("#35695d");

        // PaintSwallowValley adds 0–2 pixels of bank jitter. Stay inside the
        // narrowest channel and clip each broken reflection as the river bends.
        static int Radius(int y) => 5 + (y - 132) * 3 / 4;
        void Streak(int x, int y, int length, Color ink, float alpha)
        {
            if (y < 132 || y >= Height) return;
            int centre = ValleyStream(y), span = Radius(y) - 2;
            int left = Math.Max(x, centre - span), right = Math.Min(x + length, centre + span);
            if (right > left) DrawRect(new Rect2(left, y, right - left, 1), new Color(ink, alpha));
        }

        // The rear row comes last in the projection array. Paint it first and
        // keep its reflection short enough to clear the nearer row of stone feet.
        for (int i = piers.Length - 1; i >= 0; --i)
        {
            int x = Mathf.RoundToInt(piers[i].X), y = Mathf.RoundToInt(piers[i].Y);
            if (y < 132 || y >= Height) continue;
            bool rear = i >= piers.Length / 2;
            int offset = x - ValleyStream(y);
            float dry = Mathf.Clamp((Math.Abs(offset) - Radius(y) + 4) / 8f, 0, 1);
            DrawRect(new Rect2(x - 8, y, 18, 4), new Color(shade, 0.50f));
            DrawRect(new Rect2(x - 6, y + 4, 14, 1), new Color(shade, 0.27f));
            if (dry > 0)
            {
                // Low turf and broken slate on the landward side only.
                int side = offset < 0 ? -1 : 1;
                int toe = x + side * (rear ? 8 : 10);
                DrawRect(new Rect2(x - 11, y - 2, 23, 5), new Color(bank, dry));
                DrawRect(new Rect2(x - 8, y + 3, 17, 2), new Color(bank, dry));
                DrawRect(new Rect2(toe - 5, y, 10, 3), new Color(moss, dry));
                DrawRect(new Rect2(toe - 3, y - 1, 6, 1), new Color(grass, dry));
                DrawRect(new Rect2(toe - 4, y + 3, 7, 1), new Color(shade, dry));
                DrawRect(new Rect2(x - side * 8 - 2, y + 2, 5, 1), new Color(moss, dry));
                if (!rear)
                {
                    DrawRect(new Rect2(toe, y - 5, 1, 5), new Color(moss, dry));
                    DrawRect(new Rect2(toe + side * 2, y - 3, 1, 3), new Color(grass, dry));
                }
                if (dry >= 1) continue;
            }
            float phase = t * 2.1f + i * 2.4f;
            int reach = rear ? 2 : tower && y < 190 ? 3 : 5;
            for (int j = 0; j < reach; ++j)
            {
                int drift = Mathf.RoundToInt(2 * Mathf.Sin(phase - j * 1.7f));
                int row = y + 4 + 2 * j;
                Streak(x - 5 + drift, row, 10 - j, shade, (0.44f - j * 0.08f) * (1 - dry));
                if (j % 2 == 0) Streak(x - 6 + drift, row, 2, sky, (0.37f - j * 0.06f) * (1 - dry));
            }
            int rim = 10 + Mathf.RoundToInt(2 * Mathf.Sin(phase));
            Streak(x - rim, y, 6, sky, 0.45f * (1 - dry));
            Streak(x + rim - 5, y + 1, 6, sky, 0.28f * (1 - dry));
            Streak(x - rim + 1, y + 3, 4, sky, 0.24f * (1 - dry));
        }
    }
}
