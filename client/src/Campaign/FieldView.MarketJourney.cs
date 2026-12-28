using Godot;

namespace Hanul.Client.Campaign;

public partial class FieldView
{
    // Use the road already under the traveller's feet. In particular a tidal
    // shortcut can run well above the ordinary road for part of the crossing.
    private bool TryRoadMarketBearer(out int from, out Vector2 feet, out Vector2 heading, out float walked, out bool moving)
    {
        from = _wayFrom;
        feet = heading = default;
        walked = 0;
        moving = false;
        if (_directions is not { Market: true } trip || _run?.Hero is not { Army: < 0 } hero
            || trip.From != from || trip.To != _wayTo || hero.Id != trip.Hero || hero.TravelTo != trip.To
            || _wayRoad.Length < 2 || _roadDistance.Length < 2 || _resuming || OnContact || InCustody
            || HaltedOnWay(_run.World, hero) || _run.World.RoadRestUntil(hero) != null) return false;

        float t = (_hero.X - _wayRoad[0].X) / (_wayRoad[^1].X - _wayRoad[0].X);
        float station = RoadDistance(_reverseFord ? 1f - t : t);
        walked = Mathf.Min(station + 47f, _roadDistance[^1]);
        if (!ColumnPosition(walked, 0, out feet, out heading, shoulder: 0f)) return false;
        if (_tideFork != null)
        {
            float progress = (feet.X - _wayRoad[0].X) / (_wayRoad[^1].X - _wayRoad[0].X);
            feet = WalkingPoint(progress);
            heading = WalkingPoint(progress + .005f) - WalkingPoint(progress - .005f);
        }
        moving = _moving && walked < _roadDistance[^1];
        if (!moving) heading = _hero - feet;
        return feet.DistanceSquaredTo(_hero) > 19 * 19;
    }
}
