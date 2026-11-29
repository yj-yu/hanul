using Godot;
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

    /// <summary>The portrait of a culture's general at 128 or 64 pixels a side, or null when none is bundled.</summary>
    public static ImageTexture? General(ContentId culture, int size) => Load($"{culture.Name}_general_{size}");

    /// <summary>The portrait of one of the peoples (맥겨레) at 128 or 64 pixels a side, or null when none is bundled.</summary>
    public static ImageTexture? People(ContentId people, int size) => Load($"people_{people.Name}_{size}");

    /// <summary>
    /// A painted hero portrait (the attractive adult heroes and heroines of tools/higgsfield, files
    /// hero_&lt;culture&gt;_&lt;f|m&gt;_&lt;size&gt;.png) for a culture or people key, or null when that one is not bundled.
    /// </summary>
    public static ImageTexture? Hero(string cultureKey, bool woman, int size) => Load($"hero_{cultureKey}_{(woman ? "f" : "m")}_{size}");

    /// <summary>
    /// The painted portrait for the played hero and their named companions (the people the story follows), by culture
    /// and sex; null for anyone else or when the culture has none, so callers fall back to the genetic face.
    /// </summary>
    public static ImageTexture? StoryHero(Hanul.Sim.Campaign.CampaignWorld world, Hanul.Sim.Campaign.People.Character? person, int playedHero, int size)
    {
        ArgumentNullException.ThrowIfNull(world);
        if (person is null || playedHero < 0 || !person.IsAdultAt(world.Day, world.DaysPerYear))
        {
            return null;
        }

        bool follows = person.Id == playedHero || (person.Post == Hanul.Sim.Campaign.People.CharacterPost.Companion && person.Follows == playedHero);
        return follows ? Hero(person.Culture.Name, person.Sex == Hanul.Sim.Campaign.People.Sex.Female, size) : null;
    }

    /// <summary>
    /// The same hero as a 64x80 half-body bust, the frame of the procedural FaceArt busts, so both can sit side by side.
    /// </summary>
    public static ImageTexture? HeroBust(string cultureKey, bool woman) => Load($"hero_{cultureKey}_{(woman ? "f" : "m")}_64x80");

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
            }
            else
            {
                GD.PushError($"Could not decode portrait {path}: {error}");
            }
        }

        Cache[key] = texture;
        return texture;
    }

    /// <summary>A framed portrait control: the picture with a two-pixel border in the given colour.</summary>
    public static Control Framed(Texture2D? portrait, int size, Color border, Vector2 position)
    {
        var frame = new Panel { Position = position, Size = new Vector2(size + 4, size + 4) };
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
            frame.AddChild(new TextureRect
            {
                ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
                Texture = portrait,
                Position = new Vector2(2, 2),
                Size = new Vector2(size, size),
                StretchMode = TextureRect.StretchModeEnum.Scale,
                TextureFilter = CanvasItem.TextureFilterEnum.Nearest,
            });
        }

        return frame;
    }
}
