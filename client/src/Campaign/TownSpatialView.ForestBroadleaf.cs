using Godot;

namespace Hanul.Client.Campaign;

internal sealed partial class TownSpatialView
{
    private static void AddForestBroadleaf(Vector3 root, float height, uint seed, bool hasSprays,
        Action<Vector3, Vector3, float> branch, List<Transform3D> shade, List<Transform3D> sun, List<Transform3D> warm,
        List<(Transform3D Placement, Color Variants)> sprays)
    {
        int form = (int)(seed % 7);
        bool tall = form < 2;
        bool leaning = form is 2 or 3;
        float phase = seed % 113 * 0.0556f;
        Vector3 direction = new(Mathf.Cos(phase), 0f, Mathf.Sin(phase));
        height *= 0.86f + seed % 13 * 0.018f + (tall ? 0.11f : 0f);
        float forkHeight = tall ? 0.57f : leaning ? 0.39f : 0.44f;
        float bend = height * (leaning ? 0.22f : 0.087f);
        Vector3 knee = root + direction * (bend * 0.27f) + Vector3.Up * (height * 0.27f);
        Vector3 fork = root + direction * (bend * 0.70f) + Vector3.Up * (height * forkHeight);
        Vector3 leader = root + direction * bend + Vector3.Up * (height * (tall ? 0.99f : leaning ? 0.81f : 0.92f));
        branch(root - Vector3.Up, knee, height * 0.109f);
        branch(knee, fork, height * 0.084f);
        branch(fork, leader, height * 0.051f);
        Crown(leader, phase, tall ? 0.27f : 0.34f, tall ? 0.26f : 0.155f, sun);

        int branches = tall || leaning ? 4 : 5;
        bool turning = seed % 11 is 0 or 3;
        for (int limb = 0; limb < branches; limb++)
        {
            float variation = ((seed + (uint)(limb * 67)) % 17) / 16f;
            float step = limb / (float)(branches - 1);
            float yaw = phase + (leaning ? (step - 0.5f) * 2.75f : limb * 2.399f) + (variation - 0.5f) * 0.39f;
            Vector3 aim = new(Mathf.Cos(yaw), 0f, Mathf.Sin(yaw));
            float reach = height * ((tall ? 0.21f : leaning ? 0.35f : 0.37f) - step * 0.11f + variation * 0.08f);
            float rise = height * ((tall ? 0.66f : leaning ? 0.55f : 0.59f) + step * 0.24f + variation * 0.09f);
            Vector3 split = fork.Lerp(leader, step * 0.53f);
            Vector3 tip = root + direction * (bend * (0.56f + step * 0.31f)) + aim * reach + Vector3.Up * rise;
            Vector3 twig = split.Lerp(tip, 0.61f) + Vector3.Up * (height * 0.07f);
            branch(split, twig, height * (0.047f - step * 0.011f));
            branch(twig, tip, height * 0.024f);

            float width = (tall ? 0.28f : 0.37f) * (1.08f + variation * 0.16f - step * 0.29f);
            float depth = (tall ? 0.19f : 0.128f) + variation * 0.066f;
            Crown(tip - Vector3.Up * (height * 0.05f), yaw, width, depth, shade);
            Vector3 cap = tip.Lerp(leader, tall ? 0.23f : 0.18f) + Vector3.Up * (height * 0.041f);
            Crown(cap, yaw + 0.49f, width * 0.75f, depth * 0.84f, turning && limb % 3 != 1 ? warm : sun);
            if (hasSprays)
            {
                Spray(tip + aim * (height * 0.046f), yaw + 0.68f, variation, turning && limb % 3 != 1);
                if ((limb & 1) == 0)
                {
                    Spray(tip - aim * (height * 0.047f), yaw - 0.57f, 1f - variation, autumn: false);
                }
            }
        }

        void Crown(Vector3 at, float yaw, float width, float depth, List<Transform3D> band)
        {
            var tilt = new Basis(Vector3.Up, -yaw) * new Basis(Vector3.Forward, leaning ? -0.16f : -0.09f);
            var shape = new Vector3(width, depth, width * (tall ? 0.71f : 0.83f)) * height;
            band.Add(new Transform3D(tilt.ScaledLocal(shape), at));
        }

        void Spray(Vector3 at, float yaw, float variation, bool autumn)
        {
            var tilt = new Basis(Vector3.Up, -yaw) * new Basis(Vector3.Right, 0.43f + variation * 0.41f);
            var shape = new Vector3(0.58f + variation * 0.14f, 0.46f, 0.53f) * height;
            Vector3 pivot = at - Vector3.Up * (height * 0.15f);
            uint cell = (seed + (uint)(variation * 53f)) % 4;
            sprays.Add((new Transform3D(tilt.ScaledLocal(shape), pivot),
                new Color((cell + 0.25f) / 4f, autumn ? 1f : 0f, variation)));
        }
    }

    private static ArrayMesh ForestCrownMesh(Material material)
    {
        const int sides = 10;
        var leaves = FieldSurface();
        leaves.SetMaterial(material);
        Vector3 top = new(0.09f, 0.45f, -0.02f);
        Vector3 underneath = new(-0.03f, -0.46f, 0.04f);
        // Overlapping canopies use shallow, scalloped boughs with a raised shoulder and a shaded underside.
        for (int side = 0; side < sides; side++)
        {
            Vector3 rim = Ring(side, shoulder: false);
            Vector3 nextRim = Ring(side + 1, shoulder: false);
            Vector3 shoulder = Ring(side, shoulder: true);
            Vector3 nextShoulder = Ring(side + 1, shoulder: true);
            Triangle(top, shoulder, nextShoulder);
            Triangle(rim, nextRim, shoulder);
            Triangle(nextRim, nextShoulder, shoulder);
            Triangle(underneath, nextRim, rim);
        }

        leaves.GenerateNormals();
        return leaves.Commit();

        Vector3 Ring(int side, bool shoulder)
        {
            float azimuth = side % sides * Mathf.Tau / sides;
            float finger = Mathf.Cos(azimuth * 3f + 0.34f);
            float radius = (shoulder ? 0.33f : 0.49f) + finger * (shoulder ? 0.032f : 0.08f)
                + Mathf.Sin(azimuth * 4f) * 0.042f;
            float level = (shoulder ? 0.25f : -0.045f) + Mathf.Sin(azimuth * 2f + 0.53f) * 0.10f;
            return new Vector3(Mathf.Cos(azimuth) * radius, level, Mathf.Sin(azimuth) * radius);
        }

        void Triangle(Vector3 a, Vector3 b, Vector3 c)
        {
            leaves.AddVertex(a);
            leaves.AddVertex(b);
            leaves.AddVertex(c);
        }
    }
}
