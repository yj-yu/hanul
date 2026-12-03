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

    private const string CompactBroadleafShader = """
        shader_type spatial;
        render_mode cull_disabled, diffuse_toon, specular_disabled;
        uniform sampler2D spray : source_color, filter_linear_mipmap, repeat_disable;
        uniform vec4 tint : source_color;
        uniform float tint_amount;

        void fragment() {
            vec4 leaf = texture(spray, UV);
            float density = dot(leaf.rgb, vec3(0.26, 0.62, 0.12));
            float green = smoothstep(0.0, 0.12, leaf.g - leaf.r * 0.82);
            vec3 foliage = mix(leaf.rgb, tint.rgb * (0.42 + density * 1.6), tint_amount * green);
            ALBEDO = foliage * 1.12;
            EMISSION = foliage * 0.13;
            ALPHA = leaf.a;
            ALPHA_SCISSOR_THRESHOLD = 0.43;
            ROUGHNESS = 1.0;
        }
        """;

    private static readonly Lazy<Texture2D[]> Broadleaf = new(() =>
        TownSpatialView.LoadFoliageTiles("res://assets/travel-vistas/broadleaf-sprays-2x2.png"));
    private static readonly Lazy<Texture2D[]> Needles = new(() =>
        TownSpatialView.LoadFoliageTiles("res://assets/travel-vistas/conifer-sprays-2x2.png"));
    private Shader? _battleNeedleShader;
    private Shader? _compactBroadleafShader;

    private Mesh CompactBroadleaf(string color, float tint)
    {
        Texture2D[] leaves = Broadleaf.Value;
        if (leaves.Length != 4)
        {
            return Crown(color, 7, 4);
        }
        _compactBroadleafShader ??= new Shader { Code = CompactBroadleafShader };
        var material = new ShaderMaterial { Shader = _compactBroadleafShader };
        material.SetShaderParameter("spray", leaves[0]);
        material.SetShaderParameter("tint", new Color(color));
        material.SetShaderParameter("tint_amount", tint);
        using var cards = new SurfaceTool();
        cards.Begin(Mesh.PrimitiveType.Triangles);
        cards.SetMaterial(material);
        for (int i = 0; i < 4; i++)
        {
            var angle = new Basis(Vector3.Up, i * 2.39996f) * new Basis(Vector3.Right, 0.54f + i * 0.11f);
            Vector3 origin = angle.Z * 0.21f - Vector3.Up * 0.29f;
            cards.SetNormal(angle.Z);
            Vertex(0f, 0f);
            Vertex(1f, 0f);
            Vertex(0f, 1f);
            Vertex(1f, 0f);
            Vertex(1f, 1f);
            Vertex(0f, 1f);

            void Vertex(float u, float v)
            {
                cards.SetUV(new Vector2(u, v));
                cards.AddVertex(origin + angle * new Vector3(u - 0.5f, 1f - v, 0f));
            }
        }
        return cards.Commit();
    }

    private static Mesh CompactBoughs(Mesh source, bool drape)
    {
        using (source)
        using (var boughs = new SurfaceTool())
        {
            for (int i = 0; i < 3; i++)
            {
                float height = i * (drape ? 0.05f : 0.14f);
                var yaw = new Basis(Vector3.Up, i * Mathf.Tau / 3f);
                Basis angles = yaw * new Basis(Vector3.Right, drape ? -0.55f : (i % 2 == 0 ? -0.47f : 0.44f));
                var scale = new Vector3(0.58f - i * 0.045f, 0.94f, 0.72f);
                Vector3 at = Vector3.Up * height + (drape ? yaw.Z * 0.27f : Vector3.Zero);
                boughs.AppendFrom(source, 0, new Transform3D(angles.ScaledLocal(scale), at));
            }
            boughs.SetMaterial(source.SurfaceGetMaterial(0));
            return boughs.Commit();
        }
    }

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
