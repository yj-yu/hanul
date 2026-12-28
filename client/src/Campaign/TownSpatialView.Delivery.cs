using System.Runtime.CompilerServices;
using Godot;

namespace Hanul.Client.Campaign;

internal sealed partial class TownSpatialView
{
    private static readonly Vector3 SackSeat = new(-4.6f, 2f, -.75f);
    private static readonly Vector3 SmallSackSeat = new(4.6f, 2f, .8f);
    private sealed record DeliveryPart(ArrayMesh Mesh, TriangleMesh Shape);
    private sealed record DeliveryProp(MeshInstance3D Pallet, MeshInstance3D Sack);
    private static readonly Lazy<DeliveryPart> PalletPart = new(() => BuildDeliveryPart(false));
    private static readonly Lazy<DeliveryPart> SackPart = new(() => BuildDeliveryPart(true));
    private static readonly Lazy<DeliveryPart> GrainSack = new(() => BuildDeliveryPart(true, grain: true));
    private static readonly Lazy<DeliveryPart> GrainPallet = new(() => BuildDeliveryPart(false, grain: true));
    private static readonly Lazy<DeliveryPart> UnboundPallet = new(() => BuildDeliveryPart(false, opened: true));
    private static readonly Lazy<DeliveryPart> FoldedSack = new(() => BuildDeliveryPart(true, opened: true));
    private StandardMaterial3D? _deliveryDye;
    private DeliveryProp? _delivery;
    private MeshInstance3D? _hallSack;
    private bool _sackInHand;
    private MeshInstance3D? _gateSack;
    private bool _gateSackUsed;

    internal readonly record struct DeliveryGrip(Vector2 Feet, bool Left, float Walked, bool Moving, float Scale = 1f);

    // The gate, street and storeroom share the geometry. Each viewport
    // keeps its own dye so a hidden view can't recolour a different crew.
    private MeshInstance3D DeliveryMesh(string name, DeliveryPart part)
    {
        var node = new MeshInstance3D { Name = name };
        SetDeliveryPart(node, part);
        return node;
    }

    private void SetDeliveryPart(MeshInstance3D node, DeliveryPart part)
    {
        if (node.Mesh == part.Mesh) return;
        node.Mesh = part.Mesh;
        node.SetSurfaceOverrideMaterial(1, GrainSack.IsValueCreated && part == GrainSack.Value
            ? WatchCord.Value : (_deliveryDye ??= RackMaterial(.28f)));
    }

    private void DyeDelivery(Color band)
    {
        if (_deliveryDye is { } dye && dye.AlbedoColor != band) dye.AlbedoColor = band;
    }

    private Vector3 CarriedSack(DeliveryGrip grip, Basis camera, out float roll)
    {
        float swing = grip.Moving && !Ui.UiFx.Still && !GameOptions.LowGraphics
            ? Mathf.Sin(grip.Walked * Mathf.Tau / 24f) : 0f;
        float side = grip.Left ? -1f : 1f;
        // The inner edge rests on the sleeve. Keep the tied mouth outside
        // the cheek even on the rear walking frame with a wide straw pack.
        roll = side * (.07f + swing * .05f);
        return SpriteOrigin(grip.Feet) + grip.Scale * (camera.X * (side * 8.5f)
            + camera.Y * (4.2f + .38f * Mathf.Abs(swing)) + camera.Z * 2f);
    }

    internal MeshInstance3D PrepareGateSack()
    {
        if (_gateSack != null) return _gateSack;
        _gateSack = DeliveryMesh("GateLastSack", SackPart.Value);
        _gateSack.Hide();
        _viewport.AddChild(_gateSack);
        return _gateSack;
    }

    internal void ShowGateSack(DeliveryGrip grip, Color band)
    {
        MeshInstance3D sack = PrepareGateSack();
        DyeDelivery(band);
        Basis camera = _camera.GlobalTransform.Basis;
        Vector3 seat = CarriedSack(grip, camera, out float roll);
        var facing = new Basis(Vector3.Up, Mathf.Atan2(camera.Z.X, camera.Z.Z));
        Basis axes = new Basis(camera.Z, roll) * facing.ScaledLocal(Vector3.One * grip.Scale);
        var pose = new Transform3D(axes, seat);
        if (sack.Transform != pose) sack.Transform = pose;
        if (!sack.Visible) sack.Show();
        AddContact(FieldLocal(seat), field: true, scale: .72f * grip.Scale);
        _gateSackUsed = true;
    }

    // The node lives with the actor pool across field rebuilds. Retire it
    // on the first staged frame without the carrier, including sea travel.
    internal void EndGateSack()
    {
        if (!_gateSackUsed && _gateSack is { Visible: true }) _gateSack.Hide();
        _gateSackUsed = false;
    }

    internal void ShowDelivery(Vector2? feet, Color band, Vector2? stand = null, float lift = 0f,
        DeliveryGrip? hand = null, bool opened = false, bool grain = false)
    {
        if (RoomView)
        {
            ShowHallCargo(feet, band, lift, hand, opened, grain);
            return;
        }

        // Present replaces the scenery. Keep the geometry and pick mesh across visits.
        if (_delivery != null && !AttachedToField(_delivery.Pallet)) _delivery = null;
        _sackInHand = false;
        if (feet is not { } at)
        {
            _delivery?.Pallet.Hide();
            return;
        }

        var deck = opened ? UnboundPallet.Value : grain ? GrainPallet.Value : PalletPart.Value;
        var parcel = grain && !opened ? GrainSack.Value : SackPart.Value;
        if (_delivery == null)
        {
            var pallet = DeliveryMesh("MarketDelivery", deck);
            var sack = DeliveryMesh("LastSack", parcel);
            _fortifications.AddChild(pallet);
            pallet.AddChild(sack);
            pallet.AddChild(new MeshInstance3D
            {
                Mesh = _contactMesh,
                Position = Vector3.Up * .12f,
                Scale = new(2.1f, 1, 2.1f),
                CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
            });
            _delivery = new(pallet, sack);
        }
        else
        {
            SetDeliveryPart(_delivery.Pallet, deck);
            SetDeliveryPart(_delivery.Sack, parcel);
        }
        DyeDelivery(band);

        // The free seat faces the worker's last step. Keep this orientation
        // after they walk away and while the player orbits the market.
        var (load, last) = _delivery;
        float yaw = Mathf.DegToRad(_baseCameraYaw);
        if (stand is { } station && Spatial(station - at).Dot(new Basis(Vector3.Up, yaw).X) > 0)
            yaw += Mathf.Pi;
        Basis axes = new(Vector3.Up, yaw);
        var placement = new Transform3D(axes, GroundActorSpatial(at));
        if (load.Transform != placement) load.Transform = placement;
        if (!load.Visible) load.Show();

        // A carrier omitted by a conversation cutaway takes their load with
        // them. Never show a second sack on the pallet while it's in transit.
        if (opened || (lift > 0f && hand == null))
        {
            if (last.Visible) last.Hide();
            return;
        }
        var pose = new Transform3D(Basis.Identity, SackSeat);
        if (lift > 0f && hand is { } grip)
        {
            _sackInHand = true;
            Basis camera = _camera.GlobalTransform.Basis;
            Vector3 held = CarriedSack(grip, camera, out float roll);
            Vector3 seat = placement.AffineInverse() * held;
            if (lift < 1f)
            {
                // At a narrow angle the hand can appear over the other
                // sack. Sweep around its belly before settling on the slats.
                Vector3 from = SackSeat - SmallSackSeat, to = seat - SmallSackSeat;
                Vector2 offset = new Vector2(from.X, from.Z).Slerp(new(to.X, to.Z), lift);
                float rise = to.Y * lift + 1.6f * 4f * lift * (1f - lift);
                seat = SmallSackSeat + new Vector3(offset.X, rise, offset.Y);
            }
            pose = new Transform3D(new Basis(axes.Inverse() * camera.Z, roll * lift), seat);
            AddContact(FieldLocal(placement * seat), scale: .72f * lift);
        }
        if (last.Transform != pose) last.Transform = pose;
        if (!last.Visible) last.Show();
    }

    // Only the large sack crosses the threshold. Its origin is the centre
    // of the flat base, so the destination needs no offset for the slats.
    internal void ShowHallCargo(Vector2? drop, Color band, float lift = 0f, DeliveryGrip? hand = null,
        bool opened = false, bool grain = false)
    {
        if (!RoomView) return;
        _sackInHand = false;
        if (_hallSack != null && !AttachedToField(_hallSack))
        {
            _hallSack = null;
            _hallBlockers = null;
        }
        if (drop is not { } at || (lift > 0f && hand == null))
        {
            if (_hallSack is { Visible: true }) _hallSack.Hide();
            return;
        }
        var cargo = opened && lift <= 0f ? FoldedSack.Value : grain ? GrainSack.Value : SackPart.Value;
        if (_hallSack == null)
        {
            _hallSack = DeliveryMesh("HallLastSack", cargo);
            _fortifications.AddChild(_hallSack);
        }
        else SetDeliveryPart(_hallSack, cargo);
        DyeDelivery(band);

        float scale = TownView.RoomPersonScale / UnitSprites.PersonDisplayScale;
        Vector3 seat = GroundActorSpatial(at);
        var axes = new Basis(Vector3.Up, Mathf.DegToRad(RoomYaw));
        if (lift > 0f && hand is { } grip)
        {
            _sackInHand = true;
            Basis camera = _camera.GlobalTransform.Basis;
            Vector3 held = CarriedSack(grip with { Scale = scale * grip.Scale }, camera, out float roll);
            scale *= Mathf.Lerp(1f, grip.Scale, lift);
            seat = lift >= 1f ? held : seat.Lerp(held, lift) + Vector3.Up * (6.4f * lift * (1f - lift));
            axes = new Basis(camera.Z, roll * lift) * axes;
        }
        var pose = new Transform3D(axes.ScaledLocal(Vector3.One * scale), seat);
        if (_hallSack.Transform != pose) _hallSack.Transform = pose;
        if (!_hallSack.Visible) _hallSack.Show();
        AddContact(FieldLocal(seat), scale: scale * Mathf.Lerp(.96f, .72f, lift));
    }

    // Keep signs, ambient speech and the clickable action panel clear of
    // the handoff. The pallet keeps its place when the worker walks away.
    internal void ReserveDelivery(Vector2? worker)
    {
        if (_delivery is not { } load || !load.Pallet.Visible) return;
        Transform3D camera = _camera.GlobalTransform;
        Reserve(load.Pallet.ToGlobal(Vector3.Up * 6f), 12f, 10f);
        if (worker is { } feet)
        {
            Reserve(SpriteOrigin(feet) + camera.Basis.Y * 9f, 8f, 11f);
            if (load.Sack.Visible) Reserve(load.Sack.ToGlobal(Vector3.Up * 6f), 6f, 8f);
        }

        void Reserve(Vector3 centre, float width, float height)
        {
            float depth = (camera.Origin - centre).Dot(camera.Basis.Z);
            if (depth <= CameraNear || depth >= CameraFar) return;
            Vector3 half = camera.Basis.X * width - camera.Basis.Y * height;
            Vector2 start = ProjectToView(centre - half);
            _streetWatch.Add(new Rect2(start, ProjectToView(centre + half) - start).Grow(1f));
        }
    }

    internal bool HitsDelivery(Vector2 pointer) => PickDelivery(pointer, carriedOnly: false);

    internal bool HitsCarriedSack(Vector2 pointer) => _sackInHand && PickDelivery(pointer, carriedOnly: true);

    private bool PickDelivery(Vector2 pointer, bool carriedOnly)
    {
        MeshInstance3D? pallet = RoomView ? null : _delivery?.Pallet;
        MeshInstance3D? sack = RoomView ? _hallSack : _delivery?.Sack;
        MeshInstance3D? root = pallet ?? sack;
        if (!Visible || root == null || !AttachedToField(root) || !root.Visible) return false;

        // Test the displayed pixel against the nearest triangle. A slat or
        // the smaller sack can itself be in front of the moving load.
        var (pixel, camera, ray) = StreetRay(pointer);
        Vector3 eye = RoomView ? _camera.ProjectRayOrigin(pixel) : camera.Origin;
        float nearest = CameraFar;
        MeshInstance3D? found = null;
        if (pallet != null) Test(pallet, PalletPart, UnboundPallet);
        if (sack is { Visible: true }) Test(sack, SackPart, FoldedSack);
        if (found == null || (carriedOnly && found != sack) || CoversDelivery(eye, ray, nearest)) return false;

        if (!RoomView) return !StreetMeshInFront(camera, ray, pixel, nearest);
        Vector2 screen = pixel / _renderDensity;
        return RoomLaneVisible(screen, nearest + CameraNear) && !HitsFoodStall(screen, nearest + CameraNear)
            && !HallFurnitureInFront(eye, eye + ray * nearest);

        void Test(MeshInstance3D part, Lazy<DeliveryPart> full, Lazy<DeliveryPart> opened)
        {
            Transform3D world = part.GlobalTransform;
            Transform3D local = world.AffineInverse();
            Vector3 start = local * eye;
            Vector3 end = local * (eye + ray * nearest);
            if (!part.GetAabb().IntersectsSegment(start, end)) return;
            // The folded canvas lies almost flush with the floor. Never hit
            // the old raised knot or the space above the loose strap.
            var shape = DisplayedDeliveryPart(part, full, opened).Shape;
            using var hit = shape.IntersectSegment(start, end);
            if (hit.Count == 0) return;
            nearest = (eye - world * hit["position"].AsVector3()).Dot(camera.Basis.Z);
            found = part;
        }
    }

    // Cache the static furniture only after a ray actually reaches the
    // sack. Most pieces are boxes. Test curved or imported models against
    // their triangles only when the ray also crosses their local bounds.
    private List<(Mesh Model, Aabb Bounds, Transform3D Local)>? _hallBlockers;
    private static readonly ConditionalWeakTable<Mesh, TriangleMesh> HallShapes = new();

    private bool HallFurnitureInFront(Vector3 eye, Vector3 end)
    {
        if (_hallBlockers == null)
        {
            _hallBlockers = [];
            foreach (Node child in _fortifications.GetChildren())
            {
                // The projected window light and the printed route are
                // overlays. The veranda has its own depth test.
                if (child is not GeometryInstance3D { Visible: true } solid
                    || solid.CastShadow == GeometryInstance3D.ShadowCastingSetting.Off) continue;
                if (child is MultiMeshInstance3D { Multimesh: { Mesh: { } model } batch } group)
                {
                    Transform3D placement = group.GlobalTransform;
                    Aabb bounds = model.GetAabb();
                    int count = batch.InstanceCount;
                    for (int i = 0; i < count; i++)
                        _hallBlockers.Add((model, bounds, (placement * batch.GetInstanceTransform(i)).AffineInverse()));
                }
                else if (child is MeshInstance3D { Mesh: ArrayMesh mesh } piece && piece != _hallSack
                    && piece != _foodParcel && piece != _foodStall?.Stand && piece != _streetBoard)
                    _hallBlockers.Add((mesh, mesh.GetAabb(), piece.GlobalTransform.AffineInverse()));
            }
        }
        foreach (var (model, bounds, local) in _hallBlockers)
        {
            Vector3 start = local * eye, finish = local * end;
            if (!bounds.IntersectsSegment(start, finish)) continue;
            if (model is BoxMesh) return true;
            var shape = HallShapes.GetValue(model, static mesh => mesh.GenerateTriangleMesh());
            using var hit = shape.IntersectSegment(start, finish);
            if (hit.Count != 0) return true;
        }
        return false;
    }

    private static readonly ConditionalWeakTable<Texture2D, Bitmap> DeliveryMasks = new();

    // Test the displayed frames, including a closer sleeve or the hero.
    // Empty atlas margins must leave the knot and the slats clickable.
    private bool CoversDelivery(Vector3 eye, Vector3 ray, float reach)
    {
        Basis camera = _camera.GlobalTransform.Basis;
        float slope = ray.Dot(camera.Z);
        for (int i = 0; i < _visibleBillboards; ++i)
        {
            var sprite = _billboards[i];
            float distance = (sprite.Feet - eye).Dot(camera.Z) / slope;
            bool hero = !RoomView && _heroSilhouetteUsed && i == _visibleBillboards - 1;
            if (distance <= 0f || (!hero && distance >= reach) || sprite.Sheet is null) continue;
            Vector3 gap = eye + ray * distance - sprite.Feet;
            Vector2 pixel = new Vector2(gap.Dot(camera.X), -gap.Dot(camera.Y)) / sprite.PixelSize
                - sprite.Offset + sprite.Source.Size * .5f;
            if (StreetInk(sprite, pixel)) return true;
        }
        return false;
    }

    // The camera can retain the preceding low-detail frame. Test its exact
    // triangle set, even if another crew took over in the meantime.
    private static DeliveryPart DisplayedDeliveryPart(MeshInstance3D node, Lazy<DeliveryPart> full, Lazy<DeliveryPart> opened)
    {
        if (opened.IsValueCreated && node.Mesh == opened.Value.Mesh) return opened.Value;
        var marked = full == SackPart ? GrainSack : GrainPallet;
        return marked.IsValueCreated && node.Mesh == marked.Value.Mesh ? marked.Value : full.Value;
    }

    private static DeliveryPart BuildDeliveryPart(bool sack, bool opened = false, bool grain = false)
    {
        using var goods = FieldSurface();
        using var silk = FieldSurface();
        Color ink = new("#492631"), cedar = new("#955030"), honey = new("#df9548");
        Color straw = new("#d6a162"), thread = new("#f4d090");

        if (sack && opened) EmptyCanvas();
        else if (sack) Sack(Vector3.Zero, 1f, -1, straw);
        else
        {
            // Two dark runners under three cedar planks, with pegged ends.
            for (int side = -1; side <= 1; side += 2)
            {
                RackBox(goods, new(side * 7, .32f, 0), new(2.6f, 1.34f, 11), ink);
                RackBox(goods, new(side * 9.3f, 1.5f, 5.55f), new(.95f, .85f, .4f), ink);
            }
            for (int row = -1; row <= 1; row++)
                RackBox(goods, new(0, 1.48f, row * 3.8f), new(20.4f, 1.1f, 3.55f), row == 0 ? cedar : honey);
            Sack(SmallSackSeat, .8f, 1, new("#ce8242"));
            if (grain)
            {
                // Leave the small lot in the crew's own colour. A short
                // strip loops over the front slat below the larger sack.
                RackBox(goods, new(-.4f, 2.13f, 4.54f), new(4.8f, .24f, 2.28f), new("#49b6c1"));
                RackBox(goods, new(-.4f, 1.51f, 5.64f), new(4.8f, 1.44f, .36f), new("#28768a"));
                Grains(new(-1.6f, 2.25f, 4.57f));
            }
            if (opened)
            {
                // The smaller lot stays tied. The loose end of the team
                // lashing runs over the empty seat and down the front slat.
                RackBox(silk, new(-5.2f, 2.18f, 0), new(2.56f, .25f, 11.7f), Colors.White);
                RackBox(silk, new(-5.2f, 1.46f, 5.85f), new(2.56f, 1.65f, .34f), Colors.White);
                RackBox(silk, new(-4.25f, 2.43f, -1.6f), new(5.3f, .23f, 1.38f), new("#cacaca"));
                Grains(new(-3.35f, 2.06f, 2.35f));
            }
        }
        goods.GenerateNormals();
        var mesh = FinishFieldSurface(goods, RackMaterial(grain ? .48f : .13f));
        silk.GenerateNormals();
        if (grain && sack) silk.SetMaterial(WatchCord.Value);
        silk.Commit(mesh);
        return new(mesh, mesh.GenerateTriangleMesh());

        void EmptyCanvas()
        {
            // Lay the mouth back on the folded body and let the unfastened
            // coloured tie fall down the front. Keep the scoop on the floor.
            RackBox(goods, new(-1.2f, .42f, -.85f), new(8.4f, .84f, 7.1f), straw.Darkened(.27f));
            RackBox(goods, new(-1.54f, 1.14f, -.84f), new(7.6f, .78f, 6.8f), straw);
            RackBox(goods, new(-1.35f, 1.88f, -1.68f), new(8.3f, .89f, 4.25f), thread);
            RackBox(goods, new(-1.35f, 1.81f, .48f), new(7.4f, .48f, .37f), ink);
            RackBox(goods, new(-1.35f, 2.24f, .52f), new(8.25f, .54f, .69f), straw);
            RackBox(silk, new(-2.65f, 2.52f, -1.47f), new(2.24f, .36f, 4.82f), Colors.White);
            RackBox(silk, new(-2.65f, 1.93f, .97f), new(2.24f, 1.31f, .3f), Colors.White);
            RackBox(silk, new(-2.65f, 1.64f, 1.95f), new(2.24f, .3f, 1.78f), new("#d3d3d3"));
            RackBox(silk, new(-2.65f, .9f, 2.84f), new(2.24f, 1.71f, .36f), Colors.White);
            RackBox(silk, new(-1.61f, .2f, 3.7f), new(4.29f, .38f, 1.7f), new("#d3d3d3"));

            // Hollow wooden measure and its short handle.
            RackBox(goods, new(4.4f, .22f, .36f), new(3.12f, .44f, 3.96f), ink);
            for (int side = -1; side <= 1; side += 2)
            {
                RackBox(goods, new(4.4f + side * 1.36f, .98f, .36f), new(.45f, 1.64f, 4f), honey);
                RackBox(goods, new(4.4f, .94f, .36f + side * 1.75f), new(2.36f, 1.54f, .5f), cedar);
            }
            RackBox(goods, new(4.4f, .79f, -3.08f), new(1.1f, 1f, 3.38f), cedar);
            Grains(new(1.6f, .03f, 3.78f));
        }

        void Grains(Vector3 at)
        {
            Color rice = grain ? new("#fffde6") : new("#fff2bd");
            RackBox(goods, at + new Vector3(0, .22f, 0), new(1.14f, .44f, .7f), rice);
            RackBox(goods, at + new Vector3(1.32f, .22f, -.53f), new(.7f, .44f, 1.22f), thread);
            RackBox(goods, at + new Vector3(2.25f, .23f, .58f), new(1f, .46f, .64f), rice);
        }

        void Sack(Vector3 seat, float height, int side, Color canvas)
        {
            // Bulging octagonal courses gather into a narrow, off-centre neck.
            Vector3 Edge(int i, float y, float radius)
            {
                float angle = (i + .5f) * Mathf.Pi / 4f;
                float lean = side * Mathf.Max(0, y - 6f) * .2f;
                return seat + new Vector3(lean + Mathf.Cos(angle) * 4.9f * radius,
                    y * height, Mathf.Sin(angle) * 4.6f * radius);
            }
            for (int i = 0; i < 8; i++)
            {
                void Course(SurfaceTool surface, float y, float r, float top, float outer, Color tint) =>
                    ColoredQuad(surface, Edge(i, y, r), Edge(i + 1, y, r),
                        Edge(i, top, outer), Edge(i + 1, top, outer), tint);

                Course(goods, 0, .73f, 1.5f, .98f, canvas.Darkened(.34f));
                Course(goods, 1.5f, .98f, 2.6f, 1, canvas);
                Course(goods, 2.6f, 1, 3.1f, 1, ink);
                Course(silk, 3.1f, 1, 5.7f, .96f, i is 0 or 1 ? Colors.White : new("#d3d3d3"));
                Course(goods, 5.7f, .96f, 7.3f, .88f, canvas);
                Course(goods, 7.3f, .88f, 9.6f, .26f, (i & 1) == 0 ? canvas : canvas.Lightened(.26f));
            }

            if (grain && sack)
            {
                // Two raised stitches in the shape of rice on each broad
                // face. Their backs sit inside the belt as the load tilts.
                Color rice = new("#fffde6");
                for (int face = -1; face <= 1; face += 2)
                {
                    RackBox(goods, new(-.74f, 4.68f, face * 4.16f), new(1.74f, .96f, .64f), rice, -.42f);
                    RackBox(goods, new(.91f, 4.18f, face * 4.16f), new(.96f, 1.58f, .64f), rice, -.29f);
                    RackBox(goods, new(face * 4.43f, 4.68f, -.74f), new(.64f, .96f, 1.74f), rice);
                    RackBox(goods, new(face * 4.43f, 4.18f, .91f), new(.64f, 1.58f, .96f), rice);
                }
            }

            // Flared corners above the tie and a short tail against the folds.
            Vector3 neck = seat + new Vector3(side * .72f, 9.6f * height, 0);
            for (int wing = -1; wing <= 1; wing += 2)
                RackBox(goods, neck + new Vector3(wing, 1.36f, 0), new(2, 2.5f, 2.3f),
                    wing == side ? straw : thread, -wing * .48f);
            RackBox(silk, neck, new(3.8f, 1.55f, 3.25f), Colors.White);
            RackBox(silk, neck + new Vector3(side * 1.15f, -.85f, 2.2f), new(1.3f, 2.7f, 1.45f),
                Colors.White, side * .52f);
            RackBox(goods, neck + new Vector3(0, 0, 1.8f), new(1.55f, 1.55f, 1.2f), thread, .72f);
        }
    }
}
