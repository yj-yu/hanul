using System.Text.Json;
using System.Text.Json.Serialization;
using Godot;

namespace Hanul.Client.Campaign;

/// <summary>One picture of the town sheet: where it is, where its feet are and where its door is.</summary>
public readonly record struct TownPiece(string Name, Rect2 Source, int Feet, int Door);

/// <summary>The town sheet painted by tools/townpaint/paint.py and its atlas.</summary>
public sealed partial class TownArt
{
    private const string Root = "res://assets/town/";
    private readonly Dictionary<string, TownPiece> _pieces;

    private TownArt(ImageTexture sheet, Dictionary<string, TownPiece> pieces)
    {
        Sheet = sheet;
        _pieces = pieces;
    }

    public ImageTexture Sheet { get; }

    public bool Has(string name) => _pieces.ContainsKey(name);

    public TownPiece Get(string name) => _pieces.TryGetValue(name, out TownPiece piece) ? piece : new TownPiece(name, new Rect2(0, 0, 0, 0), 0, -1);

    public static TownArt? Load()
    {
        string json = Godot.FileAccess.GetFileAsString(Root + "town.json");
        string png = Root + "town.png";
        if (string.IsNullOrEmpty(json) || !Godot.FileAccess.FileExists(png))
        {
            GD.PushError("Town art is missing: run tools/townpaint/paint.py.");
            return null;
        }

        Manifest? manifest;
        try
        {
            manifest = JsonSerializer.Deserialize(json, TownArtJson.Default.Manifest);
        }
        catch (JsonException error)
        {
            GD.PushError($"Bad town manifest: {error.Message}");
            return null;
        }

        var image = new Image();
        if (manifest is null || image.LoadPngFromBuffer(Godot.FileAccess.GetFileAsBytes(png)) != Error.Ok)
        {
            return null;
        }

        var pieces = new Dictionary<string, TownPiece>(StringComparer.Ordinal);
        foreach (KeyValuePair<string, PieceInfo> pair in manifest.Pieces)
        {
            PieceInfo p = pair.Value;
            pieces[pair.Key] = new TownPiece(pair.Key, new Rect2(p.X, p.Y, p.W, p.H), p.Feet, p.Door ?? -1);
        }

        return new TownArt(ImageTexture.CreateFromImage(image), pieces);
    }

    [JsonSourceGenerationOptions(PropertyNameCaseInsensitive = true, GenerationMode = JsonSourceGenerationMode.Metadata)]
    [JsonSerializable(typeof(Manifest))]
    private sealed partial class TownArtJson : JsonSerializerContext { }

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
    }
}
