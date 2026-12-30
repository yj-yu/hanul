using System.Text.Json;
using System.Text.Json.Serialization;
using Godot;
using Hanul.Sim.Campaign;

namespace Hanul.Client.Campaign;

/// <summary>One picture of a culture's town: the sheet it sits on, where its feet and door are, its lit windows and chimneys.</summary>
public sealed class TownSprite
{
    public TownSprite(Texture2D sheet, Rect2 source, int feet, int door, IReadOnlyList<Vector3> lights, IReadOnlyList<Vector2> smoke, bool mirrored)
    {
        Sheet = sheet;
        Source = source;
        Feet = feet;
        Door = door;
        Lights = lights;
        Smoke = smoke;
        Mirrored = mirrored;
    }

    public Texture2D Sheet { get; }

    public Rect2 Source { get; }

    /// <summary>The row of the picture the structure stands on, counted from its top.</summary>
    public int Feet { get; }

    /// <summary>The door's x within the picture, or -1.</summary>
    public int Door { get; }

    /// <summary>Lit windows and lanterns: x, y within the picture and a strength 1-5.</summary>
    public IReadOnlyList<Vector3> Lights { get; }

    /// <summary>Chimney tops where smoke rises.</summary>
    public IReadOnlyList<Vector2> Smoke { get; }

    /// <summary>Drawn flipped left to right (the west view is the east one mirrored).</summary>
    public bool Mirrored { get; }

    public float Width => Source.Size.X;

    public float Height => Source.Size.Y;
}

/// <summary>
/// A culture's town sheets: the painted sheet of tools/townpaint/culture.py (every structure in three views, the
/// wall, gates, paving and props) under the Higgsfield pieces of client/assets/town/hf, which win by name.
/// </summary>
public sealed partial class TownSheets
{
    private const string Root = "res://assets/town/";
    private static readonly Dictionary<string, TownSheets?> Cache = new(StringComparer.Ordinal);
    private static Dictionary<string, TownSprite>? _roomTextiles;
    private static Dictionary<string, TownSprite>? _fieldGates;
    private readonly Dictionary<string, TownSprite> _painted;
    private readonly Dictionary<string, TownSprite> _drawn;
    private readonly Dictionary<string, Image> _images = new(StringComparer.Ordinal);

    private TownSheets(string culture, Dictionary<string, TownSprite> painted, Dictionary<string, TownSprite> drawn, Image paintedImage,
        bool hasAuthoredInteriorFloor)
    {
        Culture = culture;
        _painted = painted;
        _drawn = drawn;
        _images["painted"] = paintedImage;
        HasAuthoredInteriorFloor = hasAuthoredInteriorFloor;
    }

    public string Culture { get; }

    internal bool HasAuthoredInteriorFloor { get; }

    /// <summary>The painted sheet as an image, for composing the ground.</summary>
    public Image PaintedImage => _images["painted"];

    /// <summary>The sheets of a culture by its key (the last part of its id); null when they were never painted.</summary>
    public static TownSheets? For(string culture)
    {
        if (Cache.TryGetValue(culture, out TownSheets? known))
        {
            return known;
        }

        TownSheets? sheets = Load(culture);
        Cache[culture] = sheets;
        return sheets;
    }

    /// <summary>A painted piece by name (wall, tower, gate_h, street0, prop_lamp ...), or null.</summary>
    public TownSprite? Piece(string name) => _painted.GetValueOrDefault(name);

    /// <summary>The authored miniature gate used in the surrounding field for a culture.</summary>
    internal static TownSprite? FieldGate(string culture)
    {
        _fieldGates ??= ReadSheet(Root + "outdoors/field-gates", out _, guessLights: false) ??
            new Dictionary<string, TownSprite>(StringComparer.Ordinal);
        return _fieldGates.GetValueOrDefault(culture);
    }

    /// <summary>The picture of a structure turned the given way; <paramref name="variant"/> picks among trees.</summary>
    public TownSprite? Structure(string name, Facing facing, int variant = 0, bool drawnArt = true)
    {
        if (name == "tree")
        {
            var trees = new List<TownSprite>();
            for (int i = 0; i < 8 && _painted.TryGetValue($"tree:s{i}", out TownSprite? t); i++)
            {
                trees.Add(t);
            }

            if (drawnArt && _drawn.TryGetValue("tree:s", out TownSprite? hf))
            {
                trees.Add(hf);
            }

            return trees.Count > 0 ? trees[Math.Abs(variant) % trees.Count] : _painted.GetValueOrDefault("tree:s");
        }

        switch (facing)
        {
            case Facing.South:
                if (drawnArt && _drawn.TryGetValue(name + ":s", out TownSprite? drawn))
                {
                    return drawn;
                }

                return _painted.GetValueOrDefault(name + ":s");
            case Facing.North:
                return _painted.GetValueOrDefault(name + ":n") ?? _painted.GetValueOrDefault(name + ":s");
            case Facing.East:
                return _painted.GetValueOrDefault(name + ":e") ?? _painted.GetValueOrDefault(name + ":s");
            default:
                TownSprite? east = _painted.GetValueOrDefault(name + ":e");
                if (east is null)
                {
                    return _painted.GetValueOrDefault(name + ":s");
                }

                var lights = east.Lights.Select(l => new Vector3(east.Width - 1 - l.X, l.Y, l.Z)).ToList();
                var smoke = east.Smoke.Select(s => new Vector2(east.Width - 1 - s.X, s.Y)).ToList();
                return new TownSprite(east.Sheet, east.Source, east.Feet, east.Door < 0 ? -1 : (int)east.Width - 1 - east.Door, lights, smoke, mirrored: true);
        }
    }

    private static TownSheets? Load(string culture)
    {
        Dictionary<string, TownSprite>? painted = ReadSheet(Root + culture, out Image? paintedImage, guessLights: false);
        if (painted is null || paintedImage is null)
        {
            GD.PushError($"Town sheet for {culture} is missing: run tools/townpaint/culture.py.");
            return null;
        }

        // The culture's painted trees and props (tools/townpaint/decor.py) win over the generated ones by name.
        if (ReadSheet(Root + "decor/" + culture, out _, guessLights: false) is { } decor)
        {
            foreach (KeyValuePair<string, TownSprite> pair in decor)
            {
                painted[pair.Key] = pair.Value;
            }

            if (decor.ContainsKey("tree:s0"))
            {
                // Only the decor trees: the generated ones are drawn in another hand and would sit oddly beside them.
                foreach (string key in painted.Keys.Where(k => k.StartsWith("tree:s", StringComparison.Ordinal) && !decor.ContainsKey(k)).ToList())
                {
                    painted.Remove(key);
                }
            }
        }

        bool hasAuthoredInteriorFloor = false;
        if (ReadSheet(Root + "interiors/" + culture, out _, guessLights: false) is { } floors)
        {
            foreach ((string name, TownSprite tile) in floors)
            {
                if (name is "in_floor0" or "in_floor1")
                {
                    painted[name] = tile;
                    hasAuthoredInteriorFloor = true;
                }
            }
        }

        if (_roomTextiles is null)
        {
            _roomTextiles = ReadSheet(Root + "interiors/regional-room-textiles", out Image? textileImage, guessLights: false)
                ?? new Dictionary<string, TownSprite>();
            textileImage?.Dispose();
        }
        foreach (string piece in new[] { "ir_rug_long", "ir_rug_round" })
        {
            if (_roomTextiles.TryGetValue(culture + "_" + piece, out TownSprite? textile))
            {
                painted[piece] = textile;
            }
        }

        string? fixtureSheet = culture switch
        {
            "dueok_fireisles" => "volcanopeak-forge",
            "haein_tidecourt" => "haein-fish-counter",
            "karamsar" => "karamsar-spice-counter",
            "solbaram_greatwood" => "greatwood-herb-counter",
            "misttower" => "cloudtower-altar",
            "dolme_deephold" => "deepgate-anvil",
            "amanagi" => "amanagi-tea-counter",
            "hanmoe" => "hanmoe-training-rack",
            "eldmark" or "seorihol" => "eldmark-lantern-stand",
            _ => null,
        };
        if (fixtureSheet is not null)
        {
            ApplyInteriorOverlay(fixtureSheet);
        }

        if (culture == "haein_tidecourt")
        {
            ApplyInteriorOverlay("haein-tidal-shrine");
            ApplyInteriorOverlay("haein-harbour-chart");
            ApplyInteriorOverlay("haein_tidecourt-room-walls");
        }
        if (culture == "misttower")
        {
            ApplyInteriorOverlay("cloudtower-market-lamp");
        }

        void ApplyInteriorOverlay(string stem)
        {
            if (ReadSheet(Root + "interiors/" + stem, out _, guessLights: false) is not { } pieces)
            {
                return;
            }

            foreach ((string name, TownSprite sprite) in pieces)
            {
                painted[name] = sprite;
            }
        }

        Dictionary<string, TownSprite> drawn = ReadSheet(Root + "hf/" + culture, out _, guessLights: true) ?? new Dictionary<string, TownSprite>();
        return new TownSheets(culture, painted, drawn, paintedImage, hasAuthoredInteriorFloor);
    }

    private static Dictionary<string, TownSprite>? ReadSheet(string stem, out Image? image, bool guessLights)
    {
        image = null;
        string json = Godot.FileAccess.FileExists(stem + ".json") ? Godot.FileAccess.GetFileAsString(stem + ".json") : string.Empty;
        if (string.IsNullOrEmpty(json) || !Godot.FileAccess.FileExists(stem + ".png"))
        {
            return null;
        }

        Manifest? manifest;
        try
        {
            manifest = JsonSerializer.Deserialize(json, TownSheetsJson.Default.Manifest);
        }
        catch (JsonException error)
        {
            GD.PushError($"Bad town sheet {stem}: {error.Message}");
            return null;
        }

        var loaded = new Image();
        if (manifest is null || loaded.LoadPngFromBuffer(Godot.FileAccess.GetFileAsBytes(stem + ".png")) != Error.Ok)
        {
            return null;
        }

        if (loaded.GetFormat() != Image.Format.Rgba8)
        {
            loaded.Convert(Image.Format.Rgba8);
        }

        image = loaded;
        ImageTexture texture = ImageTexture.CreateFromImage(loaded);
        var pieces = new Dictionary<string, TownSprite>(StringComparer.Ordinal);
        foreach (KeyValuePair<string, PieceInfo> pair in manifest.Pieces)
        {
            PieceInfo p = pair.Value;
            var lights = new List<Vector3>();
            foreach (int[] l in p.Lights ?? new List<int[]>())
            {
                if (l.Length >= 3)
                {
                    lights.Add(new Vector3(l[0], l[1], l[2]));
                }
            }

            if (guessLights && lights.Count == 0 && p.Door is { } door)
            {
                // Pictures from outside carry no light marks: a lamp by the door and a glow in the windows above.
                lights.Add(new Vector3(door, p.Feet - 10, 2));
                if (p.W >= 48)
                {
                    lights.Add(new Vector3(p.W / 4, p.Feet - 18, 1));
                    lights.Add(new Vector3(p.W * 3 / 4, p.Feet - 18, 1));
                }
            }

            var smoke = new List<Vector2>();
            foreach (int[] s in p.Smoke ?? new List<int[]>())
            {
                if (s.Length >= 2)
                {
                    smoke.Add(new Vector2(s[0], s[1]));
                }
            }

            pieces[pair.Key] = new TownSprite(texture, new Rect2(p.X, p.Y, p.W, p.H), p.Feet, p.Door ?? -1, lights, smoke, mirrored: false);
        }

        return pieces;
    }

    [JsonSourceGenerationOptions(PropertyNameCaseInsensitive = true, GenerationMode = JsonSourceGenerationMode.Metadata)]
    [JsonSerializable(typeof(Manifest))]
    private sealed partial class TownSheetsJson : JsonSerializerContext { }

    private sealed class Manifest
    {
        [JsonPropertyName("pieces")]
        public Dictionary<string, PieceInfo> Pieces { get; set; } = new();
    }

    private sealed class PieceInfo
    {
        public int X { get; set; }

        public int Y { get; set; }

        public int W { get; set; }

        public int H { get; set; }

        public int Feet { get; set; }

        public int? Door { get; set; }

        public List<int[]>? Lights { get; set; }

        public List<int[]>? Smoke { get; set; }
    }
}
