using System.Text.Json;
using Godot;
using Hanul.Shared.Presentation;
using Hanul.Sim.Campaign;
using Hanul.Sim.Campaign.People;
using Hanul.Sim.Content;

namespace Hanul.Client;

/// <summary>
/// Sprite sheets produced by tools/Hanul.SpriteGen, loaded straight from the PNG files (they are kept
/// un-imported so the generator's output is what ships). One sheet per unit type and per culture's general.
/// </summary>
public sealed class UnitSprites
{
    public const string Root = "res://assets/sprites/";
    internal const float PersonDisplayScale = 0.5f;

    private readonly Dictionary<string, ImageTexture> _sheets = new(StringComparer.Ordinal);
    private readonly Dictionary<string, string> _paths;

    private readonly Dictionary<(ContentId, bool), ImageTexture?> _directionalSheets = new();
    private readonly Dictionary<(ContentId Unit, Rect2 Frame), AtlasTexture> _unitIdlePoses = new();
    private readonly Dictionary<string, ImageTexture?> _folkMotion = new(StringComparer.Ordinal);
    private readonly Dictionary<(ContentId Culture, string Role, bool Rear, bool Female), ImageTexture?> _folkCostumes = new();


    private UnitSprites(int frameSize, string[] frames, Dictionary<string, string> paths, FolkLookInfo[] folkLooks)
    {
        FrameSize = frameSize;
        Frames = frames;
        _paths = paths;
        FolkLooks = folkLooks;
    }

    /// <summary>Townsfolk role and gender choices used to select a directional costume.</summary>
    public IReadOnlyList<FolkLookInfo> FolkLooks { get; }

    public int FrameSize { get; }

    /// <summary>Generals' own chibis, dressed to match their portraits.</summary>
    public CommanderArt Commanders => _commanders ??= new CommanderArt(FrameSize);

    private CommanderArt? _commanders;

    public IReadOnlyList<string> Frames { get; }

    // The map, street and battle all read the same art on the main thread.
    // Reuse decoded and stabilised sheets across a scene hand-off, but don't
    // root a campaign's entire wardrobe and recoloured portraits at the title.
    private static WeakReference<UnitSprites>? _liveAtlas;

    public static UnitSprites Load()
    {
        if (_liveAtlas != null && _liveAtlas.TryGetTarget(out var live)) return live;

        string json = Godot.FileAccess.GetFileAsString(Root + "atlas.json");
        if (string.IsNullOrEmpty(json))
        {
            throw new InvalidOperationException("Sprite atlas missing: run `dotnet run --project tools/Hanul.SpriteGen -- --content content --out client/assets/sprites`.");
        }

        using JsonDocument doc = JsonDocument.Parse(json);
        JsonElement rootElement = doc.RootElement;
        int frameSize = rootElement.GetProperty("frameSize").GetInt32();
        string[] frames = rootElement.GetProperty("frames").EnumerateArray().Select(f => f.GetString() ?? string.Empty).ToArray();
        var paths = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (JsonProperty sheet in rootElement.GetProperty("sheets").EnumerateObject())
        {
            paths[sheet.Name] = sheet.Value.GetString() ?? string.Empty;
        }

        var looks = new List<FolkLookInfo>();
        if (rootElement.TryGetProperty("folk", out JsonElement folk))
        {
            foreach (JsonElement look in folk.GetProperty("looks").EnumerateArray())
            {
                looks.Add(new FolkLookInfo(look.GetProperty("id").GetString() ?? string.Empty, look.GetProperty("sex").GetString() ?? "any"));
            }
        }

        var sprites = new UnitSprites(frameSize, frames, paths, looks.ToArray());
        _liveAtlas = new WeakReference<UnitSprites>(sprites);
        return sprites;
    }

    public ImageTexture? ForUnit(ContentId unit) => Sheet(unit.Value);

    /// <summary>Directional battle art has its own pose columns. Units without a directional sheet use the main atlas.</summary>
    public ImageTexture? ForDirectionalUnit(ContentId unit, bool rear) => Directional(unit, rear, unit.Value);

    internal AtlasTexture? DirectionalIdleUnit(ContentId unit, int look)
    {
        if (ForDirectionalUnit(unit, rear: false) is not { } sheet)
        {
            return null;
        }

        Rect2 frame = FrameRect(0, sheet, look);
        var key = (unit, frame);
        if (!_unitIdlePoses.TryGetValue(key, out AtlasTexture? pose))
        {
            pose = new AtlasTexture { Atlas = sheet, Region = frame, FilterClip = true };
            _unitIdlePoses[key] = pose;
        }
        return pose;
    }

    public ImageTexture? ForDirectionalGeneral(ContentId culture, bool rear) =>
        Directional(culture, rear, culture.Value + "#general");

    public ImageTexture? ForCampaignCommander(CampaignWorld world, ContentId culture, Character? person, bool rear = false)
    {
        if (person is not null && !person.IsAdultAt(world.Day, world.DaysPerYear))
        {
            return null;
        }

        return (person is null ? null : Commanders.DirectionalTraveller(world, person, rear))
            ?? ForDirectionalGeneral(culture, rear);
    }

    private ImageTexture? Directional(ContentId id, bool rear, string atlasKey)
    {
        var key = (id, rear);
        if (_directionalSheets.TryGetValue(key, out var cached))
        {
            return cached;
        }

        ImageTexture? texture = null;
        if (_paths.TryGetValue(atlasKey, out string? original))
        {
            bool commander = atlasKey.EndsWith("#general", StringComparison.Ordinal);
            string filename = Path.GetFileNameWithoutExtension(original);
            string pose = $"{filename}_{(rear ? "rear" : "front")}.png";
            string full = "directional40/" + pose;
            if (Godot.FileAccess.FileExists(Root + full))
            {
                texture = Decode(full, full, directional: true, anchorIdle: commander);
            }

            string legacy = "preview32/" + pose;
            if (texture is null && Godot.FileAccess.FileExists(Root + legacy))
            {
                texture = Decode(legacy, legacy, directional: true, anchorIdle: commander);
            }
        }

        return _directionalSheets[key] = texture;
    }

    public ImageTexture? ForGeneral(ContentId culture) => Sheet(culture.Value + "#general");

    /// <summary>A civilian's directional role sheet, with modern shared outfits for roles without bespoke art.</summary>
    public ImageTexture? ForDirectionalFolk(ContentId culture, string role, bool rear, bool female = false)
    {
        var key = (culture, role, rear, female);
        if (_folkCostumes.TryGetValue(key, out ImageTexture? cached))
        {
            return cached;
        }

        var pair = CivilianCostumePolicy.Resolve(culture.Name, role, female, LoadDirectionalFolk,
            (front, back) => front.GetWidth() == back.GetWidth() && front.GetHeight() == back.GetHeight(),
            sheet => CivilianCostumePolicy.HasWalkingFrames(sheet.GetWidth(), sheet.GetHeight(), FrameSize));
        _folkCostumes[(culture, role, false, female)] = pair.Front;
        _folkCostumes[(culture, role, true, female)] = pair.Rear;
        return rear ? pair.Rear : pair.Front;
    }

    private ImageTexture? LoadDirectionalFolk(string culture, string role, bool rear)
    {
        string path = $"directional40/folk_{culture}_{role}_{(rear ? "rear" : "front")}.png";
        if (!_folkMotion.TryGetValue(path, out ImageTexture? sheet))
        {
            CivilianDye dye = (culture, role) switch
            {
                ("karamsar", "commoner_male") => CivilianDye.Linen,
                ("haein_tidecourt", "farmwife_female" or "porter_male") => CivilianDye.TideCourt,
                (_, "commoner") => CivilianDye.Authored,
                _ => role.StartsWith("commoner_", StringComparison.Ordinal) ? CivilianDye.Authored : CivilianDye.None,
            };
            sheet = Godot.FileAccess.FileExists(Root + path)
                ? Decode(path, path, directional: true, anchorIdle: true, civilianDye: dye)
                : null;
            _folkMotion[path] = sheet;
        }
        return sheet;
    }

    // Road and town use the same roster. Resolve the four possible filters
    // once per atlas, keeping the original order for existing characters.
    private readonly Dictionary<(bool Female, bool Unisex), int[]> _folkChoices = new();

    public int FolkLookFor(bool female, int pick, bool includeUnisex = true)
    {
        if (!_folkChoices.TryGetValue((female, includeUnisex), out int[]? fits))
        {
            string wanted = female ? "female" : "male";
            fits = Enumerable.Range(0, FolkLooks.Count)
                .Where(i => FolkLooks[i].Sex == wanted || includeUnisex && FolkLooks[i].Sex == "any")
                .ToArray();
            _folkChoices[(female, includeUnisex)] = fits;
        }

        return fits.Length == 0 ? -1 : fits[(int)((uint)pick % (uint)fits.Length)];
    }

    /// <summary>Selects a civilian palette row steadily across directions and poses.</summary>
    public Rect2 CivilianFrameRect(int frame, ImageTexture sheet, ContentId culture, int lookSeed)
    {
        foreach (char glyph in culture.Name)
        {
            lookSeed = unchecked(lookSeed * 31 + glyph);
        }
        return FrameRect(frame, sheet, lookSeed);
    }

    /// <summary>Source rectangle of one frame inside a sheet.</summary>
    public Rect2 FrameRect(int frame) => new(frame * FrameSize, 0, FrameSize, FrameSize);

    public Rect2 CommanderFrameRect(int frame, ImageTexture? sheet, CampaignWorld world, Character? person) =>
        sheet is null || person is null ? FrameRect(frame) : FrameRect(frame, sheet, CommanderArt.DirectionalVariant(world, person));

    public static int WalkFrame(float distance, bool directional, float scale = 1f, int phaseOffset = 0)
    {
        return Hanul.Shared.Presentation.WalkPose.Frame(distance, directional, scale, phaseOffset);
    }

    // Keep the raw paintings intact. Fit the decoded poses once, before choosing the walk seam.
    internal static void FitDirectional(Image image, string sheet)
    {
        if (!FigureProportions.HasPattern(sheet))
        {
            return;
        }

        int width = image.GetWidth(), height = image.GetHeight();
        if (image.GetFormat() != Image.Format.Rgba8)
        {
            image.Convert(Image.Format.Rgba8);
        }

        byte[] pixels = image.GetData();
        if (FigureProportions.Fit(sheet, pixels, width, height))
        {
            image.SetData(width, height, false, Image.Format.Rgba8, pixels);
        }
    }

    /// <summary>Pins the upper body across the gameplay walk poses in the loaded atlas.</summary>
    internal static void StabilizeWalk(Image image, int size, bool directional, bool anchorIdle = false,
        bool preserveArmMotion = false, float[]? bootOffsets = null)
    {
        int poses = directional ? 8 : 4;
        int stripWidth = (poses + 1) * size;
        if (image.GetWidth() < stripWidth || image.GetHeight() % size != 0)
        {
            return;
        }

        int anchorPose = anchorIdle ? 0 : 1;
        int firstPose = anchorIdle ? 1 : 2;
        // Story travel sheets share a floor anchor. Limit the join to the shoulders so arms and robes retain their motion.
        int start = preserveArmMotion ? size / 2 - 3 : size * 2 / 3;
        int end = preserveArmMotion ? size / 2 : size * 7 / 8;
        // Idle-anchored civilian and commander sheets can also have a shifted walking silhouette.
        // Keep the authored pose when pasting the idle layer would disconnect its upper body.
        bool checkConnection = anchorIdle || preserveArmMotion;
        byte[]? idleMask = checkConnection ? new byte[size * size] : null;
        byte[]? walkMask = checkConnection ? new byte[size * size] : null;
        bool rgba = image.GetFormat() == Image.Format.Rgba8;
        int firstLine = checkConnection ? 0 : start;
        int lines = checkConnection ? size : end - start + 1;
        for (int row = 0; row < image.GetHeight(); row += size)
        {
            // Read only this palette's walking poses. The anchor stays fixed and each pose is tested before its blit.
            using Image? strip = rgba ? image.GetRegion(new Rect2I(0, row + firstLine, stripWidth, lines)) : null;
            byte[]? pixels = strip?.GetData();
            bool Opaque(int x, int y) => pixels is null ? image.GetPixel(x, row + y).A > 0.5f
                : pixels[((y - firstLine) * stripWidth + x) * 4 + 3] >= 128;

            // Pick the row where the moving silhouette joins the fixed layer most cleanly.
            int seam = start;
            int lowestCost = int.MaxValue;
            for (int y = start; y <= end; y++)
            {
                int cost = y - start;
                for (int pose = firstPose; pose <= poses; pose++)
                {
                    for (int x = 0; x < size; x++)
                    {
                        bool anchor = Opaque(anchorPose * size + x, y);
                        bool boot = Opaque(pose * size + x, y);
                        cost += anchor == boot ? 0 : 2;
                    }
                }

                if (cost < lowestCost)
                {
                    lowestCost = cost;
                    seam = y;
                }
            }

            var upper = new Rect2I(anchorPose * size, row, size, seam);
            using Image layer = image.GetRegion(upper);
            if (idleMask is not null)
            {
                ReadMask(anchorPose * size, idleMask);
                if (size == 40 && bootOffsets != null && row / size < bootOffsets.Length)
                    bootOffsets[row / size] = RestingBootOffset(idleMask);
            }
            for (int pose = firstPose; pose <= poses; pose++)
            {
                int left = pose * size;
                if (idleMask is not null && walkMask is not null)
                {
                    ReadMask(left, walkMask);
                    if (!WalkPose.KeepsUpperBodyConnected(idleMask, walkMask, size, seam))
                    {
                        // The painted shoulder moved in this pose. Keep the connected artwork together.
                        continue;
                    }
                }
                image.BlitRect(layer, new Rect2I(0, 0, size, seam), new Vector2I(left, row));
            }

            void ReadMask(int left, Span<byte> mask)
            {
                for (int y = 0; y < size; y++)
                {
                    for (int x = 0; x < size; x++)
                    {
                        mask[y * size + x] = Opaque(left + x, y) ? (byte)1 : (byte)0;
                    }
                }
            }
        }
    }

    // Use the same resting mask as the fixed head. Tracking the planted
    // foot on each walking pose would rock the whole figure on every step.
    private static float RestingBootOffset(byte[] mask)
    {
        const int size = 40;
        float middle = Centre(24, 0, size - 1, (size - 1) * .5f);
        // A staff or tail can touch the floor beyond the boots. Limit the
        // search to the width of a stance either side of the waist.
        float boots = Centre(size - 2, Math.Max(0, Mathf.CeilToInt(middle - 11)),
            Math.Min(size - 1, Mathf.FloorToInt(middle + 11)), middle);
        return boots + .5f - size * .5f;

        float Centre(int y, int from, int to, float fallback)
        {
            int first = size, last = -1;
            for (int x = from; x <= to; x++)
            {
                int i = y * size + x;
                if (mask[i] == 0 && mask[i + size] == 0) continue;
                first = Math.Min(first, x);
                last = x;
            }
            return last < 0 ? fallback : (first + last) * .5f;
        }
    }

    /// <summary>
    /// The head and upper body of the first look of a frame, a square three fifths of the frame wide, for icons too
    /// small for the whole standing figure.
    /// </summary>
    public Rect2 Bust(int frame)
    {
        int side = FrameSize * 3 / 5;
        return new Rect2(frame * FrameSize + (FrameSize - side) / 2, FrameSize / 5, side, side);
    }

    /// <summary>
    /// A frame in one of the looks a soldier sheet carries (a row each: skin, accents, steel or iron, helmet), picked
    /// steadily from <paramref name="pick"/> such as the soldier's id; sheets with a single row always give row 0.
    /// </summary>
    public Rect2 FrameRect(int frame, Texture2D sheet, int pick)
    {
        int row = PaletteRow(pick, sheet.GetHeight() / FrameSize);
        return new Rect2(frame * FrameSize, row * FrameSize, FrameSize, FrameSize);
    }

    internal static int PaletteRow(int pick, int rows) =>
        rows > 1 ? (int)((uint)(pick * 2654435761u) % (uint)rows) : 0;

    private ImageTexture? Sheet(string key)
    {
        if (_sheets.TryGetValue(key, out ImageTexture? cached))
        {
            return cached;
        }

        if (!_paths.TryGetValue(key, out string? relative))
        {
            return null;
        }

        return Decode(key, relative, anchorIdle: key.EndsWith("#general", StringComparison.Ordinal));
    }

    private enum CivilianDye { None, Authored, Linen, TideCourt }

    private ImageTexture? Decode(string key, string relative, bool directional = false, bool anchorIdle = false,
        CivilianDye civilianDye = CivilianDye.None)
    {
        byte[] bytes = Godot.FileAccess.GetFileAsBytes(Root + relative);
        using var image = new Image();
        Error error = image.LoadPngFromBuffer(bytes);
        if (error != Error.Ok)
        {
            GD.PushError($"Could not decode sprite sheet {relative}: {error}");
            return null;
        }

        if (civilianDye != CivilianDye.None)
        {
            ApplyCivilianDyes(image, FrameSize, civilianDye);
        }
        if (directional && FrameSize == 40 && relative.StartsWith("directional40/", StringComparison.Ordinal))
        {
            FitDirectional(image, relative);
        }

        StabilizeWalk(image, FrameSize, directional, anchorIdle);
        ImageTexture texture = ImageTexture.CreateFromImage(image);
        if (FrameSize == 40 && relative == "directional40/general_misttower_front.png")
        {
            Commanders.RegisterTravellerIdle(image, texture, "misttower_f_front");
        }
        _sheets[key] = texture;
        return texture;
    }

    private static void ApplyCivilianDyes(Image image, int size, CivilianDye style)
    {
        const int channels = 4;
        const int firstClothRow = 15;
        int width = image.GetWidth();
        bool includeLinen = style == CivilianDye.Linen;
        Color[] dyes = style == CivilianDye.TideCourt
            ? [new("#5c819f"), new("#b26753"), new("#ab8f5e")]
            : [new("#639481"), new("#a75b64"), new(includeLinen ? "#6580a8" : "#a48a57")];
        if (size != 40 || width % size != 0 || image.GetHeight() != size * (dyes.Length + 1))
        {
            return;
        }

        image.Convert(Image.Format.Rgba8);
        byte[] pixels = image.GetData();
        int stride = width * channels;
        int paletteStride = size * stride;
        for (int row = 1; row <= dyes.Length; row++)
        {
            // The authored alternate rows identify the dyeable cloth independently for each pose.
            // Use the same dye in both directions, keeping row zero, alpha and the head intact.
            Color dye = dyes[row - 1];
            float dyeLuma = Luma(dye.R, dye.G, dye.B);
            if (style == CivilianDye.TideCourt)
            {
                int headBytes = firstClothRow * stride;
                pixels.AsSpan(0, headBytes).CopyTo(pixels.AsSpan(row * paletteStride, headBytes));
            }
            for (int y = firstClothRow; y < 35; y++)
            {
                for (int x = 0; x < width; x++)
                {
                    int master = y * stride + x * channels;
                    int at = row * paletteStride + master;
                    byte alpha = pixels[at + 3];
                    if (alpha == 0 || alpha != pixels[master + 3])
                    {
                        continue;
                    }

                    byte r = pixels[master], g = pixels[master + 1], b = pixels[master + 2];
                    bool authored = pixels[at] != r || pixels[at + 1] != g || pixels[at + 2] != b;
                    if (!authored && !(includeLinen && IsCoatLinen(x % size, y, r, g, b)))
                    {
                        continue;
                    }

                    float luminance = Luma(r, g, b);
                    float scale = luminance / dyeLuma;
                    pixels[at] = Channel(pixels[at], dye.R * scale);
                    pixels[at + 1] = Channel(pixels[at + 1], dye.G * scale);
                    pixels[at + 2] = Channel(pixels[at + 2], dye.B * scale);
                }
            }
        }
        image.SetData(width, image.GetHeight(), false, Image.Format.Rgba8, pixels);

        // Karamsar's cream coat is broader than the authored sash mask. Select its neutral
        // cloth below the neck, keeping the warmer skin, dark trim and basket separate.
        static bool IsCoatLinen(int column, int row, byte r, byte g, byte b) =>
            column is >= 11 and <= 28 && row >= 19 && r >= 114 && b >= 52
            && r >= g && g >= b && r - g <= 28 && g - b <= 54;

        static float Luma(float r, float g, float b) => 0.2126f * r + 0.7152f * g + 0.0722f * b;
        static byte Channel(float original, float dyed) => (byte)Mathf.Clamp(Mathf.Round(Mathf.Lerp(original, dyed, 0.82f)), 0f, 255f);
    }
}

/// <summary>A townsfolk outfit as the atlas lists it: its id and who wears it (male, female or any).</summary>
public readonly record struct FolkLookInfo(string Id, string Sex);
