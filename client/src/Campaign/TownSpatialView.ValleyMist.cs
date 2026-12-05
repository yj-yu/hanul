using Godot;
using Hanul.Client.Ui;

namespace Hanul.Client.Campaign;

internal sealed partial class TownSpatialView
{
    private const string ValleyMistShader = """
        shader_type spatial;
        render_mode unshaded, fog_disabled, blend_mix, cull_disabled, depth_draw_never;

        uniform sampler2D scene_depth : hint_depth_texture, repeat_disable, filter_nearest;
        uniform vec4 mist_color : source_color = vec4(0.55, 0.68, 0.73, 1.0);
        uniform float density = 0.20;
        uniform float drift;
        uniform bool compact_mist;
        varying vec2 valley_point;
        varying float wispy;

        float hash(vec2 cell) {
            vec3 p = fract(vec3(cell.xyx) * 0.1031);
            p += dot(p, p.yzx + 33.33);
            return fract((p.x + p.y) * p.z);
        }

        float air(vec2 at) {
            vec2 cell = floor(at);
            vec2 blend = fract(at);
            blend = blend * blend * (3.0 - 2.0 * blend);
            return mix(mix(hash(cell), hash(cell + vec2(1.0, 0.0)), blend.x),
                mix(hash(cell + vec2(0.0, 1.0)), hash(cell + vec2(1.0, 1.0)), blend.x), blend.y);
        }

        void vertex() {
            valley_point = (MODEL_MATRIX * vec4(VERTEX, 1.0)).xz;
            wispy = COLOR.a;
        }

        void fragment() {
            vec2 current = valley_point * vec2(0.010, 0.019) + vec2(TIME * drift * 0.044, TIME * drift * 0.013);
            float broad = air(current);
            float shape = broad;
            if (!compact_mist) {
                shape = mix(broad, air(current * 2.27 + vec2(19.0, -3.0)), 0.3);
            }
            float broken = smoothstep(0.19, 0.79, shape);
            float across = smoothstep(0.0, 0.27, UV.y) * (1.0 - smoothstep(0.67, 1.0, UV.y));
            float along = smoothstep(0.0, 0.08, UV.x) * (1.0 - smoothstep(0.92, 1.0, UV.x));
            float depth = textureLod(scene_depth, SCREEN_UV, 0.0).r;
            #if CURRENT_RENDERER == RENDERER_COMPATIBILITY
            vec3 ndc = vec3(SCREEN_UV, depth) * 2.0 - 1.0;
            #else
            vec3 ndc = vec3(SCREEN_UV * 2.0 - 1.0, depth);
            #endif
            vec4 behind = INV_PROJECTION_MATRIX * vec4(ndc, 1.0);
            float soft_bank = depth > 0.00001 ? smoothstep(1.0, 33.0, VERTEX.z - behind.z / behind.w) : 1.0;
            ALBEDO = mist_color.rgb;
            ALPHA = soft_bank * across * along * density * wispy * (0.26 + broken * 0.74) * (compact_mist ? 1.13 : 1.0);
        }
        """;

    private ShaderMaterial? _valleyAir;
    private bool? _valleyStill;

    private void AddValleyMist(FieldRelief relief, int width)
    {
        _valleyAir ??= new ShaderMaterial
        {
            Shader = new Shader { Code = ValleyMistShader },
            RenderPriority = -5,
        };
        _lastLightHour = -1f;
        _atmosphereLight = (-1f, -1f);

        bool compact = GameOptions.LowGraphics;
        _valleyAir.SetShaderParameter("compact_mist", compact);
        var surface = FieldSurface();
        int firstVertex = 0;
        const int margin = 280;
        int segments = Mathf.CeilToInt((width + margin * 2) / 24f);
        for (int layer = compact ? 0 : 1; layer >= 0; layer--)
        {
            for (int i = 0; i <= segments; i++)
            {
                float along = i / (float)segments;
                Vertex(along, 0f, layer);
                Vertex(along, 1f, layer);
            }

            for (int i = 0; i < segments; i++)
            {
                int left = firstVertex + i * 2;
                surface.AddIndex(left);
                surface.AddIndex(left + 1);
                surface.AddIndex(left + 2);
                surface.AddIndex(left + 2);
                surface.AddIndex(left + 1);
                surface.AddIndex(left + 3);
            }
            firstVertex += (segments + 1) * 2;
        }
        _fortifications.AddChild(new MeshInstance3D
        {
            Name = "MountainValleyMist",
            Mesh = FinishFieldSurface(surface, _valleyAir),
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
        });

        void Vertex(float along, float across, int layer)
        {
            float x = Mathf.Lerp(-margin, width + margin, along);
            float trail = relief.TrailY(x);
            float centre = 153f + layer * 37f + Mathf.Sin(x * 0.013f + layer) * 16f;
            float half = 106f + layer * 17f + Mathf.Cos(x * 0.008f) * 11f;
            float y = trail + relief.ValleySide * (centre + Mathf.Lerp(-half, half, across));
            float ravine = relief.Height(new Vector2(x, trail + relief.ValleySide * 155f));
            float ledge = relief.Height(new Vector2(x, trail));
            float height = Mathf.Min(ledge - 25f, ravine + 27f + layer * 21f + Mathf.Sin(x * 0.008f + layer) * 7f);
            surface.SetUV(new Vector2(along, across));
            surface.SetColor(new Color(1f, 1f, 1f, layer == 0 ? 1f : 0.64f));
            surface.AddVertex(Spatial(new Vector2(x, y), height));
        }
    }

    private void SetValleyLight(float darkness, float warmth, Color sky)
    {
        if (_valleyAir is not { } material)
        {
            return;
        }
        Color cool = new Color("#a3bcc1").Lerp(new Color("#6d82a0"), darkness);
        material.SetShaderParameter("mist_color", cool.Lerp(sky, 0.45f + warmth * 0.23f));
        material.SetShaderParameter("density", 0.085f + 0.065f * warmth + 0.025f * darkness);
    }

    private void SetValleyMotion()
    {
        if (_valleyAir is { } material && _valleyStill != UiFx.Still)
        {
            _valleyStill = UiFx.Still;
            material.SetShaderParameter("drift", UiFx.Still ? 0f : 1f);
        }
    }
}
