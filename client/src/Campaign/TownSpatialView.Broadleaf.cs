using Godot;

namespace Hanul.Client.Campaign;

internal sealed partial class TownSpatialView
{
    private const string FoliageSprayShader = """
        shader_type spatial;
        render_mode cull_disabled, diffuse_toon, specular_disabled;
        uniform sampler2D leaves : source_color, filter_linear_mipmap, repeat_disable;
        uniform float leaf_snow;
        uniform float leaf_autumn;
        varying vec2 leaf_uv;
        varying vec2 leaf_variant;

        void vertex() {
            float cell = floor(INSTANCE_CUSTOM.r * 4.0);
            vec2 quadrant = vec2(mod(cell, 2.0), floor(cell / 2.0));
            leaf_uv = (quadrant + mix(vec2(0.003), vec2(0.997), UV)) * 0.5;
            leaf_variant = INSTANCE_CUSTOM.gb;
            vec2 root = MODEL_MATRIX[3].xz;
            float lift = 1.0 - UV.y;
            VERTEX.z += sin(TIME * 1.12 + dot(root, vec2(0.081, 0.131))) * lift * lift * 0.065;
            VERTEX.x += sin(TIME * 0.84 + root.x * 0.072) * lift * lift * 0.049;
        }

        void fragment() {
            vec4 art = texture(leaves, leaf_uv);
            float leaf = smoothstep(0.005, 0.15, art.g - art.r * 0.84);
            float shade = dot(art.rgb, vec3(0.27, 0.60, 0.13));
            vec3 pigment = art.rgb * mix(vec3(0.78, 0.87, 0.72), vec3(1.04, 1.03, 0.92), leaf_variant.y);
            pigment = mix(pigment, vec3(1.25, 0.76, 0.32) * shade, leaf * leaf_variant.x * 0.82);
            if (leaf_autumn > 0.0) {
                float turnover = leaf_autumn * (0.19 + leaf_variant.y * 0.62);
                vec3 seasonal_hue = mix(vec3(1.35, 1.03, 0.29), vec3(1.41, 0.58, 0.21), leaf_variant.y);
                pigment = mix(pigment, shade * seasonal_hue, leaf * turnover);
            }
            float dust = smoothstep(0.34, 0.86, 1.0 - UV.y) * leaf * leaf_snow;
            ALBEDO = mix(pigment, vec3(0.48, 0.56, 0.63), dust * 0.68);
            ALPHA = art.a;
            ALPHA_SCISSOR_THRESHOLD = 0.55;
            ROUGHNESS = 1.0;
        }
        """;

    private Texture2D? _broadleafAtlas;
    private bool _broadleafAtlasChecked;
    private Shader? _foliageSprayShader;

    private Texture2D? BroadleafAtlas()
    {
        if (_broadleafAtlasChecked)
        {
            return _broadleafAtlas;
        }

        _broadleafAtlasChecked = true;
        return _broadleafAtlas = LoadFoliageAtlas("res://assets/travel-vistas/broadleaf-sprays-2x2.png");
    }

    private static Texture2D? LoadFoliageAtlas(string path)
    {
        using var image = new Image();
        byte[] png = Godot.FileAccess.GetFileAsBytes(path);
        if (png.Length > 0 && image.LoadPngFromBuffer(png) == Error.Ok
            && image.GetWidth() == 512 && image.GetHeight() == 512)
        {
            image.GenerateMipmaps();
            return ImageTexture.CreateFromImage(image);
        }
        return null;
    }

    private void AddFoliageSprays(Texture2D atlas, IReadOnlyList<(Transform3D Placement, Color Variants)> sprays,
        bool seasonal, Func<Material, ArrayMesh> buildMesh, bool autumn = false)
    {
        _foliageSprayShader ??= new Shader { Code = FoliageSprayShader };
        var material = new ShaderMaterial { Shader = _foliageSprayShader };
        material.SetShaderParameter("leaves", atlas);
        if (autumn)
        {
            TrackAutumnLeaves(material);
        }
        if (seasonal)
        {
            _seasonCanopy.Add(material);
        }

        var instances = new MultiMesh
        {
            TransformFormat = MultiMesh.TransformFormatEnum.Transform3D,
            UseCustomData = true,
            Mesh = buildMesh(material),
            InstanceCount = sprays.Count,
        };
        for (int i = 0; i < sprays.Count; i++)
        {
            instances.SetInstanceTransform(i, sprays[i].Placement);
            instances.SetInstanceCustomData(i, sprays[i].Variants);
        }
        _fortifications.AddChild(new MultiMeshInstance3D
        {
            Multimesh = instances,
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
            ExtraCullMargin = 5f,
        });
    }

    private static ArrayMesh BroadleafSprayMesh(Material material)
    {
        var surface = FieldSurface();
        surface.SetMaterial(material);
        const int rows = 4;
        const int columns = 4;
        for (int row = 0; row < rows; row++)
        {
            float v = row / (float)rows;
            float nextV = (row + 1) / (float)rows;
            for (int column = 0; column < columns; column++)
            {
                float u = column / (float)columns;
                float nextU = (column + 1) / (float)columns;
                Vertex(u, v);
                Vertex(nextU, v);
                Vertex(u, nextV);
                Vertex(u, nextV);
                Vertex(nextU, v);
                Vertex(nextU, nextV);
            }
        }
        surface.GenerateNormals();
        return surface.Commit();

        void Vertex(float u, float v)
        {
            float rise = 1f - v;
            float spread = u - 0.5f;
            float arch = Mathf.Sin(rise * 2.44f) * 0.21f + spread * spread * 0.21f;
            surface.SetUV(new Vector2(u, v));
            surface.AddVertex(new Vector3(spread + rise * 0.085f, rise, arch + rise * 0.12f));
        }
    }
}
