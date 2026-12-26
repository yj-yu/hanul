using Godot;

namespace Hanul.Client.Campaign;

internal sealed partial class TownSpatialView
{
    // Bake fixed street lamps once, in the same XZ space as the buildings.
    // Transient festival strings keep their own cards and never stain the map.
    private readonly List<Vector3> _fixedLamps = new();
    private bool? _lampMapLit;

    private void BakeLampMap(Vector2 size)
    {
        Vector2 span = new(size.X, size.Y * DepthScale);
        const float radius = 39f;
        float step = Mathf.Max(3f, Mathf.Max(span.X, span.Y) / 768f);
        int width = Mathf.CeilToInt(span.X / step);
        int height = Mathf.CeilToInt(span.Y / step);
        var pixels = new byte[width * height];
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
                int i = y * width + x;
                pixels[i] += (byte)((255 - pixels[i]) * light);
            }
        }
        _fixedLamps.Clear();
        using var image = Image.CreateFromData(width, height, false, Image.Format.R8, pixels);
        var map = ImageTexture.CreateFromImage(image);
        _townGround!.SetShaderParameter("lamp_map", map);
        foreach (var surface in _streetSurfaces)
        {
            surface.SetShaderParameter("lamp_map", map);
            surface.SetShaderParameter("lamp_scale", Vector2.One / span);
        }
        _lampMapLit = null;
    }

    private void LightStreets(bool lit)
    {
        if (_lampMapLit == lit) return;
        _lampMapLit = lit;
        _townGround?.SetShaderParameter("street_lit", lit);
        foreach (var surface in _streetSurfaces) surface.SetShaderParameter("street_lit", lit);
    }
}
