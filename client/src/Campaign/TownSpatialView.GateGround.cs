using Godot;
using Hanul.Sim.Campaign;

namespace Hanul.Client.Campaign;

internal sealed partial class TownSpatialView
{
    // The approach to a travel leg and a regional gate are mutually exclusive.
    // Borrow the former's clamped sampler for the street paving.
    private const string GateGroundSampling = """
        uniform vec4 gate_limits = vec4(0.0);
        uniform vec4 gate_frontage = vec4(0.0);
        uniform vec4 gate_centres;
        uniform vec4 gate_axes;
        uniform vec4 gate_window;
        uniform sampler2D gate_contact : hint_default_black, filter_linear, repeat_disable;
        uniform vec4 gate_shadow_uv = vec4(0.0);

        uniform vec2 gate_apron = vec2(0.0);

        vec2 gate_contact_at(vec2 field) {
            vec2 uv = (field - gate_shadow_uv.xy) * gate_shadow_uv.zw;
            if (min(uv.x, uv.y) <= 0.0 || max(uv.x, uv.y) >= 1.0) return vec2(0.0);
            return textureLod(gate_contact, uv, 0.0).rg;
        }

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
            vec2 size = gate_window.zw;
            vec2 edge = clamp(p, vec2(0.0), size);
            vec2 beyond = p - edge;
            weight *= town_edge_weight(p, beyond);
            if (weight <= 0.0) return vec4(0.0);
            vec2 pixel = painted_texels(town_edge_source(edge, beyond, size), sx, sy);
            // Mirror against the full town, even when only the first
            // street is ready. Translate after snapping in town pixels.
            vec2 patch_size = vec2(textureSize(left_detail, 0));
            vec3 stone = town_ground_tone(textureGrad(left_detail, (pixel - gate_window.xy) / patch_size,
                sx / patch_size, sy / patch_size).rgb);
            if (ground_detail) {
                stone = town_turf(stone, p, ground_brush(detail_tile, painted_texels(p, sx, sy), sx, sy, 96.0));
            }
            return vec4(stone, weight);
        }
        """;

    private ShaderMaterial? _gateTerrain;
    private sealed record GatePaint(Rect2I Area, Vector4 Limits, Vector4 Frontage,
        CancellationTokenSource Stop, Task<byte[]> Pixels);
    private GatePaint? _firstPaving;

    private void CancelFirstPaving()
    {
        if (_firstPaving is not { } work) return;
        _firstPaving = null;
        work.Stop.Cancel();
        work.Stop.Dispose();
        // Discarding a preview must also observe a late worker exception.
        _ = work.Pixels.ContinueWith(static t => { _ = t.Exception; }, CancellationToken.None,
            TaskContinuationOptions.OnlyOnFaulted | TaskContinuationOptions.ExecuteSynchronously, TaskScheduler.Default);
    }

    // Workers paint private tile snapshots. A quick departure can consume
    // the other build passes in one frame, so never wait for this texture.
    private void BindFirstPaving(GateSurvey survey)
    {
        if (_firstPaving is not { Pixels.IsCompleted: true } work) return;
        _firstPaving = null;
        work.Stop.Dispose();
        if (work.Pixels.Exception is { } failure)
            GD.PushWarning($"Gate paving failed: {failure.GetBaseException().Message}");
        if (!work.Pixels.IsCompletedSuccessfully) return;
        var size = work.Area.Size;
        using var image = Image.CreateFromData(size.X, size.Y, false, Image.Format.Rgba8, work.Pixels.Result);
        image.GenerateMipmaps();
        BindGateGround(survey, ImageTexture.CreateFromImage(image), work.Area.Position, work.Limits, work.Frontage);
    }

    // A map arrival can show the surveyed houses several frames before
    // WarmApproach has a floor. Crop the same painter to the two dry strips.
    // This is also the floor for visits that never warm a separate street.
    private void PaintFirstStreet(GateSurvey survey, CampaignWorld world, int region, string? season)
    {
        const int tile = TownGround.Tile;
        var limits = DryGateLimits(survey);
        if (limits.W <= 0f) return;
        var frontage = DryGateLimits(survey, frontage: true);
        var a = survey.ToTown(survey.Front - new Vector2(Mathf.Max(limits.X, frontage.X), limits.Y));
        var b = survey.ToTown(survey.Front + new Vector2(Mathf.Max(limits.Z, frontage.Z), Mathf.Max(limits.W, frontage.W)));
        var plan = survey.Plan;
        // A full tile of padding leaves the neighbouring mip samples in
        // the same phase. The mirrored edge samples up to 17 pixels inland.
        int left = Math.Max(0, Mathf.FloorToInt(Mathf.Min(a.X, b.X) / tile) - 1);
        int top = Math.Max(0, Mathf.FloorToInt(Mathf.Min(a.Y, b.Y) / tile) - 1);
        int right = Math.Min(plan.Width, Mathf.CeilToInt(Mathf.Max(a.X, b.X) / tile) + 1);
        int bottom = Math.Min(plan.Height, Mathf.CeilToInt(Mathf.Max(a.Y, b.Y) / tile) + 1);
        if (right <= left || bottom <= top) return;
        var area = new Rect2I(left * tile, top * tile, (right - left) * tile, (bottom - top) * tile);
        var culture = world.RegionData(region).Culture;
        var sheets = TownSheets.For(culture.Name) ?? TownSheets.For("cheonwon");
        bool soft = TownGround.HasSoftStreets(world.Content.TownStyleOf(culture)?.Street);
        var stop = new CancellationTokenSource();
        var pixels = TownGround.PrepareGatePatch(plan, sheets, area, world.Seed * 31 + (ulong)region, soft,
            season, survey.Occupancy, stop.Token);
        if (pixels == null) stop.Dispose();
        else _firstPaving = new GatePaint(area, limits, frontage, stop, pixels);
    }

    private void SetGateGround(GateSurvey survey, Texture2D painted) =>
        BindGateGround(survey, painted, Vector2I.Zero, DryGateLimits(survey), DryGateLimits(survey, frontage: true));

    private void BindGateGround(GateSurvey survey, Texture2D painted, Vector2I origin, Vector4 limits, Vector4 frontage)
    {
        const int tile = TownGround.Tile;
        var ground = _gateTerrain!;
        Vector2 front = survey.Front;
        Vector2 centre = survey.Centre;
        Vector2 across = (survey.ToTown(front + Vector2.Right * tile) - centre) / tile;
        Vector2 along = (survey.ToTown(front + Vector2.Down * tile) - centre) / tile;
        ground.SetShaderParameter("gate_centres", new Vector4(front.X, front.Y, centre.X, centre.Y));
        ground.SetShaderParameter("gate_axes", new Vector4(across.X, across.Y, along.X, along.Y));
        ground.SetShaderParameter("gate_window", new Vector4(origin.X, origin.Y, survey.Plan.Width * tile, survey.Plan.Height * tile));
        ground.SetShaderParameter("left_detail", painted);
        ground.SetShaderParameter("gate_limits", limits);
        ground.SetShaderParameter("gate_frontage", frontage);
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
