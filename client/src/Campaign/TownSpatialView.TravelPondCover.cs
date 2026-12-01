using Godot;

namespace Hanul.Client.Campaign;

internal sealed partial class TownSpatialView
{
    private static void AddTravelPondCover(IReadOnlyList<(Vector2 Centre, Vector2 Radii)> pools,
        Func<Vector2, bool> fits, List<(Vector2 Feet, float Height, uint Seed)> willows,
        List<(Vector2 Feet, float Height, uint Seed)> plants)
    {
        // The first pool is the main channel; its banks already have their own plants.
        for (int i = 1; i < pools.Count; i++)
        {
            (Vector2 centre, Vector2 radii) = pools[i];
            bool plantedWillow = false;
            uint seed = TownGround.Hash((int)centre.X, (int)centre.Y, 1679);
            float sweep = seed % 127 * (Mathf.Tau / 127f);
            for (int j = 0; j < 7; j++)
            {
                uint patch = TownGround.Hash((int)centre.X, (int)centre.Y + j, seed);
                float angle = sweep + j * (Mathf.Tau / 7f) + (patch % 21 - 10f) * 0.018f;
                Vector2 outward = Vector2.FromAngle(angle);
                Vector2 edge = centre + outward * radii;
                Vector2 at = edge + outward * (2.9f + (patch >> 10) % 4);
                if (fits(at))
                {
                    plants.Add((at, 5.4f + (patch >> 5) % 7 * 0.63f, patch));
                }

                if (!plantedWillow)
                {
                    Vector2 tree = edge + outward * (10f + (patch >> 20) % 5);
                    Vector2 tangent = new(-outward.Y, outward.X);
                    if (fits(tree) && fits(tree + outward * 8f)
                        && fits(tree + tangent * 8f) && fits(tree - tangent * 8f))
                    {
                        willows.Add((tree, 17f + (patch >> 3) % 7, patch));
                        plantedWillow = true;
                    }
                }
            }
        }
    }
}
