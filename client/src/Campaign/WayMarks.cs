using Godot;
using Hanul.Sim.Campaign;
using Hanul.Sim.Campaign.People;

namespace Hanul.Client.Campaign;

/// <summary>
/// The state of the ways drawn on the campaign map: highways the folk wore hard laid as stone over the wild,
/// old roads as a faint trace, closures marked across trade roads, a court's toll gates in its colours near the end it keeps, and bandit camps as tents
/// and a fire halfway along (with a gold glint while a reward stands on them). Presentation only, read live from the
/// world each frame.
/// </summary>
public sealed class WayMarks
{
    private static readonly Color Stone = new("#e2d6b8");
    private static readonly Color StoneShade = new("#8c7d62");
    private static readonly Color Faded = new(0.85f, 0.8f, 0.68f, 0.35f);
    private static readonly Color Tent = new("#9a4a32");
    private static readonly Color TentLight = new("#c9774e");
    private static readonly Color ClosureRed = new("#ae543e");
    private static readonly Color ClosureInk = new("#f5d6a8");
    private static readonly Color Pole = new("#3b2a1e");
    private static readonly Color Fire = new("#ffb03a");
    private static readonly Color Gold = new("#ffd860");

    private readonly CampaignWorld _world;
    private readonly IReadOnlyDictionary<(int, int), Vector2>? _bends;
    private readonly WayPath[] _paths;
    private readonly List<int> _nearby = new();
    private Rect2? _cachedBounds;

    private readonly record struct WayPath(bool Road, Vector2 A, Vector2 B, Vector2? Bend, Rect2 Bounds);

    public WayMarks(CampaignWorld world, IReadOnlyDictionary<(int, int), Vector2>? bends, Vector2[] regionFit)
    {
        ArgumentNullException.ThrowIfNull(world);
        _world = world;
        _bends = bends;
        _paths = new WayPath[world.Ways.Count];
        for (int i = 0; i < _paths.Length; i++)
        {
            Way way = world.Ways[i];
            Vector2 a = regionFit[way.A];
            Vector2 b = regionFit[way.B];
            Vector2? bend = BendOf(way.A, way.B);
            Rect2 bounds = new Rect2(a, Vector2.Zero).Expand(b);
            if (bend is { } control)
            {
                bounds = bounds.Expand(control);
            }

            _paths[i] = new WayPath(world.IsRoad(way.A, way.B), a, b, bend, bounds);
        }
    }

    /// <param name="canvas">Where to draw.</param>
    /// <param name="screen">Map units to screen pixels.</param>
    /// <param name="view">Screen rectangle being drawn, to skip what is off it.</param>
    /// <param name="mapView">The same view in map units, including room for the markers at its edges.</param>
    /// <param name="unit">Screen pixels per map unit at the current zoom.</param>
    /// <param name="colourOf">A court's colour, for its gates.</param>
    /// <param name="known">Regions the player can chart.</param>
    public void Draw(CanvasItem canvas, Func<Vector2, Vector2> screen, Rect2 view, Rect2 mapView, float unit,
        Func<int, Color> colourOf, Func<int, bool> known)
    {
        if (unit < 0.15f)
        {
            return;
        }

        UpdateNearbyWays(mapView);
        IReadOnlyList<Way> ways = _world.Ways;
        float px = Math.Clamp(MathF.Round(unit / 6f), 1f, 3f);
        float seconds = Time.GetTicksMsec() / 1000f;
        foreach (int i in _nearby)
        {
            Way way = ways[i];
            var (road, a, b, bend, _) = _paths[i];
            bool stone = way.Paved && !road;
            bool trace = way.OldRoad && !way.Paved && !road;
            bool gate = _world.HasActiveToll(way);
            bool hasWayMark = stone || trace || way.Camp > 0 || gate;
            bool checkClosure = road && unit >= 0.35f;
            if ((!hasWayMark && !checkClosure) || !known(way.A) || !known(way.B))
            {
                continue;
            }

            bool closed = checkClosure && _world.TradeWarClosureBetween(way.A, way.B) != WartimeTradeClosure.None;
            if (!hasWayMark && !closed)
            {
                continue;
            }

            Rect2 span = new Rect2(screen(a), Vector2.Zero).Expand(screen(b));
            if (bend is { } control)
            {
                span = span.Expand(screen(control));
            }
            if (!view.Intersects(span.Grow(24)))
            {
                continue;
            }

            if (stone || trace)
            {
                DrawSurface(canvas, screen, a, b, bend, stone, px);
            }

            if (closed)
            {
                float at = way.Camp > 0 ? 0.37f : 0.5f;
                Vector2 p = screen(OnWay(a, b, bend, at)).Round();
                float radius = Math.Min(4.5f * px, 10f);
                canvas.DrawCircle(p, radius + 1f, Pole, antialiased: true);
                canvas.DrawCircle(p, radius, ClosureRed, antialiased: true);
                canvas.DrawLine(p - Vector2.Right * radius * 0.52f, p + Vector2.Right * radius * 0.52f, ClosureInk, 1.5f, true);
            }

            if (gate)
            {
                bool nearA = _world.Regions[way.A].Owner == way.TollBy;
                Vector2 p = screen(OnWay(a, b, bend, nearA ? 0.22f : 0.78f)).Round();
                canvas.DrawSetTransform(p, 0f, new Vector2(px, px));
                DrawGate(canvas, colourOf(way.TollBy), way.Toll);
                canvas.DrawSetTransform(Vector2.Zero);
            }

            if (way.Camp > 0)
            {
                Vector2 p = screen(OnWay(a, b, bend, 0.5f)).Round();
                canvas.DrawSetTransform(p, 0f, new Vector2(px, px));
                DrawCamp(canvas, way.Camp, way.Reward > 0, seconds + i);
                canvas.DrawSetTransform(Vector2.Zero);
            }
        }
    }

    private void UpdateNearbyWays(Rect2 view)
    {
        if (_cachedBounds is { } cached && cached.Encloses(view) && cached.Size.Y <= view.Size.Y * 1.55f)
        {
            return;
        }

        // Leave room to pan without touching the route index again. Exact culling still happens in screen space.
        Rect2 bounds = view.Grow(view.Size.Y * 0.17f);
        _cachedBounds = bounds;
        _nearby.Clear();
        for (int i = 0; i < _paths.Length; i++)
        {
            if (bounds.Intersects(_paths[i].Bounds))
            {
                _nearby.Add(i);
            }
        }
    }

    internal Vector2? BendOf(int a, int b) =>
        _bends is not null && _bends.TryGetValue((Math.Min(a, b), Math.Max(a, b)), out Vector2 bend) ? bend : null;

    private static void DrawSurface(CanvasItem canvas, Func<Vector2, Vector2> screen, Vector2 a, Vector2 b, Vector2? bend, bool stone, float px)
    {
        float length = (screen(b) - screen(a)).Length() + 1f;
        int steps = Math.Clamp((int)(length / (5f * px)), 4, 160);
        float width = stone ? 2f * px : px;
        Vector2 last = screen(OnWay(a, b, bend, 0f));
        for (int s = 1; s <= steps; s++)
        {
            Vector2 next = screen(OnWay(a, b, bend, s / (float)steps));
            if (stone)
            {
                canvas.DrawLine(last, next, new Color(StoneShade, 0.78f), width + px);
                canvas.DrawLine(last, next, new Color(Stone, s % 2 == 1 ? 0.76f : 0.55f), width);
            }
            else if (s % 2 == 1)
            {
                canvas.DrawLine(last, next, Faded, width);
            }

            last = next;
        }
    }

    private static void DrawGate(CanvasItem canvas, Color court, int rate)
    {
        // two posts, a striped bar in the court's colour, one notch per step of the toll
        canvas.DrawRect(new Rect2(-5, -6, 2, 7), Pole);
        canvas.DrawRect(new Rect2(3, -6, 2, 7), Pole);
        canvas.DrawRect(new Rect2(-5, -6, 10, 2), court);
        for (int k = 0; k < rate; k++)
        {
            canvas.DrawRect(new Rect2(-3 + (k * 3), -9, 2, 2), Gold);
        }
    }

    private static void DrawCamp(CanvasItem canvas, int size, bool reward, float seconds)
    {
        int tents = Math.Clamp((size + 3) / 4, 1, 3);
        for (int t = 0; t < tents; t++)
        {
            Vector2 c = new Vector2((t - ((tents - 1) / 2f)) * 7f, (t % 2) * 2f);
            canvas.DrawColoredPolygon(new[] { c + new Vector2(-4, 2), c + new Vector2(0, -4), c + new Vector2(4, 2) }, Tent);
            canvas.DrawColoredPolygon(new[] { c + new Vector2(-1, 2), c + new Vector2(0, -4), c + new Vector2(1, 2) }, TentLight);
        }

        float flicker = 0.7f + (0.3f * MathF.Sin(seconds * 9f));
        Color fire = Fire;
        fire.A = flicker;
        canvas.DrawRect(new Rect2(-1, 3, 2, 2), fire);
        if (reward)
        {
            float bob = MathF.Sin(seconds * 3f) > 0 ? -1f : 0f;
            canvas.DrawRect(new Rect2(-1, -11 + bob, 3, 3), Gold);
            canvas.DrawRect(new Rect2(0, -10 + bob, 1, 1), Colors.White);
        }
    }

    internal static Vector2 OnWay(Vector2 a, Vector2 b, Vector2? bend, float t)
    {
        if (bend is not { } m)
        {
            return a.Lerp(b, t);
        }

        float u = 1f - t;
        return (u * u * a) + (2f * u * t * m) + (t * t * b);
    }
}
