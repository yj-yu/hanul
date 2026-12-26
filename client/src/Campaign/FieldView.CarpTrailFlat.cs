using Godot;

namespace Hanul.Client.Campaign;

public partial class FieldView
{
    private void DrawCarpTrail(CanvasItem canvas, Vector2 feet, Vector2 direction, bool blocked)
    {
        if (direction.IsZeroApprox()) return;
        Vector2 origin = feet.Round();
        Vector2 pin = origin + Vector2.Up * 9f;
        Color ink = new("#35262b"), cedar = new("#b67940"), cut = new("#ffe1a0");
        Color silk = new("#c74730"), hem = new("#efa950");
        DrawGuideKnot(canvas, feet, planted: true, left: false);
        canvas.DrawRect(new Rect2(origin.X - 3, origin.Y - 7, 3, 6), silk);
        canvas.DrawRect(new Rect2(origin.X - 3, origin.Y - 2, 3, 1), hem);
        canvas.DrawRect(new Rect2(origin.X + 1, origin.Y - 7, 2, 4), silk);
        canvas.DrawRect(new Rect2(origin.X + 1, origin.Y - 4, 2, 1), hem);
        if (blocked)
        {
            for (int side = -1; side <= 1; side += 2)
            {
                var span = new Vector2(9, side * 5);
                canvas.DrawLine(pin - span, pin + span, ink, 4);
                canvas.DrawLine(pin - span, pin + span, cut, 2);
            }
            canvas.DrawRect(new Rect2(pin.X - 2, pin.Y - 2, 4, 4), silk);
            return;
        }

        // Shorten the board in the depth axis so the knot stays visible.
        canvas.DrawSetTransform(pin, direction.Angle(), new(1f - 0.4f * Mathf.Abs(direction.Normalized().Y), 1f));
        canvas.DrawRect(new Rect2(-9, -2, 13, 4), ink);
        canvas.DrawRect(new Rect2(-8, -1, 12, 2), cedar);
        canvas.DrawRect(new Rect2(-11, -2, 2, 1), ink);
        canvas.DrawRect(new Rect2(-11, 1, 2, 1), ink);
        canvas.DrawRect(new Rect2(4, -5, 2, 10), ink);
        canvas.DrawRect(new Rect2(6, -4, 2, 8), hem);
        canvas.DrawRect(new Rect2(8, -3, 2, 6), cut);
        canvas.DrawRect(new Rect2(10, -1, 2, 2), cut);
        canvas.DrawSetTransform(Vector2.Zero);
    }
}
