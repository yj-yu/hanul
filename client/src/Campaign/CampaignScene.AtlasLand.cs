using Godot;

namespace Hanul.Client.Campaign;

public partial class CampaignScene
{
    // Sample while the PNGs are still on the CPU. Keep only the texels the
    // heightfield needs, using the very same fitted coordinates as its mesh.
    private readonly record struct LandSample(float Elevation, ushort Grove);
    private sealed record Relief(Vector2 Origin, float Cell, int Columns, int Rows, bool Light,
        LandSample[] Samples, byte[] Water);
    private Relief? _relief;

    private Relief SampleRelief(CampaignMapArt art, Image heights, Image ids)
    {
        Vector2 origin = FitOf(art.OriginUnits);
        Vector2 span = art.Picture.GetSize() * (_fitScale / art.PixelsPerUnit);
        // A pass in Five Continents can be only eight cells across. Give
        // narrow passes room without enlarging the small scenario grids.
        bool light = GameOptions.LowGraphics;
        int divisions = light ? 204 : 292;
        if (_fitScale < .25f) divisions += light ? 68 : 92;
        float cell = span.X / divisions;
        int columns = Mathf.CeilToInt(span.X / cell) + 1;
        int rows = Mathf.CeilToInt(span.Y / cell) + 1;
        var samples = new LandSample[columns * rows];
        var water = new byte[samples.Length];
        Vector2I size = heights.GetSize();
        // Round each axis in map space before truncating to a source texel.
        int Texel(float start, int at, float extent, int pixels) =>
            Math.Min((int)((start + at * cell - start) / extent * pixels), pixels - 1);
        var xs = new int[columns];
        for (int x = 0; x < columns; x++)
            xs[x] = Texel(origin.X, x, span.X, size.X);
        for (int y = 0; y < rows; y++)
        {
            int ty = Texel(origin.Y, y, span.Y, size.Y);
            for (int x = 0; x < columns; x++)
            {
                int i = x + y * columns;
                Color sample = heights.GetPixel(xs[x], ty);
                water[i] = (byte)sample.G8;
                ushort region = 0;
                if (water[i] <= 2 && Atlas.GrovePatch(x, y, columns, sample.B8, light))
                {
                    Color id = ids.GetPixel(xs[x], ty);
                    region = (ushort)(id.R8 + 256 * id.G8);
                }
                samples[i] = new(sample.R, region);
            }
        }
        return new Relief(origin, cell, columns, rows, light, samples, water);
    }

    // The same water samples that flatten the relief guide the garrison.
    // Keep one byte per vertex instead of reading a texture while panning.
    private (Vector2 Origin, float Cell, int Columns, byte[] Water) _shore;

    private float GarrisonWaterCost(Vector2 feet)
    {
        if (!_atlasActive || _shore.Cell <= 0) return 0;
        Vector2 p = (FitFromScreen(feet) - _shore.Origin) / _shore.Cell;
        int x = Mathf.RoundToInt(p.X), y = Mathf.RoundToInt(p.Y);
        if ((uint)x >= (uint)_shore.Columns || (uint)y >= (uint)(_shore.Water.Length / _shore.Columns))
            return 12000f;
        return _shore.Water[x + y * _shore.Columns] switch
        {
            > 15 => 10000f,
            > 2 => 1400f,
            _ => 0f
        };
    }

    private sealed partial class Atlas
    {
        private const float Shoulder = 1.27f;
        private float _groveCell;
        private readonly List<(int Region, Transform3D Pose)>[] _groves = { new(), new() };

        private sealed class LaneBatch
        {
            internal readonly List<(int From, int To, bool Road, Vector2[] Points, Rect2 Bounds)> Links = new();
            internal Rect2 Bounds;
            internal ulong Known, Drawn;
            internal MeshInstance3D? Model;
        }

        private void LayOutLand(CampaignMapArt art, Relief relief)
        {
            var (origin, cell, columns, rows, _, samples, water) = relief;
            _groveCell = cell;
            int total = columns * rows;
            _scene._shore = (origin, cell, columns, water);
            var clearance = new float[total];
            Array.Fill(clearance, float.PositiveInfinity);
            var roadDistanceSquared = new float[total];
            Array.Fill(roadDistanceSquared, float.PositiveInfinity);
            float unit = Math.Min(1f, _scene._fitScale);
            Vector2 Fit(int col, int row) => origin + new Vector2(col, row) * cell;
            var dx2 = new float[columns];

            // Keep the distance to the edge of a road or a town pad, in
            // cells. A vertex may serve several routes at a busy junction.
            void Level(Vector2 point, float radius, bool road)
            {
                Vector2 g = (point - origin) / cell;
                int reach = Mathf.CeilToInt(radius / cell) + 5;
                int x = Mathf.RoundToInt(g.X), y = Mathf.RoundToInt(g.Y);
                int left = Math.Max(0, x - reach), right = Math.Min(columns - 1, x + reach);
                int bottom = Math.Min(rows - 1, y + reach);
                for (int i = left; i <= right; i++)
                {
                    float dx = origin.X + i * cell - point.X;
                    dx2[i] = dx * dx;
                }
                for (int j = Math.Max(0, y - reach); j <= bottom; j++)
                {
                    float dy = origin.Y + j * cell - point.Y;
                    float dy2 = dy * dy;
                    int row = j * columns;
                    for (int i = left; i <= right; i++)
                    {
                        int at = row + i;
                        float d2 = dx2[i] + dy2;
                        if (road)
                        {
                            if (d2 < roadDistanceSquared[at]) roadDistanceSquared[at] = d2;
                        }
                        else
                            clearance[at] = Math.Min(clearance[at], (Mathf.Sqrt(d2) - radius) / cell);
                    }
                }
            }

            float shoulder = unit * Shoulder;
            // About sixteen regions per square, regardless of scenario scale.
            // A dense square can fill several batches of 64 independent links.
            float laneCell = 4f * cell * Mathf.Sqrt(total / (float)Math.Max(1, _scene.World.RegionCount));
            var active = new Dictionary<Vector2I, LaneBatch>();
            for (int a = 0; a < _scene.World.RegionCount; a++)
            {
                if (_scene.World.IsSea(a)) continue;
                bool seat = _scene.World.RegionData(a).Capital || _scene._seats.Contains(a);
                Level(_scene._regionPixels[a], (seat ? 20f : 16.5f) * unit, road: false);
                foreach (int b in _scene.World.TravelLinksOf(a))
                {
                    if (b <= a || _scene.World.IsSea(b)) continue;
                    Vector2 start = _scene._regionPixels[a];
                    int count = Mathf.Max(4, Mathf.CeilToInt(start.DistanceTo(_scene._regionPixels[b]) / cell));
                    var points = new Vector2[count + 1];
                    for (int k = 0; k <= count; k++)
                    {
                        points[k] = _scene.MapTravelPoint(a, b, k / (float)count);
                        Level(points[k], shoulder, road: true);
                    }
                    // Seasonal crossings keep the original passable/closed symbol.
                    if (!_scene.World.LinksOf(a).Contains(b)) continue;
                    var key = (Vector2I)((points[count / 2] - origin) / laneCell).Floor();
                    if (!active.TryGetValue(key, out var batch) || batch.Links.Count == 64)
                    {
                        batch = new LaneBatch();
                        active[key] = batch;
                        _laneBatches.Add(batch);
                    }
                    var bounds = new Rect2(start, Vector2.Zero);
                    foreach (var point in points) bounds = bounds.Expand(point);
                    batch.Links.Add((a, b, _scene.World.IsRoad(a, b), points, bounds));
                }
            }

            var vertices = new Vector3[total];
            var uv = new Vector2[total];
            var indices = new int[6 * (columns - 1) * (rows - 1)];
            int at = 0;
            var trees = new List<(int Cell, int Region, int Kind)>();
            for (int y = 0; y < rows; y++)
                for (int x = 0; x < columns; x++)
                {
                    int i = x + y * columns;
                    Vector2 fit = Fit(x, y);
                    uv[i] = fit;
                    LandSample sample = samples[i];
                    // All roads share a shoulder. Only the nearest sample can
                    // lower the ground, so take one root per vertex, not per bend.
                    float margin = (Mathf.Sqrt(roadDistanceSquared[i]) - shoulder) / cell;
                    clearance[i] = Math.Min(clearance[i], margin);
                    // Allow the full triangle diagonal plus a margin for
                    // points between the samples along a road. Beyond the
                    // shoulder let the ground climb toward the painted ridge.
                    float elevation = water[i] > 2 ? 0 : Mathf.Max(0, sample.Elevation - .06f);
                    float heightLimit = Mathf.Max(0f, clearance[i] - 1.55f) * .77f;
                    float h = Math.Min(elevation * 3.35f, heightLimit) * cell;
                    vertices[i] = At(fit, h);
                    if (sample.Grove != 0 && clearance[i] > 1.6f)
                    {
                        int region = art.RegionForTexel(sample.Grove);
                        if (region >= 0)
                            trees.Add((i, region, sample.Elevation > .36f || (Scatter((uint)i) & 1024) == 0 ? 1 : 0));
                    }
                    if (x == 0 || y == 0) continue;
                    indices[at++] = i - columns - 1;
                    indices[at++] = i - columns;
                    indices[at++] = i;
                    indices[at++] = i;
                    indices[at++] = i - 1;
                    indices[at++] = i - columns - 1;
                }

            // Painted mountains can meet a river in one texel. Bound the
            // grade in both directions without lifting water, roads or gates.
            // Plant only after both sweeps so feet stay on their vertices.
            float rise = cell * .68f;
            for (int i = 0; i < total; i++)
            {
                if (i >= columns) vertices[i].Y = Math.Min(vertices[i].Y, vertices[i - columns].Y + rise);
                if (i % columns > 0) vertices[i].Y = Math.Min(vertices[i].Y, vertices[i - 1].Y + rise);
            }
            for (int i = total - 1; i >= 0; i--)
            {
                if (i + columns < total) vertices[i].Y = Math.Min(vertices[i].Y, vertices[i + columns].Y + rise);
                if ((i + 1) % columns > 0) vertices[i].Y = Math.Min(vertices[i].Y, vertices[i + 1].Y + rise);
            }
            RememberGateGround(vertices);
            foreach (var (index, region, kind) in trees)
            {
                uint hash = Scatter((uint)index);
                float scale = cell * (.182f + ((hash >> 13) & 15) * .005f);
                // Keep the shaded sides facing away from the same sky light.
                float turn = ((hash >> 24) / 255f - .5f) * .74f;
                var pose = new Transform3D(new Basis(Vector3.Up, turn).Scaled(Vector3.One * scale), vertices[index]);
                _groves[kind].Add((region, pose));
            }

            using var arrays = new Godot.Collections.Array();
            arrays.Resize((int)Mesh.ArrayType.Max);
            arrays[(int)Mesh.ArrayType.Vertex] = vertices;
            arrays[(int)Mesh.ArrayType.TexUV] = uv;
            arrays[(int)Mesh.ArrayType.Index] = indices;
            var ground = new ArrayMesh();
            ground.AddSurfaceFromArrays(Mesh.PrimitiveType.Triangles, arrays);
            _land.AddChild(new MeshInstance3D { Mesh = ground, MaterialOverride = _material });
            for (int kind = 0; kind < _groves.Length; kind++)
            {
                var forest = new MultiMesh { TransformFormat = MultiMesh.TransformFormatEnum.Transform3D,
                    InstanceCount = _groves[kind].Count };
                _woods.Add((forest, kind == 1));
                _land.AddChild(new MultiMeshInstance3D { Multimesh = forest });
            }
        }

        // Overlapping, offset cells leave open pasture between stands.
        internal static bool GrovePatch(int x, int y, int columns, int cover, bool light)
        {
            if (cover is < 48 or >= 200 || (Scatter((uint)(x + y * columns)) & 255) >= cover * (light ? 1.3f : 1.64f))
                return false;
            uint broad = Scatter((uint)(x / 6 + y / 5 * columns));
            uint edge = Scatter((uint)((x + 3) / 5 + (y + 1) / 4 * columns));
            return broad % 3 == 0 || edge % 7 < (light ? 1 : 2);
        }

        private static uint Scatter(uint cell)
        {
            uint key = unchecked(cell * 0x9E3779B9u);
            key = unchecked((key ^ (key >> 16)) * 0x85EBCA6Bu);
            return key ^ (key >> 13);
        }

        private void ShowKnownGroves(float zoom)
        {
            // Keep roots at the final heightfield vertices. Only the crowns
            // and trunks compensate for the terrain's compressed verticals.
            float span = Mathf.Min(1f, 9.3f / (_groveCell * zoom));
            Vector3 scale = new(span, span / _land.Scale.Y, span);
            for (int k = 0; k < _groves.Length; k++)
            {
                var forest = _woods[k].Instances;
                int next = 0;
                foreach (var (region, pose) in _groves[k])
                    if (_known[region])
                        forest.SetInstanceTransform(next++, new Transform3D(pose.Basis.Scaled(scale), pose.Origin));
                forest.VisibleInstanceCount = next;
            }
        }

        private void ShowLanes(float unit, bool discovery)
        {
            // Bounds include every bend. Pad for the full strip and the
            // subpixel shift from lifting it slightly above the terrain.
            float shoulder = Shoulder * Math.Min(1f, _scene._fitScale);
            var view = new Rect2(_scene.FitFromScreen(MapFrame.Position), MapFrame.Size / _scene._zoom)
                .Grow(shoulder + 1f / _scene._zoom);
            foreach (var batch in _laneBatches)
            {
                if (discovery)
                {
                    ulong mask = 0;
                    for (int i = 0; i < batch.Links.Count; i++)
                    {
                        var link = batch.Links[i];
                        if (!_known[link.From] || !_known[link.To]) continue;
                        batch.Bounds = mask == 0 ? link.Bounds : batch.Bounds.Merge(link.Bounds);
                        mask |= 1UL << i;
                    }
                    batch.Known = mask;
                }

                // Retain the last mesh across pans and zooms. A discovery
                // outside this view can wait until the batch comes into view.
                bool visible = unit >= .45f && batch.Known != 0 && batch.Bounds.Intersects(view);
                if (visible && batch.Known != batch.Drawn)
                {
                    var mesh = LaneMesh(batch, shoulder);
                    if (batch.Model == null)
                    {
                        batch.Model = new MeshInstance3D { Mesh = mesh, MaterialOverride = _lane };
                        _land.AddChild(batch.Model);
                    }
                    else batch.Model.Mesh = mesh;
                    batch.Drawn = batch.Known;
                }
                if (batch.Model is { } model && model.Visible != visible) model.Visible = visible;
            }
        }

        private static ArrayMesh LaneMesh(LaneBatch batch, float unit)
        {
            int samples = 0, segments = 0;
            for (int i = 0; i < batch.Links.Count; i++)
            {
                if ((batch.Known & (1UL << i)) == 0) continue;
                int length = batch.Links[i].Points.Length;
                samples += length;
                segments += length - 1;
            }
            var vertices = new Vector3[samples * 2];
            var offsets = new Vector2[vertices.Length];
            var uv = new Vector2[vertices.Length];
            var indices = new int[segments * 6];
            int next = 0, first = 0;
            for (int link = 0; link < batch.Links.Count; link++)
            {
                if ((batch.Known & (1UL << link)) == 0) continue;
                var (_, _, road, points, _) = batch.Links[link];
                // Restart both grain and triangles at each independent strip.
                // UV2 keeps its shoulder offsets for the close-zoom shader.
                float along = 0;
                for (int i = 0; i < points.Length; i++)
                {
                    Vector2 tangent = points[Math.Min(i + 1, points.Length - 1)] - points[Math.Max(0, i - 1)];
                    Vector3 side = At(tangent.Orthogonal().Normalized() * unit);
                    Vector3 centre = At(points[i], road ? .09f : .06f);
                    if (i > 0) along += points[i].DistanceTo(points[i - 1]);
                    int v = next;
                    next += 2;
                    vertices[v] = centre - side;
                    vertices[v + 1] = centre + side;
                    offsets[v] = new(-side.X, -side.Z);
                    offsets[v + 1] = -offsets[v];
                    // Signed distance distinguishes a made road from a trail.
                    float run = (1f + along / unit) * (road ? 1f : -1f);
                    uv[v] = new(-1f, run);
                    uv[v + 1] = new(1f, run);
                    if (i == 0) continue;
                    indices[first++] = v - 2;
                    indices[first++] = v - 1;
                    indices[first++] = v;
                    indices[first++] = v;
                    indices[first++] = v - 1;
                    indices[first++] = v + 1;
                }
            }
            using var arrays = new Godot.Collections.Array();
            arrays.Resize((int)Mesh.ArrayType.Max);
            arrays[(int)Mesh.ArrayType.Vertex] = vertices;
            arrays[(int)Mesh.ArrayType.TexUV] = uv;
            arrays[(int)Mesh.ArrayType.TexUV2] = offsets;
            arrays[(int)Mesh.ArrayType.Index] = indices;
            var lane = new ArrayMesh();
            lane.AddSurfaceFromArrays(Mesh.PrimitiveType.Triangles, arrays);
            return lane;
        }

        private const string LaneShader = """
            shader_type spatial;
            render_mode unshaded, cull_disabled;
            uniform float breadth = 1.0;
            uniform float night;
            void vertex() {
                float width = UV.y > 0.0 ? breadth : breadth * (.8 + .15 * breadth);
                VERTEX.xz -= UV2 * (1.0 - width);
            }
            void fragment() {
                float road = step(0.0, UV.y);
                vec3 clay = mix(vec3(.77, .58, .38), vec3(.92, .76, .49), road);
                vec3 earth = vec3(.34, .24, .21);
                // At a pixel across, a full dark rim breaks the line into dots.
                float rim = 1.0 - .64 * smoothstep(.54, 1.0, breadth);
                float edge = smoothstep(.53, .94, abs(UV.x)) * rim;
                float grain = fract(floor(abs(UV.y) * .77) * .382);
                vec3 track = mix(clay * (.96 + .08 * grain), earth, edge);
                ALBEDO = mix(track, track * vec3(.93, .94, 1.2), night);
            }
            """;
    }
}
