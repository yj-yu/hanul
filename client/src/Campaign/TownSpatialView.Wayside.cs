using Godot;
using Hanul.Sim.Content;

namespace Hanul.Client.Campaign;

internal sealed partial class TownSpatialView
{
    // The road runs through little copses with breaks for the open fields.
    // Only low scrub spills down the bank towards the traveller.
    internal void AddWaysideGroves(Vector2[] road, ulong seed, Func<Vector2, bool> clear,
        List<(Vector2 Feet, float Height, uint Seed)> meadow)
    {
        var firs = new List<Transform3D>();
        var stones = new List<Transform3D>();
        var scrub = new List<Transform3D>();
        var blades = new List<Transform3D>();
        var shadows = new List<Transform3D>();
        bool hills = _fieldBiome == Terrain.Hills;
        bool low = GameOptions.LowGraphics;

        // Stagger the two shoulders. Keep the silhouettes in both quality modes.
        for (int i = 1; i < road.Length - 1; i += 2)
        {
            uint roll = TownGround.Hash(i, 117, seed);
            if (i > 3 && i < road.Length - 4 && roll % 5 == 0) continue;
            Vector2 along = (road[i + 1] - road[i - 1]).Normalized();
            Vector2 outward = along.Orthogonal() * ((i & 2) == 0 ? 1f : -1f);
            Vector2 shoulder = road[i] + along * ((roll >> 4) % 33 - 16f);
            Vector2 root = shoulder + outward * (76f + (roll >> 10) % 34);
            float height = 33f + (roll >> 18) % 13;
            bool pine = hills ? roll % 4 != 0 : roll % 4 == 0;
            Plant(root, height, roll, pine);
            float lean = (roll & 16) == 0 ? -1f : 1f;
            Plant(root + along * (lean * 21f) + outward * 9f,
                height * 0.68f, TownGround.Hash(i, 22, roll), true);

            // The exposed ledge runs with the road. Smaller fragments and
            // tufts meet its lower edge instead of forming two parallel rows.
            Vector2 toe = shoulder + outward * (44f + (roll >> 16) % 18);
            float yaw = -Mathf.Atan2(along.Y * DepthScale, along.X);
            bool rocky = hills || (roll & 8) == 0;
            for (int j = 0; j < 4; j++)
            {
                uint detail = TownGround.Hash(i, j, roll);
                Vector2 foot = toe + along * (lean * j * 8f) + outward * (detail % 11 - 5f);
                if (!clear(foot)) continue;
                float width = (18f - j * 3f) * (0.75f + (detail >> 7) % 9 * 0.06f);
                float turn = yaw + ((detail >> 11) % 9 - 4f) * 0.12f;
                bool stone = rocky && j < 2;
                var size = new Vector3(width, width * (stone ? 0.69f : 0.53f), width * 0.79f);
                (stone ? stones : scrub).Add(new Transform3D(new Basis(Vector3.Up, turn).ScaledLocal(size),
                    GroundSpatial(foot, width * 0.16f)));
                shadows.Add(ShadeOnSlope(foot, width * 1.6f));
                for (int k = 0; k < (low ? 1 : 3); k++)
                {
                    Vector2 tuft = foot + along * (k * 3.7f - 4f) - outward * (width * 0.38f + k);
                    if (!clear(tuft)) continue;
                    float scale = 3.8f + (detail >> (14 + k * 4)) % 6;
                    blades.Add(FieldTransform(tuft, 0f, new Vector3(scale, scale * 1.12f, scale), turn + k));
                }
            }
        }

        if (firs.Count > 0)
            AddFieldInstances(_valleyFir ??= BuildValleyConifer(larch: false), firs, castShadows: !low);
        if (stones.Count > 0)
            AddFieldInstances(CliffRock("#918978"), stones, castShadows: !low);
        AddFieldInstances(Canopy("#788953"), scrub, castShadows: false);
        AddFieldInstances(GrassTuft("#bba867"), blades, castShadows: false);
        AddFieldInstances(_contactMesh, shadows, castShadows: false);

        void Plant(Vector2 foot, float height, uint key, bool pine)
        {
            if (!clear(foot)) return;
            if (!pine)
                meadow.Add((foot, height, key));
            else
                firs.Add(FieldTransform(foot, 0, new Vector3(height * 1.3f, height, height),
                    (key >> 24) * Mathf.Tau / 256f));
            shadows.Add(ShadeOnSlope(foot, height * 1.1f));
        }
    }
}
