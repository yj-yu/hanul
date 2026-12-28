using Godot;

namespace Hanul.Client.Campaign;

public partial class FieldView
{
    private readonly record struct SortieFile(Vector2[] Route, float Length, float Delay);
    private readonly SortieFile[] _sortieFiles = new SortieFile[GatePlaces];
    private float _sortieSpan;

    // Fill close to the gate first. Walk the outermost posts out first on
    // each flank so no one has to walk through a file already at attention.
    private void LaySortieRanks()
    {
        _sortieSpan = 0f;
        int first = _rackFeet is { } rack && rack.X > _gate.X ? -1 : 1;
        var near = new List<Vector2>(GatePlaces);
        var far = new List<Vector2>(GatePlaces);
        for (int file = 0; file < 6; file++)
        for (int row = 0; row < 2; row++)
        for (int flank = 0; flank < 2 && near.Count + far.Count < GatePlaces; flank++)
        {
            int side = flank == 0 ? first : -first;
            Vector2 at = _gate + new Vector2(side * (40 + file * 16 - row * 8), 14 + row * 22);
            if (!ClearMusterFoot(at) || !ClearSortieLane(at)) continue;
            (flank == 0 ? near : far).Add(at);
        }

        for (int i = 0; i < Math.Max(near.Count, far.Count); i++)
        {
            if (i < near.Count) Add(near[near.Count - 1 - i], i * 16f);
            if (i < far.Count) Add(far[far.Count - 1 - i], i * 16f + 3f);
        }

        void Add(Vector2 at, float delay)
        {
            Vector2[] route = new Vector2[6];
            SortieLane(at, route);
            float length = 0f;
            for (int i = 1; i < route.Length; i++) length += route[i - 1].DistanceTo(route[i]);
            _sortieFiles[_musterFeet.Count] = new(route, length, delay);
            _musterFeet.Add(at);
            _sortieSpan = Mathf.Max(_sortieSpan, length + delay);
        }
    }

    // Pass behind the two lamps, then turn outside the sentries. A drying
    // rack can block a whole inner rank even when its far end looks clear.
    private void SortieLane(Vector2 at, Span<Vector2> route)
    {
        float side = Mathf.Sign(at.X - _gate.X);
        route[0] = _gate + new Vector2(12 * side, -9);
        route[1] = _gate + new Vector2(20 * side, 2);
        route[2] = _gate + new Vector2(31 * side, 2);
        route[3] = _gate + new Vector2(32 * side, 14);
        route[4] = new Vector2(route[3].X, at.Y);
        route[5] = at;
    }

    private bool ClearSortieLane(Vector2 at)
    {
        Span<Vector2> route = stackalloc Vector2[6];
        SortieLane(at, route);
        for (int i = 1; i < route.Length; i++)
        {
            Vector2 a = route[i - 1], b = route[i];
            if (!CanWalkStraight(a, b)) return false;
            if (a == b) continue;
            if (_rackFeet is { } rack && (Near(rack, 19) || Near(_salterFeet, 10))) return false;
            foreach (var light in _townLights)
                if (Near(light.Feet, 7)) return false;
            foreach (var piece in _decor)
                if (Near(piece.Feet, 8)) return false;

            bool Near(Vector2 p, float gap) =>
                Geometry2D.GetClosestPointToSegment(p, a, b).DistanceSquaredTo(p) < gap * gap;
        }
        return Walkable(route[0]);
    }

    private bool SortieStep(int slot, float progress, out Vector2 feet, out Vector2 heading, out float walked)
    {
        var file = _sortieFiles[slot];
        feet = _musterFeet[slot];
        heading = new Vector2(Mathf.Sign(_gate.X - feet.X), .4f);
        walked = Mathf.Clamp((progress - .06f) / .94f, 0f, 1f) * _sortieSpan - file.Delay;
        if (walked <= 0f) return false;
        if (walked >= file.Length) walked = 0f;
        else feet = ApproachLane(file.Route, walked, out heading);
        return true;
    }
}
