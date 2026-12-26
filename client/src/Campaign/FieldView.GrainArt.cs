using Godot;
using Hanul.Client.Ui;

namespace Hanul.Client.Campaign;

public partial class FieldView
{
    private ImageTexture? _grainScale;

    // Two brass pans, a paper lantern and a bushel tied with an indigo seal.
    // Leave a transparent row between the bench and sack on the shared sheet.
    private static ImageTexture PaintGrainScale()
    {
        string[] bench =
        [
            ".........kgk...............",
            ".........gyg...............",
            "...kgggggyfygggggk.........",
            "....hddddkgkddddh..........",
            "...g.g...kmk...g.g....g....",
            "...g.g...kwk...g.g..kdkdk..",
            "..b...b..kmk..b...b.krrrk..",
            "..g...g..kwk..g...g.rofor..",
            ".b.....b.kwk.b.....brofor..",
            ".gyyyggg.kmk.gyyygggrofor..",
            "..dgggd.kdwdk.dgggd.krrrk..",
            "...kkk.kwwwwdk.kkk..kdddk..",
            "..dmmmmmmmmmmmhmmmhhmmhmd..",
            ".dmmwwwwmmwwmwwwwmmmmmwmwd.",
            "kmmmhhhmmmmmmhhhmmmmhhhhmmk",
            "kdgddwwdddddwwdddddwwdddgdk",
            ".kkwdkkkkkkkkkkkkkkkkkdwkk.",
            "..kwd.................dwk..",
            "..kdd.................ddk..",
            "..kkk.................kkk..",
        ];
        string[] sack =
        [
            "....sis....",
            "..kiifsisk.",
            ".dhsiisihd.",
            ".dbyhhyybd.",
            "..dwtttwd..",
            ".dghhtghbd.",
            "kbhghthgbdk",
            "kbhghghbbdk",
            "kggbhgbgbdk",
            ".dbbbbbbdd.",
            "..kdddddk..",
        ];
        // The children face the kettle. The dark line inside each bowl stays
        // visible until the household has actually received its share.
        string[] hearth =
        [
            "...kkk................................",
            "...krk.........................kkkk...",
            "..kkkkk.......................krkkwk..",
            ".kkddkkk.....................kkkkkkk..",
            ".kkkpppk.....................kpppkkk..",
            ".kkppkpk.....................kpkppkk..",
            "..kppppk.....................kppppk...",
            "..kthpk.........kkkkkk........kkhwk...",
            ".kvtthkssss...kksddddskk...sssskrrok..",
            ".kvtvpsddds..ksskkkkkkssk..sdddsporok.",
            ".ktttp.sss..kkkcaaaaaccdkk..sss.prrkk.",
            ".kkhhkk......kkcccaaccckk......kyyrk..",
            ".ktvttk.......kkcccccckk.......krrork.",
            ".ktttttk......dwkkoookwd......kwrrrwk.",
            "..kkkkk......kacdrofordcak.....kkkkk..",
            "..kd.dk......dcdkkddkkdcd......kd.dk..",
        ];
        const string inks = ".kdwmhgyrofsibtpvac";
        Color[] colors =
        [
            Colors.Transparent, new("#271e24"), new("#523127"), new("#844933"),
            new("#b47948"), new("#ddb976"), new("#b48a47"), new("#f4ce78"),
            new("#aa3c20"), new("#ff9a29"), new("#fff9ca"), new("#b7ad91"),
            new("#f6e9c4"), new("#825837"), new("#2c5556"), new("#f3b579"),
            new("#64918a"), new("#696677"), new("#3c394a")
        ];
        using var atlas = Image.CreateEmpty(38, 66, false, Image.Format.Rgba8);
        void Stamp(string[] rows, int top)
        {
            for (int y = 0; y < rows.Length; ++y)
            for (int x = 0; x < rows[y].Length; ++x)
                atlas.SetPixel(x, y + top, colors[inks.IndexOf(rows[y][x])]);
        }
        Stamp(bench, 0);
        Stamp(sack, 21);
        Stamp(hearth, 33);
        Stamp(hearth, 50);
        foreach (int x in new[] { 8, 29 })
        {
            for (int i = -1; i <= 1; ++i) atlas.SetPixel(x + i, 58, colors[inks.IndexOf('f')]);
            atlas.SetPixel(x, 57, colors[inks.IndexOf('i')]);
        }
        return ImageTexture.CreateFromImage(atlas);
    }

    // Both anchors have already been projected into the field. Leave the centre
    // of the carrier's stance free even when the camera looks along the road.
    private void DrawGrainScale(Vector2 counter, Vector2 carrier, float age, int bags, bool paid, float scale)
    {
        var atlas = _grainScale ??= PaintGrainScale();
        bool still = UiFx.Still || GameOptions.LowGraphics;
        float glow = still ? 0.8f : 0.8f + 0.08f * Mathf.Sin(age * 6.4f) + 0.04f * Mathf.Sin(age * 11.2f);
        Vector2 lamp = counter + new Vector2(9, -11) * scale;
        DrawFieldLight(lamp, new Vector2(68, 41) * scale, new Color(1, 0.51f, 0.16f, glow * 0.4f));
        DrawRect(new Rect2((counter + new Vector2(-12, -2) * scale).Round(),
            (new Vector2(27, 4) * scale).Round()), new Color(0.10f, 0.07f, 0.11f, 0.45f));
        DrawTextureRectRegion(atlas, new Rect2((counter - new Vector2(13, 19) * scale).Round(),
            (new Vector2(27, 20) * scale).Round()), new Rect2(0, 0, 27, 20));
        DrawFieldGlow(lamp, 11 * scale, new Color(1, 0.55f, 0.12f, glow * 0.72f));

        int count = Mathf.Clamp(bags, 0, 3);
        for (int i = 0; i < count; ++i)
        {
            // Lift each sack off the lip in sequence. Its contact shadow stays
            // on the ground, then tightens as the weight settles beside the boots.
            float side = i == 0 ? -1 : 1;
            Vector2 from = counter + (i == 2 ? new Vector2(0, 10) : new Vector2(count == 1 ? -2 : 6 * side, 4)) * scale;
            Vector2 to = carrier + (i == 2 ? new Vector2(-15, 10) : new Vector2(10 * side, 3)) * scale;
            float t = !paid ? 0 : still ? 1 : Mathf.Clamp((age - 0.42f * i) / 0.86f, 0f, 1f);
            float lift = 4f * t * (1f - t);
            Vector2 foot = from.Lerp(to, Mathf.SmoothStep(0f, 1f, t));
            WorldContactShadow.Draw(this, foot, scale * (1f - 0.32f * lift));
            Vector2 top = (foot - new Vector2(5, 10 + 8 * lift) * scale).Round();
            DrawTextureRectRegion(atlas, new Rect2(top, (Vector2.One * 11 * scale).Round()), new Rect2(0, 21, 11, 11));
        }
    }

    private void DrawGrainHearth(Vector2 foot, float age, bool sponsored, float scale)
    {
        var atlas = _grainScale ??= PaintGrainScale();
        bool still = UiFx.Still || GameOptions.LowGraphics;
        float flicker = still ? 0.82f : 0.82f + 0.09f * Mathf.Sin(age * 7) + 0.06f * Mathf.Sin(age * 13);
        Vector2 flame = foot + Vector2.Up * (2 * scale);
        DrawFieldLight(flame, new Vector2(61, 32) * scale,
            new Color(1, 0.49f, 0.13f, flicker * (sponsored ? 0.64f : 0.27f)));
        for (int i = -1; i <= 1; ++i)
            WorldContactShadow.Draw(this, foot + new Vector2(i * 14 * scale, 0), scale);
        DrawTextureRectRegion(atlas, new Rect2((foot - new Vector2(19, 15) * scale).Round(),
            (new Vector2(38, 16) * scale).Round()), new Rect2(0, sponsored ? 50 : 33, 38, 16));
        DrawFieldGlow(flame, (sponsored ? 10 : 6) * scale, new Color(1, 0.43f, 0.06f, flicker * 0.76f));
        if (!sponsored) return;

        // A pair of short wisps at the bowls and a longer plume over the pot.
        for (int i = -1; i <= 1; ++i)
        {
            int height = i == 0 ? 10 : 5;
            float phase = still ? 0 : age * 4;
            for (int j = 0; j < height; ++j)
            {
                float x = i * 10.5f + Mathf.Sin(j * 0.82f - phase + i);
                Vector2 pixel = foot + new Vector2(x, -9 - j) * scale;
                DrawRect(new Rect2(pixel.Round(), new Vector2(i == 0 ? 2 : 1, 1) * scale),
                    new Color(1, 0.90f, 0.74f, 0.68f * (1f - (float)j / height)));
            }
        }
    }
}
