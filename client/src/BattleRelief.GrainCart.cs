using Godot;
using Hanul.Client.Campaign;

namespace Hanul.Client;

public partial class BattleRelief
{
    internal bool HitsGrainCart(Vector2 canvas, Vector2 flagFeet, Texture2D flag)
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

        // AddTerrainTroop fits the whole 40x56 pennant into an upright square.
        float ground = HeightAt(flagFeet);
        Vector2 source = flag.GetSize();
        float side = HasPerspective ? Mathf.Max(source.X, 8f / TerrainPixelsPerUnit(flagFeet, ground)) : source.X;
        Vector3 centre = GroundPosition(flagFeet, ground) + WallDeckOffset(flagFeet, ground)
            + camera.Y * (side * .5f - 1f) + camera.Z * .34f;
        float distance = (origin - centre).Dot(camera.Z) / forward;
        if (distance >= 0f && distance < hit)
        {
            Vector3 gap = origin + ray * distance - centre;
            Vector2 uv = new Vector2(gap.Dot(camera.X), -gap.Dot(camera.Y)) / side + Vector2.One * .5f;
            if (TownSpatialView.RallyInk(flag, uv * source)) hit = distance;
        }
        if (hit >= far || GroundInFrontOfCart(origin, origin + ray * hit)) return false;

        foreach (var (sheet, batch) in _terrainTroops)
            if (sheet != flag && batch.CoversCart(sheet, camera, origin, ray, forward, hit)) return false;
        return true;
    }

    private sealed partial class TerrainTroopBatch
    {
        private Bitmap? _cartMask;

        internal bool CoversCart(Texture2D sheet, Basis camera, Vector3 origin, Vector3 ray, float forward, float hit)
        {
            // Read the last submitted poses, including interpolation and the
            // commander's depth bias. Horizontal foot marks never write depth.
            if (_visible == 0 || _uploaded[10] == 0f) return false;
            for (int i = 0; i < _visible * TroopStride; i += TroopStride)
            {
                Vector3 centre = new(_uploaded[i + 3], _uploaded[i + 7], _uploaded[i + 11]);
                float distance = (origin - centre).Dot(camera.Z) / forward;
                if (distance < 0f || distance >= hit) continue;

                Vector3 gap = origin + ray * distance - centre;
                // The camera pitches about X. The first column retains the signed
                // width, so the atlas sample also follows a left-facing rider.
                float width = _uploaded[i];
                float u = gap.X / width + .5f;
                float v = .5f - gap.Dot(camera.Y) / Mathf.Abs(width);
                if (u < 0 || u >= 1 || v < 0 || v >= 1) continue;
                int x = (int)((_uploaded[i + 16] + u * _uploaded[i + 18]) * _atlasSize.X);
                int y = (int)((_uploaded[i + 17] + v * _uploaded[i + 19]) * _atlasSize.Y);
                if (_cartMask == null)
                {
                    using var image = sheet.GetImage();
                    _cartMask = new Bitmap();
                    _cartMask.CreateFromImageAlpha(image, TownSpatialView.BillboardAlphaThreshold);
                }
                if (_cartMask.GetBit(x, y)) return true;
            }
            return false;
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
