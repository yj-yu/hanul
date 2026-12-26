using Godot;

namespace Hanul.Client.Campaign;

public partial class FieldView
{
    internal readonly record struct ReturnStroke(Vector2 A, Vector2 B, float Width, Color Ink, float Lift);
    private Vector2[]? _trackLane;
    private bool _lightTracks;
    private ReturnStroke[] _tracks = [];

    // The inbound trail stays on its own lane when a different sign is
    // pointed at. Only suppress the outward arrows on the incoming road.
    private bool DrawReturnTrail(TownSpatialView? view, Vector2[]? ribbon, Vector2 offset = default)
    {
        if (_postcardFrame || OnGateMarch || !_surveyRoads || !AcceptsWorldInput
            || ReturnSign is not { } sign || sign.Exit.ToSea)
        {
            view?.ShowReturnTrail(null);
            return false;
        }

        if (_trackLane != sign.Lane || _lightTracks != GameOptions.LowGraphics)
        {
            _trackLane = sign.Lane;
            _lightTracks = GameOptions.LowGraphics;
            _tracks = StampReturnTrail(sign.Lane, _lightTracks);
        }
        if (view != null) view.ShowReturnTrail(_tracks);
        else
        {
            var visible = new Rect2(-offset, new Vector2(Width, Height)).Grow(10);
            foreach (var stroke in _tracks)
                if (visible.HasPoint(stroke.A))
                    DrawLine(stroke.A + offset, stroke.B + offset, stroke.Ink, stroke.Width);
        }
        return _tracks.Length > 0 && ribbon == sign.Lane;
    }

    private ReturnStroke[] StampReturnTrail(Vector2[] lane, bool light)
    {
        // Sample the same shared approach and individual bends as the files.
        // The closed toe of each shoe points towards the gate.
        var marks = new List<ReturnStroke>();
        Color shade = new("#132b35"), toe = ReturnInk, heel = new("#50b59f");
        float next = 24f;
        int step = 0;
        for (int i = 1; i < lane.Length; i++)
        {
            Vector2 leg = lane[i] - lane[i - 1];
            float length = leg.Length();
            if (length < .01f) continue;
            Vector2 ahead = -leg / length, across = ahead.Orthogonal();
            for (; next < length; next += 13f, step++)
            {
                Vector2 line = lane[i - 1] - ahead * next;
                Vector2 at = line + across * (step % 2 == 0 ? 3.5f : -3.5f);
                if (!Clear(at)) continue;

                void Stroke(float x1, float y1, float x2, float y2, float width, Color color, float lift)
                {
                    marks.Add(new(at + across * x1 + ahead * y1, at + across * x2 + ahead * y2,
                        width, color, lift));
                }

                if (step % 4 < 2)
                {
                    Stroke(0, -2.6f, 0, 3.6f, 8, shade, .97f);
                    Stroke(-2.5f, 2.3f, 2.5f, 2.3f, 2.4f, toe, 1.15f);
                    for (int side = -1; side <= 1; side += 2)
                        Stroke(side * 2.9f, -2.5f, side * 2.4f, 2f, 2, heel, 1.08f);
                }
                else
                {
                    Stroke(0, -3.5f, 0, 3.5f, 5f, shade, .97f);
                    Stroke(0, 0, 0, 3.5f, 3.5f, toe, 1.15f);
                    if (!light) Stroke(0, -3.4f, 0, -1.6f, 3, heel, 1.08f);
                }
            }
            next -= length;
        }
        return marks.ToArray();

        bool Clear(Vector2 at)
        {
            if (!Walkable(at) || IsWater(at)) return false;
            foreach (var post in _posts)
                if (post?.Fire?.DistanceSquaredTo(at) < 15 * 15) return false;
            foreach (var lamp in _townLights)
                if (lamp.Feet.DistanceSquaredTo(at) < 12 * 12) return false;
            return true;
        }
    }
}

internal sealed partial class TownSpatialView
{
    private MeshInstance3D? _returnTrail;
    private FieldView.ReturnStroke[]? _returnStrokes;

    // One depth-tested mesh on the terrain. Sentries, files and the gate
    // can cover these marks as the player orbits the square.
    internal void ShowReturnTrail(FieldView.ReturnStroke[]? marks)
    {
        if (_returnTrail is { } old && (!GodotObject.IsInstanceValid(old) || old.IsQueuedForDeletion()))
            _returnTrail = null;
        if (marks is not { Length: > 0 })
        {
            if (_returnTrail is { Visible: true }) _returnTrail.Hide();
            return;
        }
        if (_returnTrail == null || _returnStrokes != marks)
        {
            _returnStrokes = marks;
            if (_returnTrail == null)
            {
                _returnTrail = new MeshInstance3D
                {
                    Name = "ReturnTrail",
                    CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
                };
                _fortifications.AddChild(_returnTrail);
            }
            using var surface = FieldSurface();
            foreach (var stroke in marks)
            {
                Vector2 wing = stroke.A.DirectionTo(stroke.B).Orthogonal() * (stroke.Width / 2);
                surface.SetColor(stroke.Ink);
                Vector3 a = GroundSpatial(stroke.A - wing, stroke.Lift);
                Vector3 b = GroundSpatial(stroke.A + wing, stroke.Lift);
                Vector3 c = GroundSpatial(stroke.B - wing, stroke.Lift);
                surface.AddVertex(a);
                surface.AddVertex(b);
                surface.AddVertex(c);
                surface.AddVertex(c);
                surface.AddVertex(b);
                surface.AddVertex(GroundSpatial(stroke.B + wing, stroke.Lift));
            }
            var material = FieldMaterial(Colors.White);
            material.ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded;
            material.VertexColorUseAsAlbedo = material.VertexColorIsSrgb = true;
            _returnTrail.Mesh = FinishFieldSurface(surface, material);
        }
        if (!_returnTrail.Visible) _returnTrail.Show();
    }
}
