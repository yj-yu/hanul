using Godot;
using Hanul.Client.Ui;

namespace Hanul.Client.Campaign;

public partial class FieldView
{
    private ImageTexture? _teaMaster;

    private static ImageTexture TeaMaster()
    {
        string[] rows =
        [
            ".....kkk........",
            "....khlhk.......",
            "....khhdk.......",
            "...kwwwwkk......",
            "..kwwwwwwwk.....",
            "..kwhsssssck....",
            "..kwhsksskk.....",
            "..kwwssspsk.....",
            "...khwwwwwk.....",
            "..ktthhwwk......",
            "..kttggwhttk....",
            ".kttggghttlksk..",
            ".ktggkkggllkpk..",
            ".kgglddkgggkk...",
            "kttglddkddk.....",
            "ktgldddgggk.....",
            "kgllgggglllk....",
            "kllggllldddk....",
            ".kkkkkkkkkk.....",
            "..kddk.kddk.....",
        ];
        const string keys = ".khlwdscptg";
        Color[] palette = [Colors.Transparent, new("#221e30"), new("#c4c3ad"), new("#385268"), new("#fff5cd"),
            new("#263341"), new("#f5c48a"), new("#a87b58"), new("#c48747"), new("#b6cee0"), new("#668aa1")];
        using var art = Image.CreateEmpty(16, rows.Length, false, Image.Format.Rgba8);
        for (int y = 0; y < rows.Length; ++y)
            for (int x = 0; x < rows[y].Length; ++x)
                art.SetPixel(x, y, palette[keys.IndexOf(rows[y][x])]);
        return ImageTexture.CreateFromImage(art);
    }

    private void DrawTeaGuests(Vector2 offset, float scale)
    {
        bool serving = _teaBirds.Count > 0;
        if (!serving && (_nearSite == null || !InvitedToTea(_nearSite.Id))) return;
        bool still = UiFx.Still || GameOptions.LowGraphics;
        Vector2 origin = FieldPoint(serving ? _teapot : _nearSite!.Feet + Vector2.Down * 8, offset);
        Vector2 guest = (origin + new Vector2(-25, 1) * scale).Round();
        WorldContactShadow.Draw(this, guest, scale);
        _teaMaster ??= TeaMaster();
        DrawTextureRect(_teaMaster, new Rect2(guest - new Vector2(8, 20) * scale, new Vector2(16,20) * scale), false);
        Vector2 tray = (origin + new Vector2(-13, 1) * scale).Round();
        void Ink(int x, int y, int w, int h, Color c) =>
            DrawRect(new Rect2(tray + new Vector2(x, y) * scale, new Vector2(w, h) * scale), c);
        Ink(-5,-4,11,5,new Color("#3b2624"));
        Ink(-4,-3,9,2,new Color("#a75b31"));
        Ink(-3,-7,6,3,new Color("#6cb0a0"));
        Ink(-4,-8,8,2,new Color("#e5f3db"));
        Ink(-2,-8,4,1,new Color("#c88635"));
        for (int i = 0; i < 9; ++i)
            Ink(Mathf.RoundToInt(1.2f * Mathf.Sin(i * 0.7f - (still ? 0f : 3f * _time))),
                -9-i, 1, 1, new Color(1, 0.98f, 0.86f, 0.8f - i * 0.075f));
        for (int i = 0; i < _teaBirds.Count; ++i)
        {
            var bird = _teaBirds[i];
            Vector2 foot = FieldPoint(bird.Feet, offset);
            Vector2 tangent = (foot - tray).Normalized();
            float progress = still ? 1f : Mathf.Clamp((_time - _teaStart - i * 0.32f) / 1.8f, 0, 1);
            DrawMoonStone(foot, tangent, scale * 1.2f, bird.Site, false, progress >= 1f, _time + i);
            if (progress is <= 0 or >= 1) continue;
            Vector2 start = tray + Vector2.Up * 15 * scale;
            Vector2 air = start.Lerp(foot, progress) - Vector2.Down * (Mathf.Sin(progress * Mathf.Pi) * 38 + 6) * scale;
            int flap = Mathf.Sin(progress * Mathf.Tau * 4) < 0 ? 1 : 2;
            DrawTeaBird(air, tangent, 1.2f * scale, flap);
        }
    }
}
