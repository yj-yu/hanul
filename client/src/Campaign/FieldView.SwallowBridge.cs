using Godot;
using Hanul.Sim.Campaign;

namespace Hanul.Client.Campaign;

public partial class FieldView
{
    private ImageTexture? _towerBridge, _riverBridge;
    private static int BridgeDeck(int x, bool tower)
    {
        float u = Mathf.Clamp((x - 138f) / 223f, 0, 1);
        return 160 + Mathf.RoundToInt((tower ? -61 : 8) * u - (tower ? 5 : 17) * Mathf.Sin(u * Mathf.Pi));
    }

    private readonly SwallowSpan _upperSpan = new(true), _lowerSpan = new(false);
    private readonly Vector2[] _waterContacts = new Vector2[8];

    private SwallowSpan Span(bool tower) => tower ? _upperSpan : _lowerSpan;

    private Vector2 BridgeFoot(int x, bool tower) =>
        _storyStage?.At(Span(tower).Point(x)) ?? new Vector2(x, BridgeDeck(x, tower));

    private float BridgeScale(int x, bool tower) => _storyStage is { } stage
        ? Mathf.Round(stage.Scale(Span(tower).Point(x)) * 36) / 40 : 1;

    private void DrawHearthBridge(bool tower, bool still, float progress, int lift)
    {
        if (_spatialSupported)
        {
            var stage = _storyStage ??= new StoryStage(this);
            var span = Span(tower);
            // A shallow orbit while crossing. The view at rest lines up with
            // both windows. Reduced motion still uses the same perspective mesh.
            int angle = still ? 0 : Mathf.RoundToInt(58 * Mathf.Sin(progress * Mathf.Pi));
            var texture = stage.Render(span.Mesh, angle, lift);
            for (int i = 0; i < _waterContacts.Length; i++)
                _waterContacts[i] = stage.At(span.Waterline(SwallowSpan.FirstPier + (i % 4) * SwallowSpan.Bay, i < 4 ? 10 : -10));
            if (lift == 0) DrawSwallowRipples(_waterContacts, still, tower);
            DrawTexture(texture, Vector2.Zero);
            for (int x = SwallowSpan.FirstLight; x < 354; x += SwallowSpan.LampGap)
            {
                Vector2 lamp = stage.At(span.Lantern(x));
                DrawFieldGlow(lamp, 17 * BridgeScale(x, tower), new Color("#ffb63879"));
                DrawFieldLight(BridgeFoot(x, tower), new Vector2(24, 6), new Color("#ffd7776a"));
            }
            return;
        }
        // Explicit flat exploration and headless captures retain the original art.
        var bridge = tower ? _towerBridge ??= PaintBridge(true) : _riverBridge ??= PaintBridge(false);
        DrawTexture(bridge, Vector2.Zero);
        for (int x = 131; x <= 350; x += 108)
            DrawFieldGlow(new Vector2(x, BridgeDeck(x, tower) - 14), 14, new Color("#ffbd584c"));
    }

    // The near handrail passes in front of walking sprites. Its ends, caps and
    // shadows are projected from the same cross-sections as the far handrail.
    private void DrawBridgeRail(bool tower)
    {
        if (_storyStage is not { } stage) return;
        var span = Span(tower);
        Color ink = new("#371e2b"), red = new("#91352f"), gold = new("#ffd27e");
        Vector2 At(int x, int h) => stage.At(span.Point(x, 16, h));
        for (int x = 114; x <= 354; x += 12)
        {
            bool high = (x - 114) % 48 == 0;
            Vector2 top = At(x, high ? 15 : 10);
            DrawLine(At(x, 0), top, ink, high ? 4 : 2);
            if (high)
            {
                DrawLine(At(x, 1), top, red, 2);
                DrawRect(new Rect2(top - new Vector2(3, 1), new Vector2(6, 3)), ink);
                DrawRect(new Rect2(top - new Vector2(2, 2), new Vector2(4, 2)), gold);
            }
            if (x == 354) break;
            DrawLine(At(x, 9), At(x + 12, 9), ink, 3);
            DrawLine(At(x, 10), At(x + 12, 10), red, 2);
            DrawLine(At(x, 11), At(x + 12, 11), gold);
        }
    }

    private static ImageTexture PaintBridge(bool tower)
    {
        using var canvas = Image.CreateEmpty(Width, Height, false, Image.Format.Rgba8);
        void Box(int x, int y, int w, int h, Color c) => canvas.FillRect(new Rect2I(x, y, w, h), c);
        Color dark = new("#16182a"), clay = new("#99493d"), wood = new("#5c3132");
        Color sand = new("#e2a567"), shine = new("#ffda96"), shade = new("#243045");
        for (int x = 88; x < 365; x += 54)
        {
            int y = BridgeDeck(x, tower);
            Box(x - 3, y + 5, 9, 204 - y, dark);
            Box(x - 1, y + 8, 3, 185 - y, wood);
            Box(x, y + 12, 1, 165 - y + 18, clay);
            for (int i = 0; i < 15; i++)
            {
                int l = y + 8 + i;
                Box(x - 17 + i, l, 5, 1, dark);
                Box(x + 14 - i, l, 5, 1, dark);
            }
            Box(x - 7, 190, 16, 9, shade);
            Box(x - 9, 198, 20, 3, dark);
        }
        for (int x = 0; x <= 368; x++)
        {
            int y = BridgeDeck(x, tower);
            Box(x, y - 10, 1, 2, wood);
            Box(x, y - 11, 1, 1, sand);
            if (x % 9 < 2) Box(x, y - 11, 1, 10, dark);
            Box(x, y - 4, 1, 12, dark);
            Box(x, y - 3, 1, 7, x % 6 == 0 ? wood : clay);
            Box(x, y - 2, 1, 3, x % 6 == 0 ? clay : sand);
            Box(x, y + 3, 1, 1, shine);
            Box(x, y + 5, 1, 1, wood);
            if (x % 9 < 3) Box(x, y + 6, 1, 3, clay);
        }
        for (int x = 131; x <= 350; x += 108)
        {
            int y = BridgeDeck(x, tower);
            Box(x - 2, y - 20, 5, 17, wood);
            Box(x - 4, y - 19, 9, 9, dark);
            Box(x - 2, y - 17, 5, 6, shine);
            Box(x, y - 17, 1, 6, sand);
            Box(x - 5, y - 20, 11, 2, shade);
            Box(x - 3, y - 21, 7, 1, sand);
        }
        return ImageTexture.CreateFromImage(canvas);
    }

    private void DrawSwallowGuest(CampaignRun run, int id, int x, bool tower, bool walk = false, bool left = false)
    {
        var person = run.World.CharacterById(id)!;
        var (sheet, src) = FieldPersonArt(run.World, person.Culture, person, x, walk, false);
        if (sheet == null) return;
        var feet = BridgeFoot(x, tower);
        float scale = BridgeScale(x, tower);
        WorldContactShadow.Draw(this, feet, scale);
        Vector2 corner = (feet - new Vector2(20, 37) * scale).Round();
        DrawTextureRectRegion(sheet, new Rect2(corner, new Vector2(left ? -40 : 40, 40) * scale), src, new Color("#fff2dc"));
        var carer = run.World.SwallowSentBy(run.HeroId)?.Offer.Carer ?? _archive?.Door?.Hearth?.Bird?.Family.Carer;
        if (id == carer) DrawJadeSash(feet, scale);
    }

    private void DrawJadeSash(Vector2 feet, float scale)
    {
        void Thread(int x, int y, int w, int h, string color) =>
            DrawRect(new Rect2((feet + new Vector2(x, y) * scale).Round(), (new Vector2(w, h) * scale).Ceil()), new Color(color));
        Thread(-6, -18, 10, 3, "#124247");
        Thread(-5, -18, 8, 2, "#33bba8");
        Thread(-5, -18, 4, 1, "#b5ffeb");
        Thread(-7, -17, 3, 6, "#125265");
        Thread(-7, -17, 2, 5, "#41e0c1");
        Thread(-9, -13, 3, 3, "#0d7b80");
        Thread(-9, -13, 2, 1, "#9de7dd");
    }
}
