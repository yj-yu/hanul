using Godot;
using Hanul.Sim.Campaign;
using Hanul.Sim.Content;

namespace Hanul.Client.Campaign;

/// <summary>Spatial presentation of a town's existing ground coordinates and pixel atlas.</summary>
internal sealed partial class TownSpatialView : Node2D
{
    private const float Tilt = 45f;
    private const float Azimuth = 28f;
    internal static bool HasDisplay => DisplayServer.GetName() != "headless";
    internal static bool ExplorationEnabled => HasDisplay && !OS.GetCmdlineUserArgs().Contains("--flat-exploration");

    // Measure the foreground on the sprite's own plane. The same ordered edge on
    // every layer keeps overlapping eaves, branches and leaves from filling it in.
    private const string StreetSightShader = """
        #ifdef STREET_VIEW
        uniform vec4 street_hero = vec4(0.0);
        uniform vec4 street_guest = vec4(0.0);
        uniform vec4 street_cart = vec4(0.0);
        float street_cover(vec4 target, vec3 point, mat4 view, vec2 aspect) {
            vec3 focus = (view * vec4(target.xyz, 1.0)).xyz;
            if (target.w < 0.5 || focus.z > -1.0 || point.z <= focus.z + 0.08) return 0.0;
            vec2 gap = point.xy * (focus.z / min(-0.1, point.z)) - focus.xy;
            return 1.0 - smoothstep(target.w * 0.7, target.w, length(gap * aspect));
        }

        bool street_cut(vec3 point, mat4 view, vec2 pixel, vec2 aspect) {
            if (street_hero.w <= 0.0) return false;
            float cover = street_cover(street_hero, point, view, aspect);
            if (street_guest.w > 0.0) cover = max(cover, street_cover(street_guest, point, view, aspect));
            if (street_cart.w > 0.0) cover = max(cover, street_cover(street_cart, point, view, aspect));
            if (cover <= 0.0) return false;
            vec2 cell = mod(floor(pixel), vec2(2.0));
            float edge = (mod(cell.x + cell.y, 2.0) * 2.0 + cell.y + 0.5) * 0.25;
            return cover >= edge;
        }
        #endif
        """;

    // Keep a single set of compiled surface programs across journeys, returns
    // and rebuilt campaign scenes. Materials and their uniforms stay local.
    private static readonly Lazy<Shader> StreetWalls = new(() => new Shader { Code = "#define STREET_VIEW\n" + WallShader });

    private const string WallShader = """
        shader_type spatial;
        render_mode diffuse_toon, specular_disabled;
        uniform vec4 base_color : source_color;
        uniform vec2 pitch = vec2(8.0, 4.0);
        uniform bool stagger = true;
        uniform float joint_width = 0.8;
        uniform sampler2D pixel_stone : filter_linear_mipmap_anisotropic, repeat_enable;
        uniform bool textured_stone = false;
        uniform bool has_wall_paint = false;
        uniform sampler2D wall_paint : filter_linear_mipmap, repeat_enable;
        uniform vec2 wall_paint_span;
        uniform float wall_paint_mid;
        uniform float wall_paint_strength;
        uniform bool weathered_tile = false;
        #ifdef ROOM_FITTINGS
        const bool roof_surface = false;
        const bool continuous_roof = false;
        const float roof_joint_shade = 0.64;
        #else
        uniform bool roof_surface = false;
        uniform bool vary_roof_pigment = false;
        uniform bool continuous_roof = false;
        uniform bool painted_roof = false;
        uniform bool reed_courses = false;
        uniform bool round_glaze = false;
        uniform sampler2D roof_detail : source_color, filter_linear_mipmap_anisotropic, repeat_disable;
        uniform vec2 roof_detail_span = vec2(94.0, 103.0);
        uniform float roof_joint_shade = 0.64;
        uniform float roof_snow;
        uniform float roof_wetness;
        uniform bool quay_wall = false;
        uniform float quay_waterline;
        #endif
        #ifdef STREET_VIEW
        uniform sampler2D lamp_map : filter_linear, repeat_disable;
        uniform vec2 lamp_scale;
        uniform vec4 gate_frame = vec4(0.0);
        uniform vec2 roof_key = vec2(-1.1, -0.94);
        uniform bool terrace_roof;
        varying vec2 terrace_coord;
        varying vec2 terrace_extent;
        uniform bool street_lit;
        #endif
        """ + "\n" + StreetSightShader + "\n" + """
        varying vec3 position_px;
        varying vec3 face;
        #ifndef ROOM_FITTINGS
        varying float roof_slope;
        varying vec2 roof_local;
        varying float pigment_mix;
        """ + "\n" + PaintedPixelSampling + """

        #endif
        void vertex() {
            position_px = (MODEL_MATRIX * vec4(VERTEX, 1.0)).xyz;
            face = abs(NORMAL);
            #ifndef ROOM_FITTINGS
            roof_slope = NORMAL.y;
            roof_local = VERTEX.xz;
            #ifdef STREET_VIEW
            // Anchor the brick, glaze and snow to the same points in town.
            // Turned rows encode their signed quarter-turn scale in Z.
            // Straight rows use -W for scale, with 0 for unit scale.
            if (gate_frame.z != 0.0) {
                position_px.xz = gate_frame.xy + gate_frame.z * vec2(-position_px.z, position_px.x);
                if (gate_frame.w > 0.0) face = face.zyx;
            } else {
                position_px.xz = gate_frame.xy + max(1.0, -gate_frame.w) * position_px.xz;
            }
            terrace_extent = vec2(length(MODEL_MATRIX[0].xyz), length(MODEL_MATRIX[2].xyz));
            terrace_coord = VERTEX.xz * terrace_extent;
            #endif
            if (vary_roof_pigment) {
                vec2 site = MODEL_MATRIX[3].xz;
                #ifdef STREET_VIEW
                if (gate_frame.z != 0.0) {
                    site = gate_frame.xy + gate_frame.z * vec2(-site.y, site.x);
                } else {
                    site = gate_frame.xy + max(1.0, -gate_frame.w) * site;
                }
                #endif
                vec2 lot = floor(site * 0.125 + vec2(0.5));
                pigment_mix = fract(sin(dot(lot, vec2(59.31, 127.07))) * 12753.25);
            }
            #endif
        }

        float surface_hash(vec2 cell) {
            return fract(sin(dot(cell, vec2(89.7, 211.3))) * 43758.5453);
        }

        #ifndef ROOM_FITTINGS
        float roof_snow_noise(vec2 p) {
            vec2 cell = floor(p);
            vec2 blend = fract(p);
            blend = blend * blend * (3.0 - 2.0 * blend);
            return mix(mix(surface_hash(cell), surface_hash(cell + vec2(1.0, 0.0)), blend.x),
                mix(surface_hash(cell + vec2(0.0, 1.0)), surface_hash(cell + vec2(1.0)), blend.x), blend.y);
        }
        #endif

        void fragment() {
            #ifdef STREET_VIEW
            if (!IN_SHADOW_PASS && position_px.y > 1.2
                    && street_cut(VERTEX, VIEW_MATRIX, FRAGCOORD.xy, vec2(1.0, 1.14))) discard;
            #endif
            vec2 coord = face.y > 0.5 ? position_px.xz
                : (face.x > 0.5 ? position_px.zy : position_px.xy);
            vec2 footprint = fwidth(coord);
            float pixel_span = length(footprint);
            float tile_lod = 1.0 - smoothstep(0.40, 1.0, pixel_span / min(pitch.x, pitch.y));
            vec2 grid = coord / pitch;
            if (stagger) {
                grid.x += mod(floor(grid.y), 2.0) * 0.5;
            }
            vec2 unit = fract(grid);
            vec2 edges = min(unit, 1.0 - unit) * pitch;
            vec2 softness = max(footprint * 0.38, vec2(0.08));
            vec2 joints = 1.0 - smoothstep(vec2(joint_width * 0.5) - softness,
                vec2(joint_width * 0.5) + softness, edges);
            float joint = max(joints.x, joints.y) * tile_lod;
            vec2 brick = floor(grid);
            float variation = continuous_roof ? 0.5 : mix(0.5, surface_hash(brick), tile_lod);
            vec3 face_color = base_color.rgb * (0.88 + variation * 0.22);
            if (textured_stone) {
                float grain = texture(pixel_stone, coord / 48.0).r;
                face_color *= mix(0.68, 1.27, grain);
            }
            if (has_wall_paint) {
                // The texture carries pigment value. The town culture supplies the wall colour.
                float value = dot(texture(wall_paint, coord / wall_paint_span).rgb, vec3(0.30, 0.59, 0.11));
                float pigment = clamp((value - wall_paint_mid) * wall_paint_strength, -0.26, 0.23);
                face_color *= vec3(1.0 + pigment, 1.0 + pigment * 0.96, 1.0 + pigment * 0.89);
            }
            if (weathered_tile) {
                float mottling = surface_hash(floor((coord + variation * 3.0) / vec2(18.0, 16.0)));
                float grit = mix(0.5, surface_hash(floor(coord * 0.60)), 1.0 - smoothstep(0.8, 2.0, pixel_span));
                face_color *= 0.84 + mottling * 0.21 + grit * 0.065;
                face_color = mix(face_color, face_color * vec3(0.79, 1.03, 0.79),
                    smoothstep(0.62, 0.95, mottling) * 0.44);
            }
            #ifndef ROOM_FITTINGS
            if (painted_roof) {
                vec2 pattern = abs(fract((coord + vec2(29.0, 11.0)) / roof_detail_span) * 2.0 - 1.0);
                // Every pitched roof runs from a local ridge at Z = 0 to eaves at +/-19.
                // Anchor the ropes to the mesh, even when the whole town is turned in the field.
                float reed = reed_courses && roof_slope > 0.2 && roof_slope < .97 ? 1.0 : 0.0;
                vec2 course = vec2(roof_local.x / 48.0 + .5, abs(roof_local.y) / 19.0);
                vec2 art_dx = mix(dFdx(pattern), dFdx(course), reed);
                vec2 art_dy = mix(dFdy(pattern), dFdy(course), reed);
                pattern = mix(pattern, vec2(fract(course.x), course.y), reed);
                vec2 art_size = vec2(textureSize(roof_detail, 0));
                vec2 art_uv = painted_texels(pattern * art_size, art_dx * art_size, art_dy * art_size) / art_size;
                vec3 pigment = textureGrad(roof_detail, art_uv, art_dx, art_dy).rgb;
                float value = dot(pigment, vec3(0.24, 0.58, 0.18));
                if (reed > 0.0) {
                    face_color = mix(face_color, vec3(.64, .42, .22), .19);
                    face_color *= mix(.58, 1.44, smoothstep(.24, .76, value));
                } else {
                    face_color *= mix(0.79, 1.21, smoothstep(0.15, 0.68, value));
                }
            }
            if (round_glaze) {
                float curve = 1.0 - smoothstep(0.18, 0.55, abs(unit.x - 0.43));
                float lip = smoothstep(0.04, 0.12, unit.y) * (1.0 - smoothstep(0.18, 0.34, unit.y));
                float wear = smoothstep(0.25, 0.75, variation);
                vec3 glaze = mix(vec3(0.78, 0.82, 0.87), vec3(1.10, 1.15, 1.12), curve);
                face_color *= mix(vec3(1.0), glaze + vec3(0.12, 0.09, 0.04) * lip * wear, tile_lod);
            }
            if (vary_roof_pigment) {
                face_color *= mix(vec3(0.92, 1.02, 1.14), vec3(1.18, 1.10, 0.96), pigment_mix);
            }
            #endif
            float tile_hi = roof_surface ? (continuous_roof ? 1.0 : 1.04) : 1.07;
            float bevel = (1.0 - smoothstep(0.34, 0.48, unit.y)) * tile_lod;
            ALBEDO = face_color * mix(mix(1.0, tile_hi, bevel), roof_joint_shade, joint);
            #ifndef ROOM_FITTINGS
            ALBEDO *= 1.0 - roof_wetness * 0.18;
            if (quay_wall) {
                float height_above_water = position_px.y - quay_waterline;
                float wash_line = 2.2 + (variation - 0.5) * 1.55;
                float damp = 1.0 - smoothstep(0.35, wash_line + 1.1, height_above_water);
                float growth = smoothstep(0.40, 0.83, variation)
                    * (1.0 - smoothstep(0.25, 1.55, abs(height_above_water - wash_line)));
                ALBEDO *= mix(vec3(1.0), vec3(0.48, 0.65, 0.65), damp);
                ALBEDO = mix(ALBEDO, ALBEDO * vec3(0.60, 0.91, 0.57), growth * 0.7);
            }
            if (roof_snow > 0.01) {
                vec2 at = position_px.xz;
                float body = roof_snow_noise(at * vec2(0.067, 0.092));
                float wind = sin(at.x * 0.41 + sin(at.y * 0.17) * 1.1) * sin(at.y * 0.33);
                float footing = smoothstep(0.23, 0.89, roof_slope);
                float drift = body * 0.55 + footing * 0.53 + wind * 0.046;
                float melt = mix(0.97, 0.58, roof_snow);
                float edge = clamp(fwidth(drift) * 0.90, 0.024, 0.14);
                float cover = smoothstep(melt - edge, melt + edge, drift)
                    * smoothstep(0.25, 0.47, roof_slope) * min(1.0, roof_snow * 1.18);
                float powder = smoothstep(melt, melt + 0.26, drift);
                vec3 snow = mix(vec3(0.37, 0.445, 0.53), vec3(0.51, 0.58, 0.66), powder);
                snow *= 1.0 - joint * (0.09 - powder * 0.07);
                ALBEDO = mix(ALBEDO, snow, cover);
            }
            #endif
            #ifdef STREET_VIEW
            if (roof_surface) {
                // A broad sky key preserves the separation of pitched planes in
                // ambient light. Work in world space so turning the camera is stable.
                vec3 slope = normalize(mat3(INV_VIEW_MATRIX) * NORMAL);
                float sunward = clamp(dot(slope.xz, roof_key), -1.0, 1.0);
                float eave_edge = smoothstep(0.0, 0.53, slope.y);
                ALBEDO *= mix(0.57, 0.98 + 0.34 * sunward, eave_edge);
                if (terrace_roof && slope.y > 0.96) {
                    vec2 gap = terrace_extent * 0.5 - abs(terrace_coord);
                    float inside = smoothstep(2.0, 7.0, min(gap.x, gap.y));
                    ALBEDO *= mix(0.56, 1.02, inside);
                }
            }
            if (street_lit) {
                float pool = texture(lamp_map, position_px.xz * lamp_scale).r;
                float falloff = 1.0 - smoothstep(12.0, 37.0, position_px.y);
                float bounce = roof_surface ? 0.58 : 1.0;
                float firelight = pool * falloff * bounce;
                ALBEDO *= 1. - vec3(.10,.20,.52) * firelight;
                EMISSION = vec3(.67,.26,.04) * (.52 + ALBEDO * .62) * firelight;
            }
            #endif
            ROUGHNESS = 0.94;
        }
        """;
    internal static readonly float DepthScale = 1f / Mathf.Sin(Mathf.DegToRad(Tilt));
    private readonly List<BillboardSlot> _billboards = new();
    private readonly List<ContactSlot> _contacts = new();
    private static readonly Lazy<Texture2D?> PixelStone = new(LoadPixelStone);
    private readonly StandardMaterial3D _outskirtsMaterial = new()
    {
        TextureFilter = BaseMaterial3D.TextureFilterEnum.Nearest,
        Roughness = 1f,
    };
    private readonly StandardMaterial3D _streetMaterial = new()
    {
        VertexColorUseAsAlbedo = true,
        VertexColorIsSrgb = true,
        DiffuseMode = BaseMaterial3D.DiffuseModeEnum.Toon,
        Roughness = 1f,
    };
    private SubViewport _viewport = null!;

    internal Texture2D LandscapeTexture => _viewport.GetTexture();
    internal Image? PostcardImage() => _viewport.GetTexture().GetImage();
    internal bool EstateView { get; init; }
    internal Vector2I PreviewSize { get; init; }
    private Vector2I RenderSize => _openingFrustum ? FieldView.OpeningPixels
        : PreviewSize != Vector2I.Zero ? PreviewSize
        : EstateView ? new Vector2I(ManorField.Width, ManorField.Height) : new Vector2I(TownView.Width, TownView.Height);
    private int _renderDensity = 1;
    private Window? _displayWindow;
    private const float CameraNear = 6f;
    private const float CameraFar = 1600f;
    private Camera3D _camera = null!;
    private Node3D _fortifications = null!;
    private MeshInstance3D _ground = null!;
    private DirectionalLight3D _sun = null!;
    private PlaneMesh _contactMesh = null!;
    private int _used;
    private int _visibleBillboards;
    private int _contactsUsed;
    private int _visibleContacts;

    public override void _Ready()
    {
        TextureFilter = TextureFilterEnum.Linear;
        ApplyWorldColourGrade();
        _viewport = new SubViewport
        {
            OwnWorld3D = true,
            RenderTargetUpdateMode = SubViewport.UpdateMode.Disabled,
        };
        AddChild(_viewport);
        _displayWindow = GetWindow();
        _displayWindow.SizeChanged += OnViewportQualityChanged;
        ApplyViewportQuality();
        GameOptions.GraphicsQualityChanged += OnViewportQualityChanged;

        var environment = new Godot.Environment
        {
            BackgroundMode = Godot.Environment.BGMode.Color,
            BackgroundColor = new Color("#12101c"),
            AmbientLightSource = Godot.Environment.AmbientSource.Color,
            AmbientLightColor = new Color("#e1e7f5"),
            AmbientLightEnergy = 0.57f,
        };
        _viewport.AddChild(new WorldEnvironment { Environment = environment });
        if (RoomView)
        {
            _roomEnvironment = environment;
        }
        _sun = new DirectionalLight3D
        {
            RotationDegrees = new Vector3(-47f, -38f, 0f),
            ShadowEnabled = true,
            DirectionalShadowMode = DirectionalLight3D.ShadowMode.Orthogonal,
            DirectionalShadowMaxDistance = DefaultShadowDistance,
        };
        _viewport.AddChild(_sun);
        _camera = new Camera3D
        {
            Projection = RoomView || EstateView || PreviewSize != Vector2I.Zero
                ? Camera3D.ProjectionType.Orthogonal : Camera3D.ProjectionType.Perspective,
            KeepAspect = Camera3D.KeepAspectEnum.Height,
            Fov = DefaultCameraFov,
            Near = CameraNear,
            RotationDegrees = new Vector3(-Tilt, Azimuth, 0f),
            Current = true,
            Far = CameraFar,
        };
        _viewport.AddChild(_camera);
        if (!RoomView && PreviewSize == Vector2I.Zero)
        {
            ConfigureAtmosphere(environment);
        }
        _ground = new MeshInstance3D();
        _viewport.AddChild(_ground);
        _contactMesh = new PlaneMesh
        {
            Size = new Vector2(15f, 6f * DepthScale),
            Material = new StandardMaterial3D
            {
                AlbedoTexture = WorldLight.Glow,
                AlbedoColor = new Color(0.03f, 0.04f, 0.08f, 0.7f),
                Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
                ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
                TextureFilter = BaseMaterial3D.TextureFilterEnum.Nearest,
            },
        };
        _fortifications = new Node3D();
        _viewport.AddChild(_fortifications);
        QueueRedraw();
    }

    private static Texture2D? LoadPixelStone()
    {
        byte[] data = Godot.FileAccess.GetFileAsBytes("res://assets/town/materials/rock_01_pixel.png");
        using var image = new Image();
        if (data.Length == 0 || image.LoadPngFromBuffer(data) != Error.Ok)
        {
            return null;
        }
        image.GenerateMipmaps();
        return ImageTexture.CreateFromImage(image);
    }

    public override void _ExitTree()
    {
        CancelFirstPaving();
        // Godot is already removing our children. Release the suspended
        // iterator and ray meshes without detaching descendants.
        _streetBuild?.Steps.Dispose();
        _streetBuild = null;
        ClearStreetPickIndex();
        GameOptions.GraphicsQualityChanged -= OnViewportQualityChanged;
        if (_displayWindow is { } window)
        {
            window.SizeChanged -= OnViewportQualityChanged;
        }
    }

    private bool _walkQualityPending;

    private void OnViewportQualityChanged()
    {
        // A disabled campaign can be lending this very texture to a
        // crossing. Keep its size and camera until the next staged pose.
        if (Visible && IsWalkViewport && !CanProcess())
        {
            _walkQualityPending = true;
            FinishWalkFrame();
            return;
        }
        ApplyViewportQuality();
    }

    private void ApplyViewportQuality()
    {
        _walkQualityPending = false;
        int density = RenderDensityForDisplay();
        // Balanced smooths geometry edges at the logical resolution while the sprite atlas stays nearest-sampled.
        Viewport.Msaa sampling = GameOptions.Graphics == GameOptions.GraphicsMode.Balanced
            ? Viewport.Msaa.Msaa2X : Viewport.Msaa.Disabled;
        Vector2I size = RenderSize * density;
        if (_renderDensity == density && _viewport.Size == size && _viewport.Msaa3D == sampling)
        {
            return;
        }

        _renderDensity = density;
        _viewport.Msaa3D = sampling;
        _viewport.Size = size;
        _idleRenderElapsed = OutdoorIdleRenderInterval;
        InvalidateFacingProjections();
        _visibleGroundBounds = null;
        QueueRedraw();
    }

    private int RenderDensityForDisplay()
    {
        int density = GameOptions.SpatialRenderDensity;
        // Preserve the small viewport on Balanced or Light and around the fixed-size scene previews.
        if (density == 1 || PreviewSize != Vector2I.Zero || _displayWindow is not { } window)
        {
            return density;
        }
        Vector2I canvas = window.ContentScaleSize;
        return canvas.X > 0 && canvas.Y > 0 && window.Size.X / canvas.X >= 3 && window.Size.Y / canvas.Y >= 3 ? 3 : density;
    }

    private Vector2 ProjectToView(Vector3 world) => _camera.UnprojectPosition(world) / _renderDensity;

    // Only retain the street already owned by this viewport. The ground texture
    // is replaced when the painted plan, occupancy, season or terrain changes.
    // Props/buildings can also change without repainting it (e.g. gate plants).
    private sealed record BuiltStreet(TownPlan Plan, Texture2D Ground, Texture2D? Rim, TownStyleDef? Style, Color Lantern,
        int Region, Terrain Terrain, int Tile, Building[] Buildings, Prop[] Props, GateSurvey? Approach)
    {
        private readonly bool _compact = GameOptions.LowGraphics;
        private readonly int? _forkRevision = Approach?.Fork.Revision;
        private readonly (int, int, bool) _centre = (Plan.CenterX, Plan.CenterY, Plan.Walled);

        // Only a suspended build spans simulation ticks. All lot geometry
        // already lives in Buildings and Props, so no deep plan copy is needed.
        internal TownTile[]? Tiles { get; init; }
        internal bool Current => _compact == GameOptions.LowGraphics
            && _forkRevision == Approach?.Fork.Revision
            && _centre == (Plan.CenterX, Plan.CenterY, Plan.Walled)
            && (Tiles == null || Tiles.SequenceEqual(Plan.Tiles))
            && GodotObject.IsInstanceValid(Ground) && (Rim == null || GodotObject.IsInstanceValid(Rim));

        // Returning by sea measures a new entrance. The road mesh and its
        // picking rays are replaced by ShowGateFork. Only its footprint,
        // posts and shared verge affect the permanent ground and planting.
        internal bool SameApproach(GateSurvey? next)
        {
            if (ReferenceEquals(Approach, next)) return true;
            if (Approach is not { } old || next == null || !ReferenceEquals(old.Plan, next.Plan)
                || old.Stamp != next.Stamp || old.Arch != next.Arch || old.Inward != next.Inward
                || old.Landing != next.Landing || old.Centre != next.Centre || old.FieldFoot != next.FieldFoot
                || old.Span != next.Span || _forkRevision != next.Fork.Revision
                || old.Fork.Roads.Count != next.Fork.Roads.Count || !old.Fork.Stones.SequenceEqual(next.Fork.Stones)
                || !old.GatePosts.SequenceEqual(next.GatePosts) || !old.GroveSites.SequenceEqual(next.GroveSites)
                || !ReferenceEquals(old.VergeRock, next.VergeRock) || !old.VergeStones.SequenceEqual(next.VergeStones))
                return false;
            for (int i = 0; i < old.Fork.Roads.Count; i++)
                if (!old.Fork.Roads[i].Bands.SequenceEqual(next.Fork.Roads[i].Bands)) return false;
            return true;
        }

        // Publish to the camera, culling and picking only after the last pass.
        internal StreetFloor Shape { get; set; } = null!;
        internal Node[] Walls { get; set; } = [];
        internal int Surfaces { get; set; }
        internal int Batches { get; set; }
    }
    private BuiltStreet? _builtStreet;
    internal bool StreetBuilt => _builtStreet != null;
    internal bool StreetReadyFor(int region, Texture2D? ground, GateSurvey? approach) =>
        _builtStreet is { Current: true } street && street.Region == region
        && ReferenceEquals(street.Ground, ground) && ReferenceEquals(street.Approach, approach);

    private sealed class StreetBuild(BuiltStreet street, IEnumerator<bool> steps)
    {
        internal readonly BuiltStreet Street = street;
        internal readonly IEnumerator<bool> Steps = steps;
        internal int WallCount;
    }
    private StreetBuild? _streetBuild;

    // Evaluate the pigments in town space on both sides of the arch. A
    // scaled row needs its own materials because its world transform differs.
    private (ShaderMaterial Stone, ShaderMaterial Timber, ShaderMaterial Ceramic, Color Roof, Color Wall, Color Trim)
        StreetPalette(Shader shader, TownStyleDef? style, Terrain terrain)
    {
        bool tide = style?.Culture.Name == "haein_tidecourt";
        Color wall = tide ? MaterialColor("#788781")
            : new Color("#8a7180").Lerp(MaterialColor(style?.Colors.Wall ?? "#8a7180"), .72f);
        var stone = WallMaterial(shader, wall, new Vector2(8f, 4f), stagger: true);
        if (!PaintArchitecture(stone, TerrainMaterial.PaintedMasonry) && PixelStone.Value is { } pixelStone)
        {
            stone.SetShaderParameter("pixel_stone", pixelStone);
            stone.SetShaderParameter("textured_stone", true);
        }
        Color roof = MaterialColor(tide ? "#84918a" : style?.Colors.Roof ?? "#476b73");
        if (terrain is Terrain.Forest or Terrain.Jungle)
            roof = roof.Lerp(new Color("#455746"), .35f).Darkened(.10f);
        Color trim = MaterialColor(style?.Colors.Trim ?? "#8f4840");
        var ceramic = RoofMaterial(shader, roof, style?.Roof);
        var timber = WallMaterial(shader, new Color("#8f4840").Lerp(trim, .62f), new Vector2(9f, 28f), stagger: false);
        PaintArchitecture(timber, style?.Roof == "curved_tile" ? TerrainMaterial.PaintedLacquer : TerrainMaterial.PaintedPine);
        return (stone, timber, ceramic, roof, wall, trim);
    }

    internal void Present(TownPlan plan, Texture2D texture, int tile, IReadOnlyList<Building> buildings, IEnumerable<Prop> props,
        Texture2D? outskirts, TownStyleDef? style, Color lantern, Terrain terrain, int region, GateSurvey? approach = null,
        bool prepare = false)
    {
        // The layout providing these enumerables may be freed immediately.
        Prop[] townProps = props.ToArray();
        bool Matches(BuiltStreet street) =>
            street.Region == region && street.Tile == tile && street.Terrain == terrain
            && ReferenceEquals(street.Plan, plan)
            && ReferenceEquals(street.Ground, texture) && ReferenceEquals(street.Rim, outskirts)
            && ReferenceEquals(street.Style, style) && street.Lantern == lantern && street.Current
            && street.Props.AsSpan().SequenceEqual(townProps) && street.Buildings.SequenceEqual(buildings);

        if (_streetBuild is { } pending)
        {
            if (!ReferenceEquals(pending.Street.Approach, approach) || !Matches(pending.Street)
                || pending.WallCount > _fortifications.GetChildCount())
                CancelStreetBuild();
            else
            {
                if (prepare) return;
                // Arrival can append temporary loads before the first frame.
                // Those must not become part of the permanent building list.
                TrimStreetWalls(pending.WallCount);
                while (!AdvanceStreetBuild()) { }
            }
        }

        _temperateAutumn = terrain is not (Terrain.Desert or Terrain.Jungle);
        ConfigureTownCamera(plan, tile, terrain, region);
        var previous = _builtStreet;
        _builtStreet = null;
        // Reset transient props (people's loads, banners, guide, flood,
        // snow) exactly as on first arrival, even when the masonry survives.
        _townCrests = null;
        _townCrestFace = null;
        _townCrestTexture = null;
        _wayfinder = null;
        _fireflies = null;
        _fireflyLight = null;
        _streetSight = null;
        bool reuse = previous != null && Matches(previous) && previous.SameApproach(approach)
            && previous.Surfaces <= _streetSurfaces.Count
            && previous.Batches == _streetBatches.Count
            && previous.Walls.Length <= _fortifications.GetChildCount();
        if (reuse)
        {
            for (int i = 0; i < previous!.Walls.Length; i++)
            {
                var child = _fortifications.GetChild(i);
                if (child == previous.Walls[i] && !child.IsQueuedForDeletion()) continue;
                reuse = false;
                break;
            }
        }
        TrimStreetWalls(reuse ? previous!.Walls.Length : 0);
        if (reuse && previous != null)
        {
            // Only the permanent triangles survive a visit. Sample the new
            // camera, bridge deck and cutaway afresh on the first pointer.
            if (_buildingSamples != null) Array.Clear(_buildingSamples);
            _streetSurfaces.RemoveRange(previous.Surfaces, _streetSurfaces.Count - previous.Surfaces);
            PrepareTownSeasons(previous.Shape);
            // The gate cart and lanterns must follow this visit's fork.
            _builtStreet = ReferenceEquals(previous.Approach, approach) ? previous : previous with { Approach = approach };
            return;
        }

        var street = new BuiltStreet(plan, texture, outskirts, style, lantern, region, terrain, tile,
            buildings.ToArray(), townProps, approach) { Tiles = prepare ? (TownTile[])plan.Tiles.Clone() : null };
        if (prepare) SetActive(false);
        _streetBuild = new StreetBuild(street, BuildStreet(street));
        if (prepare) AdvanceStreetBuild();
        else while (!AdvanceStreetBuild()) { }
    }

    private void TrimStreetWalls(int keep)
    {
        for (int i = _fortifications.GetChildCount() - 1; i >= keep; --i)
        {
            var child = _fortifications.GetChild(i);
            _fortifications.RemoveChild(child);
            child.QueueFree();
        }
    }

    // Advance exactly one main-thread pass. A real entry can exhaust the
    // same iterator synchronously, retaining materials and completed meshes.
    internal bool AdvanceStreetBuild()
    {
        if (_streetBuild is not { } pending) return true;
        try
        {
            if (!pending.Street.Current || _fortifications.GetChildCount() != pending.WallCount)
            {
                CancelStreetBuild();
                return true;
            }
            if (pending.Steps.MoveNext())
            {
                pending.WallCount = _fortifications.GetChildCount();
                return false;
            }
            pending.Steps.Dispose();
            _streetBuild = null;
            _builtStreet = pending.Street;
            return true;
        }
        catch
        {
            CancelStreetBuild();
            throw;
        }
    }

    internal void CancelStreetBuild()
    {
        if (_streetBuild is not { } pending) return;
        _streetBuild = null;
        pending.Steps.Dispose();
        TrimStreetWalls(0);
        _ground.Mesh = null;
        _townGround = null;
        _outskirtsDetail = null;
        ClearStreetGeometry();
    }

    private void ClearStreetGeometry()
    {
        // Street batches are append-only until this layout is discarded.
        ClearStreetPickIndex();
        _streetBatches.Clear();
        _streetBatchPose = null;
        _gatePaper = null;
        _sideGateArms = null;
        // An interrupted visit may have reached the flood overlay before
        // drawing its street. Never keep a handle to a removed instance.
        _seasonGroundShape = null;
        _townFloodPools = null;
        _millRotors.Clear();
        ClearWaterMaterials();
        _seasonRoofs.Clear();
        _seasonCanopy.Clear();
        _autumnCanopy.Clear();
        _windCanopy.Clear();
        _streetSurfaces.Clear();
        _sideGateSurfaces.Clear();
        _streetTrees.Clear();
        _fixedLamps.Clear();
    }

    private IEnumerator<bool> BuildStreet(BuiltStreet street)
    {
        var (plan, texture, outskirts, style, lantern, region, terrain, tile, buildings, townProps, approach) = street;
        ClearStreetGeometry();
        bool openHarbour = HasOpenHarbour(plan);
        Vector2 townSize = new(plan.Width * tile, plan.Height * tile);
        // Open town harbours continue beyond the southern row of the plan.
        SetRegionalBackdrop(terrain, mountainPass: false,
            coastBearing: openHarbour && terrain == Terrain.Coast ? Vector2.Down : Vector2.Zero);
        Material townGround = TownGroundMaterial(texture, terrain);
        Vector2 harbourLand = openHarbour
            ? new Vector2(HarbourShore(plan, 0, tile), HarbourShore(plan, plan.Width - 1, tile)) - Vector2.One * (tile * 0.5f)
            : Vector2.Zero;
        Material outskirtsMaterial = OutskirtsMaterial(outskirts, texture, terrain, harbourLand, approach);
        _lanternPaper.AlbedoColor = lantern.Darkened(0.25f);
        _lanternPaper.Emission = lantern;
        SetWindowTone(lantern);
        var shader = StreetWalls.Value;
        TownColors? colors = style?.Colors;
        bool tideCourt = style?.Culture.Name == "haein_tidecourt";
        var (stone, gateTimber, coping, roof, masonry, trim) = StreetPalette(shader, style, terrain);
        bool stonePaving = style?.Street is "flagstone" or "cobble";
        bool coast = terrain == Terrain.Coast;
        Color channelColor = new(coast ? "#286a83" : "#306d66");
        float channelFlow = coast ? 0.65f : 1.6f;
        TerrainMaterial channelBed = coast ? TerrainMaterial.ShorebedSand : TerrainMaterial.RiverPebbles;
        Material water = WaterMaterial(channelColor, hasShore: true, flow: channelFlow, bed: channelBed,
            coastalOptics: coast, freshwaterChannel: !coast, reflectLamps: true);
        Material? horizonWater = openHarbour
            ? WaterMaterial(channelColor, hasShore: true, flow: channelFlow, bed: channelBed,
                coastalOptics: coast, freshwaterChannel: !coast, harbourHorizon: true)
            : null;
        // The quay is wet near the waterline while the same stone stays dry on buildings and steps.
        var quayStone = (ShaderMaterial)stone.Duplicate();
        quayStone.SetShaderParameter("quay_wall", true);
        quayStone.SetShaderParameter("quay_waterline", Canal);
        yield return true;

        var floor = BuildGround(plan, tile, townGround, quayStone, outskirtsMaterial, water, horizonWater, terrain, region,
            stonePaving, approach);
        yield return true;

        var trimMesh = new ArrayMesh();
        AddTownGateVerges(trimMesh, plan, tile, terrain, stonePaving, buildings, townProps);
        bool plantedEdges = terrain is not (Terrain.Desert or Terrain.Steppe);
        List<StreetPlantSite> streetPlants = AddStreetDetails(trimMesh, plan, tile, masonry, trim,
            MaterialColor(colors?.Accent ?? "#956b46"), style?.Street, plantedEdges);
        AddStreetPlants(streetPlants, new Vector2(plan.CenterX + 0.5f, plan.CenterY + 0.5f) * tile, buildings, townProps,
            terrain, style?.Culture.Name);
        if (trimMesh.GetSurfaceCount() > 0)
            _fortifications.AddChild(new MeshInstance3D { Mesh = trimMesh });
        _ground.Mesh = floor.Paving;
        PrepareTownSeasons(floor);
        yield return true;

        AddBuildings(buildings, shader, stone, gateTimber, coping, roof, style,
            point => NearTownWater(plan, tile, point), townLamps: true);
        yield return true;

        AddTownProps(townProps, stone, gateTimber, style?.Culture.Name);
        yield return true;

        // Fortifications and the sea steps share the town's salt-weathered masonry.
        Material fortCap = tideCourt ? RoofMaterial(shader, MaterialColor("#577d71"), "curved_tile") : coping;
        AddQuays(plan, tile, buildings, stone, gateTimber);
        if (openHarbour)
        {
            AddHarbourReefs(townSize, region);
        }
        AddTownSkirts(plan, tile, terrain, region, approach);
        yield return true;

        AddPerimeterWithGateFittings(plan, tile, style, stone, gateTimber, fortCap);
        _streetSurfaces.Add(stone);
        _streetSurfaces.Add(gateTimber);
        _streetSurfaces.AddRange(_seasonRoofs);
        if (style?.Roof == "flat")
        {
            foreach (var surface in _seasonRoofs) surface.SetShaderParameter("terrace_roof", true);
        }
        _bankWater?.CollectStreet(plan, tile, _fixedLamps);
        BakeLampMap(townSize, plan, tile, buildings);
        street.Shape = floor;
        street.Walls = _fortifications.GetChildren().ToArray();
        street.Surfaces = _streetSurfaces.Count;
        street.Batches = _streetBatches.Count;
    }

    private readonly List<ShaderMaterial> _streetSurfaces = new();
    private (Vector4 Hero, Vector4 Guest, Vector4 Cart)? _streetSight;
    private Vector4 _wallHero, _wallGuest;

    internal void RevealStreet(Vector2? hero, float spriteCentre, Vector2? guest, float guestRadius, bool standard,
        Vector2? wagon, Vector2? bystander = null, float bystanderRadius = 23f)
    {
        // Sprite origins include bridge height. Raising the aim along the camera's
        // up axis keeps both feet and head at the correct depth as the lens turns.
        Vector3 up = _camera.GlobalTransform.Basis.Y;
        Vector4 Focus(Vector2? feet, float radius, float height)
        {
            if (feet is not { } at) return Vector4.Zero;
            Vector3 point = SpriteOrigin(at) + up * height;
            return new Vector4(point.X, point.Y, point.Z, radius);
        }
        if (_fieldSurvey != null) _displayedGateFeet = hero;
        Vector4 person = Focus(hero, 23f, spriteCentre);
        Vector4 other = Focus(guest, guestRadius, standard ? 16f : spriteCentre);
        // Keep the rear wheel visible even after the lead walker has turned.
        // Aim beyond the axle so the near post clears the whole load, without
        // punching a hole in the stretch of wall behind the cart.
        Vector4 cart = Focus(bystander, bystanderRadius, spriteCentre);
        if (hero.HasValue && wagon is { } axle)
        {
            Vector3 centre = GroundActorSpatial(axle, 9f) - _camera.GlobalTransform.Basis.Z * 11f;
            cart = new(centre.X, centre.Y, centre.Z, 24f);
        }
        if (_streetSight == (person, other, cart)) return;
        if (_streetSight?.Hero != person)
        {
            // Keep the wider destination cutaway on buildings. A moving path
            // endpoint should never prune a tree ahead of the traveller.
            foreach (var tree in _streetTrees) tree.SetShaderParameter("street_hero", person);
            _wallHero = person;
            if (hero is { } at) _wallHero.W = GateSight(at, person.W);
        }
        if (_streetSight?.Guest != other)
        {
            _wallGuest = other;
            if (guest is { } companion && other.W > 0) _wallGuest.W = GateSight(companion, other.W);
        }
        foreach (var material in _streetSurfaces)
        {
            bool gallery = _sideGateSurfaces.Contains(material);
            if (_streetSight?.Hero != person) material.SetShaderParameter("street_hero", gallery ? SideGateSight(person) : _wallHero);
            if (_streetSight?.Guest != other) material.SetShaderParameter("street_guest", gallery ? SideGateSight(other) : _wallGuest);
            if (_streetSight?.Cart != cart) material.SetShaderParameter("street_cart", cart);
        }
        _streetSight = (person, other, cart);
    }

    private static Color MaterialColor(string hex)
    {
        Color color = new(hex);
        float value = color.R * 0.26f + color.G * 0.54f + color.B * 0.20f;
        color = color.Lerp(new Color(value, value, value), 0.25f);
        float brightest = Mathf.Max(color.R, Mathf.Max(color.G, color.B));
        // Reserve highlight headroom for the daylight pass and screen grade.
        return brightest > 0.69f ? color.Darkened(1f - 0.69f / brightest) : color;
    }

    private ShaderMaterial RoofMaterial(Shader shader, Color color, string? style, bool varyPigment = false)
    {
        RoofSurface surface = SurfaceForRoof(style);
        ShaderMaterial material = WallMaterial(shader, RoofPigment(color, surface.Family), surface.JointPitch,
            stagger: surface.Stagger, jointWidth: surface.JointWidth);
        material.SetShaderParameter("roof_surface", true);
        material.SetShaderParameter("round_glaze", style is null or "curved_tile" or "tile");
        material.SetShaderParameter("vary_roof_pigment", varyPigment);
        material.SetShaderParameter("continuous_roof", surface.JointWidth <= 0.01f);
        material.SetShaderParameter("roof_joint_shade", surface.JointShade);
        material.SetShaderParameter("weathered_tile", surface.Family is RoofFamily.Tile or RoofFamily.Wood);
        var reed = surface.Family == RoofFamily.Thatch ? JourneyArt.Reeds.Value : null;
        material.SetShaderParameter("reed_courses", reed != null);
        if ((reed ?? RoofTexture(surface.Family)) is { } detail)
        {
            material.SetShaderParameter("roof_detail", detail);
            material.SetShaderParameter("roof_detail_span", surface.TextureSpan);
            material.SetShaderParameter("painted_roof", true);
        }
        _seasonRoofs.Add(material);
        return material;
    }

    private static ShaderMaterial WallMaterial(Shader shader, Color color, Vector2 pitch, bool stagger, float jointWidth = 0.8f)
    {
        var material = new ShaderMaterial { Shader = shader };
        material.SetShaderParameter("base_color", color);
        material.SetShaderParameter("pitch", pitch);
        material.SetShaderParameter("stagger", stagger);
        material.SetShaderParameter("joint_width", jointWidth);
        return material;
    }

    private bool PaintArchitecture(ShaderMaterial material, TerrainMaterial finish)
    {
        if (MaterialTile(finish) is not { } art)
        {
            return false;
        }

        (Vector2 scale, float median, float strength) = finish switch
        {
            TerrainMaterial.PaintedPlaster => (new Vector2(64f, 53f), 0.73f, 4.2f),
            TerrainMaterial.PaintedLacquer => (new Vector2(23f, 49f), 0.32f, 5.4f),
            TerrainMaterial.PaintedPine => (new Vector2(24f, 58f), 0.43f, 3.4f),
            _ => (new Vector2(52f, 40f), 0.575f, 3.1f),
        };
        material.SetShaderParameter("wall_paint", art);
        material.SetShaderParameter("wall_paint_span", scale);
        material.SetShaderParameter("wall_paint_mid", median);
        material.SetShaderParameter("wall_paint_strength", strength);
        material.SetShaderParameter("has_wall_paint", true);
        return true;
    }

    private void AddMasonry(Mesh mesh, List<Transform3D> blocks)
    {
        // Curtains, coping and palisades wrap the whole town. Keep the
        // complete layout for ray tests even when only one wing draws.
        if (_townGround != null && blocks.Count >= 48)
            AddStreetBatch(mesh, blocks, casts: true, wind: 0f, pickable: true);
        else
            AddFieldInstances(mesh, blocks);
    }

    private const float OutdoorIdleRenderInterval = 1f / 30f;
    private float _idleRenderElapsed;

    private bool IsWalkViewport => !EstateView && PreviewSize == Vector2I.Zero && !_openingFrustum && _firstView == null;

    public override void _Notification(int what)
    {
        bool stopping = what == NotificationPaused || what == NotificationDisabled;
        bool resuming = what == NotificationUnpaused || what == NotificationEnabled;
        if ((!stopping && !resuming) || !IsNodeReady() || !IsWalkViewport) return;
        // Prime the first resumed step even if an idle draw consumed Once.
        // The next staged pose owns the redraw.
        if (resuming)
            _idleRenderElapsed = OutdoorIdleRenderInterval;
        else FinishWalkFrame();
    }

    private void FinishWalkFrame()
    {
        _idleRenderElapsed = OutdoorIdleRenderInterval;
        if (_viewport.RenderTargetUpdateMode == SubViewport.UpdateMode.Always)
            _viewport.RenderTargetUpdateMode = IsVisibleInTree()
                ? SubViewport.UpdateMode.Once : SubViewport.UpdateMode.Disabled;
    }

    // Called immediately before draw, after simulation, input and camera updates.
    // The next visible process step schedules its normal full-resolution frame.
    internal void SkipCoveredFrame()
    {
        _viewport.RenderTargetUpdateMode = SubViewport.UpdateMode.Disabled;
        _idleRenderElapsed = OutdoorIdleRenderInterval;
    }

    private void RequestLiveRender()
    {
        // The action menu can still stage a conversation by hand while
        // the town is disabled. Draw every one of those camera steps.
        if (_viewport.RenderTargetUpdateMode == SubViewport.UpdateMode.Always) return;
        if (IsWalkViewport && !CanProcess())
        {
            _viewport.RenderTargetUpdateMode = SubViewport.UpdateMode.Once;
            _idleRenderElapsed = OutdoorIdleRenderInterval;
        }
        else _viewport.RenderTargetUpdateMode = SubViewport.UpdateMode.Always;
    }

    private bool ScheduleOutdoorRender(float delta, bool cameraMoving)
    {
        if (!GameOptions.LowGraphics || cameraMoving || delta <= 0f)
        {
            _idleRenderElapsed = 0f;
            RequestLiveRender();
            return true;
        }

        // Render every frame while following or rotating. A still Light-mode camera only redraws at 30 Hz.
        _idleRenderElapsed = Mathf.Min(_idleRenderElapsed + delta, OutdoorIdleRenderInterval * 2f);
        if (_idleRenderElapsed >= OutdoorIdleRenderInterval - 0.00001f || _viewport.RenderTargetUpdateMode == SubViewport.UpdateMode.Always)
        {
            _idleRenderElapsed = Mathf.Max(0f, _idleRenderElapsed - OutdoorIdleRenderInterval);
            _viewport.RenderTargetUpdateMode = SubViewport.UpdateMode.Once;
            return true;
        }
        return false;
    }

    internal void SetActive(bool active, bool insideBuilding = false)
    {
        // A doorway suspends the street camera for this visit. Actually
        // leaving the town (including from a room) releases its approach.
        if (!active && !insideBuilding) _gateTurn = null;
        // Also covers same-room dialogue and the offscreen staging of
        // returning survivors, before the camera is projected again.
        if (active && _walkQualityPending) ApplyViewportQuality();
        if (Visible == active)
        {
            return;
        }
        Visible = active;
        if (!active)
        {
            EndCameraDrag();
            _displayedGateFeet = null;
            _followReady = false;
            EndRoomReturn();
            HideOutdoorRain();
        }
        _idleRenderElapsed = 0f;
        if (active) RequestLiveRender();
        else _viewport.RenderTargetUpdateMode = SubViewport.UpdateMode.Disabled;
    }

    internal bool BeginFrame(Vector2 offset, float zoom, Color tint, float hour, float delta, float wetness,
        bool movingSubject, bool stageOnIdle = false)
    {
        SpinTownMills(delta);
        Vector2 centre = (new Vector2(TownView.Width, TownView.Height) / 2f - offset) / zoom;
        // Camera and character motion are independent at the edge of
        // the map. Only reuse the previous image when both are at rest.
        bool cameraMoving = TrackCamera(centre, zoom, delta);
        DrawingOutdoorFrame = ScheduleOutdoorRender(delta, cameraMoving || movingSubject);
        bool stageActors = DrawingOutdoorFrame || stageOnIdle;
        bool night = Daylight.IsNight(hour);
        SetOutdoorLight(hour, wetness);
        FrameStreetBatches();
        UpdateOutdoorRain(wetness);
        // The atlas already contains painted highlights. Keep enough headroom for the sun and post grade.
        // Let the last daylight wash out of the road continuously. The
        // street lamps can switch on without a second jump in paving colour.
        Color groundTint = tint.Darkened(0.18f * _lastDaylight).Lerp(TownNightFloorTint, 0.18f * _nightStrength);
        groundTint = groundTint.Lerp(new Color(0.94f, 0.945f, 0.99f), _grazingLight * 0.26f);
        SetTownGroundTint(groundTint.Darkened(Mathf.Max(0f, _townWetness) * 0.20f));
        if (_fieldTiledMaterials.Count > 0 && tint != _fieldDaylight)
        {
            UpdateFieldDaylight(tint);
        }

        SetLanternEmission(night);
        SetFieldBridgeLights();
        _bankWater?.Light(_nightStrength, _fieldRelief?.River, _gateLights, _lanternPaper);
        if (stageActors)
        {
            BeginActorFrame();
        }
        return stageActors;
    }

    internal bool DrawingOutdoorFrame { get; private set; }

    internal Vector2 GroundToView(Vector2 world) => ProjectToView(GroundActorSpatial(world));

    internal Vector2 ViewToGround(Vector2 view, float height = 0f)
    {
        Vector2 pixel = view * _renderDensity;
        Vector3 origin = _camera.ProjectRayOrigin(pixel);
        Vector3 direction = _camera.ProjectRayNormal(pixel);
        float distance = direction.Y < -0.001f ? (height - origin.Y) / direction.Y : _camera.Far;
        Vector3 at = origin + direction * Mathf.Clamp(distance, 0f, _camera.Far);
        return new Vector2(at.X, at.Z / DepthScale);
    }

    // Props, watch lights, and roof flags use the same four camera rays with different padding.
    internal Rect2 VisibleGround(float margin) => (_visibleGroundBounds ??=
        new Rect2(ViewToGround(Vector2.Zero), Vector2.Zero)
            .Expand(ViewToGround(new Vector2(TownView.Width, 0f)))
            .Expand(ViewToGround(new Vector2(0f, TownView.Height)))
            .Expand(ViewToGround(new Vector2(TownView.Width, TownView.Height)))).Grow(margin);

    internal const float BillboardAlphaThreshold = 0.4f;

    private Vector3 SpriteOrigin(Vector2 feet) => GroundActorSpatial(feet, _fieldRelief is null ? 0.15f : 0.75f);

    internal void AddSprite(Texture2D sheet, Rect2 source, Vector2 feet, Vector2 offset, Color tint, bool flip = false,
        bool markOcclusion = false, float pixelSize = 1f, Vector4? light = null) =>
        AddBillboard(sheet, source, SpriteOrigin(feet), offset, tint, flip, markOcclusion, pixelSize, light);

    internal bool TrySpritePixel(Vector2 pointer, Vector2 feet, Vector2 size, Vector2 offset, out Vector2 pixel, out float depth)
    {
        Vector3 origin = SpriteOrigin(feet);
        Transform3D camera = _camera.GlobalTransform;
        depth = (camera.Origin - origin).Dot(camera.Basis.Z);
        pixel = default;
        if (depth <= _camera.Near || depth >= _camera.Far)
        {
            return false;
        }

        // The caller supplies the billboard size and offset in world units.
        Vector2 corner = offset - size * 0.5f;
        Vector2 topLeft = ProjectToView(origin + camera.Basis.X * corner.X - camera.Basis.Y * corner.Y);
        Vector2 bottomRight = ProjectToView(origin + camera.Basis.X * (corner.X + size.X) - camera.Basis.Y * (corner.Y + size.Y));
        Vector2 extent = bottomRight - topLeft;
        if (!new Rect2(topLeft, extent).HasPoint(pointer))
        {
            return false;
        }

        pixel = (pointer - topLeft) / extent * size;
        return true;
    }

    internal void AddBoatPassenger(Texture2D sheet, Rect2 source, Vector3 deck, Color tint, bool flip, bool markOcclusion = false) =>
        AddBillboard(sheet, source, deck, new Vector2(0f, 3f - source.Size.Y * 0.5f), tint, flip,
            markOcclusion, pixelSize: UnitSprites.PersonDisplayScale);

    private void AddBillboard(Texture2D sheet, Rect2 source, Vector3 feet, Vector2 offset, Color tint, bool flip,
        bool markOcclusion, float pixelSize = 1f, Vector4? light = null, Vector3 seatLayer = default)
    {
        int index = _used++;
        bool wasHidden = index >= _visibleBillboards && index < _billboards.Count;
        if (index == _billboards.Count)
        {
            var sprite = new Sprite3D
            {
                PixelSize = 1f,
                RegionEnabled = true,
                Billboard = BaseMaterial3D.BillboardModeEnum.Enabled,
                TextureFilter = BaseMaterial3D.TextureFilterEnum.Nearest,
                AlphaCut = SpriteBase3D.AlphaCutMode.Discard,
                AlphaScissorThreshold = BillboardAlphaThreshold,
            };
            _viewport.AddChild(sprite);
            _billboards.Add(new BillboardSlot(sprite));
        }
        BillboardSlot slot = _billboards[index];
        slot.Attachment = default;
        Sprite3D drawn = slot.Sprite;
        if (light.HasValue || slot.Dressed)
            DressBillboard(slot, sheet, tint, light, RoomCast(feet, seatLayer, offset.X * pixelSize));
        // Compare the last values here to avoid native reads and unchanged writes on every staged actor.
        if (slot.PixelSize != pixelSize)
        {
            drawn.PixelSize = pixelSize;
            slot.PixelSize = pixelSize;
        }
        if (!ReferenceEquals(slot.Sheet, sheet))
        {
            drawn.Texture = sheet;
            slot.Sheet = sheet;
        }
        if (slot.Source != source)
        {
            drawn.RegionRect = source;
            slot.Source = source;
        }
        if (slot.Offset != offset)
        {
            drawn.Offset = new Vector2(offset.X, -offset.Y);
            slot.Offset = offset;
        }
        if (slot.Feet != feet)
        {
            drawn.Position = feet;
            slot.Feet = feet;
        }
        if (slot.Flip != flip)
        {
            drawn.FlipH = flip;
            slot.Flip = flip;
        }
        // The costume shader supplies its own dye. Modulate rebuilds the
        // Sprite3D mesh, so keep that cache solely for the next plain prop.
        if (!slot.Dressed && slot.Tint != tint)
        {
            drawn.Modulate = tint;
            slot.Tint = tint;
        }
        if (wasHidden)
        {
            drawn.Show();
        }
        if (markOcclusion)
        {
            ShowOccludedHero(sheet, source, feet, offset, flip, pixelSize, tint);
        }
    }

    private sealed class BillboardSlot(Sprite3D sprite)
    {
        public Sprite3D Sprite { get; } = sprite;
        public Texture2D? Sheet;
        public Rect2 Source;
        public Vector2 Offset;
        public Vector3 Feet;
        public bool Flip;
        public Color Tint = Colors.White;
        public ShaderMaterial? Costume;
        public Color CostumeTint;
        public Vector4 Light;
        public Vector4 RoomCast;
        public ActorAttachment Attachment;
        public bool Dressed;

        public float PixelSize = 1f;
    }

    private void BeginActorFrame()
    {
        // A hidden room preview owns its own one-shot render schedule.
        if (RoomView && Visible) RequestLiveRender();
        _paperLights.Clear();
        _shoulderStep = Vector2.Zero;
        _handLight = null;
        _used = 0;
        _contactsUsed = 0;
        _heroSilhouetteUsed = false;
    }

    internal void EndFrame()
    {
        PresentPaperLights();
        for (int i = _used; i < _visibleBillboards; i++)
        {
            _billboards[i].Sprite.Hide();
        }
        _visibleBillboards = _used;
        for (int i = _contactsUsed; i < _visibleContacts; i++)
        {
            _contacts[i].Node.Hide();
        }
        _visibleContacts = _contactsUsed;
        if (!_heroSilhouetteUsed && _heroSilhouetteShown)
        {
            _heroSilhouette!.Hide();
            _heroSilhouetteShown = false;
        }
    }

    internal void AddContact(Vector2 feet, bool field = false, float scale = 1f, float? surface = null)
    {
        int index = _contactsUsed++;
        bool wasHidden = index >= _visibleContacts && index < _contacts.Count;
        if (index == _contacts.Count)
        {
            var contact = new MeshInstance3D { Mesh = _contactMesh };
            _viewport.AddChild(contact);
            _contacts.Add(new ContactSlot(contact));
        }
        ContactSlot slot = _contacts[index];
        if (slot.Scale != scale)
        {
            slot.Node.Scale = new Vector3(scale, 1f, scale);
            slot.Scale = scale;
        }
        Vector2 at = feet + Vector2.Right * scale;
        Vector3 position = surface is { } level ? Spatial(at, level + 0.42f)
            : field ? GroundActorSpatial(at, 0.42f)
            : Spatial(at, TryTownBridgeHeight(feet, out float bridge) ? bridge + 0.08f
                : RoomView ? RoomStepHeight(feet) + 0.12f
                : EstateView || PreviewSize != Vector2I.Zero ? 0.12f : -0.12f);
        if (slot.Position != position)
        {
            slot.Node.Position = position;
            slot.Position = position;
        }
        if (wasHidden)
        {
            slot.Node.Show();
        }
    }

    private sealed class ContactSlot(MeshInstance3D node)
    {
        public MeshInstance3D Node { get; } = node;
        public Vector3 Position;
        public float Scale = 1f;
    }

    public override void _Draw() =>
        DrawTextureRect(_viewport.GetTexture(), new Rect2(Vector2.Zero, RenderSize), false);

    private static Vector3 Spatial(Vector2 feet, float height = 0f) =>
        new(feet.X, height, feet.Y * DepthScale);
}
