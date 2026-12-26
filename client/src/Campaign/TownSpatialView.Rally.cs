using Godot;

namespace Hanul.Client.Campaign;

internal sealed partial class TownSpatialView
{
    // The field shares its art with the battle. Sprite3D offsets are atlas
    // pixels, while ground picking and flat rendering both use world units.
    internal const float RallyFlagScale = .46f;
    internal const float RallyCartScale = .60f;
    private static readonly Vector2 PennantPivot = new(0f, -27f);
    private static readonly Vector2 WagonPivot = new(.5f, -18f);
    internal static readonly Vector2 RallyOffset = PennantPivot * RallyFlagScale;
    internal static readonly Vector2 RallyCartOffset = WagonPivot * RallyCartScale;

    internal void ShowRally(Vector2 feet, bool home, float time, bool still, Color tint)
    {
        Texture2D flag = RallyTexture(home, time, still);
        AddContact(feet, field: _fieldRelief != null, scale: 1.1f * RallyFlagScale);
        AddSprite(flag, new Rect2(Vector2.Zero, flag.GetSize()), feet, PennantPivot, tint, pixelSize: RallyFlagScale);
    }

    private static readonly ImageTexture?[] RallyFrames = new ImageTexture?[16];

    internal static Texture2D RallyTexture(bool home, float time, bool still)
    {
        int phase = still || GameOptions.LowGraphics ? 0 : (int)(time * 5f) & 7;
        return RallyFrames[(home ? 8 : 0) + phase] ??= PaintRally(home, phase);
    }

    // One wreck, four cargo sizes each for the gate, road and exposed road,
    // then the unloaded cart left outside when the last sack goes to market.
    private const int MaxParcels = 4;
    private static readonly ImageTexture?[] RallyCarts = new ImageTexture?[2 + 3 * MaxParcels];

    // Keep the original alpha before upload, so a first click never reads back the GPU.
    private static ImageTexture RallyArt(Image art)
    {
        var texture = ImageTexture.CreateFromImage(art);
        var mask = new Bitmap();
        mask.CreateFromImageAlpha(art, BillboardAlphaThreshold);
        DeliveryMasks.Add(texture, mask);
        return texture;
    }

    internal static bool RallyInk(Texture2D sprite, Vector2 pixel) =>
        new Rect2(Vector2.Zero, sprite.GetSize()).HasPoint(pixel)
        && DeliveryMasks.TryGetValue(sprite, out var mask) && mask.GetBitv((Vector2I)pixel);

    internal void ShowRallyCart(Vector2 feet, int state, int grain, Color tint)
    {
        Texture2D cart = RallyCartTexture(state, grain);
        AddContact(feet, field: _fieldRelief != null, scale: 1.8f * RallyCartScale);
        AddSprite(cart, new Rect2(Vector2.Zero, cart.GetSize()), feet, WagonPivot, tint, pixelSize: RallyCartScale);
    }

    internal static Texture2D RallyCartTexture(int state, int grain, bool threatened = false)
    {
        int count = Math.Clamp(grain, state > 0 ? 0 : 1, MaxParcels);
        int frame = state < 0 ? 0 : count == 0 ? RallyCarts.Length - 1
            : count + (state > 0 ? 0 : threatened ? 2 : 1) * MaxParcels;
        return RallyCarts[frame] ??= PaintRallyCart(state, count, threatened);
    }

    // Leave dark seams between the sacks even at the field's smaller scale.
    private static readonly string[] RiceParcels =
    [
        "..kk..kk..",
        "..khgghk..",
        "...krrk...",
        "..khhgak..",
        ".khhhggak.",
        ".khghgaak.",
        "khhgggaawk",
        "khggagawwk",
        "kggagawadk",
        "kgagaawwdk",
        "kaaawwawdk",
        ".kwwwwddk.",
        "..kdddbk..",
    ];

    private static ImageTexture PaintRallyCart(int state, int count, bool threatened)
    {
        using var art = Image.CreateEmpty(55, 38, false, Image.Format.Rgba8);
        const string ink = "kbdwaghrs";
        Color[] palette =
        [
            new("#19182b"), new("#492940"), new("#8b4935"), new("#c67944"), new("#e8a954"),
            new("#ffd876"), new("#fff4bf"), state > 0 ? new("#58d7d4") : new("#e6463a"),
            state > 0 ? new("#166484") : new("#8d1d35")
        ];
        bool broken = state < 0;
        int drop = broken ? 6 : 0;
        // The two shafts and the back rail recede towards the shaded far wheel.
        Stamp(31, 24 + drop,
        [
            "kdbbwbkkbwbdbk",
            "kdbbwbkkbwbdbk",
            ".kbwb.kk.bwdk.",
            ".kdbbkwkkbbdk.",
            "..kdbbwbbbdk..",
            "...kkddddkk...",
            ".....kkkk.....",
        ]);
        for (int i = 0; i < 6; i++)
        {
            int x = 2 + i * 3;
            Box(x, 21 - i + drop, 5, 4, 'k');
            Box(x, 22 - i + drop, 4, 1, 'w');
            Box(x + 1, 30 - i + drop / 2, 5, 4, 'k');
            Box(x + 1, 31 - i + drop / 2, 4, 1, 'a');
        }
        Box(19, 10 + drop, 31, 7, 'k');
        Box(20, 11 + drop, 29, 1, 'a');
        Box(20, 12 + drop, 29, 4, 'b');
        for (int i = 0; i < 7; i++)
        {
            Box(18 - i, 15 + i + drop, 31, 1, i % 3 == 0 ? 'b' : 'd');
            Box(48 - i, 11 + i + drop, 2, 11, 'k');
            Box(48 - i, 12 + i + drop, 1, 8, 'd');
            Box(48 - i, 12 + i + drop, 1, 1, 'w');
        }
        if (state == 0)
        {
            // An exposed sack tips against the right rail. Static spill and
            // loose red cord stay legible with motion and particles disabled.
            for (int i = 0; i < count; i++)
            {
                bool loose = threatened && i == count - 1;
                int x = loose ? 41 : 26 - 5 * (count - 1) + i * 10;
                Stamp(x, loose ? 5 : 4 - i, RiceParcels);
            }
            if (threatened)
            {
                Stamp(43, 4,
                [
                    ".....kkk....", "...kkaghk...", "..khggwhhk..", ".khhgddaghk.",
                    "khgwwwkrkghk", "ggawakkrk.hg", "agaak.krsk..", "awwk...krsk.",
                    "wdk.....ksk.", "dk......krrk", "k........kkk",
                ]);
                Stamp(46, 15,
                [
                    ".....khg.", "..hg.....", "......kg.", "...kh....", "...kg...h",
                    ".......hg", "..khg....", ".....gh..", ".........", "...khg...",
                    "........h", "....kg...", ".......gh", "..kh.....", ".....hg..",
                    ".........", "....khg..", "...khgagk", ".khhggwwk", "kadddbbk.",
                ]);
            }
        }
        int bed = 17 + drop;
        Box(11, bed, 33, 11, 'k');
        for (int i = 0; i < 3; i++)
        {
            int y = bed + 1 + 3 * i;
            Box(12, y, 31, 1, i == 0 ? 'a' : 'w');
            Box(12, y + 1, 31, 1, 'd');
            Box(19 + i * 3, y, 4, 1, 'd');
        }
        for (int x = 14; x <= 38; x += 24)
        {
            Box(x, bed - 2, 4, 13, 'k');
            Box(x + 1, bed - 1, 2, 11, broken ? 'b' : 's');
            Box(x + 1, bed - 1, 1, 9, broken ? 'd' : 'r');
            Box(x + 1, bed + 1, 2, 1, 'g');
            Box(x + 1, bed + 7, 2, 1, 'a');
        }
        if (broken)
        {
            // A cracked rail and a wheel fallen flat leave the cart resting on its axle.
            Stamp(20, bed,
            [
                "..kwk.....", "...kwk....", "..kkk.....", ".kwk......", "..kwkk....",
                "....kwk...", ".....kwk..", "....kkk...", "...kwk....", "..kwk.....",
            ]);
            // The torn red sash over the high rail also marks the mesh
            // on the road. RallyArt derives this version's pick mask.
            Stamp(28, bed - 2,
            [
                "..kkkkkkk.", ".krrrrrrsk", ".krgggggsk", ".krrrrrssk",
                "krrrssrssk", "krrrssrsk.", "krrskkrsk.", "krrsk.ksk.",
                "krsk..kk..", "krsk......", ".sk.......", ".k........",
            ]);
            Stamp(16, 31,
            [
                "......kkkkkkkkk......",
                "...kkkaawwbddwwkkk...",
                ".kkwwb..dwwd..bbwakk.",
                "kawwwwdddagawwwwaadbk",
                "kddbbddkddwdkkddbbbdk",
                ".kkddwwaaawwwwddbdkk.",
                "...kkkkkkkkkkkkkkk...",
            ]);
        }
        else
        {
            Stamp(19, 21,
            [
                ".....kkkkkkk.....",
                "...kkwaaaaawkk...",
                "..kagdddwdddwak..",
                ".kawdkkkwkkkdwak.",
                ".kwdwb.kwk.bwdwk.",
                "kwdkbwbkwkbwbkdwk",
                "kwb..bwwwwwb..bwk",
                "kdbkkkwagawkkkbdk",
                "kdwwwwwghgwwwwwdk",
                "kdbkkkdwagwkkkbdk",
                "kdb..bwdwdwb..bdk",
                "kdbkbwbkwkbwbkbdk",
                ".kdbwb.kwk.bwbdk.",
                ".kddbkkkwkkkbddk.",
                "..kddbbbwbbbddk..",
                "...kkdddddddkk...",
                ".....kkkkkkk.....",
            ]);
            if (state > 0 && count > 0)
            {
                Stamp(44, 25, RiceParcels);
                if (count >= 2) Stamp(33, 24, RiceParcels);
                if (count >= 3) Stamp(count == 3 ? 39 : 33, 12, RiceParcels);
                if (count == 4) Stamp(44, 13, RiceParcels);
            }
        }
        return RallyArt(art);

        void Box(int x, int y, int width, int height, char color) =>
            art.FillRect(new Rect2I(x, y, width, height), palette[ink.IndexOf(color)]);

        void Stamp(int x, int y, string[] rows)
        {
            for (int i = 0; i < rows.Length; i++)
                for (int j = 0; j < rows[i].Length; j++)
                    if (rows[i][j] != '.') art.SetPixel(x + j, y + i, palette[ink.IndexOf(rows[i][j])]);
        }
    }

    // The crest is readable even when the returning standard loses its blue in the dusk.
    private static readonly string[] RallySun =
    [
        ".....h.....",
        ".g...g...g.",
        "..h.....h..",
        "....ggg....",
        "...ghhhg...",
        "hg.ghhhg.gh",
        "..ghhhhhg..",
        "ggggggggggg",
        "....aaa....",
        "..gg...gg..",
    ];

    private static readonly string[] RallyMoon =
    [
        "....ghg....",
        "..ghh......",
        ".ghh....h..",
        ".ghg...ghg.",
        ".ghg....h..",
        ".ghh.......",
        ".aghh...ag.",
        "..aghhhhg..",
        "...agggg...",
        "...........",
    ];

    private static ImageTexture PaintRally(bool home, int phase)
    {
        using var art = Image.CreateEmpty(40, 56, false, Image.Format.Rgba8);
        const string ink = "kbdwagh1234";
        Color[] palette =
        [
            new("#1a192a"), new("#462734"), new("#864337"), new("#c47645"),
            new("#e69535"), new("#ffcf58"), new("#fff4ad"),
            home ? new("#172452") : new("#590f29"), home ? new("#214483") : new("#8e1531"),
            home ? new("#2665a3") : new("#c52639"), home ? new("#58a9c9") : new("#f14d42")
        ];
        for (int y = 4; y < 55; y++)
            Row(18, y, y is 11 or 12 or 27 or 44 or 46 ? "kggab" : "kwdbk");
        Stamp(15, 0,
        [
            ".....g.....",
            "....ghg....",
            "...aggha...",
            "...kawak...",
            "..kagggak..",
            "...kdddk...",
            "....kdk....",
        ]);
        Row(0, 6, "....kk............................kk....");
        Row(0, 7, ".kaghgwwwwwwwwwwwwaghgwwwwwwwwwwwwghgak.");
        Row(0, 8, "kghgagdddddddddddkgggakdddddddddddaghgak");
        Row(0, 9, ".kbbkbbbbbbbbbbbbkdddbkbbbbbbbbbbbbkbbk.");

        Banner(3, 30, phase);
        Banner(23, 34, phase + 1);

        // A warm paper lantern in front of the pole, with a braided cord below it.
        Stamp(15, 29,
        [
            "...kggak...",
            "..kdddddk..",
            ".kagggggak.",
            "kaaghhhgaak",
            "kagghhhggak",
            "kagghhhggak",
            "kaaghhhgaak",
            ".kagggggak.",
            "..kbbbbbk..",
            "....kgk....",
            "....kak....",
            "...k343k...",
            "...k323k...",
        ]);
        Stamp(13, 49,
        [
            "....kwwwwwk....",
            "...kwddawdbk...",
            "..kwdbdagwdbk..",
            ".kwdbkdagkddbk.",
            "kwdbkkdbbkkddbk",
            "kbbkkkdbbkkkbbk",
            ".....kkkkk.....",
        ]);
        return RallyArt(art);

        void Banner(int start, int length, int beat)
        {
            // Let a ripple travel down the folds. The top edge stays tied to the beam.
            ReadOnlySpan<int> wave = [0, 1, 2, 1, 0, -1, -2, -1];
            string[] crest = home ? RallyMoon : RallySun;
            for (int row = 0; row < length; row++)
            {
                int sway = wave[(beat - row / 5) & 7] * row / (length - 6);
                int x = start + sway;
                int y = 10 + row;
                if (row < 3)
                    Row(x, y, row switch { 0 => "kgk..kggk..kgk", 1 => "k113223332211k", _ => "kaaggggggggaak" });
                else
                {
                    const string fold = "ka2343332221ak";
                    for (int col = 0; col < fold.Length; col++)
                    {
                        int hem = length - 1 - Math.Min(col, fold.Length - 1 - col);
                        if (row > hem) continue;
                        char dye = row == hem ? 'k' : row == hem - 1 ? 'a' : fold[col];
                        art.SetPixel(x + col, y, palette[ink.IndexOf(dye)]);
                    }
                }
                if (row >= 6 && row < 6 + crest.Length) Row(x + 2, y, crest[row - 6]);
            }
        }

        void Stamp(int x, int y, string[] rows)
        {
            for (int i = 0; i < rows.Length; i++) Row(x, y + i, rows[i]);
        }

        void Row(int x, int y, string pixels)
        {
            for (int i = 0; i < pixels.Length; i++)
                if (pixels[i] != '.') art.SetPixel(x + i, y, palette[ink.IndexOf(pixels[i])]);
        }
    }
}
