using Godot;
using Hanul.Sim.Campaign;
using Hanul.Sim.Content;

namespace Hanul.Client.Campaign;

internal sealed partial class TownSpatialView
{
    private const string PaintedPixelSampling = GroundArt.PaintedPixelSampling;

    private const string FieldGroundShader = """
        render_mode specular_disabled, cull_disabled;
        uniform sampler2D base_tile : source_color, filter_linear_mipmap_anisotropic, repeat_enable;
        uniform sampler2D detail_tile : source_color, filter_linear_mipmap_anisotropic, repeat_disable;
        // The gate also samples the town pavement through left_detail.
        uniform sampler2D left_detail : source_color, filter_linear_mipmap_anisotropic, repeat_disable;
        uniform vec2 base_size;
        uniform vec4 daylight : source_color;
        uniform vec4 terrain_grade : source_color = vec4(1.0);
        uniform bool ground_detail;
        uniform bool coastal_scrub;
        uniform vec4 coastal_sand_mid : source_color;
        uniform int ground_season;
        varying vec2 season_terrain;
        varying float rock_slope;
        varying float altitude;
        #ifdef REGIONAL_FLOOR
        const bool relief = true;
        #else
        uniform sampler2D from_tile : source_color, filter_linear_mipmap_anisotropic, repeat_enable;
        uniform sampler2D to_tile : source_color, filter_linear_mipmap_anisotropic, repeat_enable;
        uniform vec2 from_size;
        uniform vec2 to_size;
        uniform vec4 from_grade : source_color = vec4(1.0);
        uniform vec4 to_grade : source_color = vec4(1.0);
        uniform float span;
        uniform bool approach;
        uniform vec2 approach_extent = vec2(52.0, 265.0);
        uniform sampler2D right_detail : source_color, filter_linear_mipmap_anisotropic, repeat_disable;
        uniform vec2 end_detail;
        uniform vec2 end_alpine;
        uniform bool relief;
        uniform bool mountain_pass;
        uniform bool carved_banks;
        uniform bool forest_bank;
        uniform bool foothill_way;
        uniform bool river_way;
        uniform bool alpine_ground;
        varying float floodplain;
        varying vec3 rock_position;
        varying vec3 rock_normal;
        uniform sampler2D cliff_albedo : source_color, filter_linear_mipmap_anisotropic, repeat_enable;
        uniform bool painted_cliff;
        uniform bool volcanic_ground;
        uniform sampler2D basalt_tile : source_color, filter_linear_mipmap_anisotropic, repeat_enable;
        varying float basalt_cover;
        #endif

        varying vec2 ground_px;
        """ + "\n" + GroundBrushSampling + "\n" + PaintedPixelSampling + "\n" + TownGroundTone + "\n" + VergeSampling + "\n" + GateGroundSampling + """

        void vertex() {
            ground_px = UV;
            rock_slope = 1.0 - max(0.0, NORMAL.y);
            season_terrain = COLOR.gb;
            altitude = VERTEX.y;
            #ifndef REGIONAL_FLOOR
            floodplain = COLOR.r;
            basalt_cover = COLOR.a;
            rock_position = VERTEX;
            rock_normal = NORMAL;
            #endif
        }

        void fragment() {
            vec2 at = floor(ground_px);
            vec2 ground_dx = dFdx(ground_px);
            vec2 ground_dy = dFdy(ground_px);
            vec2 painted_px = painted_texels(ground_px, ground_dx, ground_dy);
            vec2 contact = vec2(0.0);
            if (gate_shadow_uv.z > 0.0) contact = gate_contact_at(ground_px);
            vec4 gate = vec4(0.0);
            if (gate_limits.w > 0.0) {
                gate = gate_pavement(ground_px, ground_dx, ground_dy);
            } else if (gate_apron.x > 0.0 && contact.g > 0.04) {
                float cover = smoothstep(0.04, gate_apron.y, contact.g)
                    * (1.0 - smoothstep(0.05, 0.65, abs(altitude)));
                vec3 stone = ground_brush(left_detail, painted_px, ground_dx, ground_dy, gate_apron.x);
                gate = vec4(town_ground_tone(stone), cover);
            }
            vec3 color = gate.rgb;
            #ifndef REGIONAL_FLOOR
            float from_mix = 0.0;
            float to_mix = 0.0;
            if (approach) {
                float edge = sin(at.y * 0.032) * 26.0 + sin(at.y * 0.085) * 9.0;
                from_mix = 1.0 - smoothstep(approach_extent.x, approach_extent.y, ground_px.x + edge);
                to_mix = 1.0 - smoothstep(approach_extent.x, approach_extent.y, span - ground_px.x - edge);
                vec2 base_uv = painted_px / base_size;
                vec2 from_uv = painted_px / from_size;
                vec2 to_uv = painted_px / to_size;
                // Select the mip with the continuous world gradients, before snapping to pixel art.
                vec2 base_dx = ground_dx / base_size;
                vec2 base_dy = ground_dy / base_size;
                vec2 from_dx = ground_dx / from_size;
                vec2 from_dy = ground_dy / from_size;
                vec2 to_dx = ground_dx / to_size;
                vec2 to_dy = ground_dy / to_size;

                if (to_mix == 1.0) {
                    color = textureGrad(to_tile, to_uv, to_dx, to_dy).rgb * to_grade.rgb;
                } else {
                    if (from_mix == 1.0) {
                        color = textureGrad(from_tile, from_uv, from_dx, from_dy).rgb * from_grade.rgb;
                    } else {
                        color = textureGrad(base_tile, base_uv, base_dx, base_dy).rgb * terrain_grade.rgb;
                        if (from_mix > 0.0) {
                            vec3 origin = textureGrad(from_tile, from_uv, from_dx, from_dy).rgb * from_grade.rgb;
                            color = mix(color, origin, from_mix);
                        }
                    }
                    if (to_mix > 0.0) {
                        vec3 destination = textureGrad(to_tile, to_uv, to_dx, to_dy).rgb * to_grade.rgb;
                        color = mix(color, destination, to_mix);
                    }
                }
            } else
            #endif
            if (gate.a < 1.0) {
                color = textureGrad(base_tile, painted_px / base_size,
                    ground_dx / base_size, ground_dy / base_size).rgb * terrain_grade.rgb;
            }
            if (ground_detail && gate.a < 1.0) {
                float patches = field_patches(at);
                float cover = field_coverage(patches);
                vec3 detail = ground_brush(detail_tile, painted_px, ground_dx, ground_dy,
                    coastal_scrub ? 71.0 : 96.0) * terrain_grade.rgb;
                #ifdef REGIONAL_FLOOR
                float country = 1.0;
                #else
                // The same ground detail as on the regional side. Explicit
                // gradients keep the mip stable across the two boundaries.
                vec2 reach = vec2(from_mix, to_mix);
                float country = 1.0 - max(from_mix, to_mix);
                vec3 local_detail = detail;
                if (from_mix * end_detail.x > 0.0) {
                    local_detail = ground_brush(left_detail, painted_px, ground_dx, ground_dy, 96.0) * from_grade.rgb;
                } else if (to_mix * end_detail.y > 0.0) {
                    local_detail = ground_brush(right_detail, painted_px, ground_dx, ground_dy, 96.0) * to_grade.rgb;
                }
                color = mix(color, local_detail, cover * dot(reach, end_detail));
                #endif
                if (!coastal_scrub) {
                    color = mix(color, detail, cover * country);
                }
                #ifndef REGIONAL_FLOOR
                if (foothill_way) {
                    float slope = smoothstep(0.10, 0.49, rock_slope);
                    float bands = sin(at.x * 0.048 + cos(at.y * 0.067) * 1.14)
                        * sin(at.y * 0.083 - at.x * 0.022);
                    float meadow = smoothstep(-0.43, 0.67, bands) * (1.0 - slope * 0.74);
                    float grit = dot(color, vec3(0.22, 0.70, 0.08));
                    vec3 weathered = mix(color, grit * vec3(0.88, 0.91, 0.73), 0.35);
                    vec3 turf = mix(detail * vec3(0.64, 0.80, 0.47), weathered, 0.27);
                    color = mix(color, mix(weathered, turf, meadow * 0.62), country);
                }
                if (river_way) {
                    float terraces = sin(at.x * 0.032 + sin(at.y * 0.073))
                        * cos(at.y * 0.058 - at.x * 0.039);
                    float pockets = sin(at.y * 0.19 - at.x * 0.085)
                        * sin(at.x * 0.17 + at.y * 0.11);
                    float growth = smoothstep(-0.55, 0.76, terraces + 0.18 * pockets);
                    float meadow = growth * (1.0 - 0.68 * smoothstep(0.05, 0.43, rock_slope));
                    float value = dot(detail, vec3(0.24, 0.67, 0.09));
                    vec3 grass = mix(vec3(0.080, 0.137, 0.061), vec3(0.26, 0.35, 0.16), value);
                    float along = 0.83 * country;
                    color = mix(color, grass, along * (0.21 + 0.72 * meadow));
                }
                #endif
                if (coastal_scrub) {
                    // A thin mat of dry blades continues over the low sand.
                    // Reserve the deeper green for sheltered, higher ground.
                    float height = smoothstep(0.10, 10.0, altitude);
                    float shelter = height * (1.0 - smoothstep(0.075, 0.48, rock_slope));
                    color = coastal_mat(color, detail, coastal_sand_mid.rgb, patches, shelter, altitude, country);
                }
                #ifndef REGIONAL_FLOOR
                float alpine = (alpine_ground ? country : 0.0) + dot(reach, end_alpine);
                if (alpine > 0.0) {
                    float bed = sin(at.x * 0.067 + at.y * 0.039 + sin(at.y * 0.091) * 0.89);
                    float pieces = sin(at.x * 0.182 - at.y * 0.107) * cos(at.y * 0.155 + at.x * 0.069);
                    float shelter = 1.0 - smoothstep(0.09, 0.36, rock_slope);
                    float moss_cover = smoothstep(0.08, 0.89, patches + bed * 0.40 + pieces * 0.23) * shelter;
                    float lightness = dot(mix(local_detail, detail, country), vec3(0.24, 0.67, 0.09));
                    vec3 lichen = mix(vec3(0.17, 0.205, 0.115), vec3(0.35, 0.39, 0.19), lightness);
                    color = mix(color, lichen, moss_cover * 0.82 * alpine);
                    color *= mix(1.0, 0.96 + 0.082 * bed + 0.035 * pieces, alpine);
                }
                #endif
            }
            if (relief) {
                float broad = 0.5 + 0.5 * sin(at.x * 0.019 + sin(at.y * 0.024) * 1.5);
                color *= mix(0.83, 1.08, broad);
            }
            #ifndef REGIONAL_FLOOR
            if (mountain_pass) {
                float strata = sin((altitude + 6.0 * sin(at.x * 0.037) + 2.2 * sin(at.x * 0.16)) * 0.21);
                float broken = sin(at.x * 0.055 + at.y * 0.028) * sin(at.x * 0.019 - at.y * 0.079);
                vec3 slate = vec3(0.26, 0.28, 0.272);
                float cliff = smoothstep(0.06, 0.41, rock_slope);
                if (painted_cliff && cliff > 0.02) {
                    vec3 normal = abs(rock_normal);
                    normal *= normal;
                    normal /= max(0.001, normal.x + normal.y + normal.z);
                    vec3 rock = texture(cliff_albedo, rock_position.zy / 115.0).rgb * normal.x
                        + texture(cliff_albedo, rock_position.xz / 115.0).rgb * normal.y
                        + texture(cliff_albedo, rock_position.xy / 115.0).rgb * normal.z;
                    float stone_value = dot(rock, vec3(0.2126, 0.7152, 0.0722));
                    vec3 cool_rock = mix(rock, stone_value * vec3(0.87, 0.94, 0.91), 0.79);
                    slate = mix(slate, cool_rock * 0.84, 0.75);
                }
                slate *= 1.0 + 0.09 * strata + 0.15 * broken;
                float crown = smoothstep(-57.0, -9.0, altitude);
                float shelf_moss = crown * (1.0 - smoothstep(0.16, 0.67, rock_slope))
                    * smoothstep(-0.3, 0.65, broken + 0.3 * strata);
                slate = mix(slate, vec3(0.24, 0.30, 0.185), shelf_moss * 0.46);
                vec3 meadow = mix(vec3(0.085, 0.20, 0.17), vec3(0.19, 0.29, 0.23), clamp(color.g * 1.9, 0.0, 1.0));
                color = mix(color, meadow, 1.0 - smoothstep(-115.0, -44.0, altitude));
                color = mix(color, slate, cliff);
                EMISSION = vec3(0.020, 0.024, 0.021) * cliff * daylight.rgb;
            }
            if (carved_banks && floodplain > 0.01) {
                float swales = sin(ground_px.y * 0.067 + cos(ground_px.x * 0.082))
                    * cos(ground_px.x * 0.139 + ground_px.y * 0.028);
                float cover = floodplain * mix(0.36, 0.69, smoothstep(-0.44, 0.67, swales));
                vec3 grass = color * vec3(0.71, 0.94, 0.62);
                color = mix(color, grass, cover);
            }
            if (forest_bank && floodplain > 0.02) {
                float facing = smoothstep(0.055, 0.44, rock_slope);
                float seams = sin((altitude + sin(at.x * 0.056) * 3.3) * 0.42);
                float moss = smoothstep(-0.51, 0.76, sin(at.x * 0.095 + at.y * 0.32)
                    * cos(at.x * 0.19 - at.y * 0.076));
                vec3 stone = vec3(0.23, 0.23, 0.18);
                if (painted_cliff) {
                    stone = mix(stone, texture(cliff_albedo, vec2(ground_px.x * 0.89,
                        ground_px.y * 0.38 + altitude) / 55.0).rgb, 0.64);
                }
                stone = mix(stone * (0.92 + seams * 0.13), color * vec3(0.67, 0.79, 0.56), moss * 0.57);
                color = mix(color, stone, floodplain * facing * 0.82);
            }
            if (carved_banks && altitude < 0.05) {
                float exposed = smoothstep(0.04, 0.35, rock_slope);
                float waterline = 1.0 - smoothstep(-9.0, -5.0, altitude);
                float strata = sin((altitude + sin(at.y * 0.19) * 0.7) * 2.4) * 0.5;
                vec3 stone = vec3(0.215, 0.23, 0.18);
                if (painted_cliff) {
                    vec3 axis = abs(rock_normal);
                    axis *= axis;
                    axis /= max(0.001, axis.x + axis.y + axis.z);
                    vec3 weathered = texture(cliff_albedo, rock_position.zy / 37.0).rgb * axis.x
                        + texture(cliff_albedo, rock_position.xz / 37.0).rgb * axis.y
                        + texture(cliff_albedo, rock_position.xy / 37.0).rgb * axis.z;
                    stone = mix(stone, weathered, 0.59);
                }
                float bedding = 0.89 + strata * 0.24;
                stone *= bedding * mix(1.0, 0.56, waterline);
                color = mix(color, stone, max(exposed, waterline) * 0.92);
            }
            if (volcanic_ground && basalt_cover > 0.02) {
                vec3 basalt = texture(basalt_tile, ground_px / 52.0).rgb;
                float value = dot(basalt, vec3(0.2126, 0.7152, 0.0722));
                float face = smoothstep(0.045, 0.28, rock_slope);
                float planes = sin(altitude * 0.44 + sin(at.x * 0.12 + at.y * 0.06) * 0.63);
                vec3 ash = mix(basalt * 0.83, vec3(0.17, 0.18, 0.18) + value * 0.20, 0.46);
                ash *= mix(1.10, 0.82, face) * (0.94 + 0.09 * planes);
                float exposed = basalt_cover * (0.80 + face * 0.20);
                color = mix(color, ash, exposed);
            }
            #endif
            if (gate.a > 0.0) {
                color = mix(color, gate.rgb, gate.a);
            }
            if (ground_season != 0 && season_terrain.x > 0.10) {
                float exposed = smoothstep(0.10, 0.69, season_terrain.x);
                float hollow = season_terrain.y;
                float shelter = 1.0 - smoothstep(0.14, 0.54, rock_slope);
                float patches = sin(ground_px.x * 0.086 + cos(ground_px.y * 0.061) * 1.45)
                    * cos(ground_px.y * 0.079 - ground_px.x * 0.026);
                float flecks = sin(ground_px.x * 0.32 + ground_px.y * 0.41);
                float sheltered = smoothstep(-0.32, 0.64, patches + flecks * 0.19 + hollow * 0.40);
                if (ground_season == 1) {
                    float snow = exposed * shelter * (0.09 + sheltered * 0.49 + hollow * 0.20);
                    float grain = dot(color, vec3(0.27, 0.58, 0.15));
                    vec3 frost = vec3(0.65, 0.74, 0.78) * (0.82 + grain * 0.47);
                    color = mix(color, frost, snow);
                } else {
                    float damp = exposed * shelter * (0.22 + sheltered * 0.57 + hollow * 0.21);
                    float glance = 1.0 - clamp(dot(normalize(NORMAL), VIEW), 0.0, 1.0);
                    float sheen = glance * glance * sheltered * damp * 0.21;
                    vec3 wet = color * vec3(0.72, 0.80, 0.83);
                    color = mix(color, wet, damp);
                    color = mix(color, vec3(0.37, 0.46, 0.47), sheen);
                }
            }
            color *= vec3(1.0) - vec3(0.38, 0.32, 0.24) * contact.r;
            ALBEDO = color * daylight.rgb;
        }
        """;

    // A thin translucent apron joins the opaque water to the dry beach without the road shader's hard cut-outs.
    private const string StrandShader = """
        shader_type spatial;
        render_mode cull_disabled, shadows_disabled, depth_draw_never;

        uniform sampler2D shingle : source_color, filter_linear_mipmap, repeat_enable;
        uniform bool textured;
        uniform float tide = 0.5;
        varying float water_edge;
        varying vec2 ground_px;
        """ + "\n" + PaintedPixelSampling + """

        void vertex() {
            ground_px = UV;
            water_edge = COLOR.r;
        }

        void fragment() {
            float wrack = sin(ground_px.x * 0.13 + ground_px.y * 0.18)
                * sin(ground_px.x * 0.23 - ground_px.y * 0.07);
            float cover = clamp(water_edge + wrack * 0.09, 0.0, 1.0);
            float wet = smoothstep(0.64 - 0.40 * tide, 0.98 - 0.24 * tide, cover);
            vec3 sand = vec3(0.58, 0.44, 0.29);
            if (textured) {
                sand = mix(sand, texture(shingle, ground_px / 81.0).rgb, 0.36);
            }
            vec3 soaked = sand * vec3(0.77, 0.82, 0.83) + vec3(0.010, 0.020, 0.023);
            ALBEDO = mix(sand, soaked, wet);
            ROUGHNESS = mix(0.93, 0.63, wet);
            SPECULAR = 0.14;
            ALPHA = 0.78 * smoothstep(0.06, 0.84, cover);
        }
        """;

    private readonly List<ShaderMaterial> _fieldTiledMaterials = new();
    private static readonly Lazy<Shader> FieldFloor = new(() => MakeFieldFloor(regional: false));
    private static readonly Lazy<Shader> RegionalFloor = new(() => MakeFieldFloor(regional: true));

    private static Shader MakeFieldFloor(bool regional) => new()
    {
        Code = "shader_type spatial;\n" + (regional ? "#define REGIONAL_FLOOR\n" : "")
            + GroundArt.GroundSampling(FieldGroundShader),
    };
    private static readonly Lazy<Shader> FieldRoad = new(() => new Shader { Code = RoadShaderHeader + GroundArt.GroundSampling(FieldRoadShader) });
    private static readonly Lazy<Shader> ShoreRoad = new(() => new Shader { Code = RoadShaderHeader + "#define SOFT_SHORE\n" + GroundArt.GroundSampling(FieldRoadShader) });
    private Shader? _strandShader;
    private ShaderMaterial? _shoreBand;
    private int _shoreTide = -1;
    private Color _fieldDaylight;
    private Terrain _fieldBiome;
    private Texture2D? MaterialTile(TerrainMaterial material)
    {
        if (material == TerrainMaterial.CoolGravel && _fieldRelief?.MountainPass == true
            && TerrainMaterialAtlas.Tile(TerrainMaterial.MountainTrack) is { } track)
        {
            return track;
        }
        return TerrainMaterialAtlas.Tile(material);
    }

    // Both sides of a gate, the connecting road and the region sample the same ground in field pixels.
    private Texture2D? FieldTile(Terrain terrain)
    {
        if (terrain is Terrain.Plain or Terrain.Hills && JourneyArt.Meadow.Value is { } turf)
        {
            return turf;
        }
        return MaterialTile(TerrainMaterialAtlas.Palette(terrain).Ground);
    }

    private void UpdateFieldDaylight(Color tint)
    {
        _fieldDaylight = tint;
        foreach (ShaderMaterial material in _fieldTiledMaterials)
        {
            material.SetShaderParameter("daylight", tint);
        }
    }

    internal void PresentField(Vector2 size, Texture2D? terrain, Texture2D? from, Texture2D? to, Vector2 bearing, bool sea, Terrain biome, FieldRelief? relief, Terrain? fromBiome, Terrain? toBiome, Vector2 shore)
    {
        _reachSite = null;
        _fieldGateArms = null;
        _wayfinder = null;
        _gatePaper = null;
        _fieldHousePaper = null;
        _lampMapLit = null;
        _streetSight = null;
        _streetTrees.Clear();
        _streetBatches.Clear();
        _streetBatchPose = null;
        _streetSurfaces.Clear();
        _sideGateSurfaces.Clear();
        _gateSteps.Clear();
        foreach (Node child in _fortifications.GetChildren())
        {
            _fortifications.RemoveChild(child);
            child.QueueFree();
        }
        _fieldTiledMaterials.Clear();
        _cascadeMist.Clear();
        _cascadeMotion = null;
        _wayRoadPaint = null;
        ClearWaterMaterials();
        _coastalMistBank = null;
        _shoreBand = null;
        _shoreTide = -1;
        _fieldBridgeSpans.Clear();
        _riverRoadBed = null;
        _fieldBridgeLights.Clear();
        _bridgeGlow = null;
        _fieldBridgeLightsOn = false;
        // A ford has no AddFieldTown pass to replace the previous street's dye.
        _lanternPaper.AlbedoColor = TravelLanternPaper;
        _lanternPaper.Emission = TravelLanternLight;
        InvalidateCameraGround();
        _seasonRoofs.Clear();
        _seasonCanopy.Clear();
        _autumnCanopy.Clear();
        _windCanopy.Clear();
        _fieldDaylight = default;
        _fieldRelief = relief;
        ClearActorGroundCache();
        _fieldSeasonMaterial = null;
        _fieldSeason = null;
        _fieldBiome = biome;
        _temperateAutumn = biome is not (Terrain.Desert or Terrain.Jungle);
        if (!sea)
        {
            terrain = FieldTile(biome) ?? terrain;
            if (fromBiome is { } leaving)
            {
                from = FieldTile(leaving) ?? from;
            }
            if (toBiome is { } entering)
            {
                to = FieldTile(entering) ?? to;
            }
        }
        _regionalRoadVerge = !sea && !fromBiome.HasValue && !toBiome.HasValue ? terrain : null;
        SetRoadEnds(fromBiome, toBiome, from, to, size.X);
        ConfigureFieldCamera(bearing, shore, travelWay: fromBiome.HasValue && toBiome.HasValue);
        bool coastalField = !sea && biome == Terrain.Coast;
        SetRegionalBackdrop(biome, relief?.MountainPass == true, field: true,
            ferryApproach: relief?.TravelBank is not null, coastalField: coastalField,
            coastBearing: coastalField ? new Vector2(shore.X, shore.Y * DepthScale).Normalized() : Vector2.Zero);

        // The oblique camera sees beyond the walkable bounds at an entrance. Carry the terrain and route over those edges.
        Vector2 corner = new(-370f, -370f);
        Vector2 opposite = size - corner;
        // A region has no neighbouring biome to blend in. Keep the full program
        // on travel legs and anywhere the relief contributes a special surface.
        bool atGate = !sea && fromBiome is null && toBiome is null && from is null && to is null;
        bool regional = atGate && biome is not (Terrain.Mountain or Terrain.River)
            && relief is { MountainPass: false, River: null, ForestBank: null, TravelBank: null, VolcanicRidge: null };
        Material material = sea ? OpenSeaMaterial() : TiledFieldMaterial(terrain,
            new Color("#6a894e"), regional, from, to, size.X, FieldGroundGrade(biome),
            fromBiome is { } origin ? FieldGroundGrade(origin) : null,
            toBiome is { } destination ? FieldGroundGrade(destination) : null);
        _gateTerrain = atGate ? material as ShaderMaterial : null;
        if (!sea && material is ShaderMaterial ground
            && TerrainMaterialAtlas.GroundDetail(biome) is { } detail && MaterialTile(detail) is { } groundDetail)
        {
            ground.SetShaderParameter("detail_tile", groundDetail);
            ground.SetShaderParameter("ground_detail", true);
            if (!regional)
            {
                ground.SetShaderParameter("foothill_way", biome == Terrain.Hills && fromBiome.HasValue);
                ground.SetShaderParameter("alpine_ground", biome == Terrain.Mountain);
            }
            if (biome == Terrain.Coast)
            {
                ground.SetShaderParameter("coastal_scrub", true);
                ground.SetShaderParameter("coastal_sand_mid", new Color("#847658"));
            }
        }
        if (relief is not null)
        {
            if (!regional && material is ShaderMaterial shader)
            {
                shader.SetShaderParameter("relief", true);
                // Cliffs and carved riverbanks have their own fixed profiles.
                if (!relief.MountainPass && relief.ForestBank is null
                    && fromBiome is { } left && toBiome is { } right)
                {
                    if (relief.TravelBank is null) relief.SetApproaches(left, right, size.X);
                    shader.SetShaderParameter("approach_extent", new Vector2(FieldRelief.TownReach, FieldRelief.WildReach));
                    shader.SetShaderParameter("end_detail", new Vector2(EndDetail(left, "left_detail"), EndDetail(right, "right_detail")));
                    shader.SetShaderParameter("end_alpine", new Vector2(left == Terrain.Mountain ? 1f : 0f, right == Terrain.Mountain ? 1f : 0f));

                    float EndDetail(Terrain terrainType, string parameter)
                    {
                        if (terrainType == Terrain.Coast || TerrainMaterialAtlas.GroundDetail(terrainType) is not { } id
                            || MaterialTile(id) is not { } art) return 0f;
                        shader.SetShaderParameter(parameter, art);
                        return 1f;
                    }
                }
                shader.SetShaderParameter("mountain_pass", relief.MountainPass);
                shader.SetShaderParameter("carved_banks", relief.River is not null);
                shader.SetShaderParameter("river_way", relief.TravelBank is not null);
                if (relief.VolcanicRidge is not null && MaterialTile(TerrainMaterial.Basalt) is { } basalt)
                {
                    shader.SetShaderParameter("basalt_tile", basalt);
                    shader.SetShaderParameter("volcanic_ground", true);
                }
                bool hasExposedBank = relief.ForestBank is not null || relief.TravelBank is not null;
                shader.SetShaderParameter("forest_bank", hasExposedBank);
                if ((relief.MountainPass || relief.River is not null || hasExposedBank)
                    && FieldRockAlbedo() is { } rock)
                {
                    shader.SetShaderParameter("cliff_albedo", rock);
                    shader.SetShaderParameter("painted_cliff", true);
                }
            }
            // An approach can introduce a seasonal biome at either end.
            if (relief.HasSeasonalGround) _fieldSeasonMaterial = material as ShaderMaterial;
            PresentFieldRelief(corner, opposite, size, material, relief);
        }
        else
        {
            Vector2 right = new(opposite.X, corner.Y);
            Vector2 left = new(corner.X, opposite.Y);
            var surface = FieldSurface();
            FieldQuad(surface, corner, right, left, opposite, 0f);
            _ground.Mesh = FinishFieldSurface(surface, material);
        }
    }

    private const string RoadShaderHeader = "shader_type spatial;\n";
    private const string FieldRoadShader = """
        #ifdef SOFT_SHORE
        render_mode cull_disabled, specular_disabled, depth_draw_never;
        #else
        render_mode cull_disabled, specular_disabled;
        #endif
        uniform vec4 pigment : source_color;
        uniform sampler2D road_tile : source_color, filter_linear_mipmap_anisotropic, repeat_enable;
        uniform float texture_mix;
        uniform bool feathered;
        uniform bool graded_road;
        uniform float edge_roughness = 1.0;
        uniform vec4 verge_pigment : source_color;
        uniform vec4 rut_pigment : source_color;
        uniform bool local_verge;
        uniform sampler2D verge_tile : source_color, filter_linear_mipmap_anisotropic, repeat_enable;
        uniform vec2 verge_size = vec2(1.0);
        uniform vec4 verge_grade : source_color = vec4(1.0);
        uniform vec4 daylight : source_color = vec4(1.0);
        uniform float road_span;
        uniform vec4 town_earth : source_color;
        uniform vec4 town_verge : source_color;
        uniform vec4 town_rut : source_color;
        uniform sampler2D town_tile : source_color, filter_linear_mipmap_anisotropic, repeat_enable;
        uniform vec4 far_town_earth : source_color;
        uniform vec4 far_town_verge : source_color;
        uniform vec4 far_town_rut : source_color;
        uniform sampler2D far_town_tile : source_color, filter_linear_mipmap_anisotropic, repeat_enable;
        uniform sampler2D far_verge_tile : source_color, filter_linear_mipmap_anisotropic, repeat_enable;
        uniform vec2 far_verge_size = vec2(1.0);
        uniform vec4 far_verge_grade : source_color = vec4(1.0);
        uniform int paving_condition;
        uniform sampler2D paving_tile : source_color, filter_linear_mipmap_anisotropic, repeat_enable;
        varying vec2 ground_px;
        varying vec2 path_uv;
        varying vec4 road_grade;
        """ + "\n" + PaintedPixelSampling + """

        float hash(vec2 at) {
            return fract(sin(dot(at, vec2(127.1, 311.7))) * 43758.5453);
        }

        void vertex() {
            ground_px = UV;
            path_uv = UV2;
            road_grade = COLOR;
        }

        void fragment() {
            vec2 at = floor(ground_px);
            float footprint = length(fwidth(ground_px));
            float grain = 1.0 - smoothstep(1.0, 3.8, footprint);
            float grit = hash(at);
            // Mesh alpha carries the regional cross-section weight. The two
            // ends taper to zero before the midpoint, also on a reversed march.
            bool far_end = road_span > 0.0 && ground_px.x > road_span * 0.5;
            float town = road_span > 0.0 ? road_grade.a : 0.0;
            vec2 px_dx = dFdx(ground_px);
            vec2 px_dy = dFdy(ground_px);
            // Evaluate derivatives before the coverage cut and before choosing
            // either tile. Only the transition needs both track textures.
            float track_width = max(fwidth(path_uv.y), 0.018);
            vec2 stone_uv = vec2(path_uv.x, path_uv.y * 16.0) / 42.0;
            vec2 stone_dx = vec2(0.0);
            vec2 stone_dy = vec2(0.0);
            if (paving_condition > 0) {
                stone_dx = dFdx(stone_uv);
                stone_dy = dFdy(stone_uv);
            }
            float cover = road_grade.r;
            #ifdef SOFT_SHORE
            // Coarse wind deposits vary the edge in world space at walking and distant camera scales.
            float drifts = sin(ground_px.x * 0.11 + ground_px.y * 0.18)
                * cos(ground_px.x * 0.071 - ground_px.y * 0.23);
            float shoulder = smoothstep(0.02, 0.42, cover) * (1.0 - smoothstep(0.42, 0.88, cover));
            float coverage = smoothstep(0.04, 0.89, cover + drifts * shoulder * 0.19);
            if (coverage < 0.008) {
                discard;
            }
            ALPHA = coverage;
            #else
            if (graded_road) {
                // Follow the contours of the verge. Reserve dithering for the subpixel edge,
                // with larger patches in world space to prevent the shoulder sparkling in motion.
                vec2 p = ground_px;
                float clumps = sin(p.x * 0.27 + sin(p.y * 0.34) * 1.6)
                    * cos(p.y * 0.32 - p.x * 0.22);
                float sprigs = sin(p.x * 0.84 - p.y * 0.65) * sin(p.y * 0.73 + p.x * 0.33);
                float edge = cover - 0.45 + edge_roughness * (0.13 * clumps
                    + 0.065 * sprigs * (1.0 - smoothstep(0.65, 2.8, footprint)));
                float pixel = max(0.022, fwidth(edge) * 0.64);
                // Grit moves with the road. A distant edge should not glitter.
                float threshold = 0.5 + (grit - 0.5) * grain * 0.86;
                if (smoothstep(-pixel, pixel, edge) < threshold) {
                    discard;
                }
            } else if (feathered && !graded_road && cover < 0.995) {
                float fleck = mix(hash(floor(at * 0.56)), hash(floor(at * 0.23)), 0.32);
                if (fleck + 0.11 > smoothstep(0.03, 0.93, cover)) {
                    discard;
                }
            }
            #endif
            float pebble = grit > 0.982 ? 1.19 : 1.0;
            vec2 art_px = local_verge ? painted_texels(ground_px, px_dx, px_dy) : ground_px;
            float dust;
            float worn;
            vec3 color = pigment.rgb;
            if (graded_road) {
                float drift = 0.94 + 0.06 * sin(ground_px.x * 0.071 + ground_px.y * 0.11);
                color = mix(verge_pigment.rgb, color, road_grade.g * drift);
                color = mix(color, rut_pigment.rgb, road_grade.b * drift);
                dust = 0.92 + 0.08 * grit + 0.031 * sin(ground_px.x * 0.64 + ground_px.y * 0.79);
                worn = drift;
            } else {
                dust = 0.86 + 0.18 * hash(floor(at / 3.0));
                worn = 0.94 + 0.06 * sin(at.x * 0.13 + at.y * 0.32);
            }
            if (texture_mix > 0.0 && town < 1.0) {
                vec3 painted = textureGrad(road_tile, art_px / 106.0, px_dx / 106.0, px_dy / 106.0).rgb;
                color = mix(color, painted, texture_mix);
            }
            if (town > 0.0) {
                vec3 earth = far_end ? far_town_earth.rgb : town_earth.rgb;
                vec3 lip = far_end ? far_town_verge.rgb : town_verge.rgb;
                vec3 rut = far_end ? far_town_rut.rgb : town_rut.rgb;
                vec3 tint = mix(lip, earth, road_grade.g * worn);
                tint = mix(tint, rut, road_grade.b * worn);
                vec3 art = far_end
                    ? textureGrad(far_town_tile, art_px / 106.0, px_dx / 106.0, px_dy / 106.0).rgb
                    : textureGrad(town_tile, art_px / 106.0, px_dx / 106.0, px_dy / 106.0).rgb;
                color = mix(color, mix(tint, art, 0.32), town);
            }
            if (paving_condition > 0) {
                float centre = 1.0 - smoothstep(0.42, 0.72, abs(path_uv.y));
                if (paving_condition == 2) {
                    // The surviving stone stays in irregular beds across and along the path.
                    float patches = 0.52 + 0.26 * sin(path_uv.x * 0.14 + path_uv.y * 3.7)
                        + 0.17 * cos(path_uv.x * 0.39 - path_uv.y * 5.1);
                    centre *= 0.82 * smoothstep(0.45, 0.73, patches);
                }
                if (centre > 0.0) {
                    vec3 slabs = textureGrad(paving_tile, stone_uv, stone_dx, stone_dy).rgb;
                    color = mix(color, slabs, centre * 0.86);
                }
            }
            vec3 road_color = color * mix(0.95, dust * pebble, grain) * worn;
            float local_weight = road_span > 0.0 ? town : 1.0;
            if (local_verge && local_weight > 0.0) {
                vec3 bare = road_color;
                vec2 p = ground_px;
                float wear = sin(p.x * 0.102 + cos(p.y * 0.077) * 1.4)
                    * cos(p.y * 0.135 - p.x * 0.055);
                road_color *= 0.96 + 0.15 * wear;
                // Irregular pairs of tracks along the actual road, even on the
                // reduced mesh. The gate apron has no path coordinates.
                if (graded_road) {
                    float across = abs(path_uv.y);
                    float width = track_width;
                    float track = abs(across - (0.38 + wear * 0.028));
                    float rim = 1.0 - smoothstep(0.052, 0.105 + width, track);
                    float groove = 1.0 - smoothstep(0.021, 0.05 + width, track);
                    float visible = 1.0 - smoothstep(0.12, 0.31, width);
                    float strength = smoothstep(0.005, 0.21, road_grade.b) * visible;
                    road_color *= 1.0 + (0.26 * rim - 0.59 * groove) * strength;
                    if (paving_condition == 0) {
                        // The unworn strip between the wheels takes on the verge colour.
                        float middle = (1.0 - smoothstep(0.05, 0.28, across)) * visible;
                        float growth = middle * smoothstep(-0.65, 0.58, wear);
                        road_color *= mix(vec3(1.0), vec3(0.71, 0.92, 0.76), growth);
                    }
                }

                // Keep the worn centre legible while the surrounding ground breaks up the shoulder.
                float packed = graded_road ? road_grade.g : cover;
                float shoulder = 1.0 - smoothstep(0.33, 0.94, packed + wear * 0.17);
                if (shoulder > 0.0) {
                    vec2 texel = 1.0 / (far_end ? far_verge_size : verge_size);
                    vec3 verge = far_end
                        ? textureGrad(far_verge_tile, art_px * texel, px_dx * texel, px_dy * texel).rgb * far_verge_grade.rgb
                        : textureGrad(verge_tile, art_px * texel, px_dx * texel, px_dy * texel).rgb * verge_grade.rgb;
                    road_color = mix(road_color, verge * daylight.rgb, shoulder * 0.91);
                }
                road_color = mix(bare, road_color, local_weight);
            }
            ALBEDO = road_color;
        }
        """;

    private ShaderMaterial RoadMaterial(string color, TerrainMaterial? art = null, float weight = 0.6f,
        bool feathered = false, bool softShore = false)
    {
        // The shader variant confines the blended pass to the coastal track.
        Shader shader = softShore
            ? ShoreRoad.Value : FieldRoad.Value;
        var material = new ShaderMaterial { Shader = shader };
        material.SetShaderParameter("pigment", new Color(color));
        material.SetShaderParameter("feathered", feathered);
        if (art is { } tile && MaterialTile(tile) is { } texture)
        {
            material.SetShaderParameter("road_tile", texture);
            material.SetShaderParameter("texture_mix", weight);
        }
        return material;
    }

    internal void AddFieldGateApron(Vector2 gate)
    {
        var apron = FieldSurface();
        const int sides = 24;
        Vector2 centre = gate + Vector2.Down * 11f;
        for (int side = 0; side < sides; side++)
        {
            float a = side * Mathf.Tau / sides;
            float b = (side + 1) * Mathf.Tau / sides;
            Vector2 outerA = Rim(a);
            Vector2 outerB = Rim(b);
            Vector2 innerA = centre.Lerp(outerA, 0.62f);
            Vector2 innerB = centre.Lerp(outerB, 0.62f);
            Vertex(outerA, 0f);
            Vertex(outerB, 0f);
            Vertex(innerA, 1f);
            Vertex(innerA, 1f);
            Vertex(outerB, 0f);
            Vertex(innerB, 1f);
            Vertex(innerA, 1f);
            Vertex(innerB, 1f);
            Vertex(centre, 1f);
        }
        var (_, surface, _) = RegionalRoadPalette(_fieldBiome, highway: true);
        ShaderMaterial paint = RoadMaterial(surface, TerrainMaterialAtlas.Palette(_fieldBiome).Road, 0.40f, feathered: true);
        BindRegionalRoadVerge(paint);
        AddFieldSurface(apron, paint);

        Vector2 Rim(float angle)
        {
            float irregularity = 1f + 0.10f * Mathf.Sin(3f * angle + 0.2f) + 0.045f * Mathf.Sin(7f * angle + 1.8f);
            return centre + Vector2.FromAngle(angle) * new Vector2(31f, 20f) * irregularity;
        }

        void Vertex(Vector2 at, float cover)
        {
            apron.SetColor(new Color(cover, 0f, 0f));
            FieldVertex(apron, at, 0.489f);
        }
    }

    private static (string Verge, string Surface, string Track) RegionalRoadPalette(Terrain terrain, bool highway) =>
        terrain switch
        {
            Terrain.Forest or Terrain.Jungle when !highway => ("#555943", "#82755a", "#72604b"),
            Terrain.Hills => ("#72643f", "#af9466", "#6f5033"),
            Terrain.Plain => ("#7c734d", "#b89363", "#6e4e32"),
            Terrain.Forest or Terrain.Jungle => ("#555746", "#90856a", "#796951"),
            Terrain.River => ("#666555", "#8e856c", "#756a54"),
            Terrain.Coast => ("#7b715c", "#9b9275", "#8b7e64"),
            Terrain.Desert or Terrain.Steppe => ("#776647", "#a9946c", "#937f5d"),
            _ => ("#695f4b", "#9c9075", "#827257"),
        };

    internal void AddFieldRiver(IReadOnlyList<Vector2> points, FieldRiverChannel channel, Color color, Func<Vector2, bool> canPlaceBank)
    {
        var stream = FieldSurface();
        float height = FieldRiverChannel.WaterLevel + 0.15f;
        // The extra lip is covered by the slope. It closes seams between the riverbed and the water surface.

        for (int i = 1; i < points.Count; i++)
        {
            Vector2 a = points[i - 1];
            Vector2 b = points[i];
            Vector2 aw = Vector2.Right * channel.HalfWidthAt(a.Y);
            Vector2 bw = Vector2.Right * channel.HalfWidthAt(b.Y);
            Vector2 lip = Vector2.Right * 1.5f;
            // The buried skirt must not consume the shallow part of the
            // gradient. Keep its whole width at the wet shore colour.
            FieldBand(stream, a - aw - lip, a - aw, b - bw - lip, b - bw, 0f, 0f, height);
            FieldBand(stream, a - aw, a - aw * .42f, b - bw, b - bw * .42f, 0f, 1f, height);
            FieldBand(stream, a - aw * .42f, a + aw * .42f, b - bw * .42f, b + bw * .42f, 1f, 1f, height);
            FieldBand(stream, a + aw * .42f, a + aw, b + bw * .42f, b + bw, 1f, 0f, height);
            FieldBand(stream, a + aw, a + aw + lip, b + bw, b + bw + lip, 0f, 0f, height);
        }

        // Adjacent strips share their shore and bed attributes.
        stream.Index();
        AddFieldSurface(stream, WaterMaterial(color.Darkened(0.08f), hasShore: true, flow: 7.4f,
            bed: TerrainMaterial.RiverPebbles, freshwaterChannel: true, reflectLamps: true));
        AddRiverBanks(points, channel, canPlaceBank);
    }

    private const float TravelChannelLevel = 0.34f;

    internal void AddFieldPool(Vector2 centre, Vector2 radii, Texture2D? tile, Color color, bool muddy = false, bool shore = false, Node3D? parent = null, bool sideChannel = false, bool marsh = false)
    {
        if (shore || sideChannel)
        {
            AddCoastalShingle(centre, radii, parent, shore);
        }
        else if (!muddy && !sideChannel)
        {
            AddSmallPoolBank(centre, radii, parent, marsh);
        }

        var surface = FieldSurface();
        int sides = shore ? 72 : 48;
        float inset = shore || sideChannel ? 21f : Mathf.Clamp(Mathf.Min(radii.X, radii.Y) * 0.35f, 4f, 10f);
        float phase = marsh ? FieldMarshStyle.Phase(centre) : 0f;
        if (marsh)
        {
            inset = Mathf.Clamp(Mathf.Min(radii.X, radii.Y) * 0.68f, 7f, 17f);
        }
        float waterLevel = sideChannel ? TravelChannelLevel : muddy ? 0.19f : 0.23f;
        for (int i = 0; i < sides; i++)
        {
            float angleA = i * Mathf.Tau / sides;
            float angleB = (i + 1) * Mathf.Tau / sides;
            Vector2 a = Vector2.FromAngle(angleA) * radii;
            Vector2 b = Vector2.FromAngle(angleB) * radii;
            Vector2 nearA = a.MoveToward(Vector2.Zero, InsetAt(angleA));
            Vector2 nearB = b.MoveToward(Vector2.Zero, InsetAt(angleB));
            Vertex(a, 0f);
            Vertex(b, 0f);
            Vertex(nearA, 1f);
            Vertex(nearA, 1f);
            Vertex(b, 0f);
            Vertex(nearB, 1f);
            Vertex(Vector2.Zero, 1f);
            Vertex(nearA, 1f);
            Vertex(nearB, 1f);
        }
        ShaderMaterial material = muddy
            ? RoadMaterial("#6e624e", TerrainMaterial.Silt, 0.34f, feathered: true)
            : WaterMaterial(marsh ? FieldMarshStyle.Peat : shore || sideChannel ? color : color.Lerp(new Color("#58786b"), 0.62f), hasShore: true,
                flow: sideChannel ? 2.3f : 0f, direction: sideChannel ? Vector2.Right : Vector2.Down,
                bed: shore ? TerrainMaterial.ShorebedSand : TerrainMaterial.RiverPebbles, quietPool: marsh, sideChannel: sideChannel,
                coastalOptics: (shore || sideChannel) && !marsh);
        if (muddy && tile is not null)
        {
            material.SetShaderParameter("road_tile", tile);
        }
        AddFieldSurface(surface, material, parent);

        float InsetAt(float angle) => marsh ? inset * (0.79f + Mathf.Sin(angle * 2f + phase) * 0.16f
            + Mathf.Sin(angle * 5f - phase) * 0.08f) : inset;

        void Vertex(Vector2 at, float depth)
        {
            surface.SetColor(new Color(depth, 0f, 0f));
            FieldVertex(surface, centre + at, waterLevel);
        }
    }

    private void AddSmallPoolBank(Vector2 centre, Vector2 radii, Node3D? parent, bool marsh)
    {
        var bank = FieldSurface();
        float phase = (centre.X + centre.Y * 0.71f) * 0.042f;
        if (marsh)
        {
            BuildMarshPoolBank(bank, centre, radii, FieldMarshStyle.Phase(centre));
        }
        else
        {
            const int sides = 48;
            for (int i = 0; i < sides; i++)
            {
                float angle = i * Mathf.Tau / sides;
                float next = (i + 1) * Mathf.Tau / sides;
                Vertex(angle, false);
                Vertex(next, false);
                Vertex(angle, true);
                Vertex(angle, true);
                Vertex(next, false);
                Vertex(next, true);
            }
        }
        AddFieldSurface(bank, RoadMaterial(marsh ? "#a39671" : "#a59c82", TerrainMaterial.RiverPebbles,
            marsh ? 0.25f : 0.14f, feathered: true), parent);

        var pebbles = new List<Transform3D>();
        var rushes = new List<Transform3D>();
        for (int group = 0; group < 3; group++)
        {
            float side = phase + group * 2.39996f;
            for (int i = 0; i < 4; i++)
            {
                float angle = side + (i - 1.5f) * 0.16f;
                float size = 1.8f + 1.9f * Mathf.Abs(Mathf.Sin(angle * 3.8f));
                Vector2 direction = Vector2.FromAngle(angle);
                Vector2 at = centre + direction * (radii + Vector2.One * (1.8f + i * 0.56f));
                pebbles.Add(FieldTransform(at, 0.38f, new Vector3(size, size * 0.52f, size * 0.85f), angle * 2.3f));
                if (i % 2 == 0)
                {
                    float height = 4.7f + 1.6f * Mathf.Sin(side * 3.1f + i);
                    rushes.Add(FieldTransform(at + direction * 2.5f, 0.2f,
                        new Vector3(height * 0.83f, height, height * 0.78f), angle));
                }
            }
        }
        AddFieldInstances(CliffRock("#8d897b"), pebbles, parent, castShadows: false);
        AddFieldInstances(GrassTuft("#667549"), rushes, parent, castShadows: false);

        void Vertex(float angle, bool outer)
        {
            float width = 5.7f + 1.8f * Mathf.Sin(angle * 7f + phase)
                + 1.5f * Mathf.Cos(angle * 13f - phase);
            float shelf = 0.8f + Mathf.Max(0f, Mathf.Sin(angle * 2f + phase) + 0.4f * Mathf.Sin(angle * 5f)) * 5.5f;
            Vector2 at = centre + Vector2.FromAngle(angle) * (radii + Vector2.One * (outer ? width : -shelf));
            bank.SetColor(outer ? Colors.Black : Colors.White);
            FieldVertex(bank, at, outer ? 0.09f : 0.40f);
        }
    }

    private void AddCoastalShingle(Vector2 centre, Vector2 radii, Node3D? parent, bool openCoast)
    {
        var surface = FieldSurface();
        const int sides = 72;
        for (int i = 0; i < sides; i++)
        {
            float angle = i * Mathf.Tau / sides;
            float next = (i + 1) * Mathf.Tau / sides;
            Vertex(angle, false);
            Vertex(next, false);
            Vertex(angle, true);
            Vertex(angle, true);
            Vertex(next, false);
            Vertex(next, true);
        }
        ShaderMaterial material = openCoast ? CoastalStrandMaterial()
            : RoadMaterial("#68604c", TerrainMaterial.CoastalShingle, 0.45f, feathered: true);
        AddFieldSurface(surface, material, parent);

        void Vertex(float angle, bool outer)
        {
            float width = (openCoast ? 14.0f : 7.5f) + 3.5f * Mathf.Sin(angle * 13f) + 2.2f * Mathf.Cos(angle * 29f);
            Vector2 at = centre + Vector2.FromAngle(angle) * (radii + Vector2.One * (outer ? width : -1f));
            surface.SetColor(outer ? Colors.Black : Colors.White);
            FieldVertex(surface, at, openCoast ? 0.18f : 0.13f);
        }
    }

    private ShaderMaterial CoastalStrandMaterial()
    {
        if (_shoreBand is not null)
        {
            return _shoreBand;
        }

        _strandShader ??= new Shader { Code = StrandShader };
        var material = new ShaderMaterial { Shader = _strandShader };
        if (MaterialTile(TerrainMaterial.PaintedShingle) is { } shingles)
        {
            material.SetShaderParameter("shingle", shingles);
            material.SetShaderParameter("textured", true);
        }

        _shoreBand = material;
        return material;
    }

    internal void SetCoastalTide(int height)
    {
        if (_shoreBand is not { } band || height == _shoreTide)
        {
            return;
        }

        band.SetShaderParameter("tide", height / 1000f);
        _shoreTide = height;
    }

    internal void AddFieldBridge(Rect2 footprint)
    {
        ClearActorGroundCache();
        Material stone = RoadMaterial("#b3a38b", TerrainMaterial.Paving, 0.62f);
        Material timber = WeatheredTimber() ?? FieldMaterial(new Color("#6f5238"));
        Material plinth = RoadMaterial("#574d44", TerrainMaterial.Granite, 0.54f);
        Vector2 centre = footprint.GetCenter();
        float reach = footprint.Size.X * 0.5f;
        float halfDeck = footprint.Size.Y * 0.5f;
        var span = BuildFieldBridgeSpan(footprint);
        _fieldBridgeSpans.Add(span);
        InvalidateCameraGround();

        const int sections = FieldBridgeSections;
        var rails = new List<Transform3D>();
        var piers = new Node3D { Position = Spatial(centre) };
        _fortifications.AddChild(piers);
        for (int segment = 0; segment < sections; segment++)
        {
            FieldBridgeSlope piece = span.Deck[segment];
            float left = piece.Left - centre.X, right = piece.Right - centre.X;
            float low = piece.Low, high = piece.Low + (right - left) * piece.Slope;
            const float railHeight = 3.7f;
            foreach (float side in new[] { -halfDeck, halfDeck })
            {
                float angle = Mathf.Atan2(high - low, right - left);
                var slope = new Basis(Vector3.Back, angle);
                float length = new Vector2(right - left, high - low).Length();
                Vector2 mid = centre + new Vector2((left + right) * 0.5f, side);
                float lift = (low + high) * 0.5f;
                rails.Add(new Transform3D(slope.ScaledLocal(new Vector3(length + 0.2f, 1.7f, 2f)),
                    Spatial(mid, lift + railHeight)));
                rails.Add(new Transform3D(slope.ScaledLocal(new Vector3(length + 0.2f, 1.6f, 2.25f)),
                    Spatial(mid, lift - 0.65f)));
                if (segment % 2 == 0 || segment == sections - 1)
                {
                    float postX = segment == sections - 1 ? right : left;
                    float footing = segment == sections - 1 ? high : low;
                    var size = segment == 0 || segment == sections - 1
                        ? new Vector3(3.3f, 6.8f, 3.3f) : new Vector3(2.4f, 5.6f, 2.6f);
                    rails.Add(new Transform3D(Basis.Identity.ScaledLocal(size),
                        Spatial(centre + new Vector2(postX, side), footing + size.Y * .5f - .5f)));
                }
            }
        }
        AddFieldBridgeArch(span, stone, plinth);
        AddFieldBridgeLanterns(span);
        AddFieldInstances(new BoxMesh { Size = Vector3.One, Material = timber }, rails);
        foreach (float side in new[] { -1f, 1f })
        {
            float x = (reach - 13f) * side;
            // Keep the entire flat pier cap under the descending deck.
            float lift = span.HeightAt(centre.X + x + side * 4.45f) - .18f;
            AddPiece(piers, new Vector3(x, (lift - 10.2f) * 0.5f, 0f),
                new Vector3(7f, lift + 10.2f, halfDeck * DepthScale * 2f + 1.9f), plinth);
            AddPiece(piers, new Vector3(x, lift - 0.65f, 0f),
                new Vector3(8.9f, 1.4f, halfDeck * DepthScale * 2f + 2.4f), stone);
        }
    }

    internal void AddFieldTown(IReadOnlyList<(Vector2 Position, string Piece)> pieces, Vector2 town, Vector2 gate,
        TownStyleDef? style, Func<Vector2, float> apronClearance)
    {
        var shader = StreetWalls.Value;
        // Match the street's light and lacquer. Lime plaster belongs on houses,
        // while the wall facing the road needs a darker, weathered stone footing.
        Color lantern = new(style?.Ambience?.Light ?? "#ffb860");
        _lanternPaper.AlbedoColor = lantern.Darkened(0.25f);
        _lanternPaper.Emission = lantern;
        SetWindowTone(lantern);
        Color masonry = MaterialColor(style?.Colors.Wall ?? "#a18170").Lerp(new Color("#504650"), 0.48f);
        var stone = WallMaterial(shader, masonry, new Vector2(8f, 4f), true);
        Color trim = new Color("#8f4840").Lerp(MaterialColor(style?.Colors.Trim ?? "#805041"), 0.62f);
        var timber = WallMaterial(shader, trim, new Vector2(6f, 21f), false);
        string roofStyle = style?.Roof ?? "curved_tile";
        Color roofColor = MaterialColor(style?.Colors.Roof ?? "#506e74");
        PaintArchitecture(stone, TerrainMaterial.PaintedMasonry);
        PaintArchitecture(timber, roofStyle == "curved_tile" ? TerrainMaterial.PaintedLacquer : TerrainMaterial.PaintedPine);
        var roof = RoofMaterial(shader, roofColor, roofStyle);
        var footings = new List<(Rect2 Bounds, float Radius)>();
        GateApron? apron = null;
        if (SurveyedGate is { } entry && style != null)
            AddGateWard(entry, shader, style, footings);
        else
        {
            var buildings = new List<Building>();
            foreach ((Vector2 feet, string name) in pieces)
            {
                if (!IsGateBuilding(name))
                {
                    continue;
                }
                StructureShape shape = name switch
                {
                    "office" => StructureShape.Hall,
                    "temple" => StructureShape.Temple,
                    "market" => StructureShape.Market,
                    "tavern" => StructureShape.Tavern,
                    "smithy" => StructureShape.Workshop,
                    _ => StructureShape.House,
                };
                Vector2 size = name switch
                {
                    "office" or "temple" => new Vector2(60f, 30f),
                    "tavern" or "market" => new Vector2(39f, 24f),
                    _ => new Vector2(32f, 21f),
                };
                buildings.Add(new Building(new Rect2(feet - new Vector2(size.X / 2f, size.Y), size),
                    shape, Facing.South, roofStyle));
            }
            apron = PrepareGateApron(buildings, town, gate, style, apronClearance);
            IndexGateRoofs(buildings, pieces, gate);
            foreach (var building in buildings) footings.Add((building.Bounds, FootingRadius(building)));
            AddBuildings(buildings, shader, stone, timber, roof, roofColor, style, fieldTown: true);
        }
        AddTownApproach(town, gate, style, shader, stone, timber, roof);
        AddFieldGatePiers(gate, style, stone, timber, roof);
        foreach (var (bounds, venue) in _gateRoofs)
            if (venue == "gate") footings.Add((new Rect2(GroundOffset(bounds.Position), GroundOffset(bounds.Size)), 8f));
        BakeGateContact(footings, apron);
    }

    internal static bool HasFieldMesh(GroundArt.Decoration piece) =>
        piece.Name.Contains("tree", StringComparison.Ordinal) || piece.Name is "pine" or "palm" or "cactus" or "oak"
            or "willow" or "fir" or "cypress" or "deadwood" or "boulder" or "ice_rock" or "scree" or "rock" or "bush"
            || piece.Source.Size.Y >= 22f;

    internal void AddFieldNature(IReadOnlyList<GroundArt.Decoration> pieces, Terrain terrain, Vector2 towardShore,
        List<(Vector2 Feet, float Height, uint Seed)> trees, Func<Vector2, bool> roadside)
    {
        var bushes = new List<Transform3D>();
        ArrayMesh? thicket = terrain is Terrain.Plain or Terrain.Hills or Terrain.River or Terrain.Forest or Terrain.Coast
            ? PropMeshes.Journey("bramble") : null;
        var pines = new List<(Vector2 Feet, float Height, uint Seed, string Species)>();
        var palms = new List<(Vector2 Feet, float Height, uint Seed)>();
        var willows = new List<(Vector2 Feet, float Height, uint Seed)>();
        var birches = new List<(Vector2 Feet, float Height, uint Seed)>();
        var rocks = new List<Transform3D>();
        var cacti = new List<Transform3D>();
        foreach (GroundArt.Decoration piece in pieces)
        {
            if (!HasFieldMesh(piece) || OverlapsEdgeTree(piece.Feet))
            {
                continue;
            }

            Vector2 at = piece.Feet;
            float variant = 0.8f + 0.37f * (0.5f + 0.5f * Mathf.Sin(at.X * 0.713f + at.Y));
            float height = Mathf.Clamp(piece.Source.Size.Y, 11f, 34f) * variant;
            // Keep the same trunks and ground contacts along the lane, with a
            // lower canopy where a turn can put a traveller behind the tree.
            // This is sampled once on layout, independent of camera and detail.
            if (height > 13f && piece.Name is not ("boulder" or "scree" or "bush" or "thicket")
                && !piece.Name.Contains("rock", StringComparison.Ordinal) && roadside(at))
                height = 10f + 3f * variant;
            if (piece.Name.Contains("cactus", StringComparison.Ordinal))
            {
                uint seed = TownGround.Hash((int)at.X, (int)at.Y, 439);
                float yaw = seed % 64 * Mathf.Tau / 64f;
                var scale = new Vector3(height * 0.7f, height, height * 0.7f);
                cacti.Add(new Transform3D(new Basis(Vector3.Up, yaw).ScaledLocal(scale), GroundSpatial(at)));
            }
            else if (piece.Name.Contains("palm", StringComparison.Ordinal))
            {
                palms.Add((at, height * 1.17f, TownGround.Hash((int)at.X, (int)at.Y, 406)));
            }
            else if (piece.Name == "birch")
            {
                birches.Add((at, height * 1.43f, TownGround.Hash((int)at.X, (int)at.Y, 843)));
            }
            else if (piece.Name == "willow")
            {
                willows.Add((at, height * 1.20f, TownGround.Hash((int)at.X, (int)at.Y, 567)));
            }
            else if (piece.Name is "boulder" or "ice_rock" or "scree" or "rock" || piece.Name.Contains("rock", StringComparison.Ordinal))
            {
                uint seed = TownGround.Hash((int)at.X, (int)at.Y, 617);
                float yaw = seed % 64 * Mathf.Tau / 64f;
                float cap = piece.Name == "scree" ? 0.43f : 0.74f;
                var scale = new Vector3(height * 1.15f, height * cap, height * (0.74f + seed % 9 * 0.038f));
                float reach = scale.X * 0.33f;
                Vector2 across = Vector2.Right * reach;
                Vector2 along = Vector2.Down * (reach / DepthScale);
                float riseX = FieldSurfaceLevel(at + across) - FieldSurfaceLevel(at - across);
                float riseZ = FieldSurfaceLevel(at + along) - FieldSurfaceLevel(at - along);
                Vector3 normal = new Vector3(-riseX, reach * 2f, -riseZ).Normalized();
                var seated = new Basis(new Quaternion(Vector3.Up, normal)) * new Basis(Vector3.Up, yaw);
                rocks.Add(new Transform3D(seated.ScaledLocal(scale), GroundSpatial(at, scale.Y * 0.18f)));
            }
            else
            {
                bool pine = piece.Name.Contains("pine", StringComparison.Ordinal) || piece.Name is "fir" or "cypress";
                if (pine)
                {
                    float scale = terrain is Terrain.Mountain or Terrain.Forest ? 1.49f : 1.25f;
                    pines.Add((at, height * scale, TownGround.Hash((int)at.X, (int)at.Y, 962), piece.Name));
                }
                else if (piece.Name is "bush" or "thicket")
                {
                    if (thicket is not null)
                    {
                        float yaw = TownGround.Hash((int)at.X, (int)at.Y, 673) % 88 * .071f;
                        bushes.Add(FieldTransform(at, -.14f, Vector3.One * (height * .085f), yaw));
                        continue;
                    }
                    for (int i = -1; i <= 1; i++)
                    {
                        bushes.Add(FieldTransform(at + new Vector2(i * height * 0.23f, -Mathf.Abs(i) * 1.8f),
                            height * 0.21f, new Vector3(height * 0.68f, height * 0.52f, height * 0.61f), variant + i));
                    }
                }
                else
                {
                    // Tree sprites were shorter than a traveller. Give the canopy space above the path.
                    float scale = terrain is Terrain.Forest or Terrain.Jungle ? 1.52f : 1.18f;
                    trees.Add((at, height * scale, TownGround.Hash((int)at.X, (int)at.Y, 671)));
                }
            }
        }

        (string canopy, _, string mineral, string conifer) = terrain switch
        {
            Terrain.Mountain => ("#465a4c", "#73784f", "#7b7583", "#3f6358"),
            Terrain.River => ("#527051", "#809363", "#777d72", "#557456"),
            Terrain.Coast => ("#5b7063", "#86927a", "#968778", "#536b64"),
            Terrain.Desert or Terrain.Steppe => ("#6e7951", "#8f905c", "#a58a6e", "#626e54"),
            Terrain.Jungle => ("#375b4e", "#54785f", "#706a60", "#3a5e53"),
            _ => ("#546d45", "#80905d", "#817b73", "#496653"),
        };
        if (thicket is not null) PlantBank(thicket, bushes, casts: true);
        else AddFieldInstances(FieldOrb(canopy), bushes);
        AddBroadleafTrees(trees, FieldMaterial(new Color("#665041")), onField: true);
        if (rocks.Count > 0)
        {
            var stone = CliffRock(mineral);
            AddFieldInstances(stone, rocks);
            KeepGateRocks(stone, rocks);
        }
        if (cacti.Count > 0)
        {
            _fieldCactusMesh ??= BuildFieldCactus();
            AddFieldInstances(_fieldCactusMesh, cacti);
        }
        AddPalms(palms);
        AddWillows(willows, onField: true);
        AddFieldBirches(birches);
        AddConifers(pines, new Color(conifer), towardShore);
    }

    private ArrayMesh? _fieldCactusMesh;

    private static ArrayMesh BuildFieldCactus()
    {
        var cactus = FieldSurface();
        cactus.SetSmoothGroup(0);
        AddRibbedStem((-0.03f, -0.08f, 0.14f), (0f, 0.48f, 0.145f),
            (0.025f, 0.84f, 0.115f), (0.032f, 0.98f, 0.045f), (0.033f, 1.00f, 0f));
        AddRibbedStem((0.065f, 0.28f, 0.094f), (0.24f, 0.30f, 0.091f),
            (0.33f, 0.42f, 0.087f), (0.34f, 0.64f, 0.075f), (0.34f, 0.70f, 0f));
        AddRibbedStem((-0.07f, 0.44f, 0.084f), (-0.22f, 0.46f, 0.081f),
            (-0.30f, 0.56f, 0.074f), (-0.31f, 0.75f, 0.060f), (-0.31f, 0.79f, 0f));
        cactus.GenerateNormals();
        return FinishFieldSurface(cactus, FieldMaterial(new Color("#76885e")));

        void AddRibbedStem(params (float Offset, float Height, float Radius)[] rings)
        {
            const int segments = 12;
            for (int ring = 0; ring < rings.Length - 1; ring++)
            {
                for (int side = 0; side < segments; side++)
                {
                    Vector3 lower = Vertex(ring, side);
                    Vector3 next = Vertex(ring, side + 1);
                    Vector3 upper = Vertex(ring + 1, side);
                    cactus.AddVertex(lower);
                    cactus.AddVertex(next);
                    cactus.AddVertex(upper);
                    if (rings[ring + 1].Radius > 0f)
                    {
                        cactus.AddVertex(next);
                        cactus.AddVertex(Vertex(ring + 1, side + 1));
                        cactus.AddVertex(upper);
                    }
                }
            }

            Vector3 Vertex(int ring, int side)
            {
                var (offset, height, radius) = rings[ring];
                var first = rings[Math.Max(0, ring - 1)];
                var last = rings[Math.Min(rings.Length - 1, ring + 1)];
                Vector2 across = new Vector2(last.Height - first.Height, first.Offset - last.Offset).Normalized();
                float angle = (side % segments) * Mathf.Tau / segments;
                float rib = radius * ((side & 1) == 0 ? 1f : 0.80f);
                Vector2 planar = new Vector2(offset, height) + across * (rib * Mathf.Cos(angle));
                return new Vector3(planar.X, planar.Y, rib * Mathf.Sin(angle));
            }
        }
    }

    private Transform3D FieldTransform(Vector2 at, float height, Vector3 size, float yaw) =>
        new(new Basis(Vector3.Up, yaw).Scaled(size), GroundSpatial(at, height));

    private static SphereMesh FieldOrb(string color) => new()
    {
        Radius = 0.5f,
        Height = 1f,
        RadialSegments = 7,
        Rings = 3,
        Material = FieldMaterial(new Color(color)),
    };

    private MultiMeshInstance3D? AddFieldInstances(Mesh mesh, IReadOnlyList<Transform3D> instances, Node3D? parent = null, bool castShadows = true)
    {
        if (instances.Count == 0)
        {
            return null;
        }
        var batch = new MultiMesh { TransformFormat = MultiMesh.TransformFormatEnum.Transform3D, Mesh = mesh,
            InstanceCount = instances.Count };
        UploadFieldTransforms(batch, instances);
        var node = new MultiMeshInstance3D
        {
            Multimesh = batch,
            CastShadow = castShadows ? GeometryInstance3D.ShadowCastingSetting.On : GeometryInstance3D.ShadowCastingSetting.Off,
        };
        (parent ?? _fortifications).AddChild(node);
        return node;
    }

    private void AddFieldSections(Mesh mesh, IReadOnlyList<Transform3D> instances, bool castShadows = true,
        float boundsPadding = 0f, bool splitDepth = false, int splitAt = 1)
    {
        if (instances.Count == 0) return;
        if (splitDepth && instances.Count >= 48 && (CullFieldGroves || (_townGround is not null && _builtStreet is null)))
        {
            AddStreetBatch(mesh, instances, castShadows, boundsPadding);
            return;
        }
        if (instances.Count < splitAt)
        {
            AddSection(instances);
            return;
        }

        // The renderer culls a whole MultiMesh at once. Roadside strips only need X,
        // while groves and crops may spread across both sides of the camera.
        const float sectionWidth = 384f;
        var sections = new Dictionary<Vector2I, List<Transform3D>>();
        foreach (Transform3D transform in instances)
        {
            var section = new Vector2I(Mathf.FloorToInt(transform.Origin.X / sectionWidth),
                splitDepth ? Mathf.FloorToInt(transform.Origin.Z / sectionWidth) : 0);
            if (!sections.TryGetValue(section, out List<Transform3D>? local))
            {
                sections.Add(section, local = new List<Transform3D>());
            }
            local.Add(transform);
        }

        foreach (List<Transform3D> local in sections.Values)
        {
            AddSection(local);
        }

        void AddSection(IReadOnlyList<Transform3D> local)
        {
            // Use the full transformed meshes, including overhang across cell boundaries.
            MultiMesh batch = AddFieldInstances(mesh, local, castShadows: castShadows)!.Multimesh;
            if (boundsPadding > 0f)
            {
                batch.CustomAabb = batch.GetAabb().Grow(boundsPadding);
            }
        }
    }

    private static void UploadFieldTransforms(MultiMesh batch, IReadOnlyList<Transform3D> instances)
    {
        if (instances.Count < 64)
        {
            for (int i = 0; i < instances.Count; i++)
            {
                batch.SetInstanceTransform(i, instances[i]);
            }
            return;
        }

        // Godot takes three rows of four floats for each transform.
        const int transformSize = 12;
        var buffer = new float[instances.Count * transformSize];
        for (int i = 0; i < instances.Count; i++)
        {
            WriteFieldTransform(buffer, i * transformSize, instances[i]);
        }
        batch.Buffer = buffer;
    }

    // Godot takes the transform as three four-float rows.
    private static void WriteFieldTransform(float[] buffer, int offset, Transform3D transform)
    {
        Basis basis = transform.Basis;
        Vector3 origin = transform.Origin;
        buffer[offset] = basis.X.X;
        buffer[offset + 1] = basis.Y.X;
        buffer[offset + 2] = basis.Z.X;
        buffer[offset + 3] = origin.X;
        buffer[offset + 4] = basis.X.Y;
        buffer[offset + 5] = basis.Y.Y;
        buffer[offset + 6] = basis.Z.Y;
        buffer[offset + 7] = origin.Y;
        buffer[offset + 8] = basis.X.Z;
        buffer[offset + 9] = basis.Y.Z;
        buffer[offset + 10] = basis.Z.Z;
        buffer[offset + 11] = origin.Z;
    }

    private Material TiledFieldMaterial(Texture2D? tile, Color fallback, bool regional, Texture2D? from = null,
        Texture2D? to = null, float span = 0f, Color? grade = null, Color? fromGrade = null, Color? toGrade = null)
    {
        if (tile is null)
        {
            return FieldMaterial(fallback);
        }
        var mat = new ShaderMaterial { Shader = (regional ? RegionalFloor : FieldFloor).Value };
        mat.SetShaderParameter("base_tile", tile);
        mat.SetShaderParameter("terrain_grade", grade ?? Colors.White);
        mat.SetShaderParameter("base_size", tile.GetSize());
        if (!regional)
        {
            mat.SetShaderParameter("from_grade", fromGrade ?? Colors.White);
            mat.SetShaderParameter("to_grade", toGrade ?? Colors.White);
            mat.SetShaderParameter("from_tile", from ?? tile);
            mat.SetShaderParameter("from_size", (from ?? tile).GetSize());
            mat.SetShaderParameter("to_tile", to ?? tile);
            mat.SetShaderParameter("to_size", (to ?? tile).GetSize());
            mat.SetShaderParameter("span", span);
            mat.SetShaderParameter("approach", from is not null || to is not null);
        }

        _fieldTiledMaterials.Add(mat);
        return mat;
    }

    // Each straight run already ends at its bend, joint or rim. Keep both
    // caps and every radial edge. Only opt in pieces without vertex motion.
    private static int StraightRings => GameOptions.LowGraphics ? 0 : 4;

    private static StandardMaterial3D FieldMaterial(Color color) => new()
    {
        AlbedoColor = color,
        DiffuseMode = BaseMaterial3D.DiffuseModeEnum.Toon,
        CullMode = BaseMaterial3D.CullModeEnum.Disabled,
        Roughness = 1f,
    };

    private static SurfaceTool FieldSurface()
    {
        var surface = new SurfaceTool();
        surface.Begin(Mesh.PrimitiveType.Triangles);
        return surface;
    }

    private static void FieldVertex(SurfaceTool surface, Vector2 at, float height, FieldRelief? relief = null)
    {
        surface.SetNormal(Vector3.Up);
        surface.SetUV(at);
        surface.AddVertex(Spatial(at, height + (relief?.Height(at) ?? 0f)));
    }

    private static void FieldQuad(SurfaceTool mesh, Vector2 a, Vector2 b, Vector2 c, Vector2 d, float height, FieldRelief? relief = null)
    {
        if ((b - a).Cross(c - a) < 0f)
        {
            (b, c) = (c, b);
        }
        FieldVertex(mesh, a, height, relief);
        FieldVertex(mesh, b, height, relief);
        FieldVertex(mesh, c, height, relief);
        FieldVertex(mesh, c, height, relief);
        FieldVertex(mesh, b, height, relief);
        FieldVertex(mesh, d, height, relief);
    }

    private static void FieldBand(SurfaceTool mesh, Vector2 a, Vector2 b, Vector2 c, Vector2 d,
        float left, float right, float height, FieldRelief? relief = null)
    {
        Triangle((a, left), (b, right), (c, left));
        Triangle((b, right), (d, right), (c, left));

        void Triangle((Vector2 At, float Cover) p, (Vector2 At, float Cover) q, (Vector2 At, float Cover) r)
        {
            if ((q.At - p.At).Cross(r.At - p.At) < 0f)
            {
                (q, r) = (r, q);
            }
            Vertex(p);
            Vertex(q);
            Vertex(r);
        }

        void Vertex((Vector2 At, float Cover) point)
        {
            mesh.SetColor(new Color(point.Cover, 0f, 0f));
            FieldVertex(mesh, point.At, height, relief);
        }
    }

    private static ArrayMesh FinishFieldSurface(SurfaceTool surface, Material material)
    {
        surface.SetMaterial(material);
        return surface.Commit();
    }

    private void AddFieldSurface(SurfaceTool surface, Material material, Node3D? parent = null) =>
        (parent ?? _fortifications).AddChild(new MeshInstance3D
        {
            Mesh = FinishFieldSurface(surface, material),
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
        });
}
