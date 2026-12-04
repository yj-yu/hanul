using Godot;

namespace Hanul.Client.Campaign;

internal sealed partial class TownSpatialView
{
    private ArrayMesh? _sandstoneMesa;
    private ArrayMesh? _sandstoneFin;

    private ArrayMesh DesertStone(bool fin)
    {
        ref ArrayMesh? cached = ref (fin ? ref _sandstoneFin : ref _sandstoneMesa);
        if (cached is not null)
        {
            return cached;
        }

        ReadOnlySpan<Vector4> shelves = fin
            ? [new(-0.32f, 0.42f, 0.47f, 0.10f), new(-0.08f, 0.38f, 0.46f, 0.09f), new(0.16f, 0.43f, 0.43f, 0.04f),
                new(0.41f, 0.28f, 0.35f, -0.06f), new(0.68f, 0.23f, 0.26f, -0.13f),
                new(0.76f, 0.28f, 0.27f, -0.13f), new(0.93f, 0.15f, 0.17f, -0.18f)]
            : [new(-0.32f, 0.43f, 0.46f, -0.04f), new(-0.08f, 0.42f, 0.45f, -0.04f), new(0.15f, 0.48f, 0.46f, 0f),
                new(0.39f, 0.37f, 0.36f, 0.04f), new(0.45f, 0.42f, 0.34f, 0.01f),
                new(0.79f, 0.33f, 0.27f, -0.08f), new(0.88f, 0.34f, 0.28f, -0.09f),
                new(0.98f, 0.26f, 0.20f, -0.06f)];
        const int sectors = 11;
        float clock = fin ? -0.37f : 0.26f;
        var rings = new Vector3[shelves.Length, sectors];
        for (int row = 0; row < shelves.Length; row++)
        {
            Vector4 shelf = shelves[row];
            for (int side = 0; side < sectors; side++)
            {
                float angle = clock + side * (Mathf.Tau / sectors);
                float split = 1f + 0.13f * Mathf.Sin(angle * 3f) + 0.07f * Mathf.Cos(row * 1.2f + angle * 6f);
                float x = Mathf.Cos(angle) * shelf.Y * split + shelf.W;
                float z = Mathf.Sin(angle) * shelf.Z * split - shelf.X * (fin ? 0.17f : 0.05f);
                float y = shelf.X + x * (fin ? 0.21f : -0.075f) + 0.021f * Mathf.Sin(angle * 2f + row);
                rings[row, side] = new Vector3(x, y, z);
            }
        }

        ShaderMaterial material = CliffMaterial(fin ? "#a27e5c" : "#b18b66", damp: false);
        material.SetShaderParameter("sandstone", true);
        material.SetShaderParameter("texture_weight", 0.55f);
        var surface = FieldSurface();
        surface.SetSmoothGroup(uint.MaxValue);
        Vector4 top = shelves[^1];
        var summit = new Vector3(top.W, top.X + 0.025f, fin ? -0.14f : -0.04f);
        for (int side = 0; side < sectors; side++)
        {
            int next = (side + 1) % sectors;
            for (int row = 0; row < shelves.Length - 1; row++)
            {
                AddQuad(surface, rings[row, side], rings[row, next], rings[row + 1, side], rings[row + 1, next], flip: false);
            }
            surface.AddVertex(summit);
            surface.AddVertex(rings[shelves.Length - 1, side]);
            surface.AddVertex(rings[shelves.Length - 1, next]);
        }
        surface.GenerateNormals();
        surface.Index();
        cached = FinishFieldSurface(surface, material);
        return cached;
    }
}
