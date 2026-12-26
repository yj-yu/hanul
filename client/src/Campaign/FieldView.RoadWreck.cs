using Godot;

namespace Hanul.Client.Campaign;

public partial class FieldView
{
    private Vector2? _roadWreckFoot;

    // Lay out once with the road. A camera orbit, the bearer's walk home and
    // removal of the gather node must all leave the same axle on the ground.
    private Vector2? RoadWreckFoot(TownSpatialView spatial)
    {
        if ((!_searchPartyOut && !_spentWreck.HasValue) || (_searchSite?.Feet ?? _spentWreck) is not { } site)
            return null;
        var (along, across) = spatial.SearchAxes;
        var bearer = site + new Vector2(-23, -6);
        var approach = site + Vector2.Down * 14;
        // The grips extend farther than the tailboard. Keep the open bed
        // facing the initial view even if the cart has to lie on the left.
        ReadOnlySpan<int> ends = along.X >= 0 ? [36, -43] : [-43, 36];
        ReadOnlySpan<int> depths = [-4, 12, -18, 24, -28, 35, -38];
        ReadOnlySpan<Vector2> footprint = [new(0, 0), new(0, -6), new(-11, 6), new(10, 6),
            new(-4, 14), new(19, 4)];
        foreach (int depth in depths)
        foreach (int end in ends)
        {
            var centre = site + along * end + across * depth;
            bool clear = true;
            foreach (var part in footprint)
            {
                var at = centre + along * part.X + across * part.Y;
                // Leave both walks from the road open, including the return.
                bool blocksWalk = at.Y < site.Y && at.X > bearer.X - 11 && at.X < site.X + 11;
                if (blocksWalk || at.DistanceSquaredTo(site) < 14 * 14 || at.DistanceSquaredTo(bearer) < 15 * 15
                    || at.DistanceSquaredTo(approach) < 15 * 15 || NearRoad(at, 10)
                    || !DryWayGround(at) || CrowdsFord(at) || !spatial.LevelWreckGround(centre, at))
                {
                    clear = false;
                    break;
                }
            }
            if (clear) return centre;
        }
        return null;
    }

    private bool StageRoadWreck(TownSpatialView spatial)
    {
        bool spent = _spentWreck.HasValue;
        var wreck = _searchPartyOut || spent ? _roadWreckFoot : null;
        spatial.ShowSearchLights(_searchLights, _searchSite?.Feet ?? _spentWreck, spent, wreck);
        if (wreck == null) return false;
        spatial.ShowFieldWreck(wreck, spatial.SearchAxes.Along, salvage: !spent);
        return true;
    }
}
