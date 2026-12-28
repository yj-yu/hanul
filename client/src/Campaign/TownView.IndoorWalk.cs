using Godot;

namespace Hanul.Client.Campaign;

public partial class TownView
{
    private const int RoomPathStep = 4;
    private const float RoomPathClearance = 1f;
    private const float RoomShortcutClearance = 3f;
    private const float KeeperReach = 26f;

    internal const int RoomPrintLimit = 32;

    private int RoomFootsteps(Span<(Vector2 At, Vector2 Ahead)> prints, TownSpatialView? view = null)
    {
        if (_walkPath.Count == 0) return 0;
        bool leaving = _walkPath[^1].Y > RoomHeight;
        if (!leaving && !_steppingIn && !WalkingHomeToRest && !_pendingKeeper.HasValue && _walkingToBench == null)
            return 0;

        // The first or last segment crosses the sill. Each tread has a
        // fixed centre and a different height, unlike the boards inside.
        int stairs = 0;
        if (view != null && (leaving || _hero.Y > RoomHeight))
        {
            int i = leaving ? _walkPath.Count - 1 : 0;
            stairs = view.StepPrints(prints, i > 0 ? _walkPath[i - 1] : _hero, _walkPath[i]);
            prints = prints[stairs..];
            if (prints.IsEmpty) return stairs;
        }

        // Work backwards from the destination so prints stay put on
        // bends. On a winding route retain the ones nearest the walker.
        float offset = 1f;
        int count = 0;
        for (int i = _walkPath.Count - 1; i >= 0; i--)
        {
            Vector2 end = _walkPath[i];
            Vector2 start = i > 0 ? _walkPath[i - 1] : _hero;
            float length = end.DistanceTo(start);
            if (length < .01f) continue;
            Vector2 ahead = (end - start) / length;
            for (; offset < length; offset += 8f)
            {
                if (i == 0 && length - offset < 6f) break;
                Vector2 at = end - ahead * offset + ahead.Orthogonal() * (count % 2 == 0 ? 1.55f : -1.55f);
                if (at.Y > RoomHeight - 2f) continue;
                prints[count % prints.Length] = (at, ahead);
                count++;
            }
            offset -= length;
        }
        return stairs + Math.Min(count, prints.Length);
    }

    private void PaintRoomFootsteps(Node2D canvas)
    {
        Span<(Vector2 At, Vector2 Ahead)> prints = stackalloc (Vector2, Vector2)[RoomPrintLimit];
        int count = RoomFootsteps(prints);
        for (int i = 0; i < count; i++)
        {
            var (at, ahead) = prints[i];
            canvas.DrawLine(at - ahead * 2f, at + ahead * 2f, new Color("#ffdc89"), 2f);
        }
    }

    private bool KeeperInReach(Vector2 at) => _hero.DistanceSquaredTo(at) < KeeperReach * KeeperReach;

    private Vector2? KeeperAtPointer(Vector2 pointer)
    {
        if (InsideHome)
        {
            // The quilt lies along the floor, unlike a standing character.
            Vector2 distance = (ToWorld(pointer) - _keeper).Abs();
            return distance.X <= 12f && distance.Y <= 9f ? _keeper : null;
        }
        if (OverKeeper(pointer, _keeper))
        {
            return _keeper;
        }
        return _secondKeeper is { } other && OverKeeper(pointer, other) ? other : null;
    }

    private bool OverKeeper(Vector2 pointer, Vector2 at)
    {
        var room = CameraView;
        float scale = room is null ? PersonScale : RoomPersonScale;
        Vector2 size = Vector2.One * (TownActorAtlasSize * scale);
        Vector2 offset = PersonSpriteOffset * scale;
        Vector2 pixel;
        if (room is not null)
        {
            if (!room.TrySpritePixel(pointer, at, size, offset, out pixel, out _))
            {
                return false;
            }
        }
        else
        {
            pixel = ToWorld(pointer) - at + size * 0.5f - offset;
        }
        return pixel.X >= 9f * scale && pixel.X <= 31f * scale
            && pixel.Y >= 4f * scale && pixel.Y <= size.Y;
    }

    private static Vector2 RoomExitPoint => new(RoomWidth / 2f, RoomHeight);

    private bool RoomExitInReach => !_steppingIn && !NearKeeper && _fixture < 0
        && (_hero.Y >= RoomHeight || _hero.DistanceSquaredTo(RoomExitPoint) <= Tile * Tile);

    // The two-argument checks arbitrate with a worker or a load. A roof
    // beyond the room never takes precedence over one of those actions.
    private bool RoomExitAtPointer(Vector2 pointer, Vector2 ground) =>
        RoomExitAtPointer(pointer, ground, out _, includeNeighbour: false);

    private bool RoomExitAtPointer(Vector2 pointer, Vector2 ground, out DoorTurn turn, bool includeNeighbour = true)
    {
        turn = default;
        if (RoomExitInReach && TownActionBounds() is { } caption && caption.HasPoint(pointer)) return true;
        Vector2 offset = ground - RoomExitPoint;
        if (CameraView is not { } room)
            return offset.Y is >= -5f and <= 2f && Math.Abs(offset.X) < Tile;

        if (TryWindowResident(pointer, out var person) && TryMarketPoint(person.Position, out var feet))
        {
            turn = new DoorTurn(room.LaneStepAt(feet.X - RoomExitPoint.X), Resident: person);
            return true;
        }
        if (_courtBoard.HasValue && room.HitsStreetBoard(pointer))
        {
            turn = new DoorTurn(0, Board: true);
            return true;
        }
        if (_laneStall is { } stall && (room.HitsFoodStall(pointer) || room.AtMarketLanding(pointer)))
        {
            turn = new DoorTurn(room.LaneStepAt(stall.X - RoomExitPoint.X), Stall: true);
            return true;
        }
        if (room.TryWindowWatchPoint(pointer, out var post))
        {
            turn = new DoorTurn(room.LaneStepAt(post.X - RoomExitPoint.X));
            return true;
        }
        if (offset.Y >= -5f && room.OnRoomSteps(pointer, out float side))
        {
            turn = new DoorTurn(room.LaneStepAt(side));
            return true;
        }
        if (!includeNeighbour || PickNeighbour(room, pointer) is not { } destination) return false;
        turn = new DoorTurn(0, Neighbour: destination);
        return true;
    }

    private bool KeeperOfferAtPointer(Vector2 pointer) =>
        ShouldOfferRoomKeeper && TownActionBounds() is { } caption && caption.HasPoint(pointer);

    private void WalkToRoomClick(Vector2 pointer, Vector2 ground)
    {
        if (KeeperOfferAtPointer(pointer))
        {
            WalkToRoomKeeper();
            return;
        }
        bool exit = RoomExitAtPointer(pointer, ground, out DoorTurn turn);
        Vector2? keeper = exit ? null : KeeperAtPointer(pointer);
        var floor = new Rect2(0f, RoomWall, RoomWidth, RoomHeight - RoomWall);
        if (keeper is null && !exit && !floor.HasPoint(ground))
        {
            return;
        }

        ClearWalk();
        if (exit)
        {
            if (!WalkDownSteps()) return;
            // A blocked floor click may settle for the nearest tile. A
            // second destination requires the actual threshold instead.
            if ((turn.Neighbour != null || turn.Board || turn.Stall) && _hero.Y < RoomHeight
                && (_walkPath.Count < 2 || _walkPath[^2] != RoomExitPoint)) ClearWalk();
            else _exitCrossing = turn;
        }
        else WalkInsideTo(ground, keeper);
    }

    private bool WalkToRoomKeeper()
    {
        ClearWalk();
        // Search once for both counters. A nearby counter behind a row of tables
        // can be a longer walk than the other one. A direct click still names just one.
        return WalkInsideTo(_keeper, _keeper, _secondKeeper);
    }

    private bool WalkInsideTo(Vector2 goal, Vector2? keeper, Vector2? alternative = null)
    {
        if (alternative is { } second && KeeperInReach(second))
        {
            keeper = second;
        }
        if (keeper is { } counter && KeeperInReach(counter))
        {
            _nearKeeperFeet = counter;
            TalkToKeeper();
            return true;
        }
        if (keeper is null)
        {
            goal = new Vector2(Mathf.Clamp(goal.X, 8f, RoomWidth - 8f),
                Mathf.Clamp(goal.Y, RoomWall + 6f, RoomHeight));
            if (RoomSegmentOpen(_hero, goal))
            {
                _walkPath.Add(goal);
                return true;
            }
        }

        int columns = (int)RoomWidth / RoomPathStep + 1;
        int rows = ((int)RoomHeight - RoomWall) / RoomPathStep + 1;
        var previous = new int[columns * rows];
        Array.Fill(previous, -1);
        var frontier = new Queue<int>();
        int startX = Mathf.RoundToInt(_hero.X / RoomPathStep);
        // From the steps, seed the search at the sill, still checking
        // the full segment from the actual feet through the doorway.
        int startY = Math.Min(rows - 1, Mathf.RoundToInt((_hero.Y - RoomWall) / RoomPathStep));
        for (int y = Math.Max(0, startY - 1); y <= Math.Min(rows - 1, startY + 1); y++)
        {
            for (int x = Math.Max(0, startX - 1); x <= Math.Min(columns - 1, startX + 1); x++)
            {
                Vector2 point = At(x, y);
                if (!RoomBlocked(point, RoomPathClearance) && RoomSegmentOpen(_hero, point))
                {
                    int i = y * columns + x;
                    previous[i] = -2;
                    frontier.Enqueue(i);
                }
            }
        }

        int nearest = -1;
        float distance = float.PositiveInfinity;
        bool exact = false;
        while (frontier.TryDequeue(out int i))
        {
            Vector2 at = At(i % columns, i / columns);
            float gap = at.DistanceSquaredTo(keeper ?? goal);
            // WalkStep consumes waypoints within two pixels. Leave that much
            // margin so Arrive can still reach the counter on the last step.
            const float talkRadiusSquared = (KeeperReach - 2f) * (KeeperReach - 2f);
            if (keeper is not null && gap < talkRadiusSquared)
            {
                nearest = i;
                break;
            }
            if (alternative is { } other && at.DistanceSquaredTo(other) < talkRadiusSquared)
            {
                keeper = other;
                nearest = i;
                break;
            }
            if (keeper is null && gap <= 32f && RoomSegmentOpen(at, goal))
            {
                nearest = i;
                exact = true;
                break;
            }
            if (keeper is null && gap < distance)
            {
                nearest = i;
                distance = gap;
            }

            foreach ((int dx, int dy) in Steps)
            {
                int x = i % columns + dx;
                int y = i / columns + dy;
                if ((uint)x >= (uint)columns || (uint)y >= (uint)rows)
                {
                    continue;
                }
                int next = y * columns + x;
                if (previous[next] == -1 && RoomSegmentOpen(at, At(x, y), RoomPathClearance))
                {
                    previous[next] = i;
                    frontier.Enqueue(next);
                }
            }
        }

        if (nearest < 0)
        {
            return false;
        }
        for (int i = nearest; i >= 0; i = previous[i])
        {
            _walkPath.Add(At(i % columns, i / columns));
        }
        _walkPath.Reverse();
        if (exact)
        {
            _walkPath.Add(goal);
        }
        SmoothRoomPath();
        _pendingKeeper = keeper;
        return true;

        static Vector2 At(int x, int y) => new(x * RoomPathStep, RoomWall + y * RoomPathStep);
    }

    private void SmoothRoomPath()
    {
        // Leave extra room for the axis-separated movement steps around the furniture.
        Vector2 from = _hero;
        int kept = 0;
        for (int next = 1; next < _walkPath.Count; next++)
        {
            if (RoomSegmentOpen(from, _walkPath[next], RoomShortcutClearance))
            {
                continue;
            }

            from = _walkPath[next - 1];
            _walkPath[kept++] = from;
        }

        _walkPath[kept++] = _walkPath[^1];
        _walkPath.RemoveRange(kept, _walkPath.Count - kept);
    }

    private bool RoomSegmentOpen(Vector2 from, Vector2 to, float clearance = 0f)
    {
        int steps = Math.Max(1, Mathf.CeilToInt(from.DistanceTo(to) * 0.5f));
        for (int step = 1; step <= steps; step++)
        {
            if (RoomBlocked(from.Lerp(to, (float)step / steps), clearance))
            {
                return false;
            }
        }
        return true;
    }
}
