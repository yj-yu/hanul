using Godot;

namespace Hanul.Client.Campaign;

internal sealed partial class TownSpatialView
{
    private const string SnowShader = """
        shader_type spatial;
        render_mode depth_draw_never, blend_mix, specular_disabled;
        uniform sampler2D snow_atlas : source_color, filter_nearest, repeat_disable;
        uniform bool outskirts;
        uniform float snow_amount;
        varying vec2 ground_position;

        float trace(vec2 point) {
            return fract(sin(dot(point, vec2(93.7, 145.2))) * 19642.198);
        }

        void vertex() {
            ground_position = (MODEL_MATRIX * vec4(VERTEX, 1.0)).xz;
        }

        void fragment() {
            vec4 cover;
            if (outskirts) {
                vec2 facet = floor(ground_position * 0.55) * 0.13;
                float drift = sin(facet.x * 0.85 + sin(facet.y * 0.61) * 1.72) * 0.4
                    + cos(facet.y * 0.69 + facet.x * 0.24) * 0.32
                    + trace(floor(facet * 0.9)) * 0.28;
                float edge = smoothstep(-0.32, 0.20, drift);
                cover = vec4(mix(vec3(0.58, 0.66, 0.76), vec3(0.83, 0.88, 0.92), edge), edge * 0.87);
            } else {
                cover = texture(snow_atlas, UV);
            }
            ALBEDO = cover.rgb * vec3(0.60, 0.66, 0.73);
            ALPHA = cover.a * snow_amount;
            if (ALPHA < 0.025) {
                discard;
            }
            ROUGHNESS = 0.93;
        }
        """;

    private const string PuddleShader = """
        shader_type spatial;
        render_mode depth_draw_never, blend_mix;
        uniform float wetness;
        uniform bool standing_water = false;
        varying vec2 stone_position;

        void vertex() {
            stone_position = (MODEL_MATRIX * vec4(VERTEX, 1.0)).xz;
        }

        void fragment() {
            vec2 p = floor(UV * 18.0 + 0.5) / 18.0 * 2.0 - 1.0;
            float angle = atan(p.y, p.x);
            float shape = length(p) + sin(angle * 3.0 + 1.4) * 0.075 + cos(angle * 5.0) * 0.06;
            if (shape > 0.92) {
                discard;
            }
            float rings = sin(shape * 39.0 - TIME * 5.0 + stone_position.x * 0.18);
            float shimmer = smoothstep(0.83, 1.0, rings) * (1.0 - shape) * wetness;
            vec3 reflection = mix(vec3(0.19, 0.24, 0.29), vec3(0.33, 0.42, 0.48), smoothstep(-0.9, 0.8, p.y));
            float sheen = smoothstep(0.0, 0.75, p.y + 0.21 * sin(p.x * 6.0 + TIME * 0.45));
            vec3 pool = mix(vec3(0.21, 0.29, 0.29), vec3(0.44, 0.62, 0.66), sheen);
            ALBEDO = (standing_water ? pool : reflection) + vec3(standing_water ? 0.22 : 0.115) * shimmer;
            ALPHA = (1.0 - smoothstep(0.70, 0.91, shape)) * wetness * (standing_water ? 0.88 : 0.73);
            ROUGHNESS = 0.44;
            SPECULAR = 0.31;
        }
        """;

    private readonly List<ShaderMaterial> _seasonRoofs = new();
    private Shader? _puddleShader;
    private Shader PuddleProgram => _puddleShader ??= new Shader { Code = PuddleShader };
    private ArrayMesh? _seasonGroundShape;
    private MeshInstance3D? _snowTown;
    private MeshInstance3D? _snowRim;
    private MultiMeshInstance3D? _seasonPuddles;
    private MultiMeshInstance3D? _townFloodPools;
    private ShaderMaterial? _townFloodMaterial;
    private ShaderMaterial? _snowTownMaterial;
    private ShaderMaterial? _snowRimMaterial;
    private ShaderMaterial? _puddleMaterial;
    private Texture2D? _currentSnowTexture;
    private float _townSnow = -1f;
    private float _townWetness = -1f;

    private void PrepareTownSeasons(ArrayMesh terrain)
    {
        _seasonGroundShape = terrain;
        _snowTown = null;
        _snowRim = null;
        _seasonPuddles = null;
        _townFloodPools = null;
        _currentSnowTexture = null;
        _townSnow = -1f;
        _townWetness = -1f;
    }

    internal void ShowTownFloodPools(IReadOnlyList<Rect2> pools)
    {
        if (_townFloodPools is { } old)
        {
            old.Hide();
            old.QueueFree();
            _townFloodPools = null;
        }
        if (pools.Count == 0 || _seasonGroundShape is null)
        {
            return;
        }

        if (_townFloodMaterial is null)
        {
            _townFloodMaterial = new ShaderMaterial { Shader = PuddleProgram, RenderPriority = -7 };
            _townFloodMaterial.SetShaderParameter("wetness", 1f);
            _townFloodMaterial.SetShaderParameter("standing_water", true);
        }

        var transforms = new List<Transform3D>(pools.Count);
        foreach (Rect2 pool in pools)
        {
            Vector3 size = new(pool.Size.X, 1f, pool.Size.Y * DepthScale);
            transforms.Add(new Transform3D(Basis.Identity.ScaledLocal(size), Spatial(pool.GetCenter(), Deck + 0.19f)));
        }
        _townFloodPools = AddFieldInstances(new PlaneMesh { Size = Vector2.One, Material = _townFloodMaterial },
            transforms, castShadows: false);
    }

    private MeshInstance3D CreateSnowLayer(ArrayMesh terrain, int surface, Material material)
    {
        var overlay = new ArrayMesh();
        overlay.AddSurfaceFromArrays(Mesh.PrimitiveType.Triangles, terrain.SurfaceGetArrays(surface));
        overlay.SurfaceSetMaterial(0, material);
        var instance = new MeshInstance3D
        {
            Mesh = overlay,
            Position = new Vector3(0f, 0.12f, 0f),
            Visible = false,
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
        };
        _fortifications.AddChild(instance);
        return instance;
    }

    internal void SetTownSeason(Texture2D? snowAtlas, float snow, float wetness, IReadOnlyList<Vector2> puddles)
    {
        if (_seasonGroundShape is not { } terrain)
        {
            return;
        }
        bool addSnow = snow > 0.015f && _snowTown is null;
        if (addSnow)
        {
            if (_snowTownMaterial is null)
            {
                var shader = new Shader { Code = SnowShader };
                _snowTownMaterial = new ShaderMaterial { Shader = shader, RenderPriority = -8 };
                _snowRimMaterial = new ShaderMaterial { Shader = shader, RenderPriority = -8 };
                _snowRimMaterial.SetShaderParameter("outskirts", true);
            }
            _snowTown = CreateSnowLayer(terrain, 0, _snowTownMaterial);
            _snowRim = CreateSnowLayer(terrain, TownRimLayer, _snowRimMaterial!);
        }
        bool newAtlas = _currentSnowTexture != snowAtlas;
        if (newAtlas)
        {
            _currentSnowTexture = snowAtlas;
            _seasonPuddles?.QueueFree();
            _seasonPuddles = null;
        }
        bool wet = wetness > 0.015f;
        bool addPuddles = wet && _seasonPuddles is null && puddles.Count > 0;
        if (addPuddles)
        {
            _puddleMaterial ??= new ShaderMaterial { Shader = PuddleProgram, RenderPriority = -6 };
            var instances = new List<Transform3D>(puddles.Count);
            foreach (Vector2 at in puddles)
            {
                float width = 6.8f + (at.X * 7 + at.Y * 3) % 4f;
                var tilt = new Basis(Vector3.Up, at.X * 0.08f + at.Y * 0.03f);
                instances.Add(new Transform3D(tilt.ScaledLocal(new Vector3(width, 1f, width * 0.66f)),
                    Spatial(at, Deck + 0.16f)));
            }
            _seasonPuddles = AddFieldInstances(new PlaneMesh { Size = Vector2.One, Material = _puddleMaterial },
                instances, castShadows: false);
        }

        if (snow != _townSnow || newAtlas || addSnow)
        {
            _townSnow = snow;
            if (_streetPlanting is { } planting)
            {
                planting.Visible = snow < 0.24f;
            }
            if (_snowTown is not null)
            {
                // The atlas can arrive before the snow reaches the display threshold.
                if ((newAtlas || addSnow) && snowAtlas is not null)
                {
                    _snowTownMaterial!.SetShaderParameter("snow_atlas", snowAtlas);
                }
                _snowTown.Visible = snowAtlas is not null && snow > 0.015f;
                _snowRim!.Visible = snow > 0.015f;
                _snowTownMaterial!.SetShaderParameter("snow_amount", snow);
                _snowRimMaterial!.SetShaderParameter("snow_amount", snow * 0.88f);
            }
            foreach (ShaderMaterial roof in _seasonRoofs)
            {
                roof.SetShaderParameter("roof_snow", snow);
            }
            foreach (ShaderMaterial canopy in _seasonCanopy)
            {
                canopy.SetShaderParameter("leaf_snow", snow);
            }
        }
        if (wetness != _townWetness || newAtlas || addPuddles)
        {
            _townWetness = wetness;
            if (_seasonPuddles is { } patches)
            {
                patches.Visible = wet;
                _puddleMaterial!.SetShaderParameter("wetness", wetness);
            }
            foreach (ShaderMaterial roof in _seasonRoofs)
            {
                roof.SetShaderParameter("roof_wetness", wetness);
            }
        }
    }
}
