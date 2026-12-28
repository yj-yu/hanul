using Godot;

namespace Hanul.Client.Campaign;

public partial class TownView
{
    // The porter's yoke sits on the right panel of the striped awning.
    // Keep the centre clear for the shortage sash and the sky clear for faces.
    private static readonly Vector2 ShiftSignOffset = new(8.5f, -15.5f);
    private static readonly string[] ShiftSignRows =
    [
        "...rk.kr...",
        "kkkrrrrrkkk",
        "khagsrsagak",
        ".kgkkkkkgk.",
        ".kctk.kctk.",
        "khgak.khgak",
        "kgatk.kgatk",
        "kctdk.kctdk",
        ".kkk...kkk.",
    ];
    private static readonly Vector2 ShiftSignSize = new(ShiftSignRows[0].Length, ShiftSignRows.Length);
    private static ImageTexture? _shiftSignArt;
    private (Vector2 Feet, int Slot)? _shownShiftSign;

    private static ImageTexture MakeShiftSign()
    {
        const string ink = "kdaghsrct";
        Color[] colours =
        [
            new("#251b2a"), new("#86462d"), new("#bb713c"), new("#df9d4a"),
            new("#ffe19a"), new("#8f2537"), new("#e34636"), new("#217879"), new("#64c6b5"),
        ];
        using var art = Image.CreateEmpty(ShiftSignRows[0].Length, ShiftSignRows.Length, false, Image.Format.Rgba8);
        for (int y = 0; y < ShiftSignRows.Length; ++y)
        for (int x = 0; x < ShiftSignRows[y].Length; ++x)
        {
            char dot = ShiftSignRows[y][x];
            if (dot != '.') art.SetPixel(x, y, colours[ink.IndexOf(dot)]);
        }
        return ImageTexture.CreateFromImage(art);
    }

    private void DrawShiftSign(TownSpatialView? view, Node2D? flat)
    {
        _shownShiftSign = null;
        if (Building || _stall is not { } feet || !HasShiftOffer()) return;
        _shownShiftSign = (feet, view?.StreetSpriteCount ?? -1);
        var sign = _shiftSignArt ??= MakeShiftSign();
        if (view != null)
        {
            view.HangShiftSign(sign, ShiftSignOffset.X);
            return;
        }

        // The stall lamps light the cloth even when the flat street is tinted blue.
        if (flat == null) return;
        Color shade = flat.Modulate;
        Color light = new(1f / Mathf.Max(.3f, shade.R), 1f / Mathf.Max(.3f, shade.G), 1f / Mathf.Max(.3f, shade.B));
        flat.DrawTexture(sign, feet + ShiftSignOffset - ShiftSignSize * .5f, light);
    }

    private bool HitShiftSign(Vector2 screen)
    {
        // Light mode can keep the preceding frame. Require both the displayed
        // sign and a current offer before turning a click into a street walk.
        if (!CanOpenTownGuide || _shownShiftSign is not { } shown || _stall != shown.Feet) return false;
        if (CameraView is { } view)
            return shown.Slot >= 0 && view.StreetSpriteAt(screen, direct: true) == shown.Slot
                && !StreetCaptionAt(screen) && HasShiftOffer();

        // PresentTownFrame rounds the translation of the flat street to whole pixels.
        Vector2 flatPoint = (screen - _world!.Position) / _zoom;
        Vector2 pixel = flatPoint - shown.Feet - ShiftSignOffset + ShiftSignSize * .5f;
        if (pixel.X < 0 || pixel.Y < 0 || pixel.X >= ShiftSignSize.X || pixel.Y >= ShiftSignSize.Y
            || ShiftSignRows[(int)pixel.Y][(int)pixel.X] == '.' || TownActionBounds()?.HasPoint(screen) == true
            || SignedDoorAt(screen) != null || !HasShiftOffer()) return false;

        if (InFront(_hero)) return false;
        foreach (var npc in _npcs)
            if (!npc.Indoors && InFront(npc.Position)) return false;
        return true;

        bool InFront(Vector2 walker)
        {
            Vector2 body = new(12, 18), centre = PersonSpriteOffset * PersonScale;
            return walker.Y > shown.Feet.Y && new Rect2(walker + centre - body * .5f, body).HasPoint(flatPoint);
        }
    }
}

internal sealed partial class TownSpatialView
{
    // Mount the sign in the stand's own frame so it turns with the awning.
    // StreetSpriteAt and CaptureStreetSilhouettes both use this same billboard.
    internal void HangShiftSign(Texture2D sign, float across)
    {
        Vector3 hook = _foodStall!.Stand.GlobalTransform * new Vector3(across, 21f + _foodStall.Lift, 3.5f);
        AddBillboard(sign, new Rect2(Vector2.Zero, sign.GetSize()), hook, Vector2.Zero, Colors.White,
            flip: false, markOcclusion: false);
    }
}
