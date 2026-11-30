using System.Text.Json;
using Godot;
using Hanul.Sim.Content;

namespace Hanul.Client;

/// <summary>
/// The 32 px item icons: the painted atlas (client/assets/icons/items.png + items.json) and, for the items it lacks,
/// the generated one (forged.png + forged.json from tools/iconpaint), keyed by the item's file name, plus a few goods
/// (gold_coins, silver_ingot, grain_sack). Between them sits the armoury (tools/artsheets: 63 painted weapons cut from a
/// packed Higgsfield sheet), whose "items" table dresses weapons the painted atlas lacks, then the art-book relics (hf.png, cut by
/// tools/higgsfield/sheet.py --atlas relics: trinkets, books, charts and treasures painted from their own names).
/// Missing art gives null so cards fall back.
/// </summary>
public static class ItemIcons
{
    // The painted atlas first; the generated one (tools/iconpaint) fills in the items it lacks.
    private static readonly string[] Atlases = { "res://assets/icons/items", "res://assets/icons/armoury", "res://assets/icons/hf", "res://assets/icons/forged" };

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
            var rects = new Dictionary<string, Rect2I>(StringComparer.Ordinal);
            foreach (JsonProperty piece in index.RootElement.GetProperty("pieces").EnumerateObject())
            {
                JsonElement p = piece.Value;
                rects[piece.Name] = new Rect2I(p.GetProperty("x").GetInt32(), p.GetProperty("y").GetInt32(), p.GetProperty("w").GetInt32(), p.GetProperty("h").GetInt32());
                _pieces.TryAdd(piece.Name, (image, rects[piece.Name]));
            }

            // An atlas may dress items under their own names with one of its pieces (the armoury does).
            if (index.RootElement.TryGetProperty("items", out JsonElement items))
            {
                foreach (JsonProperty item in items.EnumerateObject())
                {
                    if (item.Value.GetString() is { } piece && rects.TryGetValue(piece, out Rect2I rect))
                    {
                        _pieces.TryAdd(item.Name, (image, rect));
                    }
                }
            }
        }

        return _pieces;
    }
}
