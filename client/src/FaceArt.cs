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
        if (rank >= 0 && person.IsAdultAt(world.Day, world.DaysPerYear)
            && PortraitArt.CultureBust(person.Culture.Name, person.Sex != Sex.Male, rank) is { } painted)
        {
            Busts.Add(painted);
            return painted;
        }

        return Of(FaceSubjects.Of(world, person));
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
        return new AtlasTexture { Atlas = picture, Region = new Rect2(w / 4, w * 7 / 32, w / 2, w / 2) };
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
