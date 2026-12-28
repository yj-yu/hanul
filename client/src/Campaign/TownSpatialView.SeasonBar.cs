using Godot;

namespace Hanul.Client.Campaign;

internal sealed partial class TownSpatialView
{
    private const float SeasonStake = 14f;
    private sealed record SeasonBar(Node3D Root, MeshInstance3D Rope, MeshInstance3D Cross);
    private readonly SeasonBar?[] _seasonBars = new SeasonBar?[6];
    private static readonly Lazy<StandardMaterial3D> SeasonPaint = new(() => RackMaterial(.28f));
    private static readonly Lazy<ArrayMesh> SeasonRope = new(BuildSeasonRope);
    private static readonly Lazy<ArrayMesh> IceCross = new(() => BuildSeasonCross(true));
    private static readonly Lazy<ArrayMesh> FordCross = new(() => BuildSeasonCross(false));

    internal void HideUnusedSeasonBars(int used)
    {
        for (int i = used; i < _seasonBars.Length; i++)
            if (_seasonBars[i] != null) ShowSeasonBar(null, default, false, i);
    }

    internal void ShowSeasonBar(Vector2? feet, Vector2 heading, bool ice, int slot = 0)
    {
        if ((uint)slot >= (uint)_seasonBars.Length) return;
        ref SeasonBar? bar = ref _seasonBars[slot];
        if (bar != null && !AttachedToField(bar.Root)) bar = null;
        if (feet is not { } at || heading.IsZeroApprox())
        {
            bar?.Root.Hide();
            return;
        }
        if (bar == null)
        {
            var root = new Node3D { Name = $"SeasonBar{slot}" };
            var rope = new MeshInstance3D { Name = "Rope", Mesh = SeasonRope.Value };
            var cross = new MeshInstance3D { Name = "Cross" };
            _fortifications.AddChild(root);
            root.AddChild(rope);
            root.AddChild(cross);
            bar = new(root, rope, cross);
        }

        // Stretch the rope across the road grade while keeping the two stakes plumb.
        float yaw = TravelYaw(heading) + Mathf.Pi * .5f;
        Basis road = new(Vector3.Up, yaw);
        Vector2 offset = FieldLocal(road.X * SeasonStake);
        Vector3 left = GroundActorSpatial(at - offset), right = GroundActorSpatial(at + offset);
        Basis grade = new((right - left) / (2f * SeasonStake), Vector3.Up, road.Z);
        var span = new Transform3D(grade, (left + right) * .5f);
        if (bar.Rope.Transform != span) bar.Rope.Transform = span;

        // Keep the crossed staves legible from either bank, including a view down the rope.
        Vector3 eye = _camera.Basis.Z;
        float facing = Mathf.Atan2(eye.X, eye.Z);
        facing -= .38f * Mathf.Sin(2f * (facing - yaw));
        var pose = new Transform3D(new Basis(Vector3.Up, facing), GroundActorSpatial(at));
        if (bar.Cross.Transform != pose) bar.Cross.Transform = pose;
        ArrayMesh sign = ice ? IceCross.Value : FordCross.Value;
        if (bar.Cross.Mesh != sign) bar.Cross.Mesh = sign;
        if (!bar.Root.Visible) bar.Root.Show();
        AddContact(at, field: true, scale: .53f);
        if (GameOptions.LowGraphics) return;
        AddContact(at - offset, field: true, scale: .46f);
        AddContact(at + offset, field: true, scale: .46f);
    }

    private static ArrayMesh BuildSeasonRope()
    {
        using var mesh = FieldSurface();
        Color post = new("#75432b"), band = new("#5c2025"), red = new("#f03421");
        Color straw = new("#ffd078"), stone = new("#554944");
        for (int side = -1; side <= 1; side += 2)
        {
            float x = side * SeasonStake;
            RackBox(mesh, new(x, 0, 0), new(5, 3.4f, 5), stone);
            RackBox(mesh, new(x, 7, 0), new(2.6f, 13, 2.6f), post);
            RackBox(mesh, new(x, 13.4f, 0), new(3, 1.5f, 3), straw);
            RackBox(mesh, new(x, 10.8f, 0), new(3.9f, 3.6f, 3.9f), red);
            RackBox(mesh, new(x, 11.3f, 0), new(4.1f, .9f, 4.1f), straw);

            // Sag to the centre peg. Two folded paper tails hang inside the bindings.
            float slope = side * .25f;
            RackBox(mesh, new(x * .5f, 9, 0), new(14.6f, 3.1f, 2), band, slope);
            RackBox(mesh, new(x * .5f, 9.2f, 0), new(14.5f, 1.9f, 2.3f), red, slope);
            RackBox(mesh, new(side * 10.6f, 7.6f, 0), new(2.3f, 5.6f, 1.6f), straw, -.15f * side);
            RackBox(mesh, new(side * 10.3f, 5, 0), new(2.4f, 1.3f, 1.8f), red, -.15f * side);
        }
        mesh.GenerateNormals();
        return FinishFieldSurface(mesh, SeasonPaint.Value);
    }

    private static ArrayMesh BuildSeasonCross(bool ice)
    {
        using var mesh = FieldSurface();
        Color bark = new("#472b21"), cut = new("#ffedaf"), knot = new("#d72b1d");
        Color dye = ice ? new("#3997be") : new("#cc7026");
        Color trim = ice ? new("#bef5ff") : new("#ffce64");
        RackBox(mesh, new(0, 7, 0), new(2.8f, 16, 2.8f), bark);
        RackBox(mesh, new(0, 7.3f, 0), new(4, 3.7f, 4), knot);
        for (int side = -1; side <= 1; side += 2)
        {
            float turn = side * .82f;
            Vector3 centre = new(0, 16, side * 1.2f);
            RackBox(mesh, centre, new(25, 4.6f, 2), bark, turn);
            RackBox(mesh, centre, new(23.6f, 2.9f, 2.3f), cut, turn);
            // The cut ends carry the colours of the ice road or the ford.
            Vector3 tip = centre + new Vector3(side * Mathf.Cos(turn), Mathf.Sin(.82f), 0) * 9.2f;
            RackBox(mesh, tip, new(2.6f, 4.9f, 2.6f), dye, turn);
            RackBox(mesh, tip, new(1.1f, 5f, 2.8f), trim, turn);
        }
        RackBox(mesh, new(0, 16, 0), new(5.4f, 5.4f, 5.2f), knot, Mathf.Pi * .25f);
        RackBox(mesh, new(0, 16, 0), new(2.5f, 2.5f, 5.5f), trim, Mathf.Pi * .25f);
        mesh.GenerateNormals();
        return FinishFieldSurface(mesh, SeasonPaint.Value);
    }
}
