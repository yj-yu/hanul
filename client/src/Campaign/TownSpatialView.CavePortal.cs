using Godot;

namespace Hanul.Client.Campaign;

internal sealed partial class TownSpatialView
{
    private void AddCavePortal(Node3D cave, string kind, uint seed)
    {
        const int sectors = 13;
        bool tidal = kind == "sea_grotto";
        bool sinkhole = kind == "deep_sinkhole";
        TerrainMaterial stone = tidal ? TerrainMaterial.CaveTidalBasalt
            : sinkhole ? TerrainMaterial.CaveMossyLimestone : TerrainMaterial.CaveLimestone;
        Color exposed = new(tidal ? "#567073" : sinkhole ? "#6d7258" : "#767567");
        Color inner = new(tidal ? "#33525a" : sinkhole ? "#424e3e" : "#484843");
        var surface = FieldSurface();
        surface.SetSmoothGroup(uint.MaxValue);
        for (int sector = 0; sector < sectors; sector++)
        {
            int next = sector + 1;
            Face(0, 1, sector, next);
            Face(1, 2, sector, next);
            Face(2, 3, sector, next);
        }

        for (int ring = 1; ring < 3; ring++)
        {
            Face(ring, ring + 1, sectors, 0);
        }
        // The last cross-section hides the end of the short visible passage.
        var centre = new Vector3(tidal ? -4.3f : 3.4f, 5.6f, -24.6f);
        for (int sector = 0; sector < sectors; sector++)
        {
            CloseEnd(sector, sector + 1);
        }
        CloseEnd(sectors, 0);

        var material = new StandardMaterial3D
        {
            AlbedoTexture = MaterialTile(stone) ?? FieldRockAlbedo(),
            TextureFilter = BaseMaterial3D.TextureFilterEnum.LinearWithMipmaps,
            VertexColorUseAsAlbedo = true,
            VertexColorIsSrgb = true,
            CullMode = BaseMaterial3D.CullModeEnum.Disabled,
            SpecularMode = BaseMaterial3D.SpecularModeEnum.Disabled,
            Roughness = 0.93f,
        };
        surface.GenerateNormals();
        cave.AddChild(new MeshInstance3D { Name = "RecessedCavePortal", Mesh = FinishFieldSurface(surface, material) });

        void CloseEnd(int left, int right)
        {
            surface.SetColor(new Color("#111b1c"));
            surface.SetUV(Vector2.One * 0.5f);
            surface.AddVertex(centre);
            Vertex(3, left);
            Vertex(3, right);
        }

        void Face(int near, int far, int left, int right)
        {
            Vertex(near, left);
            Vertex(near, right);
            Vertex(far, left);
            Vertex(far, left);
            Vertex(near, right);
            Vertex(far, right);
        }

        void Vertex(int ring, int sector)
        {
            float angle = Mathf.Pi * sector / sectors;
            uint rock = TownGround.Hash(sector, ring == 0 ? 14 : 21, seed);
            float fracture = ((int)(rock % 23) - 11) * 0.075f;
            float width = ring == 0 ? 24f : ring == 1 ? tidal ? 15.9f : 12.9f : ring == 2 ? 9.8f : 6.5f;
            float height = ring == 0 ? 27f : ring == 1 ? sinkhole ? 20.6f : 17.4f : ring == 2 ? 14f : 11.1f;
            float inset = ring == 0 ? -1.0f : ring == 1 ? 1.7f : ring == 2 ? -11.0f : -24.0f;
            float bend = ring < 2 ? 0f : ring * (tidal ? -1.43f : 1.13f);
            var at = new Vector3(Mathf.Cos(angle) * (width + fracture) + bend,
                1.1f + Mathf.Sin(angle) * (height + fracture * 1.4f), inset + fracture * 0.84f);
            Color pigment = ring == 0 ? exposed : ring == 1 ? exposed.Lerp(inner, 0.50f) : ring == 2 ? inner : new Color("#152020");
            surface.SetColor(pigment.Lightened((rock >> 11) % 7 * 0.014f));
            surface.SetUV(new Vector2(sector * 0.13f, (at.Y - at.Z * 0.61f) / 29f));
            surface.AddVertex(at);
        }
    }
}
