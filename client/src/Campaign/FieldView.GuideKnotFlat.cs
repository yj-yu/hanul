using Godot;
using Hanul.Client.Ui;

namespace Hanul.Client.Campaign;

public partial class FieldView
{
    // Called in the guide's depth slot, after the walker. The silk extends
    // away from the hand on either side of the sprite.
    private void DrawGuideKnot(CanvasItem canvas, Vector2 feet, bool planted, bool left)
    {
        Vector2 origin = feet.Round();
        if (planted) DrawEllipse(origin, new Vector2(3f, 1.5f), Shadow);
        else origin += new Vector2(left ? -5 : 5, -1);
        void Box(int x, int y, int w, int h, Color tint) =>
            canvas.DrawRect(new Rect2(origin.X + (left ? 1 - x - w : x), origin.Y + y, w, h), tint);

        Color ink = new("#35262b"), cane = new("#c7964a"), silk = new("#c74730");
        Color gold = new("#efa950"), thread = new("#ffe1a0");
        Box(-1, -19, 2, 19, ink);
        Box(0, -19, 1, 17, cane);
        Box(-1, -19, 3, 1, gold);
        Box(-1, -14, 3, 3, silk);
        Box(-1, -13, 3, 1, thread);
        Box(1, -12, 2, 2, silk);
        Box(2, -10, 2, 1, gold);
        int flick = GameOptions.LowGraphics || UiFx.Still || _run?.Time.Running != true
            ? 0 : Mathf.RoundToInt(Mathf.Sin(_time * 2.1f));
        for (int side = -1; side <= 1; side += 2)
        {
            Box(6, -16 + side, 3, 2, silk);
            Box(9, -16 + side * 2 + flick, 2, 2, silk);
        }
        Box(0, -18, 8, 5, ink);
        Box(1, -18, 6, 4, silk);
        Box(3, -19, 3, 1, silk);
        Box(0, -18, 1, 5, gold);
        Box(2, -14, 5, 1, gold);
        Box(2, -18, 3, 3, thread);
        Box(3, -17, 1, 1, ink);
    }
}
