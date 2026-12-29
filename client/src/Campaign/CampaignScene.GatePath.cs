using Godot;

namespace Hanul.Client.Campaign;

public partial class CampaignScene
{
    private sealed partial class Atlas
    {
        private MeshInstance3D? _gateLanding, _gateRamp;
        private (GateWalker Walker, Vector2 Centre, float Zoom, bool Night, bool Watch, bool Low, int Obstacles)? _gatePathView;
        private (AtlasTown.Pigments Paint, bool Night, bool Wood, bool Low)? _gatePathFinish;
        private ushort[]? _gateGround;

        // Capture the finished relief once, after the two slope limits. The
        // player can stand beyond the level town pad at intermediate zoom.
        private void RememberGateGround(Vector3[] vertices)
        {
            _gateGround = new ushort[vertices.Length];
            for (int i = 0; i < vertices.Length; i++)
                _gateGround[i] = (ushort)Math.Clamp(Mathf.CeilToInt(vertices[i].Y * 256f), 0, ushort.MaxValue);
        }

        // Sample the very same two triangles as LayOutLand, in fit coordinates.
        private float GateGround(Vector2 fit)
        {
            var (origin, cell, columns, _) = _scene._shore;
            if (_gateGround is not { } h || cell <= 0) return 0;
            Vector2 p = (fit - origin) / cell;
            int x = Mathf.FloorToInt(p.X), y = Mathf.FloorToInt(p.Y);
            if ((uint)x >= columns - 1 || (uint)y >= h.Length / columns - 1) return 0;
            int i = y * columns + x;
            float u = p.X - x, v = p.Y - y;
            float a = h[i], b = h[i + 1], c = h[i + columns], d = h[i + columns + 1];
            return (u + v <= 1 ? a + (b - a) * u + (c - a) * v
                : d + (b - d) * (1 - v) + (c - d) * (1 - u)) / 256f;
        }

        // MapLayer calls this after both the camera and the formation solver.
        // The latter can move the walker while the paused atlas skips a frame.
        internal void RefreshGatePath() => PlaceGatePath(_zoom);

        private void PlaceGatePath(float zoom)
        {
            if (_scene._gateWalker is not { } walker || !_known[walker.Region]
                || _settlements[walker.Region].Model is not { Visible: true } town
                || _settlements[walker.Region].Style is not { } style)
            {
                if (_gatePathView == null) return;
                _gatePathView = null;
                _gateLanding?.Hide();
                _gateRamp?.Hide();
                _view.RenderTargetUpdateMode = SubViewport.UpdateMode.Once;
                return;
            }

            bool watch = _watch?.Region == walker.Region;
            bool night = _night == true;
            var view = (walker, _centre, zoom, night, watch, GameOptions.LowGraphics, _scene._settlementObstacles.Count);
            if (_gatePathView == view) return;
            _gatePathView = view;
            _view.RenderTargetUpdateMode = SubViewport.UpdateMode.Once;

            bool wood = walker.Planks || style.Gate is AtlasTown.GateForm.Harbour or AtlasTown.GateForm.Landing;
            if (_gateLanding == null)
            {
                _land.AddChild(_gateLanding = new MeshInstance3D());
                _land.AddChild(_gateRamp = new MeshInstance3D());
            }
            MeshInstance3D ramp = _gateRamp!;
            var finish = (style.Colours, night, wood, GameOptions.LowGraphics);
            if (_gatePathFinish != finish)
            {
                _gatePathFinish = finish;
                (_gateLanding.Mesh, ramp.Mesh) = GatePaving(AtlasTown.Palette(style, night), wood);
            }

            // All horizontal dimensions are logical pixels in the land frame.
            // Its Z stretch cancels the camera pitch. Only the height term
            // changes the on-screen Y of the walker's point of contact.
            float unit = 1f / zoom, vertical = unit / _land.Scale.Y;
            float lift = Mathf.Cos(Mathf.DegToRad(CameraTilt(zoom))) / vertical;
            float span = walker.Small ? .65f : 1f;
            float step = (wood ? 1.1f : .85f) * vertical;
            Vector2 fit = _scene.FitFromScreen(walker.Feet);
            float height = GateGround(fit) + step;
            for (int i = 0; i < 7; i++)
            {
                fit = _scene.FitFromScreen(walker.Feet + Vector2.Down * (lift * height));
                float next = GateGround(fit) + step;
                if (Mathf.Abs(next - height) < .03f * vertical || i == 6) break;
                height = next;
            }
            Vector3 foot = At(fit, height);
            Vector3 sill = AtlasTown.Threshold(_settlements[walker.Region].Seat);
            Vector3 start = town.Transform * (sill + Vector3.Back * .72f);
            Vector3 axis = town.Transform.Basis.Z.Normalized();
            Vector3 run = foot - start;
            run.Y = 0;
            Vector3 along = run.Normalized();
            Vector2 gap = walker.Feet - walker.Sill;
            bool link = !watch && !walker.Small && gap.Y >= 10 && Mathf.Abs(gap.X) < gap.Y
                && along.Dot(axis) > .64f && run.Length() > 7 * unit;
            if (link)
            {
                Rect2 walls = _scene.SettlementBounds(walker.Region, _scene._projectedRegions[walker.Region]);
                Rect2 path = new Rect2(walker.Sill, Vector2.Zero).Expand(walker.Feet).Grow(3);
                foreach (Rect2 obstacle in _scene._settlementObstacles)
                    if (obstacle != walls && path.Intersects(obstacle)) { link = false; break; }
            }
            if (!link) along = axis;
            Vector3 across = Vector3.Up.Cross(along);
            _gateLanding.Transform = new Transform3D(new Basis(across * (unit * span),
                Vector3.Up * vertical, along * (unit * span)), foot);
            _gateLanding.Show();
            if (!link)
            {
                ramp.Hide();
                return;
            }

            // Tuck each end under its lip. The highest road in the atlas
            // rises by at most .36 logical pixels after relief compression.
            start.Y = Mathf.Max(.61f * vertical, start.Y - .16f * vertical);
            Vector3 end = foot - along * (5f * unit) - Vector3.Up * (.14f * vertical);
            float width = Mathf.Clamp(town.Transform.Basis.X.Length() * 3.3f, 2.8f * unit, 6f * unit);
            // A high bank can cross the short approach on the regional map.
            // Keep just the landing if the walking surface would disappear.
            for (int i = 1; i <= 4; i++)
            {
                Vector3 p = start.Lerp(end, i * .2f);
                if (GateGround(new(p.X, p.Z * Rise)) + .18f * vertical < p.Y) continue;
                ramp.Hide();
                return;
            }
            ramp.Transform = new Transform3D(new Basis(across * width, Vector3.Up * vertical, end - start), start);
            ramp.Show();
        }

        // One opaque surface each for the platform and its optional approach.
        // The approach uses a unit run so zooming and panning only change poses.
        private static (Mesh Landing, Mesh Ramp) GatePaving(AtlasTown.Paint p, bool wood)
        {
            Color top = wood ? p.Wall.Lerp(p.Trim, .42f) : p.Wall.Lerp(p.Shade, .19f);
            Color face = top.Lerp(p.Shade, .63f), edge = top.Lerp(p.Crest, .42f);
            using var pad = new StoryGeometry();
            using var ramp = new StoryGeometry();
            // Leave the back step and bollards above the brass foot ring.
            pad.Cap(new(0, -.28f, -1), 18.5f, 9.5f, 1.55f, p.Shade, face, p.Ink);
            int courses = GameOptions.LowGraphics ? 1 : wood ? 4 : 2;
            float depth = 9.5f / courses;
            for (int i = 0; i < courses; i++)
                pad.Cap(new(0, 0, -5.75f + (i + .5f) * depth), 17.8f, depth - .22f, .31f,
                    i % 2 == 0 ? top : top.Lerp(edge, .52f), face, p.Shade);
            if (wood && !GameOptions.LowGraphics)
                for (int side = -1; side <= 1; side += 2)
                    pad.Cap(new(side * 8.3f, 1.5f, -4.6f), 1.6f, 1.6f, 3f, edge, face, p.Ink);

            int pieces = GameOptions.LowGraphics ? 2 : wood ? 8 : 5;
            for (int i = 0; i < pieces; i++)
            {
                float a = i / (float)pieces, b = (i + 1) / (float)pieces;
                ramp.Face(new(-.38f, 0, a), new(.38f, 0, a), new(.38f, 0, b), new(-.38f, 0, b),
                    i % 2 == 0 ? top : top.Lerp(face, wood ? .37f : .17f));
            }
            for (int side = -1; side <= 1; side += 2)
            {
                float inner = side * .38f, outer = side * .5f;
                ramp.Face(new(inner, 0, 0), new(outer, 0, 0), new(outer, 0, 1), new(inner, 0, 1),
                    side < 0 ? edge : face);
                ramp.Face(new(outer, 0, 0), new(outer, 0, 1), new(outer, -2, 1), new(outer, -2, 0), p.Shade);
            }
            return (pad.Finish(), ramp.Finish());
        }
    }
}
