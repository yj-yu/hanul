using Godot;

namespace Hanul.Client.Campaign;

public partial class FieldView
{
    // Mirror the peg positions and short dried tails even without a 3D viewport.
    private void DrawFlatFishRack(Vector2 screenFeet, int raw, int dry, int total)
    {
        Vector2 feet = screenFeet.Round();
        void Box(int x, int y, int w, int h, Color tint) =>
            DrawRect(new Rect2(feet.X + x, feet.Y + y, w, h), tint);
        Color ink = new(0.19f, 0.13f, 0.16f), cane = new(0.78f, 0.59f, 0.29f);
        Color twine = new(1f, 0.88f, 0.63f), gold = new(1f, 0.76f, 0.31f);

        DrawEllipse(feet + Vector2.Down, new Vector2(17f, 3f), Shadow);
        DrawFlatFordFlag(feet + Vector2.Left * 6f);
        Box(12, -22, 3, 23, ink);
        Box(13, -22, 1, 22, cane);
        Box(11, -27, 5, 6, ink);
        Box(10, -27, 7, 1, ink);
        Box(12, -26, 3, 4, gold);
        Box(12, -26, 1, 4, twine);
        Box(12, -29, 3, 2, gold);
        Box(11, -2, 5, 4, ink);
        Box(11, -2, 5, 2, new Color(0.64f, 0.61f, 0.54f));
        Box(-16, -20, 33, 3, ink);
        Box(-16, -20, 33, 2, cane);
        Box(-14, -21, 2, 4, twine);
        Box(12, -21, 2, 4, twine);

        int spacing = total <= 4 ? 6 : total == 5 ? 5 : 4;
        for (int i = 0; i < raw + dry; i++)
        {
            bool fresh = i < raw;
            Color back = fresh ? new(0.17f, 0.47f, 0.55f) : new(0.52f, 0.22f, 0.11f);
            Color belly = fresh ? new(0.65f, 0.9f, 0.88f) : new(0.9f, 0.52f, 0.19f);
            int x = (total - 1) * spacing / 2 - i * spacing;
            int y = -16 + (i & 1);
            int length = fresh ? 8 : 6;
            Box(x, -20, 1, 5, twine);
            Box(x - 1, y, 3, length, back);
            Box(x - 1, y, 2, length - 1, belly);
            Box(x, y + 1, 1, 1, ink);
            Box(x - 1, y + 3, 2, 1, fresh ? Colors.White : twine);
            if (fresh) Box(x - 1, y + 4, 1, 2, Colors.White);
            Box(x, y + length, 1, 1, back);
            Box(x - 1, y + length + 1, 1, 2, back);
            Box(x + 1, y + length + 1, 1, 2, back);
        }

        Box(-13, -3, 10, 4, ink);
        Box(-12, 1, 8, 2, cane);
        Box(-12, -3, 8, 1, twine);
        Box(-13, -1, 10, 1, gold);
        Box(-11, 1, 6, 1, gold);
    }
}
