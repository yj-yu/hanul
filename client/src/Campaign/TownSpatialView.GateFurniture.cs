using Godot;
using Hanul.Sim.Campaign;

namespace Hanul.Client.Campaign;

internal sealed partial record GateSurvey
{
    // SurveyGate precedes the field's road geometry. Keep its source list
    // intact so a rebuilt approach can accept a previously obstructed stand.
    private readonly List<TownSpatialView.Prop> _gateStands = new();
    internal List<TownSpatialView.Prop> CourtFurniture { get; } = new();
    internal IReadOnlyList<TownSpatialView.Prop> GateStands { get; private set; } = [];
    internal IReadOnlyList<(Vector2 Feet, Vector2 Inward, bool Gate)> GatePosts { get; set; } = [];
    internal Dictionary<Vector2, Vector2>? RoadLampSeats { get; set; }

    internal bool NearGatePost(Vector2 townPoint, float radius)
    {
        foreach (var post in GatePosts)
            if (post.Feet.DistanceSquaredTo(townPoint) < radius * radius) return true;
        return false;
    }

    internal void CollectGateFurniture(IEnumerable<TownSpatialView.Prop> props)
    {
        foreach (var prop in props)
        {
            if (prop.Lot != null) continue;
            if (prop.Name is "ok_shrine" or "ok_field_hut" or "sq_pergola" && ApproachesGate(prop.Feet))
                _gateStands.Add(prop);
            else if (InGateWard(prop.Feet) && (prop.TradeStall || prop.Name is "sq_pergola"
                or "sq_planter" or "st_palm_pot" or "prop_lamp" or "sq_column_lamp"
                or "st_lantern_stone" or "st_lantern_red" or "st_brass_lamp" or "sq_notice" or "sq_firewood"))
                CourtFurniture.Add(prop);
        }
    }

    internal bool HasGateFurniture(TownSpatialView.Prop prop) => GateStands.Contains(prop);

    internal void FitGateStands(Func<Rect2, bool> clear)
    {
        var visible = new List<TownSpatialView.Prop>(_gateStands.Count);
        foreach (var stand in _gateStands)
        {
            // Stall's counter is nine town pixels behind the sprite's foot.
            // Allow for both the canopy and its four feet after the turn.
            Vector2 centre = stand.Feet + Vector2.Up * 9f;
            if (Fork.Overlaps(centre, 9f)) continue;
            Vector2 half = new(8f, 9f / TownSpatialView.DepthScale);
            if (clear(new Rect2(ToField(centre) - half, half * 2f))) visible.Add(stand);
        }
        GateStands = visible;
    }
}

public partial class FieldView
{
    private void PlaceGateFurniture(GateSurvey survey)
    {
        survey.FitGateStands(FlatPlotCell);
        var posts = new List<(Vector2 Feet, Vector2 Inward, bool Gate)>(6);
        survey.GatePosts = posts;
        survey.RoadLampSeats = null;
        // Preserve each roadside marker's actual shoulder and the direction
        // of the gilt pointer. A quarter turn in the stretched grid changes
        // both components, even on a nearly straight path.
        foreach (var light in _townLights)
        {
            if (light.Gate || light.Feet.Y < survey.Front.Y + 6f) continue;
            Vector2 at = survey.ToTown(light.Feet);
            // Further out, follow the surveyed road instead of a fixed depth
            // from the arch. Its 22-unit shoulder spans at most 22 * sqrt(2)
            // in the turned grid. Never import a lone lamp across a river.
            if (!survey.ApproachesGate(at) && !survey.Fork.Overlaps(at, 32f)) continue;
            Vector2 facing = survey.ToTown(light.Feet + light.Inward) - at;
            if (!Clear(light.Feet, at, false))
            {
                if (!SeatBesideLane(light.Feet, at, out Vector2 seat)) continue;
                (survey.RoadLampSeats ??= new())[light.Feet] = seat;
                at = survey.ToTown(seat);
            }
            posts.Add((at, facing, false));
        }

        // The gatehouse projects 20.5 units from the wall. Keep the 7.2
        // unit caps clear of it even when the first street bends outside.
        // Beyond the eave, a marker can nestle closer to the wall while
        // leaving its pointer clear of the wall and the fish seller's path.
        ReadOnlySpan<float> depths = [29f, 35f, 41f, 47f, 24f];
        for (int side = -1; side <= 1; side += 2)
        {
            for (int i = 0; i < 8 * depths.Length; i++)
            {
                float across = survey.Span * .5f + 12f + i / depths.Length * 6f;
                float depth = depths[i % depths.Length];
                if (depth < 28f && across < survey.Span * .5f + 20f) continue;
                Vector2 feet = survey.Front + new Vector2(side * across, depth / TownSpatialView.DepthScale);
                Vector2 at = survey.ToTown(feet);
                // Reserve the fixed sentry lanes before the watch spawns.
                // The current guard's stride must not change the layout.
                if (Mathf.Abs(feet.X - _gate.X) < 29f || !Clear(feet, at, true) || survey.NearGatePost(at, 23f)
                    || _sites.Exists(s => s.Feet.DistanceSquaredTo(feet) < 39 * 39)
                    || _exits.Exists(e => e.Point.DistanceSquaredTo(feet) < 55 * 55)
                    || _decor.Exists(item => item.Feet.DistanceSquaredTo(feet) < 12 * 12)
                    || _rackFeet is { } rack && (rack.DistanceSquaredTo(feet) < 25 * 25
                        || (rack + new Vector2(19f, 7f)).DistanceSquaredTo(feet) < 13 * 13
                        || (rack + new Vector2(6f, 20f)).DistanceSquaredTo(feet) < 13 * 13)) continue;
                posts.Add((at, survey.Inward, true));
                break;
            }
        }

        // The marker itself must already stand on open soil. If just its
        // plinth overhangs the lane, seat it on the same shoulder in both
        // views. Keep the original road markers for travel and walking.
        bool SeatBesideLane(Vector2 feet, Vector2 at, out Vector2 seat)
        {
            seat = default;
            const int tile = TownGround.Tile;
            int x = Mathf.FloorToInt(at.X / tile), y = Mathf.FloorToInt(at.Y / tile);
            int dx = survey.Inward.X, dy = survey.Inward.Y;
            var plan = survey.Plan;
            if (!plan.InBounds(x, y) || plan[x, y] != TownTile.Open || !plan.InBounds(x + dx, y + dy)
                || plan[x + dx, y + dy] != TownTile.Lane) return false;
            float edge = (dx > 0 ? x + 1 : x) * tile;
            float room = survey.South ? (at.Y - y * tile) * TownSpatialView.DepthScale : (edge - at.X) * dx;
            if (room >= 5f) return false;
            seat = feet + Vector2.Down * ((5.125f - room) / TownSpatialView.DepthScale);
            foreach (var site in _sites)
                if (site.Feet.DistanceSquaredTo(seat) < 39 * 39) return false;
            foreach (var exit in _exits)
                if (exit.Point.DistanceSquaredTo(seat) < 55 * 55) return false;
            return !(_rackFeet is { } rack && rack.DistanceSquaredTo(seat) < 25 * 25)
                && Clear(seat, survey.ToTown(seat), false);
        }

        bool Clear(Vector2 feet, Vector2 at, bool gate)
        {
            const int tile = TownGround.Tile;
            var plan = survey.Plan;
            // Reserve the same approach as CanStepOnRoad in the turned
            // street grid. Field distance alone is too short at a side gate.
            if (survey.RackFoot is { } rack && survey.ToTown(RackStep(rack)).DistanceSquaredTo(at) < 10f * 10f)
                return false;
            // The diagonal of a rotated 6.5-unit plinth fits within five
            // units. Test its full footprint on both sides of the doorway.
            Vector2 half = new(5f, 5f / TownSpatialView.DepthScale);
            Rect2 shoe = new(at - half, 2f * half);
            if (survey.Occupancy.Length != plan.Tiles.Length || survey.Fork.Overlaps(at, 5f)
                || shoe.Position.Y < 0 || shoe.End.Y >= plan.Height * tile) return false;
            // Only roadside lights can continue over the surveyed bank.
            // Keep the entire pool of light on measured triangles, too.
            float margin = gate || survey.South ? 0f : TownSpatialView.RoadLampReach;
            if (shoe.Position.X < -margin || shoe.End.X > plan.Width * tile + margin) return false;
            for (int y = (int)(shoe.Position.Y / tile); y <= (int)(shoe.End.Y / tile); ++y)
            for (int x = Math.Max(0, (int)(shoe.Position.X / tile)); x < plan.Width && x <= (int)(shoe.End.X / tile); ++x)
                if (plan[x, y] != TownTile.Open || survey.Occupancy[y * plan.Width + x] != 0) return false;
            foreach (var bed in survey.Crops)
                if (bed.Bed.Intersects(shoe)) return false;
            foreach (var stand in survey.GateStands)
                if ((stand.Feet + Vector2.Up * 9f).DistanceSquaredTo(at) < 17f * 17f) return false;
            if (!Walkable(feet) || IsWater(feet) || TerrainRoadDistanceSquared(feet) < 16f * 16f
                || !_spatial!.LampGround(feet, gate)) return false;
            for (int i = 0; i < 4; ++i)
            {
                var corner = feet + new Vector2(i % 2 == 0 ? -half.X : half.X, i < 2 ? -half.Y : half.Y);
                if (!Walkable(corner) || IsWater(corner) || !_spatial.LampGround(corner, gate)) return false;
            }
            return true;
        }
    }
}

internal sealed partial class TownSpatialView
{
    internal const float RoadLampReach = ForkRimReach - GatePoolRadius;

    private readonly List<Aabb> _gateFurnitureBoxes = new();
    private Node3D? _gateFurniture;

    // Keep the empty space beneath each canopy clickable. Only the opaque
    // pieces take part in the depth comparison with roofs and landmarks.
    private bool GateFurnishingInFront(FieldPickRay ray, ref float reach)
    {
        if (_gateFurniture is not { } holder || !GodotObject.IsInstanceValid(holder)
            || !holder.IsVisibleInTree()) return false;
        bool covered = false;
        foreach (var box in _gateFurnitureBoxes) covered |= ray.Nearer(box, ref reach);
        return covered;
    }

    // A roadside stone base goes 1.05 units into the soil. A slight rise
    // at the outside edge of a graded lane still seats all four corners.
    internal bool LampGround(Vector2 at, bool gate)
    {
        foreach (var bridge in _fieldBridgeSpans)
            if (bridge.Bounds.HasPoint(at)) return false;
        return gate ? OnLevelSoil(at) : Mathf.Abs(FieldSurfaceLevel(at)) < .6f;
    }

    private void AddApproachFurniture(GateSurvey survey, Material stone, Material timber, string culture)
    {
        foreach (var post in survey.GatePosts)
            if (post.Gate) PlantGateLight(GroundSpatial(survey.ToField(post.Feet)), Vector2.Up, true);
        var props = new List<Prop>(survey.GateStands);
        foreach (var prop in survey.CourtFurniture)
            if (ClearCourt(survey, prop)) props.Add(prop);
        if (props.Count == 0) return;
        var turn = new Basis(Vector3.Up, Mathf.Pi * .5f * survey.Inward.X);
        var stands = new Node3D
        {
            // Keep all uprights, the fabric, goods and hanging lanterns in
            // town axes. The spill card clears the flat soil at the sill.
            Transform = new Transform3D(turn, Spatial(survey.Front, .09f) - turn * Spatial(survey.Centre)),
        };
        _fortifications.AddChild(stands);
        _gateFurniture = stands;
        AddTownProps(props, stone, timber, culture, stands);
    }

    // The field reserves the whole courtyard for the town. Use the actual
    // street's lot grid for individual objects inside that reservation.
    private bool ClearCourt(GateSurvey survey, Prop prop)
    {
        if (survey.Fork.Overlaps(prop.Feet, 9f) || survey.NearGatePost(prop.Feet, 12f)) return false;
        bool pergola = prop.Name == "sq_pergola";
        Vector2 centre = prop.Feet + Vector2.Up * (pergola ? 9f : prop.TradeStall ? 3f : 0f);
        Vector2 half = pergola || prop.TradeStall ? new(8.55f, 7.35f / DepthScale)
            : prop.Name switch
            {
                "sq_planter" or "st_palm_pot" => new(3.75f, 3.75f / DepthScale),
                "sq_firewood" => new(5.65f, 3.1f),
                "sq_notice" => new(3.6f, .6f),
                _ => new(2f, 1.5f),
            };
        var plot = new Rect2(centre - half, half * 2f);
        var plan = survey.Plan;
        if (survey.Occupancy.Length != plan.Tiles.Length || !LampGround(survey.ToField(centre), true)) return false;
        for (int i = 0; i < 4; i++)
        {
            Vector2 corner = plot.Position + new Vector2(i % 2, i / 2) * plot.Size;
            if (!survey.InGateWard(corner) || !LampGround(survey.ToField(corner), true)) return false;
        }
        // A canopy can span three columns. Lamps stand on the far curb,
        // and the lip of a planter can reach just across the paving edge.
        const int tile = TownGround.Tile;
        bool planter = prop.Name is "sq_planter" or "st_palm_pot";
        for (int y = Mathf.FloorToInt(plot.Position.Y / tile); y * tile < plot.End.Y; y++)
        for (int x = Mathf.FloorToInt(plot.Position.X / tile); x * tile < plot.End.X; x++)
        {
            if (!plan.InBounds(x, y) || survey.Occupancy[y * plan.Width + x] != 0) return false;
            if (plan[x, y] is TownTile.Open or TownTile.Plaza) continue;
            if (plan[x, y] is not (TownTile.Road or TownTile.Lane)) return false;
            if (prop.Name != "prop_lamp" && !(planter && plot.End.Y - y * tile <= 1f)) return false;
        }
        foreach (var crop in survey.Crops)
            if (crop.Bed.Intersects(plot)) return false;
        return true;
    }
}
