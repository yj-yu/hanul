using Godot;
using Hanul.Client.Ui;
using Hanul.Sim.Campaign;

namespace Hanul.Client.Campaign;

// Draw at the projected hands, in the actor's own depth pass. The full purse
// has a round body and a knotted neck. A flat, open pouch hangs empty.
internal static class CompanyPurse
{
    private static readonly Color Ink = new("21172b"), Cord = new("f8df99"), Sand = new("da8741");
    private static readonly Color Light = new("fff4bd"), Blue = new("559baf"), Rust = new("d45a43");

    private static readonly Texture2D?[] Purses = new Texture2D?[3];

    internal static void Draw(CanvasItem canvas, Vector2 heroFeet, Vector2 otherFeet, CompanionPay pay, float elapsedSeconds)
    {
        Vector2 hand = Hand(heroFeet, otherFeet, pay, elapsedSeconds);
        canvas.DrawTextureRect(Texture(pay), new Rect2(hand.Round() - new Vector2(3, 4), new Vector2(7, 8)), false);
    }

    internal static Vector2 Hand(Vector2 heroFeet, Vector2 otherFeet, CompanionPay pay, float elapsedSeconds)
    {
        float side = otherFeet.X < heroFeet.X ? 1 : -1;
        Vector2 hand = otherFeet + new Vector2(side * 6, -5);
        float t = elapsedSeconds;
        bool live = !UiFx.Still && t >= 0 && t < 2f;
        if (live && pay.Paid && hand.DistanceSquaredTo(heroFeet) < 88 * 88)
        {
            Vector2 start = heroFeet + new Vector2(-side * 5, -8);
            float u = Mathf.Clamp((t - .15f) / 1.1f, 0, 1);
            hand = start.Lerp(hand, u) + Vector2.Up * (4 * u * (1 - u) * 16);
        }
        else if (live && !pay.Paid)
        {
            // Hold out the open pouch, then lower it to the belt.
            hand += new Vector2(2 * side, -3) * Mathf.Sin(Mathf.Pi * t * .5f);
        }

        return hand;
    }

    internal static Texture2D Texture(CompanionPay pay) => Pouch(pay.Paid, pay.Left);

    internal static Texture2D Pouch(bool full, bool left = false)
    {
        int index = full ? 0 : left ? 1 : 2;
        if (Purses[index] is { } cached) return cached;

        using var image = Image.CreateEmpty(9, 11, false, Image.Format.Rgba8);
        void Dot(int x, int y, int w, int h, Color c) =>
            image.FillRect(new Rect2I(4 + x, 5 + y, w, h), c);

        if (full)
        {
            Dot(-2, -5, 5, 9, Ink);
            Dot(-3, -1, 7, 4, Ink);
            Dot(-1, -4, 3, 2, Sand);
            Dot(-2, -3, 5, 1, Light);
            Dot(-2, 0, 5, 2, Sand);
            Dot(-1, -1, 3, 4, Sand);
            Dot(-1, -1, 2, 2, Light);
            Dot(1, 1, 1, 2, Rust);
        }
        else
        {
            Dot(-4, -4, 9, 5, Ink);
            Dot(-3, 0, 7, 3, Ink);
            Dot(-2, 2, 5, 2, Ink);
            Dot(-3, -3, 7, 1, Sand);
            Dot(-3, -2, 1, 2, Cord);
            Dot(3, -2, 1, 2, Cord);
            Dot(-2, 0, 5, 2, left ? Rust : Blue);
            Dot(-1, 2, 3, 1, left ? Rust : Blue);
            Dot(-2, -1, 5, 1, Cord);
            if (left)
            {
                Dot(2, 1, 3, 5, Ink);
                Dot(3, 1, 1, 4, Rust);
            }
        }
        return Purses[index] = ImageTexture.CreateFromImage(image);
    }
}
