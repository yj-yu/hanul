using Godot;
using Hanul.Sim.Content;

namespace Hanul.Client.Campaign;

internal sealed partial class TownSpatialView
{
    private MultiMeshInstance3D? _roomStreet;
    private int _roomStreetCount;
    private TriangleMesh? _roomFaces;
    private List<(Node3D Root, List<Aabb> Pieces)>? _roomWalls;
    private readonly record struct RoomFace(int Owner, Vector2 Pixel, Vector3 Eye, Vector3 Ray, float Depth);
    private const int RidgePoints = 5;
    private struct RidgeSample
    {
        public Vector3? Local;
        public int View;
        public Vector2 Screen;
        public RoomFace? Face;
    }
    private RidgeSample[]? _ridgeSamples;
    private int _ridgeView, _ridgeDensity, _visibleRoofs;
    private Transform3D _ridgeCamera;
    private float _ridgeSize, _ridgeTop;

    private void ResetRoomPicking()
    {
        _roomStreet = null;
        _roomStreetCount = 0;
        _roomFaces?.Dispose();
        _roomFaces = null;
        _roomWalls = null;
        _hallBlockers = null;
        _ridgeSamples = null;
        _ridgeView = 0;
    }

    private static bool RoomHouse(StreetLot lot) => lot.Id >= 0 &&
        lot.Shape is not (StructureShape.Garden or StructureShape.Field or StructureShape.Pond or StructureShape.Tree);

    private bool RoomStreetVisible() => RoomView && Visible && AttachedToField(_roomStreet)
        && _roomStreet!.IsVisibleInTree() && _roomStreet.Layers != 0;

    // The orthographic room camera keeps its vertical size. Cull the
    // lots in camera space before requesting any triangle data.
    private void CheckRoomRoofs()
    {
        Transform3D camera = _camera.GlobalTransform;
        float height = _camera.Size;
        if (_ridgeView != 0 && camera == _ridgeCamera && height == _ridgeSize && _ridgeDensity == _renderDensity)
            return;
        if (_ridgeView == 0) _ridgeTop = _roomStreet!.Multimesh.Mesh.GetAabb().End.Y + 1f;
        ++_ridgeView;
        _ridgeCamera = camera;
        _ridgeSize = height;
        _ridgeDensity = _renderDensity;
        _visibleRoofs = 0;
        Vector2 size = (Vector2)RenderSize * (height / RenderSize.Y);
        Aabb view = new(-size.X * .5f, -size.Y * .5f, -CameraFar, size.X, size.Y, CameraFar - CameraNear);
        Transform3D toView = camera.AffineInverse() * _roomStreet!.GlobalTransform;
        for (int i = 0; i < _roomStreetCount; ++i)
        {
            StreetLot lot = _roomLots[i];
            if (RoomHouse(lot) && view.Intersects(toView * RoomLotBounds(lot))) _visibleRoofs |= 1 << i;
        }
    }

    private Aabb RoomLotBounds(StreetLot lot)
    {
        Rect2 ground = lot.Ground.Grow(.02f);
        return new Aabb(ground.Position.X / BlockScale, 0f, ground.Position.Y / BlockScale,
            ground.Size.X / BlockScale, _ridgeTop, ground.Size.Y / BlockScale);
    }

    // The large street batch surrounds an empty centre. Skip triangle
    // creation on most lane clicks by testing the lots individually first.
    private bool RoomLotOnRay(Vector3 start, Vector3 end, int candidates)
    {
        for (int i = 0; i < _roomStreetCount; ++i)
            if ((candidates & (1 << i)) != 0 && RoomLotBounds(_roomLots[i]).IntersectsSegment(start, end))
                return true;
        return false;
    }

    // Walkers and the food stall can move while the camera stands still.
    private bool RoomFaceVisible(RoomFace face) => !CoversDelivery(face.Eye, face.Ray, face.Depth)
        && !BehindBoard(face.Pixel / _renderDensity, face.Depth + CameraNear)
        && !HitsFoodStall(face.Pixel / _renderDensity, face.Depth + CameraNear);

    internal int? RoomLotAt(Vector2 screen)
    {
        if (!RoomStreetVisible()) return null;
        CheckRoomRoofs();
        return RoomFaceAt(screen) is { } face && RoomFaceVisible(face) ? face.Owner : null;
    }

    // Query the batch alone. A garden can obscure a walker even though
    // it has no door, and checking a foreground lot must not pick the
    // walker or stall again via RoomFaceVisible.
    private Vector3? RoomStreetPoint(Vector3 start, Vector3 end)
    {
        _roomFaces ??= _roomStreet!.Multimesh.Mesh.GenerateTriangleMesh();
        using var hit = _roomFaces.IntersectSegment(start, end);
        return hit.Count == 0 ? null : hit["position"].AsVector3();
    }

    // Called only after a real pointer candidate. Transform both endpoints
    // so the non-uniform height scale leaves the depth cutoff intact.
    private bool RoomStreetInFront(Vector3 eye, Vector3 target)
    {
        if (!RoomStreetVisible()) return false;
        if (_ridgeView == 0) CheckRoomRoofs();
        Transform3D local = _roomStreet!.GlobalTransform.AffineInverse();
        Vector3 start = local * eye, end = local * target;
        return RoomLotOnRay(start, end, ~0) && RoomStreetPoint(start, end).HasValue;
    }

    // The street is one identity instance. The inverse of the node's scale
    // converts the ray to mesh coordinates without changing its depth units.
    private RoomFace? RoomFaceAt(Vector2 screen)
    {
        if (_visibleRoofs == 0 || !new Rect2(Vector2.Zero, RenderSize).HasPoint(screen)) return null;
        var (pixel, _, ray) = StreetRay(screen);
        Vector3 eye = _camera.ProjectRayOrigin(pixel);
        float reach = _camera.Far - _camera.Near;
        if (ray.Y < 0f)
        {
            reach = Mathf.Min(reach, (CourtLevel - eye.Y) / ray.Y);
            float floor = -eye.Y / ray.Y;
            if (floor > 0f && _roomBounds.HasPoint(FieldLocal(eye + ray * floor))) reach = floor;
        }
        if (reach <= 0f) return null;
        Transform3D local = _roomStreet!.GlobalTransform.AffineInverse();
        Vector3 start = local * eye, step = local.Basis * ray;
        Vector3 end = start + step * reach;
        if (!RoomLotOnRay(start, end, _visibleRoofs)) return null;

        // Check the nearest surface of the whole batch, including trees,
        // rather than casting through the neighbours one building at a time.
        if (RoomStreetPoint(start, end) is not { } point) return null;
        Vector2 ground = new Vector2(point.X, point.Z) * BlockScale;
        for (int i = 0; i < _roomStreetCount; ++i)
        {
            var lot = _roomLots[i];
            if (!lot.Ground.Grow(.02f).HasPoint(ground)) continue;
            if (!RoomHouse(lot)) return null;
            float depth = (point - start).Dot(step) / step.LengthSquared();
            Vector3 target = eye + ray * depth;
            if (RoomWallInFront(eye, target) || HallFurnitureInFront(eye, target)) return null;
            return new RoomFace(lot.Id, pixel, eye, ray, depth);
        }
        return null;
    }

    // The normal walk test stops at the last tread and does not include
    // both side fences. Read the actual closed boxes once, leaving the
    // scaling cutaway walls in their parent's local space as the camera turns.
    private bool RoomWallInFront(Vector3 eye, Vector3 target, Node3D? only = null)
    {
        if (_roomWalls == null)
        {
            _roomWalls = [];
            for (int i = 0; i < _staticRoomChildren; i++)
            {
                if (_fortifications.GetChild(i) is not Node3D root || root is Light3D) continue;
                // HallFurnitureInFront already handles the floor supports and
                // freestanding furniture. The veranda does not cast shadows.
                if (root is GeometryInstance3D solid &&
                    (solid.CastShadow != GeometryInstance3D.ShadowCastingSetting.Off ||
                        solid is not MultiMeshInstance3D { Multimesh.Mesh: BoxMesh })) continue;
                var boxes = new List<Aabb>();
                Add(root, Transform3D.Identity);
                foreach (Node child in root.GetChildren())
                    if (child is MultiMeshInstance3D batch) Add(batch, batch.Transform);
                if (boxes.Count != 0) _roomWalls.Add((root, boxes));

                void Add(Node3D node, Transform3D pose)
                {
                    if (node is not MultiMeshInstance3D { Multimesh: { Mesh: BoxMesh mesh } parts }) return;
                    Aabb bounds = mesh.GetAabb();
                    int count = parts.InstanceCount;
                    for (int j = 0; j < count; ++j)
                        boxes.Add(pose * parts.GetInstanceTransform(j) * bounds);
                }
            }
        }
        foreach (var (root, boxes) in _roomWalls)
        {
            if (!root.Visible || only != null && root != only) continue;
            Transform3D local = root.GlobalTransform.AffineInverse();
            Vector3 a = local * eye, b = local * target;
            foreach (var box in boxes)
                if (box.IntersectsSegment(a, b)) return true;
        }
        return false;
    }

    // Use the actual upper surface for domes, flat roofs and second
    // storeys as well as pitched roofs. Local samples last for the room,
    // projected rays and static occlusion only for a single camera pose.
    internal bool TryRoomRoof(int lotId, out Vector2 screen)
    {
        screen = default;
        if (!RoomStreetVisible()) return false;
        CheckRoomRoofs();
        for (int i = 0; i < _roomStreetCount; ++i)
        {
            StreetLot lot = _roomLots[i];
            if (lot.Id != lotId || (_visibleRoofs & (1 << i)) == 0) continue;
            _ridgeSamples ??= new RidgeSample[_roomStreetCount * RidgePoints];
            for (int sample = 0; sample < RidgePoints; ++sample)
            {
                ref var probe = ref _ridgeSamples[i * RidgePoints + sample];
                if (probe.View != _ridgeView)
                {
                    probe.View = _ridgeView;
                    probe.Face = null;
                    if (probe.Local is not { } point)
                    {
                        Vector2 ridge = new(lot.Facing.Y, -lot.Facing.X);
                        float weight = sample == 0 ? 0f : sample % 2 == 1 ? .32f : -.32f;
                        Vector2 p = (lot.Ground.GetCenter() + lot.Ground.Size *
                            (sample < 3 ? ridge : lot.Facing) * weight) / BlockScale;
                        if (RoomStreetPoint(new Vector3(p.X, _ridgeTop, p.Y),
                            new Vector3(p.X, 0f, p.Y)) is not { } top) continue;
                        probe.Local = point = top;
                    }
                    probe.Screen = ProjectToView(_roomStreet!.ToGlobal(point));
                    probe.Face = RoomFaceAt(probe.Screen);
                }
                if (probe.Face is not { } face || face.Owner != lotId || !RoomFaceVisible(face)) continue;
                screen = probe.Screen;
                return true;
            }
            break;
        }
        return false;
    }
}
