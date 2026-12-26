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
            if (depth <= CameraNear || depth >= CameraFar || (!hero && depth > nearest)) continue;
            Vector3 gap = camera.Origin + ray * depth - sprite.Feet;
            Vector2 offset = new Vector2(gap.Dot(camera.Basis.X), -gap.Dot(camera.Basis.Y))
                / sprite.PixelSize - sprite.Offset;
            if (StreetInk(sprite, offset + sprite.Source.Size * .5f))
            {
                if (hero) return -1;
                (hit, nearest) = (i, depth);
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

    private static bool StreetInk(BillboardSlot sprite, Vector2 pixel)
    {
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

    private bool StreetMeshInFront(Transform3D camera, Vector3 ray, Vector2 pixel, float reach)
    {
        // HitsFoodStall uses a unit ray and subtracts the near distance.
        if (HitsFoodStall(pixel / _renderDensity, reach * ray.Length() + CameraNear)) return true;
        if (_streetSurfaces.Count == 0) return false;
        float start = CameraNear;
        // Match StreetSightShader's ordered cutaway. On a given ray the
        // opening removes only surfaces in front of the hero or guest.
        if (_streetSight is { } sight && sight.Hero.W > 0)
        {
            int row = (int)pixel.Y;
            float edge = ((((int)pixel.X + row) & 1) * 2 + (row & 1) + .5f) * .25f;
            start = Mathf.Max(start, Mathf.Max(Opening(sight.Hero, edge), Opening(sight.Guest, edge)));
            start = Mathf.Max(start, Opening(sight.Cart, edge));
            if (ray.Y < 0f) start = Mathf.Min(start, (camera.Origin.Y - 1.2f) / -ray.Y);
            if (start >= reach) return false;
        }

        // Present replaces the street materials whenever lots are rebuilt.
        // Index the static geometry once, then query the native BVH only
        // for hits on billboards or the small margin around a walker.
        if (!ReferenceEquals(_streetPickLayout, _streetSurfaces[0]))
        {
            _streetPickLayout = _streetSurfaces[0];
            _streetWalls?.Dispose();
            _streetWalls = IndexStreetWalls();
        }
        if (_streetWalls == null) return false;
        using var hit = _streetWalls.IntersectSegment(camera.Origin + ray * start, camera.Origin + ray * reach);
        return hit.Count != 0;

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

    private TriangleMesh? IndexStreetWalls()
    {
        var faces = new List<Vector3>();
        foreach (Node child in _fortifications.GetChildren())
        {
            if (child is MeshInstance3D { Mesh: { } roof } piece && StreetSurface(roof))
                Append(roof.GetFaces(), piece.GlobalTransform);
            else if (child is MultiMeshInstance3D { Multimesh: { Mesh: { } mesh } batch } blocks && StreetSurface(mesh))
            {
                Vector3[] points = mesh.GetFaces();
                Transform3D parent = blocks.GlobalTransform;
                int count = batch.InstanceCount;
                for (int i = 0; i < count; i++) Append(points, parent * batch.GetInstanceTransform(i));
            }
        }
        if (faces.Count == 0) return null;
        var walls = new TriangleMesh();
        if (walls.CreateFromFaces(CollectionsMarshal.AsSpan(faces))) return walls;
        walls.Dispose();
        return null;

        bool StreetSurface(Mesh mesh) => mesh.GetSurfaceCount() == 1
            && mesh.SurfaceGetMaterial(0) is ShaderMaterial material && _streetSurfaces.Contains(material);

        void Append(Vector3[] points, Transform3D transform)
        {
            foreach (Vector3 point in points) faces.Add(transform * point);
        }
    }
}
