using Godot;
using Hanul.Client.Ui;
using Hanul.Sim.Campaign;
using Hanul.Sim.Campaign.People;

namespace Hanul.Client.Campaign;

public partial class CampaignScene
{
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
        if (to < 0 && _peoplePanel?.PinnedRoad(_run, hero, from) is { Leg: >= 0 } route)
        {
            to = route.Stops[route.Leg];
        }
        if (!MapKnowsRegion(from) || !MapKnowsRegion(to) || (uint)from >= (uint)_regionPixels.Length
            || (uint)to >= (uint)_regionPixels.Length || World.WayBetween(from, to) is not (>= 0 and var way))
        {
            return;
        }


        string label = World.WildOf(World.Ways[way]).Names.Local();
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

        Color accent = hero.TravelTo >= 0 ? UiPalette.Jade : UiPalette.Gold;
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

        if (hero.TravelTo < 0 && route.Leg == 0 && _roadComparison is { } comparison
            && comparison.Hero == hero.Id && comparison.Origin == from && comparison.Destination == route.Stops[^1])
        {
            foreach (RoadItinerary alternate in comparison.Alternatives)
            {
                int previous = from;
                Color color = new(alternate.Kind switch
                {
                    RoadItineraryKind.LowestToll => UiPalette.Sky,
                    RoadItineraryKind.FewerBanditReports => UiPalette.Jade,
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

        if (_peoplePanel.QueuedRoad(_run, hero) is { } queued)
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
                DrawMapRouteLeg(canvas, from, to, new Color(closed ? UiPalette.GoldHi : UiPalette.Jade, 0.70f), 1.5f, 0f, preview: true);
            }
            from = to;
        }
    }
}
