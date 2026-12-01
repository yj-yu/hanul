using System.Runtime.CompilerServices;
using Godot;
using Hanul.Client.Campaign;
using Hanul.Shared.Faces;
using Hanul.Sim.Campaign;
using Hanul.Sim.Campaign.People;

namespace Hanul.Client;

/// <summary>
/// Portraits composed from a person's face genome (용모) with the painted parts in assets/faces: kin look alike and
/// no two strangers share a face. Children are 32-pixel round faces and grown people 64-pixel busts, cached by what
/// they show and drawn with nearest filtering so the pixels stay crisp; small frames show a bust's face close up. The
/// world's first founders wear the culture's painted busts (PortraitArt.CultureBust).
/// </summary>
public static class FaceArt
{
    private const string BookPath = "res://assets/faces/faces.json";
    private const int MaxCached = 512;

    private static readonly Dictionary<string, ImageTexture> Cache = new();
    private static readonly HashSet<Texture2D> Busts = new();
    private static FaceBook? _book;
    private static bool _loaded;

    /// <summary>The parts and styles, or null when the file is missing from the build.</summary>
    public static FaceBook? Book
    {
        get
        {
            if (!_loaded)
            {
                _loaded = true;
                if (Godot.FileAccess.FileExists(BookPath))
                {
                    try
                    {
                        _book = FaceBook.Parse(Godot.FileAccess.GetFileAsString(BookPath));
                    }
                    catch (System.Text.Json.JsonException error)
                    {
                        GD.PushError($"Could not read {BookPath}: {error.Message}");
                    }
                }
            }

            return _book;
        }
    }

    /// <summary>
    /// The face of a person of the campaign world, or null when no face parts are bundled. The first grown founders of
    /// each culture (no parents, lowest ids: the rulers and generals the world starts with), four per sex, wear the
    /// culture's painted busts; everyone else, every descendant and every played hero has a face from their genes.
    /// </summary>
    public static Texture2D? Of(CampaignWorld world, Character? person)
    {
        if (person is null)
        {
            return null;
        }

        int rank = PaintedRank(world, person);
        FaceSubject subject = FaceSubjects.Of(world, person);
        FaceChoice? choice = Book is { } book ? FaceComposer.Choose(book, subject) : null;
        if (rank >= 0 && person.IsAdultAt(world.Day, world.DaysPerYear)
            && PortraitArt.CultureBust(person.Culture.Name, person.Sex != Sex.Male, rank) is { } painted)
        {
            Busts.Add(painted);
            return Living(painted, person, subject.Age, choice?.Skin ?? DefaultSkin, choice?.HairColour ?? DefaultHair, FaceBank.AgeBand(subject.Age), true, marks: subject);
        }

        if (subject.Age >= FaceComposer.AdultAge && choice is not null
            && BankPick(person.Culture.Name, choice, FaceAge(person, subject.Age, world.DaysPerYear), FaceBank.SeedOf(person.Looks)) is { } pick && pick.Bank.Frame(pick.Index) is { } frame)
        {
            Busts.Add(frame);
            BankPiece piece = pick.Bank.Pieces[pick.Index];
            return Living(frame, person, subject.Age, piece.Skin, piece.HairColour, piece.Age, true, marks: subject);
        }

        ImageTexture? composed = Of(subject);
        return composed is not null && choice is not null && Busts.Contains(composed)
            ? Living(composed, person, subject.Age, choice.Skin, choice.HairColour, "elder", false, FaceComposer.EyesOf(Book!, choice))
            : composed;
    }

    /// <summary>
    /// The face a person with these looks would wear in the world, before they exist (the hero-setup preview): the
    /// nearest painted bank bust for a grown person, else the composed face.
    /// </summary>
    public static Texture2D? Preview(FaceSubject subject, string cultureKey)
    {
        if (subject.Age >= FaceComposer.AdultAge && Book is { } book
            && BankPick(cultureKey, FaceComposer.Choose(book, subject), subject.Age, FaceBank.SeedOf(subject.Looks)) is { } pick && pick.Bank.Frame(pick.Index) is { } frame)
        {
            return frame;
        }

        return Of(subject);
    }

    /// <summary>One face of a culture's portrait bank to pick by hand: the painted bust and its recolours.</summary>
    /// <param name="Tones">Bank indices of the bust as painted, then its recolours.</param>
    public sealed record BankFace(string Name, IReadOnlyList<int> Tones);

    /// <summary>
    /// The painted faces of a culture's bank for one sex and age band, each with its recolours, in bank order: what the
    /// hero-setup looks picker browses.
    /// </summary>
    public static IReadOnlyList<BankFace> Gallery(string cultureKey, bool female, int age)
    {
        if (LoadBank(cultureKey) is not { } bank)
        {
            return Array.Empty<BankFace>();
        }

        string band = FaceBank.AgeBand(age);
        var faces = new List<BankFace>();
        var byName = new Dictionary<string, List<int>>();
        for (int i = 0; i < bank.Pieces.Count; i++)
        {
            BankPiece piece = bank.Pieces[i];
            if (piece.Female != female || piece.Age != band)
            {
                continue;
            }

            int cut = piece.Name.IndexOf('v', 1);
            string root = cut > 0 ? piece.Name[..cut] : piece.Name;
            if (!byName.TryGetValue(root, out List<int>? tones))
            {
                tones = new List<int>();
                byName[root] = tones;
                faces.Add(new BankFace(root, tones));
            }

            tones.Add(i);
        }

        return faces;
    }

    /// <summary>A living bust of the bank by index (seeded by the index), or null.</summary>
    public static Texture2D? GalleryBust(string cultureKey, int index, int age)
    {
        if (LoadBank(cultureKey) is not { } found || index < 0 || index >= found.Pieces.Count
            || found.Frame(index) is not { } frame)
        {
            return null;
        }

        BankPiece piece = found.Pieces[index];
        return Alive(frame, -1 - index, index * 7919 + 13, age, piece.Skin, piece.HairColour, piece.Age, true);
    }

    /// <summary>A bank bust by index as painted (no life), for small thumbnails, or null.</summary>
    public static Texture2D? GalleryThumb(string cultureKey, int index) =>
        LoadBank(cultureKey)?.Frame(index);

    /// <summary>
    /// The looks (a chosen variant per gene) under which a person like the template wears the bank's bust at this index,
    /// so a face picked by hand is the face the world draws; cached, null when none is found.
    /// </summary>
    public static int[]? LooksFor(string cultureKey, FaceSubject template, int index)
    {
        var key = (cultureKey, template.Male, FaceBank.AgeBand(template.Age), index);
        if (ChosenLooks.TryGetValue(key, out int[]? known))
        {
            return known;
        }

        int[]? found = Book is { } book && LoadBank(cultureKey) is { } loaded
            ? FaceBank.LooksFor(book, loaded.Pieces, template, index)
            : null;
        ChosenLooks[key] = found;
        return found;
    }

    private static readonly Dictionary<(string, bool, string, int), int[]?> ChosenLooks = new();

    /// <summary>
    /// The age a person's painted bust is chosen at: the age they had when the world began (founders), or just grown for
    /// anyone born since. The bust then stays theirs for life and the years show on it (greying hair, lines) instead of
    /// the face turning into another person's when an age band is crossed.
    /// </summary>
    private static int FaceAge(Character person, int age, int daysPerYear) =>
        Math.Clamp(person.AgeAt(0, daysPerYear), FaceComposer.AdultAge, Math.Max(FaceComposer.AdultAge, age));

    private static readonly Rgb DefaultSkin = new(232, 188, 144);
    private static readonly Rgb DefaultHair = new(74, 52, 40);
    private static readonly Dictionary<(int, Texture2D), AtlasTexture> Personal = new();

    /// <summary>
    /// A person's own handle on a shared bust, carrying what makes it live (their seed and years) so two people who
    /// share a bust still breathe and age apart.
    /// </summary>
    private static Texture2D Living(Texture2D bust, Character person, int age, Rgb skin, Rgb hair, string band, bool greyByYears, EyeBand? eyes = null,
        FaceSubject? marks = null) =>
        Alive(bust, person.Id, person.Id * 7919 + 13, age, skin, hair, band, greyByYears, eyes, marks?.FaceScar == true, marks?.LostEye == true,
            !person.IsAlive);

    /// <summary>An owner's own handle on a shared bust (people by id, gallery faces by a negative key) with its life noted.</summary>
    private static Texture2D Alive(Texture2D bust, int owner, int seed, int age, Rgb skin, Rgb hair, string band, bool greyByYears, EyeBand? eyes = null,
        bool scar = false, bool lostEye = false, bool departed = false)
    {
        if (!Personal.TryGetValue((owner, bust), out AtlasTexture? own))
        {
            if (Personal.Count >= MaxCached * 4)
            {
                Personal.Clear();
            }

            (Texture2D atlas, Rect2 region) = PortraitLife.Root(bust);
            own = new AtlasTexture { Atlas = atlas, Region = region, FilterClip = true };
            Personal[(owner, bust)] = own;
            Busts.Add(own);
        }

        (float grey, float lines) = PortraitLife.Years(age, band);
        eyes ??= PortraitLife.EyesOf(bust, skin);
        PortraitLife.Note(own, new PortraitMeta(eyes, Color.Color8(hair.R, hair.G, hair.B), seed, greyByYears ? grey : 0f, lines)
        {
            Scar = scar,
            LostEye = lostEye,
            Departed = departed,
            Fabric = greyByYears ? BankBustFabric(bust, eyes) : null,
        });
        return own;
    }

    internal static Rect2? BankBustFabric(Texture2D bust, EyeBand? eyes)
    {
        // A banked half-body bust shows the garment in its bottom fifth. Leave a margin beneath the face.
        int top = Math.Max(64, eyes is { } band ? band.Y + band.H + 18 : 64);
        return bust.GetSize() == new Vector2(64f, 80f) && top <= 72
            ? new Rect2(8f, top, 48f, 79 - top)
            : null;
    }

    private static readonly Dictionary<string, PortraitBank?> Banks = new();
    private static readonly Dictionary<(string, int), Color?> Cloths = new();

    /// <summary>
    /// What a person's portrait shows, for drawing the rest of them to match (their chibi): hair style, hair and skin
    /// colour, beard and the main colour of their clothes. Grown people with a painted bust take it from that bust; everyone
    /// else from their genes (cloth unknown).
    /// </summary>
    public static PortraitLook? LookOf(CampaignWorld world, Character? person)
    {
        if (person is null || Book is not { } book)
        {
            return null;
        }

        FaceSubject subject = FaceSubjects.Of(world, person);
        FaceChoice choice = FaceComposer.Choose(book, subject);
        if (subject.Age >= FaceComposer.AdultAge && PaintedRank(world, person) < 0
            && BankPick(person.Culture.Name, choice, FaceAge(person, subject.Age, world.DaysPerYear), FaceBank.SeedOf(person.Looks)) is { } pick)
        {
            BankPiece piece = pick.Bank.Pieces[pick.Index];
            // the chibi's hair greys with the years as the portrait's does
            float grey = PortraitLife.Years(subject.Age, piece.Age).Grey * 0.85f;
            Rgb hair = new((byte)(piece.HairColour.R + (204 - piece.HairColour.R) * grey), (byte)(piece.HairColour.G + (204 - piece.HairColour.G) * grey),
                (byte)(piece.HairColour.B + (210 - piece.HairColour.B) * grey));
            return new PortraitLook(piece.Hair, piece.Skin, hair, ClothOf(person.Culture.Name, pick.Index, piece, pick.Bank), piece.Beard);
        }

        return new PortraitLook(choice.Hair, choice.Skin, choice.HairColour, null, choice.Beard);
    }

    /// <summary>
    /// The commonest well-coloured paint of a bust's lower quarter (its robe or armour), or null when it is all greys.
    /// </summary>
    private static Color? ClothOf(string cultureKey, int index, BankPiece piece, PortraitBank bank)
    {
        if (Cloths.TryGetValue((cultureKey, index), out Color? known))
        {
            return known;
        }

        if (bank.SourceImage() is not { } atlas)
        {
            return null;
        }

        var buckets = new Dictionary<int, (int Count, float R, float G, float B)>();
        for (int y = piece.Y + piece.H * 3 / 4; y < piece.Y + piece.H; y++)
        {
            for (int x = piece.X; x < piece.X + piece.W; x++)
            {
                Color c = atlas.GetPixel(x, y);
                float max = Math.Max(c.R, Math.Max(c.G, c.B));
                float min = Math.Min(c.R, Math.Min(c.G, c.B));
                if (c.A < 0.5f || max < 0.2f || max > 0.95f || (max - min) / max < 0.3f)
                {
                    continue;
                }

                int key = ((int)(c.R * 7) << 6) | ((int)(c.G * 7) << 3) | (int)(c.B * 7);
                buckets.TryGetValue(key, out var b);
                buckets[key] = (b.Count + 1, b.R + c.R, b.G + c.G, b.B + c.B);
            }
        }

        Color? cloth = null;
        if (buckets.Count > 0)
        {
            var best = buckets.OrderByDescending(b => b.Value.Count).ThenBy(b => b.Key).First().Value;
            if (best.Count >= 12)
            {
                cloth = new Color(best.R / best.Count, best.G / best.Count, best.B / best.Count);
            }
        }

        Cloths[(cultureKey, index)] = cloth;
        return cloth;
    }

    /// <summary>The culture's bank (loaded once) and the index of the bust that best fits a look, or null.</summary>
    private static (PortraitBank Bank, int Index)? BankPick(string cultureKey, FaceChoice choice, int age, int seed)
    {
        if (LoadBank(cultureKey) is not { } found)
        {
            return null;
        }

        int index = FaceBank.Best(found.Pieces, choice, age, seed);
        return index < 0 ? null : (found, index);
    }

    /// <summary>The culture's bank manifest, loaded once, or null when it has none.</summary>
    private static PortraitBank? LoadBank(string cultureKey)
    {
        if (Book is not { } book)
        {
            return null;
        }

        if (!Banks.TryGetValue(cultureKey, out PortraitBank? bank))
        {
            string path = $"res://assets/portraits/hf/bank_{cultureKey}.webp";
            string json = $"res://assets/portraits/hf/bank_{cultureKey}.json";
            bank = Godot.FileAccess.FileExists(path) && Godot.FileAccess.FileExists(json)
                ? new PortraitBank(path, FaceBank.Parse(Godot.FileAccess.GetFileAsString(json), book))
                : null;
            Banks[cultureKey] = bank;
        }

        return bank;
    }

    private sealed class PortraitBank(string path, List<BankPiece> pieces)
    {
        // Source rows have an 80px tile and a 1px gutter. Keep nearby portraits on the same texture.
        private const int PageHeight = 2 * (80 + 1);
        private readonly Dictionary<int, AtlasTexture> _frames = new();
        private readonly Dictionary<(int Top, int Bottom), ImageTexture> _pages = new();
        private Image? _image;
        private bool _decoded;

        public List<BankPiece> Pieces { get; } = pieces;

        public Image? SourceImage()
        {
            if (!_decoded)
            {
                _decoded = true;
                var image = new Image();
                Error error = image.LoadWebpFromBuffer(Godot.FileAccess.GetFileAsBytes(path));
                if (error == Error.Ok && !image.IsEmpty())
                {
                    _image = image;
                }
                else
                {
                    image.Dispose();
                    GD.PushError($"Could not decode portrait bank {path}: {error}");
                }
            }

            return _image;
        }

        public Texture2D? Frame(int index)
        {
            if (index < 0 || index >= Pieces.Count)
            {
                return null;
            }

            if (_frames.TryGetValue(index, out AtlasTexture? frame))
            {
                return frame;
            }

            if (SourceImage() is not { } source)
            {
                return null;
            }

            BankPiece piece = Pieces[index];
            int pageStart = piece.Y / PageHeight * PageHeight;
            // Preserve the original neighbouring texels for the gallery strip's linear filtering.
            int top = Math.Max(0, pageStart - 1);
            int bottom = Math.Min(source.GetHeight(), Math.Max(pageStart + PageHeight, piece.Y + piece.H) + 1);
            if (!_pages.TryGetValue((top, bottom), out ImageTexture? page))
            {
                Image image = source.GetRegion(new Rect2I(0, top, source.GetWidth(), bottom - top));
                page = ImageTexture.CreateFromImage(image);
                PortraitLife.KeepImage(page, image);
                _pages.Add((top, bottom), page);
            }

            frame = new AtlasTexture { Atlas = page, Region = new Rect2(piece.X, piece.Y - top, piece.W, piece.H) };
            _frames.Add(index, frame);
            return frame;
        }
    }

    /// <summary>The face of a person by id, or null.</summary>
    public static Texture2D? Of(CampaignWorld world, int personId) =>
        personId < 0 ? null : Of(world, world.CharacterById(personId));

    private const int PaintedPerSex = 4;
    private static readonly ConditionalWeakTable<CampaignWorld, PaintedFounders> Painted = new();

    private sealed class PaintedFounders
    {
        public int PeopleCount = -1;
        public readonly Dictionary<int, int> Rank = new();
    }

    /// <summary>Which of the culture's painted busts a person wears (0-3), or -1 for a face from the genes.</summary>
    internal static int PaintedRank(CampaignWorld world, Character person)
    {
        PaintedFounders founders = Painted.GetOrCreateValue(world);
        int count = world.People.Count;
        if (founders.PeopleCount != count)
        {
            founders.PeopleCount = count;
            founders.Rank.Clear();
            var taken = new Dictionary<(string, Sex), int>();
            foreach (Character c in world.People.OrderBy(c => c.Id))
            {
                if (c.Father >= 0 || c.Mother >= 0 || world.IsHero(c.Id))
                {
                    continue;
                }

                var slot = (c.Culture.Value, c.Sex);
                int used = taken.GetValueOrDefault(slot);
                if (used < PaintedPerSex)
                {
                    founders.Rank[c.Id] = used;
                    taken[slot] = used + 1;
                }
            }
        }

        return founders.Rank.GetValueOrDefault(person.Id, -1);
    }

    public static ImageTexture? Of(FaceSubject subject)
    {
        FaceBook? book = Book;
        if (book is null)
        {
            return null;
        }

        FaceChoice choice = FaceComposer.Choose(book, subject);
        string key = choice.Key;
        if (Cache.TryGetValue(key, out ImageTexture? cached))
        {
            return cached;
        }

        if (Cache.Count >= MaxCached)
        {
            Cache.Clear();
            Busts.Clear();
        }

        byte[] rgba = FaceComposer.Compose(book, choice);
        (int size, int height) = FaceComposer.SizeOf(book, choice);
        Image image = Image.CreateFromData(size, height, false, Image.Format.Rgba8, rgba);
        ImageTexture texture = ImageTexture.CreateFromImage(image);
        PortraitLife.KeepImage(texture, image);
        Cache[key] = texture;
        if (size > book.Size)
        {
            Busts.Add(texture);
        }

        return texture;
    }

    /// <summary>
    /// The picture as it should fill a frame of the given size: a grown person's bust in a small frame shows the face
    /// close up at its own pixel size (brow to chin) instead of shrinking the whole bust; anything else as it is.
    /// </summary>
    public static Texture2D? Fit(Texture2D? picture, int size)
    {
        if (picture is null || !Busts.Contains(picture) || picture.GetWidth() < size * 2)
        {
            return picture;
        }

        return CropBust(picture, picture.GetWidth() / 2, eyeLine: 0.4f);
    }

    /// <summary>Uses the same head-and-shoulders framing for a living bust as for the square hero illustration.</summary>
    internal static Texture2D? ForHud(Texture2D? picture)
    {
        if (picture is null || picture.GetHeight() <= picture.GetWidth())
        {
            return picture;
        }

        (Rect2I bounds, Rect2I crown) = PortraitLife.VisibleBounds(picture);
        if (!bounds.HasArea())
        {
            return picture;
        }
        int width = picture.GetWidth();
        int edge = Math.Clamp(Math.Max(bounds.Size.Y, crown.Size.X), width * 2 / 3, width);
        return CropBust(picture, edge, eyeLine: 0.40f, bounds: bounds, crown: crown);
    }

    private static Texture2D CropBust(Texture2D picture, int edge, float eyeLine, Rect2I? bounds = null, Rect2I crown = default)
    {
        int width = picture.GetWidth();
        int height = picture.GetHeight();
        PortraitMeta? meta = PortraitLife.MetaOf(picture);
        EyeBand? eyes = meta?.Eyes;
        int center = bounds is { } opaque ? opaque.GetCenter().X : width / 2;
        int x = eyes is { } band ? band.X + (band.W - edge) / 2 : center - edge / 2;
        int y = eyes is { } detected ? detected.Y - (int)(edge * eyeLine) : height * 7 / 40;
        if (crown.HasArea())
        {
            x = Math.Clamp(x, crown.End.X - edge, crown.Position.X);
        }
        if (bounds is { } visible)
        {
            // Keep all headwear and hair above the eyes, with a small margin.
            y = eyes is not null ? Math.Min(y, visible.Position.Y - 2) : visible.Position.Y - 2;
        }
        var origin = new Vector2(Math.Clamp(x, 0, width - edge), Math.Clamp(y, 0, height - edge));
        (Texture2D atlas, Rect2 region) = PortraitLife.Root(picture);
        var crop = new AtlasTexture { Atlas = atlas, Region = new Rect2(region.Position + origin, new Vector2(edge, edge)), FilterClip = true };
        if (meta is not null)
        {
            if (eyes is { } eye)
            {
                eyes = eye with { X = eye.X - (int)origin.X, Y = eye.Y - (int)origin.Y,
                    MouthX = eye.MouthX - (int)origin.X, MouthY = eye.MouthY - (int)origin.Y };
            }

            PortraitLife.Note(crop, meta with { Eyes = eyes, Fabric = null });
        }

        return crop;
    }

    /// <summary>
    /// The face of the general on a battle side when the battle was opened from the campaign (side 0 is on the left),
    /// else the culture's painted general.
    /// </summary>
    public static Texture2D? BattleSide(int side, Hanul.Sim.Content.ContentId culture)
    {
        if (CampaignHandoff.Active && CampaignHandoff.Run is { } run && CampaignHandoff.Battle is { } battle)
        {
            bool left = side == 0;
            int armyId = left == CampaignHandoff.ArmyBOnLeft ? battle.ArmyB : battle.ArmyA;
            Army? army = run.World.ArmyById(armyId);
            return (army is { General: >= 0 }
                ? PortraitArt.StoryHero(run.World, run.World.CharacterById(army.General), run.HeroId, 128)
                : null) ?? General(run.World, army, culture);
        }

        return (culture.Value switch
        {
            "core:culture/hanmoe" => PortraitArt.Hero(culture.Name, woman: false, size: 128),
            "core:culture/haein_tidecourt" or "core:culture/seorihol" => PortraitArt.Hero(culture.Name, woman: true, size: 128),
            "core:culture/barga_clans" => PortraitArt.People(Hanul.Sim.Content.ContentId.Parse("core:people/barga"), 128),
            "core:culture/moraeiri_pack" => PortraitArt.People(Hanul.Sim.Content.ContentId.Parse("core:people/moraeiri"), 128),
            "core:culture/dolme_deephold" => PortraitArt.People(Hanul.Sim.Content.ContentId.Parse("core:people/dolme"), 128),
            "core:culture/solbaram_greatwood" => PortraitArt.People(Hanul.Sim.Content.ContentId.Parse("core:people/solbaram"), 128),
            "core:culture/yeoubi_markets" => PortraitArt.People(Hanul.Sim.Content.ContentId.Parse("core:people/yeoubi"), 128),
            "core:culture/garam_thrones" => PortraitArt.People(Hanul.Sim.Content.ContentId.Parse("core:people/garam"), 128),
            _ => null,
        }) ?? PortraitArt.General(culture, 64);
    }

    /// <summary>The face of the general leading a campaign army, falling back to the culture's painted general.</summary>
    public static Texture2D? General(CampaignWorld? world, Army? army, Hanul.Sim.Content.ContentId culture)
    {
        if (world is not null && army is not null && army.General >= 0 && Of(world, army.General) is { } face)
        {
            return face;
        }

        return PortraitArt.General(culture, 64);
    }
}

/// <summary>What a portrait shows that the rest of a person's art should match: hair style, colours, clothes, beard.</summary>
public sealed record PortraitLook(string Hair, Rgb Skin, Rgb HairColour, Color? Cloth, string Beard);
