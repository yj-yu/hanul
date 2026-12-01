using Godot;

namespace Hanul.Client.Campaign;

internal sealed partial class TownSpatialView
{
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
