using Godot;
using Hanul.Sim.Content;

namespace Hanul.Client.Campaign;

/// <summary>Client-side surface shared by the terrain, road, actors and pointer.</summary>
internal sealed class FieldRelief
{
    private readonly Vector2[] _trail;
    private readonly Terrain _terrain;
    private readonly Func<Vector2, float>? _groundClearance;
    private float[]? _levels;
    private float[]? _seasonalClearance;
    private Vector2 _origin;
    private Vector2 _spacing;
    private int _columns;
    private int _rows;
    internal float ValleySide { get; }
    internal bool MountainPass => _trail.Length != 0;

    // Cached relief is interpolated and river carving only lowers it. The pass stays below 192:
    // its plateau is at most 51 and the uphill back rises by at most 141. The far crest sits above the gorge cut.
    internal float PointerCeiling => MountainPass ? 192f : _cachedCeiling;
    private float _cachedCeiling = 240f;
    internal readonly record struct Cairn(Vector2 Feet, float Scale, float Yaw)
    {
        internal Rect2 Footprint => new(Feet - new Vector2(7f, 4f) * Scale, new Vector2(14f, 8f) * Scale);
    }

    internal Cairn[] Cairns { get; }
    internal FieldRiverChannel? River { get; }
    internal BasaltRidge? VolcanicRidge { get; }
    internal ForestTrailBank? ForestBank { get; set; }
    internal FieldTravelBank? TravelBank { get; set; }
    internal Vector2[]? TideCauseway { get; set; }
    // The first visible station on an army road includes the whole
    // rearguard. Keep the town's shoulders under that station at either
    // end, then ease into the wilderness before the centre of the way.
    internal const float TownReach = 310f, WildReach = 540f;
    private (Terrain Left, Terrain Right, float Width)? _ends;
    internal void SetApproaches(Terrain left, Terrain right, float width) =>
        _ends = (left, right, width);

    private static bool Seasonal(Terrain terrain) => terrain is Terrain.Forest or Terrain.Mountain or Terrain.River;
    internal bool HasSeasonalGround => Seasonal(_terrain)
        || _ends is { } ends && (Seasonal(ends.Left) || Seasonal(ends.Right));

    internal FieldRelief(Terrain terrain, Vector2[] trail, float valleySide, Func<Vector2, float>? groundClearance = null,
        FieldRiverChannel? river = null, BasaltRidge? volcanicRidge = null)
    {
        _terrain = terrain;
        _trail = trail;
        ValleySide = valleySide;
        _groundClearance = groundClearance;
        River = river;
        VolcanicRidge = volcanicRidge;
        Cairns = MountainPass
            ? new[] { PlaceCairn(0.23f, 23f, 0.90f, 0.11f), PlaceCairn(0.41f, 22f, 1.25f, -0.16f),
                PlaceCairn(0.66f, 24f, 0.98f, 0.36f), PlaceCairn(0.88f, 23f, 0.77f, -0.31f) }
            : Array.Empty<Cairn>();
    }

    private Cairn PlaceCairn(float along, float shoulder, float scale, float yaw)
    {
        float x = Mathf.Lerp(_trail[0].X, _trail[^1].X, along);
        return new Cairn(new Vector2(x, TrailY(x) - ValleySide * shoulder), scale, yaw);
    }

    internal static Vector2 ContinueRoad(Vector2 end, Vector2 inside) =>
        end + (end - inside).Normalized() * 350f;

    internal float TrailY(float x)
    {
        float t = Mathf.Clamp((x - _trail[0].X) / (_trail[^1].X - _trail[0].X), 0f, 1f) * (_trail.Length - 1);
        int i = Math.Min((int)t, _trail.Length - 2);
        return Mathf.Lerp(_trail[i].Y, _trail[i + 1].Y, t - i);
    }

    internal Vector2 ValleyStreamCentre(float x) => new(x, TrailY(x) + ValleySide *
        (155f + 21f * Mathf.Sin(x * 0.013f) + 2.8f * Mathf.Sin(x * 0.047f + 0.8f)));

    internal static float ValleyStreamHalfWidth(float x) => 8.1f + 2.0f * Mathf.Sin(x * 0.032f + 0.3f)
        + 0.65f * Mathf.Sin(x * 0.079f);

    internal bool OnLedge(Vector2 at)
    {
        float across = (at.Y - TrailY(at.X)) * ValleySide;
        return across >= -51f && across <= 48f;
    }

    internal void Cache(Vector2 origin, Vector2 end, int columns, int rows)
    {
        if (MountainPass)
        {
            return;
        }

        _origin = origin;
        _spacing = (end - origin) / new Vector2(columns - 1, rows - 1);
        _columns = columns;
        _rows = rows;
        var levels = new float[columns * rows];
        float ceiling = float.NegativeInfinity;
        var seasonal = HasSeasonalGround ? new float[levels.Length] : null;
        for (int y = 0; y < rows; y++)
        {
            for (int x = 0; x < columns; x++)
            {
                int index = y * columns + x;
                levels[index] = Sample(origin + new Vector2(x, y) * _spacing, out float clearance);
                ceiling = Math.Max(ceiling, levels[index]);
                if (seasonal is not null)
                {
                    seasonal[index] = clearance;
                }
            }
        }
        _levels = levels;
        _cachedCeiling = ceiling;
        _seasonalClearance = seasonal;
    }

    internal float Height(Vector2 at) => BaseHeight(at) + (River?.Carve(at) ?? 0f);

    internal float SeasonExposure(Vector2 at)
    {
        if (!HasSeasonalGround)
        {
            return 0f;
        }
        return MountainPass
            ? Mathf.SmoothStep(29f, 64f, Mathf.Abs(at.Y - TrailY(at.X)))
            : _seasonalClearance is { } map ? Interpolate(at, map) : 0f;
    }

    private float BaseHeight(Vector2 at) =>
        _levels is { } levels ? Interpolate(at, levels) : Sample(at, out _);

    private float Interpolate(Vector2 at, float[] levels)
    {
        Vector2 cell = ((at - _origin) / _spacing).Clamp(Vector2.Zero, new Vector2(_columns - 1, _rows - 1));
        int x = Math.Min((int)cell.X, _columns - 2);
        int y = Math.Min((int)cell.Y, _rows - 2);
        int index = y * _columns + x;
        float near = Mathf.Lerp(levels[index], levels[index + 1], cell.X - x);
        float far = Mathf.Lerp(levels[index + _columns], levels[index + _columns + 1], cell.X - x);
        return Mathf.Lerp(near, far, cell.Y - y);
    }

    // Raise the bank in the terrain cache, so the pointer, feet and shadows
    // follow the stones on both approaches. Leave the shared ends at grade.
    private float TideRise(Vector2 at, ref float clearance)
    {
        if (TideCauseway is not { Length: >= 2 } lane || at.X <= lane[0].X || at.X >= lane[^1].X) return 0f;
        float t = (at.X - lane[0].X) / (lane[^1].X - lane[0].X);
        float crown = Mathf.SmoothStep(.24f, .36f, t) * (1f - Mathf.SmoothStep(.78f, .90f, t));
        float along = t * (lane.Length - 1);
        int i = Math.Min((int)along, lane.Length - 2);
        float across = Mathf.Abs(at.Y - Mathf.Lerp(lane[i].Y, lane[i + 1].Y, along - i));
        // Grade the high branch like the main road. The same cached sample
        // limits seasonal ground cover so grass cannot cut through the deck.
        float approach = Mathf.SmoothStep(.10f, .21f, t) * (1f - Mathf.SmoothStep(.88f, .99f, t));
        clearance *= Mathf.Lerp(1f, Mathf.SmoothStep(26f, 71f, across), approach);
        return 5.5f * crown * (1f - Mathf.SmoothStep(15f, 41f, across));
    }

    private float Sample(Vector2 at, out float clearance)
    {
        if (MountainPass)
        {
            clearance = 0f;
            float d = (at.Y - TrailY(at.X)) * ValleySide;
            float ridge = Mathf.Sin(at.X * 0.0105f) * 25f + Mathf.Sin(at.X * 0.022f) * 11f;
            float plateau = Mathf.Sin(at.X * 0.0035f - 0.5f) * 39f + Mathf.Sin(at.X * 0.008f) * 12f;
            float lip = 39f + Mathf.Sin(at.X * 0.031f) * 5f;
            float fracture = Mathf.Sin(at.X * 0.057f + d * 0.045f) * 7f + Mathf.Sin(at.X * 0.109f - d * 0.14f) * 3f;
            float gorge = (-125f + fracture) * Mathf.SmoothStep(lip, lip + 63f, d);
            float back = (92f + ridge + fracture * 1.3f) * Mathf.SmoothStep(45f, 146f, -d);
            float far = (101f + ridge * 2.3f) * Mathf.SmoothStep(181f, 330f, d);
            return plateau + gorge + back + far;
        }

        clearance = _groundClearance?.Invoke(at) ?? 1f;
        float localRise = (VolcanicRidge?.Elevation(at) ?? 0f) + (TravelBank?.Sample(at).Rise ?? 0f)
            + TideRise(at, ref clearance);
        if (clearance <= 0f)
        {
            return localRise;
        }

        float x = at.X;
        float y = at.Y;
        float longRidges = 0.5f + 0.5f * Mathf.Sin(x * 0.011f + Mathf.Sin(y * 0.017f));
        float hummocks = 0.5f + 0.5f * Mathf.Sin(x * 0.019f + y * 0.009f) * Mathf.Cos(y * 0.022f);
        float landscape;
        if (_ends is { } ends)
        {
            // The trail is always laid out left to right, including on
            // recall. Only grade the flanks, leaving the walkable strip,
            // banks and ford at their original elevations.
            float distance = Mathf.Min(x, ends.Width - x);
            var regional = x < ends.Width * .5f ? ends.Left : ends.Right;
            float wild = Mathf.SmoothStep(TownReach, WildReach, distance);
            landscape = wild >= 1f || regional == _terrain ? Rise(_terrain)
                : wild <= 0f ? Rise(regional) : Mathf.Lerp(Rise(regional), Rise(_terrain), wild);
            float exposure = Mathf.Lerp(Seasonal(regional) ? 1f : 0f, Seasonal(_terrain) ? 1f : 0f, wild);
            float height = landscape * clearance + localRise;
            clearance *= exposure;
            return height;
        }
        return Rise(_terrain) * clearance + localRise;

        float Rise(Terrain terrain) => terrain switch
        {
            Terrain.Mountain => 55f * Mathf.Pow(longRidges, 2.1f) + 8f * hummocks,
            // The shoulders have only 45 units to ease back into a level road.
            // Keep the hill silhouette, without lifting a wall above every bend.
            Terrain.Hills => 28f * Mathf.Pow(longRidges, 1.3f) * (0.58f + 0.42f * hummocks),
            Terrain.Desert => 52f * Mathf.Pow(0.5f + 0.5f * Mathf.Sin(y * 0.026f + x * 0.013f + 0.85f * Mathf.Sin(x * 0.017f)), 2.25f),
            Terrain.Coast => 28f * Mathf.Pow(longRidges, 1.6f) * hummocks,
            Terrain.River => 15f * Mathf.Pow(hummocks, 1.75f),
            Terrain.Forest => 25f * Mathf.Pow(hummocks, 1.7f) + (ForestBank?.Sample(at).Rise ?? 0f),
            Terrain.Jungle => 38f * Mathf.Pow(hummocks, 1.55f),
            Terrain.Steppe => 30f * (0.76f * longRidges + 0.24f * hummocks),
            _ => 19f * (0.64f * longRidges + 0.36f * hummocks),
        };
    }
}

/// <summary>The rendered riverbed uses the same centerline and banks as field movement.</summary>
internal sealed class FieldRiverChannel(Func<float, float> centre, Func<float, float> width)
{
    internal const float WaterLevel = -6.4f;
    internal const float ProfileMargin = 15f;
    internal float HalfWidthAt(float y) => width(y);

    internal static Rect2 BridgeSpan(Vector2 centre, float widthAtCentre)
    {
        // The straight stone deck overlaps the sloping banks and follows the same walkable footprint.
        Vector2 half = new(widthAtCentre + 15f, 13f);
        return new Rect2(centre - half, half * 2f);
    }

    internal float CentreAt(float y) => centre(y);

    internal static float BankRun(float y, float side) =>
        7.7f + 2.5f * Mathf.Sin(y * 0.086f + side) + 1.2f * Mathf.Cos(y * 0.16f);

    internal float Carve(Vector2 at)
    {
        float across = at.X - CentreAt(at.Y);
        float bank = Mathf.Abs(across) - HalfWidthAt(at.Y);
        float side = Mathf.Sign(across);
        float ledge = BankRun(at.Y, side);
        return bank < 0f
            ? Mathf.Lerp(-13.6f, WaterLevel, Mathf.SmoothStep(-6.2f, 0f, bank))
            : Mathf.Lerp(WaterLevel, 0f, Mathf.SmoothStep(0f, ledge, bank));
    }
}
