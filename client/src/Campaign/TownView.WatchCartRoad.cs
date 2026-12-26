using Godot;

namespace Hanul.Client.Campaign;

public partial class TownView
{
    private sealed class WatchCartRoad
    {
        private const float Shafts = 18f;
        private readonly record struct Pose(float Distance, Vector2 Feet, Vector2 Heading);
        private readonly List<Pose> _poses = new();
        private int _end;
        internal float Length => _poses[_end].Distance;

        internal (Vector2 Feet, Vector2 Heading, Vector2 Puller) Sample(float distance)
        {
            int lo = 0, hi = _end;
            while (hi - lo > 1)
            {
                int mid = (lo + hi) / 2;
                if (_poses[mid].Distance < distance) lo = mid;
                else hi = mid;
            }
            var a = _poses[lo];
            var b = _poses[hi];
            float t = Math.Clamp((distance - a.Distance) / (b.Distance - a.Distance), 0f, 1f);
            var feet = a.Feet.Lerp(b.Feet, t);
            var heading = a.Heading.Lerp(b.Heading, t).Normalized();
            return (feet, heading, feet + heading * Shafts);
        }

        // Compare on the curved route. At a bend the guard may face away
        // from the player even though the rear of the cart has yet to pass.
        internal bool HasPassed(float distance, Vector2 traveller)
        {
            float nearest = float.PositiveInfinity, along = 0;
            for (int i = 0; i <= _end; i++)
            {
                float gap = _poses[i].Feet.DistanceSquaredTo(traveller);
                if (gap >= nearest) continue;
                nearest = gap;
                along = _poses[i].Distance;
            }
            return distance > along;
        }

        internal static WatchCartRoad? Trace(TownView town, Vector2[] street)
        {
            if (town._plan is not { } plan || street.Length < 3) return null;
            var road = new WatchCartRoad();
            int start = Array.FindIndex(street, Paved);
            if (start < 0 || street.Length - start < 3) return null;

            // TileCentre puts walkers' feet four pixels below the centre of
            // the stone. Centre the axle between kerbs after the gate, joining
            // successive edge midpoints with a rounded turn inside each tile.
            Vector2 Stone(int i) => i == start ? street[i] : street[i] + Vector2.Up * 4;
            var lane = new List<Vector2>((street.Length - start) * 8 + 1) { Stone(start) };
            for (int i = start; i < street.Length; i++)
            {
                if (i > start && street[i - 1].DistanceSquaredTo(street[i]) != Tile * Tile) return null;
                var a = lane[^1];
                var b = Stone(i);
                var c = i == street.Length - 1 ? b : b.Lerp(Stone(i + 1), .5f);
                for (int j = 1; j <= 8; j++)
                {
                    float t = j / 8f;
                    var p = a.Lerp(b, t).Lerp(b.Lerp(c, t), t);
                    if (!p.IsEqualApprox(lane[^1])) lane.Add(p);
                }
            }

            // The puller rounds the corner first. Intersect the road ahead
            // with a circle about the axle so the shafts stay rigid through
            // the turn. Keep the forward cursor for the next axle position.
            int hand = 1;
            for (int i = 0; i < lane.Count; i++)
            {
                var feet = lane[i];
                while (hand < lane.Count && feet.DistanceSquaredTo(lane[hand]) < Shafts * Shafts) hand++;
                if (hand == lane.Count) break;
                var from = lane[hand - 1] - feet;
                var along = lane[hand - 1].DirectionTo(lane[hand]);
                float side = from.Cross(along);
                var heading = (from + along * (MathF.Sqrt(Math.Max(0, Shafts * Shafts - side * side))
                    - from.Dot(along))).Normalized();
                var puller = feet + heading * Shafts;
                var axle = heading.Orthogonal() * 7;
                if (!Paved(feet) || !Paved(puller) || !OnStreet(feet.Lerp(puller, .5f))
                    || town.BlockedAt(feet + axle) || town.BlockedAt(feet - axle)
                    || i > 0 && heading.Dot(road._poses[^1].Heading) < .94f
                    || !Clear(feet, 16) || !Clear(puller, 12)) break;

                float distance = i == 0 ? 0 : road._poses[^1].Distance + feet.DistanceTo(lane[i - 1]);
                road._poses.Add(new(distance, feet, heading));
            }
            return road._poses.Count < 2 ? null : road;

            bool Paved(Vector2 p) => OnStreet(p) && !town.HeroBlocked(p);

            bool OnStreet(Vector2 p)
            {
                var tile = TileOf(p);
                return plan.InBounds(tile.X, tile.Y) && town._street[town.Index(tile)] && !town.BlockedAt(p);
            }

            bool Clear(Vector2 p, float gap) => !(town._deliveryAt?.DistanceTo(p) < gap
                || town._stall?.DistanceTo(p) < gap || town._board?.DistanceTo(p) < gap);
        }

        // Try the same curved road against each free patch at the counter.
        // A failed candidate leaves the previous stop intact.
        internal bool TryPark(TownView town, Vector2 depot, Vector2? stop, Vector2? receiver)
        {
            Vector2? giver = town.WatchSpeaker is not { } lead ? null
                : lead.Path.Count == 0 ? lead.Position : TileCentre(lead.Path[^1]) + lead.Jitter;
            float best = float.PositiveInfinity;
            int parked = -1;
            for (int i = _poses.Count - 1; i >= 0; i--)
            {
                var (distance, feet, heading) = _poses[i];
                var puller = feet + heading * Shafts;
                float carry = puller.DistanceTo(depot);
                if (distance < Tile || carry > Tile * 3 || town.IsTownExit(TileOf(feet))
                    || town._deliveryAt != null && town._deliveryStand == TileOf(feet)
                    || town._stall != null && (feet.DistanceTo(town._stallStep) < 16 || puller.DistanceTo(town._stallStep) < 12)
                    || !Room(giver) || !Room(stop) || !Room(receiver)
                    || !town.OpenHostLane(puller, depot, stayInside: true)) continue;
                float score = carry + Math.Abs(feet.DistanceTo(depot) - 22f) * .5f;
                if (score >= best) continue;
                best = score;
                parked = i;

                bool Room(Vector2? person) => person is not { } at || at.DistanceTo(feet) >= 16
                    && at.DistanceTo(puller) >= 12
                    && Geometry2D.GetClosestPointToSegment(at, puller, depot).DistanceTo(at) >= 9;
            }
            if (parked < 0) return false;
            _end = parked;
            return true;
        }
    }
}
