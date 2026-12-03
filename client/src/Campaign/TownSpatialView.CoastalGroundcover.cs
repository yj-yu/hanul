using Godot;

namespace Hanul.Client.Campaign;

internal sealed partial class TownSpatialView
{
    internal void AddCoastalGroundcover(Vector2 centre, Vector2 radii, Vector2 inland,
        ulong worldSeed, Func<Vector2, bool> canPlace)
    {
        var grasses = new List<Transform3D>();
        var seedHeads = new List<Transform3D>();
        var flowers = new List<Transform3D>();
        var shingle = new List<Transform3D>();
        int groups = Mathf.Clamp(Mathf.RoundToInt(radii.X / 28f), 9, 44);
        for (int i = 0; i < groups; i++)
        {
            uint seed = TownGround.Hash(i + (int)centre.X, (int)centre.Y, worldSeed);
            if (seed % 7 < 2)
            {
                continue;
            }

            float angle = inland.Angle() + Mathf.Lerp(-0.96f, 0.96f, (i + (seed % 31) / 31f) / groups);
            Vector2 radial = Vector2.FromAngle(angle);
            Vector2 shoreline = centre + radial * radii;
            Vector2 normal = (radial / radii).Normalized();
            Vector2 tangent = normal.Orthogonal();
            float setback = 13f + (seed >> 5) % 65;
            Vector2 pocket = shoreline + normal * setback;
            bool blooms = setback > 24f && (seed >> 13) % 4 == 0;
            for (int blade = 0; blade < 4; blade++)
            {
                uint variation = seed ^ ((uint)blade * 0x9e3779b9u);
                Vector2 feet = pocket + tangent * ((int)(variation % 25) - 12f)
                    + normal * ((int)((variation >> 6) % 17) - 8f);
                if (!canPlace(feet))
                {
                    continue;
                }

                float height = 4.7f + (variation >> 13) % 16 * 0.32f;
                float yaw = Mathf.Atan2(tangent.Y, tangent.X) + (variation % 7) * 0.22f;
                List<Transform3D> tuft = blade == 0 && setback < 45f ? seedHeads : grasses;
                tuft.Add(FieldTransform(feet, 0.16f, new Vector3(height * 1.25f, height, height * 0.84f), yaw));
                if (blooms && blade < 3)
                {
                    Vector2 tip = feet + tangent * 0.6f;
                    flowers.Add(FieldTransform(tip, height * 0.68f, new Vector3(1.5f, 1.2f, 1.5f), yaw));
                }

                if (blade == 2 && canPlace(feet - normal * 3f))
                {
                    shingle.Add(FieldTransform(feet - normal * 3f, 0.36f,
                        new Vector3(6.7f, 2.6f, 4.9f), yaw));
                }
            }
        }

        AddFieldInstances(GrassTuft("#5f7551"), grasses, castShadows: false);
        AddFieldInstances(GrassTuft("#96915b"), seedHeads, castShadows: false);
        AddFieldInstances(FieldOrb("#c5949f"), flowers, castShadows: false);
        AddFieldInstances(CliffRock("#9c9987"), shingle, castShadows: false);
    }

    internal void AddCoastalPathGrass(Vector2[] road, ulong worldSeed, Func<Vector2, bool> canPlace)
    {
        var grass = new List<Transform3D>();
        int tuftsPerPatch = GameOptions.LowGraphics ? 4 : 6;
        for (int index = 3; index < road.Length - 3; index += 3)
        {
            uint seed = TownGround.Hash(index, (int)road[index].Y, worldSeed);
            if (seed % 5 == 0)
            {
                continue;
            }

            Vector2 forward = (road[index + 1] - road[index - 1]).Normalized();
            Vector2 outward = forward.Orthogonal() * ((seed & 1) == 0 ? -1f : 1f);
            Vector2 pocket = road[index] + outward * (22f + (seed >> 5) % 15);
            float bend = -Mathf.Atan2(forward.Y * DepthScale, forward.X);
            for (int tuft = 0; tuft < tuftsPerPatch; tuft++)
            {
                uint detail = TownGround.Hash(index, tuft, seed);
                Vector2 feet = pocket + forward * ((int)(detail % 37) - 18)
                    + outward * ((int)((detail >> 6) % 13) - 6);
                if (!canPlace(feet))
                {
                    continue;
                }

                float height = 2.8f + ((detail >> 13) % 16) * 0.28f;
                float yaw = bend + ((int)((detail >> 19) % 11) - 5) * 0.13f;
                grass.Add(FieldTransform(feet, 0.14f, new Vector3(height * 1.55f, height, height), yaw));
            }
        }

        // Keep the sparse windblown patches in a single unshadowed batch along the route.
        if (AddFieldInstances(GrassTuft("#8a8965"), grass, castShadows: false) is { } plants)
        {
            plants.Name = "CoastalPathGrass";
        }
    }
}
