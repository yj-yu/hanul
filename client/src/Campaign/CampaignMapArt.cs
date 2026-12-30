using System.Text.Json;
using System.Text.Json.Serialization;
using Godot;
using Hanul.Sim.Campaign;
using Hanul.Sim.Content;

namespace Hanul.Client.Campaign;

/// <summary>
/// The painted picture of a scenario's map (made by tools/mappaint) and the region-id picture that lets a shader
/// colour each region's territory by its owner. Found by matching the picture's region list to the world's regions.
/// </summary>
public sealed partial class CampaignMapArt
{
    private const string Root = "res://assets/maps/";
    // Share shader programs. Every campaign owns its materials, weather and fog.
    private static readonly Lazy<Shader> TerrainProgram = new(() => new Shader { Code = TerrainShader });
    private static readonly Lazy<Shader> BorderProgram = new(() => new Shader { Code = OverlayShader });

    private const string OverlayShader = """
        shader_type canvas_item;
        uniform sampler2D owners : filter_nearest, repeat_disable;
        uniform sampler2D haze_noise : filter_linear, repeat_enable;
        uniform sampler2D mist : filter_linear, repeat_disable;
        uniform bool has_mist;
        uniform sampler2D fog_terrain : filter_nearest, repeat_disable;
        uniform bool has_fog_terrain;
        uniform vec2 texel;
        uniform float fill_alpha : hint_range(0.0, 1.0) = 0.24;
        uniform vec4 border : source_color = vec4(0.17, 0.13, 0.09, 0.9);
        uniform vec4 fog_colour : source_color = vec4(0.68, 0.75, 0.78, 1.0);

        // region id + 1 in red (low byte) and green (high byte)
        int region_id(vec4 c) {
            return int(c.r * 255.0 + 0.5) + 256 * int(c.g * 255.0 + 0.5);
        }

        vec4 owner_of(int id) {
            return texelFetch(owners, ivec2(id, 0), 0);
        }

        // the second row marks sea regions, which are nobody's and draw no frontier against the coast
        bool open_water(int id) {
            return id == 0 || texelFetch(owners, ivec2(id, 1), 0).r > 0.5;
        }

        varying vec4 modulate;

        void vertex() {
            modulate = COLOR;
        }

        void fragment() {
            vec4 region = texture(TEXTURE, UV);
            int id = region_id(region);
            vec4 own = owner_of(id);
            // The traveller already sees the local banner. Let the relief
            // read through the wash, keeping the full strategic overlay.
            vec4 col = vec4(own.rgb, own.a * fill_alpha * (has_mist ? .54 : 1.0));
            // An interior texel has the same region on all four sides. Older ID images leave blue at zero.
            if (region.b < 0.5 && !open_water(id)) {
                int l = region_id(texture(TEXTURE, UV - vec2(texel.x, 0.0)));
                int u = region_id(texture(TEXTURE, UV - vec2(0.0, texel.y)));
                int r = region_id(texture(TEXTURE, UV + vec2(texel.x, 0.0)));
                int d = region_id(texture(TEXTURE, UV + vec2(0.0, texel.y)));
                bool edge = (!open_water(l) && l != id && owner_of(l) != own)
                    || (!open_water(u) && u != id && owner_of(u) != own)
                    || (!open_water(r) && r != id && owner_of(r) != own)
                    || (!open_water(d) && d != id && owner_of(d) != own);
                if (edge) {
                    col = border;
                }
            }
            // the third row is the traveller's fog: 0 seen with their own eyes, ~0.5 known from maps and talk, 1 unknown
            // Rivers and lakes can have no region of their own. They
            // inherit the surrounding mist. The deep ocean stays open.
            float water = has_mist && has_fog_terrain ? texture(fog_terrain, UV).g * 255.0 : 255.0;
            if (has_mist && (!has_fog_terrain ? id != 0 : water < 64.0)) {
                float fog = texelFetch(owners, ivec2(id, 2), 0).r;
                // The haze follows the terrain instead of outlining the
                // political cells. Anchor the curls at every zoom level.
                vec2 ground = floor(UV / texel);
                float bank = texture(haze_noise, ground / 417.0).r;
                float curl = texture(haze_noise, ground / 148.0 + vec2(.39, .24)).r;
                vec2 drift = (vec2(bank, curl) - .5) * 19.0;
                float density = texture(mist, UV + drift * texel).r;
                float a = .14 * smoothstep(.01, .23, density)
                    + .86 * smoothstep(.22, .60, density);
                // Only blur the art. The real id sets a hard minimum on
                // unexplored land, even on a one-texel coastal island.
                a = max(a, fog > .7 ? .97 : fog * .20);
                if (has_fog_terrain && water > 15.5) {
                    // Match the painter's ocean fade. Even a faint film
                    // over deep water used to trace the offshore cells.
                    vec2 inset = min(UV, vec2(1.0) - UV);
                    a *= (1.0 - smoothstep(19.0, 64.0, water))
                        * smoothstep(0.0, 0.065, min(inset.x, inset.y));
                }
                float out_a = a + col.a * (1.0 - a);
                float light = .82 + .16 * bank + .095 * curl;
                vec3 veil = fog_colour.rgb * light + vec3(.031, .022, .0) * smoothstep(.35, .79, curl);
                vec3 rgb = (veil * a + col.rgb * col.a * (1.0 - a)) / max(out_a, 0.001);
                col = vec4(rgb, out_a);
            }
            COLOR = col * modulate;
        }
        """;

    /// <summary>
    /// Brings the painted relief to life: swell, glints and surf on the sea, flowing rivers, the season's colours on
    /// woods and fields, snow by latitude and height, drifting cloud shadows and, zoomed out, the clouds themselves.
    /// The sun moves with the hour: the relief is relit from the elevation in the data picture (normal-mapped pixel
    /// lighting, in dithered steps) and the ranges cast shadows marched across the heightfield, long at dawn and dusk.
    /// Zoomed in, a detail sheet adds pixel-scale grain (tufts, tree crowns, strata, ripples, drifts, furrows).
    /// Every effect is computed per picture texel and dithered, so the map stays pixel art at any zoom.
    /// </summary>
    private const string TerrainShader = """
        shader_type canvas_item;
        uniform sampler2D data : filter_nearest, repeat_disable;
        uniform sampler2D noise : filter_linear, repeat_enable;
        uniform vec2 size;
        uniform float texels_per_unit = 1.333;
        uniform float t = 0.0;
        uniform float spring = 0.0;
        uniform float autumn = 0.0;
        uniform float winter = 0.0;
        uniform float daylight = 1.0;
        uniform float cloud_cover = 0.56;
        uniform float cloud_tops = 0.0;
        uniform float texel_px = 1.0;
        uniform vec2 wind = vec2(0.9, 0.35);
        // weather fronts: centre (picture units), radius (units) and strength; snow instead of rain in winter
        uniform vec4 storms[4];
        uniform float storm_snow = 0.0;
        // the sun: direction toward it (x east, y south, z up) and how much it counts (0 at night)
        uniform vec3 sun = vec3(-0.4847, -0.5728, 0.6610);
        uniform float sun_on = 0.0;
        // close-up grain: six 64x64 light tiles side by side (grass, woods, rock, sand, snow, fields)
        uniform sampler2D detail : filter_nearest, repeat_disable;
        uniform float has_detail = 0.0;
        // the painter's light (relief.py): the relight adds only the difference from it
        const vec3 BAKED = vec3(-0.4847, -0.5728, 0.6610);

        float elev_at(vec2 p) {
            return texture(data, (clamp(p, vec2(0.0), size - 1.0) + 0.5) / size).r;
        }

        float hash(vec2 p) {
            return fract(sin(dot(p, vec2(12.9898, 78.233))) * 43758.5453);
        }

        const int BAYER[16] = { 0, 8, 2, 10, 12, 4, 14, 6, 3, 11, 1, 9, 15, 7, 13, 5 };

        float bayer(vec2 p) {
            ivec2 i = ivec2(mod(p, 4.0));
            return (float(BAYER[i.y * 4 + i.x]) + 0.5) / 16.0;
        }

        // the map's modulate (the hour's light) arrives as the vertex colour; the fragment below writes COLOR whole
        varying vec4 modulate;

        void vertex() {
            modulate = COLOR;
        }

        float lum(vec3 c) {
            return dot(c, vec3(0.3, 0.55, 0.15));
        }

        void fragment() {
            vec2 tx = floor(UV * size);
            vec2 uv = (tx + 0.5) / size;
            // texel-exact when zoomed in; zoomed far out the mipmaps average the lanes and borders instead of sparkling
            vec3 col = texel_px >= 1.0 ? texture(TEXTURE, uv).rgb : texture(TEXTURE, UV).rgb;
            vec3 d = texture(data, uv).rgb * 255.0;
            float elev = d.r / 255.0;
            float water = d.g;
            float veg = d.b;
            // dither on picture texels while they are big enough to see; zoomed far out, blend smoothly instead
            float b = texel_px >= 1.0 ? bayer(tx) : 0.5;
            float fine = step(1.0, texel_px);
            vec2 units = tx / texels_per_unit;
            float lat = uv.y;
            float cold = (1.0 - lat) * 0.6 + elev;
            // a full mountain stands 28 units tall, as the painter lit it
            float zs = 28.0 * texels_per_unit;
            int tile = -1;

            if (water > 15.5) {
                float depth = (water - 16.0) / 239.0;
                float n1 = texture(noise, units / 70.0 + vec2(t * 0.010, t * 0.004)).r;
                float n2 = texture(noise, units / 41.0 - vec2(t * 0.007, -t * 0.006)).r;
                float swell = (n1 + n2) * 0.5;
                col *= 0.95 + 0.09 * step(0.56 + (b - 0.5) * 0.08, swell);
                float g = hash(tx + floor(t * 1.5 + hash(tx) * 7.0));
                if (texel_px > 0.7 && g > 0.9985 - 0.001 * (1.0 - depth)) {
                    col = mix(col, vec3(0.86, 0.94, 1.0), 0.55 * daylight);
                }
                if (depth < 0.14 && texel_px > 0.4) {
                    float shore = 1.0 - depth / 0.14;
                    float band = fract(depth / 0.14 * 2.5 + t * 0.35 + n1 * 1.5);
                    float foam = step(band, 0.16) * shore;
                    col = mix(col, vec3(0.86, 0.94, 0.94), foam * step(b, 0.6) * 0.6);
                }
                float floe = cold + (n1 - 0.5) * 0.12;
                if (winter > 0.0 && floe > 0.46) {
                    col = mix(col, vec3(0.80, 0.88, 0.94), step(b, winter * smoothstep(0.46, 0.56, floe)) * 0.8);
                }
            } else if (water > 2.5) {
                // rivers and lakes: a slow ripple, ice in a cold winter
                float ripple = texture(noise, units / 12.0 + vec2(t * 0.05, t * 0.03)).r;
                col *= 0.94 + 0.12 * step(0.6, ripple + (b - 0.5) * 0.1);
                if (winter > 0.0 && cold > 0.55) {
                    col = mix(col, vec3(0.82, 0.90, 0.96), step(b, winter * smoothstep(0.55, 0.8, cold)) * 0.85);
                }
            } else {
                float l = lum(col);
                if (veg >= 199.5) {
                    // farmland: green shoots, the baked summer crop, gold at harvest, bare earth in winter
                    float crop = floor((veg - 200.0) / 9.0);
                    vec3 shoots = vec3(0.47, 0.62, 0.30) * (0.7 + l);
                    vec3 gold = mix(vec3(0.80, 0.68, 0.34), vec3(0.62, 0.50, 0.28), mod(crop, 2.0)) * (0.65 + l * 0.6);
                    vec3 bare = vec3(0.48, 0.40, 0.30) * (0.7 + l * 0.5);
                    col = mix(col, shoots, spring * 0.7);
                    col = mix(col, gold, autumn * step(0.5, fract(crop * 0.37 + 0.2)) * 0.8);
                    col = mix(col, bare, winter * 0.8);
                } else {
                    float v = veg / 199.0;
                    // spring: fresher green and blossom; autumn: the broadleaf woods turn, the grass goes to straw
                    col = mix(col, col * vec3(0.98, 1.10, 0.92), spring * v * 0.6);
                    float h = hash(tx * 0.5);
                    if (spring > 0.0 && texel_px > 0.7 && v > 0.5 && h > 0.99) {
                        col = mix(col, h > 0.995 ? vec3(0.98, 0.84, 0.90) : vec3(0.97, 0.93, 0.86), spring * 0.8);
                    }
                    float broadleaf = step(0.35, hash(floor(tx / 2.0)));
                    vec3 turn = mix(vec3(0.85, 0.45, 0.16), vec3(0.88, 0.70, 0.24), hash(floor(tx / 3.0) + 7.0));
                    turn = mix(turn, vec3(0.70, 0.24, 0.14), step(0.8, hash(floor(tx / 3.0) + 3.0)));
                    col = mix(col, turn * (0.45 + l * 1.3), autumn * smoothstep(0.35, 0.7, v) * broadleaf * 0.6);
                    col = mix(col, col * vec3(1.10, 1.02, 0.82), autumn * (1.0 - v) * 0.35);
                    col = mix(col, col * vec3(0.90, 0.92, 0.94), winter * 0.4);
                }
                // snow settles from the cold north and the heights downward as winter deepens
                float cover = smoothstep(1.25 - winter * 0.75, 1.37 - winter * 0.75, cold);
                vec3 snow = vec3(0.92, 0.94, 0.99) * clamp(0.62 + l * 1.15, 0.62, 1.04);
                // the snow line breaks into clumps (noise mixed into the threshold), not a checkerboard
                float clump = texture(noise, units / 3.0).r * 0.7 + b * 0.3 - 0.1;
                float settled = mix(cover, step(clump, cover), fine);
                col = mix(col, snow, 0.9 * settled);

                // what the ground is, for the close-up grain
                float v = veg / 199.0;
                tile = 0;
                if (settled > 0.5) {
                    tile = 4;
                } else if (veg >= 199.5) {
                    tile = 5;
                } else if (v > 0.55) {
                    tile = 1;
                } else if (elev > 0.42) {
                    tile = 2;
                } else if (col.r - col.b > 0.2 && v < 0.15) {
                    tile = 3;
                }

                // the hour's sun relights the relief: the difference between its light and the painted light, in
                // dithered steps, warm on the lit side and cool on the shaded side
                if (sun_on > 0.0) {
                    float ex = (elev_at(tx + vec2(2.0, 0.0)) - elev_at(tx - vec2(2.0, 0.0))) * 0.25 * zs;
                    float ey = (elev_at(tx + vec2(0.0, 2.0)) - elev_at(tx - vec2(0.0, 2.0))) * 0.25 * zs;
                    vec3 nrm = normalize(vec3(-ex, -ey, 1.0));
                    float delta = (max(dot(nrm, sun), 0.0) - sun.z) - (max(dot(nrm, BAKED), 0.0) - BAKED.z);
                    delta = clamp(delta * 1.4 * sun_on, -0.6, 0.6);
                    float q = floor(delta * 5.0 + mix(0.5, b, fine)) / 5.0;
                    col = q > 0.0 ? mix(col, col * vec3(1.22, 1.12, 0.92), q) : mix(col, col * vec3(0.66, 0.74, 0.96), -q);
                }
            }

            // cast shadows: march from the texel toward the sun over the heightfield; anything standing above the ray
            // shades it, so ranges throw long shadows across valleys, plains and the sea at dawn and dusk
            if (sun_on > 0.0) {
                float run = length(sun.xy);
                vec2 dir = sun.xy / max(run, 1e-4);
                float rise = sun.z / max(run, 1e-4);
                // heights above the lowland floor: shores and plains cast nothing onto the sea or their beaches
                float h0 = max(elev - 0.14, 0.0) * zs;
                float dist = 1.5;
                float shade = 0.0;
                for (int i = 0; i < 22; i++) {
                    float ray = h0 + dist * rise;
                    if (ray > zs) {
                        break;
                    }
                    float above = max(elev_at(tx + dir * dist) - 0.14, 0.0) * zs - ray;
                    shade = max(shade, clamp(above / 3.0, 0.0, 1.0));
                    dist = dist * 1.22 + 0.5;
                }
                // a high sun casts short, faint shadows; a low one long, deep ones
                shade *= sun_on * (1.0 - 0.55 * sun.z);
                float cast = mix(shade, step(b, shade), fine);
                col = mix(col, col * vec3(0.58, 0.64, 0.84), cast * 0.7);
            }

            // Keep the grain at the same point on the hillside as the lens
            // changes. Screen-space tiling makes the entire field swim.
            if (tile >= 0 && has_detail > 0.5 && texel_px > 1.2) {
                float ds = smoothstep(1.2, 1.9, texel_px);
                vec2 dp = floor(UV * size * 2.0);
                vec2 duv = vec2((mod(dp.x, 64.0) + float(tile) * 64.0 + 0.5) / 384.0, (mod(dp.y, 64.0) + 0.5) / 64.0);
                float dl = (texture(detail, duv).r - 0.502) * 2.0;
                float k = tile == 1 ? 1.4 : (tile == 2 ? 1.3 : 1.0);
                col = dl > 0.0
                    ? mix(col, col * vec3(1.22, 1.18, 1.04) + vec3(0.02), min(dl * k * ds, 1.0))
                    : mix(col, col * vec3(0.52, 0.60, 0.80), min(-dl * k * ds, 1.0));
            }

            // cloud shadows drift over land and sea by day; zoomed out the clouds themselves show
            vec2 cuv = units / 420.0 + wind * t * 0.0006;
            float c = texture(noise, cuv).r * 0.65 + texture(noise, cuv * 2.3 + 0.5).r * 0.35;
            float shadow = smoothstep(cloud_cover, cloud_cover + 0.06, c);
            col *= 1.0 - 0.12 * mix(shadow, step(b, shadow), fine) * daylight;
            vec2 top_uv = cuv + vec2(-0.018, -0.026);
            float ct = texture(noise, top_uv).r * 0.82 + texture(noise, top_uv * 2.3 + 0.5).r * 0.18;
            float cloud = smoothstep(cloud_cover + 0.08, cloud_cover + 0.2, ct) * cloud_tops;
            col = mix(col, vec3(0.97, 0.97, 1.0), mix(cloud, step(b, cloud), fine) * 0.85);

            // weather fronts: a ragged dark mass that dims the land under it, with rain or snow falling through it
            float storm = 0.0;
            float flash = 0.0;
            for (int i = 0; i < 4; i++) {
                vec4 s = storms[i];
                if (s.w <= 0.0) {
                    continue;
                }
                float edge = texture(noise, units / 90.0 + float(i) * 0.31 + wind * t * 0.0015).r - 0.5;
                float f = (1.0 - smoothstep(0.35, 1.0, length(units - s.xy) / s.z + edge * 0.6)) * s.w;
                storm = max(storm, f);
                flash = max(flash, f * step(0.985, hash(vec2(floor(t * 6.0), float(i)))) * (1.0 - storm_snow));
            }
            if (storm > 0.0) {
                // rain greys the land under a heavy sky; a snowstorm whites it out
                float mass = mix(storm, step(b, storm), fine);
                vec3 sky = storm_snow > 0.5 ? vec3(0.80, 0.83, 0.90) : vec3(0.30, 0.34, 0.40);
                col = mix(col * (1.0 - 0.22 * mass), sky, mass * (storm_snow > 0.5 ? 0.42 : 0.3));
                if (texel_px > 0.6) {
                    float fall = storm_snow > 0.5
                        ? step(0.986, hash(tx + floor(vec2(-t * 3.0, -t * 9.0))))
                        : step(0.955, hash(vec2(floor(tx.x + tx.y * 0.35), floor((tx.y - t * 46.0) / 3.0))));
                    vec3 drop = storm_snow > 0.5 ? vec3(0.96, 0.97, 1.0) : vec3(0.70, 0.78, 0.88);
                    col = mix(col, drop, fall * smoothstep(0.25, 0.6, storm) * 0.75);
                }
                // zoomed out the front reads as its own heavy cloud
                float top = smoothstep(0.3, 0.7, storm) * cloud_tops;
                col = mix(col, storm_snow > 0.5 ? vec3(0.78, 0.80, 0.86) : vec3(0.40, 0.43, 0.50), mix(top, step(b, top), fine) * 0.8);
                col += vec3(0.5, 0.52, 0.6) * flash;
            }
            // Continue the ocean into the frame at world zoom without fading islands or river mouths.
            vec2 inset = min(UV, vec2(1.0) - UV);
            float ocean_fade = water > 15.5 ? smoothstep(0.0, 0.065, min(inset.x, inset.y)) : 1.0;
            COLOR = vec4(col, ocean_fade) * modulate;
        }
        """;

    private readonly int[] _regionOfId;
    internal int RegionForTexel(int id) => id > 0 && id <= _regionOfId.Length ? _regionOfId[id - 1] : -1;
    private readonly RoadCurve[] _roads;
    private Vector3? _terrainSeason;
    private (float Daylight, float CloudTops, float TexelPixels)? _terrainView;
    private float? _terrainSeconds;
    private float? _sunHour;
    private float _sunStrength;
    private readonly Vector4[] _stormUniforms = new Vector4[4];
    private bool _sentStorms;
    private bool _stormSnow;

    private readonly Image _owners;
    private readonly ImageTexture _ownersTexture;
    private readonly Color[] _lastColors;
    private readonly float[] _lastFogOpacity;
    // Paint changes can arrive during a pause, without advancing the clock.
    internal int TerritoryRevision { get; private set; }

    // These textures have no owner, exploration, season or clock state.
    // Only an immediate reload may borrow them, never a second live map.
    private sealed record Paint(string Name, ImageTexture Picture, ImageTexture Ids,
        ImageTexture? Data, ImageTexture? Detail, ImageTexture Noise);
    private readonly Paint _paint;

    private bool CanTransfer(string name, Sidecar side) =>
        _paint.Name == name && Size == new Vector2I(side.Width, side.Height)
        && Scale == (float)side.Scale && PixelsPerUnit == (float)side.PixelsPerUnit
        && OriginUnits == new Vector2((float)side.OriginX, (float)side.OriginY)
        && GodotObject.IsInstanceValid(Picture) && GodotObject.IsInstanceValid(Ids)
        && _paint.Data is { } data && GodotObject.IsInstanceValid(data)
        && (_paint.Detail == null || GodotObject.IsInstanceValid(_paint.Detail))
        && GodotObject.IsInstanceValid(_paint.Noise);

    private CampaignMapArt(Sidecar side, Paint paint, MistField mist, int[] regionOfId, bool[] seaOfId)
    {
        _paint = paint;
        var (_, picture, ids, data, detail, noise) = paint;
        if (data is not null)
        {
            var terrain = new ShaderMaterial { Shader = TerrainProgram.Value };
            terrain.SetShaderParameter("data", data);
            if (detail is not null)
            {
                terrain.SetShaderParameter("detail", detail);
                terrain.SetShaderParameter("has_detail", 1f);
            }

            terrain.SetShaderParameter("noise", noise);
            terrain.SetShaderParameter("size", new Vector2(side.Width, side.Height));
            terrain.SetShaderParameter("texels_per_unit", (float)side.PixelsPerUnit);
            Terrain = terrain;
        }

        Picture = picture;
        Ids = ids;
        _roads = side.Roads ?? Array.Empty<RoadCurve>();
        _regionOfId = regionOfId;
        Scale = (float)side.Scale;
        PixelsPerUnit = (float)side.PixelsPerUnit;
        OriginUnits = new Vector2((float)side.OriginX, (float)side.OriginY);
        Size = new Vector2I(side.Width, side.Height);
        int width = Math.Max(256, regionOfId.Length + 1);
        _lastColors = new Color[width];
        _lastFogOpacity = new float[regionOfId.Length];
        _mist = mist;
        Array.Fill(_lastFogOpacity, -1f);
        _owners = Image.CreateEmpty(width, 3, false, Image.Format.Rgba8);
        _owners.Fill(Colors.Transparent);
        for (int i = 0; i < seaOfId.Length; i++)
        {
            if (seaOfId[i])
            {
                _owners.SetPixel(i + 1, 1, Colors.White);
            }
        }

        _ownersTexture = ImageTexture.CreateFromImage(_owners);
        var material = new ShaderMaterial { Shader = BorderProgram.Value };
        material.SetShaderParameter("owners", _ownersTexture);
        material.SetShaderParameter("haze_noise", noise);
        if (data is not null)
        {
            material.SetShaderParameter("has_fog_terrain", true);
            material.SetShaderParameter("fog_terrain", data);
        }
        material.SetShaderParameter("texel", new Vector2(1f / side.Width, 1f / side.Height));
        Overlay = material;
    }

    /// <summary>The terrain picture.</summary>
    public ImageTexture Picture { get; }

    /// <summary>One texel per picture texel: 0 where no region is, otherwise the region's place in the sidecar order plus one, split over red (low byte) and green (high byte).</summary>
    public ImageTexture Ids { get; }

    /// <summary>Draws <see cref="Ids"/> as owner colours with a dark line between different owners.</summary>
    public ShaderMaterial Overlay { get; }

    /// <summary>The living-terrain material for <see cref="Picture"/>, or null when the picture has no data picture.</summary>
    public ShaderMaterial? Terrain { get; }

    /// <summary>Feeds the terrain shader this frame's clock, season weights (summer is the painted picture), daylight and how much of the clouds' tops to show.</summary>
    public void SetTerrainState(float seconds, float spring, float autumn, float winter, float daylight, float cloudTops, float texelPixels)
    {
        if (Terrain is null)
        {
            return;
        }

        if (_terrainSeconds != seconds)
        {
            _terrainSeconds = seconds;
            Terrain.SetShaderParameter("t", seconds);
        }

        var season = new Vector3(spring, autumn, winter);
        if (_terrainSeason != season)
        {
            _terrainSeason = season;
            Terrain.SetShaderParameter("spring", spring);
            Terrain.SetShaderParameter("autumn", autumn);
            Terrain.SetShaderParameter("winter", winter);
        }

        var view = (daylight, cloudTops, texelPixels);
        if (_terrainView != view)
        {
            _terrainView = view;
            Terrain.SetShaderParameter("daylight", daylight);
            Terrain.SetShaderParameter("cloud_tops", cloudTops);
            Terrain.SetShaderParameter("texel_px", texelPixels);
        }
    }

    /// <summary>
    /// Places the sun for an hour of the day: it rises in the east, stands at midday where the painter's light is (the
    /// north-west, high), and sets in the west. It always shines from the top half of the map, as relief maps are lit,
    /// so hills never read as hollows. <paramref name="strength"/> fades the relight and the cast shadows out at night.
    /// </summary>
    public void SetSun(float hour, float strength)
    {
        if (Terrain is null)
        {
            return;
        }

        // The relight and the 22-step shadow march are the map's dearest work per pixel; light graphics skip them.
        float visible = GameOptions.LowGraphics ? 0f : strength;
        if (_sunStrength != visible)
        {
            _sunStrength = visible;
            Terrain.SetShaderParameter("sun_on", visible);
        }

        if (visible > 0f && _sunHour != hour)
        {
            _sunHour = hour;
            Terrain.SetShaderParameter("sun", SunAt(hour));
        }
    }

    /// <summary>The direction toward the sun at an hour (x east, y south, z up), unit length.</summary>
    public static Vector3 SunAt(float hour)
    {
        float s = Math.Clamp((hour - 12.5f) / 7.5f, -1f, 1f);
        var noon = new Vector2(-0.55f, -0.65f);
        Vector2 dir = s < 0f ? noon.Lerp(new Vector2(1f, -0.25f), -s) : noon.Lerp(new Vector2(-1f, -0.1f), s);
        dir = dir.Normalized();
        // midday altitude matches the painted light (about 41 degrees); dawn and dusk sink to about 8 degrees
        float altitude = Mathf.Lerp(0.722f, 0.14f, MathF.Pow(Math.Abs(s), 1.4f));
        return new Vector3(dir.X * MathF.Cos(altitude), dir.Y * MathF.Cos(altitude), MathF.Sin(altitude));
    }

    /// <summary>Hands the terrain shader the weather fronts now crossing the map and whether they carry snow.</summary>
    public void SetStorms(ReadOnlySpan<Vector4> storms, bool snow)
    {
        if (Terrain is null)
        {
            return;
        }

        Span<Vector4> packed = stackalloc Vector4[4];
        int count = Math.Min(packed.Length, storms.Length);
        storms[..count].CopyTo(packed);
        packed[count..].Clear();
        if (!_sentStorms || !packed.SequenceEqual(_stormUniforms))
        {
            packed.CopyTo(_stormUniforms);
            Terrain.SetShaderParameter("storms", _stormUniforms);
            _sentStorms = true;
        }

        if (_stormSnow != snow)
        {
            _stormSnow = snow;
            Terrain.SetShaderParameter("storm_snow", snow ? 1f : 0f);
        }
    }

    /// <summary>A tileable cloudy noise the terrain shader samples for swell, ripples and clouds.</summary>
    private static ImageTexture CloudNoise()
    {
        var noise = new FastNoiseLite
        {
            NoiseType = FastNoiseLite.NoiseTypeEnum.Simplex,
            Seed = 7,
            Frequency = 0.012f,
            FractalType = FastNoiseLite.FractalTypeEnum.Fbm,
            FractalOctaves = 4,
        };
        Image image = noise.GetSeamlessImage(256, 256);
        return ImageTexture.CreateFromImage(image);
    }

    /// <summary>Fitted picture pixels per map unit at zoom 1, which the scene must use for region points.</summary>
    public float Scale { get; }

    /// <summary>Texels of the picture per map unit.</summary>
    public float PixelsPerUnit { get; }

    /// <summary>Map-unit position of the picture's top-left texel.</summary>
    public Vector2 OriginUnits { get; }

    public Vector2I Size { get; }

    /// <summary>The original PNG pixels used to upload the map textures. Dispose after sampling the atlas grid.</summary>
    internal sealed class SourceImages : IDisposable
    {
        internal SourceImages(Image heights, Image ids) => (Heights, Ids) = (heights, ids);

        public Image Heights { get; }
        public Image Ids { get; }

        public void Dispose()
        {
            Heights.Dispose();
            Ids.Dispose();
        }
    }

    /// <summary>The picture whose regions are exactly the world's, or null when none was painted for them.</summary>
    public static CampaignMapArt? Find(CampaignWorld world)
    {
        var art = Find(world, out var pixels);
        pixels?.Dispose();
        return art;
    }

    internal static CampaignMapArt? Find(CampaignWorld world, out SourceImages? pixels, CampaignMapArt? previous = null,
        PreparedMap? prepared = null)
    {
        ArgumentNullException.ThrowIfNull(world);
        pixels = null;
        using DirAccess? dir = DirAccess.Open(Root);
        if (dir is null)
        {
            return null;
        }

        var wanted = new Dictionary<ContentId, int>();
        for (int r = 0; r < world.RegionCount; r++)
        {
            wanted[world.RegionData(r).Id] = r;
        }

        foreach (string file in dir.GetFiles())
        {
            if (!file.EndsWith(".json", StringComparison.Ordinal))
            {
                continue;
            }

            Sidecar? side = ReadSidecar(Root + file);
            if (side is null || side.Regions is null || side.Regions.Length != wanted.Count)
            {
                continue;
            }

            var regionOfId = new int[side.Regions.Length];
            bool match = true;
            for (int i = 0; i < side.Regions.Length && match; i++)
            {
                match = wanted.TryGetValue(ContentId.Parse(side.Regions[i]), out regionOfId[i]);
            }

            if (!match)
            {
                continue;
            }

            string name = file[..^".json".Length];
            if (previous != null && previous.CanTransfer(name, side))
            {
                // Use this world's own region order, sea flags and road graph.
                return new CampaignMapArt(side, previous._paint, new MistField(previous._mist),
                    regionOfId, regionOfId.Select(world.IsSea).ToArray());
            }
            ImageTexture? picture = LoadPng(Root + name + ".png", mipmaps: true, prepared: prepared);
            if (picture is null)
            {
                continue;
            }

            Image? idImage = null, heights = null;
            ImageTexture? ids = null, data = null, detail = null;
            CampaignMapArt? art = null;
            try
            {
                idImage = new Image();
                ids = LoadPng(Root + name + "_ids.png", idImage, prepared: prepared);
                if (ids is null)
                {
                    continue;
                }

                heights = new Image();
                data = LoadPng(Root + name + "_data.png", heights, prepared: prepared);
                detail = LoadPng(Root + "detail.png");
                bool[] seaOfId = regionOfId.Select(world.IsSea).ToArray();
                var paint = new Paint(name, picture, ids, data, detail, CloudNoise());
                art = new CampaignMapArt(side, paint, new MistField(idImage), regionOfId, seaOfId);
                if (data is not null)
                {
                    pixels = new SourceImages(heights, idImage);
                }
                return art;
            }
            finally
            {
                if (pixels is null)
                {
                    heights?.Dispose();
                    idImage?.Dispose();
                }
                if (art is null)
                {
                    picture.Dispose();
                    ids?.Dispose();
                    data?.Dispose();
                    detail?.Dispose();
                }
            }
        }

        return null;
    }

    /// <summary>Recolours the owner table; <paramref name="colourOf"/> maps a world region index to its owner's colour.</summary>
    public void SetOwners(Func<int, Color?> colourOf)
    {
        ArgumentNullException.ThrowIfNull(colourOf);
        bool changed = false;
        for (int i = 0; i < _regionOfId.Length; i++)
        {
            Color colour = colourOf(_regionOfId[i]) ?? Colors.Transparent;
            if (colour == _lastColors[i + 1])
            {
                continue;
            }

            _lastColors[i + 1] = colour;
            _owners.SetPixel(i + 1, 0, colour);
            changed = true;
        }

        if (changed)
        {
            _ownersTexture.Update(_owners);
            TerritoryRevision++;
        }
    }

    /// <summary>
    /// Sets the traveller's fog: <paramref name="fogOf"/> maps a world region index to 0 (clear) .. 1 (unknown). Outside
    /// the hero's road every region stays clear.
    /// </summary>
    public void SetFog(Func<int, float> fogOf)
    {
        ArgumentNullException.ThrowIfNull(fogOf);
        bool changed = false;
        for (int i = 0; i < _regionOfId.Length; i++)
        {
            float opacity = Math.Clamp(fogOf(_regionOfId[i]), 0f, 1f);
            if (_lastFogOpacity[i] == opacity)
            {
                continue;
            }

            // Check the stored byte only when the requested opacity changes.
            _lastFogOpacity[i] = opacity;
            var fog = new Color(opacity, 0, 0, 1);
            if (_owners.GetPixel(i + 1, 2).R8 == fog.R8)
            {
                continue;
            }

            _owners.SetPixel(i + 1, 2, fog);
            changed = true;
        }

        if (changed)
        {
            _ownersTexture.Update(_owners);
            _mist.Refresh(_lastFogOpacity, Overlay);
            TerritoryRevision++;
        }
    }

    private static Sidecar? ReadSidecar(string path)
    {
        string json = Godot.FileAccess.GetFileAsString(path);
        if (string.IsNullOrEmpty(json))
        {
            return null;
        }

        try
        {
            return JsonSerializer.Deserialize(json, CampaignMapArtJson.Default.Sidecar);
        }
        catch (JsonException error)
        {
            GD.PushError($"Bad map sidecar {path}: {error.Message}");
            return null;
        }
    }

    private static ImageTexture? LoadPng(string path, bool mipmaps = false, PreparedMap? prepared = null)
    {
        using var image = new Image();
        return LoadPng(path, image, mipmaps, prepared);
    }

    private static ImageTexture? LoadPng(string path, Image image, bool mipmaps = false, PreparedMap? prepared = null)
    {
        byte[] bytes = Godot.FileAccess.GetFileAsBytes(path);
        if (bytes.Length == 0)
        {
            return null;
        }

        if (prepared?.CopyTo(path, bytes, image) == true)
            return ImageTexture.CreateFromImage(image);

        // FileAccess reads the kept PNG in both the editor and the exported pack.
        Error error = image.LoadPngFromBuffer(bytes);
        if (error != Error.Ok)
        {
            GD.PushError($"Could not decode map picture {path}: {error}");
            return null;
        }

        if (mipmaps)
        {
            image.GenerateMipmaps();
        }

        return ImageTexture.CreateFromImage(image);
    }

    /// <summary>
    /// The control point of each painted road's curve in fitted coordinates, keyed by the two world region indices
    /// (lower first); <paramref name="fit"/> turns map units into fitted coordinates.
    /// </summary>
    public IReadOnlyDictionary<(int, int), Vector2> RoadBends(CampaignWorld world, Func<Vector2, Vector2> fit)
    {
        ArgumentNullException.ThrowIfNull(world);
        ArgumentNullException.ThrowIfNull(fit);
        var bends = new Dictionary<(int, int), Vector2>();
        foreach (RoadCurve road in _roads)
        {
            if (world.TryGetRegionIndex(ContentId.Parse(road.A), out int a) && world.TryGetRegionIndex(ContentId.Parse(road.B), out int b) && road.Bend is { Length: 2 })
            {
                bends[(Math.Min(a, b), Math.Max(a, b))] = fit(new Vector2((float)road.Bend[0], (float)road.Bend[1]));
            }
        }

        return bends;
    }

    private sealed record RoadCurve(string A, string B, double[] Bend);

    [JsonSourceGenerationOptions(PropertyNameCaseInsensitive = true, GenerationMode = JsonSourceGenerationMode.Metadata)]
    [JsonSerializable(typeof(Sidecar))]
    private sealed partial class CampaignMapArtJson : JsonSerializerContext { }

    private sealed record Sidecar(int Version, string Scenario, double OriginX, double OriginY, double PixelsPerUnit, double Scale, int Width, int Height, string[] Regions, RoadCurve[]? Roads);
}
