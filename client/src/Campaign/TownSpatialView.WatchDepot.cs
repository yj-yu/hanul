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
        _watchStored = grain && feet.HasValue ? Math.Clamp(units, 0, 4) : 0;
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
        var pose = DepotPose(at);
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

    private float? WatchDepotDepth(Transform3D camera, Vector3 ray, float limit) =>
        _depotLoad != null && AttachedToField(_watchDepot) && _watchDepot is { } node
            && !node.IsQueuedForDeletion() && node.IsVisibleInTree()
            ? WatchLoadDepth(node, _depotLoad, camera.Origin, ray, -camera.Basis.Z, CameraNear, limit)
            : null;

    internal bool HitsWatchDepot(Vector2 screen)
    {
        if (!Visible || RoomView || _depotLoad == null) return false;
        var (pixel, camera, ray) = StreetRay(screen);
        if (WatchDepotDepth(camera, ray, CameraFar) is not { } depth) return false;
        if (_watchCart is { } cart && AttachedToField(cart.Bed) && cart.Bed.Visible
            && CartHit(cart, camera.Origin, ray, -camera.Basis.Z, CameraNear, depth).HasValue) return false;
        return !WatchHandDepth(camera, ray, depth).HasValue && !CoversDelivery(camera.Origin, ray, depth)
            && !DeliveryInFrontOfWatch(camera, ray, depth)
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
        if (grain)
        {
            // Keep the rear brace below the binding. A low front lip and
            // the gaps between the slats show through each vacant seat.
            for (int side = -1; side <= 1; side += 2)
            {
                RackBox(frame, new(6.85f * side, 3.8f, -5.6f), new(1.16f, 5.8f, 1.2f), wood);
                RackBox(frame, new(5.4f * side, 1.5f, 5.72f), new(1, .66f, .34f), ink);
            }
            RackBox(frame, new(0, 4.6f, -5.65f), new(14, 1.2f, 1.4f), cut);
        }
        else HangLights();
        frame.GenerateNormals();
        ArrayMesh mesh = FinishFieldSurface(frame, RackMaterial(.23f));
        if (grain)
        {
            // Batch all the actual carried sacks into two shared surfaces.
            // The cached pick shape is generated from the resulting pile.
            using var cord = FieldSurface();
            var sack = SackPart.Value.Mesh;
            for (int i = 0; i < count; i++)
            {
                var seat = DepotSeat(i);
                goods.AppendFrom(sack, 0, seat);
                cord.AppendFrom(sack, 1, seat);
            }
            goods.SetMaterial(WatchStraw.Value);
            goods.Commit(mesh);
            cord.SetMaterial(WatchCord.Value);
            cord.Commit(mesh);
        }
        else
        {
            goods.GenerateNormals();
            goods.SetMaterial(RackMaterial(1.15f));
            goods.Commit(mesh);
        }
        return new(mesh, mesh.GenerateTriangleMesh());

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
