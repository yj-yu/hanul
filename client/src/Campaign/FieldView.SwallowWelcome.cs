using Godot;
using Hanul.Client.Ui;
using Hanul.Sim.Campaign;

namespace Hanul.Client.Campaign;

public partial class FieldView
{
    private const float ReturnSeconds = 1.4f;

    private static Vector2 ReturnPerch(bool tower) => tower ? new(330, 65) : new(344, 116);
    private static Color ReplyTint(bool tower) => new(tower ? "#ffc755" : "#4dffdf");

    private void DrawDestinationCradle() =>
        DrawEmberCradle(BridgeFoot(425, false), .72f * BridgeScale(425, false), false);

    private void DrawSwallowWelcome(CampaignRun run, SwallowScene b, SwallowFlight visit, bool guest,
        bool host, bool little, bool still)
    {
        bool tower = visit.Tower;
        // A missed visit or an empty house must not stage a reunion. An adult
        // still in town can stand at the door without their absent companion.
        bool together = guest && host && (tower || little);
        float age = b.MetAt < 0 || still || !together ? 5 : _time - b.MetAt;
        float open = together ? Mathf.SmoothStep(0, .45f, age) : 0;
        float meet = Mathf.SmoothStep(.24f, 1.62f, age);
        float home = Mathf.SmoothStep(2, 3.54f, age);
        if (open > 0) DrawWelcomingDoor(tower, open);
        int riderX = Mathf.RoundToInt(326 + 16 * meet + (tower ? 43 : 32) * home);
        int hostX = Mathf.RoundToInt(404 - 34 * meet + (tower ? 46 : 31) * home);
        if (host && age >= .24f)
            DrawSwallowGuest(run, visit.Receiver, hostX, tower,
                (meet < 1 || home is > 0 and < 1), left: home == 0 || home == 1);
        if (guest)
            DrawSwallowGuest(run, visit.Rider, riderX, tower,
                (meet is > 0 and < 1 || home is > 0 and < 1));
        if (little) DrawDestinationCradle();

        // The two sleeve knots meet briefly before the pair turn for home.
        if (age is > 1.36f and < 2.22f)
        {
            float u = (age - 1.36f) / .86f;
            var hands = BridgeFoot(356, tower) + new Vector2(0, -14 * BridgeScale(356, tower));
            var tint = ReplyTint(tower);
            DrawFieldGlow(hands, 14, new Color(tint, .6f * Mathf.Sin(u * Mathf.Pi)));
            for (int i = -1; i <= 1; i++)
            {
                var point = hands + new Vector2(i * (1 + u * 8), -u * (i == 0 ? 15 : 9));
                DrawRect(new Rect2(point.Round(), new Vector2(2, 2)), new Color(tint, 1 - u));
            }
        }
    }

    private void DrawWelcomingDoor(bool tower, float open)
    {
        // The bridge is now at rest. Slide the old window panels aside to
        // reveal a lit room, and let the light spill across the projected sill.
        var floor = BridgeFoot(WindowX, tower);
        int high = tower ? 25 : 20;
        int wide = Mathf.RoundToInt(10 * open);
        Color trim = new("#8e4535"), timber = new("#341e2d"), fire = new("#ffe49b");
        Color tint = ReplyTint(tower);
        void Bar(int x, int y, int w, int h, Color colour) =>
            DrawRect(new Rect2(floor.X + x, floor.Y + y, w, h), colour);
        Bar(-11, -high, 23, high, timber);
        Bar(-wide, 2 - high, 2 * wide + 1, high - 2, new Color("#562632"));
        Bar(-wide, 9 - high, 2 * wide + 1, high - 9, new Color("#c8683e"));
        Bar(-wide, -4, 2 * wide + 1, 3, fire);
        for (int side = -1; side <= 1; side += 2)
        {
            int x = side * (wide + 5);
            Bar(x - 5, -high, 11, high, timber);
            Bar(x - 4, 1 - high, 9, high - 3, trim);
            for (int pane = 0; pane < 2; pane++)
                Bar(x - 3 + 4 * pane, 3 - high, 3, high - 10, tint);
            Bar(x - 4, 8 - high, 9, 1, timber);
            Bar(x - 3, -4, 7, 1, fire);
        }
        Bar(-12, -high, 25, 2, timber);
        Bar(-12, -1, 25, 1, fire);
        DrawFieldLight(floor, new Vector2(46, 9), new Color(tint, .48f * open));
    }

    private void DrawSwallowReturn(SwallowScene b, SwallowFlight visit, bool still)
    {
        // A reply can be carried home once in the live scene. Loaded visits
        // already have the folded bird hanging from the lamp.
        if (b.MetAt < 0 || still)
        {
            DrawReplyKnot(BridgeFoot(89, visit.Tower), 1.17f * BridgeScale(89, visit.Tower), visit.Tower);
            return;
        }
        float u = b.ReturningAt < 0 ? 0 : Mathf.Clamp((_time - b.ReturningAt) / ReturnSeconds, 0, 1);
        var start = ReturnPerch(visit.Tower);
        var end = BridgeFoot(89, visit.Tower) + new Vector2(17, -27);
        Vector2 Flight(float t) => start.Lerp(end, t) + Vector2.Up * ((visit.Tower ? 22 : 45) * Mathf.Sin(t * Mathf.Pi));
        var colour = ReplyTint(visit.Tower);
        var bird = Flight(u);
        if (u > 0)
        {
            for (int i = 1; i <= 12 && u >= .013f * i; i++)
            {
                float behind = u - .013f * i;
                Vector2 at = Flight(behind) + new Vector2(5, Mathf.Sin(i + u * 14) * 2);
                DrawRect(new Rect2(at.Round(), new Vector2(3, 2)), new Color(colour, 1 - i / 13f));
            }
        }
        DrawFieldGlow(bird, 18, new Color(colour, .58f));
        DrawPaperSwallow(bird, .55f * Mathf.Cos(u * Mathf.Pi), false, homeward: true);
    }

    // Tie a paper mobile in the colour of the actual destination to the lamp.
    // Both street and courtyard use the saved arrival, never a second receipt.
    private Rect2 DrawReplyKnot(Vector2 feet, float scale, bool tower)
    {
        var lamp = feet + new Vector2(20, -24) * scale;
        float swing = GameOptions.LowGraphics || UiFx.Still ? 0 : Mathf.Sin(2 * _time) * 1.6f;
        var knot = (lamp + new Vector2(-9 + swing, -10) * scale).Round();
        float pixel = Mathf.Max(1, scale);
        var ink = new Color("#1e1932");
        var dye = ReplyTint(tower);
        DrawLine(lamp.Round(), knot, ink, 2);
        DrawLine(lamp.Round(), knot, dye);
        DrawFieldGlow(knot, 11 * scale, new Color(dye, .42f));
        var size = (new Vector2(20, 17) * pixel).Round();
        var corner = (knot - size / 2).Round();
        DrawTextureRectRegion(_swallowFolds ??= PaintSwallowFolds(),
            new Rect2(corner, new Vector2(-size.X, size.Y)), new Rect2(32, 56, 32, 28));
        var thread = (knot + new Vector2(1, 2) * pixel).Round();
        DrawRect(new Rect2(thread - Vector2.One, new Vector2(4, 7) * pixel), ink);
        DrawRect(new Rect2(thread, new Vector2(2, 6) * pixel), dye);
        DrawRect(new Rect2(thread + new Vector2(-1, 5) * pixel, new Vector2(4, 2) * pixel), dye);
        return new Rect2(corner, size).Grow(4);
    }
}
