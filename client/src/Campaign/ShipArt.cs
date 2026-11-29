using System.Text.Json;
using Godot;
using Hanul.Sim.Content;

namespace Hanul.Client.Campaign;

/// <summary>
/// The painted ships of tools/fxpaint/ships.py: a junk, a longship and a dhow, each a war hull that carries an army and a
/// small trader for the sea lanes, with the sail on its own pale layer so it can be dyed in a faction's colour.
/// </summary>
public sealed class ShipArt
{
    private readonly FxArt _art;
    private readonly Dictionary<string, string> _families = new(StringComparer.Ordinal);
    private readonly string _default = "junk";

    private ShipArt(FxArt art, JsonElement info)
    {
        _art = art;
        foreach (JsonProperty culture in info.GetProperty("cultures").EnumerateObject())
        {
            _families[culture.Name] = culture.Value.GetString() ?? _default;
        }

        _default = info.GetProperty("default").GetString() ?? _default;
    }

    /// <summary>The three hull families in a steady order, for traders that belong to nobody.</summary>
    public static readonly string[] Families = { "junk", "longship", "dhow" };

    /// <summary>Reads the ships sheet, or null when the painter has not been run.</summary>
    public static ShipArt? Load()
    {
        if (FxArt.Load("ships") is not { } art)
        {
            return null;
        }

        string json = Godot.FileAccess.GetFileAsString("res://assets/fx/ships.json");
        using JsonDocument doc = JsonDocument.Parse(json);
        return doc.RootElement.TryGetProperty("ships", out JsonElement info) ? new ShipArt(art, info.Clone()) : null;
    }

    /// <summary>The hull family a culture sails.</summary>
    public string FamilyOf(ContentId culture) => _families.TryGetValue(culture.Value, out string? family) ? family : _default;

    /// <summary>
    /// Draws a ship with its keel on <paramref name="feet"/>: the hull, then the sail dyed with <paramref name="sail"/>;
    /// the sail fills and slackens on its own beat.
    /// </summary>
    public void Draw(CanvasItem canvas, string kind, string family, Vector2 feet, Color sail, bool facingLeft, float seconds)
    {
        string hull = kind + "_" + family;
        int frame = _art.FrameAt(hull, seconds, loop: true);
        _art.DrawStanding(canvas, hull, frame, feet, Colors.White, 1f, facingLeft);
        _art.DrawStanding(canvas, hull + "_sail", frame, feet, sail, 1f, facingLeft);
    }
}
