using Godot;
using Hanul.Client.Ui;
using Hanul.Sim.Campaign;
using Hanul.Sim.Campaign.People;

namespace Hanul.Client.Campaign;

public partial class CampaignScene
{
    private readonly record struct SailingJourney(CampaignRun Run, int Hero, int From, int Next, int Goal,
        int Index, int Count, bool Moving, bool CanDepart, int? FamilyTown, int ReroutePerson);

    private PanelContainer? _sailingJourneyPanel;
    private Label? _sailingJourneyTitle;
    private Label? _sailingJourneyStatus;
    private Button? _sailingJourneyDepart;
    private (SailingJourney Journey, string Language)? _shownSailingJourney;

    private SailingJourney? CurrentSailingJourney()
    {
        if (_run is not { AwaitingBattle: null, Hero: { IsAlive: true, Army: < 0 } hero } run
            || CampaignOverlayOpen || CampaignHandoff.Active || _townView is { Active: true }
            || _fieldView is { Active: true, Visible: true, InteractionOpen: true })
        {
            return null;
        }

        int here = run.World.LocationOf(hero);
        if (_peoplePanel?.PinnedRoad(run, hero, here) is not { Leg: >= 0, Stops.Count: > 1 } plan)
        {
            return null;
        }
        int next = plan.Stops[plan.Leg];
        bool moving = hero.TravelTo >= 0;
        if ((!run.World.IsSea(here) && !run.World.IsSea(next)) || (moving && hero.TravelTo != next))
        {
            return null;
        }

        int goal = plan.Stops[^1];
        int? familyTown = RelocatedFamilyTown(run, hero, goal);
        int reroute = !moving && run.FamilyVisit is { } visit && familyTown is >= 0 and var town
            && run.StationaryTownOf(hero) == here && town != here && run.FamilyJourneyTicks(town) is not null
            ? visit.Person : -1;
        return new SailingJourney(run, hero.Id, here, next, goal, plan.Leg, plan.Stops.Count, moving,
            !moving && run.World.TravelObstacle(hero, next) is null, familyTown, reroute);
    }

    private static int? RelocatedFamilyTown(CampaignRun run, Character hero, int goal)
    {
        if (run.FamilyVisit is not { } visit || visit.Hero != hero.Id || visit.Region != goal
            || run.World.CharacterById(visit.Person) is not { IsAlive: true } relative)
            return null;

        int town = run.StationaryTownOf(relative);
        return town == goal ? null : town;
    }

    private void UpdateSailingJourney()
    {
        if (CurrentSailingJourney() is not { } journey)
        {
            _sailingJourneyPanel?.Hide();
            _shownSailingJourney = null;
            return;
        }

        if (_sailingJourneyPanel is null)
        {
            BuildSailingJourney();
        }

        var shown = (journey, Loc.Language);
        if (_shownSailingJourney != shown)
        {
            _shownSailingJourney = shown;
            string next = journey.Run.RegionName(journey.Next);
            string here = journey.Run.RegionName(journey.From);
            string goal = journey.Run.RegionName(journey.Goal);
            _sailingJourneyTitle!.Text = journey.FamilyTown.HasValue ? $"{Loc.T("이전 방문 경로")}, {goal}" : Loc.F("{0}까지 항해", goal);
            _sailingJourneyStatus!.Text = journey.Moving
                ? Loc.F("{0}/{1} 구간, {2} 방면", journey.Index + 1, journey.Count, next)
                : Loc.F("{0}/{1} 구간, {2}에서 대기", journey.Index + 1, journey.Count, here);
            if (journey.ReroutePerson >= 0 && journey.FamilyTown is int town)
            {
                _sailingJourneyStatus.Text = Loc.F("현재 머무는 곳은 {0}입니다.", journey.Run.RegionName(town));
            }
            else if (!journey.Moving && !journey.CanDepart)
            {
                _sailingJourneyStatus.Text += "\n" + Loc.T("지금은 출항할 수 없다.");
            }

            _sailingJourneyDepart!.Visible = journey.ReroutePerson >= 0 || journey.CanDepart;
            _sailingJourneyDepart.Text = journey.ReroutePerson >= 0 ? Loc.T("새 경로 비교") : Loc.F("{0} 방면으로 출항", next);
            _sailingJourneyDepart.TooltipText = _sailingJourneyDepart.Text;
        }

        PanelContainer panel = _sailingJourneyPanel!;
        panel.Show();
        panel.Size = new Vector2(154, panel.GetCombinedMinimumSize().Y);
        panel.Position = new Vector2(ViewWidth - panel.Size.X - 8f, 330f - panel.Size.Y);
    }

    private void BuildSailingJourney()
    {
        var panel = new PanelContainer { Name = "SailingJourney", CustomMinimumSize = new Vector2(154, 0), Visible = false };
        panel.AddThemeStyleboxOverride("panel", UiTheme.Flat(UiTheme.SurfaceRaised, UiTheme.HairlineStrong,
            UiTheme.RadiusCard, content: new[] { 7, 5, 7, 5 }));
        var body = new VBoxContainer { MouseFilter = Control.MouseFilterEnum.Ignore };
        body.AddThemeConstantOverride("separation", 3);
        _sailingJourneyTitle = JourneyLine(UiPalette.GoldHi);
        _sailingJourneyStatus = JourneyLine(UiPalette.Cream);
        _sailingJourneyDepart = Widgets.Button(string.Empty, Vector2.Zero, new Vector2(0, 17f), primary: true, small: true);
        _sailingJourneyDepart.ClipText = true;
        _sailingJourneyDepart.Pressed += () =>
        {
            if (_shownSailingJourney is not { Journey: var shown } || CurrentSailingJourney() != shown)
                return;

            if (shown.ReroutePerson >= 0 && shown.FamilyTown is int town)
            {
                _peoplePanel?.OpenRoadDestination(shown.Run, town, visitPerson: shown.ReroutePerson, changingFamilyRoute: true);
            }
            else if (shown.CanDepart)
            {
                DepartPlannedRoad(shown.Next, cliffPath: false);
            }
        };
        body.AddChild(_sailingJourneyDepart);
        panel.AddChild(body);
        _hudView!.AddChild(panel);
        _sailingJourneyPanel = panel;

        Label JourneyLine(Color ink)
        {
            Label line = Widgets.Text(string.Empty, TextStyle.Small, Vector2.Zero, color: ink);
            line.AutowrapMode = TextServer.AutowrapMode.WordSmart;
            body.AddChild(line);
            return line;
        }
    }

    private bool MapKnowsRegion(int region) =>
        _run?.Explorer is not { } explorer
        || ((uint)region < (uint)explorer.Regions.Length && explorer.Regions[region] != RegionKnowledge.Unknown);

    private Vector2 MapTravelPoint(int from, int to, float progress) =>
        WayMarks.OnWay(_regionPixels[from], _regionPixels[to], _wayMarks?.BendOf(from, to), progress);

    private float ArmyLinkProgress(Army army) => ArmyRoad.LinkProgress(World, army);

    private float HeroLinkProgress(Character hero, int from)
    {
        if (World.RecordedRoadProgress(hero) is int progress)
        {
            return progress / 1000f;
        }

        int whole = Mathf.Max(1, World.TravelTicks(from, hero.TravelTo));
        return Mathf.Clamp(1f - (hero.ArriveTick - World.Tick) / (float)whole, 0f, 1f);
    }

    private void DrawMapRouteLeg(CanvasItem canvas, int from, int to, Color light, float width, float progress, bool preview)
    {
        Vector2 a = Screen(_regionPixels[from]);
        Vector2 b = Screen(_regionPixels[to]);
        Vector2? bend = _wayMarks?.BendOf(from, to) is { } middle ? Screen(middle) : null;
        Vector2 start = WayMarks.OnWay(a, b, bend, progress);
        // End the ink at the steps, preserving the curve's true parameter
        // and the column's progress. A short road always retains a centre.
        float end = 1f;
        if (ShowArmyFigures && _gateWatch is { } gate && (gate.Region == from || gate.Region == to))
        {
            float clearance = Mathf.Min(.33f, 23f / Mathf.Max(1, a.DistanceTo(b)));
            if (gate.Region == from) progress = Mathf.Max(progress, clearance);
            else end -= clearance;
            if (progress >= end) return;
            start = WayMarks.OnWay(a, b, bend, progress);
        }
        Color shadow = new(UiPalette.Ink, preview ? 0.50f : 0.72f);
        if (bend is null && preview)
        {
            b = a.Lerp(b, end);
            canvas.DrawDashedLine(start, b, shadow, width + 2f, 5f);
            canvas.DrawDashedLine(start, b, light, width, 5f);
            return;
        }

        float length = bend is { } control ? start.DistanceTo(control) + control.DistanceTo(b) : start.DistanceTo(b);
        int segments = Math.Clamp(Mathf.CeilToInt(length / 6f), 1, 48);
        if (bend is null)
        {
            segments = 1;
        }
        for (int i = 0; i < segments; i++)
        {
            if (!preview || (i & 1) == 0)
            {
                float low = Mathf.Lerp(progress, end, i / (float)segments);
                float high = Mathf.Lerp(progress, end, (i + 1) / (float)segments);
                Vector2 p = WayMarks.OnWay(a, b, bend, low);
                Vector2 q = WayMarks.OnWay(a, b, bend, high);
                canvas.DrawLine(p, q, shadow, width + 2f);
                canvas.DrawLine(p, q, light, width);
            }
        }
    }

    private void DrawHeroTrip(CanvasItem canvas)
    {
        // Lay out the two known gates before the atlas considers ordinary
        // town names. A selected army still owns the order signs.
        _regionLabels.ReserveJourney(_personalLeg is { } leg
            ? new MapRegionLabels.Journey(_projectedRegions[leg.From], _run!.RegionName(leg.From),
                _projectedRegions[leg.To], _run.RegionName(leg.To))
            : null, _formationBoxes);
        if (DrawNewsTrail(canvas)) return;

        if (_run?.Hero is not { IsAlive: true, Army: < 0, TravelTo: >= 0 } hero)
        {
            return;
        }
        int from = World.LocationOf(hero);
        if ((uint)from < (uint)_regionPixels.Length && (uint)hero.TravelTo < (uint)_regionPixels.Length
            && MapKnowsRegion(from) && MapKnowsRegion(hero.TravelTo))
        {
            float progress = HeroLinkProgress(hero, from);
            if (_run.RoadFooting is { ReturnAfterWork: > 0 })
                DrawMapRouteLeg(canvas, hero.TravelTo, from, new Color("#63f5d3"), 2.5f, 1 - progress, preview: false);
            else
                DrawMapRouteLeg(canvas, from, hero.TravelTo, new Color(JourneyInk(hero), 0.90f), 1.5f, progress, preview: false);
            if (_fitScale * _zoom >= .55f && World.OnTideStones(hero))
                DrawMapStones(canvas, from, hero.TravelTo, progress);
        }
    }

    // Keep each stone fixed to the same curve used for walking and picking.
    // Only the raised stretch still ahead of the traveller is marked.
    private void DrawMapStones(CanvasItem canvas, int from, int to, float progress)
    {
        const float fork = FieldView.TideFork.Split, join = FieldView.TideFork.End;
        if (progress >= join) return;
        float length = MapTravelPoint(from, to, fork).DistanceTo(MapTravelPoint(from, to, join)) * _zoom;
        int count = Math.Min(12, (int)(length / 7));
        for (int i = 0; i < count; i++)
        {
            float t = Mathf.Lerp(fork, join, (i + .5f) / count);
            if (t <= progress) continue;
            Vector2 p = Screen(MapTravelPoint(from, to, t)).Round();
            canvas.DrawRect(new Rect2(p.X - 3, p.Y - 2, 6, 5), UiPalette.Ink);
            canvas.DrawRect(new Rect2(p.X - 2, p.Y - 1, 4, 3), UiPalette.GoldLo);
            canvas.DrawRect(new Rect2(p.X - 2, p.Y - 1, 4, 2), UiPalette.GoldHi);
        }
    }

    // The sprite and its click target stay at the recorded point on the
    // curve, even when the traveller is standing on the town's roof.
    private static Rect2 RoadHeroBounds(Vector2 feet) => new(feet.X - 14, feet.Y - 29, 28, 36);

    private Color JourneyInk(Character hero) => World.IsFollowingCliffDetour(hero) || TimeText.StonePath(World, hero) != null ? UiPalette.Gold
        : World.WaitingForTide(hero) ? UiPalette.Sky
        : World.OnFoxRoad(hero) ? new Color("#91eaff") : UiPalette.Jade;

    // The painted pin remains the fallback at sea and at continent scale.
    private Vector2 StandingFeet(Vector2 town) => _gateWalker?.Feet
        ?? (ShowArmyBanners ? town + Vector2.Up * 16 : town);

    private bool AtTraveller(Vector2 feet, Vector2 point) => _gateWalker is { } walker
        ? walker.Pick.HasPoint(point) || _regionLabels.OnHome(point, _camera, _zoom)
        : ShowArmyBanners ? (feet + Vector2.Up * 8).DistanceSquaredTo(point) <= 14 * 14
        : feet.DistanceSquaredTo(point) <= 36f;

    private bool DrawRoadHeroRing(CanvasItem canvas, Vector2 feet, bool riding)
    {
        if (!OnPersonalJourney() && (riding || _run is not { Autoplay: false })) return false;
        Vector2 centre = feet + Vector2.Up * 8;
        // Backlight the original walking frame. An opaque rim keeps the
        // silhouette readable against both a dark roof and a sunlit road.
        canvas.DrawCircle(centre, 14, UiPalette.Void);
        canvas.DrawCircle(centre, 12, UiPalette.GoldLo);
        canvas.DrawCircle(centre + Vector2.Up, 11, UiPalette.Gold);
        canvas.DrawCircle(centre + Vector2.Up * 2, 9, UiPalette.GoldHi);
        canvas.DrawSetTransform(feet, 0, new Vector2(1, .35f));
        canvas.DrawCircle(Vector2.Zero, 8, new Color(UiPalette.Void, .65f));
        canvas.DrawSetTransform(Vector2.Zero);
        if (!OnPersonalJourney())
        {
            // The point lands on the steps. Keep it still while choosing
            // a road, even if the figure in front takes a walking frame.
            for (int i = 0; i < 5; i++)
            {
                Rect2 row = new(feet.X - 5 + i, feet.Y + 4 + i, 11 - 2 * i, 1);
                canvas.DrawRect(row.Grow(1), UiPalette.Ink);
            }
            for (int i = 0; i < 5; i++)
                canvas.DrawRect(new Rect2(feet.X - 5 + i, feet.Y + 4 + i, 11 - 2 * i, 1), UiPalette.GoldHi);
            return true;
        }
        Vector2 tip = feet + Vector2.Up * 24;
        canvas.DrawCircle(tip, 5, UiPalette.Ink);
        if (_run?.RoadFooting is { ReturnAfterWork: > 0 })
        {
            // A roof stays legible even when the hero covers the entire leg.
            canvas.DrawPolyline(new[] { tip + new Vector2(-4, 1), tip + Vector2.Up * 3,
                tip + new Vector2(4, 1) }, new Color("#63f5d3"), 2);
            canvas.DrawRect(new Rect2(tip.X - 2, tip.Y + 1, 4, 2), UiPalette.Cream);
            return true;
        }
        // Share the same target with the walking figure. A camp is still
        // tied to this distance on the road, even when the clock is running.
        if (_run?.Hero is { } waiting && World.WaitingForTide(waiting))
        {
            canvas.DrawRect(new Rect2(tip.X - 3, tip.Y - 1, 6, 2), UiPalette.Sky);
            canvas.DrawRect(new Rect2(tip.X - 1, tip.Y - 3, 3, 2), UiPalette.Cream);
            canvas.DrawRect(new Rect2(tip.X - 2, tip.Y + 2, 4, 1), UiPalette.Sky);
            return true;
        }
        if (_run?.Hero is { } hero && World.RoadRestUntil(hero) != null)
        {
            canvas.DrawRect(new Rect2(tip + new Vector2(-3, -1), new Vector2(6, 4)), new Color("#e85b32"));
            canvas.DrawRect(new Rect2(tip + new Vector2(-1, -4), new Vector2(2, 7)), UiPalette.Gold);
            canvas.DrawRect(new Rect2(tip + new Vector2(-2, 0), new Vector2(4, 2)), UiPalette.Cream);
            return true;
        }
        canvas.DrawArc(tip, 3, 0, Mathf.Tau, 5, HeroColor, 2);
        canvas.DrawCircle(tip, 1, UiPalette.Cream);
        return true;
    }

    private void DrawJourneyTerrain(CanvasItem canvas)
    {
        DrawNewsWing(canvas);
        if (_run?.Hero is not { IsAlive: true, Army: < 0 } hero || _fitScale * _zoom < 0.55f)
        {
            return;
        }

        int from = World.LocationOf(hero);
        int to = hero.TravelTo;
        bool previousVisit = false;
        if (to < 0 && _peoplePanel?.PinnedRoad(_run, hero, from) is { Leg: >= 0 } route)
        {
            to = route.Stops[route.Leg];
            previousVisit = RelocatedFamilyTown(_run, hero, route.Stops[^1]).HasValue;
        }
        if (!MapKnowsRegion(from) || !MapKnowsRegion(to) || (uint)from >= (uint)_regionPixels.Length
            || (uint)to >= (uint)_regionPixels.Length || World.WayBetween(from, to) is not (>= 0 and var way))
        {
            return;
        }


        // The underlying way may be a submerged tidal flat. The sign on an
        // active detour should match the route the traveller actually took.
        string label = previousVisit ? Loc.T("이전 방문 경로")
            : hero.TravelTo >= 0 && World.IsFollowingCliffDetour(hero) ? Loc.T("절벽길 우회")
            : hero.TravelTo >= 0 && TimeText.StonePath(World, hero) is { } stones ? stones
            : hero.TravelTo >= 0 && World.OnFoxRoad(hero) ? (Loc.IsEnglish ? "Fox trail" : "달여우길")
            : World.WildOf(World.Ways[way]).Names.Local();
        float width = Mathf.Ceil(PixelFont.Small.GetStringSize(label, fontSize: PixelFont.SmallSize).X) + 12f;
        Vector2 point = Screen(MapTravelPoint(from, to, 0.5f)).Round();
        Vector2 half = new(width / 2, 7);
        Vector2 offset = Vector2.Down * 16;
        if (_personalLeg != null)
        {
            // At the middle of a quadratic road the tangent is parallel to
            // the chord. Clear the entire caption, including its near corner.
            Vector2 normal = _projectedRegions[from].DirectionTo(_projectedRegions[to]).Orthogonal();
            if (normal.Y < 0) normal = -normal;
            if (normal != Vector2.Zero) offset = normal * (normal.Abs().Dot(half) + 8);
        }
        var card = new Rect2((point + offset - half).Round(), half * 2);
        Rect2 margin = MapFrame.Grow(-4f);
        if (!margin.Encloses(card) || !_regionLabels.ClearForTerrain(card))
        {
            card.Position = (point - offset - half).Round();
            if (!margin.Encloses(card) || !_regionLabels.ClearForTerrain(card))
            {
                return;
            }
        }

        Color accent = previousVisit ? UiPalette.Muted : hero.TravelTo >= 0 ? JourneyInk(hero) : UiPalette.Gold;
        Vector2 stem = point.Clamp(card.Position, card.End);
        if (_regionLabels.ClearForTerrain(new Rect2(point, Vector2.Zero).Expand(stem).Grow(2)))
        {
            canvas.DrawLine(stem, point, new Color(accent, 0.60f), 1f);
            canvas.DrawCircle(point, 2f, accent);
        }
        canvas.DrawRect(card, new Color(UiPalette.Ink, 0.94f));
        canvas.DrawRect(card, new Color(accent, 0.54f), filled: false, width: 1f);
        canvas.DrawString(PixelFont.Small, card.Position + new Vector2(6f, 10f), label,
            HorizontalAlignment.Left, -1, PixelFont.SmallSize, UiPalette.Cream);
    }

    private (int Hero, int Origin, int Destination, IReadOnlyList<RoadItinerary> Alternatives)? _roadComparison;

    private void OpenRoadPreview(int origin, IReadOnlyList<int> stops)
    {
        _heroScreen?.Close();
        OpenRoadMap(origin);
        RoadItinerary[] alternatives = _run?.Hero is { } hero
            ? World.RoadItineraries(hero, stops[^1]).Where(route => !route.Regions.SequenceEqual(stops)).ToArray()
            : Array.Empty<RoadItinerary>();
        if (_run?.Hero is { } rider && alternatives.Length > 0)
        {
            _roadComparison = (rider.Id, origin, stops[^1], alternatives);
        }

        FrameRoadRegions(origin, stops.Concat(alternatives.SelectMany(route => route.Regions)));
    }

    private void FrameRoadRegions(int origin, IEnumerable<int> stops, float signRoom = 0f)
    {
        Vector2 low = _regionPixels[origin];
        Vector2 high = low;
        foreach (int region in stops)
        {
            low = low.Min(_regionPixels[region]);
            high = high.Max(_regionPixels[region]);
        }

        // Only the automatic return to a personal journey requests sign room.
        // Leave space between both roofs for a moving figure on short links.
        // Include the bend so the same view covers the entire trip.
        float preferred = Math.Max(1.5f, _zoom);
        if (signRoom > 0 && OnPersonalJourney() && _run?.Hero is { } traveller)
        {
            preferred = Math.Max(preferred, 144f / Math.Max(1f, low.DistanceTo(high)));
            if (_wayMarks?.BendOf(origin, traveller.TravelTo) is { } bend)
            {
                low = low.Min(bend);
                high = high.Max(bend);
            }
        }
        Vector2 span = (high - low).Max(Vector2.One);
        Vector2 room = (MapArea.Size - new Vector2(40 + signRoom, 38 + signRoom)).Max(Vector2.One);
        float fit = Math.Min(room.X / span.X, room.Y / span.Y);
        _zoom = Math.Clamp(Math.Min(preferred, fit), MinZoom, MaxZoom);
        _camera = (low + high) / 2;
        ClampCamera();
    }

    private void DrawPinnedRoad(CanvasItem canvas)
    {
        if (_run?.Hero is not { IsAlive: true, Army: < 0 } hero)
        {
            return;
        }

        int from = World.LocationOf(hero);
        if (_peoplePanel?.PinnedRoad(_run, hero, from) is not { Leg: >= 0 } route)
        {
            return;
        }

        bool previousVisit = RelocatedFamilyTown(_run, hero, route.Stops[^1]).HasValue;
        if (!previousVisit && hero.TravelTo < 0 && route.Leg == 0 && _roadComparison is { } comparison
            && comparison.Hero == hero.Id && comparison.Origin == from && comparison.Destination == route.Stops[^1])
        {
            foreach (RoadItinerary alternate in comparison.Alternatives)
            {
                int previous = from;
                Color color = new(alternate.Kind switch
                {
                    RoadItineraryKind.LowestToll => UiPalette.Sky,
                    RoadItineraryKind.FewerBanditReports or RoadItineraryKind.BanditDetour => UiPalette.Jade,
                    _ => UiPalette.Plum,
                }, 0.55f);
                foreach (int next in alternate.Regions)
                {
                    if (!MapKnowsRegion(previous) || !MapKnowsRegion(next))
                    {
                        break;
                    }
                    DrawMapRouteLeg(canvas, previous, next, color, 1.5f, 0f, preview: true);
                    previous = next;
                }
            }
        }

        if (!previousVisit && _peoplePanel.QueuedRoad(_run, hero) is { } queued)
        {
            int previous = queued.Junction;
            foreach (int next in queued.Route.Regions)
            {
                if (!MapKnowsRegion(previous) || !MapKnowsRegion(next))
                {
                    break;
                }
                DrawMapRouteLeg(canvas, previous, next, new Color(UiPalette.Sky, 0.64f), 1.1f, 0f, preview: true);
                previous = next;
            }
        }

        for (int leg = route.Leg; leg < route.Stops.Count; leg++)
        {
            int to = route.Stops[leg];
            if (!MapKnowsRegion(from) || !MapKnowsRegion(to))
            {
                return;
            }

            if (hero.TravelTo != to || leg != route.Leg)
            {
                bool closed = leg == route.Leg && hero.TravelTo < 0 && World.TravelObstacle(hero, to) == "seasonal_crossing";
                Color ink = previousVisit ? UiPalette.Muted : closed ? UiPalette.GoldHi : UiPalette.Jade;
                DrawMapRouteLeg(canvas, from, to, new Color(ink, 0.70f), 1.5f, 0f, preview: true);
            }
            from = to;
        }

    }

    private void DrawPlannedRoadShelter(CanvasItem canvas)
    {
        if (_run is not { Hero: { IsAlive: true } hero, RoadPlan: { Shelter: { } shelter } road }
            || road.Hero != hero.Id || !MapKnowsRegion(shelter.Region) || UiKit.Painted("rest") is not { } icon)
            return;

        Vector2 point = Screen(_regionPixels[shelter.Region]);
        if (!_regionLabels.TryPlaceShelter(point, out Vector2 sign)) return;
        if (_regionLabels.ClearForTerrain(new Rect2(point, Vector2.Zero).Expand(sign).Grow(1)))
            canvas.DrawLine(sign, point, UiPalette.GoldHi);
        canvas.DrawCircle(sign, 8, UiPalette.Ink);
        canvas.DrawCircle(sign, 8, UiPalette.GoldHi, filled: false);
        canvas.DrawTextureRect(icon, new Rect2(sign - new Vector2(6, 6), new Vector2(12, 12)), tile: false);
    }
}
