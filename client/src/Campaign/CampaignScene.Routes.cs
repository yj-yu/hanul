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

    private float ArmyLinkProgress(Army army)
    {
        var distance = World.LinkLength(army.EdgeFrom, army.EdgeTo);
        return distance.Sign > 0 ? Mathf.Clamp((float)(army.Progress / distance).ToDouble(), 0f, 1f) : 0f;
    }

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
        Color shadow = new(UiPalette.Ink, preview ? 0.50f : 0.72f);
        if (bend is null && preview)
        {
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
                float low = Mathf.Lerp(progress, 1f, i / (float)segments);
                float high = Mathf.Lerp(progress, 1f, (i + 1) / (float)segments);
                Vector2 p = WayMarks.OnWay(a, b, bend, low);
                Vector2 q = WayMarks.OnWay(a, b, bend, high);
                canvas.DrawLine(p, q, shadow, width + 2f);
                canvas.DrawLine(p, q, light, width);
            }
        }
    }

    private void DrawHeroTrip(CanvasItem canvas)
    {
        if (_run?.Hero is not { IsAlive: true, Army: < 0, TravelTo: >= 0 } hero)
        {
            return;
        }
        int from = World.LocationOf(hero);
        if ((uint)from < (uint)_regionPixels.Length && (uint)hero.TravelTo < (uint)_regionPixels.Length
            && MapKnowsRegion(from) && MapKnowsRegion(hero.TravelTo))
        {
            DrawMapRouteLeg(canvas, from, hero.TravelTo, new Color(UiPalette.Jade, 0.90f), 1.5f,
                HeroLinkProgress(hero, from), preview: false);
        }
    }

    private void DrawJourneyTerrain(CanvasItem canvas)
    {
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


        string label = previousVisit ? Loc.T("이전 방문 경로") : World.WildOf(World.Ways[way]).Names.Local();
        float width = Mathf.Ceil(PixelFont.Small.GetStringSize(label, fontSize: PixelFont.SmallSize).X) + 12f;
        Vector2 point = Screen(MapTravelPoint(from, to, 0.5f)).Round();
        var card = new Rect2(point + new Vector2(-width / 2f, 9f), new Vector2(width, 14f));
        Rect2 margin = MapFrame.Grow(-4f);
        bool below = margin.Encloses(card);
        if (!below)
        {
            card.Position -= new Vector2(0f, 32f);
            if (!margin.Encloses(card))
            {
                return;
            }
        }

        Color accent = previousVisit ? UiPalette.Muted : hero.TravelTo >= 0 ? UiPalette.Jade : UiPalette.Gold;
        canvas.DrawLine(new Vector2(point.X, below ? card.Position.Y : card.End.Y), point, new Color(accent, 0.60f), 1f);
        canvas.DrawCircle(point, 2f, accent);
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

    private void FrameRoadRegions(int origin, IEnumerable<int> stops)
    {
        Vector2 low = _regionPixels[origin];
        Vector2 high = low;
        foreach (int region in stops)
        {
            low = low.Min(_regionPixels[region]);
            high = high.Max(_regionPixels[region]);
        }

        Vector2 span = (high - low).Max(Vector2.One);
        Vector2 room = (MapArea.Size - new Vector2(40, 38)).Max(Vector2.One);
        float fit = Math.Min(room.X / span.X, room.Y / span.Y);
        _zoom = Math.Clamp(Math.Min(Math.Max(1.5f, _zoom), fit), MinZoom, MaxZoom);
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
        Vector2 sign = point + new Vector2(10, -15);
        canvas.DrawLine(sign, point, UiPalette.GoldHi);
        canvas.DrawCircle(sign, 8, UiPalette.Ink);
        canvas.DrawCircle(sign, 8, UiPalette.GoldHi, filled: false);
        canvas.DrawTextureRect(icon, new Rect2(sign - new Vector2(6, 6), new Vector2(12, 12)), tile: false);
    }
}
