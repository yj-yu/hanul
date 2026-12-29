using Godot;
using Hanul.Client.Ui;

namespace Hanul.Client.Campaign;

internal sealed partial class TownSpatialView
{
    // Distance along the selected lane, not time, fixes each pair of gold wings
    // to the earth. A warm wave runs out to the milestone without moving the marks.
    private const string RoadRibbonShader = """
        shader_type spatial;
        render_mode unshaded, blend_mix, cull_disabled, depth_draw_never;
        uniform float phase;
        uniform float span;
        uniform float passed = -1.0;
        uniform bool barred = false;

        void fragment() {
            float along = UV.y;
            float side = UV.x - 0.68 * sin(along * 0.118);
            float across = abs(side);
            float fade = smoothstep(0.0, 9.0, min(along, span - along));
            if (passed >= 0.0) {
                // Keep the traveller's feet and the near side of the crossing clear.
                fade *= 0.92 * smoothstep(10.0, 24.0, along - passed);
            }
            float surge = 0.5 + 0.5 * cos(along * 0.047 - phase);
            float wave = surge * surge;

            float y = mod(along, 37.0) - 18.5;
            float ink;
            vec3 glow_color;
            vec3 ink_color;
            if (barred) {
                // Repeat the crossed wood and straw knot on the actual posts.
                vec2 arms = abs(vec2(UV.x + y, UV.x - y)) * 0.707;
                float wood = max(min(arms.x, arms.y) - 0.89, max(arms.x, arms.y) - 5.7);
                float knot = abs(UV.x) + abs(y) - 1.8;
                ink = min(wood, knot);
                glow_color = vec3(0.53, 0.086, 0.048);
                ink_color = knot < wood ? vec3(1.0, 0.83, 0.52) : vec3(0.96, 0.37, 0.28);
            } else {
                // Leave air between the wings so the underlying ruts stay visible.
                float wing = max(abs(y + 0.72 * across - 2.0) - (1.7 - 0.18 * across), across - 5.5);
                float keel = max(1.1 * across + 0.32 * abs(y) - 1.5, abs(y) - 4.1);
                float fleck = abs(y + 9.5) + across - 1.65;
                ink = min(wing, min(keel, fleck));
                glow_color = mix(vec3(1.0, 0.50, 0.07), vec3(1.0, 0.69, 0.16), wave);
                ink_color = mix(vec3(1.0, 0.78, 0.25), vec3(1.0, 0.98, 0.70), 0.28 + 0.72 * surge);
            }
            float edge = clamp(fwidth(ink), 0.38, 1.25);
            float gilt = 1.0 - smoothstep(-0.2, edge, ink);
            float rim = 1.0 - smoothstep(0.55, edge + 0.9, ink);
            float bloom = (1.0 - smoothstep(0.0, 8.2, across))
                * (0.075 + 0.15 * wave + 0.22 * (1.0 - smoothstep(1.0, 13.0, abs(y))));
            ALBEDO = mix(mix(glow_color, vec3(0.52, 0.22, 0.045), rim * 0.68), ink_color, gilt);
            ALPHA = fade * max(barred ? bloom * 0.52 : bloom, 0.43 * rim + 0.53 * gilt);
        }
        """;

    private static readonly Lazy<Shader> SharedRoadRibbon = new(() => new Shader { Code = RoadRibbonShader });
    private MeshInstance3D? _roadRibbon;
    private ShaderMaterial? _roadRibbonPaint;
    private Vector2[]? _ribbonLane;
    private float _ribbonPhase = -1f;
    internal const float StreetRibbonScale = 0.74f;
    private float _ribbonPassed = -1f;
    private bool _ribbonBarred;
    private bool _ribbonStreet;

    internal void ShowRoadRibbon(IReadOnlyList<Vector2>? path, float time, float streetProgress = -1f,
        bool barred = false, float fieldProgress = -1f)
    {
        // Present and PresentField unparent and free the old terrain, including its ribbon.
        if (_roadRibbon is { } old && (!GodotObject.IsInstanceValid(old) || old.IsQueuedForDeletion()))
        {
            _roadRibbon = null;
            _ribbonLane = null;
        }
        if (path is not { Count: >= 2 })
        {
            if (_roadRibbon is { Visible: true }) _roadRibbon.Hide();
            return;
        }

        _roadRibbonPaint ??= new ShaderMaterial { Shader = SharedRoadRibbon.Value };
        bool street = streetProgress >= 0f;
        if (_ribbonLane is null || street != _ribbonStreet || !_ribbonLane.SequenceEqual(path))
        {
            _ribbonStreet = street;
            _ribbonLane = path.ToArray();
            if (_roadRibbon is null)
            {
                _roadRibbon = new MeshInstance3D
                {
                    Name = "RoadRibbon",
                    CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
                };
                _fortifications.AddChild(_roadRibbon);
            }
            _roadRibbon.Mesh = RoadRibbonMesh(path, _roadRibbonPaint, street ? StreetRibbonScale : 1f);
        }
        // Keep the preview and the walk on the same mesh and in the same
        // units. Moving the reveal edge costs a single float, not a rebuild.
        float passed = street ? streetProgress / StreetRibbonScale : fieldProgress;
        if (_ribbonPassed != passed)
        {
            _ribbonPassed = passed;
            _roadRibbonPaint.SetShaderParameter("passed", passed);
        }
        if (_ribbonBarred != barred)
        {
            _roadRibbonPaint.SetShaderParameter("barred", barred);
            _ribbonBarred = barred;
        }
        float phase = barred || GameOptions.LowGraphics || UiFx.Still ? 0f : time * 3.8f;
        if (_ribbonPhase != phase)
        {
            _ribbonPhase = phase;
            _roadRibbonPaint.SetShaderParameter("phase", phase);
        }
        if (_roadRibbon is { Visible: false }) _roadRibbon.Show();
    }

    private ArrayMesh? RoadRibbonMesh(IReadOnlyList<Vector2> lane, ShaderMaterial paint, float scale)
    {
        // Use one strip with a centre seam. Sample both shoulders and the centre
        // from the walking surface, including curved bridge decks.
        var points = new List<Vector2> { lane[0] };
        for (int i = 1; i < lane.Count; i++)
        {
            Vector2 a = lane[i - 1], b = lane[i];
            int steps = Mathf.CeilToInt(a.DistanceTo(b) / 6f);
            for (int s = 1; s <= steps; s++) points.Add(a.Lerp(b, s / (float)steps));
        }
        if (points.Count < 2) return null;

        using var strip = FieldSurface();
        float distance = 0f;
        float above = _fieldRelief is { MountainPass: true } ? 1.85f : 1.04f;
        for (int row = 0; row < points.Count; row++)
        {
            Vector2 here = points[row];
            Vector2 previous = points[Math.Max(0, row - 1)];
            Vector2 next = points[Math.Min(points.Count - 1, row + 1)];
            distance += here.DistanceTo(previous) / scale;
            Vector2 across = ((next - here).Normalized() + (here - previous).Normalized()).Normalized().Orthogonal();
            for (int side = -1; side <= 1; side++)
            {
                float offset = side * 9f;
                Vector2 step = across * (offset * scale);
                Vector3 vertex = GroundSpatial(here + step, above);
                // At a bend the outer fringe can extend past the retaining
                // wall. Trim that fringe in both position and UV, otherwise
                // one submerged vertex folds the whole gold wing into stone.
                if (side != 0 && _fieldRelief?.River != null && vertex.Y < above && FieldSurfaceLevel(here) >= 0f)
                {
                    float dry = 0f, wet = 1f;
                    for (int i = 0; i < 5; i++)
                    {
                        float t = (dry + wet) * .5f;
                        if (FieldSurfaceLevel(here + step * t) >= 0f) dry = t;
                        else wet = t;
                    }
                    vertex = GroundSpatial(here + step * dry, above);
                    offset *= dry;
                }
                strip.SetUV(new Vector2(offset, distance));
                strip.AddVertex(vertex);
            }
            if (row == 0) continue;
            for (int i = row * 3 - 3; i < row * 3 - 1; i++)
            {
                strip.AddIndex(i);
                strip.AddIndex(i + 1);
                strip.AddIndex(i + 3);
                strip.AddIndex(i + 1);
                strip.AddIndex(i + 4);
                strip.AddIndex(i + 3);
            }
        }
        paint.SetShaderParameter("span", distance);
        return FinishFieldSurface(strip, paint);
    }
}
