using System.Runtime.InteropServices;
using Godot;

namespace Hanul.Client.Campaign;

public partial class TownView
{
    // Rebuilt only when the street is staged. In Light mode the simulation
    // can move a walker before the viewport shows their next step.
    private readonly Dictionary<int, Npc> _streetNpcSlots = new();

    private bool StreetCaptionAt(Vector2 screen) => SignedDoorAt(screen) != null
        || TownActionBounds()?.HasPoint(screen) == true || (_callBounds.HasPoint(screen) && CanHearCall);
}

internal sealed partial class TownSpatialView
{
    // Sample the centre of the displayed pixel. A step of one along this
    // ray advances one unit of camera depth, even at the edge of the view.
    private (Vector2 Pixel, Transform3D Camera, Vector3 Ray) StreetRay(Vector2 screen)
    {
        Vector2 pixel = (screen * _renderDensity).Floor() + Vector2.One * .5f;
        Transform3D camera = _camera.GlobalTransform;
        Vector3 ray = _camera.ProjectRayNormal(pixel);
        return (pixel, camera, ray / -ray.Dot(camera.Basis.Z));
    }

    internal bool BasketObscured(Vector2 screen, float depth)
    {
        if (depth <= CameraNear || depth >= CameraFar) return true;
        var (pixel, camera, ray) = StreetRay(screen);
        // Leave the owner's sleeve at the same depth as the handle.
        return CoversDelivery(camera.Origin, ray, depth - .01f) || StreetMeshInFront(camera, ray, pixel, depth);
    }

    internal int StreetSpriteAt(Vector2 screen, bool direct)
    {
        // A closer flag, sleeve or sign wins only on its opaque ink.
        var (pixel, camera, ray) = StreetRay(screen);
        int hit = -1, nearby = -1;
        float nearest = CameraFar, best = float.PositiveInfinity;
        Vector2 centre = default;
        float nearbyDepth = 0;
        for (int i = 0; i < _visibleBillboards; i++)
        {
            BillboardSlot sprite = _billboards[i];
            float depth = (camera.Origin - sprite.Feet).Dot(camera.Basis.Z);
            // The street hero's occlusion pass restores their costume over
            // other actors. The traveller is the last staged billboard.
            bool hero = _heroSilhouetteUsed && i == _visibleBillboards - 1;
            if (depth <= CameraNear || depth >= CameraFar || (!hero && depth - sprite.Attachment.Bias > nearest)) continue;
            Vector3 gap = camera.Origin + ray * depth - sprite.Feet;
            Vector2 offset = new Vector2(gap.Dot(camera.Basis.X), -gap.Dot(camera.Basis.Y))
                / sprite.PixelSize - sprite.Offset;
            if (StreetInk(sprite, offset + sprite.Source.Size * .5f, out float bias))
            {
                if (hero) return -1;
                if (depth - bias <= nearest) (hit, nearest) = (i, depth - bias);
                continue;
            }

            if (direct || hero || hit >= 0 || sprite.PixelSize != UnitSprites.PersonDisplayScale) continue;
            // A small margin follows the apparent size of the walker, with
            // a minimum target of 12 by 14 view pixels when zoomed out.
            float scale = TownView.Height * sprite.PixelSize / (2f * _cameraHalfSlope * depth);
            Vector2 radius = new(Mathf.Max(6f, 12f * scale + 2f), Mathf.Max(7f, 17f * scale + 2f));
            Vector2 delta = offset * scale;
            float score = (delta / radius).LengthSquared();
            if (score > 1f || score >= best) continue;
            centre = pixel / _renderDensity - delta;
            (nearby, nearbyDepth, best) = (i, depth, score);
        }
        if (hit < 0 && nearby < 0) return -1;
        float reach = hit >= 0 ? nearest : nearbyDepth;
        if (StreetMeshInFront(camera, ray, pixel, reach)) return -1;
        if (hit >= 0) return hit;

        // Never extend a hidden or off-screen person's clickable margin
        // onto open paving. Check the visible body again without assistance.
        return new Rect2(0, 0, TownView.Width, TownView.Height).HasPoint(centre)
            && StreetSpriteAt(centre, direct: true) == nearby ? nearby : -1;
    }

    private static bool StreetInk(BillboardSlot sprite, Vector2 pixel) => StreetInk(sprite, pixel, out _);

    private static bool StreetInk(BillboardSlot sprite, Vector2 pixel, out float bias)
    {
        bias = 0;
        if (sprite.Attachment.Dots != null
            && sprite.Attachment.Covers(pixel - sprite.Source.Size * .5f + sprite.Offset))
        {
            bias = sprite.Attachment.Bias;
            return true;
        }
        if (sprite.Sheet is not { } sheet || !new Rect2(Vector2.Zero, sprite.Source.Size).HasPoint(pixel)) return false;
        if (sprite.Flip) pixel.X = sprite.Source.Size.X - 1 - (int)pixel.X;
        var mask = DeliveryMasks.GetValue(sheet, static texture =>
        {
            using var image = texture.GetImage();
            var bits = new Bitmap();
            bits.CreateFromImageAlpha(image, BillboardAlphaThreshold);
            return bits;
        });
        return mask.GetBitv((Vector2I)(sprite.Source.Position + pixel));
    }

    private ShaderMaterial? _streetPickLayout;
    private TriangleMesh? _streetWalls;
    private TriangleMesh? _sideGateWalls;

    private bool StreetFurnitureInFront(Transform3D camera, Vector3 ray, Vector2 pixel, float reach)
    {
        if (GateRackDepth(camera, ray, reach).HasValue) return true;
        if (StreetBoardInFront(camera, ray, reach)) return true;
        if (HitsGateLight(new FieldPickRay(camera.Origin, ray, CameraFar), reach)) return true;
        return RoomView ? HitsFoodStall(pixel / _renderDensity, reach * ray.Length() + CameraNear)
            : MarketDepth(camera, ray, reach, pixel).HasValue;
    }

    private bool StreetMeshInFront(Transform3D camera, Vector3 ray, Vector2 pixel, float reach)
    {
        if (PickStreetSill(camera, ray, ref reach) != null) return true;
        if (StreetFurnitureInFront(camera, ray, pixel, reach)) return true;
        if (_streetSurfaces.Count == 0) return false;
        var (start, gallery) = StreetCutaway(camera, ray, pixel);
        if (start >= reach && gallery >= reach) return false;

        EnsureStreetPickIndex();
        return Blocked(_streetWalls, start) || Blocked(_sideGateWalls, gallery);

        bool Blocked(TriangleMesh? walls, float from)
        {
            if (walls == null || from >= reach) return false;
            using var hit = walls.IntersectSegment(camera.Origin + ray * from, camera.Origin + ray * reach);
            return hit.Count != 0;
        }
    }

    internal void PrepareStreetPickIndex()
    {
        if (Visible || !IsInsideTree() || _firstView != null
            || _builtStreet is not { Current: true } || _streetSurfaces.Count == 0) return;
        EnsureStreetPickIndex();
    }

    private void ClearStreetPickIndex()
    {
        _streetPickLayout = null;
        _streetWalls?.Dispose();
        _sideGateWalls?.Dispose();
        _streetWalls = _sideGateWalls = null;
        _buildingFaces.Clear();
        if (_buildingSamples != null) Array.Clear(_buildingSamples);
    }

    private void EnsureStreetPickIndex()
    {
        if (ReferenceEquals(_streetPickLayout, _streetSurfaces[0])) return;
        ClearStreetPickIndex();
        (_streetWalls, _sideGateWalls) = IndexStreetWalls();
        _streetPickLayout = _streetSurfaces[0];
    }

    // Match StreetSightShader's ordered cutaway on both sides of the gate.
    // On a given ray the opening removes only surfaces in front of a walker.
    private (float Wall, float Gallery) StreetCutaway(Transform3D camera, Vector3 ray, Vector2 pixel)
    {
        if (_streetSight is not { } sight || sight.Hero.W <= 0) return (CameraNear, CameraNear);
        int row = (int)pixel.Y;
        float edge = ((((int)pixel.X + row) & 1) * 2 + (row & 1) + .5f) * .25f;
        float cart = Mathf.Max(CameraNear, Opening(sight.Cart, edge));
        float start = From(_wallHero, _wallGuest);
        float gallery = _sideGateSurfaces.Count == 0 ? start : From(SideGateSight(sight.Hero), SideGateSight(sight.Guest));
        return (start, gallery);

        float From(Vector4 hero, Vector4 guest)
        {
            float cut = Mathf.Max(cart, Mathf.Max(Opening(hero, edge), Opening(guest, edge)));
            return ray.Y < 0f ? Mathf.Min(cut, (camera.Origin.Y - 1.2f) / -ray.Y) : cut;
        }

        float Opening(Vector4 focus, float threshold)
        {
            if (focus.W < .5f) return 0f;
            Vector3 target = new Vector3(focus.X, focus.Y, focus.Z) - camera.Origin;
            float depth = -target.Dot(camera.Basis.Z);
            Vector3 gap = ray * depth - target;
            Vector2 at = new(gap.Dot(camera.Basis.X), gap.Dot(camera.Basis.Y) * 1.14f);
            return 1f - Mathf.SmoothStep(focus.W * .7f, focus.W, at.Length()) >= threshold ? depth - .08f : 0f;
        }
    }

    private (TriangleMesh? Walls, TriangleMesh? Gallery) IndexStreetWalls()
    {
        var faces = new List<Vector3>();
        var gallery = new List<Vector3>();
        // A town owns its permanent nodes in build order. The market, gate
        // escort and other live additions use their own foreground tests.
        var permanent = _builtStreet?.Walls;
        int childCount = permanent?.Length ?? _fortifications.GetChildCount();
        for (int childIndex = 0; childIndex < childCount; childIndex++)
        {
            Node child = permanent?[childIndex] ?? _fortifications.GetChild(childIndex);
            bool building = childIndex >= _firstBuildingPart && childIndex < _pastBuildingParts;
            if (child is MeshInstance3D { Mesh: { } roof } piece && StreetSurface(roof, building) is { } roofFaces)
                Append(roofFaces, roof.GetFaces(), piece.GlobalTransform, building);
            else if (child is MultiMeshInstance3D { Multimesh: { Mesh: { } mesh } batch } blocks && StreetSurface(mesh, building) is { } blockFaces)
            {
                Vector3[] points = mesh.GetFaces();
                Transform3D parent = blocks.GlobalTransform;
                // The live instance buffer only contains the current camera's
                // clusters. Index the permanent layout once, including the
                // far side of the market that comes into view after a turn.
                var pieces = _streetBatches.Find(group => group.Batch == batch)?.Pieces;
                int count = pieces?.Count ?? batch.InstanceCount;
                for (int i = 0; i < count; i++)
                    Append(blockFaces, points, parent * (pieces?[i] ?? batch.GetInstanceTransform(i)), building);
            }
        }
        return (Index(faces), Index(gallery));

        static TriangleMesh? Index(List<Vector3> points)
        {
            if (points.Count == 0) return null;
            var walls = new TriangleMesh();
            if (walls.CreateFromFaces(CollectionsMarshal.AsSpan(points))) return walls;
            walls.Dispose();
            return null;
        }

        List<Vector3>? StreetSurface(Mesh mesh, bool building)
        {
            if (mesh.GetSurfaceCount() != 1 || mesh.SurfaceGetMaterial(0) is not ShaderMaterial material) return null;
            // The three panels have real gaps and a fixed hem. Leave
            // swaying awnings and additive lamp halos out of static picks.
            if (material == _porchHalo) return null;
            if (building && (mesh == _amanagiIndigoCloth || mesh == _amanagiTeaCloth))
                return faces;
            if (!_streetSurfaces.Contains(material)) return null;
            return _sideGateSurfaces.Contains(material) ? gallery : faces;
        }

        void Append(List<Vector3> destination, Vector3[] points, Transform3D transform, bool building)
        {
            if (building && destination == faces && _buildingAnchors != null
                && _buildingAnchors.TryGetValue(transform.Origin, out int owner))
                _buildingFaces.Add((destination.Count / 3, (destination.Count + points.Length) / 3, owner));
            foreach (Vector3 point in points) destination.Add(transform * point);
        }
    }
}
