using System.Text.Json;
using Godot;
using Hanul.Client.Campaign;
using Hanul.Client.Ui;
using Hanul.Sim.Content;

namespace Hanul.Client;

/// <summary>
/// The portraits under assets/portraits: one general per culture and one face per people, at 128 and 64 pixels,
/// loaded once and kept. A culture or people without a portrait gets null so panels can leave the frame empty.
/// </summary>
public static class PortraitArt
{
    private const string Root = "res://assets/portraits/";

    private static readonly Dictionary<string, ImageTexture?> Cache = new();
    private static readonly Dictionary<(string Culture, bool Woman), Texture2D> StoryFaces = new();

    /// <summary>The portrait of a culture's general at 128 or 64 pixels a side, or null when none is bundled.</summary>
    public static ImageTexture? General(ContentId culture, int size) => Load($"{culture.Name}_general_{size}");

    /// <summary>The portrait of one of the peoples (맥겨레) at 128 or 64 pixels a side, or null when none is bundled.</summary>
    public static ImageTexture? People(ContentId people, int size) => Load($"people_{people.Name}_{size}");

    /// <summary>
    /// A painted hero portrait (the attractive adult heroes and heroines of tools/higgsfield, files
    /// hero_&lt;culture&gt;_&lt;f|m&gt;_&lt;size&gt;.png) for a culture or people key, or null when that one is not bundled.
    /// </summary>
    public static ImageTexture? Hero(string cultureKey, bool woman, int size) => Load($"hero_{cultureKey}_{(woman ? "f" : "m")}_{size}");

    /// <summary>Resolves the same character painting for each campaign screen.</summary>
    public static Texture2D? ForCharacter(Hanul.Sim.Campaign.CampaignWorld world, Hanul.Sim.Campaign.People.Character? person,
        int playedHero, int size, bool bust = false) =>
        StoryHero(world, person, playedHero, size, bust) ?? FaceArt.Of(world, person);

    /// <summary>
    /// The painted portrait for an established hero and their named companions, by culture and sex. A hero created
    /// in the setup screen uses their selected looks through the genetic face resolver.
    /// </summary>
    public static Texture2D? StoryHero(Hanul.Sim.Campaign.CampaignWorld world, Hanul.Sim.Campaign.People.Character? person, int playedHero, int size, bool bust = false)
    {
        ArgumentNullException.ThrowIfNull(world);
        if (person is null || playedHero < 0 || person.Id == world.CreatedHero || !person.IsAdultAt(world.Day, world.DaysPerYear))
        {
            return null;
        }

        bool follows = person.Id == playedHero || (person.Post == Hanul.Sim.Campaign.People.CharacterPost.Companion && person.Follows == playedHero);
        if (!follows || (person.Id != playedHero && SharesHeroPortrait(world, person, playedHero)))
        {
            return null;
        }

        bool woman = person.Sex == Hanul.Sim.Campaign.People.Sex.Female;
        string culture = person.Culture.Name;
        if (HeroBust(culture, woman) is not { } original)
        {
            return Hero(culture, woman, size);
        }

        if (bust)
        {
            return original;
        }

        // Square frames crop the same painting used by tall frames. A screen change must not repaint its pixels.
        if (!StoryFaces.TryGetValue((culture, woman), out Texture2D? face))
        {
            face = original.GetSize() == new Vector2(64f, 80f)
                ? new AtlasTexture { Atlas = original, Region = new Rect2(0f, 0f, 64f, 64f), FilterClip = true }
                : FaceArt.ForHud(original) ?? original;
            StoryFaces[(culture, woman)] = face;
        }
        return face;
    }

    // One painted portrait per culture and sex: a companion keeps their genetic face when the hero or an earlier
    // companion already wears that portrait, so no two people of the party share a face.
    private static bool SharesHeroPortrait(Hanul.Sim.Campaign.CampaignWorld world, Hanul.Sim.Campaign.People.Character person, int playedHero)
    {
        foreach (Hanul.Sim.Campaign.People.Character other in world.People)
        {
            if (other.Id == person.Id || !other.IsAlive || other.Culture != person.Culture || other.Sex != person.Sex)
            {
                continue;
            }

            if (other.Id == playedHero || (other.Id < person.Id && other.Post == Hanul.Sim.Campaign.People.CharacterPost.Companion && other.Follows == playedHero))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>
    /// The same hero as a 64x80 half-body bust, the frame of the procedural FaceArt busts, so both can sit side by side.
    /// </summary>
    public static ImageTexture? HeroBust(string cultureKey, bool woman) => Load($"hero_{cultureKey}_{(woman ? "f" : "m")}_64x80");

    private static readonly Dictionary<string, AtlasTexture[]?> BustSheets = new();

    /// <summary>
    /// One of a culture's eight painted 64x80 busts (tools/higgsfield bust sheets, four women and four men), picked
    /// steadily by a seed such as a person id, or null when the culture has no sheet. Same frame as FaceArt busts.
    /// </summary>
    public static AtlasTexture? CultureBust(string cultureKey, bool woman, int seed)
    {
        AtlasTexture[]? sheet = BustSheet(cultureKey);
        if (sheet is null)
        {
            return null;
        }

        int pick = ((seed % 4) + 4) % 4;
        return sheet[(woman ? 0 : 4) + pick];
    }

    private static AtlasTexture[]? BustSheet(string cultureKey)
    {
        if (BustSheets.TryGetValue(cultureKey, out AtlasTexture[]? cached))
        {
            return cached;
        }

        AtlasTexture[]? result = null;
        ImageTexture? atlas = Load($"hf/busts_{cultureKey}");
        string jsonPath = $"{Root}hf/busts_{cultureKey}.json";
        if (atlas is not null && Godot.FileAccess.FileExists(jsonPath))
        {
            using JsonDocument doc = JsonDocument.Parse(Godot.FileAccess.GetFileAsString(jsonPath));
            JsonElement pieces = doc.RootElement.GetProperty("pieces");
            var frames = new AtlasTexture[8];
            bool complete = true;
            for (int i = 0; i < 8; i++)
            {
                string name = (i < 4 ? "f" : "m") + (i % 4);
                if (!pieces.TryGetProperty(name, out JsonElement piece))
                {
                    complete = false;
                    break;
                }

                frames[i] = new AtlasTexture
                {
                    Atlas = atlas,
                    Region = new Rect2(piece.GetProperty("x").GetInt32(), piece.GetProperty("y").GetInt32(),
                        piece.GetProperty("w").GetInt32(), piece.GetProperty("h").GetInt32()),
                };
            }

            result = complete ? frames : null;
        }

        BustSheets[cultureKey] = result;
        return result;
    }

    private static ImageTexture? Load(string key)
    {
        if (Cache.TryGetValue(key, out ImageTexture? cached))
        {
            return cached;
        }

        ImageTexture? texture = null;
        string path = Root + key + ".png";
        if (Godot.FileAccess.FileExists(path))
        {
            var image = new Image();
            Error error = image.LoadPngFromBuffer(Godot.FileAccess.GetFileAsBytes(path));
            if (error == Error.Ok)
            {
                texture = ImageTexture.CreateFromImage(image);
                if (key.StartsWith("hero_", StringComparison.Ordinal) && key.EndsWith("_64x80", StringComparison.Ordinal)
                    && image.GetSize() == new Vector2I(64, 80) && image.DetectAlpha() != Image.AlphaMode.None)
                {
                    int seed = key.Aggregate(0, (value, glyph) => (value * 31 + glyph) % 997);
                    PortraitLife.Note(texture, new PortraitMeta(null, Colors.Transparent, seed, 0f, 0f)
                    {
                        Fabric = new Rect2(8f, 56f, 48f, 23f),
                        UseOriginalLighting = true,
                    });
                }
            }
            else
            {
                GD.PushError($"Could not decode portrait {path}: {error}");
            }
        }

        Cache[key] = texture;
        return texture;
    }

    internal static Control BattleFrame(int side, ContentId culture, int size, Color trim, Vector2 at)
    {
        Texture2D? face = FaceArt.ForHud(FaceArt.BattleSide(side, culture));
        Control frame = Widgets.Portrait(face, size, trim, at, maxHeight: size, animate: false);
        if (CampaignHandoff.Run is { } campaign && CampaignHandoff.ArmyOnSide(side) is { General: >= 0 } army)
        {
            frame.TooltipText = campaign.PersonName(army.General);
            frame.MouseFilter = Control.MouseFilterEnum.Stop;
        }

        return frame;
    }

    /// <summary>The height a picture shown <paramref name="size"/> wide takes: taller than wide for a half-body bust.</summary>
    public static int HeightFor(Texture2D? picture, int size) =>
        picture is null || picture.GetHeight() <= picture.GetWidth() ? size : size * picture.GetHeight() / picture.GetWidth();

    public static Control Framed(Texture2D? portrait, int size, Color border, Vector2 position)
    {
        int high = HeightFor(portrait, size);
        var frame = new Panel { Position = position, Size = new Vector2(size + 4, high + 4) };
        // A rounded frame in the UI kit's ink with the side's colour as trim and a soft drop shadow.
        var style = new StyleBoxFlat
        {
            BgColor = new Color("#141120"),
            BorderColor = border,
            AntiAliasing = false,
            ShadowColor = new Color(0f, 0f, 0f, 0.45f),
            ShadowSize = 1,
            ShadowOffset = new Vector2(0, 2),
        };
        style.SetBorderWidthAll(2);
        style.SetCornerRadiusAll(3);
        frame.AddThemeStyleboxOverride("panel", style);
        if (portrait is not null)
        {
            var shown = new TextureRect
            {
                ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
                Texture = portrait,
                Position = new Vector2(2, 2),
                Size = new Vector2(size, high),
                StretchMode = TextureRect.StretchModeEnum.Scale,
                TextureFilter = CanvasItem.TextureFilterEnum.Nearest,
            };
            frame.AddChild(shown);
            PortraitLife.Attach(shown, portrait);
        }

        return frame;
    }
}
