using Godot;

namespace Hanul.Client.Campaign;

public partial class TownView
{
    private const int RoomPathStep = 4;
    private const float RoomPathClearance = 1f;
    private const float RoomShortcutClearance = 3f;
    private const float KeeperReach = 26f;

    private bool KeeperInReach(Vector2 at) => _hero.DistanceSquaredTo(at) < KeeperReach * KeeperReach;

    private Vector2? KeeperAtPointer(Vector2 pointer)
    {
        if (OverKeeper(pointer, _keeper))
        {
            return _keeper;
        }
        return _secondKeeper is { } other && OverKeeper(pointer, other) ? other : null;
    }

    private bool OverKeeper(Vector2 pointer, Vector2 at)
    {
        Vector2 size = Vector2.One * SpriteSize;
        Vector2 offset = PersonSpriteOffset * PersonScale;
        Vector2 pixel;
        if (CameraView is { } room)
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
        return pixel.X >= 9f * PersonScale && pixel.X <= 31f * PersonScale
            && pixel.Y >= 4f * PersonScale && pixel.Y <= SpriteSize;
    }

    private static Vector2 RoomExitPoint => new(RoomWidth / 2f, RoomHeight);

    private bool RoomExitInReach => !NearKeeper && _fixture < 0 && _hero.DistanceSquaredTo(RoomExitPoint) <= Tile * Tile;

    private bool RoomExitAtPointer(Vector2 pointer, Vector2 ground) =>
        (Math.Abs(ground.X - RoomExitPoint.X) < Tile && ground.Y >= RoomHeight - 5f && ground.Y <= RoomHeight + 2f)
        || (RoomExitInReach && TownActionBounds() is { } caption && caption.HasPoint(pointer));

    private void WalkToRoomClick(Vector2 pointer, Vector2 ground)
    {
        bool exit = RoomExitAtPointer(pointer, ground);
        Vector2? keeper = exit ? null : KeeperAtPointer(pointer);
        var floor = new Rect2(0f, RoomWall, RoomWidth, RoomHeight - RoomWall);
        if (keeper is null && !exit && !floor.HasPoint(ground))
        {
            return;
        }

        ClearWalk();
        WalkInsideTo(exit ? RoomExitPoint : ground, keeper);
    }

    private void WalkInsideTo(Vector2 goal, Vector2? keeper)
    {
        if (keeper is { } counter && KeeperInReach(counter))
        {
            _nearKeeperFeet = counter;
            TalkToKeeper();
            return;
        }
        if (keeper is null)
        {
            goal = new Vector2(Mathf.Clamp(goal.X, 8f, RoomWidth - 8f),
                Mathf.Clamp(goal.Y, RoomWall + 6f, RoomHeight));
            if (RoomSegmentOpen(_hero, goal))
            {
                _walkPath.Add(goal);
                return;
            }
        }

        int columns = (int)RoomWidth / RoomPathStep + 1;
        int rows = ((int)RoomHeight - RoomWall) / RoomPathStep + 1;
        var previous = new int[columns * rows];
        Array.Fill(previous, -1);
        var frontier = new Queue<int>();
        int startX = Mathf.RoundToInt(_hero.X / RoomPathStep);
        int startY = Mathf.RoundToInt((_hero.Y - RoomWall) / RoomPathStep);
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
            if (keeper is not null && gap < (KeeperReach - 2f) * (KeeperReach - 2f))
            {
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
            return;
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
