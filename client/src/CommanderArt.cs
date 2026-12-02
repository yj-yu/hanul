using System.Text.Json;
using Godot;
using Hanul.Shared.Faces;
using Hanul.Sim.Campaign;
using Hanul.Sim.Campaign.People;

namespace Hanul.Client;

/// <summary>
/// Each general's own chibi, dressed to match their portrait: the commanders sheet of their culture gives a row per
/// portrait hair style (tools/Hanul.SpriteGen), and the row is repainted with the portrait's skin, hair colour and the
/// main colour of its clothes (with the portrait's beard laid over), so the small figure on the map, the battlefield
/// and the streets reads as the same person as the face in the panels. Peoples with their own heads keep a look picked
/// from the genes, repainted with their portrait's skin (fur from its hair on a fox or jackal head) and clothes.
/// </summary>
public sealed partial class CommanderArt
{
    private const int MaxCached = 512;

    private readonly int _frameSize;
    private readonly Dictionary<string, string> _sheets = new(StringComparer.Ordinal);
    private readonly Dictionary<string, Recolour> _recolour = new(StringComparer.Ordinal);
    private readonly Dictionary<string, int> _hairRows = new(StringComparer.Ordinal);
    private readonly Dictionary<string, string> _hairOf = new(StringComparer.Ordinal);
    private readonly Dictionary<string, int> _beardRows = new(StringComparer.Ordinal);
    private readonly Dictionary<string, string> _beardOf = new(StringComparer.Ordinal);
    private readonly int _bareRow = -1;
    private readonly Dictionary<string, Image> _rows = new(StringComparer.Ordinal);
    private readonly Dictionary<string, ImageTexture> _cache = new(StringComparer.Ordinal);
    private readonly Dictionary<string, ImageTexture?> _directionalTravel = new(StringComparer.Ordinal);
    private readonly Dictionary<string, ImageTexture?> _directionalBattle = new(StringComparer.Ordinal);
    private readonly int[] _male = { 0 };
    private readonly int[] _female = { 0 };
    private readonly int _elder = -1;

    private sealed record Recolour(Color[] Skin, Color[] Hair, Color[] Cloth, bool Own, bool Fur);

    public CommanderArt(int frameSize)
    {
        _frameSize = frameSize;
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
            Color[] Read(string key) => culture.Value.TryGetProperty(key, out JsonElement list)
                ? list.EnumerateArray().Select(e => new Color(e.GetString() ?? "#000")).ToArray()
                : Array.Empty<Color>();
            bool Flag(string key) => culture.Value.TryGetProperty(key, out JsonElement flag) && flag.ValueKind == JsonValueKind.True;
            _recolour[culture.Name] = new Recolour(Read("skin"), Read("hair"), Read("cloth"), Flag("own"), Flag("fur"));
        }

        if (commanders.TryGetProperty("hairRows", out JsonElement rows))
        {
            foreach (JsonProperty row in rows.EnumerateObject())
            {
                _hairRows[row.Name] = row.Value.GetInt32();
            }
        }

        if (commanders.TryGetProperty("bareRow", out JsonElement bare))
        {
            _bareRow = bare.GetInt32();
        }

        if (commanders.TryGetProperty("beardRows", out JsonElement beards))
        {
            foreach (JsonProperty row in beards.EnumerateObject())
            {
                _beardRows[row.Name] = row.Value.GetInt32();
            }
        }

        if (commanders.TryGetProperty("beardOf", out JsonElement beardOf))
        {
            foreach (JsonProperty style in beardOf.EnumerateObject())
            {
                _beardOf[style.Name] = style.Value.GetString() ?? string.Empty;
            }
        }

        if (commanders.TryGetProperty("hairOf", out JsonElement hairOf))
        {
            foreach (JsonProperty style in hairOf.EnumerateObject())
            {
                _hairOf[style.Name] = style.Value.GetString() ?? string.Empty;
            }
        }
    }

    /// <summary>A person's own chibi sheet (one row of the usual frames), or null when their culture has none.</summary>
    public ImageTexture? Of(CampaignWorld world, Character? person)
    {
        if (person is null || !_sheets.TryGetValue(person.Culture.Value, out string? relative))
        {
            return null;
        }

        string culture = person.Culture.Value;
        _recolour.TryGetValue(culture, out Recolour? from);
        bool human = from is { Own: false };
        PortraitLook? look = from is null ? null : FaceArt.LookOf(world, person);
        int row;
        if (human && look is not null && _hairOf.TryGetValue(look.Hair, out string? part) && _hairRows.TryGetValue(part, out int hairRow))
        {
            row = hairRow;
        }
        else
        {
            Looks looks = person.Looks;
            int pick = looks.Shown(LookGene.Hair) + looks.Shown(LookGene.Face) * 7 + looks.Shown(LookGene.Beard) * 3;
            int age = person.AgeAt(world.Day, world.DaysPerYear);
            row = person.Sex != Sex.Male ? _female[pick % _female.Length]
                : human && age >= 55 && _elder >= 0 ? _elder
                : _male[pick % _male.Length];
        }

        Color? skin = look is null ? null
            : from is { Fur: true } ? Color.Color8(look.HairColour.R, look.HairColour.G, look.HairColour.B)
            : Color.Color8(look.Skin.R, look.Skin.G, look.Skin.B);
        Color? hair = look is null ? null : Color.Color8(look.HairColour.R, look.HairColour.G, look.HairColour.B);
        Color? cloth = look?.Cloth;
        int beardRow = human && look is not null && person.Sex == Sex.Male && _bareRow >= 0 && _beardOf.TryGetValue(look.Beard, out string? beardPart)
            && _beardRows.TryGetValue(beardPart, out int b) ? b : -1;
        string key = $"{culture}|{row}|{beardRow}|{skin?.ToHtml() ?? "-"}|{hair?.ToHtml() ?? "-"}|{cloth?.ToHtml() ?? "-"}";
        if (_cache.TryGetValue(key, out ImageTexture? cached))
        {
            return cached;
        }

        if (Row(relative, row) is not { } source)
        {
            return null;
        }

        Image image = (Image)source.Duplicate();
        if (beardRow >= 0 && Row(relative, beardRow) is { } bearded && Row(relative, _bareRow) is { } bare)
        {
            // The beard is what the beard row adds to the bare head; it is laid over the hair row frame by frame.
            for (int y = 0; y < image.GetHeight(); y++)
            {
                for (int x = 0; x < image.GetWidth(); x++)
                {
                    Color over = bearded.GetPixel(x, y);
                    if (over.A > 0 && over != bare.GetPixel(x, y))
                    {
                        image.SetPixel(x, y, over);
                    }
                }
            }
        }

        if (from is not null)
        {
            var map = new Dictionary<uint, Color>();
            if (skin is { } s && from.Skin.Length >= 3)
            {
                // The sheet's shared tones give way to the person's, keeping the same light and shade.
                map[Key(from.Skin[0])] = s;
                map[Key(from.Skin[1])] = s.Darkened(0.25f).Lerp(new Color(0.36f, 0.3f, 0.6f), 0.08f);
                map[Key(from.Skin[2])] = s.Lerp(Color.Color8(236, 110, 130), 0.4f);
            }

            if (hair is { } h && from.Hair.Length >= 2)
            {
                map[Key(from.Hair[0])] = h;
                map[Key(from.Hair[1])] = h.Lightened(0.35f);
            }

            if (cloth is { } c && from.Cloth.Length >= 2)
            {
                map[Key(from.Cloth[0])] = c;
                map[Key(from.Cloth[1])] = c.Darkened(0.3f);
            }

            if (map.Count > 0)
            {
                for (int y = 0; y < image.GetHeight(); y++)
                {
                    for (int x = 0; x < image.GetWidth(); x++)
                    {
                        Color pixel = image.GetPixel(x, y);
                        if (pixel.A > 0 && map.TryGetValue(Key(pixel), out Color to))
                        {
                            image.SetPixel(x, y, to);
                        }
                    }
                }
            }
        }

        if (_cache.Count >= MaxCached)
        {
            _cache.Clear();
        }

        UnitSprites.StabilizeWalk(image, _frameSize, directional: false, anchorIdle: true);
        ImageTexture texture = ImageTexture.CreateFromImage(image);
        _cache[key] = texture;
        return texture;
    }

    /// <summary>A person's chibi by id, or null.</summary>
    public ImageTexture? Of(CampaignWorld world, int personId) =>
        personId < 0 ? null : Of(world, world.CharacterById(personId));

    /// <summary>Prefer civilian travel poses for founders and for other adults with a matching set of palette rows.</summary>
    public ImageTexture? DirectionalTraveller(CampaignWorld world, Character person, bool rear)
    {
        if (!person.IsAdultAt(world.Day, world.DaysPerYear))
        {
            return null;
        }

        const string prefix = "directional40/story_";
        string key = DirectionalKey(person, rear);
        ImageTexture? story = DirectionalSheet(_directionalTravel, prefix, key, 9);
        if (story is not null)
        {
            if (HasAuthoredTravel(world, person))
            {
                return story;
            }

            // A single founder row would make every other adult look identical. Use the varied
            // civilian atlas only if both headings offer the same rows, so turning never changes the palette.
            if (story.GetHeight() > _frameSize &&
                DirectionalSheet(_directionalTravel, prefix, DirectionalKey(person, !rear), 9) is { } opposite &&
                TravellerIdlePolicy.CanUseVariedTravel(_frameSize, story.GetHeight(), opposite.GetHeight()))
            {
                return story;
            }
        }

        return DirectionalCommander(world, person, rear, allowLegacy: false) ?? story;
    }

    public ImageTexture? DirectionalCommander(CampaignWorld world, Character person, bool rear, bool allowLegacy = true)
    {
        if (!person.IsAdultAt(world.Day, world.DaysPerYear))
        {
            return null;
        }

        if (!world.IsHero(person.Id) && FaceArt.PaintedRank(world, person) < 0)
        {
            int age = person.AgeAt(world.Day, world.DaysPerYear);
            string band = FaceBank.AgeBand(age) == "young" ? "_young" : "_mature";
            if (DirectionalSheet(_directionalBattle, "directional40/basis_", DirectionalKey(person, rear, band), 20) is { } basis)
            {
                return basis;
            }
        }

        string key = DirectionalKey(person, rear);
        ImageTexture? full = DirectionalSheet(_directionalBattle, "directional40/general_", key, 20);
        return full ?? (allowLegacy ? DirectionalSheet(_directionalBattle, "preview32/general_", key, 20) : null);
    }

    public static int DirectionalVariant(CampaignWorld world, Character person) =>
        HasAuthoredTravel(world, person) ? 0
            : person.Looks.Shown(LookGene.Hair) + 3 * person.Looks.Shown(LookGene.Face) + person.Looks.Hidden(LookGene.Trinket);

    private static bool HasAuthoredTravel(CampaignWorld world, Character person) =>
        world.IsHero(person.Id) || FaceArt.PaintedRank(world, person) == 0;

    private static string DirectionalKey(Character person, bool rear, string ageSuffix = "") =>
        $"{person.Culture.Name}_{(person.Sex == Sex.Female ? "f" : "m")}{ageSuffix}_{(rear ? "rear" : "front")}";

    private ImageTexture? DirectionalSheet(Dictionary<string, ImageTexture?> cache, string prefix, string key, int frames)
    {
        string path = UnitSprites.Root + $"{prefix}{key}.png";
        if (!cache.TryGetValue(path, out ImageTexture? texture))
        {
            using var image = new Image();
            if (Godot.FileAccess.FileExists(path) &&
                image.LoadPngFromBuffer(Godot.FileAccess.GetFileAsBytes(path)) == Error.Ok &&
                image.GetWidth() == _frameSize * frames && image.GetHeight() % _frameSize == 0)
            {
                bool authoredTravel = prefix == "directional40/story_";
                // These nine-pose sheets are packed on a common floor anchor. Copying the idle torso
                // over every walk pose erases the artist's arm and clothing movement.
                if (!TravellerIdlePolicy.KeepAuthoredWalk(authoredTravel, _frameSize, frames))
                {
                    UnitSprites.StabilizeWalk(image, _frameSize, directional: true, anchorIdle: true);
                }
                texture = ImageTexture.CreateFromImage(image);
                if (TravellerIdlePolicy.CanRegister(authoredTravel, _frameSize, frames))
                {
                    RegisterTravellerIdle(image, texture, key);
                }
            }
            cache[path] = texture;
        }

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
        if (sheet.LoadPngFromBuffer(Godot.FileAccess.GetFileAsBytes(UnitSprites.Root + relative)) != Error.Ok
            || (row + 1) * _frameSize > sheet.GetHeight())
        {
            return null;
        }

        image = sheet.GetRegion(new Rect2I(0, row * _frameSize, sheet.GetWidth(), _frameSize));
        image.Convert(Image.Format.Rgba8);
        _rows[key] = image;
        return image;
    }

    private static uint Key(Color c) => ((uint)c.R8 << 16) | ((uint)c.G8 << 8) | (uint)c.B8;
}
