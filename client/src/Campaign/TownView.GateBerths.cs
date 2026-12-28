using Godot;
using Hanul.Sim.Campaign;
using Hanul.Sim.Content;

namespace Hanul.Client.Campaign;

public partial class TownView
{
    private readonly record struct GateBerth(Vector2 Feet, Vector2 Hearth);
    private readonly GateBerth?[] _innerPosts = new GateBerth?[2];

    private void LayInnerPosts()
    {
        Array.Clear(_innerPosts);
        if (_plan is not { } plan) return;
        Vector2 threshold = StartPoint(inset: 1), landing = StartPoint();
        var road = PathTo(TileOf(threshold), new Vector2I(plan.CenterX, plan.CenterY));
        bool[]? inside = plan.Walled ? plan.Inside() : null;
        var front = TownSpatialView.DefaultReliefForeground;
        // Reserve every arrival row even when the commander is travelling alone.
        var reserved = new List<Vector2> { threshold, landing, landing + Vector2.Up * Tile,
            landing + Vector2.Up * (2 * Tile) };
        foreach (var door in _townDoors) reserved.Add(VenueDoor(door));
        if (_tideStaff is { } staff) reserved.Add(staff.Foot);
        if (_reliefSite is { } cargo) reserved.Add(cargo);
        if (_cityWorkSite is { } yard) reserved.Add(yard);

        for (int slot = 0; slot < _innerPosts.Length; ++slot)
        {
            int side = slot * 2 - 1;
            float best = float.MaxValue;
            for (int i = 0; i < Math.Min(road.Count, 9); ++i)
            {
                var lane = road[i];
                if (plan[lane.X, lane.Y] is not (TownTile.Road or TownTile.Lane)) continue;
                // The arrival tile may be either half of a two-tile road.
                // Follow its actual edge through bends, stopping at crossings.
                var edge = lane;
                var across = new Vector2I(side, 0);
                while (Math.Abs(edge.X - lane.X) < 2 && MainRoad(edge + across)) edge += across;
                if (MainRoad(edge + across)) continue;
                Vector2 kerb = TileCentre(edge) + new Vector2(side * 2, -4 + side * 3);
                for (int offset = 0; offset <= 1; ++offset)
                {
                    Vector2 feet = kerb + Vector2.Right * (side * offset * Tile);
                    if (!Free(feet) || !ClearPost(kerb)) continue;
                    // Spread across the verge first. In a narrow street turn the
                    // pair along the kerb, keeping the 12px basket inside the tile.
                    for (int direction = 0; direction < 3; ++direction)
                    {
                        Vector2 hearth = feet + (direction == 0
                            ? new Vector2(side * Tile, -side * 6)
                            : new Vector2(0, direction == 1 ? -Tile : Tile));
                        if (!Free(hearth)) continue;
                        float cost = Math.Abs(i - 2) * 4 + offset * 3 + Cover(feet) + Cover(hearth)
                            + Traffic(feet) + Traffic(hearth) + (direction == 0 ? 0 : 4);
                        // The standard above the first guard can hide a fire
                        // further up the street. Let that guard stand beyond it.
                        if (slot == 0 && direction == 1) cost += 10;
                        if (slot == 1 && _innerPosts[0] is { } other)
                        {
                            // The camera opens the eaves around the pair's midpoint.
                            Vector2 focus = feet.Lerp(other.Feet, .5f);
                            float reach = Math.Max(hearth.DistanceTo(focus), other.Hearth.DistanceTo(focus));
                            cost += 2 * Math.Max(0, reach - 24);
                        }
                        if (cost >= best) continue;
                        best = cost;
                        _innerPosts[slot] = new GateBerth(feet, hearth);
                    }
                }
            }
            if (_innerPosts[slot] is not { } post) continue;
            reserved.Add(post.Feet);
            reserved.Add(post.Hearth);
        }

        bool MainRoad(Vector2I t) => plan.InBounds(t.X, t.Y) && plan[t.X, t.Y] == TownTile.Road;

        int Traffic(Vector2 p)
        {
            if (road.Exists(t => TileCentre(t).DistanceSquaredTo(p) < 12 * 12)) return 32;
            return Math.Abs(p.X - landing.X) < 23 && p.Y >= landing.Y - 2 * Tile ? 12 : 0;
        }

        bool Free(Vector2 p)
        {
            var t = TileOf(p);
            return ClearPost(p) && !IsTownExit(t) && _occupancy[Index(t)] == 0
                && (inside == null || inside[Index(t)]) && !_placed.Exists(prop => prop.Lot == null
                    && !prop.Fortification && BillboardFeet(prop).DistanceSquaredTo(p) < 100)
                && !reserved.Exists(at => at.DistanceSquaredTo(p) < Tile * Tile);
        }

        int Cover(Vector2 p)
        {
            // The roof projects past its lot. A fire at the foot of the
            // gable can be hidden even if the centre of the tile is clear.
            if (RoofAt(TileOf(p + Vector2.Right * 10)) || RoofAt(TileOf(p - Vector2.Right * 10))
                || RoofAt(TileOf(p + Vector2.Down * 10)) || RoofAt(TileOf(p - Vector2.Down * 10))) return 32;
            for (int i = 1; i <= 5; ++i)
            {
                var t = TileOf(p + front * (i * Tile / 2f));
                if (!plan.InBounds(t.X, t.Y)) break;
                if (plan[t.X, t.Y] is TownTile.Gate or TownTile.Wall or TownTile.Tower || RoofAt(t))
                    return (6 - i) * 6;
            }
            return 0;
        }

        bool RoofAt(Vector2I t) => plan.InBounds(t.X, t.Y) && _occupancy[Index(t)] > 0
            && plan.LotById(_occupancy[Index(t)] - 1) is { } lot
            && _defs[lot.Structure].Shape != StructureShape.Yard;
    }
}
