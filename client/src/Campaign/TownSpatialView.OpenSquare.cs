using Godot;

namespace Hanul.Client.Campaign;

internal sealed partial class TownSpatialView
{
    // Rebase on the last step. Both axes and the height of a post use the
    // actor scale, not the much larger artist's scale of the surrounding lots.
    private const float SquareScale = TownView.RoomPersonScale / UnitSprites.PersonDisplayScale;

    internal static Vector2 ProjectCourt(Vector2 door, float across, float ahead, bool sideDoor)
    {
        // The orthographic room loses the street's foreshortening. Compress
        // the spacing gently with distance in floor units, preserving the
        // scale at the feet and the same layout through every camera turn.
        Vector2 offset = new Vector2(across, ahead) * CourtAxes(sideDoor) * SquareScale;
        offset /= 1f + offset.Length() / (6f * TownView.Height);

        // The centreline meets the foot of the stairs. Sweep the shoulders
        // of the first row past the corner posts without merging two rows.
        float shoulder = Mathf.SmoothStep(0f, LaneHalfWidth, Mathf.Abs(offset.X));
        offset.Y += PavingDepth * shoulder * (1f - Mathf.SmoothStep(0f, 2f * PavingDepth, offset.Y));
        // A round trip through floor Y can put the seam one float back
        // on the last tread, lifting the first footprint by 1.4 units.
        return door + new Vector2(offset.X, (FootOfStairs + .001f + offset.Y) / DepthScale);
    }

    internal void FaceSquare(float angle, TownSpatialView? street)
    {
        // A stall points the same way as its real street model even when
        // looking over the innkeeper's shoulder, or turning the room camera.
        Orient(_streetBoard, -angle);
        float stall = street?._foodStall is { Stand: var stand } && street.AttachedToField(stand)
            ? stand.Rotation.Y : Mathf.DegToRad(street?._baseCameraYaw ?? DefaultTownYaw);
        Orient(_foodStall?.Stand, stall - angle);

        void Orient(MeshInstance3D? node, float yaw)
        {
            if (node == null || !AttachedToField(node) || !node.Visible) return;
            Basis basis = new Basis(Vector3.Up, yaw).ScaledLocal(Vector3.One * SquareScale);
            if (!node.Basis.IsEqualApprox(basis)) node.Basis = basis;
        }
    }

    // Test only the real triangle under this pixel. The roof and the produce
    // have open space between them. A passer-by there remains clickable.
    private ArrayMesh? _courtCanopy, _courtBasket;
    private TriangleMesh? _canopyFaces, _basketFaces;

    private float? MarketDepth(Transform3D camera, Vector3 ray, float limit, Vector2? streetPixel = null)
    {
        if (_foodStall is not { } stall || !AttachedToField(stall.Stand) || !stall.Stand.Visible) return null;
        // Produce and awning share a frame. Most street rays miss both,
        // so reject the joined bounds before any cutaway or triangle work.
        Transform3D world = stall.Stand.GlobalTransform;
        Transform3D local = world.AffineInverse();
        Vector3 origin = local * camera.Origin, direction = local.Basis * ray;
        if (!stall.Bounds.IntersectsSegment(origin + direction * CameraNear, origin + direction * limit)) return null;
        float start = streetPixel is { } pixel ? MarketOpening(camera, ray, pixel) : CameraNear;
        if (limit <= start) return null;
        float best = limit;
        Test(stall.Stand, ref _courtCanopy, ref _canopyFaces);
        Test(stall.Stock, ref _courtBasket, ref _basketFaces);
        return best < limit ? best : null;

        void Test(MeshInstance3D node, ref ArrayMesh? prior, ref TriangleMesh? faces)
        {
            if (node.Mesh is not ArrayMesh mesh || !node.Visible) return;
            Vector3 a = origin + direction * start, b = origin + direction * best;
            if (!mesh.GetAabb().IntersectsSegment(a, b)) return;
            if (prior != mesh)
            {
                faces?.Dispose();
                faces = mesh.GenerateTriangleMesh();
                prior = mesh;
            }
            if (faces == null) return;
            using var hit = faces.IntersectSegment(a, b);
            if (hit.Count == 0) return;
            float depth = (camera.Origin - world * hit["position"].AsVector3()).Dot(camera.Basis.Z);
            if (depth > CameraNear && depth < best) best = depth;
        }
    }

    // Depth here includes the orthographic camera's near plane. In contrast
    // to the perspective street every pixel starts on a different eye line.
    private bool HitsCourt(Vector2 screen, float reach, bool board)
    {
        var (pixel, camera, ray) = StreetRay(screen);
        Vector3 eye = _camera.ProjectRayOrigin(pixel);
        camera.Origin = eye - ray * CameraNear;
        float limit = Mathf.Min(reach, CameraFar);
        if (limit <= CameraNear) return false;
        float? hit = board ? StreetBoardDepth(camera, ray, limit) : MarketDepth(camera, ray, limit);
        if (hit is not { } depth) return false;
        // A depth-limited query just tests occlusion. No picking recursion.
        if (float.IsFinite(reach)) return true;
        if (board ? MarketDepth(camera, ray, depth).HasValue : StreetBoardInFront(camera, ray, depth)) return false;
        Vector3 end = camera.Origin + ray * (depth - .025f);
        return !CoversDelivery(camera.Origin, ray, depth) && !RoomWallInFront(camera.Origin, end)
            && !HallFurnitureInFront(camera.Origin, end) && !RoomStreetInFront(eye, end);
    }

    private bool BehindBoard(Vector2 screen, float depth) =>
        AttachedToField(_streetBoard) && _streetBoard!.Visible && HitsCourt(screen, depth, board: true);
}
