using Godot;
using Hanul.Sim.Content;

namespace Hanul.Client.Campaign;

internal sealed partial class TownSpatialView
{
    private const string BankDyes = """
        shader_type spatial;
        render_mode cull_disabled, diffuse_lambert_wrap, specular_disabled;
        uniform float wind_motion;
        uniform float leaf_snow;
        uniform float moon;
        varying float hue;
        uniform int season;
        varying vec3 body;
        varying float sun;
        """ + "\n" + StreetSightShader + "\n" + """
        void vertex() {
            bool snow_cap = UV.x > .37 && UV.x < .43;
            bool blossom = UV.x > .45 && UV.x < .65;
            if ((snow_cap && season != 3) || (blossom && season == 3)) VERTEX = vec3(0.);
            body = VERTEX;
            vec3 n = normalize(mat3(MODEL_MATRIX) * NORMAL);
            sun = max(0., dot(n, vec3(.51, .78, -.36)));
            vec2 root = MODEL_MATRIX[3].xz;
            hue = fract(52.982 * fract(dot(floor(root), vec2(.06711, .00584))));
            float wind = sin(TIME * .94 - dot(root, vec2(.021, .026)));
            VERTEX.x += wind * max(0., VERTEX.y) * .057 * wind_motion;
        }
        void fragment() {
            // The contact patch in the little theatrical pine is flat. The field has its own relief and shadows.
            if (UV.x < .05) discard;
            vec3 dye = pow(max(vec3(0.), COLOR.rgb), vec3(.454545));
            vec3 glow = dye * .075;
            if (UV.x > .37 && UV.x < .43) {
                dye *= vec3(.76, .77, .82);
                glow = dye * .13;
            } else if (UV.x > .24) {
                vec2 tile = floor((body.xy + body.z * vec2(.43, -.32)) * 1.67);
                float freckles = fract(52.982 * fract(dot(tile, vec2(.06711,.00584))));
                float tone = clamp(.36 * dye.r + .32 * sun + .33 * freckles, 0., 1.);
                if (UV.x > .65) {
                    // Low wildflowers leave dry seed heads as the grass turns.
                    if (hue < .47) dye = mix(vec3(.20,.34,.21), vec3(.69,.72,.28), tone);
                    else if (hue < .65) dye *= vec3(.90,.95,.49);
                    else if (hue < .83) dye = vec3(.75,.81,.95);
                    if (season == 2) dye = vec3(.79, .54, .19);
                    glow = dye * .16;
                } else if (UV.x > .45) {
                    if (season == 0) {
                        dye = mix(vec3(.38,.108,.221), vec3(.96,.59,.57), smoothstep(.22,.88,tone));
                        dye.gb *= .86 + .23 * hue;
                        dye += vec3(.05,.08,.06) * step(.79, freckles);
                        glow = dye * vec3(.23,.14,.11);
                        dye *= .82;
                    } else {
                        dye = mix(vec3(.10, .29, .25), vec3(.61, .78, .32), tone);
                        glow = dye * .115;
                    }
                } else {
                    dye *= (.74 + .14 * hue + .20 * step(.76, freckles));
                    dye *= mix(vec3(.78,1.,1.04), vec3(1.16,1.,.78), hue);
                    glow = dye * .15;
                }
                if (season == 2 && UV.x < .65) {
                    dye = mix(dye, vec3(1.,.38 + tone * .35,.08), .31 + .50 * tone);
                    glow = dye * .14;
                }
                float frost = max(leaf_snow, season == 3 ? .84 : 0.);
                dye = mix(dye, vec3(.65,.73,.85), frost * (.31 + .69 * sun));
                glow *= 1. - frost * .6;
            }
            // Keep the ground's moonlit blue in the shadow of the crown.
            dye *= mix(vec3(1.), vec3(.68,.66,.82), moon);
            glow *= 1. - .71 * moon;
            if (UV.x > .45 && UV.x < .65 && season == 0) {
                // Sparse points of pink catch the last light under the blue canopy.
                glow += vec3(.32,.071,.063) * (.35 + .7 * dye.r) * moon;
            }
            ALBEDO = OUTPUT_IS_SRGB ? dye : pow(dye, vec3(2.2));
            EMISSION = OUTPUT_IS_SRGB ? glow : pow(glow, vec3(2.2));
            ROUGHNESS = .96;
        """ + "\n" + StreetTreeCut + "\n}";
    private Shader? _bankProgram;
    private ShaderMaterial? _bankDyes;
    private string? _bankSeason;

    private void BankSeason(string? season)
    {
        if (_bankDyes == null || _bankSeason == season)
        {
            return;
        }
        _bankSeason = season;
        int tint = season?.EndsWith("winter", StringComparison.Ordinal) == true ? 3
            : season?.EndsWith("autumn", StringComparison.Ordinal) == true ? 2
            : season?.EndsWith("spring", StringComparison.Ordinal) == true ? 0 : 1;
        _bankDyes.SetShaderParameter("season", tint);
    }

    // Reuse the camera cutout for a traveller, a guest and a cart. Each place has its own
    // season and line of sight, so never change a material on the cached Blender mesh.
    private void PlantBank(Mesh mesh, List<Transform3D> placements, bool casts)
    {
        if (placements.Count == 0)
        {
            return;
        }
        if (_bankDyes == null || !_windCanopy.Contains(_bankDyes))
        {
            _bankDyes = TreeMaterial(ref _bankProgram, BankDyes);
            _bankDyes.SetShaderParameter("moon", _nightStrength);
            TrackFoliageWind(_bankDyes);
            _seasonCanopy.Add(_bankDyes);
            _bankSeason = null;
        }
        var instance = (ArrayMesh)mesh.Duplicate();
        instance.SurfaceSetMaterial(0, _bankDyes);
        // Even a dozen of these crowns may span the whole map. Reuse the street's swept
        // frustum test so a tree over the edge can still cast its shadow into the square.
        if (_fieldRelief is { MountainPass: false } || (_townGround != null && _builtStreet == null))
        {
            AddStreetBatch(instance, placements, casts, wind: 3f);
        }
        else
        {
            AddFieldSections(instance, placements, castShadows: casts, boundsPadding: 3f, splitDepth: true);
        }
    }

    // Use only lots already assigned to a tree. Water keeps its willows.
    private void PlantCourtyards(List<(Vector2 Feet, float Height, uint Seed)> trees, bool plantAll)
    {
        if (trees.Count == 0 || PropMeshes.Journey("bank-plum") is not { } mesh) return;
        var orchard = new List<Transform3D>();
        var clumps = new List<Transform3D>();
        for (int i = trees.Count - 1; i >= 0; i--)
        {
            var (at, height, seed) = trees[i];
            if (!plantAll && seed % 3 != 0) continue;
            float yaw = seed % 93 * .073f;
            var pose = new Basis(Vector3.Up, yaw).ScaledLocal(Vector3.One * (height / 12f));
            orchard.Add(new Transform3D(pose, Spatial(at)));
            clumps.Add(new Transform3D(new Basis(Vector3.Up, -yaw).ScaledLocal(Vector3.One * .64f), Spatial(at)));
            trees.RemoveAt(i);
        }
        PlantBank(mesh, orchard, casts: true);
        if (clumps.Count > 0 && PropMeshes.Journey("sword-grass") is { } grass)
            PlantBank(grass, clumps, casts: false);
    }

    internal void PlantRoadBanks(IReadOnlyList<Vector2[]> ways, ulong seed, Func<Vector2, bool> clear, Func<Vector2, bool> canopyClear)
    {
        if (ways.Count == 0 || _fieldBiome is not (Terrain.Hills or Terrain.Plain or Terrain.River or Terrain.Forest or Terrain.Coast)
            || PropMeshes.Journey("sword-grass") is not { } grass)
        {
            return;
        }

        var tufts = new List<Transform3D>();
        var pines = new List<Transform3D>();
        var plums = new List<Transform3D>();
        var roots = new List<Vector2>();
        bool light = GameOptions.LowGraphics;
        // Allocate by arc length so a map with many exits still has gaps and a bounded draw cost.
        float total = 0;
        foreach (Vector2[] way in ways)
        {
            for (int i = 1; i < way.Length; i++)
            {
                total += way[i - 1].DistanceTo(way[i]);
            }
        }
        float stride = Mathf.Max(25f, total / 110f);
        int limit = light ? 28 : 48;
        // Low fans follow the wheel ruts in short sweeps, independently of the larger trees.
        // Keep a gap at bends or where a gate, ford or camp has claimed the soil.
        float interval = Mathf.Max(24f, total / (light ? 54f : 98f));
        foreach (Vector2[] way in ways)
        {
            float start = stride * .53f;
            float edge = interval * .38f;
            for (int i = 1; i < way.Length; i++)
            {
                Vector2 delta = way[i] - way[i - 1];
                float span = delta.Length();
                if (span < .01f)
                {
                    continue;
                }
                Vector2 axis = delta / span;
                for (; edge < span; edge += interval)
                {
                    Vector2 at = way[i - 1] + axis * edge;
                    uint key = TownGround.Hash((int)at.X, (int)at.Y, seed ^ 319UL);
                    if ((key & 3) == 0) continue;
                    Vector2 normal = axis.Orthogonal() * ((key & 8) == 0 ? -1 : 1);
                    int count = light ? 1 : 1 + (int)(key % 3);
                    for (int j = 0; j < count; j++)
                    {
                        uint k = TownGround.Hash(j, 23, key);
                        Vector2 root = at + normal * (15f + (k % 19)) + axis * (j * 6.5f);
                        Tuft(root, axis.Angle() + .085f * ((k >> 7) % 23 - 11f), .46f + ((k >> 15) % 11) * .042f);
                    }
                }
                edge -= span;
                for (; start < span; start += stride)
                {
                    Vector2 at = way[i - 1] + axis * start;
                    uint key = TownGround.Hash((int)at.X, (int)at.Y, seed);
                    Vector2 across = axis.Orthogonal() * ((key & 1) == 0 ? -1 : 1);
                    Vector2 bank = at + across * (22f + key % 59);
                    if (key % 4 != 0)
                    {
                        int count = light ? 1 : 1 + (int)(key >> 9) % 3;
                        for (int j = 0; j < count; j++)
                        {
                            uint k = TownGround.Hash(j, 37, key);
                            Vector2 root = bank + Vector2.Right.Rotated(k % 82 * .077f) * ((k >> 7) % 26);
                            Tuft(root, k % 71 * .089f, .58f + (k >> 11) % 13 * .063f);
                        }
                    }

                    if (key % 5 == 1 || roots.Count >= limit)
                    {
                        continue;
                    }
                    // A break in the grove is more interesting than an avenue.
                    // Check each stem against bends, clearings, harvests and the neighbouring road.
                    Vector2 grove = at + across * (51f + (key >> 11) % 99);
                    int stems = light ? 1 : 1 + (int)(key >> 6) % 3;
                    for (int j = 0; j < stems && roots.Count < limit; j++)
                    {
                        uint k = TownGround.Hash(j, 11, key);
                        Vector2 foot = j == 0 ? grove : grove + Vector2.Right.Rotated(k % 89 * .071f) * (28 + k % 34);
                        if (!canopyClear(foot) || roots.Exists(tree => tree.DistanceSquaredTo(foot) < 26f * 26f))
                        {
                            continue;
                        }
                        roots.Add(foot);
                        float height = 23f + (k >> 14) % 26;
                        float angle = k % 89 * .071f;
                        if ((key >> 7) % 5 < 2 && _fieldBiome != Terrain.Coast)
                        {
                            plums.Add(FieldTransform(foot, -.32f, Vector3.One * (height / 13f), angle));
                        }
                        else
                        {
                            pines.Add(FieldTransform(foot, -.32f, Vector3.One * (height / 6f), angle));
                        }
                        Tuft(foot + axis * 8, angle, 1.16f);
                    }
                }
                start -= span;
            }
        }
        PlantBank(grass, tufts, casts: false);
        if (pines.Count != 0 && PropMeshes.Journey("pass-pine") is { } needle)
        {
            PlantBank(needle, pines, casts: true);
        }
        if (plums.Count != 0 && (PropMeshes.Journey("road-plum") ?? PropMeshes.Journey("bank-plum")) is { } blossom)
        {
            PlantBank(blossom, plums, casts: true);
        }

        void Tuft(Vector2 root, float angle, float scale)
        {
            if (clear(root))
            {
                tufts.Add(FieldTransform(root, -.12f, Vector3.One * scale, angle));
            }
        }
    }
}
