using Godot;

namespace Hanul.Client.Campaign;

internal sealed partial class TownSpatialView
{
    private static readonly Lazy<ArrayMesh> StrawSole = new(() => WatchSole(true));
    private static readonly Lazy<ArrayMesh> SearchSole = new(() => WatchSole(false));
    private static readonly Lazy<ArrayMesh> DishSole = new(BuildDishSole);
    private readonly WatchPrints _watchTrail = new(), _dishTrail = new();

    private sealed class WatchPrints
    {
        internal MultiMeshInstance3D? Node;
        internal readonly List<Vector2> Stones = new();
        internal Lazy<ArrayMesh>? Sole;
    }

    // The last stone on the way in is the first on the way out. Keep the
    // old prints in their own batch as the diner walks back over them.
    internal void ShowWatchTrail(IReadOnlyList<Vector2> points, bool grain, int dishStart = -1)
    {
        int end = RoomView ? 0 : points.Count - 1;
        int turn = grain && dishStart >= 0 && dishStart < end ? dishStart : end;
        ShowWatchPrints(_watchTrail, points, 0, turn, grain ? StrawSole : SearchSole);
        ShowWatchPrints(_dishTrail, points, turn, end, DishSole);
    }

    // The walkers leave alternating soles along the actual bends. Only a change
    // of route or a new town needs to resample the paving and bridge heights.
    private void ShowWatchPrints(WatchPrints prints, IReadOnlyList<Vector2> points, int first, int last,
        Lazy<ArrayMesh> sole)
    {
        var stones = prints.Stones;
        if (last <= first)
        {
            if (stones.Count == 0) return;
            if (AttachedToField(prints.Node)) prints.Node!.Hide();
            stones.Clear();
            return;
        }

        bool dishes = sole == DishSole;
        if (!AttachedToField(prints.Node))
        {
            prints.Node = new MultiMeshInstance3D
            {
                Name = dishes ? "DishTrail" : "WatchTrail",
                Multimesh = new MultiMesh { TransformFormat = MultiMesh.TransformFormatEnum.Transform3D },
                CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
            };
            _fortifications.AddChild(prints.Node);
            stones.Clear();
        }
        if (prints.Sole == sole && stones.Count == last - first + 1)
        {
            int same = 0;
            while (same < stones.Count && stones[same] == points[first + same]) same++;
            if (same == stones.Count) return;
        }

        var trail = prints.Node!;
        var batch = trail.Multimesh;
        if (prints.Sole != sole || batch.Mesh == null) batch.Mesh = sole.Value;
        prints.Sole = sole;
        stones.Clear();
        float length = 0;
        for (int i = first; i <= last; i++)
        {
            stones.Add(points[i]);
            if (i > first) length += Spatial(points[i] - points[i - 1]).Length();
        }
        float stride = dishes ? 10.5f : 11.5f;
        int capacity = Mathf.CeilToInt(length / stride);
        if (batch.InstanceCount < capacity) batch.InstanceCount = Mathf.Max(128, capacity);
        int step = 0;
        float mark = Mathf.Min(stride, length) * .5f;
        for (int i = first + 1; i <= last; i++)
        {
            Vector2 run = points[i] - points[i - 1];
            float span = Spatial(run).Length();
            if (span < .01f) continue;
            Vector2 along = run / span;
            Vector3 right = Spatial(along).Cross(Vector3.Up);
            for (; mark < span; mark += stride)
            {
                float side = step % 2 == 0 ? 1f : -1f;
                // Keep to one side on the return, within the same strip of paving.
                float offset = dishes ? 1.6f + 1.2f * side : 1.65f * side;
                Vector2 foot = points[i - 1] + along * mark + GroundOffset(right) * offset;
                Vector3 facing = (GroundActorSpatial(foot + along) - GroundActorSpatial(foot - along)).Normalized();
                var pose = new Basis(right, right.Cross(facing), -facing);
                pose *= new Basis(Vector3.Up, -.14f * side);
                batch.SetInstanceTransform(step++, new Transform3D(pose, GroundActorSpatial(foot)));
            }
            mark -= span;
        }
        batch.VisibleInstanceCount = step;
        trail.Visible = step > 0;
    }

    // The bowl's pale lip leads, with a short red cloth heel behind it.
    // The dark contact edge sits just above even the loose grains on a shared stone.
    private static ArrayMesh BuildDishSole()
    {
        using var mesh = FieldSurface();
        Color shadow = new("#241931");
        RackBox(mesh, new(0, .24f, -1.4f), new(4.3f, .46f, 3.7f), shadow);
        RackBox(mesh, new(0, .24f, 2.05f), new(3.15f, .46f, 2.55f), shadow);
        RackBox(mesh, new(0, .52f, -2.37f), new(3.65f, .17f, 1f), new("#fffae6"));
        RackBox(mesh, new(0, .52f, -1.2f), new(3.1f, .17f, 1.34f), new("#62c8ed"));
        RackBox(mesh, new(0, .52f, -.16f), new(1.95f, .17f, .74f), new("#315599"));
        RackBox(mesh, new(0, .52f, 2.05f), new(2.5f, .17f, 1.85f), new("#e34542"));
        RackBox(mesh, new(-.55f, .62f, 1.62f), new(1.2f, .14f, .8f), new("#ff9466"));
        mesh.GenerateNormals();
        return FinishFieldSurface(mesh, RackMaterial(.64f));
    }

    // Toe towards -Z. A wide woven forefoot leaves loose grains. The search
    // party's split tread is legible even without its cold lantern colour.
    private static ArrayMesh WatchSole(bool grain)
    {
        using var mesh = FieldSurface();
        Color edge = new(grain ? "#6a3923" : "#1e3957");
        Color heel = new(grain ? "#e3973d" : "#6cb9d6");
        Color toe = new(grain ? "#ffdd86" : "#c9f7fc");
        RackBox(mesh, new(0, .06f, -1.34f), new(4, .16f, 3.8f), edge);
        RackBox(mesh, new(0, .06f, 2.25f), new(3.1f, .16f, 2), edge);
        RackBox(mesh, new(0, .17f, 2.22f), new(2.45f, .15f, 1.38f), heel);
        if (grain)
        {
            RackBox(mesh, new(0, .17f, -1.58f), new(3.4f, .15f, 2.35f), toe);
            RackBox(mesh, new(0, .18f, .02f), new(2.9f, .16f, .8f), heel);
            RackBox(mesh, new(3.35f, .14f, -.5f), new(.85f, .55f, 1.5f), toe);
            RackBox(mesh, new(2.6f, .14f, 1.6f), new(1.15f, .48f, .8f), heel);
        }
        else
        {
            foreach (int side in new[] { -1, 1 })
                RackBox(mesh, new(side, .17f, -1.5f), new(1.45f, .16f, 2.7f), toe);
        }
        mesh.GenerateNormals();
        return FinishFieldSurface(mesh, RackMaterial(.64f));
    }
}
