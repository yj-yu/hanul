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
            return Living(painted, person, subject.Age, choice?.Skin ?? DefaultSkin, choice?.HairColour ?? DefaultHair, FaceBank.AgeBand(subject.Age), true);
        }

        if (subject.Age >= FaceComposer.AdultAge && choice is not null
            && BankPick(person.Culture.Name, choice, subject.Age, person.Id) is { } pick && pick.Frames[pick.Index] is { } frame)
        {
            Busts.Add(frame);
            BankPiece piece = pick.Pieces[pick.Index];
            return Living(frame, person, subject.Age, piece.Skin, piece.HairColour, piece.Age, true);
        }

        ImageTexture? composed = Of(subject);
        return composed is not null && choice is not null && Busts.Contains(composed)
            ? Living(composed, person, subject.Age, choice.Skin, choice.HairColour, "elder", false, FaceComposer.EyesOf(Book!, choice))
            : composed;
    }

    private static readonly Rgb DefaultSkin = new(232, 188, 144);
    private static readonly Rgb DefaultHair = new(74, 52, 40);
    private static readonly Dictionary<(int, Texture2D), AtlasTexture> Personal = new();

    /// <summary>
    /// A person's own handle on a shared bust, carrying what makes it live (their seed and years) so two people who
    /// share a bust still breathe and age apart.
    /// </summary>
    private static Texture2D Living(Texture2D bust, Character person, int age, Rgb skin, Rgb hair, string band, bool greyByYears, EyeBand? eyes = null)
    {
        if (!Personal.TryGetValue((person.Id, bust), out AtlasTexture? own))
        {
            if (Personal.Count >= MaxCached * 4)
            {
                Personal.Clear();
            }

            own = new AtlasTexture { Atlas = bust, Region = new Rect2(Vector2.Zero, bust.GetSize()) };
            Personal[(person.Id, bust)] = own;
            Busts.Add(own);
        }

        (float grey, float lines) = PortraitLife.Years(age, band);
        PortraitLife.Note(own, new PortraitMeta(eyes ?? PortraitLife.EyesOf(bust, skin), Color.Color8(hair.R, hair.G, hair.B), person.Id * 7919 + 13,
            greyByYears ? grey : 0f, lines));
        return own;
    }

    private static readonly Dictionary<string, (List<BankPiece> Pieces, AtlasTexture?[] Frames, Image Atlas)?> Banks = new();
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
            && BankPick(person.Culture.Name, choice, subject.Age, person.Id) is { } pick)
        {
            BankPiece piece = pick.Pieces[pick.Index];
            return new PortraitLook(piece.Hair, piece.Skin, piece.HairColour, ClothOf(person.Culture.Name, pick.Index, piece, pick.Atlas), piece.Beard);
        }

        return new PortraitLook(choice.Hair, choice.Skin, choice.HairColour, null, choice.Beard);
    }

    /// <summary>
    /// The commonest well-coloured paint of a bust's lower quarter (its robe or armour), or null when it is all greys.
    /// </summary>
    private static Color? ClothOf(string cultureKey, int index, BankPiece piece, Image atlas)
    {
        if (Cloths.TryGetValue((cultureKey, index), out Color? known))
        {
            return known;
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
    private static (List<BankPiece> Pieces, AtlasTexture?[] Frames, Image Atlas, int Index)? BankPick(string cultureKey, FaceChoice choice, int age, int seed)
    {
        if (Book is not { } book)
        {
            return null;
        }

        if (!Banks.TryGetValue(cultureKey, out var bank))
        {
            bank = null;
            string path = $"res://assets/portraits/hf/bank_{cultureKey}.webp";
            string json = $"res://assets/portraits/hf/bank_{cultureKey}.json";
            if (Godot.FileAccess.FileExists(path) && Godot.FileAccess.FileExists(json))
            {
                var image = new Image();
                image.LoadWebpFromBuffer(Godot.FileAccess.GetFileAsBytes(path));
                var atlas = ImageTexture.CreateFromImage(image);
                PortraitLife.KeepImage(atlas, image);
                List<BankPiece> pieces = FaceBank.Parse(Godot.FileAccess.GetFileAsString(json), book);
                var frames = new AtlasTexture?[pieces.Count];
                for (int i = 0; i < pieces.Count; i++)
                {
                    frames[i] = new AtlasTexture { Atlas = atlas, Region = new Rect2(pieces[i].X, pieces[i].Y, pieces[i].W, pieces[i].H) };
                }

                bank = (pieces, frames, image);
            }

            Banks[cultureKey] = bank;
        }

        if (bank is not { } found)
        {
            return null;
        }

        int index = FaceBank.Best(found.Pieces, choice, age, seed);
        return index < 0 ? null : (found.Pieces, found.Frames, found.Atlas, index);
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
    private static int PaintedRank(CampaignWorld world, Character person)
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

        int w = picture.GetWidth();
        var crop = new AtlasTexture { Atlas = picture, Region = new Rect2(w / 4, w * 7 / 32, w / 2, w / 2) };
        if (PortraitLife.MetaOf(picture) is { } meta)
        {
            PortraitLife.Note(crop, meta);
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
            return General(run.World, run.World.ArmyById(armyId), culture);
        }

        return PortraitArt.General(culture, 64);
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
