using Godot;
using Hanul.Sim.Campaign.People;

namespace Hanul.Client.Campaign;

public partial class FieldView
{
    private bool HasCaptiveCord(Character? person) => !_sea && !OnWay
        && person is { IsAlive: true, Post: CharacterPost.Prisoner, HeldBy: >= 0 }
        && person.Id == _run?.HeroId && person.Region == _region;

    // The cord is part of the clothed figure in both renderers. Keep the original
    // sheets intact for the moment of release and for anyone sharing the outfit.
    private readonly Dictionary<ImageTexture, ImageTexture> _captiveCords = new();

    private ImageTexture? WithCaptiveCord(ImageTexture? sheet)
    {
        const int cell = (int)PersonAtlasSize;
        if (sheet == null || _sprites?.FrameSize != cell) return sheet;
        if (_captiveCords.TryGetValue(sheet, out var bound)) return bound;
        using Image image = sheet.GetImage();
        if (image == null || image.IsEmpty() || image.GetWidth() % cell != 0 || image.GetHeight() % cell != 0)
            return sheet;
        image.Convert(Image.Format.Rgba8);

        // Red whipping at the knot, a doubled length of slack hanging clear of
        // the robe. The free loop turns back up to the same wrist above the boots.
        string[] loop =
        [
            ".........##..",
            "........#hg#.",
            "......##oggo#",
            "....##hggrro#",
            "..##hgo#rrg#.",
            ".#hgo##ghg#..",
            "#hgo#..#go#..",
            "#go#...#go#..",
            "#go#..#hgo#..",
            "#ho#..#go#...",
            "#gh##hgo#....",
            ".#ghggo#.....",
            "..#oog#......",
            "...###.......",
        ];
        Color ink = new("271928"), hemp = new("ffdb83"), twist = new("df7835");
        Color glint = new("fff5c9"), red = new("c83d27");
        for (int row = 0; row < image.GetHeight(); row += cell)
        {
            // Pick the roomier side once, so a swinging sleeve cannot flip the knot.
            var idle = SpanAt(0, row + 24);
            int side = idle.Left + idle.Right >= cell - 1 ? -1 : 1;
            for (int col = 0; col < image.GetWidth(); col += cell)
            {
                var cuffs = SpanAt(col, row + 24);
                var arms = SpanAt(col, row + 18);
                if (cuffs.Right - cuffs.Left < 8 || arms.Right - arms.Left < 5) continue;

                // Two slanting turns over the sleeves, one around the wrists.
                Strand(arms.Left + 1, cuffs.Right - 1, 18, 23);
                Strand(arms.Right - 1, cuffs.Left + 1, 18, 23);
                Strand(cuffs.Left, cuffs.Right, 24, 24);
                int wrist = side < 0 ? cuffs.Left : cuffs.Right;
                for (int y = 0; y < loop.Length; y++)
                for (int x = 0; x < loop[y].Length; x++)
                {
                    char dot = loop[y][x];
                    if (dot == '.') continue;
                    Put(wrist + side * (9 - x), 22 + y, dot switch
                    {
                        'h' => glint, 'g' => hemp, 'o' => twist, 'r' => red, _ => ink,
                    });
                }

                void Strand(int from, int to, int top, int bottom)
                {
                    int width = Math.Abs(to - from);
                    // A fixed shoulder and moving cuff can line up vertically.
                    int steps = Math.Max(width, bottom - top);
                    for (int i = 0; i <= steps; i++)
                    {
                        int x = from + Math.Sign(to - from) * ((width * i + steps / 2) / steps);
                        int y = top + ((bottom - top) * i + steps / 2) / steps;
                        Put(x, y + 2, ink);
                        Put(x, y + 1, twist);
                        Put(x, y, i % 3 == 0 ? glint : hemp);
                    }
                }

                void Put(int x, int y, Color colour)
                {
                    if ((uint)x < cell) image.SetPixel(col + x, row + y, colour);
                }
            }
        }

        // Front and back, walk and idle. Discard old outfits after a change of hero.
        if (_captiveCords.Count >= 4) _captiveCords.Clear();
        return _captiveCords[sheet] = ImageTexture.CreateFromImage(image);

        // Require two adjacent solid pixels so stray wisps do not pull a turn off the arm.
        (int Left, int Right) SpanAt(int col, int y)
        {
            int left = cell, right = -1;
            bool previous = false;
            for (int x = 0; x < cell; x++)
            {
                bool solid = image.GetPixel(col + x, y).A > .5f;
                if (previous && solid)
                {
                    left = Math.Min(left, x - 1);
                    right = x;
                }
                previous = solid;
            }
            return (left, right);
        }
    }
}
