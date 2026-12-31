using Godot;
using Hanul.Client.Story;

namespace Hanul.Client;

/// <summary>Shared materials and drawing primitives for the portrait screens.</summary>
public partial class TouchDeck
{
    private static readonly Color Night = new("0d1120");
    private static readonly Color Slate = new("191e31");
    private static readonly Color Edge = new("394156");
    private static readonly Color LineGold = new("a98755");
    private static readonly Color Gilt = new("ffda91");
    private static readonly Color Paper = new("fff4db");
    private static readonly Color Muted = new("b8bacc");
    private static readonly Color Teal = new("72d7cd");
    private static readonly Color Red = new("ff8972");
    private static readonly Color Umber = new("39200e");
    private static readonly Color Clear = new(0, 0, 0, 0);
    private static readonly Color Shade = new("080c19c9");
    private const string DawnArt = "res://assets/keyart/phone_dawn.png";
    private const string ArmiesArt = "res://assets/keyart/title_keyart_1280.png";
    private const string StarsArt = "res://assets/story/prologue_1_1280.png";
    private const string EclipseArt = "res://assets/story/prologue_2_1280.png";
    private const string ClansArt = "res://assets/story/prologue_3_1280.png";
    private readonly Dictionary<string, Texture2D?> _art = [];
    private readonly Dictionary<(Color, Color, int), StyleBoxFlat> _boxes = [];
    private readonly Dictionary<(Color, Color, bool), GradientTexture2D> _gradients = [];

    private Texture2D? Art(string path)
    {
        if (!_art.TryGetValue(path, out var found)) _art[path] = found = KeyArt.Load(path);
        return found;
    }

    private void ImageAt(Texture2D? texture, Rect2 rect, float x = .5f, float y = .5f, Color? tint = null)
    {
        if (texture == null || !rect.HasArea()) return;
        Vector2 size = texture.GetSize();
        Vector2 crop = rect.Size / Mathf.Max(rect.Size.X / size.X, rect.Size.Y / size.Y);
        var src = new Rect2((size - crop) * new Vector2(x, y), crop);
        DrawTextureRectRegion(texture, rect, src, tint ?? Colors.White);
    }

    private void ImageAt(string path, Rect2 rect, float x = .5f, float y = .5f) => ImageAt(Art(path), rect, x, y);

    private void Box(Rect2 rect, Color bg, Color border, int radius = 10)
    {
        if (!_boxes.TryGetValue((bg, border, radius), out var box))
        {
            box = new() { BgColor = bg, BorderColor = border, CornerDetail = 6 };
            box.SetCornerRadiusAll(radius);
            box.SetBorderWidthAll(border.A > 0 ? 1 : 0);
            _boxes[(bg, border, radius)] = box;
        }
        DrawStyleBox(box, rect);
    }

    private void Wash(Rect2 rect, Color a, Color b, bool across = false)
    {
        if (!rect.HasArea()) return;
        if (!_gradients.TryGetValue((a,b,across), out var gradient))
        {
            gradient = new GradientTexture2D
            {
                Gradient = new Gradient { Colors = [a, b] },
                Width = across ? 128 : 1, Height = across ? 1 : 128,
                FillFrom = Vector2.Zero, FillTo = across ? Vector2.Right : Vector2.Down,
            };
            _gradients[(a,b,across)] = gradient;
        }
        DrawTextureRect(gradient, rect, false);
    }

    private void Canvas() => DrawRect(new(0, 0, PhoneWidth, _height), Night);

    private static float Span(Font font, string text, int px) => font.GetStringSize(text, fontSize: px).X;

    // Coordinates throughout the deck denote the vertical centre of a line.
    private void Type(string value, float x, float y, int size, Color color, float width = 328,
        bool center = false, bool right = false, Font? face = null, int minimum = 12, bool shadow = false)
    {
        if (string.IsNullOrEmpty(value) || width <= 0) return;
        Font font = face ?? PixelFont.Bold;
        value = value.Replace('\n', ' ').Trim();
        float length = Span(font, value, size);
        while (size > minimum && length > width) length = Span(font, value, --size);
        if (length > width)
        {
            int n = Math.Min(value.Length, (int)(value.Length * width / length) + 2);
            while (n > 0 && Span(font, value[..n] + "…", size) > width) n--;
            value = value[..n].TrimEnd() + "…";
            length = Span(font, value, size);
        }
        Vector2 point = new(Mathf.Round(x - (center ? length * .5f : right ? length : 0)),
            Mathf.Round(y + (font.GetAscent(size) - font.GetDescent(size)) * .5f));
        if (shadow) DrawString(font, point + Vector2.Down * 2, value, HorizontalAlignment.Left, -1, size, new("0b081de0"));
        DrawString(font, point, value, HorizontalAlignment.Left, -1, size, color);
    }

    private void Centre(string text, float y, int size, Color color, float width = Across, Font? face = null) =>
        Type(text, Middle, y, size, color, width, true, face: face);

    private static List<string> Lines(string text, float width, int size)
    {
        List<string> lines = [];
        foreach (string para in text.Split('\n'))
        {
            string line = "";
            foreach (string w in para.Split(' ', StringSplitOptions.RemoveEmptyEntries))
            {
                string next = line.Length == 0 ? w : line + " " + w;
                if (Span(PixelFont.Large, next, size) <= width) { line = next; continue; }
                if (line != "") lines.Add(line);
                line = w;
                while (Span(PixelFont.Large, line, size) > width && line.Length > 1)
                {
                    int n = Math.Max(1, Math.Min(line.Length - 1, (int)(width / size)));
                    lines.Add(line[..n]);
                    line = line[n..];
                }
            }
            lines.Add(line);
        }
        return lines;
    }

    private void Paragraph(string text, Rect2 rect, int size, Color color, int count, bool centered = false)
    {
        List<string> lines = Lines(text, rect.Size.X, size);
        int shown = Math.Min(lines.Count, count);
        float lineHeight = size + 6;
        float y = centered ? rect.GetCenter().Y - (shown - 1) * lineHeight / 2 : rect.Position.Y + size / 2f + 1;
        for (int i = 0; i < shown; i++)
            Type(lines[i] + (i + 1 == shown && lines.Count > shown ? "…" : ""),
                centered ? rect.GetCenter().X : rect.Position.X, y + i * lineHeight, size, color,
                rect.Size.X, centered, face: PixelFont.Large, minimum: size);
    }

    private enum Glyph { Back, Next, Close, Plus, Minus, Pause, Menu, Gear, Book, Sword, Mountain, Crown, Flag,
        Disk, Folder, Play, Help, Expand, Eye, Heart, Check, Wind, Fire, Bow, Shield, Horn, House, People, Pin,
        Map, Hand, Sun, Reroll, Time, Star, Target, Scroll, Leaf, Bolt, Cross, Person, Flame, Wave }

    // Icons use a common 24-point grid. All actions also have text or a familiar navigation symbol.
    private void Icon(Glyph glyph, Vector2 center, float diameter, Color color, float weight = 1.75f)
    {
        float k = diameter / 24;
        Vector2 P(float x, float y) => center + new Vector2(x - 12, y - 12) * k;
        void Path(params float[] coords)
        {
            var p = new Vector2[coords.Length / 2];
            for (int i = 0; i < p.Length; i++) p[i] = P(coords[i*2], coords[i*2 + 1]);
            DrawPolyline(p, color, weight * k, true);
        }
        void Ring(float x, float y, float r) => DrawCircle(P(x,y),r*k,color,false,weight*k,true);
        void Dot(float x, float y, float r) => DrawCircle(P(x,y),r*k,color,true,-1,true);
        switch (glyph)
        {
            case Glyph.Back: Path(15,4,7,12,15,20); break;
            case Glyph.Next: Path(9,5,16,12,9,19); break;
            case Glyph.Close: Path(5,5,19,19); Path(5,19,19,5); break;
            case Glyph.Minus: Path(4,12,20,12); break;
            case Glyph.Plus: Path(4,12,20,12); Path(12,4,12,20); break;
            case Glyph.Pause: Path(8,4,8,20); Path(16,4,16,20); break;
            case Glyph.Menu: Path(3,6,21,6); Path(3,12,21,12); Path(3,18,16,18); break;
            case Glyph.Gear:
                Ring(12,12,7.5f); Ring(12,12,3);
                for (int i = 0; i < 8; i++)
                {
                    Vector2 ray = Vector2.Right.Rotated(i * Mathf.Pi / 4f);
                    DrawLine(center + ray*7*k, center + ray*10*k, color, 3*k, true);
                }
                break;
            case Glyph.Book:
                Path(12,6,7,4,2,4,2,19,7,19,12,21,17,19,22,19,22,4,17,4,12,6,12,21);
                Path(5,9,9,10); Path(15,10,19,9); break;
            case Glyph.Cross:
                Path(4,21,9,16,4,11); Path(20,21,15,16,20,11);
                Path(7,15,15,7,20,4,17,9,9,17);
                Path(7,10,4,4,10,7); Path(15,13,18,16); break;
            case Glyph.Sword:
                Path(3,21,8,16); Path(4,12,12,20);
                Path(6,14,17,3,22,2,21,7,10,18); Path(9,15,17,7); break;
            case Glyph.Mountain: Path(1,20,9,5,14,13,17,8,23,20,1,20); Path(6,11,10,12,12,10); Dot(17,4,1.6f); break;
            case Glyph.Crown: Path(4,17,2,6,8,11,12,4,16,11,22,6,20,17,4,17); Path(5,20,19,20); break;
            case Glyph.Flag: Path(5,22,5,4,11,3,17,6,22,5,22,15,17,16,11,13,5,14); break;
            case Glyph.Disk: Path(3,3,17,3,21,7,21,21,3,21,3,3); Path(8,3,8,9,16,9,16,3); Path(7,21,7,14,17,14,17,21); break;
            case Glyph.Folder: Path(3,20,3,4,10,4,12,7,21,7,21,20,3,20); Path(4,11,20,11); break;
            case Glyph.Play: DrawColoredPolygon([P(6,3),P(21,12),P(6,21)],color); break;
            case Glyph.Help: Ring(12,12,9.5f); Path(9,9,10,7,13,7,15,9,15,11,12,13,12,14);Dot(12,17,1); break;
            case Glyph.Expand:
                Path(3,9,3,3,9,3); Path(15,3,21,3,21,9); Path(3,15,3,21,9,21); Path(15,21,21,21,21,15); break;
            case Glyph.Eye: Path(1,12,5,7,12,5,19,7,23,12,19,17,12,19,5,17,1,12); Ring(12,12,3.5f); break;
            case Glyph.Heart: Path(12,21,3,12,2,7,5,4,9,4,12,7,15,4,19,4,22,7,21,12,12,21);break;
            case Glyph.Check: Path(3,13,9,19,21,5); break;
            case Glyph.Wind: Path(1,9,13,9,18,6,19,4,22,4,22,8,17,13,5,13); Path(6,17,16,17,14,20,10,20);break;
            case Glyph.Bolt: Path(14,1,4,14,11,14,9,23,20,10,13,10,14,1);break;
            case Glyph.Fire:
            case Glyph.Flame: Path(12,22,6,20,3,15,4,9,8,12,12,2,17,7,19,13,21,10,21,16,18,20,12,22);Path(10,21,9,17,13,13,15,18,14,21);break;
            case Glyph.Bow: Path(4,19,5,11,10,5,19,4,4,19);Path(5,5,20,20,15,19);Path(20,20,19,15);break;
            case Glyph.Shield: Path(12,2,3,6,4,14,7,19,12,22,17,19,20,14,21,6,12,2); Path(12,6,12,17); break;
            case Glyph.Horn: Path(2,11,9,9,19,3,19,21,9,15,2,14,2,11);Path(5,15,7,21,10,20,9,15);break;
            case Glyph.House: Path(1,11,12,2,23,11); Path(5,9,5,21,19,21,19,9);Path(10,21,10,14,14,14,14,21);break;
            case Glyph.Person: Ring(12,7,4);Path(4,21,5,17,9,14,15,14,19,17,20,21);break;
            case Glyph.People: Ring(9,8,4);Path(2,21,3,17,7,14,11,14,15,17,16,21);Path(15,4,19,6,19,10,16,12);Path(17,14,21,16,22,21); break;
            case Glyph.Pin: Path(12,22,6,15,4,10,6,5,12,2,18,5,20,10,18,15,12,22);Ring(12,10,2.4f);break;
            case Glyph.Map: Path(3,5,9,2,16,6,22,3,22,19,16,22,9,18,3,21,3,5);Path(9,2,9,18);Path(16,6,16,22);break;
            case Glyph.Hand: Path(3,13,6,13,9,16,9,4,12,2,14,4,14,10,20,11,21,15,18,22,10,22,3,13);break;
            case Glyph.Sun: Ring(12,12,4);for(int i=0;i<8;i++){Vector2 a=Vector2.Right.Rotated(i*Mathf.Pi/4);DrawLine(center+a*7*k,center+a*10*k,color,k*weight,true);}break;
            case Glyph.Reroll: Path(4,10,6,6,11,4,16,5,20,10,20,4);Path(20,10,14,10);Path(20,14,18,18,13,20,8,19,4,14,4,20);Path(4,14,10,14);break;
            case Glyph.Time: Ring(12,12,9); Path(12,5,12,12,17,15);break;
            case Glyph.Target: Ring(12,12,7);Dot(12,12,2);Path(1,12,6,12);Path(18,12,23,12);Path(12,1,12,6);Path(12,18,12,23);break;
            case Glyph.Scroll:
                Path(4,8,4,5,6,3,19,3,21,5,21,8,18,8);Path(18,5,18,19,16,21,4,21,2,19,2,16,14,16,14,19,16,21);Path(6,8,6,16);Path(9,8,15,8);Path(9,12,15,12);break;
            case Glyph.Leaf: Path(2,22,15,9);Path(5,18,4,11,9,6,21,3,19,14,13,19,5,18);break;
            case Glyph.Wave: Path(2,8,6,6,12,8,18,6,22,8);Path(2,14,6,12,12,14,18,12,22,14);Path(2,20,6,18,12,20,18,18,22,20);break;
            default: Path(12,1,15,9,23,12,15,15,12,23,9,15,1,12,9,9,12,1);break;
        }
    }
}
