using Godot;

namespace Hanul.Client.Campaign;

internal sealed partial class TownSpatialView
{
    // The paws are four pixels ahead of the centre of the frame. The plume trails
    // behind them. Use this same offset for flat drawing and pointer projection.
    internal static Vector2 MoonFoxOffset(bool left) => new(left ? 4 : -4, -14);

    internal void ShowMoonFox(Vector2? feet, bool left, bool running, float time, bool still, bool carrying = false)
    {
        // Borrow the same depth-tested sprite and contact pools as the travellers.
        // EndFrame hides both if the next field has no guide.
        if (feet is not { } at) return;
        Texture2D sheet = MoonFoxTexture(left, running, time, still, carrying);
        AddContact(at, field: true, scale: 1.08f);
        AddSprite(sheet, new Rect2(Vector2.Zero, sheet.GetSize()), at, MoonFoxOffset(left), Colors.White);
    }

    private static readonly ImageTexture?[] MoonFoxFrames = new ImageTexture?[32];

    internal static Texture2D MoonFoxTexture(bool left, bool running, float time, bool still, bool carrying = false)
    {
        int phase = still ? 0 : (int)(time * (running ? 11f : 2.8f)) & 3;
        int index = (carrying ? 16 : 0) + (left ? 8 : 0) + (running ? 4 : 0) + phase;
        return MoonFoxFrames[index] ??= PaintMoonFox(left, running, phase, carrying);
    }

    private static readonly string[] FoxPlume =
    [
        "....ii",
        "...ihl",
        "...ihl...i",
        "....lhliit",
        "..i..lhhlt..i",
        "..ll..lhhllli",
        "...lhlilhhhll",
        "....lhhhhlhhli",
        "...illllhhlllit",
        ".....ttilllilit",
        ".....bttittitti",
        "......bdttittdtg",
        ".......bddttdgga",
        "........bbddggamk",
        "..........bbamsmk",
        "............bkkk",
    ];

    private static readonly string[] FoxCoat =
    [
        "...........kkkkk",
        "....kkkkkkkhhhhwk",
        "..kkwhhhhhhhhwwwwk",
        ".kwhhhhhhhhhwwgswmk",
        ".khhwwwwwwwwggaawwwk",
        "khwwwmwwwwwgaabwmmk",
        "kwwmmsmmwwgaagbwwk",
        "kmmsbdsmmwmajjmwk",
        ".ksssbksmsmbggbk",
        "..ksmk.kksmbakk",
    ];

    private static readonly string[] FoxHead =
    [
        ".kk........kk",
        ".khk......kwk",
        ".khwk....kwwk",
        "..kwakk.kgask",
        "..khgagkhhwmk",
        "..kwjghhhhwwk",
        ".kmmwhhhgjhwk",
        ".kwhhhhhjgwwmk",
        "kmmwwhhwmwwwwk",
        ".kwhwggwkkkwwmkkk",
        "khwmwwaawjkhhhwkk",
        ".kmhwwwwwwwhhwkk",
        "..kmmwhwwmmmk",
        ".kmmwmmmskkk",
        "..kkksbk",
    ];

    // The market sack in miniature, with a flared knot and a broad blue band.
    private static readonly string[] FoxMeal =
    [
        "....kjkgk",
        "....kuck",
        "...kjygak",
        "..kjyyggk",
        ".kjyyyggk",
        ".kcuuuubk",
        ".kuuuubbk",
        "..kyggak",
        "...kkkk",
    ];

    // Push, suspension, landing, gathering. Keep the two distant legs in shade.
    private static readonly string[][] FoxPaws =
    [
        [
            "......ksbkkk....kmmsbk",
            ".....kwmmkbk.....kmmssk",
            ".....kmsskbk.....kwmksk",
            "....kmsskbsk.....kwmksk",
            "....ksbkkdbk.....kmskbk",
            "....kbskkbggk....ksbkbgk",
            "....kbggkkkkk....kbgkkkk",
            "....kkkk.........kkkk",
        ],
        [
            "......kbkkk.....kwmmsk",
            ".....kwmkbk.....kwmmssk",
            ".....kmkbk......kmmkbsk",
            "....ksbbk......kmmkkkbsk",
            "...kbkkk......ksskk..kbsk",
            "..kbk.........kbkk....kgk",
            "..kbgk........kbgk.....k",
            "..kkkk........kkkk",
        ],
        [
            ".....kbmkk......kwmsbk",
            "....kmmsk........kwmssk",
            "..kksssk.........kwmmssk",
            ".kssbbk...........kmssbbkk",
            "kbkksk.............kkssbggk",
            "kgkbk................kbkkk",
            ".kkgk.................kgk",
        ],
        [
            "......kkbkk.....kwmbbk",
            ".....kwmbbk......kwmsbk",
            "....kmmkbk........kmmbsk",
            "....kmkkbk.........kskbsk",
            "....kskkgk..........kbkbgk",
            "....kbk.k............kbkk",
            "....kgk..............kbgk",
            "....kkk..............kkkk",
        ],
        [
            "......kwkkk.....kwmmssk",
            "......kmmsbk....kmmmbbk",
            ".......kskmk....kmmkbk",
            "........kbkbk..ksskbk",
            ".........kkgk..kbkbk",
            "..........kk..kbgkk",
            "...............kkk",
        ],
    ];

    private static ImageTexture PaintMoonFox(bool left, bool running, int phase, bool carrying)
    {
        using var art = Image.CreateEmpty(40, 28, false, Image.Format.Rgba8);
        const string keys = "kbdtilsmwhagjyuc";
        Color[] palette = [new("#172037"), new("#294471"), new("#137e95"), new("#2cccca"),
            new("#80fff0"), new("#c1fffa"), new("#7d9dc3"), new("#badce6"), new("#ffefca"),
            new("#fffef1"), new("#ba422a"), new("#ff9733"), new("#fff278"),
            new("#ffce57"), new("#207cb0"), new("#64dfff")];
        int lift = running && phase is 1 or 3 ? 1 : 0;
        int sway = phase == 1 ? -1 : phase == 3 ? 1 : 0;
        int headY = (running ? 4 : 3) - lift;
        // The knot follows the muzzle. The reaching forepaw passes in front.
        if (carrying) Stamp(FoxMeal, 31, headY + 12);
        Stamp(FoxPlume, 1, 5 + sway - lift);
        Stamp(FoxPaws[running ? phase + 1 : 0], 9, 20 - lift);
        Stamp(FoxCoat, 13, 12 - lift);
        Stamp(FoxHead, 23, headY);
        // Two embers escape from the tip each time the long brush sweeps up.
        art.SetPixel(1, 9 - phase, palette[keys.IndexOf('t')]);
        art.SetPixel(3, 5 - phase, palette[keys.IndexOf('i')]);
        art.SetPixel(10, 5 + sway, palette[keys.IndexOf('j')]);
        if (left) art.FlipX();
        return ImageTexture.CreateFromImage(art);

        void Stamp(string[] rows, int x, int y)
        {
            for (int row = 0; row < rows.Length; row++)
                for (int column = 0; column < rows[row].Length; column++)
                {
                    char pixel = rows[row][column];
                    if (pixel != '.')
                        art.SetPixel(x + column, y + row, palette[keys.IndexOf(pixel)]);
                }
        }
    }
}
