using Godot;

namespace Hanul.Client.Campaign;

internal sealed partial class TownSpatialView
{
    private static readonly Lazy<ArrayMesh> MintSole = new(() => HouseSole(false));
    private static readonly Lazy<ArrayMesh> AmberSole = new(() => HouseSole(true));
    private readonly WatchPrints _mintSteps = new(), _amberSteps = new();

    // Separate the two walkers on shared paving before applying the camera's
    // depth scale. The street picker uses precisely the same pair of lanes.
    internal static Vector2 HouseTrackOffset(Vector2 direction, int slot) =>
        direction.Normalized().Orthogonal() * (slot == 0 ? -3f : 3f);

    internal static int HouseTrackCount(float span) => span < 8f ? 0 : Mathf.CeilToInt(span / 22f);

    internal void ShowHouseTracks(IReadOnlyList<Vector2> first, IReadOnlyList<Vector2> second)
    {
        StageHouseSteps(_mintSteps, first, 0);
        StageHouseSteps(_amberSteps, second, 1);
    }

    private void StageHouseSteps(WatchPrints prints, IReadOnlyList<Vector2> path, int slot)
    {
        var stones = prints.Stones;
        if (RoomView || path.Count < 2)
        {
            if (stones.Count == 0) return;
            if (AttachedToField(prints.Node)) prints.Node!.Hide();
            stones.Clear();
            return;
        }

        if (!AttachedToField(prints.Node))
        {
            prints.Node = new MultiMeshInstance3D
            {
                Name = slot == 0 ? "MintSteps" : "AmberSteps",
                Multimesh = new MultiMesh
                {
                    TransformFormat = MultiMesh.TransformFormatEnum.Transform3D,
                    Mesh = (slot == 0 ? MintSole : AmberSole).Value,
                },
                CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
            };
            _fortifications.AddChild(prints.Node);
            stones.Clear();
        }
        if (stones.Count == path.Count)
        {
            int same = 0;
            while (same < stones.Count && stones[same] == path[same]) same++;
            if (same == stones.Count) return;
        }

        // Centre each print between stones. Leave both the serving cloth and
        // the bowl on the sill clear, including on a single-tile errand.
        stones.Clear();
        int count = 0;
        for (int i = 0; i < path.Count; i++)
        {
            stones.Add(path[i]);
            if (i > 0) count += HouseTrackCount(path[i - 1].DistanceTo(path[i]));
        }
        var trail = prints.Node!;
        trail.Visible = count > 0;
        if (count == 0) return;
        var batch = trail.Multimesh;
        if (batch.InstanceCount < count) batch.InstanceCount = Math.Max(16, count);
        int stamp = 0;
        for (int i = 1; i < stones.Count; i++)
        {
            Vector2 run = stones[i] - stones[i - 1];
            int n = HouseTrackCount(run.Length());
            if (n == 0) continue;
            Vector2 start = stones[i - 1] + HouseTrackOffset(run, slot);
            Vector2 along = run.Normalized() * 2f;
            Vector2 across = GroundOffset(Spatial(along).Cross(Vector3.Up).Normalized()) * 2f;
            for (int j = 0; j < n; j++)
            {
                Vector2 foot = start + run * ((j + .5f) / n);
                // Sample both grades on the walkable surface, also on bridges.
                Vector3 facing = (GroundActorSpatial(foot + along) - GroundActorSpatial(foot - along)).Normalized();
                Vector3 slope = GroundActorSpatial(foot + across) - GroundActorSpatial(foot - across);
                Vector3 up = slope.Cross(facing).Normalized();
                var basis = new Basis(facing.Cross(up), up, -facing);
                batch.SetInstanceTransform(stamp++, new Transform3D(basis, GroundActorSpatial(foot)));
            }
        }
        batch.VisibleInstanceCount = stamp;
    }

    // The broad woven toe and the split toe remain distinct by shape at dusk.
    private static ArrayMesh HouseSole(bool split)
    {
        using var mesh = FieldSurface();
        Color edge = new(split ? "#411c27" : "#102235");
        Color toe = new(split ? "#ff8736" : "#50e0ae");
        Color lip = new(split ? "#fff0a2" : "#d5fff3");
        RackBox(mesh, new(0, .36f, -1.4f), new(4.7f, .76f, 4.2f), edge);
        RackBox(mesh, new(0, .36f, 2.1f), new(3.2f, .76f, 2.35f), edge);
        RackBox(mesh, new(0, .78f, 2.1f), new(2.1f, .16f, 1.2f), toe);
        if (split)
        {
            for (int side = -1; side <= 1; side += 2)
            {
                RackBox(mesh, new(side * 1.22f, .78f, -1.54f), new(1.44f, .16f, 3.2f), toe);
                RackBox(mesh, new(side * 1.22f, .9f, -2.61f), new(1.44f, .14f, 1f), lip);
            }
        }
        else
        {
            RackBox(mesh, new(0, .78f, -1.36f), new(3.7f, .16f, 2.76f), toe);
            RackBox(mesh, new(0, .9f, -2.55f), new(2.55f, .14f, 1.16f), lip);
        }
        mesh.GenerateNormals();
        return FinishFieldSurface(mesh, RackMaterial(.64f));
    }
}
