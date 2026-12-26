using Godot;
using Hanul.Sim.Content;

namespace Hanul.Client.Campaign;

internal sealed partial class TownSpatialView
{
    // At the gate, plant in gaps between the walls and the higher rock shelves.
    // The low branches stay clear of roads, lanterns and the gate apron.
    internal void AddGateGroves(Vector2 town, Terrain terrain, ulong seed,
        IReadOnlyList<GroundArt.Decoration> decor, List<(Vector2 Feet, float Height, uint Seed)> meadow,
        Func<Vector2, bool> clear)
    {
        bool hills = terrain == Terrain.Hills;
        var shade = new List<Transform3D>();
        var scrub = new List<Transform3D>();
        var roots = new List<Vector2>();
        // Include the overhanging roof of each gallery, not just the solid wall.
        var walls = new Rect2(town - new Vector2(124f, 70f), new Vector2(248f, 106f)).Grow(12f);
        float start = TownGround.Hash((int)town.X, (int)town.Y, seed) % 360 * Mathf.Tau / 360f;
        int groups = 0;
        for (int i = 0; i < 48 && groups < 9; i++)
        {
            uint roll = TownGround.Hash(i, 72, seed);
            float angle = start + i * 2.4f;
            float distance = hills ? 122f + roll % 13 : 126f + roll % 76;
            Vector2 feet = town + Vector2.FromAngle(angle) * distance;
            if (!Free(feet, 50f)) continue;

            float height = (hills ? 34f : 29f) + (roll >> 10) % 11;
            Plant(feet, height, roll);
            groups++;
            Vector2 tangent = Vector2.FromAngle(angle).Orthogonal();
            if ((roll & 3) != 0)
            {
                Vector2 next = feet + tangent * (16f + (roll >> 15) % 7);
                if (Free(next, 15f))
                    Plant(next, height * 0.68f, TownGround.Hash(i, 83, seed));
            }

            for (int k = 0; k < 5; k++)
            {
                uint leaf = TownGround.Hash(i, k, roll);
                var foot = feet - tangent * (5f + k * 3.5f) + Vector2.FromAngle(angle) * (leaf % 11 - 5f);
                if (!clear(foot)) continue;
                float scale = 3f + (leaf >> 6) % 5;
                scrub.Add(FieldTransform(foot, scale * 0.17f, new Vector3(scale * 1.45f, scale * 0.8f, scale), angle));
            }
        }
        AddFieldInstances(_contactMesh, shade, castShadows: false);
        AddFieldInstances(Canopy(hills ? "#4f6950" : "#657740"), scrub, castShadows: false);

        bool Free(Vector2 at, float clearance)
        {
            if (walls.HasPoint(at) || !clear(at)) return false;
            foreach (var root in roots)
                if (root.DistanceSquaredTo(at) < clearance * clearance) return false;
            foreach (var tree in meadow)
                if (tree.Feet.DistanceSquaredTo(at) < 15f * 15f) return false;
            foreach (var piece in decor)
                if (piece.Feet.DistanceSquaredTo(at) < 15f * 15f && HasFieldMesh(piece)) return false;
            return true;
        }

        void Plant(Vector2 at, float height, uint roll)
        {
            roots.Add(at);
            meadow.Add((at, height, roll));
            shade.Add(ShadeOnSlope(at, height * 0.94f));
        }
    }

    // The exposed face runs along the contour. On its high side a small stand
    // of pines breaks up the skyline, with grasses at the lower lip.
    private void AddWoodedLedges(List<Vector2> anchors, Func<Vector2, bool> clear,
        List<(Vector2 Feet, float Height, uint Seed)> meadow)
    {
        if (anchors.Count == 0) return;
        bool low = GameOptions.LowGraphics;
        var pines = new List<(Vector2 Feet, float Height, uint Seed, string Species)>();
        var stones = new List<Transform3D>();
        var scrub = new List<Transform3D>();
        var grass = new List<Transform3D>();
        var shade = new List<Transform3D>();
        foreach (Vector2 centre in anchors)
        {
            uint roll = TownGround.Hash((int)centre.X, (int)centre.Y, 612);
            var slope = new Vector2(
                FieldSurfaceLevel(centre + Vector2.Right * 13) - FieldSurfaceLevel(centre - Vector2.Right * 13),
                FieldSurfaceLevel(centre + Vector2.Down * 13) - FieldSurfaceLevel(centre - Vector2.Down * 13));
            Vector2 up = slope.LengthSquared() > 1f ? slope.Normalized() : Vector2.FromAngle(roll % 37 * 0.17f);
            Vector2 along = up.Orthogonal();
            float yaw = -Mathf.Atan2(along.Y * DepthScale, along.X);
            int tallest = (int)((roll >> 8) % 3) - 1;
            for (int i = -1; i <= 1; i++)
            {
                uint key = TownGround.Hash(i, 17, roll);
                Vector2 at = centre + along * (i * 14f) + up * (i == 0 ? 0f : (key >> 16) % 13 - 6f);
                if (clear(at))
                {
                    float width = (i == 0 ? 15f : 7f) + key % 7;
                    var scale = new Vector3(width, width * (0.51f + (key >> 13) % 5 * 0.08f), width * 0.76f);
                    var turn = new Basis(Vector3.Up, yaw + ((key >> 7) % 7 - 3f) * 0.23f);
                    var basis = SlopeFrame(at, width * 0.24f) * turn;
                    stones.Add(new Transform3D(basis.ScaledLocal(scale), GroundSpatial(at, -0.5f)));
                    shade.Add(ShadeOnSlope(at, width * 1.42f));
                }
                Vector2 root = at + up * (9f + (key >> 10) % 10);
                if (clear(root))
                {
                    float height = (i == tallest ? 36f : 19f) + (key >> 18) % 12;
                    if (i == tallest || key % 3 == 0)
                        pines.Add((root, height, key, (key & 4) == 0 ? "pine" : "fir"));
                    else if (!low || (key & 1) == 0)
                        meadow.Add((root, height, key));
                    else
                        height = 10f;
                    shade.Add(ShadeOnSlope(root, height));
                    scrub.Add(FieldTransform(root, 1.3f, new Vector3(11f, 6f, 9f), yaw));
                }
                for (int j = 0; j < (low ? 3 : 5); j++)
                {
                    Vector2 toe = at + along * (j * 4f - 6f) - up * (4f + (key >> (j * 4)) % 7);
                    if (!clear(toe)) continue;
                    float size = 4f + (key >> (12 + j * 3)) % 6;
                    if (j == 1)
                        scrub.Add(FieldTransform(toe, size * 0.15f, new Vector3(size * 1.6f, size * 0.78f, size), yaw));
                    else
                        grass.Add(FieldTransform(toe, 0f, new Vector3(size, size, size), yaw + j));
                }
            }
        }
        AddConifers(pines, new Color("#496653"), Vector2.Zero);
        AddFieldInstances(CliffRock("#626753"), stones, castShadows: !low);
        AddFieldInstances(Canopy("#5f7547"), scrub, castShadows: false);
        AddFieldInstances(GrassTuft("#969851"), grass, castShadows: false);
        AddFieldInstances(_contactMesh, shade, castShadows: false);
    }

    // Sample the same relief as the field and the pointer. Measure equal
    // distances along the horizontal axes after the game's depth stretch.
    private Basis SlopeFrame(Vector2 foot, float span)
    {
        Vector2 x = Vector2.Right * span;
        Vector2 z = Vector2.Down * (span / DepthScale);
        var normal = new Vector3(FieldSurfaceLevel(foot - x) - FieldSurfaceLevel(foot + x), 2f * span,
            FieldSurfaceLevel(foot - z) - FieldSurfaceLevel(foot + z)).Normalized();
        return new Basis(new Quaternion(Vector3.Up, normal));
    }

    private Transform3D ShadeOnSlope(Vector2 foot, float size) =>
        new(SlopeFrame(foot, size * 0.22f).ScaledLocal(new Vector3(size / 15f, 1f, size / 11f)),
            GroundSpatial(foot, 0.38f));
}
