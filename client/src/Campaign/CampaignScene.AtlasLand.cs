using Godot;

namespace Hanul.Client.Campaign;

public partial class CampaignScene
{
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

        private void LayOutLand(CampaignMapArt art, Image heights)
        {
            Vector2 origin = _scene.FitOf(art.OriginUnits);
            Vector2 span = art.Picture.GetSize() * (_scene._fitScale / art.PixelsPerUnit);
            // A bounded lattice for the whole scenario. Generate once, never on
            // pan or zoom. The painter encodes elevation, water and cover in RGB.
            // A pass between two neighbours in Five Continents can be only
            // eight cells across. Sample it finely enough to keep a ridge
            // between its roads, without increasing the small scenario grids.
            int divisions = GameOptions.LowGraphics ? 204 : 292;
            if (_scene._fitScale < .25f) divisions += GameOptions.LowGraphics ? 68 : 92;
            float cell = span.X / divisions;
            _groveCell = cell;
            int columns = Mathf.CeilToInt(span.X / cell) + 1;
            int rows = Mathf.CeilToInt(span.Y / cell) + 1;
            int total = columns * rows;
            var water = new byte[total];
            _scene._shore = (origin, cell, columns, water);
            var clearance = new float[total];
            Array.Fill(clearance, float.PositiveInfinity);
            float unit = Math.Min(1f, _scene._fitScale);
            Vector2 Fit(int col, int row) => origin + new Vector2(col, row) * cell;

            // Keep the distance to the edge of a road or a town pad, in
            // cells. A vertex may serve several routes at a busy junction.
            void Level(Vector2 point, float radius)
            {
                Vector2 g = (point - origin) / cell;
                int reach = Mathf.CeilToInt(radius / cell) + 5;
                int x = Mathf.RoundToInt(g.X), y = Mathf.RoundToInt(g.Y);
                for (int j = Math.Max(0, y - reach); j <= Math.Min(rows - 1, y + reach); j++)
                    for (int i = Math.Max(0, x - reach); i <= Math.Min(columns - 1, x + reach); i++)
                    {
                        float margin = (Fit(i, j).DistanceTo(point) - radius) / cell;
                        clearance[j * columns + i] = Math.Min(clearance[j * columns + i], margin);
                    }
            }

            float shoulder = unit * Shoulder;
            for (int a = 0; a < _scene.World.RegionCount; a++)
            {
                if (_scene.World.IsSea(a)) continue;
                bool seat = _scene.World.RegionData(a).Capital || _scene._seats.Contains(a);
                Level(_scene._regionPixels[a], (seat ? 20f : 16.5f) * unit);
                foreach (int b in _scene.World.TravelLinksOf(a))
                {
                    if (b <= a || _scene.World.IsSea(b)) continue;
                    Vector2 start = _scene._regionPixels[a];
                    int count = Mathf.Max(4, Mathf.CeilToInt(start.DistanceTo(_scene._regionPixels[b]) / cell));
                    var points = new Vector2[count + 1];
                    for (int k = 0; k <= count; k++)
                    {
                        points[k] = _scene.MapTravelPoint(a, b, k / (float)count);
                        Level(points[k], shoulder);
                    }
                    // Seasonal crossings keep the original passable/closed symbol.
                    if (_scene.World.LinksOf(a).Contains(b))
                        AddLane(a, b, points, shoulder);
                }
            }

            var vertices = new Vector3[total];
            var uv = new Vector2[total];
            var indices = new int[6 * (columns - 1) * (rows - 1)];
            int at = 0;
            using Image ids = art.Ids.GetImage();
            Vector2I mapSize = heights.GetSize();
            var trees = new List<(int Cell, int Region, int Kind)>();
            for (int y = 0; y < rows; y++)
                for (int x = 0; x < columns; x++)
                {
                    int i = x + y * columns;
                    Vector2 fit = Fit(x, y);
                    uv[i] = fit;
                    Vector2I p = (Vector2I)((fit - origin) / span * mapSize);
                    int tx = Math.Min(p.X, mapSize.X - 1), ty = Math.Min(p.Y, mapSize.Y - 1);
                    Color sample = heights.GetPixel(tx, ty);
                    water[i] = (byte)sample.G8;
                    // Allow the full triangle diagonal plus a margin for
                    // points between the samples along a road. Beyond the
                    // shoulder let the ground climb toward the painted ridge.
                    float elevation = sample.G8 > 2 ? 0 : Mathf.Max(0, sample.R - .06f);
                    float heightLimit = Mathf.Max(0f, clearance[i] - 1.55f) * .77f;
                    float h = Math.Min(elevation * 3.35f, heightLimit) * cell;
                    vertices[i] = At(fit, h);
                    // Stable thinning derived solely from the painted cell.
                    uint hash = Scatter((uint)i);
                    if (sample.G8 <= 2 && sample.B8 is >= 48 and < 200 && clearance[i] > 1.6f
                        && (hash & 255) < sample.B8 * (GameOptions.LowGraphics ? 1.3f : 1.64f)
                        && GrovePatch(x, y, columns))
                    {
                        var code = ids.GetPixel(tx, ty);
                        int region = art.RegionForTexel(code.R8 + 256 * code.G8);
                        if (region >= 0)
                            trees.Add((i, region, sample.R > .36f || (hash & 1024) == 0 ? 1 : 0));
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
        private static bool GrovePatch(int x, int y, int columns)
        {
            uint broad = Scatter((uint)(x / 6 + y / 5 * columns));
            uint edge = Scatter((uint)((x + 3) / 5 + (y + 1) / 4 * columns));
            return broad % 3 == 0 || edge % 7 < (GameOptions.LowGraphics ? 1 : 2);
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

        private void AddLane(int from, int to, Vector2[] points, float unit)
        {
            // A joined strip in fitted map space stays the same width east-west
            // and north-south even when the camera changes pitch. Store each
            // vertex's displacement from the route separately for close zoom.
            var vertices = new Vector3[points.Length * 2];
            var offsets = new Vector2[vertices.Length];
            var uv = new Vector2[vertices.Length];
            var indices = new int[(points.Length - 1) * 6];
            bool road = _scene.World.IsRoad(from, to);
            float along = 0;
            for (int i = 0; i < points.Length; i++)
            {
                Vector2 tangent = points[Math.Min(i + 1, points.Length - 1)] - points[Math.Max(0, i - 1)];
                Vector3 side = At(tangent.Orthogonal().Normalized() * unit);
                Vector3 centre = At(points[i], road ? .09f : .06f);
                if (i > 0) along += points[i].DistanceTo(points[i - 1]);
                int v = i * 2;
                vertices[v] = centre - side;
                vertices[v + 1] = centre + side;
                offsets[v] = new(-side.X, -side.Z);
                offsets[v + 1] = -offsets[v];
                // Signed distance distinguishes a made road from a trail.
                float run = (1f + along / unit) * (road ? 1f : -1f);
                uv[v] = new(-1f, run);
                uv[v + 1] = new(1f, run);
                if (i == 0) continue;
                int first = (i - 1) * 6;
                indices[first] = v - 2;
                indices[first + 1] = v - 1;
                indices[first + 2] = v;
                indices[first + 3] = v;
                indices[first + 4] = v - 1;
                indices[first + 5] = v + 1;
            }
            using var arrays = new Godot.Collections.Array();
            arrays.Resize((int)Mesh.ArrayType.Max);
            arrays[(int)Mesh.ArrayType.Vertex] = vertices;
            arrays[(int)Mesh.ArrayType.TexUV] = uv;
            arrays[(int)Mesh.ArrayType.TexUV2] = offsets;
            arrays[(int)Mesh.ArrayType.Index] = indices;
            var lane = new ArrayMesh();
            lane.AddSurfaceFromArrays(Mesh.PrimitiveType.Triangles, arrays);
            var model = new MeshInstance3D { Mesh = lane, MaterialOverride = _lane };
            _land.AddChild(model);
            _lanes.Add((from, to, model));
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
