using Godot;

namespace Hanul.Client.Campaign;

public partial class FieldView
{
    private ArrayMesh? _flatFordWater;
    private ImageTexture? _flatFordDeck;
    private ImageTexture? _flatFordRail;
    private Action? _drawFordRail;
    private static readonly Vector2 FordArtInset = new(3f, 15f);

    private void DrawFlatFordFlag(Vector2 feet)
    {
        Vector2 head = feet.Round() + new Vector2(-6, -24);
        void Box(int x, int y, int w, int h, Color tint) =>
            DrawRect(new Rect2(head.X + x, head.Y + y, w, h), tint);
        Color ink = new(0.25f, 0.15f, 0.15f), wood = new(0.73f, 0.49f, 0.24f);
        Color red = new(0.91f, 0.24f, 0.11f), gold = new(1f, 0.78f, 0.23f);
        Box(-2, -5, 2, 29, ink);
        Box(-1, -5, 1, 28, wood);
        Box(-2, -5, 3, 1, gold);
        Box(-3, 21, 4, 3, ink);
        Box(-3, 21, 3, 1, wood);

        // The mouth stays tied to the pole. Only the forked tail moves.
        int flick = GameOptions.LowGraphics || Ui.UiFx.Still || _run?.Time.Running != true
            ? 0 : Mathf.RoundToInt(Mathf.Sin(_time * 2.4f));
        Box(14, -2 + flick, 3, 4, ink);
        Box(16, -3 + flick, 3, 3, ink);
        Box(16, 1 + flick, 3, 2, ink);
        Box(15, -2 + flick, 4, 1, red);
        Box(15, 1 + flick, 4, 1, gold);
        Box(18, -4 + flick, 2, 2, red);
        Box(18, 2 + flick, 2, 2, red);
        Box(0, -3, 13, 6, ink);
        Box(2, -4, 8, 8, ink);
        Box(11, -2, 5, 4, ink);
        Box(0, -2, 12, 4, red);
        Box(2, -3, 8, 6, red);
        Box(11, -1, 5, 2, red);
        Box(2, 1, 8, 2, gold);
        Box(9, 1, 3, 1, gold);
        Box(6, -3, 3, 1, gold);
        Box(7, -1, 1, 1, gold);
        Box(10, 0, 1, 1, gold);
        Box(0, -2, 1, 4, gold);
        Box(2, -2, 3, 3, Colors.White);
        Box(3, -1, 1, 1, Colors.Black);
    }

    private void DrawFlatFordWater(Vector2 offset)
    {
        if (_ford is { } ford && InView(ford.Deck.GetCenter(), WayHeight))
        {
            DrawRiverStrip(offset, ref _flatFordWater, ford);
        }
    }

    private void DrawFlatFordBridge(Vector2 offset)
    {
        if (_ford is not { } ford || !InView(ford.Deck.GetCenter(), 76f)) return;
        _flatFordDeck ??= BakeFlatFord(ford.Deck, front: false);
        DrawTexture(_flatFordDeck, (ford.Deck.Position + offset).Round() - FordArtInset);
    }

    // A walker on the deck passes behind the near rail, a fisher on the bank in front.
    private void OrderFlatFordRail(List<(float Y, Action Draw)> order)
    {
        if (!SpatialActive && _ford is { } ford && InView(ford.Deck.GetCenter(), 76f))
        {
            order.Add((ford.Deck.End.Y, _drawFordRail ??= DrawFlatFordRail));
        }
    }

    private void DrawFlatFordRail()
    {
        Rect2 deck = _ford!.Deck;
        _flatFordRail ??= BakeFlatFord(deck, front: true);
        DrawTexture(_flatFordRail, (deck.Position - _camera).Round() - FordArtInset);
    }

    private void DrawFlatFordLight(Vector2 offset)
    {
        if (SpatialActive || _ford is not { } ford || !InView(ford.Deck.GetCenter(), 76f) || !Daylight.IsNight(FieldHour)) return;
        var glow = new Color("#ffb76d", 0.65f);
        DrawFieldGlow(ford.Deck.Position + offset + new Vector2(2f, -9f), 16f, glow);
        DrawFieldGlow(ford.Deck.End + offset + new Vector2(-2f, -9f), 16f, glow);
    }

    // Match AddFieldBridge's two diagonal lanterns, five rail bays and recessed piers.
    // Both layers share the footprint of the walkable deck and are painted only once.
    private static ImageTexture BakeFlatFord(Rect2 deck, bool front)
    {
        int width = Mathf.RoundToInt(deck.Size.X);
        int height = Mathf.RoundToInt(deck.Size.Y);
        using var canvas = Image.CreateEmpty(width + 6, height + 28, false, Image.Format.Rgba8);
        void Box(int x, int y, int w, int h, Color color) => canvas.FillRect(
            new Rect2I(x + (int)FordArtInset.X, y + (int)FordArtInset.Y, w, h), color);
        Color stone = new("#928a77"), seam = new("#726c5d"), plinth = new("#625946");
        Color timber = new("#6f5238"), edge = new("#ad8254"), ink = new("#483c33");
        if (!front)
        {
            Box(2, height, width - 4, 7, new Color("#173538", 0.45f));
            for (int side = 0; side < 2; side++)
            {
                int pier = side == 0 ? 13 : width - 13;
                Box(pier - 5, height, 10, 10, plinth);
                Box(pier - 4, height + 5, 7, 4, seam);
                Box(pier - 6, height + 3, 12, 2, stone);
                Box(pier - 6, height + 10, 9, 1, RiverGlance);
            }
            Box(0, 0, width, height + 3, plinth);
            Box(0, 0, width, height, seam);
            for (int row = 0; row < height; row += 8)
            {
                for (int x = -((row / 8 % 2) * 7); x < width; x += 15)
                {
                    int left = Math.Max(0, x);
                    int span = Math.Min(x + 14, width) - left;
                    if (span <= 0) continue;
                    float light = (TownGround.Hash(left, row, 47UL) % 9) * 0.012f;
                    Color slab = stone.Lightened(light + (row == 0 ? 0f : 0.04f));
                    Box(left, row, span, Math.Min(7, height - row), slab);
                    Box(left, row, span, 1, slab.Lightened(0.14f));
                    if (span > 6) Box(left + 3, row + 4, 2, 1, stone);
                }
            }
        }

        int y = front ? height : 0;
        Box(0, y - 1, width, 2, timber);
        Box(0, y - 5, width, 2, ink);
        Box(0, y - 5, width, 1, edge);
        for (int i = 0; i <= 5; i++)
        {
            int x = Mathf.RoundToInt(width * (i / 5f));
            Box(x - 1, y - 7, 3, 8, ink);
            Box(x - 1, y - 6, 2, 6, timber);
            Box(x - 1, y - 7, 3, 1, edge);
        }
        int lamp = front ? width - 2 : 2;
        Box(lamp - 1, y - 8, 2, 8, ink);
        Box(lamp - 3, y - 12, 7, 6, ink);
        Box(lamp - 2, y - 11, 5, 4, new Color("#ffb76d"));
        Box(lamp - 1, y - 11, 2, 3, new Color("#ffe5a8"));
        Box(lamp - 4, y - 13, 9, 1, plinth);
        Box(lamp - 2, y - 14, 5, 1, stone);
        return ImageTexture.CreateFromImage(canvas);
    }
}
