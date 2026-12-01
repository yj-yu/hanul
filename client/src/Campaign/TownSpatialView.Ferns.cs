using Godot;
using Hanul.Sim.Content;

namespace Hanul.Client.Campaign;

internal sealed partial class TownSpatialView
{
    private void AddFieldFerns(IReadOnlyList<Transform3D> plants)
    {
        if (plants.Count == 0)
        {
            return;
        }

        var surface = FieldSurface();
        bool jungle = _fieldBiome == Terrain.Jungle;
        var green = new Color(jungle ? "#506d39" : "#5f7543");
        var bright = new Color(jungle ? "#748747" : "#899652");
        var veins = new Color("#93815a");
        for (int frond = 0; frond < 6; frond++)
        {
            float turn = frond * 2.39996f;
            var forward = new Vector3(Mathf.Cos(turn), 0f, Mathf.Sin(turn));
            var across = new Vector3(-forward.Z, 0f, forward.X);
            float length = (jungle ? 8f : 6.5f) + frond % 4 * 1.18f;
            float rise = (jungle ? 5.5f : 3.8f) + frond % 3 * 0.65f;
            Color blade = green.Lerp(bright, (frond % 4) * 0.20f);
            Vector3 previous = Vector3.Zero;
            const int segments = 9;
            for (int index = 1; index <= segments; index++)
            {
                float t = index / (float)segments;
                Vector3 mid = forward * (t * t * length)
                    + Vector3.Up * (rise * Mathf.Sin(t * 2.58f) + t * 0.90f);
                Vector3 rib = across * Mathf.Lerp(0.18f, 0.035f, t);
                Color stalk = veins.Lerp(blade, t);
                Triangle(previous - rib, mid - rib, previous + rib, stalk);
                Triangle(previous + rib, mid - rib, mid + rib, stalk);
                if (index is > 2 and < segments)
                {
                    float taper = Mathf.Sin((t - 0.12f) * 3.42f);
                    float reach = (jungle ? 2.4f : 1.85f) * taper;
                    Vector3 start = previous.Lerp(mid, 0.42f);
                    for (int side = -1; side <= 1; side += 2)
                    {
                        Vector3 tip = start + across * (reach * side) + forward * (0.40f + taper * 0.88f);
                        Vector3 ridge = start.Lerp(tip, 0.45f) + Vector3.Up * 0.25f;
                        Triangle(start, ridge - forward * 0.42f, tip, blade.Darkened(0.13f));
                        Triangle(start, tip, ridge + forward * 0.42f, blade);
                    }
                }
                previous = mid;
            }
        }

        surface.GenerateNormals();
        surface.SetMaterial(new StandardMaterial3D
        {
            VertexColorUseAsAlbedo = true,
            VertexColorIsSrgb = true,
            CullMode = BaseMaterial3D.CullModeEnum.Disabled,
            DiffuseMode = BaseMaterial3D.DiffuseModeEnum.Toon,
            Roughness = 1f,
        });
        AddFieldInstances(surface.Commit(), plants, castShadows: false);

        void Triangle(Vector3 a, Vector3 b, Vector3 c, Color color)
        {
            surface.SetColor(color);
            surface.AddVertex(a);
            surface.AddVertex(b);
            surface.AddVertex(c);
        }
    }
}
