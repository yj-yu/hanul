using Godot;
using Hanul.Sim.Campaign;

namespace Hanul.Client.Campaign;

internal sealed partial class TownSpatialView
{
    private void AddHarbourLedges(TownPlan plan, int tile, IReadOnlyList<Transform3D> boats)
    {
        const int maxLedges = 6;
        const int columnsPerLedge = 4;
        var runs = new List<(int First, int Count, int Shore)>();
        for (int col = 0; col < plan.Width;)
        {
            int shore = (int)HarbourShore(plan, col, tile) / tile;
            if (!ClearEdge(col, shore))
            {
                col++;
                continue;
            }

            int first = col++;
            while (col < plan.Width && col - first < columnsPerLedge && HarbourShore(plan, col, tile) == shore * tile
                && ClearEdge(col, shore))
            {
                col++;
            }

            runs.Add((first, col - first, shore));
        }

        if (runs.Count == 0)
        {
            return;
        }

        var mesh = FieldSurface();
        foreach ((int first, int count, int shore) in runs
            .OrderBy(run => Mathf.Abs(run.First + run.Count * 0.5f - plan.CenterX))
            .ThenByDescending(run => run.Count)
            .Take(maxLedges))
        {
            ShapeLedge(first, count, shore);
        }

        AddFieldSurface(mesh, new StandardMaterial3D
        {
            AlbedoTexture = MaterialTile(TerrainMaterial.Sandstone),
            VertexColorUseAsAlbedo = true,
            VertexColorIsSrgb = true,
            Uv1Triplanar = true,
            Uv1Scale = new Vector3(0.043f, 0.064f, 0.047f),
            TextureFilter = BaseMaterial3D.TextureFilterEnum.LinearWithMipmapsAnisotropic,
            Roughness = 0.92f,
            SpecularMode = BaseMaterial3D.SpecularModeEnum.Disabled,
        });

        bool ClearEdge(int col, int shore)
        {
            TownTile bank = plan[col, shore - 1];
            if (bank is not (TownTile.Open or TownTile.Lane or TownTile.Road)
                || (bank == TownTile.Road && TownGround.Hash(col, shore - 1, 768) % 9 == 1))
            {
                return false;
            }

            Vector2 min = new(col * tile + 1f, shore * tile - 0.55f);
            Vector2 max = new((col + 1) * tile - 1f, shore * tile + tile * 0.96f);
            foreach (Transform3D boat in boats)
            {
                Vector2 centre = new(boat.Origin.X, boat.Origin.Z / DepthScale);
                // Enclose the full 32-pixel sampan, plus clearance for its line from the bank.
                if (centre.DistanceSquaredTo(centre.Clamp(min, max)) < 23f * 23f)
                {
                    return false;
                }
            }

            return true;
        }

        void ShapeLedge(int first, int count, int shore)
        {
            // Light seams sit immediately above the darker, tide-polished risers.
            ReadOnlySpan<(float Depth, float Rise, Color Tone)> profile =
            [
                (-0.55f, 0.80f, new Color("#9c9c87")),
                ( 2.10f, 0.81f, new Color("#b2aa92")),
                ( 3.15f, 0.59f, new Color("#666b61")),
                ( 6.50f, 0.53f, new Color("#8a8a70")),
                ( 7.80f, 0.35f, new Color("#5d685e")),
                (10.40f, 0.32f, new Color("#8a937a")),
                (12.30f, 0.12f, new Color("#566e64")),
                (15.00f, -0.08f, new Color("#566e64")),
            ];
            Span<Vector3> previous = stackalloc Vector3[profile.Length];
            Span<Vector3> current = stackalloc Vector3[profile.Length];
            float left = first * tile + 1.2f;
            float right = (first + count) * tile - 1.2f;
            int sections = count * 5;
            float phase = TownGround.Hash(first, shore, 4991) % 101 * 0.073f;
            for (int section = 0; section <= sections; section++)
            {
                float t = section / (float)sections;
                float taper = Mathf.SmoothStep(0f, 0.24f, Mathf.Min(t, 1f - t));
                float fracture = Mathf.Sin(section * 1.72f + phase);
                float ripple = Mathf.Sin(section * 0.72f + phase);
                float relief = 5.9f + ripple * 0.56f + fracture * 0.17f;
                for (int row = 0; row < profile.Length; row++)
                {
                    (float depth, float rise, _) = profile[row];
                    float reach = depth < 0f ? depth : depth * (0.22f + taper * 0.78f)
                        * (0.91f + ripple * 0.07f) + fracture * 0.30f;
                    float x = Mathf.Lerp(left, right, t) + fracture * taper * (row % 2 == 0 ? 0.24f : -0.34f);
                    current[row] = Spatial(new Vector2(x, shore * tile + reach),
                        Canal - 0.15f + relief * taper * rise);
                }
                if (section > 0)
                {
                    for (int row = 0; row < profile.Length - 1; row++)
                    {
                        Color face = profile[row].Tone.Lerp(profile[row].Tone.Darkened(0.14f), (fracture + 1f) * 0.5f);
                        Triangle(previous[row], current[row], previous[row + 1], face);
                        Triangle(current[row], current[row + 1], previous[row + 1], face);
                    }
                }
                current.CopyTo(previous);
            }
        }

        void Triangle(Vector3 a, Vector3 b, Vector3 c, Color tone)
        {
            mesh.SetNormal((c - a).Cross(b - a).Normalized());
            mesh.SetColor(tone);
            mesh.AddVertex(a);
            mesh.AddVertex(b);
            mesh.AddVertex(c);
        }
    }
}
