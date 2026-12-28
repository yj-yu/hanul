using Godot;
using Hanul.Sim.Campaign;

namespace Hanul.Client.Campaign;

internal sealed partial class TownSpatialView
{
    // The approach to a travel leg and a regional gate are mutually exclusive.
    // Borrow the former's clamped sampler so the field needs no extra texture unit.
    private const string GateGroundSampling = """
        uniform vec4 gate_limits = vec4(0.0);
        uniform vec4 gate_frontage = vec4(0.0);
        uniform vec4 gate_centres;
        uniform vec4 gate_axes;

        vec4 gate_pavement(vec2 field, vec2 dx, vec2 dy) {
            vec2 offset = field - gate_centres.xy;
            vec4 margin = gate_limits + vec4(offset, -offset);
            float inside = min(margin.y, min(margin.x, margin.z));
            float weight = smoothstep(0.0, 23.0, inside) * smoothstep(0.0, 12.0, margin.w);
            // The doors and the fork can meet different canals. Clip the
            // dry frontage independently, without narrowing the street.
            vec4 verge = gate_frontage + vec4(offset, -offset);
            weight = max(weight, smoothstep(0.0, 8.0, verge.y)
                * smoothstep(0.0, 44.0, min(verge.x, verge.z)) * smoothstep(0.0, 28.0, verge.w));
            weight *= 1.0 - smoothstep(0.05, 0.65, abs(altitude));
            if (weight <= 0.0) {
                return vec4(0.0);
            }

            // Side entrances exchange axes at different scales. Transform
            // the continuous pixel gradients before snapping the sample.
            mat2 axes = mat2(gate_axes.xy, gate_axes.zw);
            vec2 p = gate_centres.zw + axes * offset;
            vec2 sx = axes * dx;
            vec2 sy = axes * dy;
            vec2 size = vec2(textureSize(left_detail, 0));
            vec2 edge = clamp(p, vec2(0.0), size);
            vec2 beyond = p - edge;
            weight *= town_edge_weight(p, beyond);
            if (weight <= 0.0) return vec4(0.0);
            vec2 pixel = painted_texels(town_edge_source(edge, beyond, size), sx, sy);
            vec3 stone = town_ground_tone(textureGrad(left_detail, pixel / size, sx / size, sy / size).rgb);
            if (ground_detail) {
                stone = town_turf(stone, p, ground_brush(detail_tile, painted_texels(p, sx, sy), sx, sy, 96.0));
            }
            return vec4(stone, weight);
        }
        """;

    private ShaderMaterial? _gateTerrain;

    internal void SetGateGround(Texture2D? painted)
    {
        if (_gateTerrain is not { } ground) return;
        const int tile = TownGround.Tile;
        if (_fieldSurvey is not { } survey || painted == null || !GodotObject.IsInstanceValid(painted)
            || painted.GetWidth() != survey.Plan.Width * tile || painted.GetHeight() != survey.Plan.Height * tile)
        {
            ground.SetShaderParameter("gate_limits", Vector4.Zero);
            ground.SetShaderParameter("gate_frontage", Vector4.Zero);
            ground.SetShaderParameter("left_detail", default);
            return;
        }

        Vector2 front = survey.Front;
        Vector2 centre = survey.Centre;
        Vector2 across = (survey.ToTown(front + Vector2.Right * tile) - centre) / tile;
        Vector2 along = (survey.ToTown(front + Vector2.Down * tile) - centre) / tile;
        ground.SetShaderParameter("gate_centres", new Vector4(front.X, front.Y, centre.X, centre.Y));
        ground.SetShaderParameter("gate_axes", new Vector4(across.X, across.Y, along.X, along.Y));
        ground.SetShaderParameter("left_detail", painted);
        ground.SetShaderParameter("gate_limits", DryGateLimits(survey));
        ground.SetShaderParameter("gate_frontage", DryGateLimits(survey, frontage: true));
    }

    // Only inspect the local tiles when a new painting is bound. The ground
    // texture includes painted canals and bridges which have no field deck.
    private static Vector4 DryGateLimits(GateSurvey survey, bool frontage = false)
    {
        const int tile = TownGround.Tile;
        Vector2 front = survey.Front;
        // Stay inside the town's footprint and end a step short of the first fork.
        Vector2 shift = survey.FieldFoot - front;
        Rect2 ward = survey.GateWard;
        float left = frontage ? 194f - shift.X : front.X - ward.Position.X - 10f;
        float right = frontage ? 194f + shift.X : ward.End.X - front.X - 10f;
        float inner = frontage ? 0f : front.Y - ward.Position.Y;
        float outer = (frontage ? 116f : 16f) + shift.Y;
        Vector2 a = survey.ToTown(front - new Vector2(left, inner)) / tile;
        Vector2 b = survey.ToTown(front + new Vector2(right, outer)) / tile;
        Vector2 half = (survey.ToField(survey.Centre + Vector2.One * (tile * .5f)) - front).Abs();
        for (int y = Mathf.FloorToInt(Mathf.Min(a.Y, b.Y)); y <= Mathf.Max(a.Y, b.Y); y++)
        for (int x = Mathf.FloorToInt(Mathf.Min(a.X, b.X)); x <= Mathf.Max(a.X, b.X); x++)
        {
            // Beyond the side of the plan the town shader mirrors only the
            // nearest 17 pixels. Inspect the full strip up to that edge.
            if (frontage && survey.Inward.X != 0 && (x < 0 || x >= survey.Plan.Width)
                && (uint)y < (uint)survey.Plan.Height) continue;
            if (survey.Plan.InBounds(x, y) && survey.Plan[x, y] is not (TownTile.Water or TownTile.Bridge))
                continue;
            Vector2 offset = survey.ToField(new Vector2(x + .5f, y + .5f) * tile) - front;
            Vector2 gap = offset.Abs() - half;
            float width = offset.X < 0 ? left : right;
            float depth = offset.Y < 0 ? inner : outer;
            if (gap.X >= width || gap.Y >= depth) continue;
            if (gap.X <= 0f && gap.Y <= 0f) return Vector4.Zero;
            // Clip the edge that preserves the greater area of dry paving.
            if (gap.X * depth >= gap.Y * width)
            {
                if (offset.X < 0f) left = gap.X;
                else right = gap.X;
            }
            else if (offset.Y < 0f) inner = gap.Y;
            else outer = gap.Y;
        }
        return new(left, inner, right, outer);
    }
}
