using System.Text.Json;
using Godot;

namespace Hanul.Client.Campaign;

/// <summary>
/// The painted monsters of the art book (client/assets/art/monsters.png + .json, cut by tools/higgsfield/sheet.py
/// --atlas monsters), 64 px pieces standing on their feet and facing left, keyed by the monster's file name. Missing
/// art gives null so the map simply draws nothing.
/// </summary>
public static class MonsterArt
{
    private static Dictionary<string, AtlasTexture>? _pieces;

    /// <summary>The picture of a monster kind ("boar_tyrant"), or null.</summary>
    public static AtlasTexture? For(string name) => Load().TryGetValue(name, out AtlasTexture? piece) ? piece : null;

    private static Dictionary<string, AtlasTexture> Load()
    {
        if (_pieces is not null)
        {
            return _pieces;
        }

        _pieces = new Dictionary<string, AtlasTexture>(StringComparer.Ordinal);
        const string sheet = "res://assets/art/monsters.png";
        const string index = "res://assets/art/monsters.json";
        if (!Godot.FileAccess.FileExists(sheet) || !Godot.FileAccess.FileExists(index))
        {
            return _pieces;
        }

        var image = new Image();
        if (image.LoadPngFromBuffer(Godot.FileAccess.GetFileAsBytes(sheet)) != Error.Ok)
        {
            return _pieces;
        }

        var atlas = ImageTexture.CreateFromImage(image);
        using JsonDocument doc = JsonDocument.Parse(Godot.FileAccess.GetFileAsString(index));
        foreach (JsonProperty piece in doc.RootElement.GetProperty("pieces").EnumerateObject())
        {
            JsonElement p = piece.Value;
            _pieces[piece.Name] = new AtlasTexture
            {
                Atlas = atlas,
                Region = new Rect2(p.GetProperty("x").GetInt32(), p.GetProperty("y").GetInt32(), p.GetProperty("w").GetInt32(), p.GetProperty("h").GetInt32()),
            };
        }

        return _pieces;
    }
}
