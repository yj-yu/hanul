using Godot;

namespace Hanul.Client.Campaign;

public partial class FieldView
{
    private const float RiverRoadClearance = 5f;

    private float RiverSide(Vector2 point) => point.X < RiverX(point.Y) ? -1f : 1f;

    private Vector2 DryRiverBank(Vector2 point, float side)
    {
        float centre = RiverX(point.Y);
        float edge = RiverHalfAt(point.Y) + RiverRoadClearance;
        if ((point.X - centre) * side < edge)
        {
            point.X = centre + side * edge;
        }
        return point;
    }

    // The outer stones carry the wheels, but a walker still needs a
    // dry footprint. Keep the click on this bank and on the same cap.
    // Only an unclaimed ground click reaches here, after all object picks.
    private Vector2 RiverFootingForClick(Vector2 at)
    {
        if (!_river || _spatial is not { Visible: true } view || !view.OnRiverRoadBed(at)
            || IsInBay(at) || !IsWater(at) || Walkable(at)) return at;

        float edge = RiverHalfAt(at.Y) + .5f;
        Vector2 foot = new(RiverX(at.Y) + RiverSide(at) * edge, at.Y);
        return view.OnRiverRoadBed(foot) && Walkable(foot) ? foot : at;
    }

    private Vector2[] RouteAcrossRiver(Vector2[] route)
    {
        float startSide = RiverSide(route[0]);
        float endSide = RiverSide(route[^1]);
        var points = new List<Vector2> { route[0] };
        int crossingIndex = -1;
        int deckStart = -1;
        if (startSide != endSide)
        {
            crossingIndex = Array.FindIndex(route, point => RiverSide(point) != startSide);
        }

        for (int i = 1; i < route.Length; i++)
        {
            if (i == crossingIndex)
            {
                Vector2 previous = route[i - 1];
                Vector2 current = route[i];
                float left = Math.Abs(previous.X - RiverX(previous.Y));
                float right = Math.Abs(current.X - RiverX(current.Y));
                float desired = Mathf.Lerp(previous.Y, current.Y, left / Mathf.Max(0.1f, left + right));
                Vector2 bridge = FindRiverCrossing(desired);
                Rect2 span = RiverBridgeAt(bridge);
                Vector2 entry = bridge + Vector2.Right * (span.Size.X * 0.5f - 0.4f) * startSide;
                Vector2 landing = bridge - Vector2.Right * (span.Size.X * 0.5f - 0.4f) * startSide;
                AddBankPath(entry, startSide);
                deckStart = points.Count - 1;
                points.Add(landing);
            }
            AddBankPath(route[i], crossingIndex < 0 || i < crossingIndex ? startSide : endSide);
        }

        if (deckStart >= 0)
        {
            EaseBankTurn(deckStart, -1, startSide);
            EaseBankTurn(deckStart + 1, 1, endSide);
        }
        return points.ToArray();

        // The stone deck reaches farther inland than DryRiverBank. A bend
        // clipped to the water can overshoot the ramp, turn back to its foot
        // and walk the same boards twice. Rejoin from dry ground on each side.
        void EaseBankTurn(int lip, int step, float side)
        {
            Vector2 edge = points[lip];
            bool doubledBack = false;
            for (int n = 1; (uint)(lip + step * n) < (uint)points.Count; n++)
            {
                Vector2 bank = points[lip + step * n];
                if (edge.DistanceSquaredTo(bank) > 36f * 36f) return;
                float run = (bank.X - edge.X) * side;
                if (run < 0f) doubledBack = true;
                if (run < 10f) continue;
                if (!doubledBack) return;

                // Approach level with the deck. Never cut across a bay, a
                // bend in the bank, or a wall to shorten the turn.
                Vector2 Join(float t) => new(Mathf.Lerp(edge.X, bank.X, t),
                    Mathf.Lerp(edge.Y, bank.Y, t * t * (2f - t)));
                Vector2 previous = edge;
                for (int i = 1; i <= n; i++)
                {
                    Vector2 next = Join(i / (float)n);
                    if (IsWater(next) || !CanWalkStraight(previous, next)) return;
                    previous = next;
                }
                for (int i = 1; i < n; i++) points[lip + step * i] = Join(i / (float)n);
                return;
            }
        }

        void AddBankPath(Vector2 goal, float side)
        {
            Vector2 from = points[^1];
            int steps = Mathf.Max(1, Mathf.CeilToInt(from.DistanceTo(goal) / 10f));
            for (int i = 1; i <= steps; i++)
            {
                points.Add(DryRiverBank(from.Lerp(goal, i / (float)steps), side));
            }
        }
    }

    private Vector2 FindRiverCrossing(float desired)
    {
        float first = Mathf.Clamp(desired, 42f, FieldHeight - 30f);
        foreach (Vector2 bridge in _bridges)
        {
            if (Math.Abs(bridge.Y - first) < 35f)
            {
                return bridge;
            }
        }

        for (int i = 0; i < 19; i++)
        {
            float y = first + ((i + 1) / 2) * (i % 2 == 0 ? 10f : -10f);
            if (y < 42f || y > FieldHeight - 30f)
            {
                continue;
            }
            Vector2 candidate = new(RiverX(y), y);
            Rect2 span = RiverBridgeAt(candidate);
            if (!IsInBay(candidate) && !_solid.Exists(block => block.Intersects(span)))
            {
                _bridges.Add(candidate);
                return candidate;
            }
        }

        Vector2 fallback = new(RiverX(first), first);
        _bridges.Add(fallback);
        return fallback;
    }
}
