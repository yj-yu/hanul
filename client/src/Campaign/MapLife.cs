using Godot;
using Hanul.Shared.Presentation;
using Hanul.Sim.Campaign;
using Hanul.Sim.Content;

namespace Hanul.Client.Campaign;

/// <summary>
/// The ambient life of the campaign map: caravans on the roads, merchantmen on the sea lanes, smoke over the towns
/// and flocks of birds with their shadows. Presentation only (its randomness never touches the simulation); every
/// piece lives in fitted-map coordinates, is culled against the view and drawn as a handful of pixels, so a
/// 300-region world costs a few hundred rects a frame at most.
/// </summary>
public sealed class MapLife
{
    // Use the same discovery mask as the 3D roofs, roads and forests.
    internal IReadOnlyList<bool>? KnownRegions { get; set; }
    private bool Known(int region) => KnownRegions == null || KnownRegions[region];

    private const int MaxCaravans = 40;
    private const int MaxShips = 50;
    private const int FlockCount = 7;

    private static readonly Color Ink = new("#2b2117");
    private static readonly Color Cart = new("#8a5a34");
    private static readonly Color CartLight = new("#c89a5e");
    private static readonly Color Ox = new("#5b4636");
    private static readonly Color OxLight = new("#917356");
    private static readonly Color GroundShadow = new(0.12f, 0.10f, 0.17f, 0.26f);
    private static readonly Color Lantern = new("#ffdc8a");
    private static readonly Color Hull = new("#6b4428");
    private static readonly Color Sail = new("#efe8d6");
    private static readonly Color SailShade = new("#c9c0aa");
    private static readonly Color Wake = new(0.86f, 0.94f, 0.96f, 0.75f);
    private static readonly Color Bird = new("#2a2a30");
    private static readonly Color BirdShadow = new(0f, 0f, 0.05f, 0.22f);

    private struct Traveller
    {
        public int Link;
        public bool Back;
        public float T;
        public float Seconds;
        public int Look;
    }

    private struct Flock
    {
        public Vector2 At;
        public Vector2 Velocity;
        public int Birds;
        public float Phase;
        public float Life;
    }

    private readonly Random _random = new(23);
    private readonly List<(int A, int B, Vector2? Bend)> _roads = new();
    private readonly List<(int A, int B)> _lanes = new();
    private readonly List<int> _towns = new();
    private readonly Traveller[] _caravans;
    private readonly Traveller[] _ships;
    private readonly Flock[] _flocks = new Flock[FlockCount];
    private float _time;

    /// <param name="world">The campaign, for its links, ports and towns.</param>
    /// <param name="roadBends">Map-unit control point of each painted road's curve, keyed by the two region indices (lower first), so a caravan follows the road drawn on the picture.</param>
    /// <summary>The painted ships; the traders fall back to plain shapes without them.</summary>
    public ShipArt? Ships { get; set; }

    public MapLife(CampaignWorld world, IReadOnlyDictionary<(int, int), Vector2>? roadBends)
    {
        ArgumentNullException.ThrowIfNull(world);
        var index = new Dictionary<ContentId, int>();
        for (int r = 0; r < world.RegionCount; r++)
        {
            index[world.RegionData(r).Id] = r;
        }

        for (int r = 0; r < world.RegionCount; r++)
        {
            Region data = world.RegionData(r);
            if (!data.IsSea)
            {
                _towns.Add(r);
            }

            foreach (RegionLink link in data.Neighbours)
            {
                if (!index.TryGetValue(link.Region, out int other) || other <= r)
                {
                    continue;
                }

                bool sea = data.IsSea || world.RegionData(other).IsSea;
                if (sea)
                {
                    _lanes.Add((r, other));
                }
                else if (link.Road)
                {
                    Vector2? bend = roadBends is not null && roadBends.TryGetValue((r, other), out Vector2 b) ? b : null;
                    _roads.Add((r, other, bend));
                }
            }
        }

        int share = GameOptions.LowGraphics ? 2 : 1;
        _caravans = new Traveller[Math.Min(MaxCaravans / share, (_roads.Count + 2) / 3 / share)];
        _ships = new Traveller[Math.Min(MaxShips / share, (_lanes.Count + 1) / 2 / share)];
        for (int i = 0; i < _caravans.Length; i++)
        {
            _caravans[i] = NewTraveller(_roads.Count, 9f, true);
        }

        for (int i = 0; i < _ships.Length; i++)
        {
            _ships[i] = NewTraveller(_lanes.Count, 6f, true);
        }

        for (int i = 0; i < FlockCount; i++)
        {
            _flocks[i].Life = -1f;
        }
    }

    /// <summary>Wind the smoke and the birds drift with, in fitted pixels a second at zoom 1.</summary>
    public Vector2 Wind { get; set; } = new(0.9f, -0.2f);

    /// <summary>Advances everything by a frame; <paramref name="viewFit"/> is the visible part of the map in fitted coordinates, where new flocks appear.</summary>
    public void Update(double delta, Rect2 viewFit)
    {
        float dt = (float)Math.Min(delta, 0.1);
        _time += dt;
        Advance(_caravans, _roads.Count, dt, 9f);
        Advance(_ships, _lanes.Count, dt, 6f);
        for (int i = 0; i < _flocks.Length; i++)
        {
            ref Flock f = ref _flocks[i];
            f.Life -= dt;
            if (f.Life <= 0f || !viewFit.Grow(viewFit.Size.X * 0.6f).HasPoint(f.At))
            {
                // a new flock crosses the view from one side
                float speed = viewFit.Size.X / (14f + (float)_random.NextDouble() * 10f);
                float angle = (float)(_random.NextDouble() * 0.8 - 0.4) + (_random.Next(2) == 0 ? 0f : Mathf.Pi);
                f.Velocity = new Vector2(MathF.Cos(angle), MathF.Sin(angle)) * speed;
                Vector2 entry = new(f.Velocity.X > 0 ? viewFit.Position.X - viewFit.Size.X * 0.2f : viewFit.End.X + viewFit.Size.X * 0.2f,
                    viewFit.Position.Y + (float)_random.NextDouble() * viewFit.Size.Y);
                f.At = entry;
                f.Birds = 3 + _random.Next(6);
                f.Phase = (float)_random.NextDouble() * 10f;
                f.Life = 40f + (float)_random.NextDouble() * 30f;
                continue;
            }

            f.At += f.Velocity * dt;
        }
    }

    /// <summary>Draws the life under the armies: caravans, ships and town smoke.</summary>
    /// <param name="screen">Fitted coordinates to screen pixels.</param>
    /// <param name="regionFit">Each region's fitted position.</param>
    /// <param name="view">The map frame on screen.</param>
    /// <param name="unit">Screen pixels per map unit at the current zoom.</param>
    /// <param name="night">Whether the lamps are lit (smoke fades, ships show a lantern).</param>
    public void DrawGround(CanvasItem canvas, Func<Vector2, Vector2> screen, Vector2[] regionFit, Vector2[] projectedRegions, Rect2 view, float unit, bool night)
    {
        if (unit >= 0.3f)
        {
            for (int i = 0; i < _caravans.Length; i++)
            {
                Traveller c = _caravans[i];
                (int a, int b, Vector2? bend) = _roads[c.Link];
                if (!Known(a) || !Known(b)) continue;
                float t = c.Back ? 1f - c.T : c.T;
                Vector2 fit = OnRoad(regionFit[a], regionFit[b], bend, t);
                Vector2 p = screen(fit).Round();
                if (!view.HasPoint(p))
                {
                    continue;
                }

                // Pixel snapping is only for drawing; it must not reverse the caravan on slow or near-vertical roads.
                (float earlier, float later) = CaravanFacing.SampleWindow(t);
                float earlierX = screen(OnRoad(regionFit[a], regionFit[b], bend, earlier)).X;
                float laterX = screen(OnRoad(regionFit[a], regionFit[b], bend, later)).X;
                DrawCaravan(canvas, p, CaravanFacing.FacesLeft(earlierX, laterX, c.Back), c.Look, night, _time);
            }

            DrawSmoke(canvas, projectedRegions, view, night);
        }

        if (unit >= 0.12f)
        {
            for (int i = 0; i < _ships.Length; i++)
            {
                Traveller s = _ships[i];
                (int a, int b) = _lanes[s.Link];
                if (!Known(a) || !Known(b)) continue;
                float t = s.Back ? 1f - s.T : s.T;
                Vector2 p = screen(regionFit[a].Lerp(regionFit[b], t)).Round();
                if (!view.HasPoint(p))
                {
                    continue;
                }

                bool left = (regionFit[b].X - regionFit[a].X) * (s.Back ? -1 : 1) < 0;
                if (Ships is not null && unit >= 0.3f)
                {
                    // A painted trader of one of the three builds, plain canvas sails, a stern lamp at night.
                    float seconds = _time + i * 0.41f;
                    float bob = MathF.Sin(seconds * 2.4f + s.Look) > 0.3f ? -1f : 0f;
                    for (int w = 1; w <= 3; w++)
                    {
                        canvas.DrawRect(new Rect2(p.X - (left ? -1 : 1) * (7 + w * 2), p.Y + (w % 2), 2, 1), new Color(Wake, Wake.A * (1f - w / 4f)));
                    }

                    Ships.Draw(canvas, "trader", ShipArt.Families[s.Look % ShipArt.Families.Length], p + new Vector2(0, 3 + bob), Sail, left, seconds);
                    if (night)
                    {
                        canvas.DrawRect(new Rect2(p.X + (left ? 6 : -7), p.Y - 2 + bob, 1, 1), new Color(1f, 0.85f, 0.45f));
                    }
                }
                else
                {
                    DrawShip(canvas, p, left, s.Look, night, unit >= 0.3f);
                }
            }
        }
    }

    /// <summary>Draws the birds above everything on the ground, their shadows on the land below them.</summary>
    public void DrawSky(CanvasItem canvas, Func<Vector2, Vector2> screen, Rect2 view, float unit, bool night)
    {
        if (night || unit < 0.12f)
        {
            return;
        }

        int visibleFlocks = GameOptions.LowGraphics ? Math.Min(3, _flocks.Length) : _flocks.Length;
        for (int i = 0; i < visibleFlocks; i++)
        {
            Flock f = _flocks[i];
            if (f.Life <= 0f)
            {
                continue;
            }

            Vector2 lead = screen(f.At);
            float dir = f.Velocity.X >= 0 ? -1f : 1f;
            for (int k = 0; k < f.Birds; k++)
            {
                // a loose V behind the leader
                int rank = (k + 1) / 2;
                float side = k % 2 == 0 ? 1f : -1f;
                Vector2 at = lead + new Vector2(dir * rank * 5f, side * rank * 3f)
                    + new Vector2(MathF.Sin(_time * 1.3f + k), MathF.Cos(_time * 1.1f + k * 2f)) * 1.2f;
                at = at.Round();
                if (!view.HasPoint(at))
                {
                    continue;
                }

                bool up = MathF.Sin(_time * 9f + f.Phase + k * 0.9f) > 0f;
                Vector2 shadow = at + new Vector2(7, 12);
                if (view.HasPoint(shadow))
                {
                    canvas.DrawRect(new Rect2(shadow.X - 1, shadow.Y, 3, 1), BirdShadow);
                }

                if (up)
                {
                    canvas.DrawRect(new Rect2(at.X - 2, at.Y - 1, 1, 1), Bird);
                    canvas.DrawRect(new Rect2(at.X + 2, at.Y - 1, 1, 1), Bird);
                    canvas.DrawRect(new Rect2(at.X - 1, at.Y, 3, 1), Bird);
                }
                else
                {
                    canvas.DrawRect(new Rect2(at.X - 2, at.Y, 5, 1), Bird);
                    canvas.DrawRect(new Rect2(at.X, at.Y + 1, 1, 1), Bird);
                }
            }
        }
    }

    private Traveller NewTraveller(int links, float pace, bool anywhere) => new()
    {
        Link = links > 0 ? _random.Next(links) : 0,
        Back = _random.Next(2) == 0,
        T = anywhere ? (float)_random.NextDouble() : 0f,
        Seconds = pace * (0.8f + (float)_random.NextDouble() * 0.5f),
        Look = _random.Next(4),
    };

    private void Advance(Traveller[] travellers, int links, float dt, float pace)
    {
        if (links == 0)
        {
            return;
        }

        for (int i = 0; i < travellers.Length; i++)
        {
            ref Traveller t = ref travellers[i];
            // one leg, town to town or harbour to open sea, takes a few dozen seconds
            t.T += dt / (t.Seconds * 6f);
            if (t.T >= 1f)
            {
                t = NewTraveller(links, pace, false);
            }
        }
    }

    private static Vector2 OnRoad(Vector2 a, Vector2 b, Vector2? bend, float t)
    {
        if (bend is not { } m)
        {
            return a.Lerp(b, t);
        }

        float u = 1f - t;
        return (u * u * a) + (2f * u * t * m) + (t * t * b);
    }

    private static void DrawCaravan(CanvasItem canvas, Vector2 p, bool left, int look, bool night, float seconds)
    {
        float phase = seconds * 7f + look * 1.7f;
        float step = MathF.Sin(phase) >= 0f ? 1f : -1f;
        float bob = MathF.Cos(phase * 2f) > 0.55f ? -1f : 0f;
        // Draw in local coordinates facing right, then mirror the complete silhouette.
        void Pixel(float x, float y, float w, float h, Color ink)
        {
            float px = left ? -x - w + 1f : x;
            canvas.DrawRect(new Rect2(p.X + px, p.Y + y, w, h), ink);
        }

        Pixel(-7, 1, 15, 1, GroundShadow);
        Pixel(-5, 2, 11, 1, GroundShadow);
        // Rounded canvas cover, wooden chassis and alternating wheel spokes.
        Pixel(-6, -4, 7, 4, Ink);
        Pixel(-5, -5, 5, 1, Ink);
        Pixel(-5, -4, 5, 2, look % 2 == 0 ? CartLight : Sail);
        Pixel(-5, -4, 2, 1, Sail);
        Pixel(-5, -2, 5, 1, Cart);
        Pixel(-6, -1, 8, 1, CartLight);
        Pixel(-5, 0, 2, 2, Ink);
        Pixel(-1, 0, 2, 2, Ink);
        Pixel(-5 + (step > 0 ? 1 : 0), 0, 1, 1, CartLight);
        Pixel(-1 + (step > 0 ? 0 : 1), 0, 1, 1, CartLight);
        // Harness, ox silhouette, a lit shoulder, horns and moving feet.
        Pixel(1, -2, 3, 1, Cart);
        Pixel(3, -3 + bob, 4, 3, Ink);
        Pixel(4, -3 + bob, 2, 2, OxLight);
        Pixel(4, -1 + bob, 2, 1, Ox);
        Pixel(7, -4 + bob, 2, 2, Ox);
        Pixel(7, -5 + bob, 1, 1, SailShade);
        Pixel(8, -3 + bob, 1, 1, Ink);
        Pixel(3 + step, 0, 1, 1, Ox);
        Pixel(6 - step, 0, 1, 1, Ox);
        if (night)
        {
            Pixel(1, -4, 1, 1, Lantern);
            Pixel(0, -4, 3, 1, new Color(Lantern, 0.18f));
            Pixel(1, -4, 1, 1, Lantern);
        }
    }

    private static void DrawShip(CanvasItem canvas, Vector2 p, bool left, int look, bool night, bool detailed)
    {
        float s = left ? -1f : 1f;
        float bob = MathF.Sin((float)Time.GetTicksMsec() / 420f + look * 1.7f) > 0.3f ? -1f : 0f;
        // the wake trails behind, the hull rides the swell, the sail catches the light
        for (int w = 1; w <= (detailed ? 4 : 2); w++)
        {
            var c = new Color(Wake, Wake.A * (1f - w / 5f));
            canvas.DrawRect(new Rect2(p.X - s * (3 + w * 2), p.Y + (w % 2 == 0 ? 0 : 1), 2, 1), c);
        }

        if (!detailed)
        {
            canvas.DrawRect(new Rect2(p.X - 1, p.Y - 1 + bob, 3, 2), Sail);
            canvas.DrawRect(new Rect2(p.X - 1, p.Y + 1 + bob, 3, 1), Hull);
            return;
        }

        canvas.DrawRect(new Rect2(p.X - 3, p.Y + bob, 7, 2), Hull);
        canvas.DrawRect(new Rect2(p.X + s * 3, p.Y - 1 + bob, 1, 1), Hull);
        canvas.DrawRect(new Rect2(p.X, p.Y - 5 + bob, 1, 5), Ink);
        canvas.DrawRect(new Rect2(p.X - 2, p.Y - 5 + bob, 2, 4), Sail);
        canvas.DrawRect(new Rect2(p.X + 1, p.Y - 4 + bob, 2, 3), look % 3 == 0 ? SailShade : Sail);
        if (night)
        {
            canvas.DrawRect(new Rect2(p.X - s * 3, p.Y - 1 + bob, 1, 1), new Color(1f, 0.85f, 0.45f));
        }
    }

    private void DrawSmoke(CanvasItem canvas, Vector2[] projectedRegions, Rect2 view, bool night)
    {
        float alpha = night ? 0.25f : 0.45f;
        for (int i = 0; i < _towns.Count; i++)
        {
            int r = _towns[i];
            if (!Known(r)) continue;
            Vector2 town = projectedRegions[r];
            if (!view.Grow(-4).HasPoint(town))
            {
                continue;
            }

            for (int k = 0; k < 3; k++)
            {
                // three puffs climb, drift downwind and thin out over four seconds, staggered
                float age = ((_time * 0.25f) + (k / 3f) + (r * 0.137f)) % 1f;
                Vector2 chimney = town + new Vector2(((r * 7) % 9) - 4, -7);
                Vector2 at = chimney + new Vector2(Wind.X * age * 10f, -age * 14f + Wind.Y * age * 4f);
                at = at.Round();
                float size = 1f + MathF.Floor(age * 3f);
                var c = new Color(0.86f, 0.85f, 0.82f, alpha * (1f - age));
                canvas.DrawRect(new Rect2(at.X, at.Y, size, size), c);
            }
        }
    }
}
