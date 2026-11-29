using Hanul.Sim.Content;

namespace Hanul.SpriteGen;

/// <summary>Maps role characters to colours for one culture or people: its palette and skin, plus fixed metal and wood tones.</summary>
public sealed class SpritePalette
{
    private const string Roles = ".ksSbBdcChHmMwWleoOLREpuUnNgyY";
    private readonly Dictionary<char, Rgba> _colors = new();

    private SpritePalette()
    {
    }

    public static bool IsRole(char c) => Roles.Contains(c, StringComparison.Ordinal);

    /// <summary>The skin every human culture shares; peoples bring their own.</summary>
    public static readonly Rgba HumanSkin = new(232, 185, 138, 255);

    public static SpritePalette For(Culture culture, MountCoat coat)
    {
        ArgumentNullException.ThrowIfNull(culture);
        return For(culture.Palette, HumanSkin, coat);
    }

    public static SpritePalette For(Folk people, MountCoat coat)
    {
        ArgumentNullException.ThrowIfNull(people);
        return For(people.Palette, Rgba.FromHex(people.Skin), coat);
    }

    public static SpritePalette For(Palette source, Rgba skin, MountCoat coat)
    {
        ArgumentNullException.ThrowIfNull(source);
        Rgba baseColor = Rgba.FromHex(source.Base);
        Rgba accent1 = Rgba.FromHex(source.Accent1);
        Rgba accent2 = Rgba.FromHex(source.Accent2);
        Rgba dark = Rgba.FromHex(source.Dark);
        Rgba light = Rgba.FromHex(source.Light);
        Rgba metal = new(184, 190, 196, 255);
        Rgba wood = new(139, 90, 43, 255);

        var p = new SpritePalette();
        p._colors['.'] = Rgba.Transparent;
        p._colors['k'] = dark.Shade(-0.55);
        p._colors['s'] = skin;
        p._colors['S'] = skin.Shade(-0.25);
        p._colors['b'] = baseColor;
        p._colors['B'] = baseColor.Shade(-0.3);
        p._colors['d'] = baseColor.Shade(0.3);
        p._colors['c'] = accent1;
        p._colors['C'] = accent1.Shade(-0.3);
        p._colors['h'] = accent2;
        p._colors['H'] = accent2.Shade(-0.3);
        p._colors['m'] = metal;
        p._colors['M'] = metal.Shade(-0.35);
        p._colors['w'] = wood;
        p._colors['W'] = wood.Shade(-0.3);
        p._colors['l'] = light;
        p._colors['e'] = dark.Shade(-0.7);
        p._colors['E'] = new Rgba(248, 248, 252, 255);
        p._colors['p'] = new Rgba((byte)(skin.R * 0.6 + 236 * 0.4), (byte)(skin.G * 0.6 + 110 * 0.4), (byte)(skin.B * 0.6 + 130 * 0.4), 255);
        p._colors['o'] = coat.Body;
        p._colors['O'] = coat.Body.Shade(-0.3);
        p._colors['L'] = baseColor.Shade(-0.3);
        p._colors['R'] = baseColor;

        // Townsfolk roles: undyed linen, hair (the culture's dark warmed towards brown), grey hair, straw.
        Rgba linen = new(226, 214, 186, 255);
        p._colors['u'] = linen;
        p._colors['U'] = linen.Shade(-0.22);
        Rgba hair = Rgba.Mix(dark, new Rgba(66, 44, 34, 255), 0.6);
        p._colors['n'] = hair;
        p._colors['N'] = hair.Shade(0.35);
        p._colors['g'] = new Rgba(206, 204, 200, 255);
        Rgba straw = new(214, 182, 104, 255);
        p._colors['y'] = straw;
        p._colors['Y'] = straw.Shade(-0.25);
        return p;
    }

    public Rgba this[char role] => _colors[role];
}

/// <summary>Coat colour of a mount part: the part's own <c>@coat</c> line when it has one, else a name table.</summary>
public readonly record struct MountCoat(Rgba Body)
{
    public static MountCoat ForMount(string? mount, PartLibrary? parts = null)
    {
        if (mount is not null && parts is not null && parts.Has(mount) && parts.Get(mount).Coat is Rgba coat)
        {
            return new MountCoat(coat);
        }

        return mount switch
        {
            "war_horse" => new MountCoat(new Rgba(74, 58, 50, 255)),
            "small_horse" => new MountCoat(new Rgba(139, 107, 74, 255)),
            _ => new MountCoat(new Rgba(120, 95, 70, 255)),
        };
    }
}
