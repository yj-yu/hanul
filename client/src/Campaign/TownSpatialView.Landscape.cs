using Godot;
using Hanul.Client.Ui;
using Hanul.Sim.Content;

namespace Hanul.Client.Campaign;

internal sealed partial class TownSpatialView
{
    private const string CascadeShader = """
        shader_type spatial;
        render_mode cull_disabled, diffuse_lambert, specular_disabled;
        uniform float plunge = 1.0;
        varying vec2 surface_uv;

        void vertex() {
            surface_uv = UV;
        }

        float cascade_hash(vec2 at) {
            return fract(sin(dot(at, vec2(126.9, 311.7))) * 43758.5453);
        }

        float cascade_noise(vec2 at) {
            vec2 base = floor(at);
            vec2 weight = fract(at);
            weight = weight * weight * (3.0 - 2.0 * weight);
            float upper = mix(cascade_hash(base), cascade_hash(base + vec2(1.0, 0.0)), weight.x);
            float lower = mix(cascade_hash(base + vec2(0.0, 1.0)), cascade_hash(base + vec2(1.0, 1.0)), weight.x);
            return mix(upper, lower, weight.y);
        }

        void fragment() {
            vec2 at = surface_uv;
            float current = at.y - TIME * 0.64;
            float edge = min(at.x, 1.0 - at.x);
            float jagged = 0.031 + 0.014 * sin(at.y * 21.0 + TIME * 2.6)
                + 0.010 * sin(at.y * 37.0 - TIME * 1.4);
            float along = at.x + 0.014 * sin(at.y * 5.0 + TIME * 0.65);
            float stream = cascade_noise(vec2(along * 8.0 + 1.3, at.y * 1.4));
            float fibres = cascade_noise(vec2(along * 24.0, current * 4.3));
            float bubbles = cascade_noise(vec2(along * 18.0, current * 19.0));
            float detail = 1.0 - smoothstep(0.55, 1.45, length(fwidth(at * vec2(16.0, 9.0))));
            float streak = stream + (fibres - 0.5) * detail * 0.41 + (bubbles - 0.5) * detail * 0.17;
            float softness = clamp(fwidth(streak), 0.035, 0.22);
            float froth = smoothstep(0.28 - softness, 0.69 + softness, streak);
            float foot = smoothstep(0.53, 1.0, at.y) * plunge;
            float rim = 1.0 - smoothstep(jagged + 0.01, 0.19, edge);

            if (edge < jagged) {
                discard;
            }
            float aeration = clamp(0.12 + froth * mix(0.42, 0.77, plunge) + foot * 0.23 + rim * 0.06, 0.0, 1.0);
            vec3 hue = mix(vec3(0.12, 0.26, 0.28), vec3(0.64, 0.72, 0.71), aeration);
            ALBEDO = hue;
            EMISSION = hue * (0.071 + foot * 0.058);
        }
        """;

    private const string CascadeSprayShader = """
        shader_type spatial;
        render_mode world_vertex_coords, unshaded, blend_mix, depth_draw_never;
        uniform vec3 downstream;
        uniform vec3 bankside;
        uniform float reach;
        uniform float motion = 1.0;
        varying float strength;

        void vertex() {
            vec3 source = MODEL_MATRIX[3].xyz;
            float seed = fract(sin(dot(source.xz, vec2(127.1, 311.7))) * 19283.57);
            float age = fract(TIME * motion * (0.52 + seed * 0.23) + seed * 11.31 + source.z * 0.037);
            VERTEX += downstream * age * reach * (0.49 + seed * 0.62);
            VERTEX += bankside * (seed - 0.5) * age * reach * 0.62;
            VERTEX.y += sin(age * 3.14159) * (1.9 + seed * 5.1);
            strength = smoothstep(0.0, 0.10, age) * (1.0 - smoothstep(0.48, 0.95, age));
        }

        void fragment() {
            ALBEDO = vec3(0.61, 0.78, 0.74);
            ALPHA = strength * 0.56;
        }
        """;

    private Shader? _cascadeSpray;
    private Mesh? _cascadeMistMesh;
    private GradientTexture1D? _cascadeMistFade;
    private readonly List<(GpuParticles3D Vapour, ShaderMaterial Spray)> _cascadeMist = new();
    private bool? _cascadeMotion;

    private const string CascadeMistShader = """
        shader_type spatial;
        render_mode unshaded, blend_mix, depth_draw_never;

        void fragment() {
            float density = pow(max(0.0, dot(normalize(NORMAL), VIEW)), 1.8);
            ALBEDO = vec3(0.76, 0.84, 0.80);
            ALPHA = COLOR.a * density;
        }
        """;

    private const string SurfShader = """
        shader_type spatial;
        render_mode cull_disabled, blend_mix, specular_disabled;
        varying vec2 surf_uv;

        void vertex() {
            surf_uv = UV;
        }

        void fragment() {
            float arc = surf_uv.x * 6.283185;
            float broken = sin(arc * 65.0) + 0.55 * sin(arc * 103.0);
            float drift = fract(surf_uv.y * 1.75 + TIME * 0.22 + 0.06 * broken);
            float peak = smoothstep(0.64, 0.81, drift) * (1.0 - smoothstep(0.84, 0.96, drift));
            float fade = smoothstep(0.0, 0.23, surf_uv.y) * (1.0 - smoothstep(0.70, 1.0, surf_uv.y));
            ALBEDO = vec3(0.64, 0.88, 0.80);
            ALPHA = peak * fade * (0.55 + 0.20 * broken);
        }
        """;

    private const string CliffShader = """
        shader_type spatial;
        render_mode cull_disabled, specular_disabled;
        uniform vec4 stone : source_color;
        uniform sampler2D rock_albedo : source_color, filter_linear_mipmap, repeat_enable;
        uniform bool textured;
        uniform float texture_weight = 0.72;
        uniform bool weathered_slate;
        uniform bool sandstone;
        varying vec3 profile;
        varying vec3 profile_normal;
        varying float slate_phase;

        void vertex() {
            profile = VERTEX;
            profile_normal = NORMAL;
            if (weathered_slate || sandstone) {
                slate_phase = fract(sin(dot(MODEL_MATRIX[3].xz, vec2(0.079, 0.134))) * 257.7);
            }
        }

        void fragment() {
            vec3 at = floor(profile * vec3(28.0, 45.0, 24.0));
            float seam = fract((at.y + sin(at.x * 0.24) * 2.1 + at.z * 0.12) / 7.0);
            float bedding = seam < 0.18 ? 0.66 : (seam > 0.74 ? 1.10 : 0.94);
            float grain = fract(sin(dot(at, vec3(19.7, 45.1, 73.9))) * 918.7);
            vec3 rock = stone.rgb;
            if (textured) {
                vec3 w = abs(profile_normal);
                w *= w;
                w /= max(0.001, w.x + w.y + w.z);
                vec3 texture_tone = texture(rock_albedo, profile.zy + 0.5).rgb * w.x
                    + texture(rock_albedo, profile.xz + 0.5).rgb * w.y
                    + texture(rock_albedo, profile.xy + 0.5).rgb * w.z;
                rock = mix(rock, texture_tone, texture_weight);
            }
            if (weathered_slate) {
                float strata = profile.y * (4.4 + slate_phase * 1.3) + profile.x * 0.66
                    + 0.13 * sin(profile.x * 11.0 + profile.z * 8.0) + slate_phase;
                float edge = abs(fract(strata + 0.5) - 0.5);
                float width = clamp(fwidth(strata), 0.025, 0.24);
                float seam_shadow = 1.0 - smoothstep(0.05 - width, 0.09 + width, edge);
                float grain_fade = smoothstep(0.7, 1.7, length(fwidth(profile * 38.0)));
                float wet_base = 1.0 - smoothstep(-0.43, 0.28, profile.y + sin(profile.x * 7.0) * 0.08);
                bedding = 0.96 - seam_shadow * 0.25;
                grain = mix(grain, 0.50, grain_fade);
                rock *= mix(vec3(0.92, 0.95, 0.96), vec3(0.72, 0.83, 0.72), wet_base * 0.76);
            }
            if (sandstone) {
                float sediment = profile.y * 7.2 + profile.x * (0.36 + slate_phase * 0.26) + slate_phase * 1.7
                    + sin(profile.z * 7.0 + profile.x * 9.0) * 0.11;
                float seam_blur = clamp(fwidth(sediment), 0.02, 0.27);
                float ledge = smoothstep(0.032 - seam_blur, 0.14 + seam_blur, fract(sediment));
                float faded = 0.5 + 0.5 * sin(sediment * 2.7 + sin(profile.x * 3.8));
                rock *= mix(vec3(0.83, 0.66, 0.55), vec3(1.13, 1.05, 0.89), faded);
                bedding = mix(0.75, 1.09, ledge);
                grain = mix(grain, 0.5, smoothstep(0.55, 1.6, length(fwidth(profile * 39.0))));
            }
            ALBEDO = rock * mix(1.0, bedding * (0.87 + 0.22 * grain), 0.44);
            ROUGHNESS = 0.93;
        }
        """;

    private Shader? _cliffShader;
    private readonly Dictionary<(Terrain Biome, string Color, bool Moss), ArrayMesh> _cliffMeshes = new();
    private Shader? _cascadeShader;
    private Shader? _surfShader;
    internal void AddTerrainDetails(Terrain terrain, IReadOnlyList<GroundArt.Decoration> decorations, Rect2? courtyard,
        Rect2? frontage, HashSet<Vector2>? onBypass)
    {
        (string leaves, string bloom, string sediment) = terrain switch
        {
            Terrain.Mountain => ("#787350", "#caba91", "#827876"),
            Terrain.River => ("#6e794b", "#c1a55b", "#776e59"),
            Terrain.Coast => ("#817c51", "#c5ba9e", "#a19173"),
            Terrain.Jungle or Terrain.Forest => ("#5c7845", "#c3b35e", "#6b6a57"),
            Terrain.Desert or Terrain.Steppe => ("#91805a", "#cbb485", "#9c855c"),
            _ => ("#79804d", "#c3ad69", "#877a62"),
        };
        var stems = new List<Transform3D>();
        var blossoms = new List<Transform3D>();
        var stones = new List<Transform3D>();
        int step = terrain is Terrain.Forest or Terrain.Jungle ? 3 : 5;
        for (int i = 2; i < decorations.Count; i += step)
        {
            GroundArt.Decoration piece = decorations[i];
            if (HasFieldMesh(piece) || courtyard?.HasPoint(piece.Feet) == true || frontage?.HasPoint(piece.Feet) == true
                || onBypass?.Contains(piece.Feet) == true)
            {
                continue;
            }
            uint seed = TownGround.Hash((int)piece.Feet.X, (int)piece.Feet.Y, 806);
            float angle = seed % 41 * 0.153f;
            Vector2 centre = piece.Feet + Vector2.FromAngle(angle) * (3f + seed % 7);
            if (seed % 5 <= 1)
            {
                float bulk = 2.9f + seed % 5 * 0.95f;
                stones.Add(FieldTransform(centre, bulk * 0.13f, new Vector3(bulk, bulk * 0.52f, bulk * 0.81f), angle));
            }
            for (int clump = 0; clump < 3; clump++)
            {
                Vector2 feet = centre + Vector2.FromAngle(angle + clump * 2.41f) * (3.6f + clump * 1.4f);
                float height = 2.1f + ((seed + (uint)(clump * 7)) % 9) * 0.46f;
                stems.Add(FieldTransform(feet, 0f, new Vector3(height * 0.62f, height, height * 0.63f), angle + clump));
                if (seed % 4 == 0 && clump != 2)
                {
                    blossoms.Add(FieldTransform(feet + Vector2.FromAngle(angle + clump) * 0.75f, height * 0.78f,
                        new Vector3(1.6f, 1.05f, 1.5f), angle));
                }
            }
        }
        AddFieldInstances(CliffRock(sediment), stones);
        AddFieldInstances(GrassTuft(leaves), stems, castShadows: false);
        AddFieldInstances(FieldOrb(bloom), blossoms, castShadows: false);
    }

    private static ArrayMesh GrassTuft(string color)
    {
        var tuft = FieldSurface();
        tuft.SetMaterial(FieldMaterial(new Color(color)));
        for (int blade = 0; blade < 4; blade++)
        {
            float turn = blade * 2.4f;
            var facing = new Basis(Vector3.Up, turn);
            Vector3 left = facing * new Vector3(-0.135f, 0f, 0.06f);
            Vector3 right = facing * new Vector3(0.135f, 0f, 0.06f);
            Vector3 bend = facing * new Vector3(0.18f, 0.53f, -0.13f);
            Vector3 tip = facing * new Vector3(0.38f, 0.82f + blade * 0.058f, -0.23f);
            tuft.AddVertex(left);
            tuft.AddVertex(right);
            tuft.AddVertex(bend);
            tuft.AddVertex(bend);
            tuft.AddVertex(right);
            tuft.AddVertex(tip);
        }
        tuft.GenerateNormals();
        return tuft.Commit();
    }

    private void AddCascadeCurtain(SurfaceTool curtain, Vector2 lower, Vector2 flow, float height, float width,
        Node3D parent, float basin, float run, bool spray)
    {
        Vector2 across = flow.Orthogonal();
        Vector2 crest = lower - flow * run;
        for (int i = 0; i < 8; i++)
        {
            float start = i / 8f;
            float end = (i + 1) / 8f;
            Drop(start, end, 0f, 0.28f);
            Drop(start, end, 0.28f, 0.82f);
            Drop(start, end, 0.82f, 1f);
        }

        // Short, moving foam bands disperse on the receiving pool.
        if (spray)
        {
            AddFieldSurf(lower + flow * 3f, new Vector2(width * 0.82f, width * 0.6f), basin + 0.39f, parent);
            AddCascadeSpray(lower, across, flow, width, basin, parent);
        }

        void Drop(float u0, float u1, float v0, float v1)
        {
            Vertex(u0, v0);
            Vertex(u1, v0);
            Vertex(u0, v1);
            Vertex(u0, v1);
            Vertex(u1, v0);
            Vertex(u1, v1);
        }

        void Vertex(float u, float v)
        {
            float bow = v * v;
            float outline = 0.94f + 0.075f * Mathf.Cos(u * 31f) + 0.014f * Mathf.Sin(v * 10f);
            Vector2 at = crest.Lerp(lower, bow) + across * ((u - 0.5f) * width * (outline + v * 0.22f));
            curtain.SetNormal((Spatial(flow) + Vector3.Up * (0.12f + v * v * 0.55f)).Normalized());
            curtain.SetUV(new Vector2(u, v));
            curtain.AddVertex(Spatial(at, basin + Mathf.Lerp(height, 0.3f, v)));
        }
    }

    private void AddCascadeSpray(Vector2 plunge, Vector2 across, Vector2 flow, float width, float elevation, Node3D parent)
    {
        _cascadeSpray ??= new Shader { Code = CascadeSprayShader };
        var material = new ShaderMaterial { Shader = _cascadeSpray, RenderPriority = -2 };
        material.SetShaderParameter("downstream", Spatial(flow).Normalized());
        material.SetShaderParameter("bankside", Spatial(across).Normalized());
        float reach = width * 0.63f;
        material.SetShaderParameter("reach", reach);

        var transforms = new List<Transform3D>(25);
        for (int i = 0; i < 25; i++)
        {
            float sway = Mathf.Sin(i * 2.39996f);
            float scatter = 0.72f + Mathf.Abs(Mathf.Cos(i * 1.63f)) * 0.86f;
            Vector2 at = plunge + across * (sway * width * 0.38f) + flow * (i % 5 * 0.47f);
            transforms.Add(new Transform3D(Basis.Identity.ScaledLocal(new Vector3(scatter, scatter * 0.82f, scatter)),
                Spatial(at, elevation + 0.6f)));
        }
        MultiMeshInstance3D? spray = AddFieldInstances(new SphereMesh
        {
            Radius = 0.47f,
            Height = 0.94f,
            RadialSegments = 5,
            Rings = 3,
            Material = material,
        }, transforms, parent, castShadows: false);
        if (spray is not null)
        {
            spray.ExtraCullMargin = reach + 10f;
        }
        AddCascadeMist(plunge, flow, width, elevation, parent, material);
    }

    private void AddCascadeMist(Vector2 plunge, Vector2 flow, float width, float elevation, Node3D parent, ShaderMaterial spray)
    {
        _cascadeMistFade ??= new GradientTexture1D
        {
            Gradient = new Gradient
            {
                Offsets = new[] { 0f, 0.20f, 0.51f, 1f },
                Colors = new[] { new Color(1f, 1f, 1f, 0f), new Color(1f, 1f, 1f, 0.38f),
                    new Color(1f, 1f, 1f, 0.24f), new Color(1f, 1f, 1f, 0f) },
            },
        };
        _cascadeMistMesh ??= new SphereMesh
        {
            Radius = 0.5f, Height = 1f, RadialSegments = 6, Rings = 2,
            Material = new ShaderMaterial { Shader = new Shader { Code = CascadeMistShader }, RenderPriority = -1 },
        };
        var source = new GpuParticles3D
        {
            Name = "CascadeVapour",
            Amount = 18,
            Lifetime = 1.4,
            FixedFps = 30,
            LocalCoords = true,
            UseFixedSeed = true,
            Seed = TownGround.Hash((int)plunge.X, (int)plunge.Y, 5939),
            Transform = new Transform3D(Basis.LookingAt(Spatial(flow).Normalized()), Spatial(plunge + flow * 1.2f, elevation + 0.7f)),
            VisibilityAabb = new Aabb(new Vector3(-width * 0.70f, -2f, -width * 0.92f), new Vector3(width * 1.4f, 18f, width * 1.2f)),
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
            DrawPass1 = _cascadeMistMesh,
            ProcessMaterial = new ParticleProcessMaterial
            {
                EmissionShape = ParticleProcessMaterial.EmissionShapeEnum.Box,
                EmissionBoxExtents = new Vector3(width * 0.32f, 0.25f, 1.1f),
                Direction = new Vector3(0f, 0.66f, -0.75f),
                Spread = 28f,
                InitialVelocityMin = 4.0f,
                InitialVelocityMax = 9.4f,
                Gravity = new Vector3(0f, -2.0f, 0f),
                UseScale3D = true,
                Scale3DMin = new Vector3(2.0f, 0.78f, 1.2f),
                Scale3DMax = new Vector3(8.6f, 3.2f, 4.9f),
                UseRotation3D = true,
                Rotation3DMin = new Vector3(-14f, -60f, -24f),
                Rotation3DMax = new Vector3(17f, 60f, 24f),
                ColorRamp = _cascadeMistFade,
            },
            Emitting = false,
        };
        parent.AddChild(source);
        _cascadeMist.Add((source, spray));
        _cascadeMotion = null;
    }

    private void UpdateCascadeMist()
    {
        bool moving = !UiFx.Still && !GameOptions.LowGraphics;
        if (_cascadeMotion == moving)
        {
            return;
        }
        _cascadeMotion = moving;
        foreach (var (vapour, spray) in _cascadeMist)
        {
            vapour.Emitting = moving;
            vapour.Visible = moving;
            spray.SetShaderParameter("motion", moving ? 1f : 0f);
        }
    }

    internal void AddFieldSurf(Vector2 centre, Vector2 radius, float level = 0.265f, Node3D? parent = null, bool coast = false)
    {
        var surface = FieldSurface();
        const int segments = 96;
        for (int i = 0; i < segments; i++)
        {
            float u = i / (float)segments;
            float next = (i + 1) / (float)segments;
            Vertex(u, 0f);
            Vertex(next, 0f);
            Vertex(u, 1f);
            Vertex(u, 1f);
            Vertex(next, 0f);
            Vertex(next, 1f);
        }
        ShaderMaterial material;
        if (coast)
        {
            material = CoastalSurfMaterial();
        }
        else
        {
            _surfShader ??= new Shader { Code = SurfShader };
            material = new ShaderMaterial { Shader = _surfShader };
        }
        AddFieldSurface(surface, material, parent);

        void Vertex(float along, float depth)
        {
            Vector2 direction = Vector2.FromAngle(along * Mathf.Tau);
            Vector2 inset = (Vector2.One * Mathf.Lerp(15f, 1f, depth)).Min(radius * 0.2f);
            Vector2 at = centre + direction * (radius - inset);
            surface.SetNormal(Vector3.Up);
            surface.SetUV(new Vector2(along, depth));
            surface.AddVertex(Spatial(at, level));
        }
    }

    internal void AddMountainRidge(Vector2 start, float span, bool foreground)
    {
        var slate = new List<Transform3D>();
        var ledges = new List<Transform3D>();
        var scree = new List<Transform3D>();
        for (int i = 0; i <= (int)(span / 33f); i++)
        {
            float x = i * 33f;
            float inlay = 8f * Mathf.Sin(i * 1.85f);
            float height = (foreground ? 23f : 67f) * (0.67f + 0.36f * Mathf.Sin(i * 0.87f + 0.55f));
            Vector2 feet = start + new Vector2(x, inlay);
            slate.Add(FieldTransform(feet, height * 0.32f, new Vector3(61f, height, foreground ? 42f : 91f), inlay * 0.08f));
            ledges.Add(FieldTransform(feet + new Vector2(-8f, 8f), height * 0.56f, new Vector3(48f, height * 0.55f, 48f), 0.61f));
            scree.Add(FieldTransform(feet + new Vector2(10f, 22f), 0.6f, new Vector3(14f, 10f, 13f), -0.19f * i));
        }
        AddFieldInstances(CliffRock("#575568"), slate);
        AddFieldInstances(CliffRock("#837986"), ledges);
        AddFieldInstances(CliffRock("#807a71"), scree);
    }

    internal void AddCoastalHeadland(Vector2 centre, Vector2 radii, Vector2 inland, bool onWay,
        IReadOnlyCollection<Vector2> berths)
    {
        var stacks = new List<Transform3D>();
        for (int i = 0; i < 13; i++)
        {
            float angle = inland.Angle() + (i - 6f) * 0.112f;
            float shape = 0.5f + 0.5f * Mathf.Sin(i * 2.13f);
            float height = 12f + shape * shape * 34f;
            Vector2 radial = Vector2.FromAngle(angle);
            Vector2 at = centre + radial * radii * (0.79f + 0.10f * shape);
            if (NearBerth(at, 45f))
            {
                continue;
            }

            Vector2 seam = (radial.Orthogonal() * radii).Normalized();
            float yaw = -Mathf.Atan2(seam.Y * DepthScale, seam.X) + 0.36f * Mathf.Sin(i * 2.7f);
            stacks.Add(FieldTransform(at, height * 0.31f,
                new Vector3(26f + height * 0.40f, height * 1.12f, 22f + shape * 8f), yaw));
        }
        if (stacks.Count > 0)
        {
            AddFieldInstances(_coastalStack ??= BuildCoastalStack(), stacks);
        }

        if (onWay && radii.X > 500f)
        {
            PlaceArch(CoastalWestArchBend, 1f);
            PlaceArch(CoastalEastArchBend, 0.86f);
            AddCoastalShelf(centre, radii, inland, berths);
            AddCoastalMistBank(centre, radii, inland);
        }
        else if (radii.X >= 190f)
        {
            PlaceArch(0.27f, 0.78f);
        }

        bool NearBerth(Vector2 at, float clearance) =>
            berths.Any(berth => berth.DistanceSquaredTo(at) < clearance * clearance);

        void PlaceArch(float bend, float scale)
        {
            Vector2 direction = Vector2.FromAngle(inland.Angle() + bend);
            Vector2 baseAt = centre + direction * radii * CoastalArchWaterline;
            if (NearBerth(baseAt, 73f * scale))
            {
                return;
            }
            Vector2 tangent = (direction.Orthogonal() * radii).Normalized();
            AddSeaArch(baseAt, tangent, scale);
        }
    }

    internal Node3D AddCascadeLandmark(Vector2 feet)
    {
        var landmark = new Node3D { Visible = false };
        _fortifications.AddChild(landmark);
        float ground = GroundSpatial(feet).Y;
        var wall = new List<Transform3D>();
        var shelves = new List<Transform3D>();
        var moss = new List<Transform3D>();
        var plunges = FieldSurface();
        var channels = FieldSurface();
        // Three plunges connected by shallow channels cut into the rock shelves.
        var tiers = new (float X, float Y, float Base, float Fall, float Width, float Run, bool Spray)[]
        {
            ( 0f, -3f,  0.25f, 15f, 37f, 13f, true),
            (-2f,-10f, 13.80f,  6f, 32f,  7f, false),
            (-4f,-17f, 18.40f,  5f, 30f,  7f, false),
            (-4f,-23f, 22.50f, 14f, 31f, 13f, true),
            ( 0f,-31f, 35.20f,  6f, 27f,  7f, false),
            ( 2f,-38f, 40.10f,  5f, 26f,  7f, false),
            ( 4f,-44f, 44.30f, 14f, 25f, 12f, true),
            ( 5f,-52f, 57.20f,  6f, 21f,  7f, false),
            ( 3f,-59f, 62.00f,  5f, 19f,  7f, false),
        };
        foreach (var tier in tiers)
        {
            Vector2 at = feet + new Vector2(tier.X, tier.Y);
            float basin = ground + tier.Base;
            Vector2 crest = at - Vector2.Down * tier.Run;
            AddShelfRock(wall, crest - Vector2.Down * (tier.Run * 0.62f), basin + tier.Fall * 0.34f,
                new Vector3(tier.Width * 1.41f, tier.Fall * 1.34f, tier.Run * 1.25f), -0.18f);
            AddShelfRock(shelves, crest - new Vector2(-2.1f, tier.Run * 0.57f), basin + tier.Fall * 0.85f,
                new Vector3(tier.Width * 1.15f, Mathf.Min(8.4f, tier.Fall * 0.63f), tier.Run * 1.07f), 0.12f);
            if (tier.Spray)
            {
                for (int side = -1; side <= 1; side += 2)
                {
                    float asymmetry = side > 0 ? 1.21f : 0.88f;
                    Vector2 flank = new(crest.X + side * tier.Width * 0.60f, crest.Y - 2.7f);
                    AddShelfRock(wall, flank, basin + tier.Fall * 0.31f,
                        new Vector3(tier.Width * 0.53f, tier.Fall * asymmetry, 24f), side * 0.36f);
                    AddShelfRock(moss, flank + new Vector2(side * 3.6f, 4.7f), basin + tier.Fall * 0.55f,
                        new Vector3(tier.Width * 0.34f, 3.4f, 12f), side * 0.67f);
                }
            }
            if (tier.Base > 1f)
            {
                AddShelfRock(shelves, at + Vector2.Down * 2.4f, basin - 2.3f,
                    new Vector3(tier.Width * 1.16f, 5.0f, 9.6f), tier.X * 0.062f);
            }
            // Keep the ledges visible beside the smaller flows. Alternate the cut across the rock face.
            float channelWidth = tier.Width * (tier.Spray ? 0.82f : 0.56f);
            float channelOffset = tier.Spray ? 0f : Mathf.Sin(tier.Y * 0.31f) * tier.Width * 0.13f;
            Vector2 channel = at + new Vector2(channelOffset, 0f);
            if (tier.Spray && tier.Base > 1f)
            {
                AddCascadePool(channel + Vector2.Down * 2.8f, new Vector2(channelWidth * 0.55f, 5.8f),
                    basin + 0.11f, isLower: false);
            }
            AddCascadeCurtain(tier.Spray ? plunges : channels, channel, Vector2.Down, tier.Fall, channelWidth,
                landmark, basin, tier.Run, tier.Spray);
        }
        // The curtains are opaque cutouts. Each flow type can share a mesh and keep its original shading.
        AddCurtains(plunges, strength: 1f);
        AddCurtains(channels, strength: 0.2f);
        // Anchor the stepped watercourse against a continuous, uneven rock face.
        AddShelfRock(wall, feet + new Vector2(22f, -26f), ground + 9f, new Vector3(24f, 28f, 37f), -0.27f);
        AddShelfRock(wall, feet + new Vector2(20f, -45f), ground + 25f, new Vector3(23f, 40f, 35f), 0.21f);
        AddShelfRock(wall, feet + new Vector2(-19f, -41f), ground + 18f, new Vector3(21f, 34f, 32f), -0.39f);
        AddShelfRock(wall, feet + new Vector2(-14f, -62f), ground + 38f, new Vector3(22f, 39f, 27f), 0.29f);
        AddShelfRock(shelves, feet + new Vector2(16f, -36f), ground + 34f, new Vector3(14f, 5f, 20f), -0.33f);
        AddShelfRock(moss, feet + new Vector2(-14f, -19f), ground + 15f, new Vector3(15f, 3f, 19f), 0.48f);
        Vector2 pool = feet + new Vector2(3f, 0f);
        var sedges = new List<Transform3D>(4);
        foreach (var (angle, size) in new[] { (0.06f, 4.1f), (0.48f, 6.8f), (1.32f, 3.9f), (1.69f, 5.6f) })
        {
            Vector2 bank = pool + PoolEdge(angle, new Vector2(30f, 17f));
            AddShelfRock(shelves, bank, Mathf.Max(ground + 0.12f, GroundSpatial(bank).Y),
                new Vector3(size * 1.65f, size * 0.84f, size), -angle);
            Vector2 root = bank + Vector2.FromAngle(angle) * 3.7f;
            sedges.Add(FieldTransform(root, 0.05f, new Vector3(size * 0.65f, size, size), angle));
        }
        AddFieldInstances(CliffRock("#565e5a", damp: true), wall, landmark);
        AddFieldInstances(CliffRock("#758077", damp: true), shelves, landmark);
        AddFieldInstances(CliffRock("#58714e", damp: true), moss, landmark);
        AddFieldInstances(GrassTuft("#768446"), sedges, landmark, castShadows: false);
        AddCascadePool(pool, new Vector2(29f, 17f), ground + 0.30f, isLower: true);
        return landmark;

        void AddCurtains(SurfaceTool surface, float strength)
        {
            _cascadeShader ??= new Shader { Code = CascadeShader };
            var water = new ShaderMaterial { Shader = _cascadeShader };
            water.SetShaderParameter("plunge", strength);
            surface.Index();
            AddFieldSurface(surface, water, landmark);
        }

        void AddCascadePool(Vector2 centre, Vector2 size, float elevation, bool isLower)
        {
            var waterSurface = FieldSurface();
            var banks = FieldSurface();
            const int sides = 28;
            for (int i = 0; i < sides; i++)
            {
                float angle0 = i * Mathf.Tau / sides;
                float angle1 = (i + 1) * Mathf.Tau / sides;
                Vector2 first = PoolEdge(angle0, size);
                Vector2 last = PoolEdge(angle1, size);
                Vertex(waterSurface, centre + first, 0f, elevation);
                Vertex(waterSurface, centre + last, 0f, elevation);
                Vertex(waterSurface, centre, 1f, elevation);
                if (isLower)
                {
                    Vector2 padding = new(2.9f, 1.4f);
                    Vertex(banks, centre + PoolEdge(angle0, size + padding), 0f, elevation - 0.17f);
                    Vertex(banks, centre + PoolEdge(angle1, size + padding), 0f, elevation - 0.17f);
                    Vertex(banks, centre, 1f, elevation - 0.17f);
                }
            }
            if (isLower)
            {
                AddFieldSurface(banks, FieldMaterial(new Color("#505b49")), landmark);
            }
            AddFieldSurface(waterSurface, WaterMaterial(new Color("#3b7674"), hasShore: true), landmark);
        }

        static Vector2 PoolEdge(float angle, Vector2 size) => Vector2.FromAngle(angle)
            * size * (1f + Mathf.Sin(angle * 3f + 0.38f) * 0.07f + Mathf.Cos(angle * 5f) * 0.032f);

        static void Vertex(SurfaceTool mesh, Vector2 at, float distance, float height)
        {
            mesh.SetColor(new Color(distance, 0f, 0f));
            FieldVertex(mesh, at, height);
        }

        static void AddShelfRock(List<Transform3D> batch, Vector2 at, float height, Vector3 size, float turn) =>
            batch.Add(new Transform3D(new Basis(Vector3.Up, turn).ScaledLocal(size), Spatial(at, height)));
    }

    // Enclose the transformed vertices at every mouth bearing. The farthest
    // point is on the upper accent stone at (-6, 29, -25), 40.41 XZ units out.
    internal const float CaveRockRadius = 41f;

    internal Node3D AddFieldCave(Vector2 feet, Vector2 outward, string kind, uint seed, bool keepMouthInView = false)
    {
        float yaw = Mathf.Atan2(outward.X, outward.Y * DepthScale);
        if (keepMouthInView)
        {
            float viewAngle = Mathf.DegToRad(_baseCameraYaw);
            const float sideAngle = Mathf.Pi / 4f;
            yaw = viewAngle + Mathf.Clamp(Mathf.AngleDifference(viewAngle, yaw), -sideAngle, sideAngle);
        }
        var cave = new Node3D { Position = GroundSpatial(feet), Rotation = Vector3.Up * yaw, Visible = false };
        _fortifications.AddChild(cave);

        ArrayMesh stone = CliffRock("#555c58");
        ArrayMesh accent = CliffRock("#777c64");
        Rock(stone, new Vector3(0f, 28f, -17f), new Vector3(53f, 19f, 35f), 0.16f);
        Rock(accent, new Vector3(-6f, 29f, -25f), new Vector3(45f, 15f, 24f), -0.24f);
        Rock(stone, new Vector3(-20f, 8f, -10f), new Vector3(19f, 26f, 26f), -0.35f);
        Rock(accent, new Vector3(19f, 8f, -9f), new Vector3(18f, 25f, 28f), 0.20f);
        Rock(stone, new Vector3(22f, 2f, 5f), new Vector3(16f, 9f, 18f), -0.55f);
        AddCavePortal(cave, kind, seed);

        ArrayMesh scree = CliffRock("#6f705d");
        var moss = new SphereMesh
        {
            Radius = 0.5f, Height = 1f, Rings = 2, RadialSegments = 6,
            Material = FieldMaterial(new Color("#5e653c")),
        };
        for (int i = 0; i < 5; i++)
        {
            float x = i * 10f - 20f;
            Rock(scree, new Vector3(x, 0.4f, 8f + i % 2 * 5f), new Vector3(8.2f, 0.9f, 6f), i * 0.36f);
            float edge = Mathf.Sign(x) * (14f + i % 2 * 3f);
            if (edge != 0f)
            {
                Rock(moss, new Vector3(edge, 2.2f + i % 2, 6f - i), new Vector3(5.5f, 2.8f, 4.8f), i * 0.52f);
            }
        }
        return cave;

        void Rock(Mesh mesh, Vector3 at, Vector3 size, float yaw) =>
            cave.AddChild(new MeshInstance3D { Mesh = mesh, Position = at, Rotation = new Vector3(0, yaw, 0), Scale = size });
    }

    private ArrayMesh CliffRock(string color, bool damp = false)
    {
        damp |= _fieldBiome is Terrain.River or Terrain.Jungle;
        var key = (_fieldBiome, color, damp);
        if (_cliffMeshes.TryGetValue(key, out ArrayMesh? mesh))
        {
            return mesh;
        }

        const int edges = 7;
        ShaderMaterial material = CliffMaterial(color, damp);
        var surface = FieldSurface();
        surface.SetSmoothGroup(uint.MaxValue);
        for (int i = 0; i < edges; i++)
        {
            Vector3 a = RockVertex(i, -0.5f, 0.83f);
            Vector3 b = RockVertex(i + 1, -0.5f, 0.83f);
            Vector3 c = RockVertex(i, 0.13f, 1f);
            Vector3 d = RockVertex(i + 1, 0.13f, 1f);
            Vector3 e = RockVertex(i, 0.48f, 0.72f);
            Vector3 f = RockVertex(i + 1, 0.48f, 0.72f);
            Triangle(a, c, b);
            Triangle(b, c, d);
            Triangle(c, e, d);
            Triangle(d, e, f);
            Triangle(new Vector3(-0.14f, 0.58f, 0.06f), e, f);
        }

        surface.GenerateNormals();
        mesh = FinishFieldSurface(surface, material);
        _cliffMeshes.Add(key, mesh);
        return mesh;

        static Vector3 RockVertex(int i, float height, float radius)
        {
            float angle = (i % edges) * Mathf.Tau / edges;
            float reach = radius * (0.46f + 0.042f * Mathf.Sin(angle * 3f));
            return new Vector3(Mathf.Cos(angle) * reach - height * 0.24f,
                height + 0.065f * Mathf.Sin(angle * 2f), Mathf.Sin(angle) * reach + height * 0.11f);
        }

        void Triangle(Vector3 a, Vector3 b, Vector3 c)
        {
            surface.AddVertex(a);
            surface.AddVertex(b);
            surface.AddVertex(c);
        }
    }

    private ShaderMaterial CliffMaterial(string color, bool damp)
    {
        _cliffShader ??= new Shader { Code = CliffShader };
        var material = new ShaderMaterial { Shader = _cliffShader };
        material.SetShaderParameter("stone", new Color(color));
        material.SetShaderParameter("weathered_slate", _fieldBiome == Terrain.Mountain);
        Texture2D? moss = damp ? MossstoneAlbedo() : null;
        Texture2D? layers = _fieldBiome == Terrain.Hills ? MaterialTile(TerrainMaterial.PaintedLayers) : null;
        if ((moss ?? layers ?? FieldRockAlbedo()) is { } albedo)
        {
            material.SetShaderParameter("rock_albedo", albedo);
            material.SetShaderParameter("textured", true);
            material.SetShaderParameter("texture_weight", moss is null ? 0.72f : 0.62f);
        }
        return material;
    }

    private Texture2D? _mossstoneAlbedo;
    private bool _mossstoneChecked;

    private Texture2D? MossstoneAlbedo()
    {
        if (!_mossstoneChecked)
        {
            _mossstoneChecked = true;
            _mossstoneAlbedo = AtmosphereImage("mossstone-polyhaven-512.jpg", mipmaps: true);
        }
        return _mossstoneAlbedo;
    }

    private static Color FieldGroundGrade(Terrain terrain) => terrain switch
    {
        Terrain.Mountain => new Color(0.80f, 0.85f, 0.85f),
        Terrain.River => new Color(0.82f, 0.92f, 0.89f),
        Terrain.Coast => new Color(0.77f, 0.79f, 0.81f),
        Terrain.Forest => new Color(0.91f, 0.98f, 0.91f),
        Terrain.Jungle => new Color(0.84f, 0.96f, 0.94f),
        Terrain.Desert => new Color(0.83f, 0.82f, 0.80f),
        Terrain.Steppe => new Color(0.94f, 0.90f, 0.81f),
        _ => Colors.White,
    };
}
