using System.Text.Json;
using Godot;
using Hanul.Shared.Faces;
using Hanul.Sim.Campaign;
using Hanul.Sim.Campaign.People;
using Hanul.Sim.Content;

namespace Hanul.Client.Campaign;

/// <summary>
/// Campaign-map army tokens: a small company of the army's own soldiers (as many figures as its strength earns, drawn
/// from its squads' sheets) behind a standard in the faction's colour, led by a chibi of the commanding general whose
/// look, skin and hair come from that person's face genes, so each general reads as themself even at map size.
/// </summary>
public sealed class ArmyTokens
{
    private const int MaxCached = 256;

    // Figure places behind a right-facing leader, nearest rank first (feet offsets in pixels).
    private static readonly Vector2[] Ranks =
    {
        new(-13, -5), new(-15, 4),
        new(-25, -8), new(-27, 1), new(-25, 9),
        new(-37, -4), new(-39, 5), new(-49, 0),
    };

    private static readonly Color Ink = new("#241c1a");
    private static readonly Color Pole = new("#5a3c24");
    private static readonly Color Finial = new("#e0b63c");
    private static readonly Color Ground = new(0f, 0f, 0f, 0.22f);

    private readonly UnitSprites _sprites;
    private readonly Dictionary<string, string> _sheets = new(StringComparer.Ordinal);
    private readonly Dictionary<string, (Color[] Skin, Color[] Hair)> _recolour = new(StringComparer.Ordinal);
    private readonly Dictionary<string, Image> _rows = new(StringComparer.Ordinal);
    private readonly Dictionary<string, ImageTexture> _cache = new(StringComparer.Ordinal);
    private readonly int[] _male = { 0 };
    private readonly int[] _female = { 0 };
    private readonly int _elder = -1;

    public ArmyTokens(UnitSprites sprites)
    {
        _sprites = sprites;
        string json = Godot.FileAccess.GetFileAsString(UnitSprites.Root + "atlas.json");
        if (string.IsNullOrEmpty(json))
        {
            return;
        }

        using JsonDocument doc = JsonDocument.Parse(json);
        if (!doc.RootElement.TryGetProperty("commanders", out JsonElement commanders))
        {
            return;
        }

        _male = commanders.GetProperty("male").EnumerateArray().Select(e => e.GetInt32()).ToArray();
        _female = commanders.GetProperty("female").EnumerateArray().Select(e => e.GetInt32()).ToArray();
        _elder = commanders.GetProperty("elder").GetInt32();
        foreach (JsonProperty sheet in commanders.GetProperty("sheets").EnumerateObject())
        {
            _sheets[sheet.Name] = sheet.Value.GetString() ?? string.Empty;
        }

        foreach (JsonProperty culture in commanders.GetProperty("recolour").EnumerateObject())
        {
            Color[] Read(string key) => culture.Value.GetProperty(key).EnumerateArray().Select(e => new Color(e.GetString() ?? "#000")).ToArray();
            _recolour[culture.Name] = (Read("skin"), Read("hair"));
        }
    }

    /// <summary>
    /// Draws one army standing with its feet on <paramref name="at"/>: the company and standard behind, the general in
    /// front (a levy has only the company and standard). Walking frames play while it marches.
    /// </summary>
    public void Draw(CanvasItem canvas, CampaignWorld world, Army army, Vector2 at, Color banner, bool marching, bool facingLeft, bool afloat)
    {
        int size = _sprites.FrameSize;
        ulong now = Time.GetTicksMsec();
        float dir = facingLeft ? -1f : 1f;
        int figures = afloat ? 0 : Math.Clamp(1 + army.Strength / 40, 2, Ranks.Length);
        var company = new List<(Vector2 Feet, ImageTexture Sheet, int Frame, int Look)>();
        if (figures > 0)
        {
            ContentId[] units = Companies(army, figures);
            for (int i = 0; i < units.Length; i++)
            {
                if (_sprites.ForUnit(units[i]) is not { } sheet)
                {
                    continue;
                }

                int frame = marching ? 1 + (int)((now / 150 + (ulong)(army.Id * 3 + i * 2)) % 4) : 0;
                var place = new Vector2(Ranks[i].X * dir, Ranks[i].Y);
                company.Add((at + place, sheet, frame, i));
            }

            canvas.DrawRect(new Rect2(at.X + (facingLeft ? -2 : -54), at.Y + 1, 56, 4), Ground);
        }

        // The standard rises from the middle rank: a pole, a gilt finial, and a two-tone flag that ripples by colour.
        Vector2 foot = at + new Vector2(-31 * dir, afloat ? -2 : -1);
        canvas.DrawRect(new Rect2(foot.X, foot.Y - 30, 1, 30), Pole);
        canvas.DrawRect(new Rect2(foot.X - 1, foot.Y - 32, 3, 2), Finial);
        bool ripple = (now / 260 + (ulong)army.Id) % 2 == 0;
        var flag = new Rect2(foot.X + (facingLeft ? -9 : 1), foot.Y - 30, 9, 7);
        canvas.DrawRect(flag.Grow(1), Ink);
        canvas.DrawRect(flag, banner);
        canvas.DrawRect(new Rect2(flag.Position.X, flag.Position.Y + 5, 9, 2), banner.Darkened(0.25f));
        canvas.DrawRect(new Rect2(flag.Position.X + (ripple ? 3 : 5), flag.Position.Y, 2, 7), banner.Lightened(0.18f));

        company.Sort((a, b) => a.Feet.Y.CompareTo(b.Feet.Y));
        foreach ((Vector2 feet, ImageTexture sheet, int frame, int k) in company)
        {
            Blit(canvas, sheet, _sprites.FrameRect(frame, sheet, army.Id * 7 + k), feet, size, facingLeft, new Color(0.92f, 0.92f, 0.92f));
        }

        if (army.Militia)
        {
            return;
        }

        int lead = marching && !afloat ? 1 + (int)((now / 150 + (ulong)army.Id) % 4) : 0;
        if (Commander(world, army) is { } commander)
        {
            Blit(canvas, commander, _sprites.FrameRect(lead), at + new Vector2(0, afloat ? -3 : 0), size, facingLeft, Colors.White);
        }
        else if (_sprites.ForGeneral(army.Culture) is { } general)
        {
            Blit(canvas, general, _sprites.FrameRect(lead), at + new Vector2(0, afloat ? -3 : 0), size, facingLeft, Colors.White);
        }
    }

    /// <summary>The army's figures by unit, the larger squads getting more of them, in a steady order.</summary>
    private static ContentId[] Companies(Army army, int figures)
    {
        var squads = army.Squads.Where(s => s.Count > 0).OrderByDescending(s => s.Count).ThenBy(s => s.Unit.Value, StringComparer.Ordinal).ToList();
        if (squads.Count == 0)
        {
            return Array.Empty<ContentId>();
        }

        int total = squads.Sum(s => s.Count);
        var picked = new List<ContentId>(figures);
        foreach (ArmySquad squad in squads)
        {
            int share = Math.Max(1, (int)Math.Round(figures * (double)squad.Count / total));
            for (int k = 0; k < share && picked.Count < figures; k++)
            {
                picked.Add(squad.Unit);
            }
        }

        while (picked.Count < figures)
        {
            picked.Add(squads[0].Unit);
        }

        // Interleave so the front rank shows the biggest squads and the kinds mix along the ranks.
        return picked.Select((unit, i) => (unit, i)).OrderBy(p => p.i % 2).ThenBy(p => p.i).Select(p => p.unit).ToArray();
    }

    /// <summary>The general's own chibi: a look picked from their face genes, repainted with their skin and hair.</summary>
    private ImageTexture? Commander(CampaignWorld world, Army army)
    {
        if (army.General < 0 || world.CharacterById(army.General) is not { } person
            || !_sheets.TryGetValue(army.Culture.Value, out string? relative))
        {
            return null;
        }

        FaceBook? book = FaceArt.Book;
        FaceSubject subject = FaceSubjects.Of(world, person);
        Looks looks = person.Looks;
        int pick = looks.Shown(LookGene.Hair) + looks.Shown(LookGene.Face) * 7 + looks.Shown(LookGene.Beard) * 3;
        bool human = _recolour.ContainsKey(army.Culture.Value);
        int row = !subject.Male ? _female[pick % _female.Length]
            : human && subject.Age >= 55 && _elder >= 0 ? _elder
            : _male[pick % _male.Length];
        Color? skin = null;
        Color? hair = null;
        if (book is not null && human)
        {
            FaceChoice choice = FaceComposer.Choose(book, subject);
            skin = Color.Color8(choice.Skin.R, choice.Skin.G, choice.Skin.B);
            hair = Color.Color8(choice.HairColour.R, choice.HairColour.G, choice.HairColour.B);
        }

        string key = $"{army.Culture.Value}|{row}|{skin?.ToHtml() ?? "-"}|{hair?.ToHtml() ?? "-"}";
        if (_cache.TryGetValue(key, out ImageTexture? cached))
        {
            return cached;
        }

        if (Row(relative, row) is not { } source)
        {
            return null;
        }

        Image image = (Image)source.Duplicate();
        if (skin is { } s && hair is { } h && _recolour.TryGetValue(army.Culture.Value, out var from))
        {
            // The sheet's shared skin and hair tones give way to the person's, keeping the same light and shade.
            var map = new Dictionary<uint, Color>
            {
                [Key(from.Skin[0])] = s,
                [Key(from.Skin[1])] = s.Darkened(0.25f).Lerp(new Color(0.36f, 0.3f, 0.6f), 0.08f),
                [Key(from.Skin[2])] = s.Lerp(Color.Color8(236, 110, 130), 0.4f),
                [Key(from.Hair[0])] = h,
                [Key(from.Hair[1])] = h.Lightened(0.35f),
            };
            for (int y = 0; y < image.GetHeight(); y++)
            {
                for (int x = 0; x < image.GetWidth(); x++)
                {
                    Color c = image.GetPixel(x, y);
                    if (c.A > 0 && map.TryGetValue(Key(c), out Color to))
                    {
                        image.SetPixel(x, y, to);
                    }
                }
            }
        }

        if (_cache.Count >= MaxCached)
        {
            _cache.Clear();
        }

        ImageTexture texture = ImageTexture.CreateFromImage(image);
        _cache[key] = texture;
        return texture;
    }

    private Image? Row(string relative, int row)
    {
        string key = relative + "#" + row;
        if (_rows.TryGetValue(key, out Image? image))
        {
            return image;
        }

        var sheet = new Image();
        if (sheet.LoadPngFromBuffer(Godot.FileAccess.GetFileAsBytes(UnitSprites.Root + relative)) != Error.Ok)
        {
            return null;
        }

        int size = _sprites.FrameSize;
        image = sheet.GetRegion(new Rect2I(0, row * size, sheet.GetWidth(), size));
        image.Convert(Image.Format.Rgba8);
        _rows[key] = image;
        return image;
    }

    private static uint Key(Color c) => ((uint)c.R8 << 16) | ((uint)c.G8 << 8) | (uint)c.B8;

    private static void Blit(CanvasItem canvas, Texture2D sheet, Rect2 source, Vector2 feet, int size, bool facingLeft, Color modulate)
    {
        var rect = new Rect2(feet.X - size / 2f, feet.Y - size + 4, facingLeft ? -size : size, size);
        if (facingLeft)
        {
            rect.Position += new Vector2(size, 0);
        }

        canvas.DrawTextureRectRegion(sheet, rect, source, modulate);
    }
}
