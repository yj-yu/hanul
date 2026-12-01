using Godot;

namespace Hanul.Client.Campaign;

internal sealed partial class TownSpatialView
{
    internal enum ChimneyKind { Home, Forge, Kitchen }

    internal readonly record struct Chimney(Vector2 Feet, float Roof, ChimneyKind Kind);

    private const string TownSmokeShader = """
        shader_type spatial;
        render_mode world_vertex_coords, unshaded, blend_mix, depth_draw_never, cull_disabled;

        uniform float hour = 10.0;
        varying float age;
        varying float presence;
        varying float variation;

        void vertex() {
            float kind = COLOR.g;
            variation = COLOR.b;
            age = fract(TIME * (0.18 + kind * 0.095) + COLOR.r);
            float light = smoothstep(6.0, 9.0, hour) * (1.0 - smoothstep(16.0, 18.0, hour));
            float hearth = smoothstep(5.0, 6.5, hour) * (1.0 - smoothstep(8.5, 10.0, hour))
                + smoothstep(16.0, 18.0, hour) * (1.0 - smoothstep(21.0, 23.0, hour));
            float meal = smoothstep(7.0, 9.0, hour) * (1.0 - smoothstep(21.0, 23.0, hour));
            presence = kind < 0.25 ? hearth : (kind < 0.75 ? light : meal);
            vec2 camera_offset = (UV - vec2(0.5)) * 2.0;
            float spread = mix(1.2, 5.6 + kind * 1.2, age);
            vec3 drift = vec3(11.0 * age + sin(5.5 * age + variation * 6.28) * age * 2.3,
                age * (21.0 + kind * 6.0), -7.0 * age + cos(4.0 * age + variation * 6.28) * age);
            VERTEX += drift + INV_VIEW_MATRIX[0].xyz * camera_offset.x * spread
                + INV_VIEW_MATRIX[1].xyz * camera_offset.y * spread * 0.84;
        }

        void fragment() {
            vec2 point = (UV - vec2(0.5)) * 2.0;
            vec2 curl = vec2(sin(age * 5.0 + variation * 6.28), cos(age * 5.0 + variation * 6.28)) * 0.23;
            float centre = 1.0 - smoothstep(0.17, 1.0, length(point));
            float edge = 1.0 - smoothstep(0.12, 0.72, length(point - curl));
            float formation = smoothstep(0.0, 0.10, age) * (1.0 - smoothstep(0.50, 1.0, age));
            float day = smoothstep(5.0, 8.0, hour) * (1.0 - smoothstep(17.5, 20.5, hour));
            ALBEDO = mix(vec3(0.54, 0.53, 0.50), vec3(0.78, 0.75, 0.69), day);
            ALPHA = (centre * 0.45 + edge * 0.23) * formation * presence;
        }
        """;

    private Shader? _townSmokeShader;
    private ShaderMaterial? _townSmoke;
    private int _smokeHour = -1;

    internal void PresentTownChimneys(IReadOnlyList<Chimney> sources)
    {
        _townSmoke = null;
        _smokeHour = -1;
        if (sources.Count == 0)
        {
            return;
        }

        var clay = new List<Transform3D>();
        var rims = new List<Transform3D>();
        var smoke = FieldSurface();
        for (int i = 0; i < sources.Count; i++)
        {
            Chimney source = sources[i];
            bool forge = source.Kind == ChimneyKind.Forge;
            float width = forge ? 4.1f : 3.05f;
            float height = forge ? 7.2f : 5.5f;
            float shoulder = source.Roof - 1.6f;
            clay.Add(Part(width, shoulder + height * 0.5f, height));
            rims.Add(Part(width + 0.5f, shoulder + height, 1.1f));
            rims.Add(Part(width * 0.68f, shoulder + height + 0.54f, 0.15f));
            Vector3 outlet = Spatial(source.Feet, shoulder + height + 0.9f);
            for (int plume = 0; plume < 5; plume++)
            {
                var data = new Color(((i * 0.31f + plume * 0.197f) % 1f),
                    (int)source.Kind * 0.5f, ((i * 0.43f + plume * 0.73f) % 1f));
                smoke.SetColor(data);
                Vertex(Vector2.Zero);
                Vertex(Vector2.Right);
                Vertex(Vector2.Down);
                Vertex(Vector2.Down);
                Vertex(Vector2.Right);
                Vertex(Vector2.One);
            }

            Transform3D Part(float span, float elevation, float tall) =>
                new(Basis.Identity.ScaledLocal(new Vector3(span, tall, span)), Spatial(source.Feet, elevation));

            void Vertex(Vector2 uv)
            {
                smoke.SetNormal(Vector3.Up);
                smoke.SetUV(uv);
                smoke.AddVertex(outlet);
            }
        }

        AddFieldInstances(new BoxMesh { Material = FieldMaterial(new Color("#6c5b50")) }, clay);
        AddFieldInstances(new BoxMesh { Material = FieldMaterial(new Color("#44392f")) }, rims);
        _townSmokeShader ??= new Shader { Code = TownSmokeShader };
        _townSmoke = new ShaderMaterial { Shader = _townSmokeShader, RenderPriority = 1 };
        _fortifications.AddChild(new MeshInstance3D
        {
            Mesh = FinishFieldSurface(smoke, _townSmoke),
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
            ExtraCullMargin = 38f,
        });
    }

    internal void SetTownSmokeHour(float hour)
    {
        int quarter = Mathf.FloorToInt(hour * 4f);
        if (_townSmoke is null || _smokeHour == quarter)
        {
            return;
        }

        _smokeHour = quarter;
        _townSmoke.SetShaderParameter("hour", quarter / 4f);
    }
}
