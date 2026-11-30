using Godot;

namespace Hanul.Client.Campaign;

internal sealed partial class TownSpatialView
{
    private const string ValleyMistShader = """
        shader_type spatial;
        render_mode unshaded, blend_mix, cull_disabled, depth_draw_never;

        void fragment() {
            vec2 at = UV * 2.0 - 1.0;
            float a = sin(at.x * 7.1 + at.y * 4.0 + TIME * 0.19);
            float b = sin(at.x * 13.0 - at.y * 5.0 - TIME * 0.11);
            float shape = 1.0 - smoothstep(0.05, 1.02, length(at * vec2(0.94, 1.09)));
            ALBEDO = vec3(0.49, 0.64, 0.71);
            ALPHA = shape * (0.12 + 0.065 * a + 0.045 * b);
        }
        """;

    private FieldRelief? _fieldRelief;
    private Texture2D? _fieldRockAlbedo;
    private bool _fieldRockAlbedoLoaded;

    private Vector3 GroundSpatial(Vector2 at, float above = 0f) =>
        Spatial(at, above + (_fieldRelief?.Height(at) ?? 0f));

    private Texture2D? FieldRockAlbedo()
    {
        if (MaterialTile(TerrainMaterialAtlas.Palette(_fieldBiome).Rock) is { } atlasRock)
        {
            return atlasRock;
        }
        if (_fieldRockAlbedoLoaded)
        {
            return _fieldRockAlbedo;
        }

        _fieldRockAlbedoLoaded = true;
        const string path = "res://assets/travel-vistas/schist-albedo.jpg";
        _fieldRockAlbedo = ResourceLoader.Exists(path) ? ResourceLoader.Load<Texture2D>(path) : null;
        if (_fieldRockAlbedo is null && Godot.FileAccess.FileExists(path))
        {
            using var image = new Image();
            if (image.LoadJpgFromBuffer(Godot.FileAccess.GetFileAsBytes(path)) == Error.Ok)
            {
                _fieldRockAlbedo = ImageTexture.CreateFromImage(image);
            }
        }
        return _fieldRockAlbedo;
    }

    internal float FieldDirectionX(Vector2 direction) =>
        _camera.UnprojectPosition(_followFocus + Spatial(direction)).X - _camera.UnprojectPosition(_followFocus).X;

    internal static float CliffValleySide(Vector2 bearing)
    {
        float heading = Mathf.Atan2(bearing.Y * DepthScale, bearing.X);
        return MathF.CopySign(1f, Mathf.Cos(heading + Mathf.DegToRad(Azimuth)));
    }

    internal Vector2 FieldPointer(Vector2 screen)
    {
        if (_fieldRelief is not { } relief)
        {
            return ViewToGround(screen);
        }

        Vector3 origin = _camera.ProjectRayOrigin(screen);
        Vector3 step = _camera.ProjectRayNormal(screen);
        // Walk down the ray to the first surface, including the top of a cliff above a valley.
        float previous = (240f - origin.Y) / step.Y;
        for (int band = 220; band >= -300; band -= 20)
        {
            float next = (band - origin.Y) / step.Y;
            Vector3 point = origin + step * next;
            if (point.Y <= relief.Height(Local(point)))
            {
                for (int refinement = 0; refinement < 8; refinement++)
                {
                    float mid = (previous + next) * 0.5f;
                    point = origin + step * mid;
                    if (point.Y > relief.Height(Local(point)))
                    {
                        previous = mid;
                    }
                    else
                    {
                        next = mid;
                    }
                }
                return Local(origin + step * next);
            }
            previous = next;
        }
        return ViewToGround(screen);

        static Vector2 Local(Vector3 point) => new(point.X, point.Z / DepthScale);
    }

    internal void AddMountainPassScenery(FieldRelief relief, int width)
    {
        float valley = relief.ValleySide;
        var trunks = new List<Transform3D>();
        var green = new List<Transform3D>();
        var amber = new List<Transform3D>();
        var stones = new List<Transform3D>();
        var posts = new List<Transform3D>();
        var rails = new List<Transform3D>();
        var river = FieldSurface();
        Vector3 previousPost = Vector3.Zero;
        for (int x = -264; x <= width + 260; x += 18)
        {
            float trailY = relief.TrailY(x);
            if (x > 50 && x < width - 48)
            {
                Vector2 post = new(x, trailY + valley * (35f + Mathf.Sin(x * 0.031f) * 3f));
                Vector3 top = GroundSpatial(post, 6.4f);
                posts.Add(FieldTransform(post, 4f, new Vector3(3.1f, 9f, 3.1f), 0.25f));
                if (previousPost != Vector3.Zero)
                {
                    Vector3 delta = top - previousPost;
                    var orientation = new Basis(Vector3.Up, -Mathf.Atan2(delta.Z, delta.X));
                    rails.Add(new Transform3D(orientation.Scaled(new Vector3(delta.Length(), 1.2f, 1.2f)), (top + previousPost) * 0.5f));
                }
                previousPost = top;
            }

            if (x % 54 == 6 || x % 54 == -48)
            {
                float d = 36f + 6f * Mathf.Sin(x * 0.067f);
                Plant(new Vector2(x, trailY - valley * d), 21f + 13f * Mathf.Abs(Mathf.Sin(x * 0.049f)), true);
                stones.Add(FieldTransform(new Vector2(x + 10f, trailY - valley * (d + 34f)), 6f,
                    new Vector3(33f, 28f, 29f), x * 0.12f));
            }
            float floor = 116f + 45f * Mathf.Abs(Mathf.Sin(x * 0.047f));
            Plant(new Vector2(x + 4f, trailY + valley * floor), 20f, false);
            Plant(new Vector2(x - 5f, trailY + valley * (213f + 22f * Mathf.Sin(x * 0.094f))), 26f, x % 36 == 6);
            if (x < width + 244)
            {
                Vector2 a = ValleyWater(x);
                Vector2 b = ValleyWater(x + 18f);
                Vector2 edge = new(0f, 5.7f);
                FieldQuad(river, a - edge, a + edge, b - edge, b + edge, 0.8f, relief);
            }
        }

        AddFieldSurface(river, FieldMaterial(new Color("#527f88")));
        var mist = new ShaderMaterial { Shader = new Shader { Code = ValleyMistShader } };
        var veil = new PlaneMesh { Size = new Vector2(208f, 120f), Material = mist };
        for (int x = -120; x < width + 150; x += 137)
        {
            Vector2 centre = new(x, relief.TrailY(x) + valley * (136f + 24f * Mathf.Sin(x * 0.034f)));
            _fortifications.AddChild(new MeshInstance3D
            {
                Mesh = veil,
                Position = GroundSpatial(centre, 15f + 8f * Mathf.Sin(x * 0.029f)),
                CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
            });
        }
        AddFieldInstances(new BoxMesh { Size = Vector3.One, Material = FieldMaterial(new Color("#69564a")) }, trunks);
        AddFieldInstances(Foliage("#405952"), green);
        AddFieldInstances(FieldOrb("#987044"), amber);
        AddFieldInstances(CliffRock("#746977"), stones);
        var timber = new BoxMesh { Size = Vector3.One, Material = FieldMaterial(new Color("#725b4c")) };
        AddFieldInstances(timber, posts);
        AddFieldInstances(timber, rails);

        foreach (float x in new[] { 271f, width - 271f })
        {
            float y = relief.TrailY(x);
            Vector2 entrance = new(x, y - valley * 48f);
            Node3D cave = AddFieldCave(entrance);
            cave.Visible = true;
            cave.RotationDegrees = new Vector3(0f, valley > 0f ? 0f : 180f, 0f);
            cave.Scale = new Vector3(1.61f, 1.25f, 1.38f);
            for (int step = 0; step < 7; step++)
            {
                Vector2 foot = new(x, y - valley * (22f + step * 3.7f));
                _fortifications.AddChild(new MeshInstance3D
                {
                    Mesh = new BoxMesh { Size = new Vector3(25f, 1f + step * 0.63f, 6.3f),
                        Material = FieldMaterial(new Color(step % 2 == 0 ? "#807783" : "#908278")) },
                    Position = GroundSpatial(foot, 0.4f + step * 0.31f),
                });
            }
        }

        void Plant(Vector2 at, float height, bool gold)
        {
            trunks.Add(FieldTransform(at, height * 0.22f, new Vector3(2.1f, height * 0.53f, 2.4f), 0f));
            List<Transform3D> needles = gold ? amber : green;
            for (int tier = 0; tier < 3; tier++)
            {
                float spread = height * (0.68f - tier * 0.15f);
                Vector2 branch = at + new Vector2(gold ? (tier - 1f) * height * 0.15f : tier * 0.7f, 0f);
                needles.Add(FieldTransform(branch, height * (0.49f + tier * 0.22f),
                    new Vector3(spread, height * (gold ? 0.48f : 0.58f), spread), at.X * 0.08f));
            }
        }

        Vector2 ValleyWater(float x) => new(x, relief.TrailY(x) + valley * (155f + Mathf.Sin(x * 0.013f) * 15f));

        static CylinderMesh Foliage(string color) => new()
        {
            TopRadius = 0.05f,
            BottomRadius = 0.5f,
            Height = 1f,
            RadialSegments = 8,
            Material = new StandardMaterial3D { AlbedoColor = new Color(color), Roughness = 1f },
        };
    }

    private static ArrayMesh BakeFieldRelief(Vector2 start, Vector2 end, Material material, FieldRelief relief)
    {
        int columns = Mathf.CeilToInt((end.X - start.X) / 14f) + 1;
        int rows = Mathf.CeilToInt((end.Y - start.Y) / (relief.MountainPass ? 8f : 16f)) + 1;
        relief.Cache(start, end, columns, rows);
        var positions = new Vector3[columns * rows];
        var normals = new Vector3[positions.Length];
        var uvs = new Vector2[positions.Length];
        var indices = new int[(columns - 1) * (rows - 1) * 6];
        for (int y = 0; y < rows; y++)
        {
            float across = Mathf.Lerp(start.Y, end.Y, y / (rows - 1f));
            for (int x = 0; x < columns; x++)
            {
                float along = Mathf.Lerp(start.X, end.X, x / (columns - 1f));
                var at = new Vector2(along, across + (relief.MountainPass ? relief.TrailY(along) - 210f : 0f));
                int i = y * columns + x;
                positions[i] = Spatial(at, relief.Height(at));
                uvs[i] = at;
            }
        }

        int index = 0;
        for (int y = 0; y < rows; y++)
        {
            for (int x = 0; x < columns; x++)
            {
                int i = y * columns + x;
                Vector3 across = positions[Math.Min(y + 1, rows - 1) * columns + x] - positions[Math.Max(y - 1, 0) * columns + x];
                Vector3 along = positions[y * columns + Math.Min(x + 1, columns - 1)] - positions[y * columns + Math.Max(x - 1, 0)];
                normals[i] = across.Cross(along).Normalized();
                if (x == columns - 1 || y == rows - 1)
                {
                    continue;
                }

                indices[index++] = i;
                indices[index++] = i + 1;
                indices[index++] = i + columns;
                indices[index++] = i + columns;
                indices[index++] = i + 1;
                indices[index++] = i + columns + 1;
            }
        }

        var channels = new Godot.Collections.Array();
        channels.Resize((int)Mesh.ArrayType.Max);
        channels[(int)Mesh.ArrayType.Vertex] = positions;
        channels[(int)Mesh.ArrayType.Normal] = normals;
        channels[(int)Mesh.ArrayType.TexUV] = uvs;
        channels[(int)Mesh.ArrayType.Index] = indices;
        var mesh = new ArrayMesh();
        mesh.AddSurfaceFromArrays(Mesh.PrimitiveType.Triangles, channels);
        mesh.SurfaceSetMaterial(0, material);
        return mesh;
    }
}
