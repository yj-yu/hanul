using Godot;

namespace Hanul.Client.Campaign;

internal sealed partial class TownSpatialView
{
    private const string AwningShader = """
        shader_type spatial;
        render_mode cull_disabled, diffuse_toon, specular_disabled;
        uniform vec4 cloth_color : source_color;
        uniform vec4 trim_color : source_color;
        uniform bool arched_cover = false;

        void vertex() {
            if (!arched_cover) {
                float hem = smoothstep(0.81, 1.0, UV.y);
                float gust = sin(TIME * 1.27 + MODEL_MATRIX[3].x * 0.11 + UV.x * 4.6);
                VERTEX.z += hem * gust * 0.28;
            }
        }

        void fragment() {
            vec2 at = UV;
            vec2 thread_count = vec2(58.0, 44.0);
            if (arched_cover) {
                at.y = abs(at.y * 2.0 - 1.0);
                thread_count = vec2(15.0, 11.0);
            }
            float bands = 0.94 + 0.06 * sin(at.x * 50.265 + 0.78);
            vec2 fibre = at * thread_count;
            float detail = 1.0 - smoothstep(0.25, 0.83, max(fwidth(fibre.x), fwidth(fibre.y)));
            float weave = sin(fibre.x * 6.283) * sin(fibre.y * 6.283);
            float seam = 1.0 - smoothstep(0.005, 0.021, abs(fract(at.x * 4.0) - 0.5));
            float stitched = seam * (0.35 + 0.65 * detail);
            float hem = smoothstep(0.76, 0.80, at.y);
            float border = smoothstep(0.91, 0.945, at.y) * (1.0 - smoothstep(0.966, 0.99, at.y));
            float selvedge = smoothstep(0.43, 0.48, abs(at.x - 0.5));
            vec3 dye = mix(cloth_color.rgb, trim_color.rgb, max(selvedge, border) * 0.88);
            ALBEDO = dye * (bands + weave * detail * 0.07 - stitched * 0.09 - hem * 0.095);
            ROUGHNESS = 1.0;
        }
        """;

    private Shader? _awningShader;

    private ShaderMaterial AwningCloth(Color color, Color trim, bool archedCover = false)
    {
        _awningShader ??= new Shader { Code = AwningShader };
        var cloth = new ShaderMaterial { Shader = _awningShader };
        cloth.SetShaderParameter("cloth_color", color);
        cloth.SetShaderParameter("trim_color", trim);
        cloth.SetShaderParameter("arched_cover", archedCover);
        return cloth;
    }

    private ArrayMesh StallAwning(Color color, Color trim)
    {
        var mesh = FieldSurface();
        const int columns = 12;
        for (int i = 0; i < columns; i++)
        {
            float first = i / (float)columns;
            float last = (i + 1f) / columns;
            for (int row = 0; row < 4; row++)
            {
                float near = row * 0.25f;
                float far = (row + 1) * 0.25f;
                Strip(first, last, near * 0.76f, far * 0.76f);
            }
            Strip(first, last, 0.76f, 0.85f);
            Strip(first, last, 0.85f, 1f);
        }
        mesh.GenerateNormals();
        return FinishFieldSurface(mesh, AwningCloth(color, trim));

        void Strip(float x0, float x1, float v0, float v1)
        {
            Vertex(x0, v0);
            Vertex(x1, v0);
            Vertex(x0, v1);
            Vertex(x0, v1);
            Vertex(x1, v0);
            Vertex(x1, v1);
        }

        void Vertex(float u, float v)
        {
            float centre = Mathf.Sin(Mathf.Pi * u);
            float depth = Mathf.Min(1f, v / 0.76f);
            float ridge = 1f - Mathf.Abs(1f - depth * 2f);
            float pocket = Mathf.Sin(Mathf.Pi * ridge) * (0.13f + centre * 0.25f);
            float apron = Mathf.Max(0f, (v - 0.76f) / 0.24f);
            float fold = Mathf.Sin(u * 27f) * (0.07f + apron * 0.16f);
            mesh.SetUV(new Vector2(u, v));
            mesh.AddVertex(new Vector3((u - 0.5f) * 17.1f, 12.03f + ridge * 1.66f - pocket - centre * 0.20f
                - apron * (1.72f - fold), Mathf.Lerp(-6.95f, 6.95f, depth) + apron * 0.24f + fold * 0.25f));
        }
    }
}
