using Godot;
using BitOperations = System.Numerics.BitOperations;

namespace Hanul.Client.Campaign;

public partial class CampaignScene
{
    // Sample while the PNGs are still on the CPU. Keep only the texels the
    // heightfield needs, using the very same fitted coordinates as its mesh.
    private readonly record struct LandSample(float Elevation, ushort Grove);
    private sealed record Relief(Vector2 Origin, float Cell, int Columns, int Rows, bool Light,
        LandSample[] Samples, byte[] Water)
    {
        internal Atlas.RoadSurvey? Survey;
    }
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
        private const float Shoulder = 1.65f;
        private float _groveCell;
        private readonly List<(int Region, Transform3D Pose)>[] _groves = { new(), new() };

        internal sealed class LaneBatch
        {
            internal readonly List<(int From, int To, bool Road, Vector2[] Points, Rect2 Bounds)> Links = new();
            internal Rect2 Bounds;
            internal ulong Known, Drawn;
            internal MeshInstance3D? Model;
        }

        // The road network, passes and capital sites are immutable for a
        // campaign. Process complete regions, keeping the original order
        // whether the traveller waits in the field or opens the atlas early.
        internal sealed class RoadSurvey
        {
            internal readonly List<LaneBatch> Batches = new();
            internal readonly float[] Clearance;
            private readonly Dictionary<Vector2I, LaneBatch> _active = new();
            private int _next;

            internal RoadSurvey(Relief relief)
            {
                Clearance = new float[relief.Columns * relief.Rows];
                Array.Fill(Clearance, float.PositiveInfinity);
            }

            internal bool Advance(CampaignScene scene, Relief relief, bool finish)
            {
                var (origin, cell, columns, rows, _, _, _) = relief;
                int total = columns * rows;
                float unit = Math.Min(1f, scene._fitScale);
                var clearance = Clearance;
                // A vertex can lift six triangles. In grid coordinates this fan
                // spans ±1 in x, y and x+y (same diagonal as GateGround). Test
                // that hexagon against a whole road segment, not a row of wide
                // circles which erase every ridge between two nearby passes.
                void Level(Vector2 from, Vector2 to, float radius)
                {
                    Vector2 a = (from - origin) / cell, b = (to - origin) / cell;
                    float width = radius / cell + .001f;
                    Vector2 normal = (b - a).Orthogonal().Normalized();
                    float support = Math.Max(Math.Max(Math.Abs(normal.X), Math.Abs(normal.Y)), Math.Abs(normal.X - normal.Y));
                    float minX = Math.Min(a.X, b.X) - 1, maxX = Math.Max(a.X, b.X) + 1;
                    float minY = Math.Min(a.Y, b.Y) - 1, maxY = Math.Max(a.Y, b.Y) + 1;
                    float minSum = Math.Min(a.X + a.Y, b.X + b.Y) - 1, maxSum = Math.Max(a.X + a.Y, b.X + b.Y) + 1;
                    // Past 1.5 cells the grade sweeps take over and even the
                    // largest canopy fits. Don't visit the same hillside again.
                    float reach = width + 1.5f;
                    int left = Math.Max(0, Mathf.CeilToInt(minX - reach));
                    int right = Math.Min(columns - 1, Mathf.FloorToInt(maxX + reach));
                    int bottom = Math.Min(rows - 1, Mathf.FloorToInt(maxY + reach));
                    for (int j = Math.Max(0, Mathf.CeilToInt(minY - reach)); j <= bottom; j++)
                    {
                        float y = Math.Max(minY - j, j - maxY);
                        float dy = j - a.Y;
                        int row = j * columns;
                        for (int i = left; i <= right; i++)
                        {
                            float dx = i - a.X;
                            float x = Math.Max(minX - i, i - maxX);
                            float diagonal = Math.Max(minSum - (i + j), i + j - maxSum) * .70710678f;
                            float edge = support == 0f
                                ? MathF.Sqrt(dx * dx + dy * dy) - 1.414214f
                                : Math.Abs(dx * normal.X + dy * normal.Y) - support;
                            float gap = Math.Max(Math.Max(x, y), Math.Max(diagonal, edge)) - width;
                            clearance[row + i] = Math.Min(clearance[row + i], gap);
                        }
                    }
                }

                float shoulder = unit * Shoulder;
                // About sixteen regions per square, regardless of scenario scale.
                // A dense square can fill several batches of 64 independent links.
                float laneCell = 4f * cell * Mathf.Sqrt(total / (float)Math.Max(1, scene.World.RegionCount));
                long startTime = finish ? 0 : System.Diagnostics.Stopwatch.GetTimestamp();
                int regions = scene.World.RegionCount;
                int stop = finish ? regions : Math.Min(_next + 32, regions);
                while (_next < stop)
                {
                    int a = _next;
                    if (!finish && a % 4 == 0 && System.Diagnostics.Stopwatch.GetElapsedTime(startTime).TotalMilliseconds >= 1)
                        break;
                    _next++;
                    if (scene.World.IsSea(a)) continue;
                    var place = scene.World.RegionData(a);
                    bool seat = place.Capital || scene._seats.Contains(a);
                    // Keep the harbour apron clear. Inland walls and stairs
                    // fit within thirteen map units even at the widest yaw.
                    var start = scene._regionPixels[a];
                    Level(start, start, (seat ? 20f : place.Port ? 16.5f : 13f) * unit);
                    foreach (int b in scene.World.TravelLinksOf(a))
                    {
                        if (b <= a || scene.World.IsSea(b)) continue;
                        var end = scene._regionPixels[b];
                        var bend = scene._wayMarks?.BendOf(a, b);
                        int count = Mathf.Max(4, Mathf.CeilToInt(start.DistanceTo(end) / cell));
                        var points = new Vector2[count + 1];
                        for (int k = 0; k <= count; k++)
                        {
                            points[k] = WayMarks.OnWay(start, end, bend, k / (float)count);
                            if (k > 0) Level(points[k - 1], points[k], shoulder);
                        }
                        // Seasonal crossings keep the original passable/closed symbol.
                        if (!scene.World.LinksOf(a).Contains(b)) continue;
                        var key = (Vector2I)((points[count / 2] - origin) / laneCell).Floor();
                        if (!_active.TryGetValue(key, out var batch) || batch.Links.Count == 64)
                        {
                            batch = new LaneBatch();
                            _active[key] = batch;
                            Batches.Add(batch);
                        }
                        var bounds = new Rect2(start, Vector2.Zero);
                        foreach (var point in points) bounds = bounds.Expand(point);
                        batch.Links.Add((a, b, scene.World.IsRoad(a, b), points, bounds));
                    }
                }
                return _next == regions;
            }
        }

        private List<LaneBatch> LayOutLand(CampaignMapArt art, Relief relief)
        {
            var (origin, cell, columns, rows, _, samples, water) = relief;
            _groveCell = cell;
            int total = columns * rows;
            _scene._shore = (origin, cell, columns, water);
            var survey = relief.Survey ?? new RoadSurvey(relief);
            survey.Advance(_scene, relief, finish: true);
            var clearance = survey.Clearance;
            Vector2 Fit(int col, int row) => origin + new Vector2(col, row) * cell;

            var vertices = new Vector3[total];
            var uv = new Vector2[total];
            var trees = new List<(int Cell, int Region, int Kind)>();
            // Even the coarse grids on smaller continents have to fit in the
            // paint margin. Frame caps vertical zoom at 4, cos(39°) < .78.
            float peak = Math.Min(cell * 3.35f, (Margin - 1f) / (4f * .78f));
            for (int y = 0; y < rows; y++)
                for (int x = 0; x < columns; x++)
                {
                    int i = x + y * columns;
                    Vector2 fit = Fit(x, y);
                    uv[i] = fit;
                    LandSample sample = samples[i];
                    // A positive gap leaves the entire fan off the lane.
                    // Its rim is already a level step down towards the road.
                    float elevation = water[i] > 2 ? 0 : Mathf.Max(0, sample.Elevation - .06f);
                    float heightLimit = clearance[i] <= 0f ? 0f : .29f + clearance[i] * .96f;
                    float h = Math.Min(elevation * peak, heightLimit * cell);
                    vertices[i] = At(fit, h);
                    // A sparse fringe leaves gaps between the reduced
                    // crowns in a pass without multiplying the grove count.
                    if (sample.Grove != 0 && clearance[i] > -.04f
                        && (clearance[i] >= 1.1f || (Scatter((uint)i) & 1) == 0))
                    {
                        int region = art.RegionForTexel(sample.Grove);
                        if (region >= 0)
                            trees.Add((i, region, sample.Elevation > .36f || (Scatter((uint)i) & 1024) == 0 ? 1 : 0));
                    }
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
                // The fan contains a disk of radius 1/sqrt(2). Smaller
                // trees at the verge leave the road clear of their crowns.
                float scale = cell * Math.Min(.165f + ((hash >> 13) & 15) * .0075f, (clearance[index] + .70f) * .12f);
                // Keep roots on the surveyed heights and lean the upper branches into the glade.
                // Near a lane the whole stand, including its crown, stays inside the cleared fan.
                float open = Mathf.SmoothStep(1.7f, 3.8f, clearance[index]);
                float turn = ((hash >> 24) / 255f - .5f) * 1.18f;
                var axes = new Basis(Vector3.Up, turn);
                axes.Y = new Vector3((((hash >> 4) & 15) - 7.5f) * .037f * open,
                    .88f + ((hash >> 20) & 15) * .022f, (((hash >> 9) & 15) - 7.5f) * .034f * open);
                var pose = new Transform3D(axes.Scaled(Vector3.One * scale), vertices[index]);
                _groves[kind].Add((region, pose));
            }

            // Reuse the earthwork buffer for a single field of light. A
            // little of the underlying painted slope survives on a level
            // terrace. Water stays flat. Shared vertices avoid lighting
            // seams at triangle boundaries, even with the coarsest grid.
            var slope = clearance;
            float grade = .64f / cell;
            for (int i = 0; i < total; i++)
                slope[i] = water[i] > 2 ? 0f : vertices[i].Y * grade + Math.Max(0f, samples[i].Elevation - .06f) * 1.2f;
            var light = new Vector2[total];
            for (int y = 1; y + 1 < rows; y++)
                for (int x = 1; x + 1 < columns; x++)
                {
                    int i = x + y * columns;
                    if (water[i] > 2) continue;
                    float west = slope[i - 1], east = slope[i + 1], north = slope[i - columns], south = slope[i + columns];
                    // Northwest-facing slopes catch the sun. Convex crests
                    // see more sky than a notch between two ridges.
                    float sun = (east - west) * .24f + (south - north) * .17f;
                    float sky = (slope[i] * 4 - west - east - north - south) * .12f;
                    light[i] = new Vector2(Math.Clamp(sun, -.30f, .25f), Math.Clamp(sky, -.14f, .12f));
                }

            _ground = new GroundGrid(columns, rows, vertices, uv, light, water);
            for (int kind = 0; kind < _groves.Length; kind++)
            {
                var forest = new MultiMesh { TransformFormat = MultiMesh.TransformFormatEnum.Transform3D,
                    InstanceCount = _groves[kind].Count };
                _woods.Add((forest, kind == 1));
                _land.AddChild(new MultiMeshInstance3D { Multimesh = forest });
            }
            return survey.Batches;
        }

        // A zoomed-in gate used to submit every triangle on every continent.
        // Upload a block on its first visit and let the camera cull its mesh
        // afterwards. The shared edge vertices, lighting and diagonal are
        // identical at all zoom levels, including the last partial blocks.
        private sealed class GroundGrid(int columns, int rows, Vector3[] positions, Vector2[] uv, Vector2[] light, byte[] water)
        {
            private const int Span = 48;
            private readonly bool[,] _built = new bool[(columns + Span - 2) / Span, (rows + Span - 2) / Span];
            private int _count;

            internal bool Cover(Rect2 view, Node3D land, ShaderMaterial material)
            {
                for (int y = 0; y < rows - 1; y += Span)
                {
                    int h = Math.Min(rows - y, Span + 1);
                    for (int x = 0; x < columns - 1; x += Span)
                    {
                        if (_built[x / Span, y / Span]) continue;
                        int w = Math.Min(columns - x, Span + 1);
                        int start = y * columns + x;
                        var bounds = new Rect2(uv[start], uv[start + (h - 1) * columns + w - 1] - uv[start]);
                        if (!view.Intersects(bounds, includeBorders: true)) continue;
                        land.AddChild(new MeshInstance3D { Mesh = Block(start, w, h), MaterialOverride = material });
                        _built[x / Span, y / Span] = true;
                        _count++;
                    }
                }
                return _count == _built.Length;
            }

            private ArrayMesh Block(int start, int w, int h)
            {
                // Each row has at most 49 vertices. Keep the entire block rim
                // and every vertex within one cell of land. The omitted points
                // have zero height and exposure, and so do all their neighbours.
                // Water, borders and fog still sample the full chart in the shader.
                System.Span<ulong> keep = stackalloc ulong[Span + 1];
                ulong full = (1UL << w) - 1, edges = 1UL | (1UL << (w - 1));
                ulong previous = 0, current = 0;
                int count = 2 * w;
                for (int row = 0; row < h; row++)
                {
                    ulong next = 0;
                    int src = start + row * columns;
                    for (int x = 0; x < w; x++)
                        if (water[src + x] <= 2) next |= 1UL << x;
                    if (row >= 2)
                    {
                        ulong dry = previous | current | next;
                        keep[row - 1] = edges | ((dry | (dry << 1) | (dry >> 1)) & full);
                        count += BitOperations.PopCount(keep[row - 1]);
                    }
                    previous = current;
                    current = next;
                }
                keep[0] = keep[h - 1] = full;
                var points = new Vector3[count];
                var coords = new Vector2[count];
                var exposure = new Vector2[count];
                // Each strip uses one triangle per interval on either bank.
                // The top and bottom rows are each used once, all others twice.
                var indices = new int[6 * (count - w - h + 1)];
                int at = 0, dst = 0, first = 0;
                for (int row = 0; row < h; row++)
                {
                    int src = start + row * columns;
                    int upper = first, lower = first = dst;
                    for (ulong bits = keep[row]; bits != 0; bits &= bits - 1)
                    {
                        int i = src + BitOperations.TrailingZeroCount(bits);
                        points[dst] = positions[i];
                        coords[dst] = uv[i];
                        exposure[dst++] = light[i];
                    }
                    if (row == 0) continue;
                    // Stitch the two ordered rows without T-junctions. On a
                    // tie advance the upper edge first, preserving the exact
                    // top-right to bottom-left diagonal sampled by GateGround.
                    ulong top = keep[row - 1] & ~1UL, bottom = keep[row] & ~1UL;
                    while ((top | bottom) != 0)
                    {
                        if (BitOperations.TrailingZeroCount(top) <= BitOperations.TrailingZeroCount(bottom))
                        {
                            indices[at++] = upper;
                            indices[at++] = ++upper;
                            indices[at++] = lower;
                            top &= top - 1;
                        }
                        else
                        {
                            indices[at++] = lower + 1;
                            indices[at++] = lower++;
                            indices[at++] = upper;
                            bottom &= bottom - 1;
                        }
                    }
                }
                using var arrays = new Godot.Collections.Array();
                arrays.Resize((int)Mesh.ArrayType.Max);
                arrays[(int)Mesh.ArrayType.Vertex] = points;
                arrays[(int)Mesh.ArrayType.TexUV] = coords;
                arrays[(int)Mesh.ArrayType.TexUV2] = exposure;
                arrays[(int)Mesh.ArrayType.Index] = indices;
                var ground = new ArrayMesh();
                ground.AddSurfaceFromArrays(Mesh.PrimitiveType.Triangles, arrays);
                return ground;
            }
        }

        private GroundGrid? _ground;
        private Rect2 _groveView;

        private void ShowLandscape(float zoom, bool refresh)
        {
            // The tallest projected peak fits in Margin. Also reserve space
            // for overhanging crowns and a short pan before updating instances.
            var view = new Rect2(_scene.FitFromScreen(MapFrame.Position), MapFrame.Size / zoom);
            if (_ground?.Cover(view.Grow(Margin / zoom), _land, _material) == true)
                _ground = null;
            if (!refresh && _groveView.Encloses(view.Grow((Margin + 24f) / zoom))) return;
            _groveView = view.Grow((Margin + 72f) / zoom);
            ShowKnownGroves(zoom, _groveView);
        }

        // Overlapping, offset cells leave open pasture between stands.
        internal static bool GrovePatch(int x, int y, int columns, int cover, bool light)
        {
            if (cover is < 48 or >= 200) return false;
            uint seed = Scatter((uint)(x + y * columns));
            if ((seed & 255) >= cover * (light ? 1.3f : 1.64f)) return false;
            uint broad = Scatter((uint)(x / 6 + y / 5 * columns));
            uint edge = Scatter((uint)((x + 3) / 5 + (y + 1) / 4 * columns));
            // Trade a few stands in dense woodland for scattered pairs
            // on vegetated foothills. Keep the two existing draw batches.
            return broad % 5 == 0 || edge % 7 < (light ? 1 : 2) || ((seed >> 16) & 7) == 0;
        }

        private static uint Scatter(uint cell)
        {
            uint key = unchecked(cell * 0x9E3779B9u);
            key = unchecked((key ^ (key >> 16)) * 0x85EBCA6Bu);
            return key ^ (key >> 13);
        }

        private void ShowKnownGroves(float zoom, Rect2 visible)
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
                    if (_known[region] && visible.HasPoint(new Vector2(pose.Origin.X, pose.Origin.Z * Rise)))
                        forest.SetInstanceTransform(next++, new Transform3D(pose.Basis.Scaled(scale), pose.Origin));
                forest.VisibleInstanceCount = next;
            }
        }

        private void ShowLanes(float unit, bool discovery)
        {
            // Bounds include every bend. Pad for the full strip plus a
            // pixel of overdraw at the viewport edge.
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
                    Vector3 centre = At(points[i]);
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
            render_mode skip_vertex_transform, unshaded, cull_disabled;
            uniform float breadth = 1.0;
            uniform float depth_floor;
            uniform float night;
            varying float bankLight;
            void vertex() {
                // Keep the worn centre legible on a diagonal. Never leave the
                // levelled strip, even when the whole road is one pixel wide.
                float width = UV.y > 0.0 ? min(1.0, breadth * 1.4) : min(.84, breadth);
                VERTEX.xz -= UV2 * (1.0 - width);
                bankLight = dot(UV2, vec2(-.80, -.60)) / max(length(UV2), .0001);
                // Depth bias only. Raising the strip in world Y moves it off
                // the painted curve as the camera pitches towards the gates.
                VERTEX = (MODELVIEW_MATRIX * vec4(VERTEX, 1.0)).xyz;
                // Keep a two-step gap even on a 16-bit depth buffer.
                float gap = max(2.0 * depth_floor, .012 * MODELVIEW_MATRIX[1].z);
                VERTEX.z += UV.y > 0.0 ? gap * 1.67 : gap;
            }
            void fragment() {
                float road = step(0.0, UV.y);
                // UV spans two units across the lane. Soften the verge and
                // lose the wheel ruts as the projected width falls below 4 px.
                vec2 scale = vec2(dFdx(UV.x), dFdy(UV.x));
                float detail = 1.0 - smoothstep(.14, .78, dot(scale, scale));
                float crossway = abs(UV.x);
                float edge = smoothstep(.46, .97, crossway) * mix(.22, .85, detail);
                float rut = 1.0 - smoothstep(.04, .24, abs(crossway - .34));
                float grain = fract(floor(abs(UV.y) * .77) * .382);
                vec3 clay = mix(vec3(.82, .68, .48), vec3(.96, .84, .63), road);
                vec3 bank = vec3(.34, .27, .21) + .075 * bankLight;
                vec3 track = mix(clay * (.973 + .054 * grain - .10 * rut * road * detail), bank, edge);
                ALBEDO = mix(track, track * vec3(.89, .90, 1.03) + vec3(.064, .068, .076), night);
            }
            """;
    }
}
