using Godot;
using Hanul.Sim.Campaign;
using Hanul.Sim.Content;

namespace Hanul.Client.Campaign;

/// <summary>
/// What the war and the years leave on the land: towns that spread new houses as they develop, roads worn pale by
/// the armies that marched them, scorched fields where battles were fought and towns burning after they fall.
/// Presentation only, read from the world and its events; marks fade with game time and are not saved.
/// </summary>
public sealed class MapMarks
{
    // Use the same discovery mask as the 3D roofs, roads and forests.
    internal IReadOnlyList<bool>? KnownRegions { get; set; }
    internal IReadOnlyList<float>? TownSpacing { get; set; }
    private bool Known(int region) => KnownRegions == null || KnownRegions[region];

    private const int ScarDays = 40;
    private const int BurnDays = 3;
    private const int MaxScars = 160;

    private static readonly Color Wall = new("#d8cdb4");
    private static readonly Color WallShade = new("#a89c84");
    private static readonly Color Roof = new("#7a3e2c");
    private static readonly Color RoofLight = new("#9c5a3a");
    private static readonly Color Scorch = new("#2e2620");
    private static readonly Color Ash = new("#5d544a");
    private static readonly Color Trodden = new("#7d6040");

    private readonly CampaignWorld _world;
    private readonly List<(int A, int B, Vector2? Bend)> _roads = new();
    private readonly Dictionary<(int, int), int> _roadIndex = new();
    private readonly float[] _wear;
    private readonly List<(int Region, int Tick, int Seed, bool Burn)> _scars = new();
    private int[]? _sampleGrowth;

    public MapMarks(CampaignWorld world, IReadOnlyDictionary<(int, int), Vector2>? roadBends)
    {
        ArgumentNullException.ThrowIfNull(world);
        _world = world;
        for (int r = 0; r < world.RegionCount; r++)
        {
            Region data = world.RegionData(r);
            foreach (RegionLink link in data.Neighbours)
            {
                if (!link.Road || !world.TryGetRegionIndex(link.Region, out int other) || other <= r)
                {
                    continue;
                }

                Vector2? bend = roadBends is not null && roadBends.TryGetValue((r, other), out Vector2 b) ? b : null;
                _roadIndex[(r, other)] = _roads.Count;
                _roads.Add((r, other, bend));
            }
        }

        _wear = new float[_roads.Count];
    }

    /// <summary>Wears the roads under marching armies, by game ticks run this frame.</summary>
    public void Update(int ticksRun)
    {
        if (ticksRun <= 0)
        {
            return;
        }

        IReadOnlyList<Army> armies = _world.Armies;
        for (int i = 0; i < armies.Count; i++)
        {
            Army army = armies[i];
            if (!army.IsAlive || army.Node >= 0 || army.EdgeFrom < 0 || army.EdgeTo < 0)
            {
                continue;
            }

            var key = (Math.Min(army.EdgeFrom, army.EdgeTo), Math.Max(army.EdgeFrom, army.EdgeTo));
            if (_roadIndex.TryGetValue(key, out int road))
            {
                // a big host wears a road faster; a day's march of a full army is a visible step
                _wear[road] += ticksRun * Math.Max(20, army.Strength) / (float)(CampaignWorld.TicksPerDay * 200);
            }
        }
    }

    /// <summary>Takes the battles fought and the towns taken from this frame's events.</summary>
    public void Note(IReadOnlyList<CampaignEvent> events)
    {
        ArgumentNullException.ThrowIfNull(events);
        for (int i = 0; i < events.Count; i++)
        {
            CampaignEvent e = events[i];
            bool battle = e.Kind == CampaignEventKind.BattleResolved;
            bool fallen = e.Kind == CampaignEventKind.RegionCaptured;
            if ((!battle && !fallen) || e.Region < 0 || _world.IsSea(e.Region))
            {
                continue;
            }

            _scars.Add((e.Region, e.Tick, (e.ArmyA * 7919) ^ (e.Tick * 31) ^ e.Region, fallen));
        }

        int day = CampaignWorld.TicksPerDay;
        _scars.RemoveAll(s => _world.Tick - s.Tick > (s.Burn ? BurnDays : ScarDays) * day);
        if (_scars.Count > MaxScars)
        {
            _scars.RemoveRange(0, _scars.Count - MaxScars);
        }
    }

    /// <summary>Writes a few years of war and growth on the land at once, for screenshots: worn roads, grown towns, old fields, a town afire.</summary>
    public void Sample()
    {
        var rng = new Random(5);
        for (int i = 0; i < _wear.Length; i++)
        {
            _wear[i] = (float)(rng.NextDouble() * rng.NextDouble() * 12.0);
        }

        _sampleGrowth = new int[_world.RegionCount];
        for (int r = 0; r < _sampleGrowth.Length; r++)
        {
            _sampleGrowth[r] = rng.Next(9);
        }

        int tick = _world.Tick;
        for (int r = 0, placed = 0; r < _world.RegionCount && placed < 60; r++)
        {
            if (!_world.IsSea(r) && rng.Next(3) > 0)
            {
                bool burn = placed % 3 == 0;
                _scars.Add((r, tick - rng.Next((burn ? BurnDays : ScarDays) * CampaignWorld.TicksPerDay / 2), rng.Next(), burn));
                placed++;
            }
        }
    }

    /// <summary>Draws worn roads and battle scars under the towns and armies.</summary>
    public void DrawGround(CanvasItem canvas, Func<Vector2, Vector2> screen, Vector2[] regionFit, Vector2[] projectedRegions, Rect2 view, float unit)
    {
        if (unit < 0.3f)
        {
            return;
        }

        float px = Pixel(unit);
        DrawWear(canvas, screen, regionFit, projectedRegions, view, px);
        int day = CampaignWorld.TicksPerDay;
        foreach ((int region, int tick, int seed, bool burn) in _scars)
        {
            if (!Known(region)) continue;
            Vector2 town = projectedRegions[region];
            if (!view.Grow(20).HasPoint(town))
            {
                continue;
            }

            float age = (_world.Tick - tick) / (float)((burn ? BurnDays : ScarDays) * day);
            if (!burn)
            {
                DrawScar(canvas, town + Offset(seed, 14f * px), seed, 1f - age, px);
            }
        }
    }

    /// <summary>Draws the fires over towns that have just fallen, above the town icons.</summary>
    public void DrawFires(CanvasItem canvas, Vector2[] projectedRegions, Rect2 view, float unit)
    {
        if (unit < 0.3f)
        {
            return;
        }

        float time = (float)Time.GetTicksMsec() / 1000f;
        int day = CampaignWorld.TicksPerDay;
        foreach ((int region, int tick, int seed, bool burn) in _scars)
        {
            if (!Known(region)) continue;
            Vector2 town = projectedRegions[region];
            if (!burn || !view.Grow(20).HasPoint(town))
            {
                continue;
            }

            DrawFire(canvas, town, seed, 1f - ((_world.Tick - tick) / (float)(BurnDays * day)), time, Pixel(unit));
        }
    }

    /// <summary>Draws the new houses a developed town has spread round its walls.</summary>
    public void DrawTowns(CanvasItem canvas, Vector2[] projectedRegions, Rect2 view, float unit)
    {
        if (unit < 0.6f)
        {
            return;
        }

        Rect2 bounds = view.Grow(30);
        for (int r = 0; r < _world.RegionCount; r++)
        {
            if (!Known(r)) continue;
            Vector2 town = projectedRegions[r];
            if (!bounds.HasPoint(town) || _world.IsSea(r))
            {
                continue;
            }

            int houses = Math.Min(12, _world.RealmOf(r).Development - 1 + (_sampleGrowth?[r] ?? 0));
            // Leave the lane between neighbouring walls clear at atlas scale.
            if (TownSpacing != null && TownSpacing[r] * unit < 48f)
                houses = Math.Min(houses, (int)((TownSpacing[r] * unit - 26f) * .35f));
            if (houses <= 0)
            {
                continue;
            }

            float px = Pixel(unit);
            float spread = 7f * px;
            for (int k = 0; k < houses; k++)
            {
                // a sunflower spiral round the walls: the first houses hug the town, later ones push outward
                float angle = (k * 2.399f) + (r * 0.7f);
                float dist = spread + (MathF.Sqrt(k + 1) * 2.4f * px);
                Vector2 at = (town + new Vector2(MathF.Cos(angle) * dist, MathF.Sin(angle) * dist * 0.7f)).Round();
                bool big = (k + r) % 3 == 0;
                int w = big ? 4 : 3;
                Px(canvas, at, -1, 2, w + 1, 1, px, new Color(0f, 0f, 0f, 0.25f));
                Px(canvas, at, -1, 0, w, 2, px, (k & 1) == 0 ? Wall : WallShade);
                Px(canvas, at, -1, -1, w, 1, px, (k + r) % 2 == 0 ? Roof : RoofLight);
                Px(canvas, at, w - 2, 1, 1, 1, px, new Color(0.2f, 0.15f, 0.12f));
            }
        }
    }

    private void DrawWear(CanvasItem canvas, Func<Vector2, Vector2> screen, Vector2[] regionFit, Vector2[] projectedRegions, Rect2 view, float px)
    {
        for (int i = 0; i < _roads.Count; i++)
        {
            float wear = 1f - MathF.Exp(-_wear[i] / 3f);
            if (wear < 0.08f)
            {
                continue;
            }

            (int a, int b, Vector2? bend) = _roads[i];
            if (!Known(a) || !Known(b)) continue;
            Vector2 pa = projectedRegions[a];
            Vector2 pb = projectedRegions[b];
            if (!view.Grow(10).Intersects(new Rect2(pa, Vector2.Zero).Expand(pb)))
            {
                continue;
            }

            int steps = Math.Clamp((int)(pa.DistanceTo(pb) / (2f * px)), 4, 600);
            var earth = new Color(Trodden, 0.6f * wear);
            float side = px * (1f + wear);
            for (int s = 1; s < steps; s++)
            {
                float t = s / (float)steps;
                Vector2 p = screen(OnRoad(regionFit[a], regionFit[b], bend, t));
                if (!view.HasPoint(p))
                {
                    continue;
                }

                // trodden earth spreads out from the road on both shoulders as more armies use it
                Vector2 along = (screen(OnRoad(regionFit[a], regionFit[b], bend, Math.Min(1f, t + 0.01f))) - p).Normalized();
                Vector2 normal = new(-along.Y, along.X);
                float jitter = ((s * 7) % 5) * 0.25f * px;
                canvas.DrawRect(new Rect2((p + (normal * (side + jitter))).Round(), new Vector2(px, px)), earth);
                if ((s & 1) == 0 || wear > 0.6f)
                {
                    canvas.DrawRect(new Rect2((p - (normal * (side + jitter))).Round(), new Vector2(px, px)), earth);
                }
            }
        }
    }

    private static Vector2 OnRoad(Vector2 a, Vector2 b, Vector2? bend, float t) => bend is { } m
        ? ((1 - t) * (1 - t) * a) + (2 * (1 - t) * t * m) + (t * t * b)
        : a.Lerp(b, t);

    private static Vector2 Offset(int seed, float radius)
    {
        float angle = (seed & 1023) / 1023f * Mathf.Tau;
        return new Vector2(MathF.Cos(angle), MathF.Sin(angle) * 0.6f) * radius;
    }

    /// <summary>Screen pixels per mark pixel: marks grow with the zoom so they keep to the picture's texel size.</summary>
    private static float Pixel(float unit) => Math.Clamp(MathF.Round(unit / 1.4f), 1f, 6f);

    private static void Px(CanvasItem canvas, Vector2 origin, float x, float y, float w, float h, float px, Color color) =>
        canvas.DrawRect(new Rect2(MathF.Round(origin.X + (x * px)), MathF.Round(origin.Y + (y * px)), w * px, h * px), color);

    private static void DrawScar(CanvasItem canvas, Vector2 at, int seed, float strength, float px)
    {
        // trampled, burnt ground with a few craters and a broken standard, fading as the grass returns
        var trodden = new Color(Trodden, 0.55f * strength);
        var scorch = new Color(Scorch, 0.8f * strength);
        var ash = new Color(Ash, 0.8f * strength);
        var rng = new Random(seed);
        for (int y = -4; y <= 4; y++)
        {
            // a ragged oval of churned earth
            float half = MathF.Round(9f * MathF.Sqrt(1f - (y * y / 25f))) - rng.Next(2);
            float left = -half + rng.Next(2);
            Px(canvas, at, left, y, half - left, 1, px, trodden);
        }

        for (int k = 0; k < 16; k++)
        {
            int size = 1 + rng.Next(3);
            Px(canvas, at, rng.Next(-8, 8), rng.Next(-3, 4), size, size > 2 ? 2 : size, px, k % 3 == 0 ? ash : scorch);
        }

        // craters: a dark pit with a pale lip
        for (int k = 0; k < 2; k++)
        {
            float x = rng.Next(-6, 6);
            float y = rng.Next(-3, 3);
            Px(canvas, at, x, y, 2, 1, px, new Color(0.1f, 0.08f, 0.07f, 0.7f * strength));
            Px(canvas, at, x, y + 1, 2, 1, px, new Color(0.75f, 0.68f, 0.55f, 0.5f * strength));
        }

        if (strength > 0.4f)
        {
            Px(canvas, at, 2, -5, 1, 5, px, new Color("#4a3624", strength));
            Px(canvas, at, 3, -5, 2, 2, px, new Color("#8d2a22", strength));
        }
    }

    private static void DrawFire(CanvasItem canvas, Vector2 town, int seed, float strength, float time, float px)
    {
        // a dark column of smoke leaning downwind, then flames licking over the walls in front of it
        for (int k = 0; k < 8; k++)
        {
            float age = ((time * 0.3f) + (k / 8f)) % 1f;
            float size = 2f + MathF.Floor(age * 5f);
            var c = new Color(0.16f, 0.14f, 0.13f, 0.6f * (1f - age) * strength);
            Px(canvas, town, (age * 10f) - 1f - (size / 2f), -6f - (age * 22f), size, size, px, c);
        }

        // tongues of flame of uneven height leaping over the roofs, embers at their feet
        var rng = new Random(seed);
        for (int k = 0; k < 6; k++)
        {
            float x = rng.Next(-7, 6);
            float y = rng.Next(-2, 2);
            float phase = (float)rng.NextDouble() * Mathf.Tau;
            float flick = (MathF.Sin((time * (7f + k)) + phase) * 0.5f) + 0.5f;
            float h = 1 + rng.Next(3) + MathF.Round(flick * 3f * MathF.Max(0.4f, strength));
            int w = rng.Next(3) == 0 ? 2 : 1;
            Px(canvas, town, x - 1, y - 1, w + 2, 2, px, new Color(1f, 0.35f, 0.08f, 0.3f * strength));
            Px(canvas, town, x, y - h, w, h, px, new Color(1f, 0.34f + (flick * 0.3f), 0.06f, 0.95f));
            Px(canvas, town, x, y - (h * 0.5f), w, MathF.Ceiling(h * 0.4f), px, new Color(1f, 0.82f, 0.32f, 0.95f));
            Px(canvas, town, x, y - h - 1 - MathF.Round(flick * 2f), 1, 1, px, new Color(1f, 0.6f, 0.2f, 0.6f * flick));
        }
    }
}
