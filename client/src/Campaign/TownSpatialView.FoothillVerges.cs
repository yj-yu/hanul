using Godot;

namespace Hanul.Client.Campaign;

internal sealed partial class TownSpatialView
{
    internal void AddFoothillVerges(Vector2[] road, ulong seed, Func<Vector2, bool> canPlace)
    {
        var shelves = new List<Transform3D>();
        var fragments = new List<Transform3D>();
        var grass = new List<Transform3D>();
        var flowers = new List<Transform3D>();

        for (int index = 2; index < road.Length - 2; index += 4)
        {
            uint roll = TownGround.Hash(index, (int)road[index].Y, seed);
            Vector2 tangent = (road[index + 1] - road[index - 1]).Normalized();
            Vector2 outward = tangent.Orthogonal() * ((roll & 1) == 0 ? 1f : -1f);
            Vector2 centre = road[index] + outward * (47f + (roll >> 5) % 13);
            if (!canPlace(centre))
            {
                continue;
            }

            float yaw = -Mathf.Atan2(tangent.Y * DepthScale, tangent.X) +
                ((int)((roll >> 16) % 15) - 7) * 0.043f;
            float width = 21f + (roll >> 11) % 18;
            shelves.Add(FieldTransform(centre, 0.6f, new Vector3(width, 8.7f, 17f), yaw));
            Vector2 upper = centre + outward * 8f + tangent * (width * 0.26f);
            if (canPlace(upper))
            {
                shelves.Add(FieldTransform(upper, 1.6f, new Vector3(width * 0.66f, 8.4f, 14f), yaw + 0.22f));
            }

            for (int item = 0; item < 6; item++)
            {
                uint detail = TownGround.Hash(index, item, roll);
                float along = ((int)(detail % 65) - 32) * 0.84f;
                Vector2 foot = centre + tangent * along - outward * (8f + (detail >> 7) % 13);
                if (!canPlace(foot))
                {
                    continue;
                }

                float size = 2.1f + (detail >> 13) % 7 * 0.53f;
                float turn = yaw + detail % 31 * 0.19f;
                if ((detail & 3) == 0)
                {
                    fragments.Add(FieldTransform(foot, 0.13f, new Vector3(size * 2.2f, size * 0.64f, size * 1.42f), turn));
                    continue;
                }
                grass.Add(FieldTransform(foot, 0f, new Vector3(size, size * 1.27f, size), turn));
                if (detail % 7 == 0)
                {
                    flowers.Add(FieldTransform(foot, size * 1.06f, new Vector3(1.15f, 0.95f, 1.15f), turn));
                }
            }
        }

        Material limestone = CliffRock("#85877a").SurfaceGetMaterial(0)!;
        AddFieldInstances(MountainSlateSlab(limestone), shelves);
        AddFieldInstances(CliffRock("#a09b83"), fragments, castShadows: false);
        AddFieldInstances(GrassTuft("#687951"), grass, castShadows: false);
        AddFieldInstances(FieldOrb("#e2d393"), flowers, castShadows: false);
    }
}
