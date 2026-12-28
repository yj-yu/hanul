using Godot;
using Hanul.Sim.Campaign;

namespace Hanul.Client.Campaign;

public partial class TownView
{
    // Sample the street once per approach. The same nearby walkers and
    // doorways matter for every point on both rings around the speaker.
    private sealed class MeetingSpace
    {
        private readonly TownView _town;
        private readonly TownSpatialView? _lens;
        private readonly Vector2 _origin, _face;
        private readonly float _turn;
        private readonly bool _onScreen;
        private readonly List<(Vector2 At, Vector2 Gap)> _people = new();
        private readonly List<Vector2> _steps = new();
        private readonly List<(Vector2 Sill, Vector2 Front)> _doors = new();
        private readonly (Vector2 At, Vector2 Gap)? _shelf;
        private const float FaceHeight = 14f;

        public MeetingSpace(TownView town, Vector2 origin, Npc? speaker)
        {
            _town = town;
            _origin = origin;
            // Never project street coordinates through a room camera or an
            // earlier town. A distant destination will soon be at the focus.
            _lens = town._arrivalPending ? null : town._spatial;
            if (_lens != null && _lens.TryProjectFieldGround(origin, out var pixel)
                && new Rect2(0, 0, Width, Height).HasPoint(pixel))
            {
                _onScreen = true;
                _face = _lens.SpriteCrown(origin, FaceHeight);
            }
            else if (_lens == null && town._spatialDetails != null)
                _turn = TownSpatialView.DefaultReliefForeground.AngleTo(Vector2.Down);

            foreach (var other in town._npcs)
            {
                if (other == speaker || other.Indoors || other.Position.DistanceSquaredTo(origin) > 64 * 64) continue;
                _people.Add((other.Position, FaceGap(other.Position)));
                if (!other.Moving || other.Path.Count == 0) continue;
                var next = TileCentre(other.Path[0]) + other.Jitter;
                _steps.Add(next);
                if (other.Path.Count > 1 && next.DistanceSquaredTo(other.Position) < 8 * 8)
                    _steps.Add(TileCentre(other.Path[1]) + other.Jitter);
            }
            foreach (var door in town._townDoors)
            {
                var sill = TileCentre(door.Door!.Value);
                if (sill.DistanceSquaredTo(origin) <= 56 * 56)
                    _doors.Add((sill, sill + DoorOutward(door) * Tile));
            }
            if (town.ReturnStackFeet is { } shelf && shelf.DistanceSquaredTo(origin) <= 64 * 64)
                _shelf = (shelf, FaceGap(shelf));
        }

        public Vector2 FaceGap(Vector2 point)
        {
            var offset = point - _origin;
            if (_lens == null) return offset.Rotated(_turn);
            return (_onScreen ? _lens.SpriteCrown(point, FaceHeight) - _face
                : _lens.FieldDirection(offset)) / _lens.ActorZoom;
        }

        // Penalise rather than forbid crowded shoulders. In a dead end the
        // only reachable place that keeps E on the speaker can still win.
        public float Obstruction(Vector2 point, Vector2 gap)
        {
            float crowd = 0f;
            foreach (var (at, face) in _people)
            {
                var delta = (gap - face).Abs();
                float overlap = Math.Min(14f - delta.X, 19f - delta.Y);
                crowd = Math.Max(crowd, Math.Max(overlap, 17f - point.DistanceTo(at)));
            }
            foreach (var step in _steps)
                crowd = Math.Max(crowd, 13f - point.DistanceTo(step));
            float cost = 2f * crowd;
            foreach (var (sill, front) in _doors)
            {
                var lane = Geometry2D.GetClosestPointToSegment(point, sill, front);
                cost += Math.Max(0f, 13f - point.DistanceTo(lane));
            }
            if (_shelf is { } shelf)
            {
                var delta = (gap - shelf.Gap).Abs();
                float overlap = Math.Min(17f - delta.X, 20f - delta.Y);
                cost += 3f * Math.Max(0f, Math.Max(overlap, 18f - point.DistanceTo(shelf.At)));
            }
            var tile = TileOf(point);
            if (_town._plan is { } plan && plan.InBounds(tile.X, tile.Y)
                && plan[tile.X, tile.Y] is TownTile.Road or TownTile.Lane or TownTile.Bridge)
                cost += Math.Max(0f, 6f - point.DistanceTo(TileCentre(tile)));
            return cost;
        }
    }
}
