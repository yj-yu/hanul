using Godot;

namespace Hanul.Client.Campaign;

internal sealed partial class TownSpatialView
{
    // Build only the counts actually seen. The displayed load and its
    // pick mesh always change together, even when revisiting another town.
    private static readonly DeliveryPart?[] WatchLoads = new DeliveryPart?[8];
    private MeshInstance3D? _watchDepot;
    private DeliveryPart? _depotLoad;

    internal void ShowWatchDepot(Vector2? feet, bool grain, int units)
    {
        if (_watchDepot != null && !AttachedToField(_watchDepot)) _watchDepot = null;
        if (RoomView || feet is not { } at || (grain && units <= 0))
        {
            if (_watchDepot is { Visible: true }) _watchDepot.Hide();
            return;
        }

        // One light still goes out for a lost cart when every guard returns.
        int count = Math.Clamp(units, 1, 4);
        _depotLoad = WatchLoads[(grain ? 4 : 0) + count - 1] ??= MakeWatchLoad(grain, count);
        if (_watchDepot == null)
        {
            _watchDepot = new MeshInstance3D { Name = "WatchDepot" };
            _fortifications.AddChild(_watchDepot);
            _watchDepot.AddChild(new MeshInstance3D
            {
                Mesh = _contactMesh, Position = Vector3.Up * .11f, Scale = new(1.92f, 1, 2.14f),
                CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
            });
        }
        if (_watchDepot.Mesh != _depotLoad.Mesh) _watchDepot.Mesh = _depotLoad.Mesh;
        var pose = new Transform3D(new Basis(Vector3.Up, Mathf.DegToRad(_baseCameraYaw)), GroundActorSpatial(at));
        if (_watchDepot.Transform != pose) _watchDepot.Transform = pose;
        if (!_watchDepot.Visible) _watchDepot.Show();
    }

    internal void ReserveWatchDepot()
    {
        if (!AttachedToField(_watchDepot) || _watchDepot is not { Visible: true } node) return;
        Transform3D camera = _camera.GlobalTransform;
        Vector3 centre = node.ToGlobal(node.GetAabb().GetCenter());
        float depth = (camera.Origin - centre).Dot(camera.Basis.Z);
        if (depth <= CameraNear || depth >= CameraFar) return;
        Vector3 half = camera.Basis.X * 10f - camera.Basis.Y * 10f;
        Vector2 start = ProjectToView(centre - half);
        _streetWatch.Add(new Rect2(start, ProjectToView(centre + half) - start).Grow(1f));
    }

    internal bool HitsWatchDepot(Vector2 screen)
    {
        if (!Visible || RoomView || _depotLoad == null || !AttachedToField(_watchDepot)
            || _watchDepot is not { Visible: true } node) return false;
        var (pixel, camera, ray) = StreetRay(screen);
        var world = node.GlobalTransform;
        var local = world.AffineInverse();
        Vector3 start = local * camera.Origin, end = local * (camera.Origin + ray * CameraFar);
        if (!node.GetAabb().IntersectsSegment(start, end)) return false;
        using var hit = _depotLoad.Shape.IntersectSegment(start, end);
        if (hit.Count == 0) return false;
        float depth = (camera.Origin - world * hit["position"].AsVector3()).Dot(camera.Basis.Z);
        return depth > CameraNear && !CoversDelivery(camera.Origin, ray, depth)
            && !StreetMeshInFront(camera, ray, pixel, depth);
    }

    private static DeliveryPart MakeWatchLoad(bool grain, int count)
    {
        using var frame = FieldSurface();
        using var goods = FieldSurface();
        Color ink = new("#412237"), wood = new("#945034"), cut = new("#db9353");
        // Split ash runners under the load, dark pegs through the front board.
        for (int side = -1; side <= 1; side += 2)
        {
            RackBox(frame, new(5.4f * side, .43f, 0), new(1.5f, 1.52f, 13), ink);
            RackBox(frame, new(5.4f * side, .56f, 6.55f), new(1.48f, 1.14f, .2f), cut);
        }
        for (int row = -1; row <= 1; row++)
            RackBox(frame, new(0, 1.55f, row * 3.8f), new(15, .9f, 3.55f), row == 0 ? cut : wood);
        if (grain) StackSacks();
        else HangLights();
        frame.GenerateNormals();
        ArrayMesh mesh = FinishFieldSurface(frame, RackMaterial(.23f));
        goods.GenerateNormals();
        goods.SetMaterial(RackMaterial(grain ? .42f : 1.15f));
        goods.Commit(mesh);
        return new(mesh, mesh.GenerateTriangleMesh());

        void StackSacks()
        {
            Color gold = new("#ffbc47"), fold = new("#ffe58c"), tie = new("#38dbe2");
            for (int side = -1; side <= 1; side += 2)
            {
                RackBox(frame, new(5.4f * side, 5, -5.6f), new(1.2f, 9, 1.2f), wood, side * .13f);
                RackBox(frame, new(5.4f * side, 1.5f, 5.72f), new(1, .66f, .34f), ink);
            }
            RackBox(frame, new(0, 6.2f, -5.65f), new(14, 1.2f, 1.4f), cut);
            for (int i = 0; i < count; i++)
            {
                // Seat odd parcels centrally. A high back row keeps the
                // turquoise knots visible over the front pair at street level.
                bool rear = i >= 2;
                int side = (i & 1) == 0 ? -1 : 1;
                float x = (i == count - 1 && side < 0) ? 0 : side * 3.5f;
                var seat = new Vector3(x, 2, count <= 2 ? 0 : rear ? -2.45f : 2.75f);
                float neck = rear || count <= 2 ? 6.8f : 5.2f;
                Vector3 Rim(int j, float y, float radius)
                {
                    float turn = (j + .5f) * Mathf.Pi / 4;
                    return seat + new Vector3(Mathf.Cos(turn) * radius * 3.44f, y, Mathf.Sin(turn) * radius * 2.72f);
                }
                for (int j = 0; j < 8; j++)
                {
                    void Ring(float y, float r, float top, float next, Color c) =>
                        ColoredQuad(goods, Rim(j, y, r), Rim(j + 1, y, r), Rim(j, top, next), Rim(j + 1, top, next), c);
                    Ring(0, .77f, 1.3f, 1f, wood);
                    Ring(1.3f, 1f, neck * .61f, .94f, gold);
                    Ring(neck * .61f, .94f, neck, .26f, (j & 1) == 0 ? fold : gold);
                }
                RackBox(goods, seat + new Vector3(0, neck, 0), new(2.9f, 1.05f, 2.3f), tie);
                RackBox(goods, seat + new Vector3(0, neck + .95f, 0), new(3.1f, 1.1f, 1.8f), fold, side * .24f);
                RackBox(goods, seat + new Vector3(0, neck * .47f, 2.46f), new(1.25f, neck * .85f, .74f), tie, -.68f);
            }
        }

        void HangLights()
        {
            // Caged paper lanterns on a shoulder pole. Stagger their cords
            // so adjacent lights stay distinct in shadow and in still mode.
            for (int side = -1; side <= 1; side += 2)
                RackBox(frame, new(7.2f * side, 8f, 0), new(.86f, 13.4f, 1.2f), wood);
            RackBox(frame, new(0, 14, 0), new(16, 1, 1.25f), cut);
            for (int i = 0; i < count; i++)
            {
                float x = (i - (count - 1) * .5f) * 3.48f;
                float y = (i & 1) == 0 ? 10 : 7;
                RackBox(frame, new(x, (14 + y) * .5f, 0), new(.55f, 14 - y, .55f), ink);
                RackBox(goods, new(x, y, 0), new(2.95f, 4.4f, 3), new("#ffbf4b"));
                RackBox(goods, new(x, y, 0), new(3.05f, 2.4f, 3.1f), new("#fff4be"));
                for (int side = -1; side <= 1; side += 2)
                    RackBox(frame, new(x, y + 2.37f * side, 0), new(3.18f, .63f, 3.35f), ink);
                RackBox(goods, new(x, y - 3.7f, 0), new(1, 2.25f, 1), new("#ee462e"), .18f);
            }
        }
    }
}
