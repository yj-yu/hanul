using Godot;

namespace Hanul.Client.Campaign;

internal sealed partial class TownSpatialView
{
    internal void AddRiverBamboo(IReadOnlyList<Vector2> river, FieldRiverChannel channel, Func<Vector2, bool> canPlace)
    {
        var stalks = new List<Transform3D>();
        var joints = new List<Transform3D>();
        var branches = new List<Transform3D>();
        var leaves = new List<Transform3D>();
        int first = Mathf.CeilToInt(river.Count * 0.30f);
        int last = Mathf.FloorToInt(river.Count * 0.70f);
        for (int index = first; index < last; index += 7)
        {
            Vector2 water = river[index];
            float margin = channel.HalfWidthAt(water.Y) + 19f;
            float side = (index - first) % 2 == 0 ? 1f : -1f;
            Vector2 bank = water + Vector2.Right * margin * side;
            if (!canPlace(bank))
            {
                bank = water - Vector2.Right * margin * side;
                if (!canPlace(bank))
                {
                    continue;
                }
            }

            uint seed = TownGround.Hash((int)bank.X, (int)bank.Y, 811);
            for (int stalk = 0; stalk < 5; stalk++)
            {
                float yaw = seed % 37U * 0.17f + stalk * 2.4f;
                Vector2 baseAt = bank + Vector2.FromAngle(yaw) * (1.2f + stalk * 1.46f);
                if (!canPlace(baseAt))
                {
                    continue;
                }
                float height = 31f + (seed / 61U + (uint)stalk * 17U) % 23U;
                Vector3 root = GroundSpatial(baseAt);
                var upward = new Vector3(Mathf.Cos(yaw) * 4.1f, height, Mathf.Sin(yaw) * 3.4f);
                const int nodes = 7;
                for (int node = 0; node < nodes; node++)
                {
                    float from = node / (float)nodes;
                    float to = (node + 1) / (float)nodes;
                    float width = 1.85f - from * 1.02f;
                    Vector3 foot = root + upward * from;
                    Vector3 ring = root + upward * to;
                    AddSegment(stalks, foot, ring, width);
                    if (node < nodes - 1)
                    {
                        Vector3 axis = upward.Normalized() * 0.23f;
                        AddSegment(joints, ring - axis, ring + axis, width * 1.18f);
                    }
                    if (node >= 2)
                    {
                        float bearing = yaw + node * 1.8f;
                        var reach = new Vector3(Mathf.Cos(bearing) * 6.7f, 2.3f, Mathf.Sin(bearing) * 5.1f);
                        AddSegment(branches, foot, foot + reach, 0.39f);
                        for (int shoot = 0; shoot < 7; shoot++)
                        {
                            float leafYaw = -bearing + Mathf.Pi * 0.5f + (shoot - 3) * 0.41f;
                            var turn = new Basis(Vector3.Up, leafYaw) * new Basis(Vector3.Right, -0.25f + shoot * 0.11f);
                            float size = 2.5f + (shoot + node) % 3 * 0.72f;
                            Vector3 stem = foot + reach * (0.20f + shoot * 0.122f);
                            leaves.Add(new Transform3D(turn.ScaledLocal(new Vector3(size * 1.4f, size, size)), stem));
                        }
                    }
                }
            }
        }

        AddGroveInstances(BambooCylinder("#47683d"), stalks);
        AddGroveInstances(BambooCylinder("#6f8546"), joints);
        AddGroveInstances(BambooCylinder("#567642"), branches, castShadows: false);
        AddGroveInstances(BambooLeaf(), leaves, castShadows: false);

        static void AddSegment(List<Transform3D> batch, Vector3 start, Vector3 end, float width)
        {
            Vector3 line = end - start;
            Vector3 direction = line.Normalized();
            Vector3 cross = Vector3.Up.Cross(direction);
            var turn = new Basis(cross.Normalized(), Mathf.Acos(Mathf.Clamp(direction.Y, -1f, 1f)));
            batch.Add(new Transform3D(turn.ScaledLocal(new Vector3(width, line.Length(), width)), (start + end) * 0.5f));
        }

        static CylinderMesh BambooCylinder(string pigment) => new()
        {
            Height = 1f, TopRadius = 0.43f, BottomRadius = 0.5f, RadialSegments = 5, Rings = StraightRings,
            Material = FieldMaterial(new Color(pigment)),
        };
    }

    private static ArrayMesh BambooLeaf()
    {
        var blade = FieldSurface();
        blade.SetMaterial(new StandardMaterial3D
        {
            AlbedoColor = new Color("#567546"),
            CullMode = BaseMaterial3D.CullModeEnum.Disabled,
            Roughness = 1f,
        });
        var spine = new Vector3(0f, 0.045f, 0.55f);
        var tip = new Vector3(0.085f, -0.08f, 1f);
        var left = new Vector3(-0.16f, 0f, 0.50f);
        var right = new Vector3(0.14f, 0.01f, 0.61f);
        Triangle(Vector3.Zero, spine, left);
        Triangle(left, spine, tip);
        Triangle(Vector3.Zero, right, spine);
        Triangle(spine, right, tip);
        blade.GenerateNormals();
        return blade.Commit();

        void Triangle(Vector3 a, Vector3 b, Vector3 c)
        {
            blade.AddVertex(a);
            blade.AddVertex(b);
            blade.AddVertex(c);
        }
    }
}
