using Godot;
using Hanul.Client.Ui;

namespace Hanul.Client.Campaign;

public partial class TownView
{
    private enum DoorSeal { Key, Basket, Hammer, Flask, Hall, Sail, Helm, Lotus, Book, Target, Die, Lantern }
    private const int DoorSealSize = 15;
    private static ImageTexture? _doorSealAtlas;

    private void DrawDoorCrest(Node2D canvas, Rect2 bounds, Placed placed, bool highlighted)
    {
        DoorSeal seal = placed == _homeDoor ? DoorSeal.Key : placed.Venue switch
        {
            "market" => DoorSeal.Basket,
            "smithy" => DoorSeal.Hammer,
            "tavern" => DoorSeal.Flask,
            "office" => DoorSeal.Hall,
            "harbour" => DoorSeal.Sail,
            "barracks" => DoorSeal.Helm,
            "temple" => DoorSeal.Lotus,
            "school" => DoorSeal.Book,
            "yard" => DoorSeal.Target,
            "alley" => DoorSeal.Die,
            _ => DoorSeal.Lantern,
        };
        var source = new Rect2((int)seal * DoorSealSize, highlighted ? DoorSealSize : 0, DoorSealSize, DoorSealSize);
        canvas.DrawTextureRectRegion(_doorSealAtlas ??= PaintDoorCrests(), bounds, source);
        if (KnownWorkerAt(placed) != null)
        {
            // Fold the same two loops around the bottom edge of the crest.
            // Its clickable and collision rectangles do not move.
            var tie = bounds.Position + new Vector2(8f, 10f);
            canvas.DrawRect(new Rect2(tie, new Vector2(7, 5)), KnotFold);
            canvas.DrawRect(new Rect2(tie + Vector2.One, new Vector2(5, 2)), KnotCloth);
            canvas.DrawRect(new Rect2(tie + new Vector2(3, 1), new Vector2(1, 3)), KnotSilk);
            canvas.DrawRect(new Rect2(tie + new Vector2(5, 3), Vector2.One), KnotCloth);
        }
    }

    // One shared sheet. The lower row lights the brass fittings and edges
    // of the hanging board without moving the inlay or changing its colours.
    private static ImageTexture PaintDoorCrests()
    {
        const int width = ((int)DoorSeal.Lantern + 1) * DoorSealSize;
        const int height = 2 * DoorSealSize;
        byte[] pixels = new byte[width * height * 4];
        string[] board =
        [
            ".#############.",
            "#@+=========+@#",
            "##-:::::::::-##",
            ".#:::::::::::#.",
            ".#:::::::::::#.",
            ".#:::::::::::#.",
            ".#:::::::::::#.",
            ".#:::::::::::#.",
            ".#:::::::::::#.",
            ".#:::::::::::#.",
            ".#:::::::::::#.",
            ".#:::::::::::#.",
            ".#+:::::::::+#.",
            "..#--=====--#..",
            "...#########...",
        ];
        Color wood = new("#965632"), bronze = new("#cb9353");
        Color cool = new("#98c9dc"), ember = new("#ff9860"), petal = new("#ec9fb3");

        Stamp(DoorSeal.Key,
            "..hhh......", ".hw.hg.....", ".h...g.....",
            ".gh.hg.....", "..ggghh....", ".....ghh...",
            "....gg.hh..", ".......ghh.", "......gg.g.");
        Stamp(DoorSeal.Basket,
            "....hhh....", "...h...g...", "..h.....g..",
            "..h.rrjjg..", ".hwwwwwwwh.", ".gnngnngng.",
            "..hnhnhng..", "..nhnhnhn..", "...ggggg...");
        Stamp(DoorSeal.Hammer,
            ".wwwwww....", ".wcccww..h.", ".cccccc..r.",
            "...hg...rh.", "...hg..reer", "..hg...rwh.",
            "..hg...rhr.", ".hg.....r..", ".gg........");
        Stamp(DoorSeal.Flask,
            "....hhh....", "....wwc....", "....rrr.rr.",
            "....wwcr...", "...wwwwcr..", "..wwwwwwc..",
            "..wjjjjwc..", "..cwwwwcc..", "...ccccc...");
        Stamp(DoorSeal.Hall,
            ".....h.....", "....hgh....", ".j.jjjjj.j.",
            ".cjjjjjjjc.", "..hhhhhhh..", "..r.wgw.r..",
            "..r.wgw.r..", "..r.....r..", ".wwwwwwwww.");
        Stamp(DoorSeal.Sail,
            ".....grr...", "....wg.....", "...wwg.w...",
            "..wwwg.ww..", ".wwwcg.wwc.", ".....g.....",
            ".hgggggggh.", "..nnnnnnn..", ".cc..cc..cc");
        Stamp(DoorSeal.Helm,
            "....rrr....", "...r.g.r...", "...ccwcc...",
            "..cwwgwwc..", "..cwwgwwc..", ".hhhhhhhhh.",
            "..c.....c..", "..cr...rc..", "..cr...rc..");
        Stamp(DoorSeal.Lotus,
            ".....w.....", "....wpw....", "..w.wpw.w..",
            "..pwwpwwp..", ".w.ppppp.w.", ".wp.ghg.pw.",
            "..pppgppp..", ".jj..j..jj.", "...jjjjj...");
        Stamp(DoorSeal.Book,
            "...........", ".www...www.", ".wwww.wwww.",
            ".wnnw.wnnw.", ".wwww.wwww.", ".wnnw.wnnw.",
            ".wwww.wwww.", ".ggggrgggg.", ".....r.....");
        Stamp(DoorSeal.Target,
            "....www....", "...w...w...", "..w.rrr.w..",
            "..w.rhr.w..", "..w.rrr.w..", "...w...w...",
            "...gwwwg...", "...g...g...", "..g.....g..");
        Stamp(DoorSeal.Die,
            "...ccccc...", "..ccccccc..", ".wwwwwwwcc.",
            ".w#www#wcc.", ".wwwwwwwc#.", ".wwwrwwwcc.",
            ".wwwwwwwc#.", ".w#www#wc..", ".wwwwwww...");
        Stamp(DoorSeal.Lantern,
            "....ggg....", "...rrrrr...", "..rrhhhrr..",
            "..rrhwhrr..", "..rrhwhrr..", "...rrhrr...",
            "....ggg....", ".....g.....", "....ggg....");
        using var sheet = Image.CreateFromData(width, height, false, Image.Format.Rgba8, pixels);
        return ImageTexture.CreateFromImage(sheet);

        void Stamp(DoorSeal seal, params string[] motif)
        {
            for (int row = 0; row < 2; ++row)
            for (int y = 0; y < DoorSealSize; ++y)
            for (int x = 0; x < DoorSealSize; ++x)
            {
                char dot = x is >= 2 and <= 12 && y is >= 3 and <= 11 ? motif[y - 3][x - 2] : '.';
                if (dot == '.') dot = board[y][x];
                if (dot == '.') continue;
                Color paint = dot switch
                {
                    '#' => UiPalette.Void, ':' => UiPalette.Ink,
                    '@' => row == 0 ? UiPalette.GoldHi : UiPalette.Cream,
                    '+' => row == 0 ? bronze : UiPalette.GoldHi,
                    '-' => row == 0 ? wood : UiPalette.Gold,
                    '=' => row == 0 ? UiPalette.GoldLo : UiPalette.GoldHi,
                    'w' => UiPalette.Cream, 'c' => cool, 'j' => UiPalette.Jade,
                    'h' => UiPalette.GoldHi, 'g' => UiPalette.Gold, 'n' => bronze,
                    'r' => UiPalette.Vermilion, 'e' => ember, 'p' => petal,
                    _ => UiPalette.Ink,
                };
                int offset = ((row * DoorSealSize + y) * width + (int)seal * DoorSealSize + x) * 4;
                pixels[offset] = (byte)paint.R8;
                pixels[offset + 1] = (byte)paint.G8;
                pixels[offset + 2] = (byte)paint.B8;
                pixels[offset + 3] = 255;
            }
        }
    }
}
