using Godot;

namespace Hanul.Client.Campaign;

internal sealed partial class TownSpatialView
{
    private Texture2D? _riverPlantAtlas;
    private bool _riverPlantAtlasChecked;

    private void AddRiverPlantClusters(IReadOnlyList<(Vector2 Feet, float Height, uint Seed)> plants)
    {
        if (plants.Count == 0)
        {
            return;
        }
        if (!_riverPlantAtlasChecked)
        {
            _riverPlantAtlasChecked = true;
            _riverPlantAtlas = LoadFoliageAtlas("res://assets/travel-vistas/river-plants-2x2.png");
        }
        if (_riverPlantAtlas is not { } atlas)
        {
            return;
        }

        var sprays = new List<(Transform3D Placement, Color Variants)>(plants.Count * 2);
        foreach (var (feet, height, seed) in plants)
        {
            int tile = (int)((seed >> 8) % 4);
            float turn = seed % 47 * 0.131f;
            float size = tile == 3 ? height * 0.69f : height;
            Vector3 root = GroundSpatial(feet, -0.50f);
            Color variant = new((tile + 0.25f) * 0.25f, 0f, 0.46f + seed % 15 * 0.032f);
            for (int face = 0; face < 2; face++)
            {
                var yaw = new Basis(Vector3.Up, turn + face * Mathf.Pi * 0.5f);
                var stretch = new Vector3(size * (face == 0 ? 0.80f : 0.72f), size, size * 0.42f);
                sprays.Add((new Transform3D(yaw.ScaledLocal(stretch), root), variant));
            }
        }

        AddFoliageSprays(atlas, sprays, seasonal: false, BroadleafSprayMesh);
    }
}
