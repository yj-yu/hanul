using Hanul.Sim.Campaign.People;

namespace Hanul.Shared.Faces;

/// <summary>
/// Who a face belongs to, as the composer needs it: the genome, the culture's id and palette, sex and age, what the
/// person does (crown, armour, plain clothes), scars and the blood traits they show.
/// </summary>
public sealed record FaceSubject
{
    public required Looks Looks { get; init; }

    public required string Culture { get; init; }

    /// <summary>The culture's palette: base, accent 1, accent 2, dark and light, as #rrggbb.</summary>
    public required string[] Palette { get; init; }

    public bool Male { get; init; }

    public int Age { get; init; } = 30;

    public bool Ruler { get; init; }

    /// <summary>Wears armour: generals and captains of bands.</summary>
    public bool Armoured { get; init; }

    /// <summary>Wears plain clothes: drifters and prisoners.</summary>
    public bool Plain { get; init; }

    public bool LostEye { get; init; }

    public bool FaceScar { get; init; }

    /// <summary>Names of the blood traits the person shows (comely, radiant, homely, dragon_blood, spirit_eye, titan, frail, sickly, madness).</summary>
    public IReadOnlyCollection<string> Blood { get; init; } = Array.Empty<string>();
}

/// <summary>The parts and colours a face resolves to; its <see cref="Key"/> caches the composed picture.</summary>
public sealed record FaceChoice
{
    public required string Face { get; init; }

    public required string Ears { get; init; }

    public required string Eyes { get; init; }

    public required string Brows { get; init; }

    public required string Nose { get; init; }

    public required string Mouth { get; init; }

    public required string Hair { get; init; }

    public required string Beard { get; init; }

    public required string Mark { get; init; }

    public required string Trinket { get; init; }

    public required string Garb { get; init; }

    public string? Crown { get; init; }

    /// <summary>How a grown person holds their arms in a bust (crossed, a hand on a hilt …); "rest" draws nothing.</summary>
    public string Pose { get; init; } = "rest";

    public required string[] Features { get; init; }

    public required string[] Scars { get; init; }

    public required Rgb Skin { get; init; }

    public required Rgb HairColour { get; init; }

    public required Rgb EyeColour { get; init; }

    /// <summary>The right eye's colour when it differs (영안), else the same as <see cref="EyeColour"/>.</summary>
    public required Rgb OtherEye { get; init; }

    public bool SlitPupils { get; init; }

    public required Rgb[] Palette { get; init; }

    public Rgb? Vein { get; init; }

    public bool Glow { get; init; }

    /// <summary>Drawn as a grown person's bust (bust_ layers, <see cref="FaceBook.BustWidth"/> by <see cref="FaceBook.BustHeight"/>) rather than a child's round face.</summary>
    public bool Adult { get; init; }

    public bool Female { get; init; }

    public string Key => string.Join("|", Face, Ears, Eyes, Brows, Nose, Mouth, Hair, Beard, Mark, Trinket, Garb, Crown ?? "-", Pose,
        string.Join(",", Features), string.Join(",", Scars), Skin, HairColour, EyeColour, OtherEye, SlitPupils, string.Join(",", Palette.Select(p => p.ToString())), Vein?.ToString() ?? "-", Glow, Adult, Female);
}

/// <summary>An opaque colour, mixed with whole numbers.</summary>
public readonly record struct Rgb(byte R, byte G, byte B)
{
    public static Rgb Hex(string hex)
    {
        string h = hex.TrimStart('#');
        if (h.Length < 6)
        {
            return new Rgb(0, 0, 0);
        }

        return new Rgb(Convert.ToByte(h[..2], 16), Convert.ToByte(h[2..4], 16), Convert.ToByte(h[4..6], 16));
    }

    /// <summary>This colour moved toward <paramref name="other"/> by <paramref name="percent"/> of the way.</summary>
    public Rgb Mix(Rgb other, int percent)
    {
        percent = Math.Clamp(percent, 0, 100);
        return new Rgb(
            (byte)(R + (other.R - R) * percent / 100),
            (byte)(G + (other.G - G) * percent / 100),
            (byte)(B + (other.B - B) * percent / 100));
    }

    public override string ToString() => $"{R:X2}{G:X2}{B:X2}";
}

/// <summary>
/// Turns a person into a portrait (a child's 32-pixel round face or a grown person's 64-pixel bust): picks parts from the culture's pools by the variants the look genes show,
/// lets age, scars, rank and blood change what is drawn, and layers the parts over a backdrop in the culture's colours.
/// </summary>
public static class FaceComposer
{
    private static readonly Rgb Black = new(24, 18, 26);
    private static readonly Rgb White = new(255, 255, 255);
    private static readonly Rgb Grey = new(200, 200, 206);

    /// <summary>The age from which a person is drawn with the grown parts.</summary>
    public const int AdultAge = 15;

    private static readonly string[] SkinFeatures = { "stone", "veins", "scales", "gills", "frost" };
    private static readonly string[] FineGarbs = { "wrap", "layered", "robe", "sash", "drape", "mantle", "cloak" };
    private static readonly string[] ArmedPoses = { "hilt", "crossed", "spear", "hilt", "rest", "spear" };
    private static readonly string[] MalePoses = { "crossed", "hilt", "rest", "heart", "clasped", "spear", "scroll" };
    private static readonly string[] FemalePoses = { "clasped", "heart", "fan", "rest", "crossed", "scroll", "fan", "hilt" };

    /// <summary>The pool a gene's variants map into for a culture and sex (empty for a gene no pool picks).</summary>
    public static string[] Pool(FaceStyle style, LookGene gene, bool male) => gene switch
    {
        LookGene.Skin => style.Skins,
        LookGene.HairColour => style.HairColours,
        LookGene.EyeColour => style.EyeColours,
        LookGene.Face => style.Faces,
        LookGene.Eyes => style.Eyes,
        LookGene.Brows => style.Brows,
        LookGene.Nose => style.Noses,
        LookGene.Mouth => style.Mouths,
        LookGene.Hair => male ? style.HairMen : style.HairWomen,
        LookGene.Beard => style.Beards,
        LookGene.Mark => style.Marks,
        LookGene.Trinket => style.Trinkets,
        _ => Array.Empty<string>(),
    };

    /// <summary>The pool entry a variant shows: skin reads the ramp in order, every other gene wraps around its pool.</summary>
    public static int Index(LookGene gene, int variant, int poolLength)
    {
        if (poolLength <= 0)
        {
            return 0;
        }

        return gene == LookGene.Skin ? Math.Min(poolLength - 1, variant * poolLength / Looks.VariantCount) : variant % poolLength;
    }

    /// <summary>A variant that shows pool entry <paramref name="index"/>, for a player picking a hero's face.</summary>
    public static int VariantFor(LookGene gene, int index, int poolLength)
    {
        if (poolLength <= 0)
        {
            return 0;
        }

        index = Math.Clamp(index, 0, poolLength - 1);
        return gene == LookGene.Skin ? (index * Looks.VariantCount + poolLength - 1) / poolLength : index;
    }

    public static FaceChoice Choose(FaceBook book, FaceSubject subject)
    {
        ArgumentNullException.ThrowIfNull(book);
        ArgumentNullException.ThrowIfNull(subject);
        FaceStyle style = book.Style(subject.Culture);
        Looks looks = subject.Looks;
        string Pick(LookGene gene, string fallback)
        {
            string[] pool = Pool(style, gene, subject.Male);
            return pool.Length == 0 ? fallback : pool[Index(gene, looks.Shown(gene), pool.Length)];
        }

        bool Shows(string blood) => subject.Blood.Contains(blood);
        int age = subject.Age;
        bool child = age < 14;

        string faceShape = Shows("titan") ? "broad" : child ? "round" : Pick(LookGene.Face, "round");
        string hair = Pick(LookGene.Hair, "short");
        // Some men lose their hair as the years pass; who does is in the blood too.
        if (subject.Male && age >= 55 && looks.Hidden(LookGene.Hair) % 3 == 0 && hair != "crest")
        {
            hair = "bald";
        }

        string beard = "none";
        if (subject.Male && age >= 17)
        {
            beard = Pick(LookGene.Beard, "none");
            if (age < 21 && beard is not ("none" or "stubble" or "moustache"))
            {
                beard = "stubble";
            }
        }

        var scars = new List<string>();
        if (age >= 45)
        {
            scars.Add("wrinkles");
        }

        if (Shows("homely") || Shows("sickly") || Shows("madness") || Shows("frail"))
        {
            scars.Add("shadows");
        }

        if (Shows("comely") || Shows("radiant"))
        {
            scars.Add("sparkle");
        }

        if (subject.FaceScar)
        {
            scars.Add("face_scar");
        }

        if (subject.LostEye)
        {
            scars.Add("eyepatch");
        }

        string mark = Pick(LookGene.Mark, "none");
        if (mark == "none" && (Shows("radiant") || (Shows("comely") && looks.Hidden(LookGene.Mark) % 2 == 0)))
        {
            mark = "rosy";
        }

        Rgb skin = Rgb.Hex(Pick(LookGene.Skin, "#E8BC90"));
        if (Shows("frail") || Shows("sickly"))
        {
            skin = skin.Mix(new Rgb(232, 228, 228), 25);
        }

        Rgb hairColour = Rgb.Hex(book.HairColour(Pick(LookGene.HairColour, "darkbrown")));
        if (age >= 50)
        {
            hairColour = hairColour.Mix(Grey, Math.Min(85, (age - 50) * 4 + 15));
        }

        Rgb eye = Rgb.Hex(book.EyeColour(Pick(LookGene.EyeColour, "dark")));
        Rgb other = eye;
        if (Shows("dragon_blood"))
        {
            eye = Rgb.Hex(book.EyeColour("gold"));
            other = eye;
        }

        if (Shows("spirit_eye"))
        {
            other = Rgb.Hex(book.EyeColour("ice"));
        }

        string? crown = null;
        if (subject.Ruler && !child)
        {
            crown = subject.Male ? style.Crown : style.QueenCrown;
        }

        string garb = subject.Armoured ? style.Armour : subject.Plain ? style.Plain : style.Garb;
        // Clothes vary from person to person: half wear their people's usual cut and the rest another fine cut, and
        // the cloth is dyed lighter, darker or in the accent colour, so a court is not a row of uniforms.
        int taste = looks.Hidden(LookGene.Trinket) + looks.Hidden(LookGene.Mark) * 7;
        if (!child && !subject.Armoured && !subject.Plain && taste % 10 >= 5)
        {
            garb = FineGarbs[(taste / 10) % FineGarbs.Length];
        }

        Rgb[] palette = subject.Palette.Select(Rgb.Hex).ToArray();
        if (!child && palette.Length >= 3)
        {
            switch ((taste / 3) % 5)
            {
                case 1:
                    (palette[0], palette[2]) = (palette[2], palette[0]);
                    break;
                case 2:
                    palette[0] = palette[0].Mix(White, 22);
                    break;
                case 3:
                    palette[0] = palette[0].Mix(Black, 24);
                    break;
                case 4:
                    (palette[0], palette[1]) = (palette[1].Mix(Black, 12), palette[0]);
                    break;
            }
        }
        // The bearing is in the blood like the face: some stand with folded arms, some with a hand on the hilt.
        string[] poses = subject.Armoured ? ArmedPoses : subject.Male ? MalePoses : FemalePoses;
        string pose = poses[(looks.Hidden(LookGene.Face) + looks.Hidden(LookGene.Brows) * 3) % poses.Length];
        return new FaceChoice
        {
            Face = faceShape,
            Ears = style.Ears,
            Eyes = Pick(LookGene.Eyes, "round"),
            Brows = Pick(LookGene.Brows, "thin"),
            Nose = Pick(LookGene.Nose, "dot"),
            Mouth = Pick(LookGene.Mouth, "small"),
            Hair = hair,
            Beard = beard,
            Mark = mark,
            Trinket = child ? "none" : Pick(LookGene.Trinket, "none"),
            Garb = garb,
            Crown = crown,
            Pose = pose,
            Features = style.Features,
            Scars = scars.ToArray(),
            Skin = skin,
            HairColour = hairColour,
            EyeColour = eye,
            OtherEye = other,
            SlitPupils = Shows("dragon_blood"),
            Palette = palette,
            Vein = style.Vein is { } vein ? Rgb.Hex(vein) : null,
            Glow = Shows("radiant") || Shows("dragon_blood"),
            Adult = age >= AdultAge,
            Female = !subject.Male,
        };
    }

    /// <summary>
    /// Where a composed face's eyes and mouth are drawn (the parts' painted pixels), for a portrait to blink and speak;
    /// null when the eyes part is missing.
    /// </summary>
    public static EyeBand? EyesOf(FaceBook book, FaceChoice choice)
    {
        ArgumentNullException.ThrowIfNull(book);
        ArgumentNullException.ThrowIfNull(choice);
        (int X, int Y, int W, int H)? eyes = Painted(book, choice, "eyes", choice.Eyes);
        if (eyes is not { } e)
        {
            return null;
        }

        // A blink closes at most the lower three rows of the part (the open eye under its brow line); the mouth opens
        // under the lowest row of the mouth part.
        (int X, int Y, int W, int H)? mouth = Painted(book, choice, "mouth", choice.Mouth);
        return new EyeBand(e.X, Math.Max(e.Y, e.Y + e.H - 3), e.W, Math.Min(3, e.H), choice.Skin)
        {
            MouthX = mouth?.X ?? 0,
            MouthY = mouth is { } m ? m.Y + m.H - 1 : 0,
            MouthW = mouth?.W ?? 0,
        };
    }

    /// <summary>The box of a part's painted pixels as the composer places it, or null when the part is missing.</summary>
    private static (int X, int Y, int W, int H)? Painted(FaceBook book, FaceChoice choice, string layer, string? name)
    {
        if (name is null || name == "none")
        {
            return null;
        }

        bool bust = Bust(book, choice);
        FacePart? part = !bust ? book.Part(layer, name)
            : (choice.Female ? book.Part("bust_f_" + layer, name) : null) ?? book.Part("bust_" + layer, name);
        if (part is null)
        {
            return null;
        }

        int x0 = int.MaxValue;
        int y0 = int.MaxValue;
        int x1 = -1;
        int y1 = -1;
        for (int dy = 0; dy < part.Rows.Length; dy++)
        {
            string row = part.Rows[dy];
            for (int dx = 0; dx < row.Length; dx++)
            {
                if (row[dx] is '.' or '_')
                {
                    continue;
                }

                x0 = Math.Min(x0, part.X + dx);
                x1 = Math.Max(x1, part.X + dx);
                y0 = Math.Min(y0, part.Y + dy);
                y1 = Math.Max(y1, part.Y + dy);
            }
        }

        return x1 < 0 ? null : (x0, y0, x1 - x0 + 1, y1 - y0 + 1);
    }

    /// <summary>The face as RGBA bytes, <see cref="SizeOf"/> pixels wide and high, row by row.</summary>
    public static byte[] Compose(FaceBook book, FaceSubject subject) => Compose(book, Choose(book, subject));

    /// <summary>The size of the composed picture: a grown person's half-body bust when the book has busts, else the square face.</summary>
    public static (int Width, int Height) SizeOf(FaceBook book, FaceChoice choice) =>
        Bust(book, choice) ? (book.BustWidth, book.BustHeight) : (book.Size, book.Size);

    private static bool Bust(FaceBook book, FaceChoice choice) => choice.Adult && book.BustWidth > 0;

    public static byte[] Compose(FaceBook book, FaceChoice choice)
    {
        ArgumentNullException.ThrowIfNull(book);
        ArgumentNullException.ThrowIfNull(choice);
        bool bust = Bust(book, choice);
        (int size, int height) = SizeOf(book, choice);
        var pixels = new Rgb?[size * height];
        Backdrop(pixels, size, height, choice);
        var ground = (Rgb?[])pixels.Clone();

        Rgb[] pal = choice.Palette.Length >= 5 ? choice.Palette : new[] { new Rgb(120, 110, 100), new Rgb(200, 160, 80), new Rgb(140, 60, 50), new Rgb(40, 34, 40), new Rgb(230, 222, 210) };
        Rgb skin = choice.Skin;
        Rgb hair = choice.HairColour;
        Rgb warmShadow = new(96, 44, 56);
        Rgb ink = new(40, 22, 30);
        Rgb clothDark = pal[3].Mix(Black, 20);

        Rgb? Colour(char role, int x)
        {
            Rgb iris = x >= size / 2 ? choice.OtherEye : choice.EyeColour;
            return role switch
            {
                's' => skin,
                'S' => skin.Mix(warmShadow, 24),
                'o' => skin.Mix(warmShadow, 44),
                'n' => skin.Mix(White, 22),
                'k' => skin.Mix(ink, bust ? 56 : 64),
                'p' => skin.Mix(new Rgb(240, 110, 120), 38),
                'h' => hair,
                'H' => hair.Mix(new Rgb(24, 12, 34), 30),
                'j' => hair.Mix(new Rgb(18, 10, 24), 62),
                'y' => hair.Mix(new Rgb(20, 10, 30), 46),
                'i' => hair.Mix(White, 38),
                'e' => iris,
                'z' => iris.Mix(White, 38),
                'E' => choice.SlitPupils ? Black : iris.Mix(Black, 45),
                'W' => new Rgb(244, 240, 234),
                'w' => White,
                'l' => new Rgb(36, 24, 34),
                'L' => skin.Mix(new Rgb(36, 24, 34), 50),
                'r' => skin.Mix(new Rgb(176, 58, 72), choice.Adult && !choice.Female ? 38 : 55),
                'R' => new Rgb(92, 30, 44),
                'X' => new Rgb(244, 240, 234),
                'c' => pal[0],
                'C' => pal[0].Mix(Black, 28),
                'q' => pal[0].Mix(White, 18),
                'd' => clothDark,
                't' => pal[1],
                'T' => pal[1].Mix(Black, 26),
                'a' => pal[2],
                'A' => pal[2].Mix(Black, 26),
                'u' => pal[4],
                'U' => pal[4].Mix(Black, 18),
                'g' => new Rgb(232, 184, 72),
                'G' => new Rgb(160, 110, 40),
                'm' => new Rgb(184, 192, 202),
                'M' => new Rgb(118, 126, 142),
                'F' => new Rgb(222, 210, 186),
                'f' => new Rgb(168, 150, 124),
                'b' => new Rgb(236, 224, 196),
                'B' => new Rgb(176, 158, 120),
                'v' => choice.Vein ?? skin.Mix(ink, 30),
                'x' => Black,
                _ => null,
            };
        }

        void Draw(string layer, string? name)
        {
            if (name is null || name == "none")
            {
                return;
            }

            FacePart? part = !bust ? book.Part(layer, name)
                : (choice.Female ? book.Part("bust_f_" + layer, name) : null) ?? book.Part("bust_" + layer, name);
            if (part is null)
            {
                return;
            }

            for (int dy = 0; dy < part.Rows.Length; dy++)
            {
                string row = part.Rows[dy];
                int y = part.Y + dy;
                if (y < 0 || y >= height)
                {
                    continue;
                }

                for (int dx = 0; dx < row.Length; dx++)
                {
                    int x = part.X + dx;
                    if (x < 0 || x >= size || row[dx] == '.')
                    {
                        continue;
                    }

                    if (row[dx] == '_')
                    {
                        // painted back to the backdrop, as where a pose folds an arm away
                        pixels[y * size + x] = ground[y * size + x];
                        continue;
                    }

                    if (Colour(row[dx], x) is { } c)
                    {
                        pixels[y * size + x] = c;
                    }
                }
            }
        }

        Draw("hair_back", choice.Hair);
        Draw("garb", choice.Garb);
        Draw("pose", choice.Pose);
        Draw("ears", choice.Ears);
        Draw("face", choice.Face);
        foreach (string feature in choice.Features)
        {
            if (Array.IndexOf(SkinFeatures, feature) >= 0)
            {
                Draw("feature", feature);
            }
        }

        if (bust && choice.Female && choice.Mark is not ("rosy" or "face_paint"))
        {
            Draw("scar", "blush");
        }

        Draw("mark", choice.Mark);
        foreach (string scar in choice.Scars)
        {
            if (scar is "wrinkles" or "shadows")
            {
                Draw("scar", scar);
            }
        }

        Draw("eyes", choice.Eyes);
        if (bust && choice.Female && choice.Eyes is not ("smiling" or "narrow"))
        {
            Draw("scar", "lashes");
        }

        if (choice.Scars.Contains("sparkle") && choice.Eyes != "smiling")
        {
            Draw("scar", "sparkle");
        }

        Draw("brows", choice.Brows);
        Draw("nose", choice.Nose);
        Draw("mouth", choice.Mouth);
        Draw("beard", choice.Beard);
        foreach (string scar in choice.Scars)
        {
            if (scar is "face_scar" or "eyepatch")
            {
                Draw("scar", scar);
            }
        }

        Draw("hair_front", choice.Hair);
        foreach (string feature in choice.Features)
        {
            if (Array.IndexOf(SkinFeatures, feature) < 0)
            {
                Draw("feature", feature);
            }
        }

        Draw("trinket", choice.Trinket);
        Draw("crown", choice.Crown);

        var bytes = new byte[size * height * 4];
        for (int i = 0; i < pixels.Length; i++)
        {
            if (pixels[i] is { } c)
            {
                bytes[i * 4] = c.R;
                bytes[i * 4 + 1] = c.G;
                bytes[i * 4 + 2] = c.B;
                bytes[i * 4 + 3] = 255;
            }
        }

        return bytes;
    }

    /// <summary>A disc of the culture's base colour, dimmed, on its dark colour, with a dithered rim; a glow for the radiant.</summary>
    private static void Backdrop(Rgb?[] pixels, int size, int height, FaceChoice choice)
    {
        Rgb dark = choice.Palette.Length >= 4 ? choice.Palette[3] : new Rgb(30, 26, 36);
        Rgb baseColour = choice.Palette.Length >= 1 ? choice.Palette[0] : new Rgb(90, 80, 100);
        Rgb outer = dark.Mix(Black, 25);
        Rgb inner = dark.Mix(baseColour, choice.Glow ? 55 : 38);
        int cx2 = size - 1;
        int cy2 = size * 3 / 4;
        int r = size * 15 / 32;
        for (int y = 0; y < height; y++)
        {
            for (int x = 0; x < size; x++)
            {
                int dx = x * 2 - cx2;
                int dy = y * 2 - cy2;
                int d2 = dx * dx + dy * dy;
                int r2 = 4 * r * r;
                int rim = 4 * (r - 2) * (r - 2);
                Rgb c = d2 < rim ? inner : d2 < r2 ? ((x + y) % 2 == 0 ? inner : outer) : outer;
                pixels[y * size + x] = c;
            }
        }
    }
}
