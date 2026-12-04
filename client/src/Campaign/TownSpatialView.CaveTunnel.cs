using Godot;

namespace Hanul.Client.Campaign;

internal sealed partial class TownSpatialView
{
    private void AddCaveTreads(TerrainMaterial texture, Color tone, uint seed)
    {
        var surface = FieldSurface();
        for (int step = 0; step < 5; step++)
        {
            uint grain = TownGround.Hash(step, 183, seed);
            float rise = 1.25f + step * 1.15f;
            float front = -20f - step * 7.25f;
            float half = 11.8f + (grain >> 11) % 7 * 0.46f - step * 0.36f;
            float middle = ((int)(grain % 11) - 5) * 0.38f;
            Vector3 center = new(middle, rise + 0.18f, front - 3.6f);
            Span<Vector3> outline =
            [
                new(middle - half + 1.8f, rise, front + ((grain >> 8) % 5) * 0.14f),
                new(middle + half - 2.7f, rise + 0.16f, front - 0.35f),
                new(middle + half, rise - 0.19f, front - 1.85f),
                new(middle + half - 0.7f, rise + 0.07f, front - 7.8f),
                new(middle - half + 0.5f, rise + 0.10f, front - 7.9f),
                new(middle - half, rise - 0.20f, front - 1.8f),
            ];
            for (int i = 0; i < outline.Length; i++)
            {
                Vector3 a = outline[i];
                Vector3 b = outline[(i + 1) % outline.Length];
                Triangle(center, b, a, Vector2.Zero);
                // A fractured lip over the face, buried into the chamber floor.
                Vector3 lowA = new(a.X + (middle - a.X) * 0.055f, -0.04f, a.Z - 0.35f);
                Vector3 lowB = new(b.X + (middle - b.X) * 0.055f, -0.04f, b.Z - 0.35f);
                Vector2 axis = new Vector2(b.X - a.X, b.Z - a.Z).Normalized();
                Triangle(a, b, lowA, axis);
                Triangle(lowA, b, lowB, axis);
            }
        }
        surface.GenerateNormals();
        var material = new StandardMaterial3D
        {
            AlbedoColor = tone.Lightened(0.10f),
            AlbedoTexture = MaterialTile(texture) ?? FieldRockAlbedo(),
            CullMode = BaseMaterial3D.CullModeEnum.Disabled,
            TextureFilter = BaseMaterial3D.TextureFilterEnum.LinearWithMipmaps,
            Roughness = 0.9f,
        };
        _fortifications.AddChild(new MeshInstance3D { Name = "CaveStoneTreads", Mesh = FinishFieldSurface(surface, material) });

        void Triangle(Vector3 a, Vector3 b, Vector3 c, Vector2 axis)
        {
            Vertex(a);
            Vertex(b);
            Vertex(c);

            void Vertex(Vector3 point)
            {
                Vector2 horizontal = new(point.X, point.Z);
                Vector2 uv = axis == Vector2.Zero ? horizontal : new Vector2(horizontal.Dot(axis), -point.Y);
                surface.SetUV(uv / 27f);
                surface.AddVertex(point);
            }
        }
    }

    private void AddCaveTunnel(string kind, string stone, int room, uint seed, TerrainMaterial texture)
    {
        const int archSegments = 10;
        const int rings = 7;
        var passage = FieldSurface();
        bool tidal = kind == "sea_grotto";
        bool sinkhole = kind == "deep_sinkhole";
        for (int ring = 0; ring < rings - 1; ring++)
        {
            for (int edge = 0; edge < archSegments; edge++)
            {
                Vertex(ring, edge);
                Vertex(ring, edge + 1);
                Vertex(ring + 1, edge);
                Vertex(ring + 1, edge);
                Vertex(ring, edge + 1);
                Vertex(ring + 1, edge + 1);
            }
            Vertex(ring, archSegments);
            Vertex(ring, 0);
            Vertex(ring + 1, archSegments);
            Vertex(ring + 1, archSegments);
            Vertex(ring, 0);
            Vertex(ring + 1, 0);
        }

        var material = new StandardMaterial3D
        {
            AlbedoTexture = MaterialTile(texture) ?? FieldRockAlbedo(),
            VertexColorUseAsAlbedo = true,
            CullMode = BaseMaterial3D.CullModeEnum.Disabled,
            TextureFilter = BaseMaterial3D.TextureFilterEnum.LinearWithMipmaps,
            Roughness = tidal ? 0.73f : 0.96f,
            SpecularMode = BaseMaterial3D.SpecularModeEnum.Disabled,
        };
        AddFieldSurface(passage, material);

        float endDepth = -54f - (rings - 1) * 12.5f - 1f;
        var black = new StandardMaterial3D
        {
            AlbedoColor = new Color("#11171c"),
            ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
        };
        _fortifications.AddChild(new MeshInstance3D
        {
            Mesh = new BoxMesh { Size = new Vector3(45f, 42f, 1.5f), Material = black },
            Position = new Vector3(1f, 17f, endDepth),
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
        });

        void Vertex(int ring, int edge)
        {
            float along = ring / (float)(rings - 1);
            float theta = Mathf.Pi * edge / archSegments;
            uint grain = TownGround.Hash(edge + 19 * room, ring, seed);
            float wobble = 0.90f + grain % 23 * 0.0091f;
            float width = Mathf.Lerp(tidal ? 24f : 22f, 13.5f, along) * wobble;
            float ceiling = Mathf.Lerp(sinkhole ? 35f : tidal ? 24f : 30f, 14f, along) * wobble;
            float bend = (tidal ? -9f : 11f) * Mathf.Sin(along * Mathf.Pi * 0.80f);
            float wall = Mathf.Cos(theta);
            float roof = Mathf.Sin(theta);
            float x = bend + wall * width;
            float y = 5.6f + roof * ceiling + along * 4.8f;
            float z = -54f - ring * 12.5f + ((int)(grain >> 16) % 7 - 3) * 0.72f;
            Color shade = new Color(stone).Lerp(new Color("#152229"), along * 0.81f);
            shade = shade.Lightened(0.03f + (grain >> 9) % 6 * 0.018f);
            passage.SetColor(shade);
            passage.SetNormal(new Vector3(-wall * 0.92f, 0.18f - roof, 0.19f).Normalized());
            passage.SetUV(new Vector2((edge * 7.3f + bend) / 49f, z / 52f));
            passage.AddVertex(new Vector3(x, y, z));
        }
    }
}
