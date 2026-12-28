using System.Runtime.CompilerServices;
using Godot;
using Hanul.Client.Ui;
using Hanul.Sim.Content;

namespace Hanul.Client.Campaign;

// The market guide keeps the departure town's outfit on both sides of the gate.
// A padded frame lets the shoulder load turn, sort and take clicks with the wearer.
internal static class MarketBearerArt
{
    private const int Width = 64, Height = 56;
    private static readonly ConditionalWeakTable<UnitSprites, Dictionary<(ContentId, bool), ImageTexture>> Sheets = new();

    internal static (ImageTexture? Sheet, Rect2 Frame) Pose(UnitSprites sprites, ContentId culture,
        bool rear, bool moving, float distance, bool unloaded = false)
    {
        int pose = moving && !UiFx.Still ? UnitSprites.WalkFrame(distance, directional: true) : 0;
        if (unloaded)
        {
            var bare = sprites.ForDirectionalFolk(culture, "merchant", rear);
            return bare == null ? default : (bare, sprites.CivilianFrameRect(pose, bare, culture, 0));
        }
        var cache = Sheets.GetOrCreateValue(sprites);
        if (!cache.TryGetValue((culture, rear), out var sheet))
        {
            var costume = sprites.ForDirectionalFolk(culture, "merchant", rear);
            if (costume == null) return default;
            using var source = costume.GetImage();
            if (source == null || source.IsEmpty()) return default;
            source.Convert(Image.Format.Rgba8);
            using var atlas = Image.CreateEmpty(Width * 9, Height, false, Image.Format.Rgba8);
            using var load = Pack();
            var pack = new Rect2I(Vector2I.Zero, load.GetSize());
            var frame = (Rect2I)sprites.CivilianFrameRect(0, costume, culture, 0);
            var inset = (new Vector2I(Width, Height) - frame.Size) / 2;
            // Outfits have different transparent margins. Anchor once to the
            // resting sleeve so walking never makes the pack slide sideways.
            using var sleeve = source.GetRegion(new Rect2I(0, frame.Position.Y + 14, frame.Size.X, 10));
            int x = Math.Max(6, inset.X + sleeve.GetUsedRect().Position.X + 6 - pack.Size.X);
            x += x % 2;
            for (int i = 0; i <= 8; i++)
            {
                var body = new Vector2I(i * Width, 0) + inset;
                // The sleeve hides the near upright from the front. From behind
                // the rack rests across the back, leaving the boots in view.
                var shoulder = new Vector2I(i * Width + x, 2);
                if (!rear) atlas.BlitRect(load, pack, shoulder);
                atlas.BlendRect(source, frame, body);
                if (rear) atlas.BlendRect(load, pack, shoulder);
                frame.Position += Vector2I.Right * frame.Size.X;
            }
            cache[(culture, rear)] = sheet = ImageTexture.CreateFromImage(atlas);
        }
        return (sheet, new Rect2(pose * Width, 0, Width, Height));
    }

    private static ImageTexture? _bundle;
    internal static ImageTexture Bundle
    {
        get
        {
            if (_bundle != null) return _bundle;
            using var image = Pack();
            return _bundle = ImageTexture.CreateFromImage(image);
        }
    }

    internal static Rect2 Destination(Vector2 feet)
    {
        const float scale = UnitSprites.PersonDisplayScale;
        Vector2 size = new Vector2(Width, Height) * scale;
        return new Rect2((feet + Vector2.Up * (17f * scale) - size * .5f).Round(), size);
    }

    // Keep the jade folds legible in blue night light without bleaching daylight.
    internal static Color Light(Color ambient) =>
        ambient.Lerp(new Color(1f, 1.08f, 1.04f), .78f * Mathf.Clamp((1f - ambient.G) * 2f, 0f, 1f));

    private static Image Pack()
    {
        // Split cloth knot, folded silk, saffron binding and a wicker pack frame.
        // Two atlas pixels per dot keep the ties intact at street scale.
        string[] rows =
        [
            "..kk........",
            ".khmk..kkk..",
            ".kmmtkkhmck.",
            "..kctmmtck..",
            "...kgggak...",
            "..khmtctck..",
            ".khmtctmcck.",
            ".kmttcttcbk.",
            "ktctcctcbcbk",
            "kcccbgacbbbk",
            "kggghaagggak",
            "kwagagwawwak",
            ".kwgawgawak.",
            ".kaagawagak.",
            "..kwwwwwwk..",
            "..kakkkakk..",
            "..kk...kk...",
        ];
        const string key = "kbctmhagw";
        Color[] shades =
        [
            new("#1a172a"), new("#174366"), new("#087e8b"), new("#05c3b3"), new("#66fbe1"),
            new("#f5ffe2"), new("#b96832"), new("#ffcc62"), new("#643731"),
        ];
        var image = Image.CreateEmpty(rows[0].Length * 2, rows.Length * 2, false, Image.Format.Rgba8);
        for (int y = 0; y < rows.Length; ++y)
        for (int x = 0; x < rows[y].Length; ++x)
            if (rows[y][x] != '.') image.FillRect(new Rect2I(x * 2, y * 2, 2, 2), shades[key.IndexOf(rows[y][x])]);
        return image;
    }
}
