using Godot;

namespace Hanul.Client.Campaign;

internal sealed partial class TownSpatialView
{
    private ArrayMesh? _valleyFir;
    private ArrayMesh? _valleyLarch;

    private void AddMountainValleyGroves(FieldRelief relief, int width)
    {
        var firs = new List<Transform3D>();
        var larches = new List<Transform3D>();
        for (int band = 0; band < 3; band++)
        {
            for (int cell = -256 + band * 31; cell < width + 250; cell += 78)
            {
                uint grove = TownGround.Hash(cell, band, (ulong)width);
                if (grove % 7 == 0 || (band == 2 && grove % 5 == 2))
                {
                    continue;
                }

                float centre = cell + (grove >> 4) % 34 - 17f;
                int count = 2 + (int)((grove >> 10) % (band == 1 ? 3u : 2u));
                for (int tree = 0; tree < count; tree++)
                {
                    uint plant = TownGround.Hash(cell, tree, grove);
                    float x = centre + (tree - (count - 1) * 0.5f) * 12f + plant % 9 - 4f;
                    float across = band switch
                    {
                        // The river's nearest edge sits beyond this lower bench.
                        0 => 107f + (grove >> 8) % 10 + (plant >> 8) % 12,
                        1 => 194f + (grove >> 8) % 14 + (plant >> 8) % 29,
                        _ => 260f + (grove >> 8) % 19 + (plant >> 8) % 38,
                    };
                    Vector2 at = new(x, relief.TrailY(x) + relief.ValleySide * across);
                    float height = (band == 0 ? 15f : band == 1 ? 19f : 17f) + (plant >> 14) % 16;
                    float breadth = height * (0.83f + (plant >> 19) % 15 * 0.025f);
                    bool larch = (grove % 6 == 1 && tree != count - 1) || plant % 13 == 5;
                    (larch ? larches : firs).Add(FieldTransform(at, 0f,
                        new Vector3(breadth, height, breadth * 0.90f), (plant >> 24) * (Mathf.Tau / 256f)));
                }
            }
        }

        AddFieldInstances(_valleyFir ??= BuildValleyConifer(larch: false), firs, castShadows: false);
        AddFieldInstances(_valleyLarch ??= BuildValleyConifer(larch: true), larches, castShadows: false);
    }

    private static ArrayMesh BuildValleyConifer(bool larch)
    {
        var surface = FieldSurface();
        surface.SetSmoothGroup(uint.MaxValue);
        const int sides = 7;
        float lean = larch ? 0.105f : 0.041f;
        Color bark = new("#62564b");
        Color shadow = new(larch ? "#76633f" : "#345652");
        Color crown = new(larch ? "#ae8f54" : "#638479");
        for (int side = 0; side < sides; side++)
        {
            Vector3 trunkFoot = Ring(side, 0.036f, -0.05f, 0f);
            Vector3 nextFoot = Ring(side + 1, 0.036f, -0.05f, 0f);
            Vector3 trunkTop = Ring(side, 0.012f, 0.88f, 0f);
            Vector3 nextTop = Ring(side + 1, 0.012f, 0.88f, 0f);
            Triangle(trunkFoot, nextFoot, trunkTop, bark);
            Triangle(nextFoot, nextTop, trunkTop, bark);
        }

        for (int tier = 0; tier < 4; tier++)
        {
            float fraction = tier / 3f;
            float skirt = 0.37f + fraction * 0.43f;
            float width = (larch ? 0.30f : 0.255f) * Mathf.Lerp(1f, 0.35f, fraction);
            float phase = tier * 0.47f;
            Vector3 peak = Ring(0, 0f, skirt + 0.24f, phase);
            for (int side = 0; side < sides; side++)
            {
                Vector3 first = Tip(side);
                Vector3 next = Tip((side + 1) % sides);
                Vector3 under = Ring(side, width * 0.25f, skirt - 0.071f, phase);
                Vector3 nextUnder = Ring(side + 1, width * 0.25f, skirt - 0.071f, phase);
                float shade = 0.19f + ((side + tier) % 4) * 0.11f + fraction * 0.21f;
                Triangle(peak, first, next, shadow.Lerp(crown, shade));
                Triangle(first, under, next, shadow);
                Triangle(next, under, nextUnder, shadow);
            }

            Vector3 Tip(int side)
            {
                float irregularity = 0.86f + ((side * 3 + tier) % 5) * 0.072f;
                float drop = (side + tier) % 3 == 0 ? 0.048f : 0f;
                return Ring(side, width * irregularity, skirt - drop, phase);
            }
        }

        surface.GenerateNormals();
        surface.SetMaterial(new StandardMaterial3D
        {
            VertexColorUseAsAlbedo = true,
            VertexColorIsSrgb = true,
            DiffuseMode = BaseMaterial3D.DiffuseModeEnum.Toon,
            Roughness = 1f,
        });
        return surface.Commit();

        Vector3 Ring(int side, float radius, float height, float phase)
        {
            float angle = Mathf.Tau * (side % sides) / sides + phase;
            return new Vector3(Mathf.Cos(angle) * radius + height * lean, height, Mathf.Sin(angle) * radius);
        }

        void Triangle(Vector3 a, Vector3 b, Vector3 c, Color color)
        {
            surface.SetColor(color);
            surface.AddVertex(a);
            surface.AddVertex(b);
            surface.AddVertex(c);
        }
    }
}
