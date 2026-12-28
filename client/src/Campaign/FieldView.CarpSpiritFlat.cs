using Godot;

namespace Hanul.Client.Campaign;

public partial class FieldView
{
    private void DrawCarpSpirit(Vector2 feet, Vector2 direction, float time, bool still)
    {
        if (direction.IsZeroApprox()) return;
        var stroke = CarpStroke.At(time, still);
        Vector2 centre = (feet - Vector2.Down * (9f + stroke.Rise)).Round();
        float yaw = direction.Angle() - stroke.Yaw;
        Color ink = new("#442132"), red = new("#ee3925"), silk = new("#fff2cb"), gold = new("#ffc242");
        DrawEllipse(feet.Round(), new Vector2(6f - stroke.Rise * 0.3f, 2f), Shadow);
        DrawFieldGlow(centre, 14f, new Color("#ffad3535"));

        Vector2 wrist = centre + Vector2.Left.Rotated(yaw) * 5f;
        DrawSetTransform(wrist, yaw - stroke.Sweep);
        DrawRect(new Rect2(-3, -1, 4, 3), silk);
        for (int i = 0; i < 2; i++)
        {
            DrawRect(new Rect2(-5, i * 3 - 3, 4, 3), ink);
            DrawRect(new Rect2(-5, i * 3 - 2, 4, 2), red);
            DrawRect(new Rect2(-6, i * 5 - 3, 2, 2), gold);
        }
        if (!still)
        {
            int drift = Mathf.RoundToInt(stroke.Rise * 0.5f);
            DrawRect(new Rect2(-9 - drift, 1, 2, 2), gold);
            DrawRect(new Rect2(-10 - drift, -2, 1, 1), silk);
            DrawRect(new Rect2(-13 - drift, 1, 1, 1), silk);
        }
        DrawSetTransform(centre, yaw);
        DrawRect(new Rect2(-5, -2, 12, 5), ink);
        DrawRect(new Rect2(-3, -3, 9, 7), ink);
        DrawRect(new Rect2(-2, -5, 3, 11), gold);
        DrawRect(new Rect2(-4, -1, 11, 3), gold);
        DrawRect(new Rect2(-2, -2, 7, 5), red);
        DrawRect(new Rect2(1, -2, 2, 5), silk);
        DrawRect(new Rect2(4, -2, 2, 5), silk);
        DrawRect(new Rect2(3, -1, 3, 3), red);
        DrawRect(new Rect2(5, -2, 1, 1), ink);
        DrawRect(new Rect2(5, 2, 1, 1), ink);
        DrawSetTransform(Vector2.Zero);
    }
}
