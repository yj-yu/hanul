using Godot;
using Hanul.Sim.Campaign;

namespace Hanul.Client.Campaign;

internal sealed partial class TownSpatialView
{
    // Bake fixed street lamps once, in the same XZ space as the buildings.
    // Transient festival strings keep their own cards and never stain the map.
    private readonly List<Vector3> _fixedLamps = new();
    private bool? _lampMapLit;

    private void BakeLampMap(Vector2 size, TownPlan plan, int tile, IReadOnlyList<Building> buildings)
    {
        Vector2 span = new(size.X, size.Y * DepthScale);
        const float radius = 39f;
        float step = Mathf.Max(3f, Mathf.Max(span.X, span.Y) / 768f);
        int width = Mathf.CeilToInt(span.X / step);
        int height = Mathf.CeilToInt(span.Y / step);
        var pixels = new byte[width * height * 2];
        float dx = span.X / width;
        float dz = span.Y / height;
        foreach (Vector3 lamp in _fixedLamps)
        {
            int left = Math.Max(0, Mathf.FloorToInt((lamp.X - radius) / dx));
            int top = Math.Max(0, Mathf.FloorToInt((lamp.Z - radius) / dz));
            int right = Math.Min(width, Mathf.CeilToInt((lamp.X + radius) / dx));
            int bottom = Math.Min(height, Mathf.CeilToInt((lamp.Z + radius) / dz));
            for (int y = top; y < bottom; y++)
            for (int x = left; x < right; x++)
            {
                float u = ((x + 0.5f) * dx - lamp.X) / radius;
                float v = ((y + 0.5f) * dz - lamp.Z) / radius;
                float d = u * u + v * v;
                if (d >= 1f) continue;
                float light = (1f - d) * (1f - d) / (1f + 4f * d);
                int i = (y * width + x) * 2;
                pixels[i] += (byte)((255 - pixels[i]) * light);
            }
        }
        _fixedLamps.Clear();
        // Store short-range sky occlusion beside the lantern channel. It
        // follows the same horizontal surfaces as the plinths even at night
        // and on machines that skip the directional shadow map.
        foreach (var building in buildings)
            Footing(building.Bounds, building.Open ? 7f : building.Civic ? 14f : 10f);
        if (plan.Walled)
        {
            for (int y = 0; y < plan.Height; ++y)
            for (int x = 0; x < plan.Width; ++x)
                if (plan[x, y] is TownTile.Wall or TownTile.Tower)
                    Footing(new Rect2(x * tile, y * tile, tile, tile), 8f);
        }
        using var image = Image.CreateFromData(width, height, false, Image.Format.Rg8, pixels);
        var map = ImageTexture.CreateFromImage(image);
        _townGround!.SetShaderParameter("lamp_map", map);
        foreach (var surface in _streetSurfaces)
        {
            surface.SetShaderParameter("lamp_map", map);
            surface.SetShaderParameter("lamp_scale", Vector2.One / span);
        }
        // Feet are in town XY. The same DepthScale multiplies both Z and
        // the baked map's span, so it cancels when converting to UVs.
        _actorLightGrid = new(pixels, width, height, 2, new Rect2(Vector2.Zero, size));
        _lampMapLit = null;

        void Footing(Rect2 bounds, float falloff)
        {
            Vector2 lo = bounds.Position * new Vector2(1f, DepthScale);
            Vector2 hi = bounds.End * new Vector2(1f, DepthScale);
            int left = Math.Max(0, Mathf.FloorToInt((lo.X - falloff) / dx));
            int top = Math.Max(0, Mathf.FloorToInt((lo.Y - falloff) / dz));
            int right = Math.Min(width, Mathf.CeilToInt((hi.X + falloff) / dx));
            int bottom = Math.Min(height, Mathf.CeilToInt((hi.Y + falloff) / dz));
            for (int y = top; y < bottom; ++y)
            {
                float z = (y + 0.5f) * dz;
                float v = (z - Mathf.Clamp(z, lo.Y, hi.Y)) / falloff;
                for (int x = left; x < right; ++x)
                {
                    float at = (x + 0.5f) * dx;
                    float u = (at - Mathf.Clamp(at, lo.X, hi.X)) / falloff;
                    float depth = 1f - u * u - v * v;
                    if (depth <= 0f) continue;
                    int i = (y * width + x) * 2 + 1;
                    // Adjacent stretches of one wall must not add up at seams.
                    pixels[i] = Math.Max(pixels[i], (byte)(255f * depth * depth));
                }
            }
        }
    }

    private void LightStreets(bool lit)
    {
        if (_lampMapLit == lit) return;
        _lampMapLit = lit;
        _townGround?.SetShaderParameter("street_lit", lit);
        foreach (var surface in _streetSurfaces) surface.SetShaderParameter("street_lit", lit);
    }
}
