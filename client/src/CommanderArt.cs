using System.Runtime.CompilerServices;
using System.Text.Json;
using Godot;
using Hanul.Shared.Faces;
using Hanul.Shared.Presentation;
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
    private readonly Dictionary<(string Culture, bool Female), (ImageTexture? Front, ImageTexture? Rear)> _peacefulTravel = new();
    private readonly ConditionalWeakTable<Character, PersonalTravel> _personalTravel = new();
    private readonly ConditionalWeakTable<ImageTexture, float[]> _mapBoots = new();
    private sealed record PersonalTravel(int Age, (ImageTexture? Front, ImageTexture? Rear) Pair);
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

    /// <summary>Prefer civilian travel poses for every adult, even when only one palette row is available.</summary>
    public ImageTexture? DirectionalTraveller(CampaignWorld world, Character person, bool rear)
    {
        if (!person.IsAdultAt(world.Day, world.DaysPerYear))
        {
            return null;
        }

        (ImageTexture? Front, ImageTexture? Rear) pair;
        var key = (person.Culture.Value, person.Sex == Sex.Female);
        // As in PortraitArt.StoryHero, only the created hero wears the chosen bank portrait.
        // A new save can reuse both the atlas and a character id, but never the Character object.
        if (person.Id == world.CreatedHero && person.Culture.Value == "core:culture/amanagi" && _frameSize == 40)
        {
            int age = person.AgeAt(world.Day, world.DaysPerYear);
            if (!_personalTravel.TryGetValue(person, out var travel) || travel.Age != age)
            {
                travel = new PersonalTravel(age, TravelPair(person, FaceArt.LookOf(world, person)));
                _personalTravel.AddOrUpdate(person, travel);
            }
            pair = travel.Pair;
        }
        else if (!_peacefulTravel.TryGetValue(key, out pair))
        {
            pair = TravelPair(person, null);
            _peacefulTravel[key] = pair;
        }

        // Only use battle art when neither the story nor the local civilian pair is usable.
        return (rear ? pair.Rear : pair.Front)
            ?? DirectionalCommander(world, person, rear, allowLegacy: false, requirePair: true);
    }

    private (ImageTexture? Front, ImageTexture? Rear) TravelPair(Character person, PortraitLook? portrait) =>
        TravellerIdlePolicy.ResolvePeacefulTravel(_frameSize,
            heading => DirectionalSheet(_directionalTravel, "directional40/story_", DirectionalKey(person, heading), 9, portrait),
            heading => DirectionalSheet(_directionalTravel, "directional40/folk_",
                $"{person.Culture.Name}_commoner_{(person.Sex == Sex.Female ? "female" : "male")}_{(heading ? "rear" : "front")}", 20),
            sheet => sheet.GetHeight());

    public ImageTexture? DirectionalCommander(CampaignWorld world, Character person, bool rear, bool allowLegacy = true, bool requirePair = false)
    {
        if (!person.IsAdultAt(world.Day, world.DaysPerYear))
        {
            return null;
        }

        ImageTexture? Load(string prefix, string ageSuffix = "")
        {
            ImageTexture? sheet = DirectionalSheet(_directionalBattle, prefix, DirectionalKey(person, rear, ageSuffix), 20);
            if (!requirePair || sheet is null)
            {
                return sheet;
            }

            ImageTexture? opposite = DirectionalSheet(_directionalBattle, prefix, DirectionalKey(person, !rear, ageSuffix), 20);
            return TravellerIdlePolicy.HasMatchingRows(_frameSize, sheet.GetHeight(), opposite?.GetHeight() ?? 0) ? sheet : null;
        }

        if (person.Id != world.CreatedHero && !world.IsHero(person.Id) && !FaceSubjects.UsesGallery(person.Looks)
            && FaceArt.PaintedRank(world, person) < 0)
        {
            int age = person.AgeAt(world.Day, world.DaysPerYear);
            string band = FaceBank.AgeBand(age) == "young" ? "_young" : "_mature";
            if (Load("directional40/basis_", band) is { } basis)
            {
                return basis;
            }
        }

        ImageTexture? full = Load("directional40/general_");
        return full ?? (allowLegacy ? Load("preview32/general_") : null);
    }

    public static int DirectionalVariant(CampaignWorld world, Character person) =>
        HasAuthoredTravel(world, person) ? 0
            : person.Looks.Shown(LookGene.Hair) + 3 * person.Looks.Shown(LookGene.Face) + person.Looks.Hidden(LookGene.Trinket);

    private static bool HasAuthoredTravel(CampaignWorld world, Character person) =>
        person.Id == world.CreatedHero || world.IsHero(person.Id) || FaceSubjects.UsesGallery(person.Looks)
        || FaceArt.PaintedRank(world, person) == 0;

    private static string DirectionalKey(Character person, bool rear, string ageSuffix = "") =>
        $"{person.Culture.Name}_{(person.Sex == Sex.Female ? "f" : "m")}{ageSuffix}_{(rear ? "rear" : "front")}";

    private ImageTexture? DirectionalSheet(Dictionary<string, ImageTexture?> cache, string prefix, string key, int frames,
        PortraitLook? portrait = null)
    {
        string path = UnitSprites.Root + $"{prefix}{key}.png";
        ImageTexture? texture = null;
        if (portrait != null || !cache.TryGetValue(path, out texture))
        {
            using var image = new Image();
            if (Godot.FileAccess.FileExists(path) &&
                image.LoadPngFromBuffer(Godot.FileAccess.GetFileAsBytes(path)) == Error.Ok &&
                image.GetWidth() == _frameSize * frames && image.GetHeight() % _frameSize == 0)
            {
                if (_frameSize == 40 && prefix.StartsWith("directional40/", StringComparison.Ordinal))
                {
                    UnitSprites.FitDirectional(image, path);
                }

                bool authoredTravel = TravellerIdlePolicy.CanRegister(prefix == "directional40/story_", _frameSize, frames);
                if (authoredTravel && (key is "misttower_f_front" or "misttower_f_rear") &&
                    _frameSize == MisttowerTravelAlignment.Size && image.GetHeight() == _frameSize)
                {
                    AlignMisttowerFemaleTravel(image);
                }
                // Anchor the traveller's head while keeping the authored sleeve and robe motion.
                float[]? boots = authoredTravel ? new float[image.GetHeight() / _frameSize] : null;
                UnitSprites.StabilizeWalk(image, _frameSize, directional: true, anchorIdle: true,
                    preserveArmMotion: authoredTravel, bootOffsets: boots);
                if (authoredTravel && portrait != null && image.GetHeight() == _frameSize)
                {
                    DressAmanagiTraveller(image, portrait, key);
                }
                texture = ImageTexture.CreateFromImage(image);
                if (boots != null)
                {
                    _mapBoots.Add(texture, boots);
                    RegisterTravellerIdle(image, texture, key);
                }
            }
            if (portrait == null) cache[path] = texture;
        }

        return texture;
    }

    // Each front/rear sheet has its own margins. The source coordinates of
    // hand-painted details stay fixed. Flip the correction with the figure.
    internal float MapTravellerOffset(ImageTexture sheet, Rect2 source, float scale, bool left)
    {
        if (!_mapBoots.TryGetValue(sheet, out var centres)) return 0;
        int row = (int)source.Position.Y / _frameSize;
        if ((uint)row >= (uint)centres.Length) return 0;
        float offset = Mathf.Round(centres[row] * scale);
        return left ? offset : -offset;
    }

    // The female story pair drifts horizontally across its authored cells. Translate whole poses
    // before the shoulder splice, leaving the idle pose (and its authored detail coordinates) untouched.
    private static void AlignMisttowerFemaleTravel(Image image)
    {
        const int size = MisttowerTravelAlignment.Size;
        image.Convert(Image.Format.Rgba8);
        byte[] idle = new byte[size * size];
        byte[] walk = new byte[size * size];
        ReadAlpha(0, idle);
        for (int left = size; left < image.GetWidth(); left += size)
        {
            ReadAlpha(left, walk);
            int offset = MisttowerTravelAlignment.HorizontalOffset(idle, walk);
            if (offset == 0)
            {
                continue;
            }

            var region = new Rect2I(left, 0, size, size);
            using Image pose = image.GetRegion(region);
            image.FillRect(region, Colors.Transparent);
            image.BlitRect(pose, new Rect2I(Math.Max(0, -offset), 0, size - Math.Abs(offset), size),
                new Vector2I(left + Math.Max(0, offset), 0));
        }

        void ReadAlpha(int left, Span<byte> alpha)
        {
            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    alpha[y * size + x] = (byte)image.GetPixel(left + x, y).A8;
                }
            }
        }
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
