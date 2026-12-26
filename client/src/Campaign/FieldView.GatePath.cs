using Godot;
using Hanul.Client.Ui;

namespace Hanul.Client.Campaign;

public partial class FieldView
{
    private const float GateMinSpan = 140f;
    private const float GateMaxSpan = 410f;
    private Vector2[] _gatePath = [];
    private float[] _gateLengths = [];
    private float GateSpan { get; set; }
    private float _gateRoadSpacing = 1f;

    // Ease from courtyard spacing into the road's local X scale. Even the
    // leading scout closes at most 23 pixels over these last 100 pixels.
    private float GateFileScale(float distance) => UseSpatial
        ? Mathf.Lerp(1f, _gateRoadSpacing, Mathf.SmoothStep(GateSpan - 100f, GateSpan, distance))
        : 1f;

    // Keep the fork lit while the scouts are still leaving their muster places.
    private float GatePathPassed
    {
        get
        {
            float distance = Mathf.Max(0f, GateDistance);
            int scouts = MarchArmy is { } company ? ScoutCount(ColumnCount(company)) : 0;
            float lead = scouts > 0 ? FileGap(scouts - 1) : 0f;
            return distance + lead * GateFileScale(distance) * Mathf.SmoothStep(GateStart, 58f, distance);
        }
    }

    private bool PrepareGatePath(int destination)
    {
        GateSpan = 0f;
        int index = _exits.FindIndex(exit => exit.Region == destination && !exit.ToSea);
        if (OnWay || !_hasTown || _sea || index < 0 || index >= _roads.Count || _roads[index].Length < 2)
            return false;

        // BranchLane includes just the shared approach leading to this fork.
        // Keep the road itself intact for other travellers and the terrain mesh.
        Vector2[] lane = BranchLane(index);
        if (!Walkable(lane[0])) return false;
        var points = new List<Vector2>(lane.Length) { lane[0] };
        var lengths = new List<float>(lane.Length) { 0f };
        // Keep extra road beyond our scouts for the receding standard.
        // A fixed reserve keeps the join stable on a paused reload.
        const float pathLength = GateMaxSpan + 210f;
        for (int i = 1; i < lane.Length && lengths[^1] < pathLength; i++)
        {
            Vector2 start = points[^1];
            Vector2 end = start.MoveToward(lane[i], pathLength - lengths[^1]);
            float length = start.DistanceTo(end);
            if (length < .01f) continue;
            // Do not discard a whole long segment if just its tip reaches
            // a bay. The centreline is checked once, down to a walking step.
            int steps = Mathf.CeilToInt(length);
            int safe = 0;
            while (safe < steps && Walkable(start.Lerp(end, (safe + 1f) / steps))) safe++;
            if (safe == 0) break;
            if (safe < steps) end = start.Lerp(end, (float)safe / steps);
            points.Add(end);
            lengths.Add(lengths[^1] + start.DistanceTo(end));
            if (safe < steps) break;
        }

        // A short southern road can reach the shore before the usual handoff.
        // Keep the entire vanguard on the lane even on the last regional tick.
        float room = lengths[^1] - FileGap(ScoutCount(ColumnLimit) - 1);
        if (room < GateMinSpan) return false;
        _gatePath = points.ToArray();
        _gateLengths = lengths.ToArray();
        // Leave a short stretch of visible road beyond the leading file.
        // A bridge can be marched across, but never cut away under the flag.
        GateSpan = Mathf.Clamp(lengths[^1] - 155f, GateMinSpan, GateMaxSpan);
        while (_bridges.Count > 0 && GateSpan >= GateMinSpan && OnSpan(GateFeet(GateSpan)))
            GateSpan -= 4f;
        if (GateSpan < GateMinSpan) return false;

        // The field stretches ground Y by 1 / sin(45°). Sample the final
        // tangent once, so a bend never pulls a file backwards as it moves.
        GatePoint(GateSpan, out var tangent);
        _gateRoadSpacing = 1f / Mathf.Sqrt(1f + tangent.Y * tangent.Y);
        return true;

        bool OnSpan(Vector2 at)
        {
            foreach (Vector2 bridge in _bridges)
                if (RiverBridgeAt(bridge).Grow(8f).HasPoint(at)) return true;
            return false;
        }
    }

    private Vector2 GateFeet(float arc)
    {
        int end = Array.BinarySearch(_gateLengths, arc);
        if (end >= 0) return _gatePath[end];
        end = ~end;
        float length = _gateLengths[end] - _gateLengths[end - 1];
        return _gatePath[end - 1].Lerp(_gatePath[end], (arc - _gateLengths[end - 1]) / length);
    }

    private Vector2 GatePoint(float distance, out Vector2 heading)
    {
        float arc = Mathf.Clamp(distance, 0f, _gateLengths[^1]);
        // Turn along one file's length. Only the facing is averaged, so the
        // commander's feet stay on every bend and bridge of the tested lane.
        Vector2 before = GateFeet(Mathf.Max(0f, arc - FileSpacing / 2f));
        Vector2 after = GateFeet(Mathf.Min(_gateLengths[^1], arc + FileSpacing / 2f));
        heading = before.DirectionTo(after);
        return GateFeet(arc);
    }

    // Match the spatial ribbon's fixed impressions. Only the cutoff moves
    // with the scouts, so the remaining arrows stay put through every bend.
    private void DrawGatePath()
    {
        if (!ShowOutwardPath || SpatialActive || _postcardFrame) return;
        const float spacing = 37f * TownSpatialView.StreetRibbonScale;
        float passed = GatePathPassed;
        for (float mark = spacing / 2f; mark < _gateLengths[^1] - 5f; mark += spacing)
        {
            if (mark < passed + 10f) continue;
            Vector2 tip = GatePoint(mark, out Vector2 heading) - _camera;
            Vector2 tail = tip - heading * 3f;
            Vector2 wing = heading.Orthogonal() * 4f;
            DrawLine(tail - wing, tip, UiPalette.Void, 2.6f);
            DrawLine(tail + wing, tip, UiPalette.Void, 2.6f);
            DrawLine(tail - wing, tip, UiPalette.GoldHi, 1.4f);
            DrawLine(tail + wing, tip, UiPalette.GoldHi, 1.4f);
        }
    }
}
