using Godot;

namespace Hanul.Client.Campaign;

public partial class CampaignScene
{
    private readonly List<MapRegionLabels.Road> _atlasRoads = new();
    private (int Tick, int Hero, int From, string Language, int MissionStop)? _atlasQuote;
    private readonly HashSet<int> _musterRoads = new();
    private readonly Dictionary<int, string> _roadTimes = new();

    // Keep the street sign and atlas on the same departure quote. Panning and
    // zooming move the labels, but never ask the world to recalculate the fare.
    private void UpdateAtlasRoads(int here)
    {
        _atlasRoads.Clear();
        _regionLabels.MissionArrow = null;
        if (here >= 0 && _selectedArmy < 0
            && _run is { Autoplay: false, Hero: { Army: < 0 } hero } run)
        {
            int next = run.CurrentMissionTrail() is { } trail && trail.From == here ? trail.Next : -1;
            bool local = _fitScale * _zoom >= .55f;
            // A continent shows only the accepted errand. Keep the player's
            // camera untouched, including on Home and when returning to a save.
            if (!local && next < 0)
            {
                _regionLabels.SetRoads(_atlasRoads);
                return;
            }
            ProjectRegions();
            var key = (World.Tick, hero.Id, here, Loc.Language, next);
            if (_atlasQuote != key)
            {
                _atlasQuote = key;
                _roadTimes.Clear();
                run.CollectMusterRoads(here, _musterRoads);
            }

            foreach (int to in World.TravelLinksOf(here))
            {
                if ((!local && to != next) || !MapKnowsRegion(to)) continue;
                Vector2 at = _projectedRegions[to];
                Vector2 from = _projectedRegions[here];
                bool shortRoad = at.DistanceSquaredTo(from) < 40 * 40;
                if (!MapFrame.HasPoint(at) || (shortRoad && to != next)) continue;
                if (!_roadTimes.TryGetValue(to, out string? time))
                {
                    var ride = World.QuoteRoadDeparture(hero, to, initialClaim: run.AwaitingInitialClaim);
                    time = ride.HasValue ? TimeText.JourneyDuration(ride.Value.TravelTicks)
                        : _musterRoads.Contains(to) ? (Loc.IsEnglish ? "Barracks" : "군영")
                        : Loc.IsEnglish ? "Closed" : "통행 불가";
                    _roadTimes.Add(to, time);
                }
                bool seat = World.RegionData(to).Capital || _seats.Contains(to);
                var sign = new MapRegionLabels.Road(to, at, seat ? 11 : 8, run.RegionName(to), time,
                    to == next ? from : null);
                if (!sign.Mission)
                {
                    _atlasRoads.Add(sign);
                    continue;
                }

                // Reserve the next stop first. Follow the same bend as the physical
                // road, without replacing the player's own pinned itinerary.
                _atlasRoads.Insert(0, sign);
                if (local && !shortRoad && _peoplePanel?.PinnedRoad(run, hero, here) is not { Leg: >= 0 })
                {
                    Vector2 mid = Screen(MapTravelPoint(here, to, .5f));
                    Vector2 ahead = Screen(MapTravelPoint(here, to, .61f));
                    _regionLabels.MissionArrow = (to, mid, (ahead - mid).Normalized());
                }
            }
        }
        if (_selectedArmy < 0) _regionLabels.SetRoads(_atlasRoads);
    }

    private int PointedRoadTown(int here, Vector2 point)
    {
        int pin = RegionAt(point);
        // A continent-scale pin is only a few pixels wide. Once fog hides
        // unknown towns the full 16 px radius would pick a distant known road
        // under a resting pointer when the player simply presses V at the gate.
        if (_fitScale * _zoom < .3f && pin >= 0 && _projectedRegions[pin].DistanceSquaredTo(point) > 36f)
            return -1;
        if (here < 0 || !MapFrame.HasPoint(point) || _selectedArmy >= 0 ||
            _run is not { Autoplay: false, Hero: { Army: < 0 } }) return pin;

        // Read the bounds that actually survived collision placement. Discard
        // old label hits when input changes zoom before the next paint.
        if (_regionLabels.RoadAt(point, _camera, _zoom) is { } sign
            && KnownMapRoad(here, sign.Region) && sign.Point == _projectedRegions[sign.Region])
            return sign.Region;
        if (pin >= 0 || _art is null || _fitScale * _zoom < .3f) return pin;

        // Match DrawBanner's pole and cloth, plus five pixels to allow for
        // waving and for reaching the narrow outer edge of a town banner.
        foreach (int to in World.TravelLinksOf(here))
        {
            if (!MapKnowsRegion(to)) continue;
            int owner = World.Regions[to].Owner;
            if (owner < 0 || !_factionColor.ContainsKey(owner)) continue;
            Vector2 centre = _projectedRegions[to];
            if (!RegionDrawBounds.HasPoint(centre)) continue;
            bool seat = World.RegionData(to).Capital || _seats.Contains(to);
            float pole = seat ? 22 : 16;
            Vector2 offset = StandardOffset;
            float x = Mathf.Round(centre.X + 3 + 2 * _zoom) + offset.X;
            float top = Mathf.Round(centre.Y - 1 - 2 * _zoom) + offset.Y - pole;
            if (new Rect2(x, top, seat ? 13 : 9, seat ? 15 : 11).Grow(5).HasPoint(point)
                || new Rect2(x - 2, top, 5, pole).HasPoint(point)) return to;
        }
        return -1;
    }
}
