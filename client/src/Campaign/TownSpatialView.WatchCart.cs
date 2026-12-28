using Godot;

namespace Hanul.Client.Campaign;

internal sealed partial class TownSpatialView
{
    private const float WatchWheelRadius = 5.5f;
    private const float WatchRimRadius = 4.92f;
    private const float WatchWheelOffset = 8.5f;
    private const float WatchShaftStart = 7f;
    private const float WatchShaftLength = 11f;
    private const float WatchTieGlow = .47f;
    private static readonly Lazy<DeliveryPart> WatchBed = new(() => PickableCartPart(BuildWatchBed(false)));
    private static readonly Lazy<DeliveryPart> WatchAxle = new(() => PickableCartPart(BuildWatchAxle()));
    private static readonly Lazy<DeliveryPart> WatchShafts = new(() => PickableCartPart(BuildWatchShafts()));

    private sealed record WatchCart(MeshInstance3D Bed, MeshInstance3D Axle, MeshInstance3D Shafts,
        MeshInstance3D[] Parcels, StandardMaterial3D Tie)
    {
        internal DeliveryPart AxlePart = WatchAxle.Value;

        internal void SetLoad(int sacks)
        {
            for (int i = 0; i < Parcels.Length; i++)
                if (Parcels[i].Visible != (i < sacks)) Parcels[i].Visible = i < sacks;
        }
    }

    private WatchCart? _watchCart;

    internal static float WatchWheelTravel(Vector2 movement) => Spatial(movement).Length();

    internal void ShowWatchCart(Vector2? feet, Vector2 heading, int sacks, float distance) =>
        ShowCart(ref _watchCart, feet, heading, sacks, distance, field: false);

    private void ShowCart(ref WatchCart? slot, Vector2? feet, Vector2 heading, int sacks, float distance,
        bool field, ForkRim? rim = null)
    {
        if (slot is { } old && (!AttachedToField(old.Bed) || old.Bed.IsQueuedForDeletion())) slot = null;
        if (RoomView || feet is not { } at)
        {
            if (slot is { Bed.Visible: true } parked) parked.Bed.Hide();
            return;
        }

        var cart = slot ??= CreateWatchCart(field);
        if (heading.IsZeroApprox()) heading = Vector2.Right;
        var axes = new Basis(Vector3.Up, TravelYaw(heading));
        var pose = field ? FieldCartPose(at, axes, rim) : new Transform3D(axes, GroundActorSpatial(at));
        if (cart.Bed.Transform != pose) cart.Bed.Transform = pose;

        // A step along Z is deeper than a step along X. Reach the
        // puller's hands without stretching the wheels or the load on turns.
        var step = heading * (WatchShaftStart + WatchShaftLength);
        var grip = field ? pose.AffineInverse() * CartGround(at + step, rim, 9.5f)
            : new Vector3(WatchWheelTravel(step), 9.5f, 0);
        var span = (grip - new Vector3(WatchShaftStart, 9.5f, 0)) / WatchShaftLength;
        var shafts = new Basis(span, Vector3.Up, Vector3.Back);
        if (cart.Shafts.Basis != shafts) cart.Shafts.Basis = shafts;
        var roll = new Basis(Vector3.Back, Ui.UiFx.Still ? 0f : -distance / WatchWheelRadius);
        if (cart.Axle.Basis != roll) cart.Axle.Basis = roll;
        cart.SetLoad(sacks);
        if (!cart.Bed.Visible) cart.Bed.Show();
    }

    private WatchCart CreateWatchCart(bool field)
    {
        var bed = new MeshInstance3D { Name = field ? "FieldCart" : "WatchCart", Mesh = WatchBed.Value.Mesh };
        _fortifications.AddChild(bed);
        bed.AddChild(new MeshInstance3D
        {
            Mesh = _contactMesh, Position = Vector3.Up * (field ? .42f : .12f), Scale = new(2.04f, 1, 3.36f),
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
        });
        return FitCart(bed, field);
    }

    private static WatchCart FitCart(MeshInstance3D bed, bool field)
    {
        var axle = new MeshInstance3D { Mesh = WatchAxle.Value.Mesh, Position = Vector3.Up * WatchWheelRadius };
        var shafts = new MeshInstance3D { Mesh = WatchShafts.Value.Mesh, Position = Vector3.Right * WatchShaftStart };
        bed.AddChild(axle);
        bed.AddChild(shafts);

        // Use the carrier's actual parcel and pick shape. Its lashing stays
        // turquoise even when a different crew repaints the market pallet.
        if (!field) bed.MaterialOverride = axle.MaterialOverride = shafts.MaterialOverride = WatchOak.Value;
        var canvas = field ? RackMaterial(.36f) : WatchStraw.Value;
        var tie = field ? RackMaterial(WatchTieGlow) : WatchCord.Value;
        if (field) tie.AlbedoColor = new("#58d7d4");
        // The first porter takes a sack before entering town. On the road
        // split the rear bay in two so every knot keeps its own seat.
        var rear = field ? Parcel(new(-4.12f, 7.5f, 2.84f), new(.86f, .95f, .62f), .06f)
            : Parcel(new(-4.12f, 7.5f, .6f), new(.92f, .95f, .92f), .19f);
        var left = Parcel(new(4.27f, 7.5f, -2.84f), new(.82f, .86f, .62f), Mathf.Pi);
        var right = Parcel(new(3.67f, 7.5f, 2.84f), new(.78f, .75f, .62f), .08f);
        MeshInstance3D[] load = field
            ? [rear, left, right, Parcel(new(-4.1f, 7.5f, -2.84f), new(.82f, .8f, .62f), Mathf.Pi - .1f)]
            : [rear, left, right];
        return new(bed, axle, shafts, load, tie);

        MeshInstance3D Parcel(Vector3 seat, Vector3 scale, float yaw)
        {
            var parcel = new MeshInstance3D
            {
                Mesh = SackPart.Value.Mesh, Position = seat, Rotation = Vector3.Up * yaw, Scale = scale,
            };
            parcel.SetSurfaceOverrideMaterial(0, canvas);
            parcel.SetSurfaceOverrideMaterial(1, tie);
            bed.AddChild(parcel);
            return parcel;
        }
    }

    internal void ReserveWatchCart()
    {
        ReserveCart(_watchCart);
        ReserveCart(_gateCart);
    }

    private void ReserveCart(WatchCart? cart)
    {
        if (RoomView || cart == null || !AttachedToField(cart.Bed) || !cart.Bed.Visible) return;
        var world = cart.Bed.GlobalTransform;
        var camera = _camera.GlobalTransform;
        float depth = (camera.Origin - world.Origin).Dot(camera.Basis.Z);
        if (depth <= CameraNear || depth >= CameraFar) return;
        var box = new Aabb(-10, 0, -10, 20, cart.Parcels[0].Visible ? 20 : 12, 20);
        var bounds = new Rect2(ProjectToView(world * box.Position), Vector2.Zero);
        for (int i = 1; i < 8; i++)
            bounds = bounds.Expand(ProjectToView(world * box.GetEndpoint(i)));
        var grips = cart.Shafts.GlobalTransform;
        for (int side = -1; side <= 1; side += 2)
            bounds = bounds.Expand(ProjectToView(grips * new Vector3(WatchShaftLength, 9.5f, side * 5.5f)));
        _streetWatch.Add(bounds.Grow(1f));
    }

    internal bool HitsWatchCart(Vector2 screen, bool includeHand = true) =>
        HitsCart(_watchCart, screen, field: false, includeHand: includeHand);

    private bool HitsCart(WatchCart? cart, Vector2 screen, bool field, bool includeHand = false, bool cachedOnly = false)
    {
        if (!Visible || RoomView || cart == null || !AttachedToField(cart.Bed)
            || cart.Bed.IsQueuedForDeletion() || !cart.Bed.Visible)
            return false;
        var (pixel, camera, ray) = StreetRay(screen);
        bool atGate = ReferenceEquals(cart, _gateCart);
        float? hit = null;
        if (!atGate || _gateCartBounds.IntersectsSegment(camera.Origin + ray * CameraNear,
            camera.Origin + ray * CameraFar))
            hit = CartHit(cart, camera.Origin, ray, -camera.Basis.Z, CameraNear, CameraFar);
        if (field) return hit is { } road && !FieldCartObscured(camera, ray, pixel, road, cachedOnly: cachedOnly);
        if (atGate)
        {
            // The parked banner and its guard invite the same walk as in
            // the prologue. Test only visible ink, including gaps in the silk.
            var (slot, depth) = PointerInk(camera.Origin, ray, camera.Basis, _gateEscortStart,
                Math.Min(_gateEscortEnd, _visibleBillboards));
            if (slot >= 0 && depth > CameraNear && depth <= (hit ?? CameraFar))
                hit = depth - .01f; // don't let the guard's own sleeve occlude the selection
        }
        if (includeHand) hit = WatchHandDepth(camera, ray, hit ?? CameraFar) ?? hit;
        if (hit is not { } nearest) return false;
        if (atGate && (WatchHandDepth(camera, ray, nearest).HasValue
            || _builtStreet?.Approach is { } gate && GateStandInFront(gate, camera.Origin, camera.Origin + ray * nearest)))
            return false;
        var other = atGate ? _watchCart : _gateCart;
        if (other != null && AttachedToField(other.Bed) && other.Bed.Visible
            && CartHit(other, camera.Origin, ray, -camera.Basis.Z, CameraNear, nearest).HasValue) return false;
        return !CoversDelivery(camera.Origin, ray, nearest)
            && !WatchDepotDepth(camera, ray, nearest).HasValue
            && !DeliveryInFrontOfWatch(camera, ray, nearest)
            && !StreetMeshInFront(camera, ray, pixel, nearest);
    }

    // The carry arc crosses the cart's rim and then the stack. Use the
    // displayed parcel's transform, including its tilt and changing scale.
    private float? WatchHandDepth(Transform3D camera, Vector3 ray, float limit) =>
        AttachedToField(_watchParcel) && _watchParcel is { } hand
            && !hand.IsQueuedForDeletion() && hand.IsVisibleInTree()
            ? WatchLoadDepth(hand, SackPart.Value, camera.Origin, ray, -camera.Basis.Z, CameraNear, limit)
            : null;

    private bool DeliveryInFrontOfWatch(Transform3D camera, Vector3 ray, float limit)
    {
        if (_delivery is not { } load || !AttachedToField(load.Pallet) || !load.Pallet.Visible) return false;
        return Covers(load.Pallet, PalletPart, UnboundPallet)
            || load.Sack.Visible && Covers(load.Sack, SackPart, FoldedSack);

        bool Covers(MeshInstance3D piece, Lazy<DeliveryPart> full, Lazy<DeliveryPart> opened)
        {
            var part = opened.IsValueCreated && piece.Mesh == opened.Value.Mesh ? opened.Value : full.Value;
            return WatchLoadDepth(piece, part, camera.Origin, ray, -camera.Basis.Z, CameraNear, limit).HasValue;
        }
    }

    // Street rays advance by camera depth, battle rays by world distance.
    // Project back onto the matching axis after each local triangle test.
    private static float? CartHit(WatchCart cart, Vector3 origin, Vector3 ray, Vector3 axis, float near, float far)
    {
        float nearest = far;
        Test(cart.Bed, WatchBed.Value);
        Test(cart.Axle, cart.AxlePart);
        Test(cart.Shafts, WatchShafts.Value);
        foreach (var parcel in cart.Parcels) Test(parcel, SackPart.Value);
        return nearest < far ? nearest : null;

        void Test(MeshInstance3D piece, DeliveryPart part)
        {
            if (!piece.Visible) return;
            nearest = WatchLoadDepth(piece, part, origin, ray, axis, near, nearest) ?? nearest;
        }
    }

    private static float? WatchLoadDepth(MeshInstance3D piece, DeliveryPart part, Vector3 origin,
        Vector3 ray, Vector3 axis, float near, float limit)
    {
        var world = piece.GlobalTransform;
        var local = world.AffineInverse();
        Vector3 start = local * (origin + ray * near);
        Vector3 end = local * (origin + ray * limit);
        if (!piece.GetAabb().IntersectsSegment(start, end)) return null;
        using var hit = part.Shape.IntersectSegment(start, end);
        if (hit.Count == 0) return null;
        float depth = (world * hit["position"].AsVector3() - origin).Dot(axis);
        return depth >= near && depth < limit ? depth : null;
    }

    private static DeliveryPart PickableCartPart(ArrayMesh mesh) => new(mesh, mesh.GenerateTriangleMesh());

    private static ArrayMesh FinishWatchCartPart(SurfaceTool surface)
    {
        surface.GenerateNormals();
        return FinishFieldSurface(surface, RackMaterial(.31f));
    }

    private static ArrayMesh BuildWatchBed(bool threatened)
    {
        using var bed = FieldSurface();
        Color ink = new("#362038"), cedar = new("#994e34"), cut = new("#df924b");
        Color plank = new(threatened ? "#982832" : "#163f69");
        Color tie = new(threatened ? "#ff912d" : "#58d7d4"), pin = new("#ffd876");
        Color rim = threatened ? new("#ff612c") : cut;
        for (int i = -2; i <= 2; i++)
            RackBox(bed, new(i * 3.8f, 7, 0), new(3.62f, 1, 13.8f), (i & 1) == 0 ? cut : cedar);

        for (int side = -1; side <= 1; side += 2)
        {
            RackBox(bed, new(0, 6, side * 5f), new(19.6f, 1.32f, 1.44f), ink);
            RackBox(bed, new(0, 8.62f, side * 6.35f), new(18.8f, 2.32f, 1.2f), plank);
            RackBox(bed, new(0, 10.2f, side * 6.35f), new(19.4f, .96f, 1.55f), rim);
            RackBox(bed, new(side * 9f, 8.55f, 0), new(1, 2.12f, 12.2f), cedar);
            RackBox(bed, new(side * 9f, 9.87f, 0), new(1.26f, .72f, 12.2f), rim);
            for (int end = -1; end <= 1; end += 2)
            {
                var corner = new Vector3(end * 8.64f, 8.58f, side * 6.46f);
                RackBox(bed, corner, new(1.68f, 5.56f, 1.65f), ink);
                RackBox(bed, corner + Vector3.Up * .9f, new(1.78f, 2.46f, 1.88f), tie);
                RackBox(bed, corner + Vector3.Up * 2.34f, new(1.82f, .87f, 1.92f), pin);
            }
        }
        return FinishWatchCartPart(bed);
    }

    private static ArrayMesh BuildWatchShafts()
    {
        using var shafts = FieldSurface();
        for (int side = -1; side <= 1; side += 2)
        {
            float z = side * 5f;
            RackBox(shafts, new(5.5f, 7.72f, z), new(12, 1.19f, 1.28f), new("#ce7a40"), .31f);
            RackBox(shafts, new(10.48f, 9.32f, z), new(3.15f, 1.42f, 1.52f), new("#166484"), .31f);
            RackBox(shafts, new(9.26f, 8.93f, z), new(.75f, 1.5f, 1.62f), new("#ffd876"), .31f);
        }
        return FinishWatchCartPart(shafts);
    }

    private static ArrayMesh BuildWatchAxle(bool broken = false)
    {
        using var axle = FieldSurface();
        Color iron = new("#231d32"), oak = new("#ae5936"), spoke = new("#edaa5b"), pin = new("#ffda75");
        RackBox(axle, Vector3.Zero, new(1.52f, 1.52f, 18.4f), oak);
        for (int side = -1; side <= 1; side += 2)
        {
            var hub = Vector3.Back * (side * WatchWheelOffset);
            // The outside wheel takes the weight. The raised wheel loses
            // its forward arc and the two spokes which supported it.
            bool split = broken && side < 0;
            for (int i = 0; i < 3; i++)
            {
                float angle = i * Mathf.Pi / 3f;
                float cut = split && i != 0 ? 1.43f : 0;
                var offset = new Vector3(Mathf.Cos(angle), Mathf.Sin(angle), 0) * cut;
                RackBox(axle, hub - offset, new(8.2f - 2 * cut, .91f, 1.23f), spoke, angle);
            }
            RackBox(axle, hub, new(2.64f, 2.64f, 2.46f), oak);
            RackBox(axle, hub + Vector3.Back * (side * 1.32f), new(1.6f, 1.6f, .44f), pin, .78f);

            // Closed, bevelled felloes keep a dark tread edge and open
            // spokes at both the low street angle and the overhead zoom.
            const int segments = 16;
            for (int i = 0; i < segments; i++)
            {
                Vector3 Rim(int step, float radius, float z)
                {
                    float angle = step * Mathf.Tau / segments;
                    return hub + new Vector3(Mathf.Cos(angle) * radius, Mathf.Sin(angle) * radius, z);
                }
                void Strip(float r, float z, float next, float depth, Color tint) =>
                    ColoredQuad(axle, Rim(i, r, z), Rim(i + 1, r, z), Rim(i, next, depth), Rim(i + 1, next, depth), tint);

                if (split)
                {
                    if (i is >= 2 and < 6) continue;
                    if (i is 1 or 6)
                    {
                        int edge = i == 1 ? 2 : 6;
                        ColoredQuad(axle, Rim(edge, 3.73f, -1), Rim(edge, 3.73f, 1),
                            Rim(edge, WatchRimRadius, -1), Rim(edge, WatchRimRadius, 1), pin);
                    }
                }
                Strip(WatchWheelRadius, .8f, WatchWheelRadius, -.8f, iron);
                Strip(WatchWheelRadius, -.8f, WatchRimRadius, -1, iron);
                Strip(WatchRimRadius, -1, 3.73f, -1, oak);
                Strip(3.73f, -1, 3.73f, 1, iron);
                Strip(3.73f, 1, WatchRimRadius, 1, oak);
                Strip(WatchRimRadius, 1, WatchWheelRadius, .8f, iron);
            }
        }
        return FinishWatchCartPart(axle);
    }
}
