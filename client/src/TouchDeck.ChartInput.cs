using Godot;

namespace Hanul.Client;

public partial class TouchDeck
{
    // Normalised coordinates in the upright (rotated) chart, before zooming.
    private Vector2 _chartCentre = new(.5f,.5f);
    private float _chartZoom = 1;
    private Rect2 _chartArea;
    private readonly List<(Rect2 Box, int Index)> _chartLabels = [];
    private readonly Dictionary<int, Vector2> _chartTouches = [];
    private Vector2 _chartDown;
    private bool _chartMoved;

    private static Vector2 ChartUv(Rect2 crop, Vector2 point)
    {
        Vector2 from = (point - crop.Position) / crop.Size;
        return new(1 - from.Y, from.X);
    }

    private void FrameChart(Vector2 centre, float zoom)
    {
        _chartZoom = Mathf.Clamp(zoom, 1, 5);
        Vector2 margin = Vector2.One * (.5f / _chartZoom);
        _chartCentre = centre.Clamp(margin, Vector2.One - margin);
        QueueRedraw();
    }

    private Rect2 ChartCrop(Rect2 full)
    {
        Vector2 size = full.Size / _chartZoom;
        Vector2 centre = full.Position + full.Size * new Vector2(_chartCentre.Y, 1 - _chartCentre.X);
        return new(centre - size * .5f, size);
    }

    private bool TouchChart(int id, char phase, Vector2 at)
    {
        if (_chart is not { } sheet || !_chartArea.HasArea()) return false;
        if (phase == 'd')
        {
            if (!_chartArea.HasPoint(at) || _presses.Count != 0) return false;
            if (_chartTouches.Count >= 2) return true;
            _chartMoved = _chartTouches.Count != 0;
            _chartDown = at;
            _chartTouches[id] = at;
            return true;
        }
        if (!_chartTouches.TryGetValue(id, out var previous)) return false;
        if (_chartDown.DistanceSquaredTo(at) > 64) _chartMoved = true;
        if (phase == 'm')
        {
            if (!_chartMoved) return true;
            Vector2 from = previous, to = at;
            float zoom = _chartZoom;
            if (_chartTouches.Count == 2)
            {
                var other = _chartTouches.First(pair => pair.Key != id).Value;
                zoom = Mathf.Clamp(zoom * Math.Max(10, other.DistanceTo(at)) /
                    Math.Max(10, other.DistanceTo(previous)), 1, 5);
                from = other.Lerp(previous, .5f);
                to = other.Lerp(at, .5f);
            }
            _chartTouches[id] = at;
            // Keep the same point on the terrain under the moving midpoint.
            var middle = _chartArea.GetCenter();
            FrameChart(_chartCentre + ((from - middle) / _chartZoom - (to - middle) / zoom) / _chartArea.Size, zoom);
            return true;
        }

        _chartTouches.Remove(id);
        if (phase != 'u' || _chartMoved || !_chartArea.HasPoint(at)) return true;
        foreach (var (box, index) in _chartLabels)
        {
            if (!box.HasPoint(at)) continue;
            _targetTown = index;
            QueueRedraw();
            return true;
        }
        float nearest = float.MaxValue;
        for (int i = 0; i < sheet.Towns.Length; i++)
        {
            var spot = _chartSpots[sheet.Towns[i].Id];
            if (!_chartArea.HasPoint(spot)) continue;
            float distance = spot.DistanceSquaredTo(at);
            if (distance >= nearest) continue;
            nearest = distance;
            _targetTown = i;
        }
        QueueRedraw();
        return true;
    }
}
