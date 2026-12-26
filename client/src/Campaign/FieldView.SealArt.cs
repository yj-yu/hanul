using Godot;
using Hanul.Client.Ui;

namespace Hanul.Client.Campaign;

public partial class FieldView
{
    private ImageTexture? _sealDeskAtlas;

    private static ImageTexture PaintSealDesk()
    {
        // The guard hangs the blue pass from the beam opposite the lantern.
        // Only the three paper colours change when the lamp is lit.
        string[] desk =
        [
            ".......kgk....kgk.........",
            ".kkkkkkhmk....khkkkkkkkkk.",
            ".kmhhhmwmk....kmwhhhmhhwk.",
            ".kkkgkkwmk....kmwkkkkgkkk.",
            "...kdk.kwk....kwd....d....",
            "..kgggkkwk....kwd.........",
            ".klllllkwk....kwd.........",
            ".klapalkwk....kwd.........",
            ".klapalkwk.kgkkwd.........",
            ".klapalkwk.kmkkwd.........",
            ".klllllkwkkrrkkwd.........",
            "..kgdgkkwkdrrdkwd.........",
            "...krk.kdkkkkkkdk.........",
            "..kmhhmmmmhhmmmhmmmhhmmk..",
            ".kmwwmffiffiismwwwwmhmmmk.",
            "kmhmmgsssssssgmhmhhmmhmmmk",
            "khhhhhmmmmhhhhhhhhmmhhhhhk",
            "kdwgdwwwwwwdwwwwwwwwwgdwdk",
            ".kkmdkkkkkkkkkkkkkkkkdmkk.",
            "..kmwkd............dkwmk..",
            "..kwdk..............kdwk..",
            "..kkkk..............kkkk..",
        ];
        string[] pass =
        [
            "..kgk..",
            ".kcvbk.",
            "kcvyvbk",
            "kvyyyvk",
            "kvbybbk",
            "kcbgbbk",
            ".kbbbk.",
            "..krk..",
        ];
        string[] sealedNote =
        [
            ".kkkkkkkkkkkkk.",
            "kffiiiiriiiiffk",
            "khhfiiiriiifhhk",
            "kifhhfirifhhfik",
            "kiiiihrrrhiiiik",
            "krrrrrryrrrrrrk",
            "kiiifirrriiifsk",
            "kririririiiiisk",
            "kssssssrssssssk",
            ".kkkkkkkkkkkkk.",
        ];
        string[] note =
        [
            ".kkkkkkkkkkkkk.",
            "kffffffffffffik",
            "kigiiihhhhhiiik",
            "kiiiiihiiihhiik",
            "kiriiriihiihiik",
            "kiiiriiihihiiik",
            "kiiiiiihiiihiik",
            "kihiihhhhhhiisk",
            "ksssssssssssssk",
            ".kkkkkkkkkkkkk.",
        ];

        string[] childNote =
        [
            "..kkkkkkkkkkkkkkkkk.",
            ".khvffffffffffffffik",
            ".kcviiiiiiiiiiiiiisk",
            ".kcviiiiiiiiiiiiiisk",
            ".kcviiiiiiiiiiiiiisk",
            "kbbvbiiiiiiiiiiiiisk",
            "kvbvvbiiiiiiiiiiiisk",
            ".kvcbiiiiiiiiiiiiisk",
            "kvcvbiiiiiiiiiiiiisk",
            "kbbviiiiiiiiiiiiiisk",
            ".kcviiiiiiiiiiiiiisk",
            ".kcviiiiiiiiiiiiiisk",
            ".kcviiiiiiiiiiiiiisk",
            ".kcviiiiiiiiiiiiissk",
            ".ksbssssssssssssshk.",
            "..kkkkkkkkkkkkkkkk..",
        ];
        // Four short fingertips, a sideways thumb, and gaps where the
        // heel of the hand barely touched the ink.
        string[] palm =
        [
            "iiiiitriiiiii",
            "iitritritriii",
            "iitrirrirtiti",
            "iirrirtirrirt",
            "iitririitrirt",
            "iiitrrrrrttri",
            "tiitrrrrrrrti",
            "rtttrrrtrrrii",
            "irrrrrrrrrtii",
            "iitrrrtrrriii",
            "iiitrriirtiii",
        ];
        const string inks = ".kdwmhgyirfsbcvlapt";
        Color[] colors =
        [
            Colors.Transparent, new("#271e24"), new("#523127"), new("#844933"),
            new("#b47948"), new("#ddb976"), new("#b48a47"), new("#f4ce78"),
            new("#f6e9c4"), new("#bc3824"), new("#fff9df"), new("#b9a582"),
            new("#203c63"), new("#3473a0"), new("#71cfe5"), new("#66312c"),
            new("#91523c"), new("#ab7353"), new("#eb7040")
        ];
        using var atlas = Image.CreateEmpty(26, 117, false, Image.Format.Rgba8);
        void Stamp(string[] rows, int left, int top)
        {
            for (int y = 0; y < rows.Length; ++y)
            for (int x = 0; x < rows[y].Length; ++x)
                atlas.SetPixel(left + x, top + y, colors[inks.IndexOf(rows[y][x])]);
        }
        Stamp(desk, 0, 0);
        colors[inks.IndexOf('l')] = new Color("#d74b1c");
        colors[inks.IndexOf('a')] = new Color("#ffab27");
        colors[inks.IndexOf('p')] = new Color("#fff9b7");
        Stamp(desk, 0, 23);
        Stamp(pass, 17, 46);
        Stamp(note, 0, 46);
        Stamp(sealedNote, 0, 57);
        Stamp(childNote, 0, 68);
        Stamp(childNote, 0, 85);
        Stamp(palm, 5, 87);
        // The adult presses the opposite hand in indigo against the fold.
        for (int y = 0; y < childNote.Length; ++y)
        for (int x = 0; x < 20; ++x)
            atlas.SetPixel(x, 101 + y, atlas.GetPixel(19 - x, 68 + y));
        Stamp([
            "iiiiiiibciiiii",
            "iiiibcibcibcii",
            "ibcibcibbibcii",
            "ibcibcibcibcii",
            "ibcibciccibcii",
            "ibbbbcibbibcii",
            "iicbcbbbbbciib",
            "iibbcbccbbbibc",
            "iibbbbbbbbbcci",
            "iiicbbbibbbcii",
            "iiibbbbbbbciii",
            "iiiiccbcbbiiii",
        ], 1, 103);
        return ImageTexture.CreateFromImage(atlas);
    }

    private void DrawSealDesk(Vector2 foot, float scale, float age, bool open)
    {
        var atlas = _sealDeskAtlas ??= PaintSealDesk();
        bool still = UiFx.Still || GameOptions.LowGraphics;
        Vector2 origin = (foot - new Vector2(13, 21) * scale).Round();
        Vector2 lamp = origin + new Vector2(4.5f, 8.5f) * scale;
        float glow = still ? 0.85f : 0.85f + 0.08f * Mathf.Sin(age * 6.7f) + 0.05f * Mathf.Sin(age * 11.3f);
        if (open)
            DrawFieldLight(lamp, new Vector2(62, 39) * scale, new Color(1, 0.51f, 0.16f, glow * 0.44f));
        DrawRect(new Rect2((foot - new Vector2(12, 2) * scale).Round(), (new Vector2(24, 4) * scale).Round()),
            new Color(0.1f, 0.07f, 0.11f, 0.45f));
        DrawTextureRectRegion(atlas, new Rect2(origin, (new Vector2(26, 22) * scale).Round()),
            new Rect2(0, open ? 23 : 0, 26, 22));
        if (!open) return;
        DrawFieldGlow(lamp, 11 * scale, new Color(1, 0.55f, 0.12f, glow * 0.72f));
        float sway = still ? 0 : Mathf.Sin(age * 3.4f) * 1.5f;
        Vector2 hook = origin + new Vector2(21.5f, 4) * scale;
        Vector2 top = hook + new Vector2(sway, 2) * scale;
        DrawLine(hook.Round(), top.Round(), new Color("#d7a052"), scale);
        DrawTextureRectRegion(atlas, new Rect2((top - Vector2.Right * 3.5f * scale).Round(),
            (new Vector2(7, 8) * scale).Round()), new Rect2(17, 46, 7, 8));
    }

    private void DrawHeirLetter(Vector2 centre, float scale, float age, bool sealedLetter)
    {
        var atlas = _sealDeskAtlas ??= PaintSealDesk();
        Vector2 extent = (new Vector2(15, 10) * scale).Round();
        var card = new Rect2((centre - extent * 0.5f).Round(), extent);
        if (sealedLetter)
        {
            float light = UiFx.Still || GameOptions.LowGraphics ? 0.36f : 0.36f + 0.08f * Mathf.Sin(age * 4);
            DrawFieldGlow(centre, 13 * scale, new Color(1, 0.62f, 0.18f, light));
        }
        DrawTextureRectRegion(atlas, card, new Rect2(0, sealedLetter ? 57 : 46, 15, 10));
    }

    private void DrawChildPrint(Vector2 centre, float scale, float age, bool pressed)
    {
        var atlas = _sealDeskAtlas ??= PaintSealDesk();
        Vector2 extent = (new Vector2(20, 16) * scale).Round();
        var paper = new Rect2((centre - extent * 0.5f).Round(), extent);
        if (pressed)
        {
            float glow = UiFx.Still || GameOptions.LowGraphics ? 0.42f : 0.42f + 0.08f * Mathf.Sin(age * 3);
            DrawFieldGlow(centre, 17 * scale, new Color(1, 0.57f, 0.24f, glow));
        }
        DrawTextureRectRegion(atlas, paper, new Rect2(0, pressed ? 85 : 68, 20, 16));
    }

    private void DrawFamilyPrint(Vector2 centre, float s, int bags, float age)
    {
        var atlas = _sealDeskAtlas ??= PaintSealDesk();
        bool still = UiFx.Still || GameOptions.LowGraphics;
        void Thread(float x, float y, float u, float v, string ink) =>
            DrawLine((centre + new Vector2(x, y) * s).Round(), (centre + new Vector2(u, v) * s).Round(),
                new Color(ink), Mathf.Max(1, s));
        Thread(-13, -6, 0, -12, "#543b32");
        Thread(13, -6, 0, -12, "#543b32");
        // Lay one sheet beside the other. Both stay below the faces in the HUD.
        DrawChildPrint(centre + new Vector2(-7, 0) * s, 0.7f * s, age, true);
        float fold = still ? 1 : Mathf.SmoothStep(0, 1, Mathf.Clamp((age - 0.35f) * 2, 0, 1));
        if (fold <= 0) return;
        DrawTextureRectRegion(atlas, new Rect2((centre + new Vector2(-1, -7) * s).Round(),
            (new Vector2(17 * fold, 14) * s).Round()), new Rect2(0, 101, 20, 16));
        if (bags == 0 || fold < 1) return;
        Thread(14, 6, 14, 9 + bags * 3, "#213555");
        for (int i = 0; i < bags; ++i)
        {
            int y = 9 + 3 * i;
            Thread(12, y, 16, y, "#2b658d");
            Thread(13, y - 1, 15, y - 1, "#95e4ea");
        }
    }
}
