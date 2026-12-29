using Godot;
using Hanul.Client.Campaign;

namespace Hanul.Client;

public partial class BattleRelief
{
    internal Vector2? VisibleGrainAxle(bool overturned)
    {
        // A quick Enter can arrive before the last upright pose was replaced.
        if (!_visibleWorld.HasArea() || _grainCart is not { } cart || !cart.Root.IsVisibleInTree()
            || cart.Root.IsQueuedForDeletion() || cart.Overturned != overturned) return null;
        Vector3 axle = cart.AxleCentre;
        if (_camera.IsPositionBehind(axle)) return null;
        Vector2 uv = _camera.UnprojectPosition(axle) / (Vector2)_renderSize;
        Vector2 point = _visibleWorld.GetCenter()
            + ((uv - Vector2.One * .5f) * _visibleWorld.Size).Rotated(Mathf.DegToRad(_yaw));
        // A flag alone can take orders, but cannot stand in for the wagon.
        return HitsGrainCart(point, flag: null) ? point : null;
    }

    internal bool HitsGrainCart(Vector2 canvas, Texture2D? flag)
    {
        if (!_visibleWorld.HasArea() || _grainCart is not { } cart || !cart.Root.IsVisibleInTree())
            return false;

        // Undo _Draw and sample the displayed texel, including in the low-resolution view.
        Vector2 offset = (canvas - _visibleWorld.GetCenter()).Rotated(-Mathf.DegToRad(_yaw));
        Vector2 pixel = (offset / _visibleWorld.Size + Vector2.One * .5f) * (Vector2)_renderSize;
        if (!new Rect2(Vector2.Zero, (Vector2)_renderSize).HasPoint(pixel)) return false;
        pixel = pixel.Floor() + Vector2.One * .5f;

        // ProjectRayOrigin starts at the eye in perspective and on the near plane
        // in orthographic mode. Use the clipped segment for both kinds of lens.
        Basis camera = _camera.Basis;
        Vector3 origin = _camera.ProjectRayOrigin(pixel);
        Vector3 ray = _camera.ProjectRayNormal(pixel);
        float forward = -ray.Dot(camera.Z);
        float depth = (_camera.Position - origin).Dot(camera.Z);
        origin += ray * ((_camera.Near - depth) / forward);
        float far = (_camera.Far - _camera.Near) / forward;
        float hit = cart.Hit(origin, ray, far) ?? far;

        // The same submitted transforms decide the outline of the pennant
        // and which people are standing in front of it or the cart.
        if (flag != null && _terrainTroops.TryGetValue(flag, out var pennant))
            hit = pennant.InkHit(flag, camera, origin, ray, forward, hit, pennant: true) ?? hit;
        if (hit >= far || GroundInFrontOfCart(origin, origin + ray * hit)) return false;

        foreach (var (sheet, batch) in _terrainTroops)
            if (sheet != flag && batch.InkHit(sheet, camera, origin, ray, forward, hit,
                    cachedOnly: flag == null).HasValue) return false;
        return true;
    }

    private sealed partial class TerrainTroopBatch
    {
        private Bitmap? _cartMask;

        internal float? InkHit(Texture2D sheet, Basis camera, Vector3 origin, Vector3 ray, float forward, float hit,
            bool pennant = false, bool cachedOnly = false)
        {
            // Read the last submitted poses, including interpolation and the
            // commander's depth bias. Horizontal foot marks never write depth.
            if (_visible == 0 || _uploaded[10] == 0f) return null;
            for (int i = 0; i < _visible * TroopStride; i += TroopStride)
            {
                Vector3 centre = new(_uploaded[i + 3], _uploaded[i + 7], _uploaded[i + 11]);
                float distance = (origin - centre).Dot(camera.Z) / forward;
                if (distance < 0f || distance >= hit) continue;

                Vector3 gap = origin + ray * distance - centre;
                // The two columns are orthogonal and carry independent
                // scales. A mirrored sprite already has its X axis reversed.
                Vector3 across = new(_uploaded[i], _uploaded[i + 4], _uploaded[i + 8]);
                Vector3 up = new(_uploaded[i + 1], _uploaded[i + 5], _uploaded[i + 9]);
                float u = .5f + gap.Dot(across) / across.LengthSquared();
                float v = .5f - gap.Dot(up) / up.LengthSquared();
                if (u < 0 || u >= 1 || v < 0 || v >= 1) continue;
                if (pennant)
                {
                    if (TownSpatialView.RallyInk(sheet, new Vector2(u, v) * _atlasSize)) return distance;
                    continue;
                }
                int x = (int)((_uploaded[i + 16] + u * _uploaded[i + 18]) * _atlasSize.X);
                int y = (int)((_uploaded[i + 17] + v * _uploaded[i + 19]) * _atlasSize.Y);
                if (_cartMask == null)
                {
                    // Skip the optional camera match if an untested sprite
                    // overlaps it. Only actual orders may read a new sheet.
                    if (cachedOnly) return distance;
                    using var image = sheet.GetImage();
                    _cartMask = new Bitmap();
                    _cartMask.CreateFromImageAlpha(image, TownSpatialView.BillboardAlphaThreshold);
                }
                if (_cartMask.GetBit(x, y)) return distance;
            }
            return null;
        }
    }

    private bool GroundInFrontOfCart(Vector3 origin, Vector3 hit)
    {
        if (Mathf.Min(origin.Y, hit.Y) > _maxGroundHeight) return false;

        // Undo GroundPosition. Along the sight line the gap above the mesh
        // is linear until a tile edge or the shared triangle diagonal.
        Vector2 Map(Vector3 p) => _groundRight * p.X
            + _groundDepth * (p.Z / _groundStretch - _heightOffset * p.Y);
        Vector2 a = Map(hit), b = Map(origin);
        if (HeightAt(a) > hit.Y + .001f || HeightAt(b) > origin.Y + .001f) return true;
        return Crosses(a.X, b.X) || Crosses(a.Y, b.Y) || Crosses(a.X + a.Y, b.X + b.Y);

        bool Crosses(float from, float to)
        {
            const float tile = BattleScene.PixelsPerTile;
            if (from == to) return false;
            float step = to > from ? tile : -tile;
            float first = (Mathf.Floor(from / step) + 1f) * step;
            for (float edge = first; step > 0 ? edge < to : edge > to; edge += step)
            {
                float t = (edge - from) / (to - from);
                float y = Mathf.Lerp(hit.Y, origin.Y, t);
                if (y > _maxGroundHeight && origin.Y >= hit.Y) break;
                if (HeightAt(a.Lerp(b, t)) > y + .001f) return true;
            }
            return false;
        }
    }
}
