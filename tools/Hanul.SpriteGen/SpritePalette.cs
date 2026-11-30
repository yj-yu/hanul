using Hanul.Sim.Content;

namespace Hanul.SpriteGen;

/// <summary>Maps role characters to colours for one culture or people: its palette and skin, plus fixed metal and wood tones.</summary>
public sealed class SpritePalette
{
    private const string Roles = ".ksSbBdcChHmMwWleoOLREpuUnNgyYfF";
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

    /// <summary>
    /// How many looks every soldier sheet carries, one row each, so a squad is not a line of twins: the client picks a
    /// soldier's row from their id.
    /// </summary>
    public const int Variants = 4;

    private static readonly Rgba[] HumanSkins =
    {
        HumanSkin, new(214, 160, 112, 255), new(242, 204, 166, 255), new(190, 134, 92, 255),
    };

    /// <summary>
    /// One of the soldier looks: another skin tone, the accents swapped (plume and sash change colour), and on two of
    /// the four an iron rather than a bright steel. Peoples keep their own skin, a shade lighter or darker.
    /// </summary>
    public static SpritePalette Variant(Culture culture, MountCoat coat, int variant) =>
        Variant(culture.Palette, HumanSkins[variant % HumanSkins.Length], coat, variant);

    public static SpritePalette Variant(Folk people, MountCoat coat, int variant)
    {
        Rgba skin = Rgba.FromHex(people.Skin);
        double[] steps = { 0, -0.08, 0.08, -0.14 };
        Rgba shifted = steps[variant % steps.Length] == 0 ? skin : skin.Ramp(steps[variant % steps.Length]);
        return Variant(people.Palette, shifted, coat, variant);
    }

    private static SpritePalette Variant(Palette source, Rgba skin, MountCoat coat, int variant)
    {
        bool swap = variant % 2 == 1;
        Palette palette = swap ? source with { Accent1 = source.Accent2, Accent2 = source.Accent1 } : source;
        SpritePalette p = For(palette, skin, coat);
        if (variant >= 2)
        {
            Rgba iron = new(150, 150, 162, 255);
            p._colors['m'] = iron;
            p._colors['M'] = iron.Ramp(-0.35);
        }

        return p;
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
        p._colors['S'] = skin.Ramp(-0.25);
        p._colors['b'] = baseColor;
        p._colors['B'] = baseColor.Ramp(-0.3);
        p._colors['d'] = baseColor.Ramp(0.3);
        p._colors['c'] = accent1;
        p._colors['C'] = accent1.Ramp(-0.3);
        p._colors['h'] = accent2;
        p._colors['H'] = accent2.Ramp(-0.3);
        p._colors['m'] = metal;
        p._colors['M'] = metal.Ramp(-0.35);
        p._colors['w'] = wood;
        p._colors['W'] = wood.Ramp(-0.3);
        p._colors['l'] = light;
        p._colors['e'] = dark.Shade(-0.7);
        p._colors['E'] = new Rgba(248, 248, 252, 255);
        p._colors['p'] = new Rgba((byte)(skin.R * 0.6 + 236 * 0.4), (byte)(skin.G * 0.6 + 110 * 0.4), (byte)(skin.B * 0.6 + 130 * 0.4), 255);
        p._colors['o'] = coat.Body;
        p._colors['O'] = coat.Body.Ramp(-0.3);
        p._colors['L'] = baseColor.Ramp(-0.3);
        p._colors['R'] = baseColor;

        // Townsfolk roles: undyed linen, hair (the culture's dark warmed towards brown), grey hair, straw.
        Rgba linen = new(226, 214, 186, 255);
        p._colors['u'] = linen;
        p._colors['U'] = linen.Ramp(-0.22);
        Rgba hair = Rgba.Mix(dark, new Rgba(66, 44, 34, 255), 0.6);
        p._colors['n'] = hair;
        p._colors['N'] = hair.Ramp(0.35);
        p._colors['g'] = new Rgba(206, 204, 200, 255);
        Rgba straw = new(214, 182, 104, 255);
        p._colors['y'] = straw;
        p._colors['Y'] = straw.Shade(-0.25);
        // Boots: dark leather, the far boot a step deeper; they swing with the legs.
        Rgba leather = Rgba.Mix(wood.Ramp(-0.3), dark, 0.45);
        p._colors['F'] = leather;
        p._colors['f'] = leather.Ramp(-0.25);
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
