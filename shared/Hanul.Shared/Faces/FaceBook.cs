using System.Text.Json;

namespace Hanul.Shared.Faces;

/// <summary>One painted face part: a text grid of colour roles placed on the 32-pixel canvas.</summary>
public sealed record FacePart(string Name, int X, int Y, string[] Rows);

/// <summary>
/// The face parts and culture styles painted by tools/facepaint (client/assets/faces/faces.json): parts by layer, the
/// named hair and eye colours, and for each culture its skin ramp and the pools a look gene's variant picks from.
/// </summary>
public sealed class FaceBook
{
    private readonly Dictionary<string, List<FacePart>> _parts = new();
    private readonly Dictionary<string, string> _hairColours = new();
    private readonly Dictionary<string, string> _eyeColours = new();
    private readonly Dictionary<string, JsonElement> _default = new();
    private readonly Dictionary<string, Dictionary<string, JsonElement>> _cultures = new();
    private readonly Dictionary<string, FaceStyle> _styles = new();

    private FaceBook()
    {
    }

    public int Size { get; private set; } = 32;

    /// <summary>Width of a grown person's half-body bust (bust_ layers), or 0 when the book has none.</summary>
    public int BustWidth { get; private set; }

    /// <summary>Height of a grown person's bust: head, shoulders and the body down to the waist.</summary>
    public int BustHeight { get; private set; }

    public static FaceBook Parse(string json)
    {
        var book = new FaceBook();
        using JsonDocument doc = JsonDocument.Parse(json);
        JsonElement root = doc.RootElement;
        book.Size = root.TryGetProperty("size", out JsonElement size) ? size.GetInt32() : 32;
        book.BustWidth = root.TryGetProperty("bustWidth", out JsonElement bustWidth) ? bustWidth.GetInt32() : 0;
        book.BustHeight = root.TryGetProperty("bustHeight", out JsonElement bustHeight) ? bustHeight.GetInt32() : book.BustWidth;
        foreach (JsonProperty layer in root.GetProperty("parts").EnumerateObject())
        {
            var list = new List<FacePart>();
            foreach (JsonElement part in layer.Value.EnumerateArray())
            {
                string[] rows = part.GetProperty("rows").EnumerateArray().Select(r => r.GetString() ?? string.Empty).ToArray();
                list.Add(new FacePart(part.GetProperty("name").GetString()!, part.GetProperty("x").GetInt32(), part.GetProperty("y").GetInt32(), rows));
            }

            book._parts[layer.Name] = list;
        }

        if (root.TryGetProperty("colours", out JsonElement colours))
        {
            Read(colours, "hair", book._hairColours);
            Read(colours, "eyes", book._eyeColours);
        }

        if (root.TryGetProperty("default", out JsonElement fallback))
        {
            foreach (JsonProperty p in fallback.EnumerateObject())
            {
                book._default[p.Name] = p.Value.Clone();
            }
        }

        if (root.TryGetProperty("cultures", out JsonElement cultures))
        {
            foreach (JsonProperty culture in cultures.EnumerateObject())
            {
                var map = new Dictionary<string, JsonElement>();
                foreach (JsonProperty p in culture.Value.EnumerateObject())
                {
                    map[p.Name] = p.Value.Clone();
                }

                book._cultures[culture.Name] = map;
            }
        }

        return book;

        static void Read(JsonElement colours, string name, Dictionary<string, string> into)
        {
            if (colours.TryGetProperty(name, out JsonElement table))
            {
                foreach (JsonProperty p in table.EnumerateObject())
                {
                    into[p.Name] = p.Value.GetString() ?? "#000000";
                }
            }
        }
    }

    /// <summary>Parts of a layer in the painted order (hair_back and hair_front share their names).</summary>
    public IReadOnlyList<FacePart> Layer(string layer) => _parts.TryGetValue(layer, out List<FacePart>? list) ? list : Array.Empty<FacePart>();

    public FacePart? Part(string layer, string name)
    {
        if (!_parts.TryGetValue(layer, out List<FacePart>? list))
        {
            return null;
        }

        for (int i = 0; i < list.Count; i++)
        {
            if (list[i].Name == name)
            {
                return list[i];
            }
        }

        return null;
    }

    public bool HasHairColour(string name) => _hairColours.ContainsKey(name);

    public bool HasEyeColour(string name) => _eyeColours.ContainsKey(name);

    public string HairColour(string name) => _hairColours.TryGetValue(name, out string? hex) ? hex : "#4A3428";

    public string EyeColour(string name) => _eyeColours.TryGetValue(name, out string? hex) ? hex : "#2B1E1A";

    /// <summary>The style of a culture id (core:culture/hanmoe): its own entries over the default ones.</summary>
    public FaceStyle Style(string culture)
    {
        if (_styles.TryGetValue(culture, out FaceStyle? cached))
        {
            return cached;
        }

        _cultures.TryGetValue(culture, out Dictionary<string, JsonElement>? own);
        JsonElement? Get(string key) => own is not null && own.TryGetValue(key, out JsonElement v) ? v : _default.TryGetValue(key, out JsonElement d) ? d : null;
        string[] List(string key) => Get(key) is { ValueKind: JsonValueKind.Array } a ? a.EnumerateArray().Select(e => e.GetString() ?? string.Empty).ToArray() : Array.Empty<string>();
        string Text(string key, string fallback) => Get(key) is { ValueKind: JsonValueKind.String } s ? s.GetString() ?? fallback : fallback;

        var style = new FaceStyle
        {
            Skins = List("skins"),
            HairColours = List("hairColours"),
            EyeColours = List("eyeColours"),
            Faces = List("faces"),
            Ears = Text("ears", "human"),
            Eyes = List("eyes"),
            Brows = List("brows"),
            Noses = List("noses"),
            Mouths = List("mouths"),
            HairMen = List("hairMen"),
            HairWomen = List("hairWomen"),
            Beards = List("beards"),
            Marks = List("marks"),
            Trinkets = List("trinkets"),
            Garb = Text("garb", "wrap"),
            Armour = Text("armour", "armour"),
            Plain = Text("plain", "rags"),
            Crown = Text("crown", "circlet"),
            QueenCrown = Text("queenCrown", Text("crown", "circlet")),
            Features = List("features"),
            Vein = Get("vein") is { ValueKind: JsonValueKind.String } vein ? vein.GetString() : null,
        };
        _styles[culture] = style;
        return style;
    }
}

/// <summary>What a culture's faces may look like: its skin ramp and, for each look gene, the pool its variants map into.</summary>
public sealed record FaceStyle
{
    public required string[] Skins { get; init; }

    public required string[] HairColours { get; init; }

    public required string[] EyeColours { get; init; }

    public required string[] Faces { get; init; }

    public required string Ears { get; init; }

    public required string[] Eyes { get; init; }

    public required string[] Brows { get; init; }

    public required string[] Noses { get; init; }

    public required string[] Mouths { get; init; }

    public required string[] HairMen { get; init; }

    public required string[] HairWomen { get; init; }

    public required string[] Beards { get; init; }

    public required string[] Marks { get; init; }

    public required string[] Trinkets { get; init; }

    public required string Garb { get; init; }

    public required string Armour { get; init; }

    public required string Plain { get; init; }

    public required string Crown { get; init; }

    public required string QueenCrown { get; init; }

    /// <summary>The people's own features: skin marks (stone, veins, scales, gills, frost) and head features (fox or jackal ears, horns).</summary>
    public required string[] Features { get; init; }

    /// <summary>Colour of the people's skin marks, or null to darken the skin.</summary>
    public string? Vein { get; init; }
}
