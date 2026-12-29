using Godot;
using Hanul.Sim.Campaign;
using Hanul.Client.Ui;
using Hanul.Sim.Content;

namespace Hanul.Client.Campaign;

/// <summary>
/// The town's mood for the day and hour: lantern strings over the streets (all of them on a festival and its eve, a
/// few in a big town on any day), a crowd and fireworks in the square on the festival night, the night watch walking
/// the streets with lanterns, an evening crowd at the tavern, and the season's weather falling over it all.
/// Presentation only; the festival calendar comes from the sim.
/// </summary>
public sealed partial class TownView
{
    private const float GarlandPole = 15f;
    private static readonly ContentId GreatFair = ContentId.Parse("core:hardship/great_fair");

    internal static readonly Color[] LanternColors = { new("#e2574c"), new("#f0c45a"), new("#ff8f4a"), new("#e2574c") };
    internal static readonly Color[] PennantColors = { new("#e2574c"), new("#62c59c"), new("#f0c45a"), new("#79b6e8"), new("#c27bd6") };
    private static readonly Color[] SparkColors = { new("#ffe59a"), new("#ff8f4a"), new("#f3b7c6"), new("#9fe0ff"), new("#b6ff9a"), new("#ffffff") };
    private static readonly Color PoleColor = new("#4a3424");
    private static readonly Color CordColor = new(0.16f, 0.11f, 0.08f, 0.9f);

    private readonly List<Garland> _garlands = new();
    private readonly List<Spark> _sparks = new();
    private readonly MapWeather _townWeather = new() { Art = FxArt.Load("weather") };
    private TownLayer? _sky;
    private TownPlan? _garlandsFor;
    private int _moodDay = -1;
    private FestivalDef? _festival;
    private bool _festivalEve;
    private float _nextBurst;
    private Rect2 _plaza;
    private Vector2I? _tavernDoor;
    private ContentId? _watchUnit;

    private enum NpcRole
    {
        Folk,
        Watch,
        Reveller,
    }

    /// <summary>True on the day of a festival the town's court keeps.</summary>
    private bool FestivalToday => _festival is not null && !_festivalEve;

    private void BuildMood()
    {
        _sky = new TownLayer(PaintSky);
        AddChild(_sky);
        MoveChild(_sky, _glow!.GetIndex() + 1);
    }

    /// <summary>Works out today's festival (or its eve) for the town's court; on a change the crowd is redrawn.</summary>
    private void UpdateMood(double delta)
    {
        CampaignWorld world = _run!.World;
        if (world.Day != _moodDay)
        {
            _moodDay = world.Day;
            FestivalDef? before = _festival;
            bool eveBefore = _festivalEve;
            (_festival, _festivalEve) = FestivalFor(world, _region, world.Day);
            _garlandsFor = null;
            if (_npcs.Count > 0 && (before != _festival || eveBefore != _festivalEve))
            {
                SpreadRevellers();
            }
        }

        if (_garlandsFor != _plan)
        {
            LayGarlands();
        }

        float hour = Hour;
        _townWeather.Update(delta, Inside ? null : SeasonOverride ?? world.CurrentSeason?.Id, hour,
            new Rect2(0, 13, Width, Height - 27), town: true);
        UpdateFireworks((float)delta, hour);
        _sky!.QueueRedraw();
    }

    /// <summary>The festival of the day the region's court keeps, or the one it keeps tomorrow (as its eve).</summary>
    private static (FestivalDef? Festival, bool Eve) FestivalFor(CampaignWorld world, int region, int day)
    {

        for (int ahead = 0; ahead < 2; ahead++)
        {
            foreach (int i in world.FestivalsOn(day + ahead))
            {
                FestivalDef def = world.FestivalDefs[i];
                if (world.KeepsFestivalHere(region, def))
                {
                    return (def, ahead > 0);
                }
            }
        }

        return (null, false);
    }

    private string FestivalNotice() => _festival is null
        ? string.Empty
        : _festivalEve
            ? Loc.F("내일 {0}", _festival.Names.Local())
            : Loc.F("오늘 {0}", _festival.Names.Local());

    // ---------------------------------------------------------------- people

    /// <summary>Adds the night watch (two, three in a walled town) to the townsfolk.</summary>
    private void AddWatch()
    {
        int watch = _plan!.Walled ? 3 : 2;
        CampaignWorld world = _run!.World;
        ContentId culture = world.RegionData(_region).Culture;
        IReadOnlyList<UnitType> ranks = world.Content.UnitsOf(culture);
        _watchUnit = (ranks.FirstOrDefault(unit => unit.Role == UnitRole.Spear)
            ?? ranks.FirstOrDefault(unit => unit.Role == UnitRole.Infantry))?.Id;
        for (int i = 0; i < watch; i++)
        {
            _npcs.Add(new Npc(-1, culture, -1) { Role = NpcRole.Watch, Indoors = true, Position = RandomStreetPoint() });
        }

        SpreadRevellers();
    }

    /// <summary>A festival day fills the square with people; on other days the revellers stay home.</summary>
    private void SpreadRevellers()
    {
        _npcs.RemoveAll(n => n.Role == NpcRole.Reveller);
        if (!FestivalToday || _festival?.Observance is { Quiet: true } || _sprites is not { FolkLooks.Count: > 0 } sprites)
        {
            return;
        }

        if (_garlandsFor != _plan)
        {
            LayGarlands();
        }
        ContentId culture = _run!.World.RegionData(_region).Culture;
        List<Vector2I> homes = HomeDoors();
        int crowd = 8 + _run.World.TownTier(_region) * 4;
        for (int i = 0; i < crowd; i++)
        {
            var folk = new Npc(-1, culture, _rng.Next(sprites.FolkLooks.Count)) { Role = NpcRole.Reveller, Position = PlazaPoint(), Wait = (float)_rng.NextDouble() * 5f };
            if (homes.Count > 0)
            {
                folk.Home = homes[_rng.Next(homes.Count)];
            }

            _npcs.Add(folk);
        }
    }

    /// <summary>Where a walker heads next: revellers keep to the square, the watch walks the whole town, and in the evening some go to the tavern.</summary>
    private Vector2I NextGoal(Npc npc)
    {
        switch (npc.Role)
        {
            case NpcRole.Reveller:
                return TileOf(PlazaPoint());
            case NpcRole.Watch:
                return TileOf(RandomStreetPoint());
        }

        float hour = Hour;
        if (ScheduledGoal(npc, hour) is { } scheduled && _plan!.InBounds(scheduled.X, scheduled.Y))
        {
            return scheduled;
        }

        if (npc.Id < 0 && hour >= 17.5f && hour < 22f && _tavernDoor is { } tavern && _rng.Next(10) < 4)
        {
            return tavern + new Vector2I(_rng.Next(-1, 2), _rng.Next(0, 2));
        }

        return TileOf(RandomStreetPoint(near: _rng.Next(3) > 0));
    }

    /// <summary>True when this walker should be off the streets now (asleep, or the watch by day).</summary>
    private bool OffDuty(Npc npc, bool night)
    {
        float hour = Hour;
        return npc.Role switch
        {
            NpcRole.Watch => !night,
            NpcRole.Reveller => hour >= 23.5f || hour < 6f,
            _ => night,
        };
    }

    private Vector2 PlazaPoint()
    {
        TownPlan plan = _plan!;
        for (int tries = 0; tries < 60; tries++)
        {
            int x = _rng.Next((int)_plaza.Position.X, (int)_plaza.End.X + 1);
            int y = _rng.Next((int)_plaza.Position.Y, (int)_plaza.End.Y + 1);
            if (plan.InBounds(x, y) && _street[y * plan.Width + x])
            {
                return TileCentre(new Vector2I(x, y)) + new Vector2(_rng.Next(-6, 7), _rng.Next(-5, 4));
            }
        }

        return TileCentre(new Vector2I(plan.CenterX, plan.CenterY));
    }

    // ---------------------------------------------------------------- lantern strings

    /// <summary>Strings lanterns along the roads: every road on a festival and its eve, every third in a big town, none in a village.</summary>
    private void LayGarlands()
    {
        _garlands.Clear();
        _garlandsFor = _plan;
        TownPlan plan = _plan!;
        FindPlaza(plan);
        _tavernDoor = null;
        FindWorkplaces();
        foreach (Placed placed in _placed)
        {
            if (placed.Venue == "tavern" && placed.Door is { } door)
            {
                _tavernDoor = new Vector2I(door.X, door.Y);
            }
        }

        bool festive = _festival is not null && _festival.Observance is not { Quiet: true };
        bool fair = _run!.World.SuffersHardship(_region, GreatFair);
        int tier = _run!.World.TownTier(_region);
        int every = festive ? 1 : tier >= 2 ? 3 : 0;
        int count = 0;

        // Along the east-west roads, a string every four tiles.
        for (int y = 0; every > 0 && y < plan.Height; y++)
        {
            int run = 0;
            for (int x = 0; x <= plan.Width; x++)
            {
                bool road = x < plan.Width && plan[x, y] == TownTile.Road;
                if (road)
                {
                    run++;
                    continue;
                }

                for (int s = x - run; s + 4 <= x; s += 5)
                {
                    if (count++ % every == 0 && !_blocked[y * plan.Width + s] && !_blocked[y * plan.Width + s + 3])
                    {
                        AddGarland(new Vector2(s * Tile + 2, y * Tile + 3), new Vector2((s + 4) * Tile - 2, y * Tile + 3), festive);
                    }
                }

                run = 0;
            }
        }

        // Across the north-south roads, from one side to the other.
        for (int x = 0; every > 0 && x < plan.Width; x++)
        {
            int run = 0;
            for (int y = 0; y <= plan.Height; y++)
            {
                bool road = y < plan.Height && plan[x, y] == TownTile.Road && (x == 0 || plan[x - 1, y] != TownTile.Road);
                if (road)
                {
                    run++;
                    continue;
                }

                for (int s = y - run + 1; s < y - 1; s += 4)
                {
                    int right = x;
                    while (right + 1 < plan.Width && plan[right + 1, s] == TownTile.Road)
                    {
                        right++;
                    }

                    if (count++ % every == 0)
                    {
                        AddGarland(new Vector2(x * Tile - 1, s * Tile + 6), new Vector2((right + 1) * Tile + 1, s * Tile + 6), festive);
                    }
                }

                run = 0;
            }
        }

        // A tall pole in the square marks local fair days and the court's festivals.
        Vector2 plaza = TileCentre(new Vector2I(plan.CenterX, plan.CenterY));
        if (festive || fair)
        {
            Vector2 centre = plaza - new Vector2(0, 4);
            Vector2 a = _plaza.Position * Tile + new Vector2(2, 4);
            Vector2 b = (_plaza.End + Vector2.One) * Tile - new Vector2(2, 2);
            foreach (Vector2 corner in new[] { a, new Vector2(b.X, a.Y), new Vector2(a.X, b.Y), b })
            {
                _garlands.Add(new Garland(centre, corner, true, 30f, GarlandPole));
            }
        }
        // Leave a clear aisle in front of the counter, including on festival nights.
        if (_stall is { } stall)
            _garlands.RemoveAll(g => Geometry2D.GetClosestPointToSegment(stall, g.From, g.To).DistanceTo(stall) < 18f
                || Geometry2D.GetClosestPointToSegment(_stallStep, g.From, g.To).DistanceTo(_stallStep) < 14f);
        if (_spatial is { } view)
        {
            PresentSpatialGarlands(view);
        }
    }

    private void PresentSpatialGarlands(TownSpatialView view)
    {
        TownPlan plan = _plan!;
        bool festive = _festival is not null && _festival.Observance is not { Quiet: true };
        bool fair = _run!.World.SuffersHardship(_region, GreatFair);
        view.PresentLocalGarlands(_garlands, TileCentre(new Vector2I(plan.CenterX, plan.CenterY)), festive || fair);
    }

    private void AddGarland(Vector2 from, Vector2 to, bool festive)
    {
        if (from.DistanceTo(to) >= 12f)
        {
            _garlands.Add(new Garland(from, to, festive, GarlandPole, GarlandPole));
        }
    }

    /// <summary>The square's bounds in tiles: the plaza tiles joined to the centre (or a small patch round it).</summary>
    private void FindPlaza(TownPlan plan)
    {
        int minX = plan.CenterX;
        int maxX = plan.CenterX;
        int minY = plan.CenterY;
        int maxY = plan.CenterY;
        for (int y = Math.Max(0, plan.CenterY - 8); y <= Math.Min(plan.Height - 1, plan.CenterY + 8); y++)
        {
            for (int x = Math.Max(0, plan.CenterX - 10); x <= Math.Min(plan.Width - 1, plan.CenterX + 10); x++)
            {
                if (plan[x, y] == TownTile.Plaza)
                {
                    minX = Math.Min(minX, x);
                    maxX = Math.Max(maxX, x);
                    minY = Math.Min(minY, y);
                    maxY = Math.Max(maxY, y);
                }
            }
        }

        if (maxX - minX < 2)
        {
            minX = plan.CenterX - 2;
            maxX = plan.CenterX + 2;
        }

        if (maxY - minY < 2)
        {
            minY = plan.CenterY - 1;
            maxY = plan.CenterY + 1;
        }

        _plaza = new Rect2(minX, minY, maxX - minX, maxY - minY);
    }

    /// <summary>Points along a sagging cord between two pole tops.</summary>
    private static Vector2 CordAt(Garland g, float t)
    {
        Vector2 a = g.From - new Vector2(0, g.RiseFrom);
        Vector2 b = g.To - new Vector2(0, g.RiseTo);
        float sag = Math.Min(7f, a.DistanceTo(b) * 0.09f);
        return a.Lerp(b, t) + new Vector2(0, sag * 4f * t * (1f - t));
    }

    private void PaintGarlands(Node2D canvas, Rect2 view)
    {
        bool night = Daylight.IsNight(Hour);
        foreach (Garland g in _garlands)
        {
            if (!view.HasPoint(g.From) && !view.HasPoint(g.To))
            {
                continue;
            }

            canvas.DrawLine(g.From, g.From - new Vector2(0, g.RiseFrom + 1), PoleColor, 1.5f);
            canvas.DrawLine(g.To, g.To - new Vector2(0, g.RiseTo + 1), PoleColor, 1.5f);
            int steps = Math.Max(4, (int)(g.From.DistanceTo(g.To) / 4f));
            Vector2 last = CordAt(g, 0);
            for (int i = 1; i <= steps; i++)
            {
                Vector2 p = CordAt(g, i / (float)steps);
                canvas.DrawLine(last, p, CordColor, 1f);
                last = p;
            }

            int lanterns = Math.Max(2, (int)(g.From.DistanceTo(g.To) / 9f));
            for (int i = 1; i < lanterns; i++)
            {
                float t = i / (float)lanterns;
                Vector2 p = CordAt(g, t);
                float sway = Mathf.Sin(_time * 1.6f + p.X * 0.3f) * 0.6f;
                if (g.Festive && i % 2 == 0)
                {
                    // Pennants between the lanterns.
                    Color pennant = PennantColors[(i / 2 + (int)p.X) % PennantColors.Length];
                    canvas.DrawColoredPolygon(new[] { p + new Vector2(-2, 0), p + new Vector2(2, 0), p + new Vector2(sway, 4) }, pennant);
                    continue;
                }

                Color lantern = LanternColors[(i + (int)g.From.Y) % LanternColors.Length];
                if (night)
                {
                    lantern = lantern.Lightened(0.35f);
                }

                var body = new Rect2(p.X - 1.5f + sway, p.Y + 1, 3, 4);
                canvas.DrawRect(body, lantern);
                canvas.DrawRect(new Rect2(body.Position.X, body.Position.Y - 0.5f, 3, 1), new Color(0.2f, 0.12f, 0.08f));
                canvas.DrawRect(new Rect2(body.Position.X + 0.5f, body.Position.Y + 1, 1, 2), new Color(1f, 0.95f, 0.75f, night ? 0.9f : 0.35f));
            }
        }
    }

    private void PaintGarlandGlow(Node2D canvas, Rect2 view, float strength)
    {
        foreach (Garland g in _garlands)
        {
            if (!view.HasPoint(g.From) && !view.HasPoint(g.To))
            {
                continue;
            }

            int lanterns = Math.Max(2, (int)(g.From.DistanceTo(g.To) / 9f));
            for (int i = 1; i < lanterns; i++)
            {
                if (g.Festive && i % 2 == 0)
                {
                    continue;
                }

                Vector2 p = VisualPoint(CordAt(g, i / (float)lanterns), new Vector2(0, 3));
                float r = 7f * (1f + 0.08f * Mathf.Sin(_time * 3f + p.X));
                Color c = LanternColors[(i + (int)g.From.Y) % LanternColors.Length];
                canvas.DrawTextureRect(_glowTexture!, new Rect2(p - new Vector2(r, r), new Vector2(r * 2, r * 2)), false, new Color(c.R, c.G * 0.85f, c.B * 0.6f, 0.38f * strength));
            }
        }

        // The spatial batch carries both the lamp and its depth-tested glow.
        if (SpatialActive) return;
        foreach (Npc npc in _npcs)
        {
            if (npc.Role == NpcRole.Watch && !npc.Indoors && view.HasPoint(npc.Position))
            {
                Vector2 at = WatchLantern(npc, WatchFacesLeft(npc));
                float r = 16f * (1f + 0.07f * Mathf.Sin(_time * 5f + at.X));
                canvas.DrawTextureRect(_glowTexture!, new Rect2(at - new Vector2(r, r), new Vector2(r * 2, r * 2)), false, new Color(1f, 0.78f, 0.42f, 0.42f * strength));
            }
        }
    }

    private bool WatchFacesLeft(Npc npc) => SpatialActive
        ? npc.ProjectFacing(_spatial!.FieldDirection(npc.Heading)).Left
        : npc.FaceLeft;

    private Vector2 WatchLantern(Npc npc, bool left) =>
        VisualPoint(npc.Position, new Vector2(left ? -6 : 6, -8 + Mathf.Sin(npc.Walked * 0.35f) * 0.8f));

    /// <summary>The lantern a watchman carries on a pole, drawn in front of them.</summary>
    private void DrawWatchLantern(Node2D canvas, Npc npc)
    {
        bool left = WatchFacesLeft(npc);
        Vector2 at = WatchLantern(npc, left);
        if (npc.CarriesNewsLight)
        {
            // A jade paper lamp and a red cord distinguish a bedside messenger from the night patrol.
            float sway = Mathf.Sin(npc.Walked * 0.32f);
            at += new Vector2(sway, -3f);
            float radius = 15f + Mathf.Sin(_time * 4f + npc.Id);
            canvas.DrawTextureRect(WorldLight.Glow, new Rect2(at - Vector2.One * radius, Vector2.One * (radius * 2f)),
                false, new Color(0.33f, 1f, 0.85f, 0.72f));
            canvas.DrawLine(at + new Vector2(left ? 4 : -4, 7), at - new Vector2(0, 3), PoleColor, 1f);
            canvas.DrawLine(at + new Vector2(0, 2), at + new Vector2(sway, 6), new Color("#ee7243"), 1f);
            canvas.DrawRect(new Rect2(at - new Vector2(1.5f, 3f), new Vector2(3, 6)), new Color("#804927"));
            canvas.DrawRect(new Rect2(at - Vector2.One * 2, Vector2.One * 4), new Color("#45efd3"));
            canvas.DrawRect(new Rect2(at - Vector2.One, Vector2.One * 2), new Color("#fffedb"));
            return;
        }
        canvas.DrawLine(at + new Vector2(left ? 3 : -3, 6), at - new Vector2(0, 2), PoleColor, 1f);
        canvas.DrawRect(new Rect2(at.X - 1.5f, at.Y - 1, 3, 4), new Color("#ffd27a"));
        canvas.DrawRect(new Rect2(at.X - 1.5f, at.Y - 1.5f, 3, 1), new Color(0.2f, 0.12f, 0.08f));
    }

    // ---------------------------------------------------------------- fireworks

    private void UpdateFireworks(float delta, float hour)
    {
        bool show = FestivalToday && _festival?.Observance is not { Quiet: true } && !Inside && (hour >= 19.5f || hour < 0.5f);
        if (show)
        {
            _nextBurst -= delta;
            if (_nextBurst <= 0)
            {
                _nextBurst = 0.5f + (float)_rng.NextDouble() * 1.1f;
                Vector2 centre = (_plaza.Position + _plaza.Size / 2f) * Tile;
                Vector2 from = centre + new Vector2(_rng.Next(-60, 61), 6);

                // Burst above the square but inside the view, so the show is seen from the square itself.
                float top = Math.Max(centre.Y - 60 - _rng.Next(0, 35), _camera.Y + 36f / _zoom);
                float rise = Math.Max(0.35f, (from.Y - top) / 110f);
                _sparks.Add(new Spark { P = from, V = new Vector2(_rng.Next(-8, 9), -110f), Life = rise, Color = SparkColors[_rng.Next(SparkColors.Length)], Rocket = true });
            }
        }

        for (int i = _sparks.Count - 1; i >= 0; i--)
        {
            Spark s = _sparks[i];
            s.Life -= delta;
            if (s.Life <= 0)
            {
                _sparks.RemoveAt(i);
                if (s.Rocket)
                {
                    Burst(s.P, s.Color);
                }

                continue;
            }

            s.V = s.Rocket ? s.V : s.V * (1f - delta * 1.6f) + new Vector2(0, 14f * delta);
            s.P += s.V * delta;
            _sparks[i] = s;
        }
    }

    /// <summary>A rocket at the top of its climb opens into a ring of sparks.</summary>
    private void Burst(Vector2 at, Color color)
    {
        int n = 22 + _rng.Next(14);
        float speed = 38f + (float)_rng.NextDouble() * 22f;
        Color second = SparkColors[_rng.Next(SparkColors.Length)];
        for (int i = 0; i < n; i++)
        {
            float angle = Mathf.Tau * i / n + (float)_rng.NextDouble() * 0.2f;
            _sparks.Add(new Spark { P = at, V = new Vector2(Mathf.Cos(angle), Mathf.Sin(angle)) * speed * (0.75f + (float)_rng.NextDouble() * 0.4f), Life = 1.3f, Color = i % 3 == 0 ? second : color });
        }

        if (_hero.DistanceTo(at) < 260)
        {
            GameAudio.Play("drop_002", -26f, 120, 0.3f);
        }
    }

    private void PaintSparks(Node2D canvas, bool glow)
    {
        foreach (Spark s in _sparks)
        {
            Vector2 at = VisualPoint(s.P);
            if (s.Rocket)
            {
                if (glow)
                {
                    canvas.DrawTextureRect(_glowTexture!, new Rect2(at - new Vector2(3, 3), new Vector2(6, 6)), false, new Color(1f, 0.8f, 0.5f, 0.5f));
                }
                else
                {
                    canvas.DrawLine(at, VisualPoint(s.P - s.V * 0.06f), new Color(1f, 0.85f, 0.6f, 0.7f), 1f);
                }

                continue;
            }

            float a = Mathf.Clamp(s.Life / 1.3f, 0f, 1f);
            if (glow)
            {
                // Packed sparks at the moment of the burst would add up to a white blot; let the glow come in as they spread.
                float spread = Mathf.Clamp((1.3f - s.Life) * 5f, 0f, 1f);
                float r = 3f + 3f * a;
                canvas.DrawTextureRect(_glowTexture!, new Rect2(at - new Vector2(r, r), new Vector2(r * 2, r * 2)), false, new Color(s.Color, 0.3f * a * spread));
            }
            else
            {
                canvas.DrawRect(new Rect2(at - new Vector2(0.75f, 0.75f), new Vector2(1.5f, 1.5f)), new Color(s.Color, a));
                canvas.DrawLine(at, VisualPoint(s.P - s.V * 0.05f), new Color(s.Color, a * 0.5f), 1f);
            }
        }
    }

    // ---------------------------------------------------------------- weather

    private void PaintSky(Node2D canvas)
    {
        if (!Active || Inside || _run is null)
        {
            return;
        }

        _squareCall = _tradeCall = default;
        _townWeather.Draw(canvas);
        PaintDrift(canvas);
        if (_streetSpeaker != null)
        {
            PaintStreetReply(canvas);
            return;
        }
        PaintSpots(canvas);
        PaintLantern(canvas);
        if (!PaintGuardGreeting(canvas))
        {
            PaintBubbles(canvas);
            PaintRoadCall(canvas);
            PaintSquareCall(canvas);
            RefreshPointerCaption();
        }
    }

    internal readonly record struct Garland(Vector2 From, Vector2 To, bool Festive, float RiseFrom, float RiseTo);

    private struct Spark
    {
        public Vector2 P;
        public Vector2 V;
        public float Life;
        public Color Color;
        public bool Rocket;
    }
}
