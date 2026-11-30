using System.Text.Json;
using Godot;
using Hanul.Sim.Content;

namespace Hanul.Client;

/// <summary>
/// The 32 px item icons: the painted atlas (client/assets/icons/items.png + items.json), then the art-book sheet
/// (hf.png + hf.json, cut by tools/higgsfield/sheet.py --atlas relics) and, for the items both lack, the generated one
/// (forged.png + forged.json from tools/iconpaint), keyed by the item's file name, plus a few goods
/// (gold_coins, silver_ingot, grain_sack). Missing art gives null so cards fall back.
/// </summary>
public static class ItemIcons
{
    // The painted atlases first; the generated one (tools/iconpaint) fills in the items they lack.
    private static readonly string[] Atlases = { "res://assets/icons/items", "res://assets/icons/hf", "res://assets/icons/forged" };

    private static readonly Dictionary<string, ImageTexture?> Cache = new();
    private static Dictionary<string, (Image Sheet, Rect2I Rect)>? _pieces;

    /// <summary>The icon for an item definition, or null.</summary>
    public static ImageTexture? For(ContentId item) => Named(item.Name);

    /// <summary>The icon for a piece name in the atlases ("iron_sword", "gold_coins"), or null.</summary>
    public static ImageTexture? Named(string name)
    {
        if (Cache.TryGetValue(name, out ImageTexture? cached))
        {
            return cached;
        }

        ImageTexture? texture = null;
        if (Load().TryGetValue(name, out (Image Sheet, Rect2I Rect) piece))
        {
            texture = ImageTexture.CreateFromImage(piece.Sheet.GetRegion(piece.Rect));
        }

        Cache[name] = texture;
        return texture;
    }

    private static Dictionary<string, (Image Sheet, Rect2I Rect)> Load()
    {
        if (_pieces is not null)
        {
            return _pieces;
        }

        _pieces = new Dictionary<string, (Image, Rect2I)>(StringComparer.Ordinal);
        foreach (string atlas in Atlases)
        {
            string sheetPath = atlas + ".png";
            string indexPath = atlas + ".json";
            if (!Godot.FileAccess.FileExists(sheetPath) || !Godot.FileAccess.FileExists(indexPath))
            {
                continue;
            }

            var image = new Image();
            if (image.LoadPngFromBuffer(Godot.FileAccess.GetFileAsBytes(sheetPath)) != Error.Ok)
            {
                continue;
            }

            using JsonDocument index = JsonDocument.Parse(Godot.FileAccess.GetFileAsString(indexPath));
            foreach (JsonProperty piece in index.RootElement.GetProperty("pieces").EnumerateObject())
            {
                JsonElement p = piece.Value;
                _pieces.TryAdd(piece.Name, (image, new Rect2I(p.GetProperty("x").GetInt32(), p.GetProperty("y").GetInt32(), p.GetProperty("w").GetInt32(), p.GetProperty("h").GetInt32())));
            }
        }

        return _pieces;
    }
}
