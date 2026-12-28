using Godot;

namespace Hanul.Client.Campaign;

// Local saves name a ground point. Rounding must keep it on the same
// side of a wall or shoreline as the player's last actual step.
internal static class LocalFoot
{
    internal static Vector2I? Quantise(Vector2 feet, Func<Vector2, bool> walkable)
    {
        Vector2 scaled = feet * 16f;
        Vector2I rounded = new(Mathf.RoundToInt(scaled.X), Mathf.RoundToInt(scaled.Y));
        if (walkable((Vector2)rounded / 16f)) return rounded;

        // Rounding alone can cross a waterline or a wall. Check only the immediate subpixel neighbours.
        Vector2I? nearest = null;
        float best = float.PositiveInfinity;
        for (int y = -1; y <= 1; y++)
        for (int x = -1; x <= 1; x++)
        {
            Vector2I sample = rounded + new Vector2I(x, y);
            float gap = scaled.DistanceSquaredTo((Vector2)sample);
            if (gap >= best || !walkable((Vector2)sample / 16f)) continue;
            best = gap;
            nearest = sample;
        }
        return nearest;
    }
}
