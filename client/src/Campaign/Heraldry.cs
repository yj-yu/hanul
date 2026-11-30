using Godot;
using Hanul.Sim.Campaign;
using Hanul.Sim.Content;

namespace Hanul.Client.Campaign;

/// <summary>
/// Banners and their charges: every realm gets a charge (tiger, crane, dragon ... from the painted masks of
/// tools/heraldry/charges.py) its culture favours, no two realms of a culture alike; a banner is woven in code (field in
/// the realm's colour, a gilt top, a fly edge cut to the culture's fashion, the charge in ivory or ink) and drawn flying
/// with a travelling ripple. Presentation only: the picks are a stable function of the world's realms.
/// </summary>
public sealed class Heraldry
{
    private const string Root = "res://assets/heraldry/";

    private static readonly Color Ink = new("#1c1416");
    private static readonly Color Gilt = new("#e2b443");
    private static readonly Color Ivory = new("#eadab2");
    private static readonly Color Wood = new("#5a3c24");
    private static readonly Color WoodLight = new("#8a6038");

    // Charges each culture favours, best first; any other charge serves when these run out.
    private static readonly Dictionary<string, string[]> Favoured = new(StringComparer.Ordinal)
    {
        ["cheonwon"] = new[] { "dragon", "phoenix", "sun", "crane", "cloud" },
        ["hanmoe"] = new[] { "tiger", "mountains", "pine", "bear", "crane" },
        ["amanagi"] = new[] { "waves", "crane", "moon", "fox", "lotus" },
        ["karamsar"] = new[] { "scorpion", "camel", "sun", "star", "serpent" },
        ["eldmark"] = new[] { "stag", "eagle", "tower", "horse", "boar", "sword_key" },
        ["jargai"] = new[] { "wolf", "horse", "eagle", "spears", "moon" },
        ["mahadipa"] = new[] { "elephant", "lotus", "eye", "serpent", "sun" },
        ["seorihol"] = new[] { "moon", "crane", "pine", "cloud" },
        ["byeotnuri"] = new[] { "star", "moon", "eye", "cloud" },
        ["dolme_deephold"] = new[] { "anvil", "mountains", "tower", "bear" },
        ["solbaram_greatwood"] = new[] { "pine", "stag", "wheat", "fox" },
        ["dueok_fireisles"] = new[] { "flame", "waves", "boar", "tiger" },
        ["haein_tidecourt"] = new[] { "waves", "turtle", "anchor", "serpent" },
        ["moraeiri_pack"] = new[] { "wolf", "scorpion", "camel", "moon" },
        ["yeoubi_markets"] = new[] { "fox", "wheat", "sword_key", "lotus" },
        ["barga_clans"] = new[] { "boar", "bear", "spears", "anvil" },
        ["garam_thrones"] = new[] { "serpent", "dragon", "eye", "tower" },
        ["black_sails"] = new[] { "anchor", "serpent", "waves", "star" },
        ["misttower"] = new[] { "tower", "eye", "moon", "cloud" },
        ["hornwind"] = new[] { "stag", "horse", "eagle", "wolf" },
        ["untamed"] = new[] { "wolf", "boar", "bear", "flame" },
    };

    private static Heraldry? _shared;

    private readonly Image? _masks;
    private readonly string[] _names = Array.Empty<string>();
    private readonly Dictionary<string, int> _index = new(StringComparer.Ordinal);
    private readonly int[] _sizes = Array.Empty<int>();
    private readonly Dictionary<int, int> _rows = new();
    private readonly Dictionary<(int Key, int W, int H, uint Field), ImageTexture> _banners = new();
    private CampaignWorld? _assignedFor;
    private int[] _realmCharges = Array.Empty<int>();

    private Heraldry()
    {
        string text = Godot.FileAccess.GetFileAsString(Root + "charges.json");
        byte[] bytes = Godot.FileAccess.GetFileAsBytes(Root + "charges.png");
        if (text.Length == 0 || bytes.Length == 0)
        {
            return;
        }

        var image = new Image();
        if (image.LoadPngFromBuffer(bytes) != Error.Ok)
        {
            return;
        }

        using var doc = System.Text.Json.JsonDocument.Parse(text);
        _names = doc.RootElement.GetProperty("names").EnumerateArray().Select(n => n.GetString() ?? string.Empty).ToArray();
        for (int i = 0; i < _names.Length; i++)
        {
            _index[_names[i]] = i;
        }

        _sizes = doc.RootElement.GetProperty("sizes").EnumerateArray().Select(n => n.GetInt32()).ToArray();
        foreach (var row in doc.RootElement.GetProperty("rows").EnumerateObject())
        {
            _rows[int.Parse(row.Name, System.Globalization.CultureInfo.InvariantCulture)] = row.Value.GetInt32();
        }

        _masks = image;
    }

    /// <summary>The one heraldry of the client, loaded on first use.</summary>
    public static Heraldry Shared => _shared ??= new Heraldry();

    /// <summary>How the fly edge of a banner is cut.</summary>
    private enum Cut
    {
        Tongues,
        Swallowtail,
        Pennant,
    }

    /// <summary>The charge index of a realm (by faction index), or of a free band or outlaw keyed past the realms.</summary>
    public int ChargeOf(CampaignWorld world, int key, ContentId culture)
    {
        if (_names.Length == 0)
        {
            return -1;
        }

        Assign(world);
        if (key >= 0 && key < _realmCharges.Length)
        {
            return _realmCharges[key];
        }

        string[] liked = Liked(culture);
        return _index.TryGetValue(liked[Stable(key) % liked.Length], out int pick) ? pick : Stable(key) % _names.Length;
    }

    /// <summary>
    /// The woven banner of a realm or band: inner cloth <paramref name="width"/> x <paramref name="height"/> plus a
    /// one-pixel ink rim, cached.
    /// </summary>
    public ImageTexture Banner(CampaignWorld world, int key, ContentId culture, Color field, int width, int height) =>
        Woven(ChargeOf(world, key, culture), culture, field, width, height);

    /// <summary>
    /// The charge a battle side flies: its realm's when the battle came from the campaign, else the culture's
    /// <paramref name="rank"/>-th favourite (so two hosts of one culture still differ).
    /// </summary>
    public int ChargeForSide(CampaignWorld? world, int faction, ContentId culture, int rank)
    {
        if (world is not null && faction >= 0)
        {
            return ChargeOf(world, faction, culture);
        }

        string[] liked = Liked(culture);
        return _index.TryGetValue(liked[rank % liked.Length], out int pick) ? pick : -1;
    }

    /// <summary>A banner woven around a given charge (-1 for a plain one); see <see cref="Banner"/>.</summary>
    public ImageTexture Woven(int charge, ContentId culture, Color field, int width, int height)
    {
        var id = (charge, (int)CutOf(culture) * 1000 + width, height, field.ToRgba32());
        if (_banners.TryGetValue(id, out ImageTexture? cached))
        {
            return cached;
        }

        Cut cut = CutOf(culture);
        int w = width + 2;
        int h = height + 2;
        var image = Image.CreateEmpty(w, h, false, Image.Format.Rgba8);
        var inside = new bool[w, h];
        for (int y = 0; y < height; y++)
        {
            int edge = FlyEdge(cut, y, width, height);
            for (int x = 0; x < edge; x++)
            {
                inside[x + 1, y + 1] = true;
            }
        }

        Color shade = field.Darkened(0.28f);
        for (int y = 0; y < h; y++)
        {
            for (int x = 0; x < w; x++)
            {
                if (inside[x, y])
                {
                    // A gilt top band, a lit hoist and a shaded foot give the cloth body.
                    Color c = y == 1 ? Gilt : y == 2 ? field.Lightened(0.16f) : y >= h - 3 ? shade : field;
                    image.SetPixel(x, y, c);
                }
                else if (Near(inside, x, y, w, h))
                {
                    image.SetPixel(x, y, Ink);
                }
            }
        }

        int narrowest = cut == Cut.Pennant ? width * 2 / 3 : width - (cut == Cut.Swallowtail ? 3 : 2);
        int room = Math.Min(narrowest - 1, height - 4);
        int size = _sizes.Where(s => s <= room).DefaultIfEmpty(0).Max();
        if (charge >= 0 && charge < _names.Length && size > 0 && _masks is not null)
        {
            Color tint = field.Luminance > 0.72f ? Ink : Ivory;
            int x0 = 1 + Math.Max(1, (narrowest - size) / 2);
            int y0 = 3 + Math.Max(0, (height - 3 - size) / 2);
            int row = _rows[size];
            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    if (_masks.GetPixel(charge * size + x, row + y).A < 0.5f)
                    {
                        continue;
                    }

                    int px = x0 + x;
                    int py = y0 + y;
                    if (px < w && py < h && inside[px, py])
                    {
                        image.SetPixel(px, py, tint);
                        if (px + 1 < w && py + 1 < h && inside[px + 1, py + 1] && _masks.GetPixel(Math.Min(charge * size + x + 1, _masks.GetWidth() - 1), row + Math.Min(y + 1, size - 1)).A < 0.5f)
                        {
                            image.SetPixel(px + 1, py + 1, shade);
                        }
                    }
                }
            }
        }

        ImageTexture texture = ImageTexture.CreateFromImage(image);
        _banners[id] = texture;
        return texture;
    }

    /// <summary>
    /// Draws a banner flying from the pole point <paramref name="hoist"/> (its top inner corner): each column rides a
    /// ripple that grows toward the fly and catches light on its crests. <paramref name="toLeft"/> flies it leftward,
    /// mirrored.
    /// </summary>
    public static void DrawFlying(CanvasItem canvas, Texture2D banner, Vector2 hoist, float time, float lift, bool toLeft, float alpha = 1f)
    {
        int w = banner.GetWidth();
        int h = banner.GetHeight();
        for (int x = 0; x < w; x++)
        {
            float phase = time * 5.2f - x * 0.62f;
            float along = x / (float)Math.Max(1, w - 1);
            float dy = MathF.Round(MathF.Sin(phase) * lift * along);
            float light = 1f + 0.16f * MathF.Cos(phase) * along;
            float px = toLeft ? hoist.X - x : hoist.X + x - 1;
            canvas.DrawTextureRectRegion(banner, new Rect2(px, hoist.Y - 1 + dy, 1, h), new Rect2(x, 0, 1, h), new Color(light, light, light, alpha));
        }
    }

    /// <summary>A two-tone wooden pole standing on <paramref name="foot"/> with a gilt spear finial.</summary>
    public static void DrawPole(CanvasItem canvas, Vector2 foot, int height, float alpha = 1f)
    {
        canvas.DrawRect(new Rect2(foot.X - 1, foot.Y - height, 2, height), new Color(Ink, alpha));
        canvas.DrawRect(new Rect2(foot.X, foot.Y - height + 1, 1, height - 1), new Color(Wood, alpha));
        canvas.DrawRect(new Rect2(foot.X - 1, foot.Y - height - 1, 3, 1), new Color(Gilt, alpha));
        canvas.DrawRect(new Rect2(foot.X, foot.Y - height - 3, 1, 2), new Color(WoodLight.Lerp(Gilt, 0.6f), alpha));
    }

    private static int FlyEdge(Cut cut, int y, int width, int height)
    {
        float across = height <= 1 ? 0f : Math.Abs(2f * y / (height - 1) - 1f);
        return cut switch
        {
            // Three flame tongues down the fly, the eastern war banner.
            Cut.Tongues => width - 3 + (int)MathF.Round(3f * Math.Abs(2f * ((y % Math.Max(3, height / 3)) / (float)Math.Max(3, height / 3)) - 1f)),
            Cut.Swallowtail => width - (int)MathF.Round(4f * (1f - across)),
            _ => Math.Max(2, (int)MathF.Round(width * (1f - 0.75f * across))),
        };
    }

    private static Cut CutOf(ContentId culture)
    {
        string name = Short(culture);
        return name switch
        {
            "eldmark" or "karamsar" or "black_sails" or "misttower" or "garam_thrones" or "mahadipa" => Cut.Swallowtail,
            "jargai" or "hornwind" or "barga_clans" or "moraeiri_pack" or "untamed" => Cut.Pennant,
            _ => Cut.Tongues,
        };
    }

    private static bool Near(bool[,] inside, int x, int y, int w, int h) =>
        (x > 0 && inside[x - 1, y]) || (x + 1 < w && inside[x + 1, y]) || (y > 0 && inside[x, y - 1]) || (y + 1 < h && inside[x, y + 1]);

    private static string Short(ContentId culture)
    {
        string value = culture.Value ?? string.Empty;
        int slash = value.LastIndexOf('/');
        return slash >= 0 ? value[(slash + 1)..] : value;
    }

    private static int Stable(int key)
    {
        unchecked
        {
            uint x = (uint)key * 2654435761u;
            x ^= x >> 15;
            return (int)(x & 0x7fffffff);
        }
    }

    private string[] Liked(ContentId culture) =>
        Favoured.TryGetValue(Short(culture), out string[]? liked) ? liked : _names;

    /// <summary>Hands every realm a charge in realm order: its culture's first free favourite, else the first free one.</summary>
    private void Assign(CampaignWorld world)
    {
        if (ReferenceEquals(_assignedFor, world) && _realmCharges.Length == world.Factions.Count)
        {
            return;
        }

        _assignedFor = world;
        _banners.Clear();
        _realmCharges = new int[world.Factions.Count];
        var taken = new Dictionary<string, HashSet<int>>(StringComparer.Ordinal);
        for (int f = 0; f < world.Factions.Count; f++)
        {
            Faction faction = world.Factions[f];
            string culture = Short(faction.Culture);
            if (!taken.TryGetValue(culture, out HashSet<int>? used))
            {
                used = new HashSet<int>();
                taken[culture] = used;
            }

            int pick = -1;
            foreach (string name in Liked(faction.Culture).Concat(_names))
            {
                if (_index.TryGetValue(name, out int i) && !used.Contains(i))
                {
                    pick = i;
                    break;
                }
            }

            pick = pick < 0 ? f % _names.Length : pick;
            used.Add(pick);
            _realmCharges[f] = pick;
        }
    }
}
