using Godot;
using Hanul.Client.Ui;

namespace Hanul.Client.Campaign;

internal sealed partial class TownSpatialView
{
    // Depth-tested additive cards avoid a shadow map, light or per-frame transform per lamp.
    private const string NightMarketShader = """
        shader_type spatial;
        render_mode skip_vertex_transform, unshaded, blend_add, cull_disabled, depth_draw_never, fog_disabled;
        uniform bool fireflies;
        uniform float motion;
        uniform vec2 hero;
        varying vec3 tint;
        varying float gain;
        varying float spill;
        #ifdef STREET_VIEW
        varying vec3 lamp_centre;
        #endif
        """ + "\n" + StreetSightShader + "\n" + """

        void vertex() {
            vec3 world = MODEL_MATRIX[3].xyz;
            #ifdef STREET_VIEW
            lamp_centre = MODELVIEW_MATRIX[3].xyz;
            #endif
            float t = TIME * motion;
            spill = 0.0;
            if (fireflies) {
                // The batch follows the hero, but each insect stays in its own patch of air.
                vec2 offset = mod(world.xz - 2.0 * hero + 192.0, 384.0) - 192.0;
                vec2 patch_at = offset + hero;
                float seed = dot(patch_at, vec2(0.372, 0.179));
                float phase = seed + t * (0.8 + 0.24 * sin(seed));
                offset += vec2(sin(phase), cos(phase * 0.72)) * 6.0;
                float reach = length(offset);
                float scatter = 1.0 - smoothstep(5.0, 38.0, reach);
                world.xz = hero + offset + offset / max(reach, 0.1) * scatter * 17.0;
                world.y += 3.0 * sin(phase * 1.3) + scatter * 13.0;
                vec3 centre = (VIEW_MATRIX * vec4(world, 1.0)).xyz;
                VERTEX = centre + vec3(VERTEX.xy, 0.0);
                tint = mix(vec3(0.26, 0.98, 1.0), vec3(1.0, 0.77, 0.23), step(0.6, sin(seed)));
                gain = (0.18 + 0.82 * smoothstep(-0.7, 0.9, sin(phase * 2.1)))
                    * (1.0 - smoothstep(125.0, 188.0, reach));
            } else {
                if (world.y < 0.1) {
                    // The matching pool lies on the paving, foreshortened by the camera.
                    spill = 1.0;
                    VERTEX = (MODELVIEW_MATRIX * vec4(VERTEX.x * 1.65, 0.0, VERTEX.y * 1.65, 1.0)).xyz;
                } else {
                    // Offset towards the lens just far enough to clear the paper shell.
                    VERTEX = MODELVIEW_MATRIX[3].xyz + vec3(VERTEX.xy, 2.7);
                }
                tint = vec3(1.0, 0.44, 0.095);
                gain = 0.78 + 0.08 * sin(t * 3.8 + world.x * 0.91 + world.z);
            }
        }

        void fragment() {
            #ifdef STREET_VIEW
            // Clip both the light source and any spill across a revealed
            // walker. Test at the paper's depth, before the card's 2.7 bias.
            vec3 point = VERTEX * (lamp_centre.z / min(-0.1, VERTEX.z));
            if (street_cut(lamp_centre, VIEW_MATRIX, FRAGCOORD.xy, vec2(1.0, 1.14))
                    || street_cut(point, VIEW_MATRIX, FRAGCOORD.xy, vec2(1.0, 1.14))) discard;
            #endif
            vec2 p = UV * 2.0 - 1.0;
            float halo = max(0.0, 1.0 - length(p));
            float core = 1.0 - smoothstep(0.055, 0.16, length(p));
            ALBEDO = tint + vec3(0.42) * core * (1.0 - spill);
            float bloom = halo * halo * halo * (fireflies ? 0.51 : 0.81) + core * 0.6;
            ALPHA = gain * mix(bloom, 0.4 * halo * halo, spill);
        }
        """;

    // A depth-tested gold compass on the paving helps track the hero among similarly dressed NPCs.
    private const string WayfinderShader = """
        shader_type spatial;
        render_mode unshaded, blend_mix, depth_draw_never, cull_disabled, fog_disabled;
        uniform float night;
        uniform vec2 bearing;
        uniform bool barred = false;
        varying vec2 paving;
        void vertex() {
            paving = VERTEX.xz;
        }
        void fragment() {
            float radius = length(paving);
            float edge = clamp(fwidth(radius), 0.42, 1.8);
            float stroke = abs(radius - 6.3);
            // Extends the ring only in the direction of the next walkable segment.
            float ahead = dot(paving, bearing);
            float across = abs(dot(paving, vec2(bearing.y, -bearing.x)));
            float tip = max(7.9 - ahead, ahead + 1.7 * across - 12.2);
            vec3 light = vec3(1.0, 0.53, 0.12);
            vec3 face = vec3(1.0, 0.76, 0.32);
            if (barred) {
                // Replace the arrowhead with a crossbar clear of the walker's feet.
                tip = max(abs(ahead - 10.0) - 0.9, across - 4.4);
                stroke -= 0.42;
                light = vec3(1.0, 0.07, 0.04);
                face = tip < stroke ? vec3(1.0, 0.94, 0.8) : vec3(1.0, 0.13, 0.08);
            }
            float ink = min(stroke - 0.15, tip);
            float gold = 1.0 - smoothstep(0.0, edge, ink);
            float rim = 1.0 - smoothstep(0.65, 0.65 + edge, ink);
            float glow = night * (1.0 - smoothstep(0.0, 15.0, radius));
            vec3 backing = mix(light, vec3(0.10, 0.06, 0.025), rim);
            ALBEDO = mix(backing, face, gold);
            ALPHA = max(0.21 * glow, 0.38 * rim + 0.50 * gold);
        }
        """;

    private static readonly Lazy<Shader> SharedWayfinder = new(() => new Shader { Code = WayfinderShader });
    private MeshInstance3D? _wayfinder;
    private PlaneMesh? _wayfinderShape;
    private ShaderMaterial? _wayfinderPaint;
    private Vector2 _wayfinderBearing;
    private float _wayfinderNight;
    private bool _wayfinderBarred;

    private MeshInstance3D CreateWayfinder()
    {
        // A rebuilt street owns a new node. Keep this view's paint and its
        // cached bearing and light together for the next walk.
        if (_wayfinderShape is null)
        {
            _wayfinderPaint = new ShaderMaterial { Shader = SharedWayfinder.Value };
            _wayfinderShape = new PlaneMesh
            {
                Size = Vector2.One * 30f,
                Material = _wayfinderPaint,
            };
        }
        var ring = new MeshInstance3D
        {
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
            Mesh = _wayfinderShape,
        };
        _fortifications.AddChild(ring);
        return ring;
    }

    internal void UpdateWayfinder(Vector2 hero, Vector2 walk, float moon, bool building, bool field = false, bool barred = false)
    {
        if (building)
        {
            _wayfinder?.Hide();
            return;
        }
        _wayfinder ??= CreateWayfinder();
        _wayfinder.Show();
        if (_wayfinderBarred != barred)
        {
            _wayfinderPaint!.SetShaderParameter("barred", barred);
            _wayfinderBarred = barred;
        }
        // Sit just above the crown of the road. On a slope the back half
        // must follow the same rise as the traveller, including a bridge.
        Basis basis = field ? SlopeFrame(hero, 5f)
            : RoomView ? Basis.Identity.Scaled(Vector3.One * .80f) : Basis.Identity;
        _wayfinder.Transform = new Transform3D(basis, GroundActorSpatial(hero, field ? 1.05f : .21f));
        Vector3 step = Spatial(walk);
        Vector2 bearing = new Vector2(step.X, step.Z).Normalized();
        if (!_wayfinderBearing.IsEqualApprox(bearing))
        {
            _wayfinderPaint!.SetShaderParameter("bearing", bearing);
            _wayfinderBearing = bearing;
        }
        if (_wayfinderNight != moon)
        {
            _wayfinderPaint!.SetShaderParameter("night", moon);
            _wayfinderNight = moon;
        }
    }

    private static readonly Lazy<Shader> SharedNightMarket = new(() => new Shader { Code = NightMarketShader });
    private static readonly Lazy<Shader> SharedPorchHalo = new(() => new Shader { Code = "#define STREET_VIEW\n" + NightMarketShader });
    private bool? _lampStill;
    private ShaderMaterial? _lampHalo;
    private ShaderMaterial? _porchHalo;
    private ShaderMaterial? _fireflyLight;
    private MultiMeshInstance3D? _streetHalos;
    private MultiMeshInstance3D? _porchHalos;
    private MultiMeshInstance3D? _garlandHalos;
    private MultiMeshInstance3D? _fireflies;

    private MultiMeshInstance3D? PorchHalos(List<Transform3D> lights)
    {
        // A change of quality can show the same street again without rebuilding it.
        _porchHalo ??= new ShaderMaterial { Shader = SharedPorchHalo.Value };
        _streetSurfaces.Add(_porchHalo);
        return LampHalos(lights, _fortifications, _porchHalo);
    }

    private MultiMeshInstance3D? LampHalos(IEnumerable<Transform3D> lights, Node3D holder, ShaderMaterial? material = null)
    {
        var centres = new List<Transform3D>();
        foreach (Transform3D light in lights)
        {
            Vector3 at = light.Origin;
            centres.Add(new Transform3D(Basis.Identity, at));
            if (holder == _fortifications)
                _fixedLamps.Add(at);
            else
                centres.Add(new Transform3D(Basis.Identity, new Vector3(at.X, Deck + 0.19f, at.Z)));
        }
        if (centres.Count == 0)
        {
            return null;
        }
        material ??= _lampHalo ??= new ShaderMaterial { Shader = SharedNightMarket.Value };
        _lampStill = null;
        var quad = new QuadMesh { Size = Vector2.One * 26f, Material = material };
        var batch = AddFieldInstances(quad, centres, holder, castShadows: false)!;
        batch.ExtraCullMargin = 23f;
        batch.Visible = false;
        return batch;
    }

    private MultiMeshInstance3D CreateFireflies()
    {
        var motes = new List<Transform3D>(196);
        for (int i = 0; i < 196; i++)
        {
            uint seed = TownGround.Hash(i, 53, 472);
            var at = new Vector3((seed & 1023) * 0.375f - 192f, 6f + (seed >> 20) % 21,
                ((seed >> 10) & 1023) * 0.375f - 192f);
            motes.Add(new Transform3D(Basis.Identity, at));
        }
        _fireflyLight = new ShaderMaterial { Shader = SharedNightMarket.Value };
        _fireflyLight.SetShaderParameter("fireflies", true);
        _fireflyLight.SetShaderParameter("motion", 1f);
        var quad = new QuadMesh { Size = Vector2.One * 8f, Material = _fireflyLight };
        var batch = AddFieldInstances(quad, motes, _fortifications, castShadows: false)!;
        batch.ExtraCullMargin = 28f;
        return batch;
    }

    internal void UpdateNightMarket(Vector2 hero, float hour, float wetness, bool building)
    {
        bool lit = Daylight.IsNight(hour);
        _streetMoon = OutdoorNightStrength(hour);
        LightStreets(lit);
        lit &= !GameOptions.LowGraphics;
        if (_streetHalos is { } street && street.Visible != lit)
        {
            street.Visible = lit;
        }
        if (_porchHalos is { } porch && porch.Visible != lit)
        {
            porch.Visible = lit;
        }
        if (_garlandHalos is { } garland && garland.Visible != lit)
        {
            garland.Visible = lit;
        }
        if (lit && _lampStill != UiFx.Still)
        {
            _lampStill = UiFx.Still;
            float motion = UiFx.Still ? 0f : 1f;
            _lampHalo?.SetShaderParameter("motion", motion);
            _porchHalo?.SetShaderParameter("motion", motion);
        }
        if (!lit || building || UiFx.Still || wetness > 0.5f || _townSnow > 0.5f)
        {
            if (_fireflies is { Visible: true } visible)
            {
                visible.Hide();
            }
            return;
        }

        _fireflies ??= CreateFireflies();
        if (!_fireflies.Visible)
        {
            _fireflies.Show();
        }
        Vector3 at = Spatial(hero);
        if (_fireflies.Position != at)
        {
            _fireflies.Position = at;
            _fireflyLight!.SetShaderParameter("hero", new Vector2(at.X, at.Z));
        }
    }
}
