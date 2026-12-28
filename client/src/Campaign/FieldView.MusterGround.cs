using Godot;
using Hanul.Client.KeyMap;
using Hanul.Client.Ui;

namespace Hanul.Client.Campaign;

internal sealed partial class TownSpatialView
{
    internal Vector2 StandardCentre(Vector2 feet, Vector2 offset)
    {
        var basis = _camera.GlobalTransform.Basis;
        return ProjectToView(SpriteOrigin(feet) + basis.X * offset.X - basis.Y * offset.Y);
    }

    // The brass corners at each post echo the inlays on the barracks floor.
    // Bake all seats into one mesh, following the slope even in the empty files.
    internal MeshInstance3D AddMusterLines(List<Vector2> positions, int count)
    {
        using var surface = FieldSurface();
        Color timber = new("#906947"), brass = new("#ffcf71"), side = new("#493435");
        for (int i = 0; i < count; i++)
        {
            Vector2 at = positions[i];
            Strip(at, -8, 2, 16, 4, .24f, side);
            Strip(at, -8, 2, 16, 2, .33f, timber);
            for (int end = -1; end <= 1; end += 2)
            {
                Strip(at, end < 0 ? -8 : 4, 2, 4, 2, .43f, brass);
                Strip(at, end < 0 ? -8 : 6, -2, 2, 4, .43f, brass);
            }
        }
        var material = FieldMaterial(Colors.White);
        material.VertexColorUseAsAlbedo = true;
        var marks = new MeshInstance3D
        {
            Mesh = FinishFieldSurface(surface, material),
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
        };
        _fortifications.AddChild(marks);
        return marks;

        void Strip(Vector2 centre, int x, int y, int w, int h, float height, Color color)
        {
            surface.SetColor(color);
            Vector2 a = centre + new Vector2(x, y), b = a + Vector2.Right * w;
            FieldQuad(surface, a, b, a + Vector2.Down * h, b + Vector2.Down * h, height, _fieldRelief);
        }
    }
}

public partial class FieldView
{
    private void DrawFlatMusterLines(int count)
    {
        Color brass = new("#e4ba70");
        for (int i = 0; i < count; i++)
        {
            var at = (_musterFeet[i] - _camera).Round();
            DrawRect(new Rect2(at + new Vector2(-8, 2), new Vector2(16, 3)), new Color("#70513a"));
            for (int end = -1; end <= 1; end += 2)
            {
                DrawRect(new Rect2(at + new Vector2(end * 7 - 1, -2), new Vector2(2, 6)), brass);
                DrawRect(new Rect2(at + new Vector2(end * 6 - 2, 2), new Vector2(4, 2)), brass);
            }
        }
    }

    private bool CanVisitRanks => SortieProgress == null && TownWalkAllowed && !_postcardFrame && _guide == null
        && GateCompany != null && _run is { AwaitingBattle: null, AutoResolvingBattle: null }
        && HasGateVenue("barracks");

    private Rect2 _musterHint;
    private static Vector2 FlagOffset(float side) => new(side * 14, -24);

    private void DrawMusterRoute()
    {
        _musterHint = default;
        if (!_nearGate || _moving || _walkTo != null || _musterFlag is not { } flag || !CanVisitRanks) return;
        Vector2 offset = FlagOffset(flag.Side);
        Vector2 banner = SpatialActive ? _spatial!.StandardCentre(flag.Feet, offset) : flag.Feet - _camera + offset;
        Vector2 centre = banner + Vector2.Up * 23;
        var words = Hotkeys.Caption("hero.town_guide") + (Loc.IsEnglish ? "  Barracks" : "  군영");
        float width = PixelFont.Small.GetStringSize(words, fontSize: PixelFont.SmallSize).X + 16;
        var rect = new Rect2(centre - new Vector2(width / 2, 12), new Vector2(width, 24));
        if (rect.Position.Y < FieldHeaderHeight || rect.End.Y > Height - 5 || rect.Position.X < 5 || rect.End.X > Width - 5
            || _captionClockBounds.Intersects(rect) || FieldActionOverlaps(rect) || SwallowOverlaps(rect)) return;
        _musterHint = BirdCaption(centre, words);
        _regionalPlaques.Add(_musterHint.Grow(3));
    }

    private bool PointsAtCompany(Vector2 point)
    {
        if (_musterFlag is not { } flag || point.Y < FieldHeaderHeight || _captionClockBounds.HasPoint(point)
            || FieldActionOverlaps(new Rect2(point, Vector2.One)) || GateCompany != flag.Army) return false;
        if (_musterHint.HasPoint(point)) return CanVisitRanks;
        var offset = FlagOffset(flag.Side);
        bool hit = SpatialActive
            ? !_spatialDirty && _spatial!.TrySpritePixel(point, flag.Feet, new Vector2(23, 26), offset, out _, out _)
            : new Rect2(flag.Feet - _camera + offset - new Vector2(12, 13), new Vector2(24, 26)).HasPoint(point);
        return hit && CanVisitRanks;
    }

    private void VisitRanks()
    {
        if (_nearGate)
            CrossTownGate(_region, square: true, venue: "barracks");
        else
            WalkToTownGate(square: true, venue: "barracks");
    }
}
