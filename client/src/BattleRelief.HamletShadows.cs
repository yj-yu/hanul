using Godot;

namespace Hanul.Client;

public partial class BattleRelief
{
    private MeshInstance3D? _hamletShadows;

    private const string HamletShadowShader = """
        shader_type spatial;
        render_mode unshaded, blend_mix, depth_draw_never, cull_disabled, shadows_disabled;

        uniform vec2 ground_right;
        uniform vec2 ground_depth;
        uniform float ground_stretch;
        uniform float ground_offset;
        uniform float strength;

        void vertex() {
            vec2 ground = VERTEX.xz;
            VERTEX.x = dot(ground, ground_right);
            VERTEX.z = (dot(ground, ground_depth) + ground_offset * VERTEX.y) * ground_stretch;
            VERTEX.y += 0.13;
        }

        void fragment() {
            vec2 box = abs(UV * 2.0 - 1.0);
            float edge = max(box.x, box.y) + max(0.0, min(box.x, box.y) - 0.60) * 0.15;
            float penumbra = mix(0.16, 0.32, UV.y);
            ALBEDO = vec3(0.04, 0.054, 0.065);
            ALPHA = (1.0 - smoothstep(1.0 - penumbra, 1.0, edge)) * strength * (1.0 - UV.y * 0.38);
        }
        """;

    private void AddHouseShadow(SurfaceTool surface, Vector2 foot, Vector2 footprint, float height, float yaw, Vector3 sun)
    {
        Vector2 away = new(-sun.X, -sun.Z);
        float reach = height * Mathf.Clamp(away.Length() / sun.Y, 0.44f, 1.7f);
        away = away.Normalized();
        var across = new Vector2(away.Y, -away.X);
        Vector2 wall = new(Mathf.Cos(yaw), -Mathf.Sin(yaw) / MeshStretch);
        Vector2 end = new(Mathf.Sin(yaw), Mathf.Cos(yaw) / MeshStretch);
        float width = Mathf.Abs(wall.Dot(across)) * footprint.X + Mathf.Abs(end.Dot(across)) * footprint.Y + 4.0f;
        float depth = Mathf.Abs(wall.Dot(away)) * footprint.X + Mathf.Abs(end.Dot(away)) * footprint.Y + 4.0f + reach;
        Vector2 centre = foot + away * reach * 0.5f;

        // Use the same tile triangles as the terrain so the penumbra lies on slopes during orbit.
        Vector2 bounds = across.Abs() * width * 0.5f + away.Abs() * depth * 0.5f;
        const int tile = BattleScene.PixelsPerTile;
        int left = Math.Max(0, Mathf.FloorToInt((centre.X - bounds.X) / tile));
        int top = Math.Max(0, Mathf.FloorToInt((centre.Y - bounds.Y) / tile));
        int right = Math.Min(_groundStride - 1, Mathf.CeilToInt((centre.X + bounds.X) / tile));
        int bottom = Math.Min(_groundStride - 1, Mathf.CeilToInt((centre.Y + bounds.Y) / tile));
        for (int y = top; y < bottom; y++)
        {
            for (int x = left; x < right; x++)
            {
                Vertex(x, y);
                Vertex(x + 1, y);
                Vertex(x, y + 1);
                Vertex(x, y + 1);
                Vertex(x + 1, y);
                Vertex(x + 1, y + 1);
            }
        }

        void Vertex(int x, int y)
        {
            var point = new Vector2(x * tile, y * tile);
            Vector2 offset = point - centre;
            surface.SetUV(new Vector2(offset.Dot(across) / width + 0.5f, offset.Dot(away) / depth + 0.5f));
            surface.AddVertex(new Vector3(point.X, _groundHeights[y * _groundStride + x], point.Y));
        }
    }

    private void ClearHamletShadows()
    {
        if (_hamletShadows is { } old)
        {
            _viewport.RemoveChild(old);
            old.QueueFree();
            _hamletShadows = null;
        }
    }

    private void PresentHamletShadows(SurfaceTool surface, BattleLighting lighting)
    {
        var material = new ShaderMaterial { Shader = new Shader { Code = HamletShadowShader } };
        SetTerrainProjection(material);
        _hamletShadows = new MeshInstance3D
        {
            Mesh = surface.Commit(),
            MaterialOverride = material,
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
            CustomAabb = _terrain.CustomAabb,
        };
        SetHamletShadowStrength(lighting);
        _viewport.AddChild(_hamletShadows);
    }

    private void SetHamletShadowStrength(BattleLighting lighting)
    {
        if (_hamletShadows?.MaterialOverride is ShaderMaterial material)
        {
            float strength = 0.55f * Mathf.SmoothStep(0.42f, 0.83f, lighting.Strength);
            _hamletShadows.Visible = strength > 0f;
            material.SetShaderParameter("strength", strength);
        }
    }
}
