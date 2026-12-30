using Godot;
using Hanul.Client.Ui;

namespace Hanul.Client.Campaign;

internal sealed partial class TownSpatialView
{
    private const string FoliageShader = """
        shader_type spatial;
        render_mode diffuse_toon, specular_disabled;
        uniform vec4 foliage_color : source_color;
        uniform float leaf_snow;
        uniform float leaf_autumn;
        uniform float wind_motion;
        uniform bool needle_crown;
        varying vec3 canopy_position;
        varying float local_height;
        """ + "\n" + StreetSightShader + """

        float grain(vec3 p) {
            return fract(sin(dot(p, vec3(23.47, 91.71, 159.39))) * 19672.82);
        }

        void vertex() {
            canopy_position = (MODEL_MATRIX * vec4(VERTEX, 1.0)).xyz;
            local_height = VERTEX.y;
            vec2 root = MODEL_MATRIX[3].xz;
            float wind = sin(TIME * 0.94 - dot(root, vec2(0.021, 0.026)));
            VERTEX.x += wind * max(0.0, local_height + 0.35) * 0.038 * wind_motion;
        }

        void fragment() {
            float footprint = length(fwidth(canopy_position));
            float fine = 1.0 - smoothstep(0.85, 2.1, footprint);
            float fleck = grain(floor(canopy_position * 0.61));
            vec3 clusters = canopy_position * 0.38;
            float mass = 0.5 + 0.5 * sin(clusters.x + sin(clusters.y))
                * sin(clusters.z * 0.87 + cos(clusters.y * 0.79));
            ALBEDO = foliage_color.rgb * (0.78 + mass * 0.22 + mix(0.5, fleck, fine) * 0.12);
            ALBEDO *= mix(vec3(0.78, 0.86, 0.82), vec3(1.12, 1.08, 0.96), smoothstep(-0.44, 0.4, local_height));
            if (needle_crown) {
                vec3 p = canopy_position;
                float shoots = sin(p.x * 1.36 + p.z * 0.51 + sin(p.y * 1.73))
                    * sin(p.z * 1.05 - p.x * 0.21 + p.y * 0.61);
                float fresh = smoothstep(-0.27, 0.71, mass * 0.9 + shoots * 0.63 - 0.26);
                vec3 needles = mix(vec3(0.72, 0.84, 0.87), vec3(1.31, 1.23, 0.97), fresh);
                ALBEDO *= mix(vec3(1.0), needles, mix(0.45, 0.88, fine));
            }
            if (leaf_autumn > 0.0) {
                float hue = 0.5 + 0.5 * sin(canopy_position.x * 0.073 + canopy_position.z * 0.039);
                vec3 fall_color = mix(vec3(1.54, 1.02, 0.39), vec3(1.71, 0.64, 0.30), hue);
                ALBEDO *= mix(vec3(1.0), fall_color, leaf_autumn * (0.32 + mass * 0.43));
            }
            float dust = smoothstep(0.21, 0.50, local_height + mass * 0.11) * leaf_snow;
            ALBEDO = mix(ALBEDO, vec3(0.46, 0.55, 0.65), dust * 0.72);
            ROUGHNESS = 1.0;
        """ + "\n" + StreetTreeCut + "\n" + """
        }
        """;

    private Shader? _canopyShader;
    private readonly List<ShaderMaterial> _seasonCanopy = new();
    private readonly List<ShaderMaterial> _windCanopy = new();
    private bool? _foliageStill;

    private readonly List<ShaderMaterial> _autumnCanopy = new();
    private bool _autumnLeaves;
    private bool _temperateAutumn = true;

    internal void UpdateAutumnLeaves(string? season)
    {
        BankSeason(season);
        bool autumn = _temperateAutumn && season?.EndsWith("autumn", StringComparison.Ordinal) == true;
        if (_autumnLeaves == autumn)
        {
            return;
        }
        _autumnLeaves = autumn;
        foreach (ShaderMaterial leaves in _autumnCanopy)
        {
            leaves.SetShaderParameter("leaf_autumn", autumn ? 1f : 0f);
        }
    }

    private void TrackAutumnLeaves(ShaderMaterial material)
    {
        _autumnCanopy.Add(material);
        material.SetShaderParameter("leaf_autumn", _autumnLeaves ? 1f : 0f);
    }

    private void TrackFoliageWind(ShaderMaterial material)
    {
        _windCanopy.Add(material);
        material.SetShaderParameter("wind_motion", UiFx.Still || GameOptions.LowGraphics ? 0f : 1f);
    }

    private void UpdateFoliageWind()
    {
        bool still = UiFx.Still || GameOptions.LowGraphics;
        if (_foliageStill == still)
        {
            return;
        }
        _foliageStill = still;
        foreach (ShaderMaterial material in _windCanopy)
        {
            material.SetShaderParameter("wind_motion", still ? 0f : 1f);
        }
    }

    private ShaderMaterial FoliageMaterial(Color color, bool seasonal, bool autumn = false)
    {
        var material = TreeMaterial(ref _canopyShader, FoliageShader);
        material.SetShaderParameter("foliage_color", color);
        TrackFoliageWind(material);
        if (autumn)
        {
            TrackAutumnLeaves(material);
        }
        if (seasonal)
        {
            _seasonCanopy.Add(material);
        }
        return material;
    }

    private static ArrayMesh CanopyVolume(Material material, bool underLeaves = false)
    {
        // The broadleaf sprays carry the fine silhouette. Keep a solid,
        // shadow-casting lobe inside each tuft even at the lowest setting.
        bool compact = underLeaves && GameOptions.LowGraphics;
        using var source = new SphereMesh
        {
            Radius = .5f, Height = 1f, RadialSegments = compact ? 8 : 12, Rings = compact ? 3 : 5
        };
        Godot.Collections.Array data = source.GetMeshArrays();
        Vector3[] vertices = data[(int)Mesh.ArrayType.Vertex].AsVector3Array();
        for (int i = 0; i < vertices.Length; i++)
        {
            Vector3 point = vertices[i];
            float angle = Mathf.Atan2(point.Z, point.X);
            float across = Mathf.Clamp(new Vector2(point.X, point.Z).Length() * 2f, 0f, 1f);
            float lobes = Mathf.Sin(angle * 3f + point.Y * 3.0f) * 0.12f
                + Mathf.Cos(angle * 5f - point.Y * 7f) * 0.07f;
            float bumps = across * (lobes + Mathf.Sin(point.Y * 17f + angle * 2f) * 0.048f);
            vertices[i] = point * (1f + bumps)
                + new Vector3(point.Y * 0.14f, across * 0.034f * Mathf.Sin(angle * 4f), point.Y * 0.07f);
        }
        data[(int)Mesh.ArrayType.Vertex] = vertices;
        var mesh = new ArrayMesh();
        mesh.AddSurfaceFromArrays(Mesh.PrimitiveType.Triangles, data);
        mesh.SurfaceSetMaterial(0, material);
        return mesh;
    }
}
