using Godot;
using Hanul.Sim.Content;

namespace Hanul.Client.Campaign;

internal sealed partial class TownSpatialView
{
    private const string CascadeShader = """
        shader_type spatial;
        render_mode cull_disabled, diffuse_lambert, specular_disabled;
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
            if (edge < jagged) {
                discard;
            }

            float along = at.x + 0.012 * sin(at.y * 5.0 + TIME * 0.65);
            float curtains = cascade_noise(vec2(along * 23.0, at.y * 2.5));
            float foam = cascade_noise(vec2(along * 37.0, current * 16.0));
            float bubbles = cascade_noise(vec2(along * 19.0, current * 29.0));
            float streak = curtains * 0.54 + foam * 0.30 + bubbles * 0.16;
            float stroke = clamp(fwidth(streak), 0.035, 0.32);
            float detail = 1.0 - smoothstep(0.21, 0.92, length(fwidth(at * vec2(25.0, 31.0))));
            float crest = smoothstep(0.32 - stroke, 0.69 + stroke, streak);
            float foot = smoothstep(0.61, 1.0, at.y);
            float sides = 1.0 - smoothstep(jagged + 0.01, 0.19, edge);
            float aeration = clamp(0.28 + crest * 0.64 * detail + foot * 0.21 + sides * 0.06, 0.0, 1.0);
            vec3 hue = mix(vec3(0.23, 0.38, 0.40), vec3(0.84, 0.88, 0.81), aeration);
            ALBEDO = hue;
            EMISSION = hue * (0.085 + foot * 0.055);
        }
        """;

    private const string CascadeSprayShader = """
        shader_type spatial;
        render_mode world_vertex_coords, unshaded, blend_mix, depth_draw_never;
        uniform vec3 downstream;
        uniform vec3 bankside;
        uniform float reach;
        varying float strength;

        void vertex() {
            vec3 source = MODEL_MATRIX[3].xyz;
            float seed = fract(sin(dot(source.xz, vec2(127.1, 311.7))) * 19283.57);
            float age = fract(TIME * (0.52 + seed * 0.23) + seed * 11.31 + source.z * 0.037);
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
        uniform sampler2D rock_albedo : source_color, filter_linear, repeat_enable;
        uniform bool textured;
        varying vec3 profile;
        varying vec3 profile_normal;

        void vertex() {
            profile = VERTEX;
            profile_normal = NORMAL;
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
                rock = mix(rock, texture_tone, 0.72);
            }
            ALBEDO = rock * mix(1.0, bedding * (0.87 + 0.22 * grain), 0.44);
            ROUGHNESS = 0.93;
        }
        """;

    private Shader? _cliffShader;
    private readonly Dictionary<(Terrain Biome, string Color), ArrayMesh> _cliffMeshes = new();
    private Shader? _cascadeShader;
    private Shader? _surfShader;
    internal void AddTerrainDetails(Terrain terrain, IReadOnlyList<GroundArt.Decoration> decorations)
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
            if (HasFieldMesh(piece))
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

    internal void AddFieldCascade(Vector2 lower, Vector2 flow, float height, float width, Node3D? parent = null,
        float? waterLevel = null, bool rockFace = true)
    {
        Vector2 across = flow.Orthogonal();
        Vector2 crest = lower - flow * 17f;
        float basin = waterLevel ?? GroundSpatial(lower).Y;
        if (rockFace)
        {
            ArrayMesh stone = CliffRock("#565a66");
            var boulders = new List<Transform3D>();
            for (int i = -2; i <= 2; i++)
            {
                Vector2 rock = crest + across * (i * width * 0.31f);
                float level = height * (0.43f + 0.07f * Mathf.Cos(i * 1.57f));
                Vector2 foot = rock - flow * 5f;
                var shape = new Basis(Vector3.Up, i * 0.52f)
                    .ScaledLocal(new Vector3(width * 0.65f, height * (0.95f + 0.06f * i), 35f));
                boulders.Add(new Transform3D(shape, Spatial(foot, basin + level * 0.71f)));
            }
            AddFieldInstances(stone, boulders, parent);
        }

        _cascadeShader ??= new Shader { Code = CascadeShader };
        var curtain = FieldSurface();
        for (int i = 0; i < 8; i++)
        {
            float start = i / 8f;
            float end = (i + 1) / 8f;
            Drop(start, end, 0f, 0.28f);
            Drop(start, end, 0.28f, 0.82f);
            Drop(start, end, 0.82f, 1f);
        }
        AddFieldSurface(curtain, new ShaderMaterial { Shader = _cascadeShader }, parent);

        // Short, moving foam bands disperse on the receiving pool.
        AddFieldSurf(lower + flow * 3f, new Vector2(width * 0.82f, width * 0.6f), basin + 0.39f, parent);
        AddCascadeSpray(lower, across, flow, width, basin, parent);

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

    private void AddCascadeSpray(Vector2 plunge, Vector2 across, Vector2 flow, float width, float elevation, Node3D? parent)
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
    }

    internal void AddFieldSurf(Vector2 centre, Vector2 radius, float level = 0.265f, Node3D? parent = null)
    {
        _surfShader ??= new Shader { Code = SurfShader };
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
        AddFieldSurface(surface, new ShaderMaterial { Shader = _surfShader }, parent);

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
        var ledges = new List<Transform3D>();
        for (int i = 0; i < 13; i++)
        {
            float angle = inland.Angle() + (i - 6f) * 0.112f;
            float shape = 0.5f + 0.5f * Mathf.Sin(i * 2.13f);
            float height = 12f + shape * shape * 34f;
            Vector2 at = centre + Vector2.FromAngle(angle) * radii * (0.77f + 0.12f * shape);
            if (NearBerth(at, 45f))
            {
                continue;
            }
            stacks.Add(FieldTransform(at, height * 0.28f, new Vector3(25f + height * 0.42f, height, 27f), i * 0.49f));
            ledges.Add(FieldTransform(at + new Vector2(5f, 2f), height * 0.65f, new Vector3(19f, height * 0.42f, 18f), -i));
        }
        AddFieldInstances(CliffRock("#8e8490"), stacks);
        AddFieldInstances(CliffRock("#b9a998"), ledges);

        if (onWay && radii.X > 500f)
        {
            PlaceArch(-0.53f, 1f);
            PlaceArch(0.58f, 0.86f);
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
            Vector2 baseAt = centre + direction * radii * 0.88f;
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
        var tiers = new (Vector2 At, float Basin, float Fall, float Width)[]
        {
            (feet + new Vector2(0f, -4f), ground + 0.25f, 24f, 39f),
            (feet + new Vector2(-4f, -24f), ground + 19f, 24f, 31f),
            (feet + new Vector2(3f, -43f), ground + 38f, 25f, 25f),
        };
        foreach (var tier in tiers)
        {
            Vector2 crest = tier.At - Vector2.Down * 17f;
            AddShelfRock(wall, crest - new Vector2(0f, 13f), tier.Basin + tier.Fall * 0.37f,
                new Vector3(tier.Width * 1.41f, tier.Fall * 1.07f, 19f), -0.18f);
            AddShelfRock(shelves, crest - new Vector2(-2.1f, 11f), tier.Basin + tier.Fall * 0.89f,
                new Vector3(tier.Width * 1.15f, 9.2f, 17f), 0.12f);
            for (int side = -1; side <= 1; side += 2)
            {
                float asymmetry = side > 0 ? 1.08f : 0.88f;
                Vector2 foot = new(crest.X + side * tier.Width * 0.59f, crest.Y - 4f);
                AddShelfRock(wall, foot, tier.Basin + tier.Fall * 0.38f,
                    new Vector3(tier.Width * 0.47f, tier.Fall * asymmetry, 32f), side * 0.36f);
                AddShelfRock(moss, foot + new Vector2(side * 4.7f, 7.7f), tier.Basin + tier.Fall * 0.52f,
                    new Vector3(tier.Width * 0.34f, 4.2f, 13f), side * 0.67f);
            }
            if (tier.Basin > ground + 1f)
            {
                AddShelfRock(shelves, tier.At + Vector2.Down * 3.1f, tier.Basin - 4.1f,
                    new Vector3(tier.Width * 1.24f, 8.1f, 16f), tier.At.X * 0.008f);
            }
            AddCascadePool(tier.At + Vector2.Down * 4.2f, new Vector2(tier.Width * 0.53f, 6.4f),
                tier.Basin + 0.11f, isLower: false);
            AddFieldCascade(tier.At, Vector2.Down, tier.Fall, tier.Width, landmark, tier.Basin, rockFace: false);
        }
        AddFieldInstances(CliffRock("#565e5a"), wall, landmark);
        AddFieldInstances(CliffRock("#758077"), shelves, landmark);
        AddFieldInstances(CliffRock("#58714e"), moss, landmark);
        AddCascadePool(feet + new Vector2(3f, 0f), new Vector2(29f, 17f), ground + 0.30f, isLower: true);
        return landmark;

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

    internal Node3D AddFieldCave(Vector2 feet, Vector2 outward, bool keepMouthInView = false)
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
        var black = new StandardMaterial3D { AlbedoColor = new Color("#151c1e"),
            ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded };
        var recess = new SphereMesh { Radius = 0.5f, Height = 1f, RadialSegments = 9, Rings = 5, Material = black };
        Rock(recess, new Vector3(0f, 6f, -8f), new Vector3(29f, 27f, 13f), 0f);
        Rock(stone, new Vector3(0f, 23f, -13f), new Vector3(54f, 23f, 39f), 0.16f);
        Rock(accent, new Vector3(-6f, 28f, -22f), new Vector3(44f, 15f, 24f), -0.24f);
        Rock(stone, new Vector3(-18f, 8f, -7f), new Vector3(21f, 28f, 30f), -0.35f);
        Rock(accent, new Vector3(16f, 8f, -6f), new Vector3(18f, 25f, 30f), 0.20f);
        Rock(stone, new Vector3(22f, 2f, 5f), new Vector3(16f, 9f, 18f), -0.55f);
        for (int i = 0; i < 7; i++)
        {
            float angle = i * Mathf.Pi / 6f;
            Vector3 point = new(Mathf.Cos(angle) * 14.2f, 4.5f + Mathf.Sin(angle) * 13.1f, -1.8f);
            Rock(i % 4 == 1 ? accent : stone, point, new Vector3(10f, 11f, 12f), angle + i * 0.27f);
        }

        var scree = new BoxMesh { Size = Vector3.One, Material = FieldMaterial(new Color("#6f705d")) };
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

    private ArrayMesh CliffRock(string color)
    {
        var key = (_fieldBiome, color);
        if (_cliffMeshes.TryGetValue(key, out ArrayMesh? mesh))
        {
            return mesh;
        }

        const int edges = 7;
        _cliffShader ??= new Shader { Code = CliffShader };
        var material = new ShaderMaterial { Shader = _cliffShader };
        material.SetShaderParameter("stone", new Color(color));
        if (FieldRockAlbedo() is { } albedo)
        {
            material.SetShaderParameter("rock_albedo", albedo);
            material.SetShaderParameter("textured", true);
        }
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
