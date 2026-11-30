using System.Text.Json;
using Godot;
using Hanul.Sim.Content;

namespace Hanul.Client;

/// <summary>
/// The 32 px item icon atlas (client/assets/icons/items.png + items.json): one picture per item, keyed by the item's
/// file name, plus a few goods (gold_coins, silver_ingot, grain_sack). Missing art gives null so cards fall back.
/// </summary>
public static class ItemIcons
{
    private const string SheetPath = "res://assets/icons/items.png";
    private const string IndexPath = "res://assets/icons/items.json";

    private static readonly Dictionary<string, ImageTexture?> Cache = new();
    private static Image? _sheet;
    private static Dictionary<string, Rect2I>? _pieces;

    /// <summary>The icon for an item definition, or null.</summary>
    public static ImageTexture? For(ContentId item) => Named(item.Name);

    /// <summary>The icon for a piece name in the atlas ("iron_sword", "gold_coins"), or null.</summary>
    public static ImageTexture? Named(string name)
    {
        if (Cache.TryGetValue(name, out ImageTexture? cached))
        {
            return cached;
        }

        ImageTexture? texture = null;
        if (Load() && _pieces!.TryGetValue(name, out Rect2I rect))
        {
            texture = ImageTexture.CreateFromImage(_sheet!.GetRegion(rect));
        }

        Cache[name] = texture;
        return texture;
    }

    private static bool Load()
    {
        if (_pieces is not null)
        {
            return _sheet is not null;
        }

        _pieces = new Dictionary<string, Rect2I>(StringComparer.Ordinal);
        if (!Godot.FileAccess.FileExists(SheetPath) || !Godot.FileAccess.FileExists(IndexPath))
        {
            return false;
        }

        var image = new Image();
        if (image.LoadPngFromBuffer(Godot.FileAccess.GetFileAsBytes(SheetPath)) != Error.Ok)
        {
            return false;
        }

        using JsonDocument index = JsonDocument.Parse(Godot.FileAccess.GetFileAsString(IndexPath));
        foreach (JsonProperty piece in index.RootElement.GetProperty("pieces").EnumerateObject())
        {
            JsonElement p = piece.Value;
            _pieces[piece.Name] = new Rect2I(p.GetProperty("x").GetInt32(), p.GetProperty("y").GetInt32(), p.GetProperty("w").GetInt32(), p.GetProperty("h").GetInt32());
        }

        _sheet = image;
        return true;
    }
}
