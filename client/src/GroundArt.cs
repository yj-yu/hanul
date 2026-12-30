using System.Text.Json;
using System.Text.Json.Serialization;
using Godot;
using Hanul.Client.Campaign;
using Hanul.Sim.Battle;
using Hanul.Sim.Content;

namespace Hanul.Client;

/// <summary>
/// The battlefield ground made by tools/mappaint/ground.py: a seamless texture per terrain, the feature tiles the field
/// shader lays over it (water, shallows, road, marsh) and a sheet of decorations (trees, rocks, reeds) that the scene
/// scatters by seed along the woods, marshes, shores and hills of the simulation's <see cref="Battlefield"/>. Purely for the eye.
/// </summary>
public sealed partial class GroundArt
{
    private const string Root = "res://assets/ground/";

    internal const string PaintedPixelSampling = """
        vec2 painted_texels(vec2 p, vec2 dx, vec2 dy) {
            // Keep sharp clusters on magnified textures and preserve continuous mip selection at a distance.
            vec2 footprint = clamp(abs(dx) + abs(dy), vec2(0.24), vec2(1.0));
            vec2 centre = p - vec2(0.5);
            vec2 edge = clamp(vec2(0.5) + (fract(centre) - vec2(0.5)) / footprint, vec2(0.0), vec2(1.0));
            return floor(centre) + edge + vec2(0.5);
        }
        """;

    private const string FieldShaderCode = """
        shader_type canvas_item;

        uniform sampler2D cells : filter_linear, repeat_disable;
        uniform sampler2D cells2 : filter_linear, repeat_disable;
        uniform float water_frame;
        uniform float rain_frame;
        #if RELIEF_GROUND
        uniform sampler2D base_tex : filter_linear_mipmap_anisotropic, repeat_enable;
        uniform sampler2D forest_tex : filter_linear_mipmap_anisotropic, repeat_enable;
        uniform sampler2D road_tex : filter_linear_mipmap_anisotropic, repeat_enable;
        uniform sampler2D marsh_tex : filter_linear_mipmap_anisotropic, repeat_enable;
        #else
        uniform sampler2D base_tex : filter_nearest, repeat_enable;
        uniform sampler2D forest_tex : filter_nearest, repeat_enable;
        uniform sampler2D road_tex : filter_nearest, repeat_enable;
        uniform sampler2D marsh_tex : filter_nearest, repeat_enable;
        #endif
        uniform sampler2D water_tex : filter_nearest, repeat_enable;
        uniform sampler2D shallow_tex : filter_nearest, repeat_enable;
        #if LANDSCAPE_DETAIL || RELIEF_GROUND
        uniform vec3 dry_tint = vec3(0.64, 0.50, 0.27);
        uniform vec3 lush_tint = vec3(0.29, 0.38, 0.21);
        #endif
        #if COAST_RELIEF
        const bool ocean = true;
        const bool farmland = false;
        const bool rock_ridges = false;
        const bool alpine = false;
        #else
        #if LANDSCAPE_DETAIL
        uniform bool farmland = false;
        uniform bool rock_ridges = false;
        #endif
        uniform bool ocean = false;
        #endif
        #if RELIEF_GROUND
        uniform float ground_night = 0.0;
        uniform bool has_cliffs = false;
        uniform bool painted_forest = false;
        #if !COAST_RELIEF
        uniform bool alpine = false;
        uniform bool woodland = false;
        #endif
        uniform sampler2D edge_tex : filter_linear_mipmap_anisotropic, repeat_enable;
        #endif
        uniform float field_px = 3200.0;
        uniform float tile_px = 128.0;
        uniform float wet : hint_range(0.0, 1.0) = 0.0;
        uniform float snow : hint_range(0.0, 1.0) = 0.0;

        varying vec2 px;
        #if RELIEF_GROUND
        """ + "\n" + PaintedPixelSampling + "\n" + """
        #endif

        const int BAYER[16] = int[16](0, 8, 2, 10, 12, 4, 14, 6, 3, 11, 1, 9, 15, 7, 13, 5);

        void vertex() {
            px = VERTEX;
        }

        float dither(vec2 p) {
            ivec2 i = ivec2(mod(floor(p / 2.0), 4.0));
            return (float(BAYER[i.y * 4 + i.x]) + 0.5) / 16.0 - 0.5;
        }

        float hash(vec2 p) {
            return fract(sin(dot(p, vec2(127.1, 311.7))) * 43758.5453);
        }

        float noise(vec2 p) {
            vec2 i = floor(p);
            vec2 f = fract(p);
            f = f * f * (3.0 - 2.0 * f);
            return mix(mix(hash(i), hash(i + vec2(1.0, 0.0)), f.x), mix(hash(i + vec2(0.0, 1.0)), hash(i + vec2(1.0, 1.0)), f.x), f.y);
        }

        vec3 sample_ground(sampler2D art, vec2 uv, vec2 dx, vec2 dy) {
            #if RELIEF_GROUND
            return textureGrad(art, uv, dx, dy).rgb;
            #else
            return texture(art, uv).rgb;
            #endif
        }

        vec3 shade_land(vec4 m, vec4 m2, vec2 tuv, vec2 tile_dx, vec2 tile_dy, float d, vec2 cell) {
            vec3 col = sample_ground(base_tex, tuv, tile_dx, tile_dy);
            #if LANDSCAPE_DETAIL
            float patch = m2.b + d * 0.055;
            float dry = smoothstep(0.52, 0.76, patch);
            float lush = 1.0 - smoothstep(0.26, 0.49, patch);
            if (farmland) {
                // A strip of turned earth follows a low patch of the simulated pasture.
                // Keep its broken ridges in field pixels and let the grass return at both ends.
                float blades = dot(col, vec3(.24,.61,.15));
                vec3 straw = dry_tint * (.51 + 1.09 * blades);
                vec3 green = lush_tint * (.49 + 1.04 * blades);
                col = mix(col, straw, dry * .81);
                col = mix(col, green, lush * .72);
                float ridge = dot(cell, vec2(.016,.054)) + blades * .69 + m2.b * .81;
                float strip = smoothstep(.62, .82, patch) * (1. - smoothstep(.06,.38, max(max(m.r,m.b),max(m.g,m2.r))));
                strip *= 1. - smoothstep(.0,.15,m2.g);
                float swath = smoothstep(.11,.29,fract(ridge)) * (1. - smoothstep(.29,.67,fract(ridge)));
                col *= 1.0 - strip * (.028 + .136 * swath);
                col += vec3(.14,.095,.034) * (strip * step(.78,fract(ridge)) * smoothstep(.35,.68,blades));
            } else {
                col = mix(col, dry_tint, dry * 0.70);
                col = mix(col, lush_tint, lush * 0.60);
            }
            #elif RELIEF_GROUND
            // Use an existing mask channel for broad changes of meadow colour on grand fields.
            float dry = smoothstep(0.48, 0.79, m2.b);
            float lush = 1.0 - smoothstep(0.20, 0.49, m2.b);
            float land_pigment = 1.0 - smoothstep(0.05, 0.32, m.g);
            col = mix(col, dry_tint, dry * 0.54 * land_pigment);
            col = mix(col, lush_tint, lush * 0.49 * land_pigment);
            #endif
            #if RELIEF_GROUND
            if (alpine) {
                // Avoid double outlines where the tile edge crosses a bank.
                col *= 1.0 + 0.10 * smoothstep(0.12, 0.87, m.b + d * 0.08);
            } else {
            #endif
            if (m.b + d * 0.3 > 0.5) {
                #if LANDSCAPE_DETAIL
                if (rock_ridges) {
                    vec3 exposed = sample_ground(road_tex, tuv * 1.33, tile_dx * 1.33, tile_dy * 1.33) * vec3(0.94, 0.96, 1.04);
                    col = mix(col, exposed, 0.31 + dry * 0.40);
                }
                #endif
                #if LANDSCAPE_DETAIL
                if (ocean) {
                    col = mix(col, vec3(0.55, 0.51, 0.38), 0.24) * 1.03;
                } else {
                    col = col * 1.10 + vec3(0.03);
                }
                #else
                col = col * 1.10 + vec3(0.03);
                #endif
            }
            if (m.b > 0.5 && m.b + d * 0.1 < 0.6) {
                #if LANDSCAPE_DETAIL
                col = ocean ? col * 1.04 : col * 1.12 + vec3(0.05);
                #else
                col = col * 1.12 + vec3(0.05);
                #endif
            }
            if (m.b + d * 0.1 > 0.3 && m.b <= 0.5) {
                col *= 0.74;
            }
            #if RELIEF_GROUND
            }
            #endif
            #if RELIEF_GROUND
            if (ocean) {
                // The travel atlas already has the sand and the short blades
                // that grow on it. Let sheltered hollows go green before the
                // dark line of the trees, keeping the wet foreshore clear.
                vec3 blades = sample_ground(forest_tex, tuv * 1.76, tile_dx * 1.76, tile_dy * 1.76);
                float shelter = 1.0 - smoothstep(0.30, 0.67, m2.b + d * 0.06 - m.b * 0.14);
                float growth = (0.12 + 0.65 * shelter) * (1.0 - smoothstep(0.04, 0.17, m.g));
                float wood = smoothstep(0.12, 0.76, m.r);
                col = mix(col * vec3(0.86, 0.91, 0.96), blades * (1.12 - 0.38 * wood), max(growth, wood));
            } else
            #endif
            if (m.r + d * 0.35 > 0.5) {
                col = sample_ground(forest_tex, tuv, tile_dx, tile_dy);
            }
            #if LANDSCAPE_DETAIL
            else {
                col *= 1.0 - 0.35 * m.r;
            }
            #endif
            if (m2.r + d * 0.35 > 0.5) {
                col = sample_ground(marsh_tex, tuv, tile_dx, tile_dy);
            }
            #if LANDSCAPE_DETAIL
            #if !RELIEF_GROUND
            float cliff = smoothstep(0.45, 0.83, m.a + d * 0.09);
            if (cliff > 0.0) {
                vec3 seams = sample_ground(road_tex, tuv * 0.87, tile_dx * 0.87, tile_dy * 0.87) * vec3(0.91, 1.03, 1.17);
                vec3 cliffRock = mix(vec3(0.49, 0.48, 0.43), seams, 0.64);
                float strata = fract(dot(floor(px / 2.0) * 2.0, vec2(0.009, 0.041)));
                cliffRock *= mix(0.83, 1.16, patch) * (strata > 0.82 ? 0.79 : 1.0);
                col = mix(col, cliffRock, cliff * 0.94);
            }
            #endif
            col *= 1.0 - smoothstep(0.05, 0.52, m.a) * 0.14;
            if (m2.a > 0.08) {
                vec3 yard = sample_ground(road_tex, tuv * 1.35, tile_dx * 1.35, tile_dy * 1.35) * vec3(1.05, 1.05, 0.98);
                float court = 1.0 - smoothstep(0.52, 0.80, m2.a);
                yard = mix(yard, vec3(0.59, 0.51, 0.40), court * 0.38);
                col = mix(col, yard, smoothstep(0.08, 0.54, m2.a) * 0.89);
            }
            #endif
            #if RELIEF_GROUND
            if (m2.g > 0.10) {
                // The filtered road coverage gives a continuous contour on
                // both sides of a bend, even on a one-cell trail. Pick out
                // the wheel runs inside it and let the old soil show between.
                vec3 gravel = sample_ground(road_tex, tuv, tile_dx, tile_dy);
                float grit = dot(gravel, vec3(0.25, 0.60, 0.15)) - 0.46;
                float edge = m2.g + grit * 0.48 + d * 0.12;
                float shoulder = smoothstep(0.13, 0.72, edge);
                float wear = smoothstep(0.48, 0.78, edge) * (1.0 - smoothstep(0.78, 0.98, edge));
                vec3 path = mix(gravel, dry_tint, 0.38) * (0.91 + m2.b * 0.18);
                // A wheel packs down the middle of each rut. Its outer lip catches the light.
                float lip = smoothstep(.29,.43,edge) * (1. - smoothstep(.44,.58,edge));
                path = path * (1. - .15 * wear) + vec3(.089,.070,.048) * lip;
                path += vec3(.057,.042,.023) * smoothstep(.83,.99,edge);
                col = mix(col, path, shoulder * (0.83 + 0.17 * wear));
            }
            #elif LANDSCAPE_DETAIL
            float shoulder = smoothstep(0.12, 0.51, m2.g + d * 0.12);
            if (shoulder > 0.0) {
                vec3 track = sample_ground(road_tex, tuv, tile_dx, tile_dy) * mix(0.91, 1.15, patch);
                track = mix(track, dry_tint, (1.0 - m2.g) * 0.34);
                col = mix(col, track, shoulder);
            }
            #else
            if (m2.g + d * 0.3 > 0.5) {
                col = sample_ground(road_tex, tuv, tile_dx, tile_dy);
            }
            #endif
            #if RELIEF_GROUND
            if (has_cliffs && m.a > 0.36) {
                float cliffMask = smoothstep(0.39, 0.79, m.a + d * 0.08);
                float grain = dot(col, vec3(0.3, 0.55, 0.15));
                vec3 stone = mix(vec3(0.29, 0.32, 0.33), vec3(grain) * vec3(0.96, 1.02, 1.06), 0.74);
                // Offset the horizontal layers with existing stone grain so faces break into irregular shelves.
                float strata = fract(dot(floor(px / 2.0) * 2.0, vec2(0.007, 0.047)) + grain * 0.52);
                stone *= mix(1.0, 0.73, smoothstep(0.75, 0.90, strata));
                col = mix(col, stone, cliffMask * 0.93);
            }
            #endif
            // Weather settles on the land: rain darkens the earth and pools in puddles that ripple and catch the sky,
            // snow lies in drifts that thin under trees and on the trodden road. Both grow as the battle goes on.
            bool land = m.g + d * 0.16 <= 0.2;
            if (land && wet > 0.0) {
                col *= 1.0 - 0.16 * wet;
                float pool = noise(cell / 46.0) * 0.7 + noise(cell / 13.0) * 0.3;
                if (m.r < 0.5 && pool + d * 0.08 > 1.0 - 0.22 * wet) {
                    vec3 sky = vec3(0.40, 0.47, 0.58);
                    col = mix(col * 0.55, sky, 0.55);
                    if (pool + d * 0.08 > 1.05 - 0.22 * wet && hash(cell / 2.0) > 0.9) {
                        col += vec3(0.10, 0.12, 0.15);
                    }
                    float drop = hash(floor(cell / 6.0) + rain_frame);
                    if (drop > 0.985) {
                        col += vec3(0.16, 0.18, 0.2);
                    }
                }
            }
            if (land && snow > 0.0) {
                float drift = noise(cell / 38.0) * 0.6 + noise(cell / 9.0) * 0.4;
                float cover = snow * (m.r + d * 0.35 > 0.5 ? 0.55 : 1.0) * (m2.g + d * 0.3 > 0.5 ? 0.45 : 1.0);
                if (drift + d * 0.25 < cover * 1.2 - 0.1) {
                    float lum = dot(col, vec3(0.3, 0.55, 0.15));
                    vec3 white = mix(vec3(0.60, 0.66, 0.78), vec3(0.80, 0.83, 0.88), clamp(lum * 2.2, 0.0, 1.0));
                    col = drift + d * 0.25 < cover * 1.2 - 0.2 ? white : mix(col, white, 0.5);
                }
            }
            return col;
        }

        void fragment() {
            vec2 cuv = px / field_px;
            vec4 m = texture(cells, cuv);
            vec4 m2 = texture(cells2, cuv);
            vec2 tuv = floor(px) / tile_px;
            float d = dither(px);
            vec2 tile_dx = vec2(0.0);
            vec2 tile_dy = vec2(0.0);
            #if RELIEF_GROUND
            float apron = length(px - clamp(px, vec2(0.0), vec2(field_px)));
            // Roads and yards terminate with the battlefield rather than smearing along the far collar.
            m2.ga *= 1.0 - smoothstep(0.0, 0.08 * field_px, apron);
            // Keep painted edges stable in both directions as low-angle views squeeze the distant field.
            vec2 world_dx = dFdx(px);
            vec2 world_dy = dFdy(px);
            float span = max(length(world_dx), length(world_dy));
            tuv = painted_texels(px, world_dx, world_dy) / tile_px;
            tile_dx = world_dx / tile_px;
            tile_dy = world_dy / tile_px;
            d *= 1.0 - smoothstep(0.63, 1.8, span);
            #endif
            float w = m.g + d * 0.16;
            vec2 cell = floor(px / 2.0) * 2.0;
            vec3 col;
            if (w > 0.28) {
                // Water covers the landscape completely. Only the transition band needs both water tiles.
                vec2 drift = vec2(water_frame, 0.0);
                vec2 waterPx = floor(px);
                #if LANDSCAPE_DETAIL
                waterPx = cell;
                drift = floor(drift * 0.5) * 2.0;
                if (w >= 0.76) {
                    col = texture(water_tex, (waterPx + drift * 2.0) / tile_px).rgb;
                } else {
                    col = texture(shallow_tex, (waterPx + drift) / tile_px).rgb;
                    if (w > 0.56) {
                        vec3 deepWater = texture(water_tex, (waterPx + drift * 2.0) / tile_px).rgb;
                        col = mix(col, deepWater, smoothstep(0.56, 0.76, w));
                    }
                }
                if (ocean && w < 0.56) {
                    float breakLine = sin(dot(waterPx, vec2(0.068, 0.037)) - drift.x * 0.19);
                    float spray = smoothstep(0.28, 0.40, w) * (1.0 - smoothstep(0.44, 0.56, w));
                    col += vec3(0.22, 0.31, 0.29) * spray * smoothstep(0.24, 0.92, breakLine);
                }
                #else
                if (w > 0.62) {
                    col = texture(water_tex, (waterPx + drift * 2.0) / tile_px).rgb;
                } else {
                    col = texture(shallow_tex, (waterPx + drift) / tile_px).rgb;
                }
                #endif
            } else {
                col = shade_land(m, m2, tuv, tile_dx, tile_dy, d, cell);
                if (w > 0.2) {
                    #if RELIEF_GROUND
                    col *= mix(0.87, 0.63, smoothstep(0.20, 0.28, w));
                    #elif LANDSCAPE_DETAIL
                    vec3 bank = mix(dry_tint * 0.77, vec3(0.62, 0.63, 0.51), smoothstep(0.21, 0.28, w));
                    col = mix(col, bank, 0.64);
                    #else
                    col = mix(col, vec3(0.80, 0.74, 0.55), 0.85);
                    #endif
                }
            }
            COLOR = vec4(col, 1.0);
        }
        """;

    private readonly Manifest _manifest;
    private readonly Dictionary<string, ImageTexture?> _tiles = new(StringComparer.Ordinal);
    private readonly Dictionary<(bool Relief, bool Detail, bool Coast), Shader> _fieldShaders = new();

    private readonly Dictionary<string, (Texture2D Sheet, DecorCell Cell)> _drawn = new(StringComparer.Ordinal);

    private GroundArt(Manifest manifest, ImageTexture decor)
    {
        _manifest = manifest;
        Decor = decor;
        LoadDrawn();
    }

    /// <summary>The Higgsfield terrain pieces (hf/decor.png, cut by tools/higgsfield/sheet.py --atlas terrain); they win by name.</summary>
    private void LoadDrawn()
    {
        string json = Godot.FileAccess.FileExists(Root + "hf/decor.json") ? Godot.FileAccess.GetFileAsString(Root + "hf/decor.json") : string.Empty;
        ImageTexture? sheet = string.IsNullOrEmpty(json) ? null : LoadPng(Root + "hf/decor.png");
        if (sheet is null)
        {
            return;
        }

        foreach ((Variant key, Variant value) in Json.ParseString(json).AsGodotDictionary()["pieces"].AsGodotDictionary())
        {
            var p = value.AsGodotDictionary();
            int h = p["h"].AsInt32();
            _drawn[key.AsString()] = (sheet, new DecorCell(p["x"].AsInt32(), p["y"].AsInt32(), p["w"].AsInt32(), h, h - 1));
        }
    }

    /// <summary>A decoration's cell by name: the drawn sheet's first, then the painted one's.</summary>
    private bool Cell(string name, out Texture2D? sheet, out DecorCell? cell)
    {
        if (_drawn.TryGetValue(name, out var drawn))
        {
            (sheet, cell) = drawn;
            return true;
        }

        sheet = null;
        return _manifest.Decor.TryGetValue(name, out cell);
    }

    /// <summary>The texture a decoration is cut from.</summary>
    public Texture2D SheetOf(Decoration piece) => piece.Sheet ?? Decor;

    /// <summary>The decoration sheet; <see cref="Decoration.Source"/> cuts one piece out of it.</summary>
    public ImageTexture Decor { get; }

    // Field and street use the same read-only atlas and per-terrain tile cache.
    private static readonly Lazy<GroundArt?> CampaignArt = new(Load);
    internal static GroundArt? Campaign => CampaignArt.Value;

    public static GroundArt? Load()
    {
        string json = Godot.FileAccess.GetFileAsString(Root + "ground.json");
        if (string.IsNullOrEmpty(json))
        {
            return null;
        }

        Manifest? manifest;
        try
        {
            manifest = JsonSerializer.Deserialize(json, GroundArtJson.Default.Manifest);
        }
        catch (JsonException error)
        {
            GD.PushError($"Bad ground manifest: {error.Message}");
            return null;
        }

        ImageTexture? decor = manifest is null ? null : LoadPng(Root + "decor.png");
        return manifest is null || decor is null ? null : new GroundArt(manifest, decor);
    }

    /// <summary>The seamless ground of a terrain, or of the plain when that terrain has none.</summary>
    public ImageTexture? Tile(string terrain) =>
        CachedTile(Array.IndexOf(_manifest.Terrains, terrain) >= 0 ? terrain : "plain");

    private ImageTexture? CachedTile(string key)
    {
        if (!_tiles.TryGetValue(key, out ImageTexture? texture))
        {
            texture = LoadPng(Root + key + ".png", mipmaps: true);
            _tiles[key] = texture;
        }

        return texture;
    }

    // llvmpipe can return black samples on magnified ground at grazing angles.
    // Only change its sampler when compiling the shader, preserving hardware anisotropy.
    internal static string GroundSampling(string code) =>
        RenderingServer.GetVideoAdapterName().Contains("llvmpipe", StringComparison.OrdinalIgnoreCase)
            ? code.Replace("filter_linear_mipmap_anisotropic", "filter_linear_mipmap", StringComparison.Ordinal)
            : code;

    /// <summary>Lets the weather lie on a field drawn with <see cref="FieldMaterial"/>: how wet and how snowed-over it is.</summary>
    public static void Settle(ShaderMaterial? material, float wet, float snow)
    {
        material?.SetShaderParameter("wet", wet);
        material?.SetShaderParameter("snow", snow);
    }

    /// <summary>A material that shades the field's woods, hills, water, road and marsh over the terrain's ground.</summary>
    public ShaderMaterial FieldMaterial(Battlefield field, string terrain, bool relief = false)
    {
        ArgumentNullException.ThrowIfNull(field);
        bool detail = field.Size < BattleSetup.GrandFieldSize;
        bool coast = relief && field.Terrain == Terrain.Coast;
        // Keep one extra program for ordinary coastal fields. Its terrain type
        // cannot change, but cliffs, paint, weather, lights and wakes still can.
        bool coastProgram = coast && detail;
        var key = (relief, detail, coastProgram);
        if (!_fieldShaders.TryGetValue(key, out Shader? shader))
        {
            string code = FieldShaderCode.Replace("shader_type canvas_item;",
                $"shader_type canvas_item;\n#define LANDSCAPE_DETAIL {(detail ? 1 : 0)}\n#define RELIEF_GROUND {(relief ? 1 : 0)}\n#define COAST_RELIEF {(coastProgram ? 1 : 0)}");
            if (relief)
            {
                code = GroundSampling(code);
                code = code
                    .Replace("shader_type canvas_item;", "shader_type spatial; render_mode unshaded, cull_disabled;")
                    .Replace("varying vec2 px;", """
                        varying vec2 px;
                        varying vec3 ground_normal;
                        varying float ground_height;
                        varying float slope_open;
                        varying float lamplight;
                        uniform int bearer_count;
                        uniform vec4 bearers[8];
                        uniform vec4 cart_bed;
                        uniform vec2 water_flow;
                        uniform float moonlight;
                        uniform float wave_clock;
                        uniform int wake_count;
                        uniform vec4 ford_wakes[8];
                        uniform vec3 sun_direction;
                        uniform vec3 sun_tint;
                        uniform vec4 distance_air : source_color = vec4(0.58, 0.64, 0.67, 1.0);
                        uniform float sun_strength;
                        uniform float ground_stretch;
                        uniform float ground_offset;
                        uniform vec2 ground_right;
                        uniform vec2 ground_depth;
                        uniform float mesh_stretch;
                        """)
                    // Keep coarse dithering on land. On a ford it otherwise breaks a single shallow surface into dark and bright squares.
                    .Replace("float w = m.g + d * 0.16;", "float w = m.g + d * 0.028;")
                    .Replace("waterPx = cell;", string.Empty)
                    .Replace("px = VERTEX;", """
                        px = UV;
                        vec2 slope = vec2(NORMAL.x, NORMAL.z * mesh_stretch);
                        ground_height = VERTEX.y;
                        // Evaluate light at the corners of each walkable tile.
                        // Interpolation keeps it on the two actual triangles
                        // even as the camera tilts, without a per-pixel loop.
                        lamplight = 0.0;
                        for (int i = 0; i < bearer_count; i++) {
                            vec4 torch = bearers[i];
                            vec2 gap = px - torch.xy;
                            float pool = max(0.0, 1.0 - dot(gap, gap) * torch.w);
                            lamplight = max(lamplight, torch.z * pool * pool);
                        }
                        slope_open = NORMAL.y * inversesqrt(max(0.001, dot(slope, slope) + NORMAL.y * NORMAL.y));
                        ground_normal = vec3(dot(slope, ground_right), NORMAL.y, dot(slope, ground_depth) / ground_stretch);
                        VERTEX.x = dot(px, ground_right);
                        VERTEX.z = (dot(px, ground_depth) + ground_offset * VERTEX.y) * ground_stretch;
                        """)
                    .Replace("COLOR = vec4(col, 1.0);", """
                        float light = dot(normalize(ground_normal), sun_direction);
                        float slopeLight = light - sun_direction.y;
                        float directional = 1.0 + slopeLight * (0.58 + 0.89 * sun_strength);
                        // Fill the steep exposed faces with reflected sky light.
                        float rockFill = smoothstep(0.32, 0.72, m.a);
                        #if LANDSCAPE_DETAIL
                        directional = max(directional, 0.37 + 0.25 * rockFill);
                        if (ocean) {
                            directional = min(directional, 1.24);
                        }
                        #else
                        if (has_cliffs && m.b > 0.18) {
                            directional = max(directional, 0.38 + 0.25 * rockFill);
                        }
                        #endif
                        float warmFace = smoothstep(-0.08, 0.43, slopeLight) * sun_strength;
                        vec3 bounced = mix(vec3(0.81, 0.92, 1.0), vec3(1.13, 1.11, 1.08) * sun_tint, warmFace);
                        vec3 lit = col * directional * mix(vec3(1.0), bounced, min(abs(slopeLight) * 0.95, 0.57));
                        #if !COAST_RELIEF
                        if (w <= 0.28 && alpine) {
                            // A continuous alpine meadow, with slate showing through where the
                            // turf thins. The broad mottling comes from the field, not camera space.
                            float stone = smoothstep(0.03, 0.95, m.a);
                            float face = 1.0 - smoothstep(0.94, 0.997, slope_open);
                            float high = smoothstep(4.0, 26.0, ground_height);
                            float exposure = max(stone, high * (0.30 + 0.58 * face));
                            float luma = dot(col, vec3(0.29, 0.56, 0.15));
                            float clear = 1.0 - max(max(m2.g, m2.a), max(m.r, m2.r));
                            float mineral = smoothstep(0.37, 0.66, m2.b + 0.38 * (luma - 0.45) + 0.04 * d);
                            vec3 moss = mix(vec3(0.218, 0.388, 0.36), vec3(0.60, 0.59, 0.35), mineral);
                            vec3 slate = mix(vec3(0.28, 0.37, 0.45), vec3(0.58, 0.62, 0.65), mineral);
                            vec3 rock = mix(moss, slate, clamp(exposure + stone * 0.35, 0.0, 1.0));
                            vec3 pigment = mix(col, rock * (0.63 + 0.83 * luma), clear * 0.86 * (1.0 - snow));
                            // Low sky bounces into shadows. Avoid hard black bands on the back of slopes.
                            float sunward = clamp(slopeLight * 3.2, -1.0, 1.0);
                            vec3 ambient = mix(vec3(0.64, 0.83, 1.03), vec3(1.0), smoothstep(-0.88, 0.25, sunward));
                            lit = pigment * ambient * clamp(directional, 0.79, 1.24);
                            lit += vec3(0.13, 0.105, 0.055) * max(sunward, 0.0) * sun_strength;
                            lit += vec3(0.025, 0.04, 0.07) * (1.0 - max(sunward, 0.0));
                        }
                        if (w <= 0.28 && woodland) {
                            // Litter in the deep woods, moss on the banks and warm clearings.
                            // Keep the cool canopy tied to the same cells as troop concealment.
                            float canopy = smoothstep(0.13, 0.82, m.r);
                            float clear = 1.0 - smoothstep(.04, .36, max(max(m2.g, m2.a), max(m.g, m2.r)));
                            float leaf = dot(col, vec3(.24, .61, .15));
                            vec3 grass = sample_ground(edge_tex, tuv * .9, tile_dx * .9, tile_dy * .9);
                            float growth = smoothstep(.33, .67, 1. - m2.b + .34 * (grass.g - .40) + d * .05);
                            float density = clear * (.10 + growth * .56) * (1. - .81 * canopy) * (1. - snow);
                            vec3 bank = grass * vec3(.83, .95, 1.23) * (.69 + .81 * leaf);
                            bank += vec3(.003, .018, .039) * growth;
                            lit = mix(lit, bank * clamp(directional, .72, 1.21), density);
                            lit *= mix(vec3(1.06, 1.01, .91), vec3(.63, .83, .89), canopy);
                            lit += vec3(.006, .032, .067) * canopy * (1. - ground_night);
                            // Patches of sunlight stay fixed in world space across pans and zooms.
                            float gap = smoothstep(.5, .64, .38 * leaf + .49 * grass.g + .34 * m2.b);
                            lit += vec3(.099, .073, .028) * gap * clear * (1. - .76 * canopy) * sun_strength;
                        }
                        #endif
                        if (w <= 0.28 && ocean) {
                            float sand = smoothstep(0.024, 0.152, m.g);
                            sand *= 1.0 - max(max(m2.g, m2.a), m.r) * 0.85;
                            float wetSand = smoothstep(0.125, 0.26, m.g);
                            if (sand > 0.0) {
                                vec3 shells = sample_ground(edge_tex, tuv, tile_dx, tile_dy);
                                vec3 drySand = shells * mix(0.85, 1.06, m2.b);
                                vec3 swashSand = drySand * vec3(0.69, 0.74, 0.76);
                                lit = mix(lit, mix(drySand, swashSand, wetSand) * directional, sand * 0.91);
                            }
                        }
                        if (w <= 0.28 && ground_height < -0.4) {
                            // Shape the exposed bank with height bands and the existing mineral pigment.
                            float damp = smoothstep(0.4, 5.0, -ground_height);
                            float face = 1.0 - smoothstep(0.83, 0.995, slope_open);
                            float shore = max(smoothstep(0.045, 0.22, m.g), damp * 0.58);
                            float seam = fract(ground_height * 0.29 + m2.b * 0.54 + d * 0.09);
                            float band = smoothstep(0.68, 0.91, seam) * (1.0 - smoothstep(1.6, 4.2, span));
                            float grain = dot(col, vec3(0.26, 0.56, 0.18));
                            vec3 silt = mix(vec3(0.25, 0.215, 0.145), vec3(0.39, 0.365, 0.26), m2.b);
                            vec3 bank = silt * (0.84 + 0.36 * grain) * (1.0 - 0.26 * band * face);
                            bank *= directional * (1.0 - 0.28 * damp);
                            lit = mix(lit, bank, shore * (ocean ? 0.30 + 0.48 * face : 0.54 + 0.43 * face));
                        }
                        if (w > 0.28) {
                            float deep = smoothstep(0.50, 0.86, w);
                            // Resolve surf on the bank and nearby water. Offshore, stop drawing waves
                            // smaller than a logical pixel as the surface recedes toward the horizon.
                            float wave_detail = ocean ? 1.0 - deep * smoothstep(1.4, 5.0, span) : 1.0;
                            float curl = 0.5;
                            float broad = 0.0;
                            float ripple = 0.0;
                            float glint = 0.0;
                            if (wave_detail > 0.01) {
                                vec2 wave_px = floor(px);
                                vec2 flow = water_flow;
                                vec2 along = vec2(dot(wave_px, flow), dot(wave_px, vec2(flow.y, -flow.x)));
                                float phase = water_frame * (ocean ? 0.34 : 0.23);
                                curl = noise(along * vec2(0.027, 0.043) - vec2(phase * 0.092, 0.0));
                                broad = sin(along.x * (ocean ? 0.10 : 0.065) + along.y * 0.039 + curl * 4.7 - phase);
                                ripple = sin(along.x * 0.26 - along.y * 0.094 + broad * 1.7 + curl * 2.6 - phase * 1.7);
                                float streams = smoothstep(0.25, 0.74, curl) * smoothstep(0.41, 0.94, broad);
                                glint = streams * smoothstep(0.68, 0.99, ripple) * wave_detail;
                                curl = mix(0.5, curl, wave_detail);
                                broad *= wave_detail;
                            }

                            vec3 shelf = ocean ? vec3(0.26, 0.56, 0.51) : vec3(0.24, 0.43, 0.34);
                            vec3 channel = ocean ? vec3(0.06, 0.24, 0.37) : vec3(0.084, 0.24, 0.32);
                            if (alpine) {
                                shelf = vec3(0.39, 0.62, 0.56);
                                channel = vec3(0.074, 0.37, 0.48);
                            }
                            vec3 water = mix(shelf, channel, deep) * (0.93 + 0.15 * curl + broad * 0.045);
                            // Keep the painted wash underneath the irregular reflections and shelf colour.
                            lit = mix(water, lit, mix(0.12, 0.24, wave_detail));

                            // A shallow crossing shows ochre sediment. At grazing angles the sky catches the channel.
                            float bed = (1.0 - deep) * smoothstep(0.32, 0.47, w);
                            vec3 sediment = mix(vec3(0.22, 0.25, 0.16), vec3(0.34, 0.36, 0.24), curl);
                            lit = mix(lit, sediment, bed * ((ocean || alpine) ? 0.14 : 0.43));
                            float grazing = 1.0 - clamp(dot(VIEW, VIEW_MATRIX[1].xyz), 0.0, 1.0);
                            float reflection = grazing * grazing;
                            reflection *= reflection * (0.085 + 0.16 * deep) * (0.86 + 0.14 * broad);
                            lit = mix(lit, vec3(0.32, 0.43, 0.51) * mix(vec3(1.0), sun_tint, sun_strength * 0.30), reflection);
                            lit += mix(vec3(0.14, 0.25, 0.22), sun_tint * 0.25, sun_strength * 0.65) * glint;

                            float edge = smoothstep(0.28, 0.35, w) * (1.0 - smoothstep(0.43, 0.55, w));
                            float wash = smoothstep(ocean ? 0.08 : 0.43, 0.91, broad) * edge;
                            float lace = 1.0 - smoothstep(0.014, 0.048,
                                abs(w - (0.36 + ripple * 0.031 + broad * 0.026)));
                            vec3 foam = ocean ? vec3(0.45, 0.52, 0.46) : vec3(0.25, 0.37, 0.32);
                            lit += foam * wash * mix(0.11, alpine ? 0.36 : 0.75, lace);

                            if (alpine) {
                                float crest = smoothstep(0.56, 0.96, ripple) * smoothstep(0.35, 0.90, curl);
                                lit += vec3(0.27, 0.38, 0.39) * crest * (0.23 + 0.26 * edge) * wave_detail;
                                lit = mix(lit, distance_air.rgb, 0.18 * grazing * grazing);
                            }
                            // Moon paths break into narrow silver scales perpendicular to the view.
                            if (moonlight > 0.0 && wave_detail > 0.0) {
                                vec2 surface = vec2(dot(px, ground_right), dot(px, ground_depth));
                                float wave = sin(surface.y * 0.61 + surface.x * 0.067 + wave_clock * 7.0)
                                    + sin(surface.y * 0.27 - surface.x * 0.047 - wave_clock * 5.0 + curl * 3.1);
                                float path = smoothstep(0.18, 0.98, cos(surface.x * 0.038 + 0.84 * wave + curl));
                                float facets = smoothstep(1.21, 1.92, wave) * (0.20 + path);
                                float moon = moonlight * wave_detail * smoothstep(0.28, 0.5, w);
                                lit += moon * (vec3(0.01, 0.13, 0.23) * (0.38 + path + deep * 0.43)
                                    + vec3(0.80, 0.96, 1.0) * facets);
                            }
                            // Ground coordinates keep both concentric crests under the moving soldiers
                            // through camera rotation and perspective, clipped to the wet bank.
                            if (wake_count > 0 && (alpine || w < 0.88) && span < 4.0) {
                                for (int i = 0; i < wake_count; i++) {
                                    vec4 wake = ford_wakes[i];
                                    float front = (3.0 + 31.0 * wake.z) * wake.w;
                                    vec2 delta = px - wake.xy;
                                    if (dot(delta, delta) > 1296.0) continue;
                                    float distance_to_front = length(delta) - front + broad * 0.8;
                                    float ring = 1.0 - smoothstep(0.2, 1.9, abs(distance_to_front));
                                    float echo = 1.0 - smoothstep(0.2, 1.6, abs(distance_to_front + 5.0));
                                    lit += (vec3(0.39, 0.84, 0.90) * ring + vec3(0.56, 0.38, 0.17) * echo)
                                        * (1.0 - wake.z) * wake.w * (alpine ? 0.62 : 1.0);
                                }
                            }
                        }
                        // The flat road receives no slope lighting. Cool only
                        // the soil, before the canvas lanterns and unit marks.
                        // Keep bright wheel tracks and snow easy to follow.
                        if (w <= 0.28) {
                            float value = dot(lit, vec3(0.25, 0.60, 0.15));
                            vec3 dusk = mix(lit, vec3(value), 0.42) * vec3(0.52, 0.77, 0.91);
                            dusk += vec3(0.068, 0.079, 0.073) * m2.g;
                            // Let the grass break up the outer fringe, retaining
                            // the blue of the road in the shadows between lamps.
                            vec3 amber = lit * vec3(1.08, 0.89, 0.61) + vec3(0.21, 0.139, 0.054);
                            float glow = lamplight * (0.82 + 0.36 * value);
                            dusk = mix(dusk, amber, smoothstep(0.0, 0.75, glow));
                            lit = mix(lit, dusk, ground_night * (1.0 - 0.35 * snow));
                        }
                        if (cart_bed.z > 0.0) {
                            vec2 base = (px - cart_bed.xy) * vec2(1.0, mesh_stretch) * cart_bed.z;
                            // Keep the load and both wheel contacts planted
                            // through tilt and orbit. A wreck lies on its side.
                            vec2 bed = base / vec2(14.0, 11.0);
                            float shade = 0.59 * (1.0 - smoothstep(0.14, 1.48, dot(bed, bed)));
                            if (cart_bed.w > 0.0) {
                                vec2 rim = vec2(base.x, abs(base.y) - cart_bed.w) / vec2(4.8, 2.15);
                                shade = max(shade, 0.84 * (1.0 - smoothstep(0.18, 1.6, dot(rim, rim))));
                            }
                            lit *= 1.0 - shade;
                        }
                        if (painted_forest && !OUTPUT_IS_SRGB && w <= 0.28) {
                            // The authored ground palette is sRGB. Decode it before linear lighting output.
                            lit *= lit * (lit * 0.305306 + 0.682171) + 0.012523;
                        }
                        float far_haze = smoothstep(0.28, 1.13, apron / field_px);
                        ALBEDO = mix(lit, distance_air.rgb, far_haze);
                        """);
            }

            shader = new Shader { Code = code };
            _fieldShaders[key] = shader;
        }

        var material = new ShaderMaterial { Shader = shader };
        bool paintedForest = relief && terrain == "forest";
        ImageTexture? openSoil = paintedForest ? CachedTile("battle-clearing-v2") ?? CachedTile("forest-open-loam") : null;
        ImageTexture? leafLitter = paintedForest ? CachedTile("battle-litter-v2") ?? CachedTile("forest-leaf-litter") : null;
        ImageTexture? slate = relief && field.Terrain == Terrain.Mountain ? CachedTile("battle-slate-v2") : null;
        var palette = TerrainMaterialAtlas.Palette(field.Terrain);
        Texture2D? sand = coast ? TerrainMaterialAtlas.Tile(palette.Ground) : null;
        Texture2D? scrub = coast ? TerrainMaterialAtlas.Tile(TerrainMaterial.PaintedCoastalGrass) : null;
        Texture2D? gravel = relief ? TerrainMaterialAtlas.Tile(palette.Road) : null;
        Texture2D? meadow = (terrain == "plain" || paintedForest) && _manifest.Tile == 256 ? JourneyArt.Meadow.Value : null;
        SetTexture(material, "base_tex", sand ?? openSoil ?? slate ?? meadow ?? Tile(terrain));
        SetTexture(material, "forest_tex", scrub ?? leafLitter ?? Tile(terrain == "jungle" ? "jungle" : "forest"));
        SetTexture(material, "water_tex", Tile("water"));
        SetTexture(material, "shallow_tex", Tile("shallow"));
        SetTexture(material, "road_tex", gravel ?? Tile("road"));
        SetTexture(material, "marsh_tex", Tile("marsh"));
        bool landscapePigment = detail || relief;
        (ImageTexture cells, ImageTexture cells2) = CellTextures(field, landscapePigment, coast);
        material.SetShaderParameter("cells", cells);
        material.SetShaderParameter("cells2", cells2);
        material.SetShaderParameter("field_px", (float)(field.Size * BattleScene.PixelsPerTile));
        material.SetShaderParameter("tile_px", (float)_manifest.Tile);
        if (!coastProgram) material.SetShaderParameter("ocean", field.Terrain == Terrain.Coast);
        if (relief)
        {
            material.SetShaderParameter("water_flow", WaterFlow(field));
            material.SetShaderParameter("has_cliffs", field.HasCliffs);
            material.SetShaderParameter("painted_forest", openSoil is not null && leafLitter is not null);
            if (!coastProgram)
            {
                material.SetShaderParameter("alpine", field.Terrain == Terrain.Mountain);
                material.SetShaderParameter("woodland", paintedForest && meadow != null);
            }
            if (field.Terrain == Terrain.Coast)
            {
                SetTexture(material, "edge_tex", CachedTile("battle-foreshore-v2") ?? Tile(terrain));
            }
            else if (paintedForest && meadow != null)
            {
                SetTexture(material, "edge_tex", meadow);
            }
        }
        if (landscapePigment)
        {
            (Color dry, Color lush) = LandscapePalette(field.Terrain);
            material.SetShaderParameter("dry_tint", new Vector3(dry.R, dry.G, dry.B));
            material.SetShaderParameter("lush_tint", new Vector3(lush.R, lush.G, lush.B));
        }
        if (detail && !coastProgram)
        {
            material.SetShaderParameter("farmland", field.Terrain == Terrain.Plain);
            material.SetShaderParameter("rock_ridges", field.Terrain is Terrain.Hills or Terrain.Mountain);
        }
        return material;
    }

    private static Vector2 WaterFlow(Battlefield field)
    {
        if (field.Terrain != Terrain.Coast)
        {
            return new Vector2(0.16f, 0.99f).Normalized();
        }

        // Regional coasts can meet the battlefield along any edge. Detect the sea edge once when the material is set up.
        Span<int> sea = stackalloc int[4];
        sea.Clear();
        int last = field.Size - 1;
        for (int sample = 1; sample <= 7; sample++)
        {
            int at = sample * last / 8;
            sea[0] += field.At(0, at) == Ground.Water ? 1 : 0;
            sea[1] += field.At(last, at) == Ground.Water ? 1 : 0;
            sea[2] += field.At(at, 0) == Ground.Water ? 1 : 0;
            sea[3] += field.At(at, last) == Ground.Water ? 1 : 0;
        }

        int edge = 0;
        for (int i = 1; i < sea.Length; i++)
        {
            if (sea[i] > sea[edge])
            {
                edge = i;
            }
        }
        Vector2 inland = edge switch
        {
            0 => Vector2.Right,
            1 => Vector2.Left,
            2 => Vector2.Down,
            _ => Vector2.Up,
        };
        return (inland + new Vector2(-inland.Y, inland.X) * 0.22f).Normalized();
    }

    /// <summary>
    /// Scatters decorations over the field the same way for the same seed: trees on woods, reeds and lilies on marsh,
    /// reeds and rocks along water, a few rocks on hills, and the terrain's own sparse pieces on open ground. Sorted by foot.
    /// </summary>
    public List<Decoration> Scatter(string terrain, ulong seed, Battlefield field, int pixelsPerTile)
    {
        ArgumentNullException.ThrowIfNull(field);
        var list = new List<Decoration>();
        int salt = 0;
        foreach (char c in terrain)
        {
            salt = salt * 31 + c;
        }

        var rng = new Random(unchecked((int)(seed % int.MaxValue) ^ salt));
        ScatterSpec? open = _manifest.Scatter.TryGetValue(terrain, out ScatterSpec? spec) ? spec : _manifest.Scatter.GetValueOrDefault("plain");
        string[]? woods = Pieces("woods", terrain, out int woodsChance);
        string[]? marsh = Pieces("marsh", terrain, out int marshChance);
        string[]? shore = Pieces("shore", terrain, out int shoreChance);
        string[]? hill = Pieces("hill", terrain, out int hillChance);
        string[] cliffs = ["boulder", "scree", "standing_stones"];
        string[] verge = terrain == "plain" ? ["tall_grass", "flowers", "flowers", "berry_bush", "rock"] : ["bush", "rock", "reeds"];
        bool floweringVerge = field.Size < BattleSetup.GrandFieldSize && terrain is "plain" or "river";
        int size = field.Size;
        for (int y = 0; y < size; y++)
        {
            for (int x = 0; x < size; x++)
            {
                string[]? pieces;
                int perThousand;
                switch (field.At(x, y))
                {
                    case Ground.Forest:
                        (pieces, perThousand) = (woods, woodsChance * 10);
                        break;
                    case Ground.Marsh:
                        (pieces, perThousand) = (marsh, marshChance * 10);
                        break;
                    case Ground.Hill:
                        (pieces, perThousand) = (hill, hillChance * 10);
                        break;
                    case Ground.Cliff:
                        (pieces, perThousand) = (cliffs, 105);
                        break;
                    case Ground.Open when Adjacent(field, x, y, Ground.Water):
                        (pieces, perThousand) = (shore, shoreChance * 10);
                        break;
                    case Ground.Open when floweringVerge && Adjacent(field, x, y, Ground.Road):
                        (pieces, perThousand) = (verge, 130);
                        break;
                    case Ground.Open:
                        (pieces, perThousand) = (open?.Pieces, open?.PerThousandTiles ?? 0);
                        break;
                    default:
                        continue;
                }

                if (pieces is null || pieces.Length == 0 || rng.Next(1000) >= perThousand)
                {
                    continue;
                }

                string piece = pieces[rng.Next(pieces.Length)];
                if (!Cell(piece, out Texture2D? sheet, out DecorCell? cell))
                {
                    continue;
                }

                var feet = new Vector2(
                    (float)Math.Round((x + rng.NextDouble()) * pixelsPerTile),
                    (float)Math.Round((y + rng.NextDouble()) * pixelsPerTile));
                list.Add(new Decoration(feet, new Rect2(cell!.X, cell.Y, cell.W, cell.H), cell.Feet, sheet) { Name = piece });
            }
        }

        list.Sort(static (a, b) => a.Feet.Y.CompareTo(b.Feet.Y));
        return list;
    }

    /// <summary>The decorations a terrain's open ground is strewn with (repeats weigh a piece up).</summary>
    public IReadOnlyList<string> OpenPieces(string terrain) =>
        _manifest.Scatter.TryGetValue(terrain, out ScatterSpec? spec) ? spec.Pieces : _manifest.Scatter.TryGetValue("plain", out ScatterSpec? plain) ? plain.Pieces : Array.Empty<string>();

    /// <summary>One decoration of the sheet by name, standing with its feet at the point; null when the sheet has none.</summary>
    public Decoration? Piece(string name, Vector2 feet) =>
        Cell(name, out Texture2D? sheet, out DecorCell? cell) ? new Decoration(feet, new Rect2(cell!.X, cell.Y, cell.W, cell.H), cell.Feet, sheet) { Name = name } : null;

    private static bool Adjacent(Battlefield field, int x, int y, Ground ground) =>
        field.At(x - 1, y) == ground || field.At(x + 1, y) == ground || field.At(x, y - 1) == ground || field.At(x, y + 1) == ground;

    private string[]? Pieces(string feature, string terrain, out int perHundred)
    {
        perHundred = 0;
        if (_manifest.Features is null || !_manifest.Features.TryGetValue(feature, out FeatureSpec? spec))
        {
            return null;
        }

        perHundred = spec.PerHundred;
        return spec.Pieces.TryGetValue(terrain, out string[]? pieces) ? pieces : spec.Pieces.GetValueOrDefault("default");
    }

    private static (Color Dry, Color Lush) LandscapePalette(Terrain terrain) => terrain switch
    {
        Terrain.Coast => (new Color("#c9b689"), new Color("#586d51")),
        Terrain.River => (new Color("#a39559"), new Color("#426149")),
        Terrain.Forest or Terrain.Jungle => (new Color("#86804c"), new Color("#344c31")),
        Terrain.Hills => (new Color("#9b8f65"), new Color("#556942")),
        Terrain.Mountain => (new Color("#a69c72"), new Color("#497b65")),
        Terrain.Steppe => (new Color("#bc9b5d"), new Color("#777543")),
        Terrain.Plain => (new Color("#bc985b"), new Color("#385e49")),
        Terrain.Desert => (new Color("#d1a777"), new Color("#99704e")),
        _ => (new Color("#aea05d"), new Color("#506b40")),
    };

    private static (ImageTexture Cells, ImageTexture Cells2) CellTextures(Battlefield field, bool landscapePigment, bool reliefCoast)
    {
        int size = field.Size;
        var cells = new byte[size * size * 4];
        var cells2 = new byte[size * size * 4];
        // Bake landscape-scale pigment into a spare channel. Both renderers use the same field map and texture fetches.
        var random = new Random(unchecked((int)field.Checksum));
        var wide = new byte[9 * 9];
        var grain = new byte[23 * 23];
        if (landscapePigment)
        {
            random.NextBytes(wide);
            random.NextBytes(grain);
        }
        for (int y = 0; y < size; y++)
        {
            for (int x = 0; x < size; x++)
            {
                Ground ground = field.At(x, y);
                int i = (y * size + x) * 4;
                cells[i] = ground == Ground.Forest ? (byte)255 : (byte)0;
                cells[i + 1] = ground == Ground.Water ? (byte)255 : ground == Ground.Ford ? (byte)128 : (byte)0;
                cells[i + 2] = ground is Ground.Hill or Ground.Cliff ? (byte)255 : (byte)0;
                cells[i + 3] = ground == Ground.Cliff ? (byte)255 : ground == Ground.StoneBank ? (byte)82 : (byte)0;
                cells2[i] = ground == Ground.Marsh ? (byte)255 : (byte)0;
                cells2[i + 1] = ground == Ground.Road ? (byte)255 : (byte)0;
                if (landscapePigment)
                {
                    float pigment = Sample(wide, 9, x, y, size) * 0.72f + Sample(grain, 23, x, y, size) * 0.28f;
                    cells2[i + 2] = (byte)pigment;
                }
                cells2[i + 3] = ground == Ground.Hamlet ? (byte)255 : ground == Ground.Courtyard ? (byte)135 : (byte)0;
            }
        }

        if (reliefCoast)
        {
            MarkBeach(cells, size);
        }
        using Image primary = Image.CreateFromData(size, size, false, Image.Format.Rgba8, cells);
        using Image secondary = Image.CreateFromData(size, size, false, Image.Format.Rgba8, cells2);
        return (ImageTexture.CreateFromImage(primary), ImageTexture.CreateFromImage(secondary));
    }

    private static void MarkBeach(byte[] cells, int size)
    {
        const int reach = 7;
        var distance = new byte[size * size];
        for (int i = 0; i < distance.Length; i++)
        {
            distance[i] = cells[i * 4 + 1] == 0 ? (byte)reach : (byte)0;
        }
        // Two scans of the bounded Manhattan distance field give one continuous sand band around the shoreline.
        for (int y = 0; y < size; y++)
        {
            for (int x = 0; x < size; x++)
            {
                int i = y * size + x;
                if (x > 0) distance[i] = (byte)Math.Min(distance[i], distance[i - 1] + 1);
                if (y > 0) distance[i] = (byte)Math.Min(distance[i], distance[i - size] + 1);
            }
        }
        for (int y = size - 1; y >= 0; y--)
        {
            for (int x = size - 1; x >= 0; x--)
            {
                int i = y * size + x;
                if (x + 1 < size) distance[i] = (byte)Math.Min(distance[i], distance[i + 1] + 1);
                if (y + 1 < size) distance[i] = (byte)Math.Min(distance[i], distance[i + size] + 1);
                if (distance[i] is > 0 and < reach)
                {
                    // These land-only values stay below the shallow-water threshold used by the shader.
                    cells[i * 4 + 1] = (byte)((reach - distance[i]) * 7);
                }
            }
        }
    }

    private static float Sample(byte[] lattice, int stride, int x, int y, int fieldSize)
    {
        float u = (float)x * (stride - 1) / fieldSize;
        float v = (float)y * (stride - 1) / fieldSize;
        int ix = (int)u;
        int iy = (int)v;
        float tx = u - ix;
        float ty = v - iy;
        tx = tx * tx * (3f - 2f * tx);
        ty = ty * ty * (3f - 2f * ty);
        int origin = iy * stride + ix;
        return Mathf.Lerp(Mathf.Lerp(lattice[origin], lattice[origin + 1], tx),
            Mathf.Lerp(lattice[origin + stride], lattice[origin + stride + 1], tx), ty);
    }

    private static void SetTexture(ShaderMaterial material, string name, Texture2D? texture)
    {
        if (texture is not null)
        {
            material.SetShaderParameter(name, texture);
        }
    }

    private static ImageTexture? LoadPng(string path, bool mipmaps = false)
    {
        byte[] bytes = Godot.FileAccess.GetFileAsBytes(path);
        if (bytes.Length == 0)
        {
            return null;
        }

        using var image = new Image();
        Error error = image.LoadPngFromBuffer(bytes);
        if (error != Error.Ok)
        {
            GD.PushError($"Could not decode ground picture {path}: {error}");
            return null;
        }

        if (mipmaps)
        {
            image.GenerateMipmaps();
        }

        return ImageTexture.CreateFromImage(image);
    }

    /// <summary>One scattered piece: where its feet stand and which part of the sheet it is.</summary>
    public readonly record struct Decoration(Vector2 Feet, Rect2 Source, int FeetOffset, Texture2D? Sheet = null)
    {
        public string Name { get; init; } = string.Empty;

        public Rect2 Destination => new(Feet.X - Source.Size.X / 2, Feet.Y - FeetOffset, Source.Size.X, Source.Size.Y);
    }

    [JsonSourceGenerationOptions(PropertyNameCaseInsensitive = true, GenerationMode = JsonSourceGenerationMode.Metadata)]
    [JsonSerializable(typeof(Manifest))]
    private sealed partial class GroundArtJson : JsonSerializerContext { }

    private sealed record Manifest(int Version, int Tile, string[] Terrains, Dictionary<string, DecorCell> Decor, Dictionary<string, ScatterSpec> Scatter, Dictionary<string, FeatureSpec>? Features);

    private sealed record DecorCell(int X, int Y, int W, int H, int Feet);

    private sealed record ScatterSpec(string[] Pieces, int PerThousandTiles);

    private sealed record FeatureSpec(int PerHundred, Dictionary<string, string[]> Pieces);
}
