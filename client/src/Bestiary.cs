using System.Text.Json;
using Godot;
using Hanul.Sim.Content;

namespace Hanul.Client;

/// <summary>
/// The painted 48 px creatures and sell-swords cut by tools/artsheets from the packed Higgsfield sheets:
/// client/assets/bestiary/monsters.png (beasts, spirits and the great monsters) and mercs.png (the peoples' and the
/// roads' hired swords), each with a json naming its pieces, which monster each settled beast wears and which figures
/// stand for each people. Missing art gives null so callers fall back.
/// </summary>
public sealed class Bestiary
{
    private static Bestiary? _shared;

    private readonly Dictionary<string, ImageTexture?> _cache = new(StringComparer.Ordinal);
    private readonly Dictionary<string, (Image Sheet, Rect2I Rect)> _pieces = new(StringComparer.Ordinal);
    private readonly Dictionary<string, string> _monsters = new(StringComparer.Ordinal);
    private readonly Dictionary<string, ContentId> _battleAppearances = new(StringComparer.Ordinal);
    private readonly Dictionary<string, string[]> _peoples = new(StringComparer.Ordinal);

    private Bestiary()
    {
        Read("res://assets/bestiary/monsters", "monster:");
        Read("res://assets/bestiary/mercs", "merc:");
    }

    /// <summary>The one loaded bestiary.</summary>
    public static Bestiary Shared => _shared ??= new Bestiary();

    /// <summary>A creature piece by its name in the sheet ("tiger", "wolf_grey"), or null.</summary>
    public ImageTexture? Creature(string name) => Piece("monster:" + name);

    /// <summary>Use the matching modern battle sprite when the beast and a battle unit share an appearance.</summary>
    public Texture2D? Monster(ContentId kind, UnitSprites? units = null, int look = 0)
    {
        if (units is not null && _battleAppearances.TryGetValue(kind.Name, out ContentId unit) &&
            units.DirectionalIdleUnit(unit, look) is { } pose)
        {
            return pose;
        }

        return _monsters.TryGetValue(kind.Name, out string? piece) ? Creature(piece) : Creature(kind.Name);
    }

    /// <summary>A sell-sword piece by its name in the sheet, or null.</summary>
    public ImageTexture? Merc(string name) => Piece("merc:" + name);

    /// <summary>One of a people's hired figures, picked by <paramref name="pick"/> (a band or row index), or null.</summary>
    public ImageTexture? MercOf(ContentId people, int pick)
    {
        if (!_peoples.TryGetValue(people.Name, out string[]? figures) || figures.Length == 0)
        {
            return null;
        }

        return Merc(figures[((pick % figures.Length) + figures.Length) % figures.Length]);
    }

    private ImageTexture? Piece(string key)
    {
        if (_cache.TryGetValue(key, out ImageTexture? known))
        {
            return known;
        }

        ImageTexture? texture = _pieces.TryGetValue(key, out (Image Sheet, Rect2I Rect) piece)
            ? ImageTexture.CreateFromImage(piece.Sheet.GetRegion(piece.Rect))
            : null;
        _cache[key] = texture;
        return texture;
    }

    private void Read(string atlas, string prefix)
    {
        string sheetPath = atlas + ".png";
        string indexPath = atlas + ".json";
        if (!Godot.FileAccess.FileExists(sheetPath) || !Godot.FileAccess.FileExists(indexPath))
        {
            return;
        }

        var image = new Image();
        if (image.LoadPngFromBuffer(Godot.FileAccess.GetFileAsBytes(sheetPath)) != Error.Ok)
        {
            return;
        }

        using JsonDocument index = JsonDocument.Parse(Godot.FileAccess.GetFileAsString(indexPath));
        JsonElement root = index.RootElement;
        foreach (JsonProperty piece in root.GetProperty("pieces").EnumerateObject())
        {
            JsonElement p = piece.Value;
            _pieces[prefix + piece.Name] = (image, new Rect2I(p.GetProperty("x").GetInt32(), p.GetProperty("y").GetInt32(), p.GetProperty("w").GetInt32(), p.GetProperty("h").GetInt32()));
        }

        if (root.TryGetProperty("monsters", out JsonElement monsters))
        {
            foreach (JsonProperty m in monsters.EnumerateObject())
            {
                _monsters[m.Name] = m.Value.GetString() ?? string.Empty;
            }
        }

        if (root.TryGetProperty("monster_units", out JsonElement battleAppearances))
        {
            foreach (JsonProperty pair in battleAppearances.EnumerateObject())
            {
                if (ContentId.TryParse(pair.Value.GetString(), out ContentId unit))
                {
                    _battleAppearances[pair.Name] = unit;
                }
            }
        }

        if (root.TryGetProperty("peoples", out JsonElement peoples))
        {
            foreach (JsonProperty p in peoples.EnumerateObject())
            {
                _peoples[p.Name] = p.Value.EnumerateArray().Select(e => e.GetString() ?? string.Empty).ToArray();
            }
        }
    }
}
