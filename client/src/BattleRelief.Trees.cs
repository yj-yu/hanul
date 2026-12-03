using Godot;
using Hanul.Client.Campaign;

namespace Hanul.Client;

public partial class BattleRelief
{
    private const string BattleNeedlesShader = """
        shader_type spatial;
        render_mode cull_disabled, diffuse_toon, specular_disabled;
        uniform sampler2D spray : source_color, filter_linear_mipmap, repeat_disable;
        uniform float snow;

        void fragment() {
            vec4 leaf = texture(spray, UV);
            float upper = smoothstep(0.08, 0.32, leaf.g);
            vec3 wood_and_leaves = leaf.rgb * mix(0.73, 1.01, UV.x);
            ALBEDO = mix(wood_and_leaves, vec3(0.64, 0.74, 0.77), snow * upper * 0.82);
            ALPHA = leaf.a;
            ALPHA_SCISSOR_THRESHOLD = 0.40;
            ROUGHNESS = 1.0;
        }
        """;

    private static readonly Lazy<Texture2D[]> Needles = new(() =>
        TownSpatialView.LoadFoliageTiles("res://assets/travel-vistas/conifer-sprays-2x2.png"));
    private Shader? _battleNeedleShader;

    private static Mesh BarkTrunk(TreeBark species) => new CylinderMesh
    {
        Height = 1f,
        TopRadius = 0.36f,
        BottomRadius = 0.5f,
        RadialSegments = 6,
        Material = TreeBarkMaterials.Of(species) ?? Paint("#6b5840"),
    };

    private static Mesh BirchTrunk() => new CylinderMesh
    {
        Height = 1f,
        TopRadius = 0.30f,
        BottomRadius = 0.5f,
        RadialSegments = 6,
        Material = TownSpatialView.BirchBark(),
    };

    private static Mesh WillowLeafSpray()
    {
        Texture2D[] leaves = TownSpatialView.WillowTextures();
        if (leaves.Length != 4)
        {
            using Mesh fallback = Crown("#536f43", 5, 2);
            using var surface = new SurfaceTool();
            surface.AppendFrom(fallback, 0, new Transform3D(Basis.Identity, Vector3.Down * 0.46f));
            surface.SetMaterial(Paint("#536f43"));
            return surface.Commit();
        }

        var shader = new ShaderMaterial { Shader = new Shader { Code = TownSpatialView.WillowLeavesShader } };
        shader.SetShaderParameter("spray", leaves[2]);
        // The field viewport already refreshes on motion and weather. A stationary tree needs no extra passes.
        shader.SetShaderParameter("wind_motion", 0f);
        return TownSpatialView.WillowSprayMesh(shader);
    }

    private Mesh ConiferSpray(bool snow)
    {
        Texture2D[] branches = Needles.Value;
        if (branches.Length != 4)
        {
            using Mesh fallback = Crown(snow ? "#a2b5ac" : "#4b6a53", 5, 2);
            using var surface = new SurfaceTool();
            var scale = new Vector3(0.88f, 0.26f, 0.42f);
            surface.AppendFrom(fallback, 0, new Transform3D(Basis.Identity.ScaledLocal(scale), Vector3.Right * 0.43f));
            surface.SetMaterial(Paint(snow ? "#a2b5ac" : "#4b6a53"));
            return surface.Commit();
        }

        _battleNeedleShader ??= new Shader { Code = BattleNeedlesShader };
        var material = new ShaderMaterial { Shader = _battleNeedleShader };
        material.SetShaderParameter("spray", branches[snow ? 2 : 1]);
        material.SetShaderParameter("snow", snow ? 1f : 0f);
        return TownSpatialView.ConiferBoughMesh(material);
    }
}
