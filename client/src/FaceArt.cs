using Godot;
using Hanul.Client.Campaign;
using Hanul.Shared.Faces;
using Hanul.Sim.Campaign;
using Hanul.Sim.Campaign.People;

namespace Hanul.Client;

/// <summary>
/// Portraits composed from a person's face genome (용모) with the painted parts in assets/faces: kin look alike and
/// no two strangers share a face. Pictures are 32 pixels a side, cached by what they show, and drawn scaled up with
/// nearest filtering so the pixels stay crisp at 64 and 128.
/// </summary>
public static class FaceArt
{
    private const string BookPath = "res://assets/faces/faces.json";
    private const int MaxCached = 512;

    private static readonly Dictionary<string, ImageTexture> Cache = new();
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

    /// <summary>The face of a person of the campaign world, or null when no face parts are bundled.</summary>
    public static ImageTexture? Of(CampaignWorld world, Character? person) =>
        person is null ? null : Of(FaceSubjects.Of(world, person));

    /// <summary>The face of a person by id, or null.</summary>
    public static ImageTexture? Of(CampaignWorld world, int personId) =>
        personId < 0 ? null : Of(world, world.CharacterById(personId));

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
        }

        byte[] rgba = FaceComposer.Compose(book, choice);
        Image image = Image.CreateFromData(book.Size, book.Size, false, Image.Format.Rgba8, rgba);
        ImageTexture texture = ImageTexture.CreateFromImage(image);
        Cache[key] = texture;
        return texture;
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
