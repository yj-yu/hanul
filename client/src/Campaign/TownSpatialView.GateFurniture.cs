using Godot;
using Hanul.Sim.Campaign;

namespace Hanul.Client.Campaign;

internal sealed partial record GateSurvey
{
    // SurveyGate precedes the field's road geometry. Keep its source list
    // intact so a rebuilt approach can accept a previously obstructed stand.
    private readonly List<TownSpatialView.Prop> _gateStands = new();
    internal IReadOnlyList<TownSpatialView.Prop> GateStands { get; private set; } = [];
    internal IReadOnlyList<(Vector2 Feet, Vector2 Inward, bool Gate)> GatePosts { get; set; } = [];

    internal bool NearGatePost(Vector2 townPoint, float radius)
    {
        foreach (var post in GatePosts)
            if (post.Feet.DistanceSquaredTo(townPoint) < radius * radius) return true;
        return false;
    }

    internal void CollectGateFurniture(IEnumerable<TownSpatialView.Prop> props)
    {
        foreach (var prop in props)
            if (prop.Lot == null && prop.Name is "ok_shrine" or "ok_field_hut" or "sq_pergola"
                && ApproachesGate(prop.Feet))
                _gateStands.Add(prop);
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
        // Preserve each roadside marker's actual shoulder and the direction
        // of the gilt pointer. A quarter turn in the stretched grid changes
        // both components, even on a nearly straight path.
        foreach (var light in _townLights)
        {
            if (light.Gate) continue;
            Vector2 at = survey.ToTown(light.Feet);
            if (survey.ApproachesGate(at) && Clear(light.Feet, at, false))
                posts.Add((at, survey.ToTown(light.Feet + light.Inward) - at, false));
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

        bool Clear(Vector2 feet, Vector2 at, bool gate)
        {
            const int tile = TownGround.Tile;
            var plan = survey.Plan;
            // The diagonal of a rotated 6.5-unit plinth fits within five
            // units. Test its full footprint on both sides of the doorway.
            Vector2 half = new(5f, 5f / TownSpatialView.DepthScale);
            Rect2 shoe = new(at - half, 2f * half);
            if (survey.Occupancy.Length != plan.Tiles.Length || survey.Fork.Overlaps(at, 5f)
                || shoe.Position.Y < 0 || shoe.End.Y >= plan.Height * tile) return false;
            // Only roadside lights can continue onto the first strip of
            // dry bank. The street checks the actual triangles on arrival.
            float margin = gate ? 0f : 36f;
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
        if (survey.GateStands.Count == 0) return;
        var turn = new Basis(Vector3.Up, Mathf.Pi * .5f * survey.Inward.X);
        var stands = new Node3D
        {
            // Keep all uprights, the fabric, goods and hanging lanterns in
            // town axes. The spill card clears the flat soil at the sill.
            Transform = new Transform3D(turn, Spatial(survey.Front, .09f) - turn * Spatial(survey.Centre)),
        };
        _fortifications.AddChild(stands);
        AddTownProps(survey.GateStands, stone, timber, culture, stands);
    }
}
