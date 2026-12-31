using Godot;

namespace Hanul.Client;

public partial class TouchDeck
{
    private bool Down(Rect2 rect)
    {
        foreach (var button in _presses.Values) if (button.Box == rect) return true;
        return false;
    }

    private void Hit(Rect2 rect, Action run, bool round = false) => _targets.Add(new(rect, run, Round: round));

    private void KeyHit(Rect2 rect, Key key, bool round = false) =>
        _targets.Add(new(rect, null, key, TouchKind.Key, round));

    private static Rect2 Disc(float x, float y, float r) => new(x - r, y - r, r * 2, r * 2);

    private void Medal(float x, float y, Glyph glyph, Action run, bool backing = true, bool gold = false)
    {
        var r = Disc(x, y, 22);
        var p = r.GetCenter();
        if (backing || Down(r))
        {
            DrawCircle(p, 19, Down(r) ? new("614646") : Shade, true, -1, true);
            DrawCircle(p, 19, gold ? LineGold : new("ffffff4d"), false, 1, true);
        }
        Icon(glyph, p, 21, gold ? Gilt : Paper);
        Hit(r, run);
    }

    private void ButtonAt(Rect2 rect, string label, Action action, bool main = false, Glyph? icon = null,
        bool danger = false, int size = 16)
    {
        bool down = Down(rect);
        Color bg = main ? (down ? new("c88441") : new("f7cb83"))
            : danger ? new("632b36") : down ? new("354059") : Slate;
        Color ink = main ? Umber : danger ? new("ffddcb") : Paper;
        Box(rect, bg, main ? new("ffedba") : danger ? new("ad5750") : down ? Gilt : Edge, 10);
        if (main)
        {
            Box(rect.Grow(-3), Clear, new("96582873"), 8);
            Wash(new(rect.Position + new Vector2(9,1), new Vector2(rect.Size.X-18,rect.Size.Y-2)), new("fff2bd84"), new("c6762435"));
        }
        var c = rect.GetCenter();
        float space = icon == null ? 0 : 27;
        if (icon.HasValue)
        {
            float half = Math.Min(rect.Size.X - 16, Span(PixelFont.Bold, label, size) + space) / 2;
            Icon(icon.Value, new(c.X - half + 9, c.Y), 19, main ? Umber : Gilt);
        }
        Type(label, c.X + space / 2, c.Y, size, ink, rect.Size.X - 14 - space, true);
        Hit(rect, action);
    }

    private void Bar(string title, Action? back = null, Action? help = null)
    {
        DrawRect(new(0, 0, PhoneWidth, _top + 56), new("111727"));
        DrawLine(new(0, _top + 56), new(PhoneWidth, _top + 56), Edge, 1);
        Medal(27, _top + 28, Glyph.Back, back ?? PhoneBack, false);
        Centre(title, _top + 28, 20, Paper, 245, PixelFont.Title);
        if (help != null) Medal(333, _top + 28, Glyph.Help, help, false, true);
    }

    private void Heading(float y, string text, string note = "")
    {
        Type(text, Margin + 1, y, 14, Gilt, 210);
        if (note.Length > 0) Type(note, 343, y, 12, Muted, 140, right: true);
    }

    private void RowButton(float y, Glyph icon, string title, string subtitle, Action action,
        float height = 61, Color? accent = null, string suffix = "")
    {
        Rect2 r = new(Margin, y, Across, height);
        float mid = r.GetCenter().Y;
        Box(r, Down(r) ? new("32354a") : Slate, Down(r) ? LineGold : Edge);
        Icon(icon, new(41, mid), 22, accent ?? Gilt);
        Type(title, 66, mid - (subtitle.Length > 0 ? 10 : 0), 16, Paper, suffix == "" ? 236 : 174);
        if (subtitle.Length > 0) Type(subtitle, 66, mid + 11, 13, Muted, 244, face: PixelFont.Large);
        if (suffix != "") Type(suffix, 306, mid, 14, accent ?? Gilt, 74, right: true);
        Icon(Glyph.Next, new(322, mid), 15, Muted);
        Hit(r, action);
    }

    private void Stepper(float y, string text, string value, Action<int>? step, float x = Margin, float width = Across, float height = 52)
    {
        var rect = new Rect2(x, y, width, height);
        float mid = rect.GetCenter().Y;
        Box(rect, Slate, Edge, 8);
        float caption = Loc.IsEnglish ? 94 : 81;
        Type(text, x + 12, mid, 14, Muted, caption - 14);
        float left = x + caption + 22, right = rect.End.X - 23;
        if (step != null)
        {
            var prev = Disc(left, mid, 22);
            var next = Disc(right, mid, 22);
            Icon(Glyph.Back, prev.GetCenter(), 17, Down(prev) ? Paper : Gilt);
            Icon(Glyph.Next, next.GetCenter(), 17, Down(next) ? Paper : Gilt);
            Hit(prev, () => step(-1));
            Hit(new(prev.End.X, y, next.End.X - prev.End.X, height), () => step(1));
        }
        Type(value, (left + right) / 2, mid, 15, step != null ? Paper : Muted,
            right - left - (step != null ? 26 : 0), true);
    }

    private void Tabs(float y, string[] labels, int selected, Action<int> select)
    {
        var rect = new Rect2(Margin, y, Across, 48);
        Box(rect, new("101423"), Edge, 11);
        float w = (Across - 4) / labels.Length;
        for (int i = 0; i < labels.Length; i++)
        {
            int slot = i;
            var item = new Rect2(18 + i*w, y+2, w, 44);
            if (i == selected) Box(item, new("383144"), LineGold, 9);
            Type(labels[i], item.GetCenter().X, y + 24, 15, i == selected ? Gilt : Muted, w-10, true);
            Hit(item, () => select(slot));
        }
    }

    private void Dock(float y, params (Glyph Badge, string Title, Action Run)[] actions)
    {
        float h = 64, w = (PhoneWidth - 12) / actions.Length;
        DrawRect(new(0, y, PhoneWidth, _height - y), new("101525"));
        DrawLine(new(0, y), new(PhoneWidth, y), Edge, 1);
        for (int i = 0; i < actions.Length; i++)
        {
            var r = new Rect2(6 + i*w, y, w, h);
            float x = r.GetCenter().X;
            if (Down(r)) Box(r.Grow(-3), Slate, Edge, 9);
            Icon(actions[i].Badge, new(x, y+20), 21, Gilt);
            Type(actions[i].Title, x, y+45, 13, Paper, w-3, true);
            Hit(r, actions[i].Run);
        }
    }

    private void Meter(Rect2 r, float fraction, Color fill)
    {
        DrawRect(r, new("080e19ce"));
        DrawRect(new(r.Position, new Vector2(r.Size.X * Mathf.Clamp(fraction,0,1),r.Size.Y)), fill);
    }

    private void DrawLoading()
    {
        Canvas();
        ImageAt(DawnArt, new(0, 0, PhoneWidth, _height));
        Wash(new(0, _height*.55f, PhoneWidth, _height*.45f), Clear, Night);
        Logo(_top + Available*.15f);
        Centre(_progress.Length > 0 ? _progress : Say("여정을 준비하고 있어요", "Preparing your journey"), _bottom - 75, 16, Paper);
        for (int i = -1; i <= 1; i++)
            Icon(Glyph.Star, new(Middle + i * 22, _bottom - 46), 11, ((int)(Now * 4) + 1) % 3 == i+1 ? Gilt : LineGold);
    }

    private void Logo(float y)
    {
        Type("천추", Middle, y, 66, new("ffecb5"), 240, true, face: PixelFont.Title, shadow: true);
        Centre("H E A V E N S P I R E", y + 44, 11, Gilt);
        foreach (int side in new[] { -1, 1 })
        {
            DrawLine(new(Middle + side*66, y+44), new(Middle + side*93, y+44), LineGold);
            Icon(Glyph.Star, new(Middle + side*95,y+44), 7, Gilt);
        }
    }
}
