using Godot;

namespace Hanul.Client.Campaign;

/// <summary>Gives nearby settled armies space for a flag, commander and strength plaque.</summary>
internal sealed class ArmyMarkerLayout
{
    private static readonly Vector2[] Offsets =
        (from y in Enumerable.Range(-4, 9)
         from x in Enumerable.Range(-4, 9)
         where x * x + y * y <= 16
         orderby x * x + y * y, Math.Abs(y), x < 0, y < 0
         select new Vector2(x, y) * 0.5f).ToArray();

    private readonly Dictionary<Vector2I, int> _slots = new();
    private readonly List<(Vector2 Point, int Next)> _placed = new();
    private Vector2 _clearance;

    public void Reset(Vector2 clearance)
    {
        _clearance = clearance;
        _slots.Clear();
        _placed.Clear();
    }

    public Vector2 Place(Vector2 preferred, Rect2? limits = null)
    {
        // Keep even the crowded fallback inside the pin's drawable area.
        if (limits is { } frame) preferred = preferred.Clamp(frame.Position, frame.End);
        foreach (Vector2 step in Offsets)
        {
            Vector2 at = preferred + step * (_clearance + Vector2.One);
            if (limits is { } area && at != at.Clamp(area.Position, area.End)) continue;
            if (SpaceAt(at))
            {
                Occupy(at);
                return at;
            }
        }

        Occupy(preferred);
        return preferred;
    }

    private bool SpaceAt(Vector2 at)
    {
        Vector2I cell = Cell(at);
        for (int y = cell.Y - 1; y <= cell.Y + 1; y++)
        {
            for (int x = cell.X - 1; x <= cell.X + 1; x++)
            {
                if (!_slots.TryGetValue(new Vector2I(x, y), out int index))
                {
                    continue;
                }

                while (index >= 0)
                {
                    (Vector2 point, int next) = _placed[index];
                    Vector2 distance = (point - at).Abs();
                    if (distance.X < _clearance.X && distance.Y < _clearance.Y)
                    {
                        return false;
                    }

                    index = next;
                }
            }
        }

        return true;
    }

    private void Occupy(Vector2 at)
    {
        Vector2I cell = Cell(at);
        int next = _slots.GetValueOrDefault(cell, -1);
        _slots[cell] = _placed.Count;
        _placed.Add((at, next));
    }

    private Vector2I Cell(Vector2 at) =>
        new(Mathf.FloorToInt(at.X / _clearance.X), Mathf.FloorToInt(at.Y / _clearance.Y));
}
