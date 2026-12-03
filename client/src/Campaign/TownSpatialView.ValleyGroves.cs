using Godot;

namespace Hanul.Client.Campaign;

internal sealed partial class TownSpatialView
{
    private ArrayMesh? _valleyFir;
    private ArrayMesh? _valleyLarch;

    private ArrayMesh? _distantValleyFir;
    private ArrayMesh? _distantValleyLarch;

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

                float centre = cell + (grove >> 4) % 40 - 20f;
                float saddle = Mathf.Sin(centre * 0.022f + band * 1.17f) * (band == 0 ? 10f : 22f);
                float slope = (int)((grove >> 18) % 19) / 18f - 0.5f;
                int count = 2 + (int)((grove >> 10) % (band == 1 ? 3u : 4u));
                int tallest = (int)((grove >> 21) % (uint)count);
                bool larchGrove = (grove >> 25) % 6 < 2;
                for (int tree = 0; tree < count; tree++)
                {
                    uint plant = TownGround.Hash(cell, tree, grove);
                    float along = (tree - (count - 1) * 0.5f) * 12.5f + plant % 11 - 5f;
                    float x = centre + along;
                    float trail = relief.TrailY(x);
                    float stream = (relief.ValleyStreamCentre(x).Y - trail) * relief.ValleySide;
                    float bank = FieldRelief.ValleyStreamHalfWidth(x) + 14f;
                    float offset = (int)((plant >> 8) % 23) - 11f + slope * along;
                    // Tilt each grove across the slope, then leave the actual meandering stream open.
                    float across = band switch
                    {
                        0 => Mathf.Min(112f + saddle + offset, stream - bank),
                        1 => Mathf.Max(204f + saddle + offset, stream + bank),
                        _ => Mathf.Max(265f + saddle + offset * 1.45f, stream + bank),
                    };
                    Vector2 at = new(x, trail + relief.ValleySide * across);
                    float height = tree == tallest ? 25f + (plant >> 14) % 12 : 12f + (plant >> 14) % 14;
                    bool larch = larchGrove ? tree == tallest || plant % 5 != 0 : plant % 11 == 4;
                    float breadth = height * ((larch ? 1.03f : 0.91f) + (plant >> 19) % 12 * 0.03f);
                    (larch ? larches : firs).Add(FieldTransform(at, 0f,
                        new Vector3(breadth, height, breadth * 0.88f), (plant >> 24) * (Mathf.Tau / 256f)));
                }
            }
        }

        AddFieldInstances(_distantValleyFir ??= BuildValleyConifer(larch: false, distant: true), firs, castShadows: false);
        AddFieldInstances(_distantValleyLarch ??= BuildValleyConifer(larch: true, distant: true), larches, castShadows: false);
    }

    private static ArrayMesh BuildValleyConifer(bool larch, bool distant = false)
    {
        var surface = FieldSurface();
        surface.SetSmoothGroup(uint.MaxValue);
        int sides = distant ? 5 : 7;
        int tiers = distant ? 3 : 4;
        float lean = larch ? 0.105f : 0.041f;
        Color bark = new("#62564b");
        Color shadow = new(larch ? "#76633f" : "#345652");
        Color crown = new(larch ? "#ae8f54" : "#638479");
        if (distant)
        {
            shadow = new Color(larch ? "#696447" : "#314e46");
            crown = new Color(larch ? "#958861" : "#637f68");
        }

        for (int side = 0; side < sides; side++)
        {
            Vector3 trunkFoot = Ring(side, 0.036f, -0.05f, 0f);
            Vector3 nextFoot = Ring(side + 1, 0.036f, -0.05f, 0f);
            Vector3 trunkTop = Ring(side, 0.012f, 0.88f, 0f);
            Vector3 nextTop = Ring(side + 1, 0.012f, 0.88f, 0f);
            Triangle(trunkFoot, nextFoot, trunkTop, bark);
            Triangle(nextFoot, nextTop, trunkTop, bark);
        }

        for (int tier = 0; tier < tiers; tier++)
        {
            float fraction = tier / (tiers - 1f);
            float skirt = 0.37f + fraction * 0.43f;
            float width = (larch ? 0.30f : 0.255f) * Mathf.Lerp(1f, 0.35f, fraction);
            float phase = tier * 0.47f;
            Vector3 peak = Ring(0, 0f, skirt + 0.24f, phase);
            for (int side = 0; side < sides; side++)
            {
                Vector3 first = Tip(side);
                Vector3 next = Tip((side + 1) % sides);
                float shade = 0.19f + ((side + tier) % 4) * 0.11f + fraction * 0.21f;
                Triangle(peak, first, next, shadow.Lerp(crown, shade));
                if (distant)
                {
                    // A single underside fan keeps the crown closed at lower camera angles.
                    Triangle(first, Ring(0, 0f, skirt - 0.071f, phase), next, shadow);
                }
                else
                {
                    Vector3 under = Ring(side, width * 0.25f, skirt - 0.071f, phase);
                    Vector3 nextUnder = Ring(side + 1, width * 0.25f, skirt - 0.071f, phase);
                    Triangle(first, under, next, shadow);
                    Triangle(next, under, nextUnder, shadow);
                }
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
