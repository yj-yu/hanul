using Godot;
using Hanul.Client.Ui;
using Hanul.Shared.Time;
using Hanul.Sim.Campaign;
using Hanul.Sim.Campaign.People;

namespace Hanul.Client.Campaign;

public partial class CampaignScene
{
    private readonly record struct PinnedRoad(int Origin, RoadItinerary Itinerary);

    private DoorCard? _itineraryCard;
    private IReadOnlyList<RoadItinerary> _itineraryChoices = Array.Empty<RoadItinerary>();
    private PinnedRoad? _pinnedRoad;

    private bool OfferRoadItineraries(Character rider, int destination)
    {
        if (_hudLayer is not { } layer || _run is not { } run
            || World.RoadItineraries(rider, destination) is not { Count: > 0 } itineraries)
        {
            return false;
        }

        if (_itineraryCard is not { } card)
        {
            card = new DoorCard { Position = new Vector2(308f, 64f) };
            layer.AddChild(card);
            _itineraryCard = card;
        }

        _itineraryChoices = itineraries;
        run.Time.Hold(ClockHold.Encounter);
        card.Open(() =>
        {
            var choices = new List<DoorChoice>(itineraries.Count + 1);
            for (int i = 0; i < itineraries.Count; i++)
            {
                RoadItinerary route = itineraries[i];
                string kind = i == 0 ? Loc.T("가장 빠른 길") : Loc.T("다른 길");
                string label = Loc.F("{0} · 약 {1}시간 · 관문 통행세 은 {2}", kind, route.TravelHours, route.GateToll);
                string hint = Loc.F("첫 경유지 {0} · 전체 {1}구간", run.RegionName(route.Regions[0]), route.Regions.Count);
                choices.Add(new DoorChoice(label, null, () => DepartOnRoad(route), hint));
            }

            choices.Add(new DoorChoice(Loc.T("돌아간다"), null, () => { }));
            return (Loc.F("{0}까지 가는 길", run.RegionName(destination)),
                Loc.T("지도에 알려진 길의 예상 시간과 길세입니다. 고른 길의 첫 구간을 출발하고 나머지는 지도에 표시합니다."),
                choices);
        });
        return true;
    }

    private void DepartOnRoad(RoadItinerary route)
    {
        if (_run is not { Hero: { } rider } run || rider.TravelTo >= 0 || route.Regions is not { Count: > 0 } regions
            || World.TravelObstacle(rider, regions[0]) is not null)
        {
            return;
        }

        int here = World.LocationOf(rider);
        _pinnedRoad = new PinnedRoad(here, route);
        OpenRoadMap(regions[0]);
        run.Travel(regions[0]);
        run.Note(Loc.F("{0}까지 가는 길 · 첫 경유지 {1}", run.RegionName(regions[^1]), run.RegionName(regions[0])));
    }

    private void KeepRoadOnlyIfFollowing(Character rider, int destination)
    {
        if (_pinnedRoad is { } path)
        {
            int start = NextRoadLeg(path, World.LocationOf(rider));
            if (start < 0 || path.Itinerary.Regions[start] != destination)
            {
                _pinnedRoad = null;
            }
        }
    }

    private static int NextRoadLeg(PinnedRoad path, int here)
    {
        if (here == path.Origin)
        {
            return 0;
        }
        IReadOnlyList<int> stops = path.Itinerary.Regions;
        for (int i = 0; i + 1 < stops.Count; i++)
        {
            if (stops[i] == here)
            {
                return i + 1;
            }
        }
        return -1;
    }

    private void DrawRoadItineraries(CanvasItem canvas)
    {
        if (_run?.Hero is not { } hero || !World.MayTravel(hero))
        {
            return;
        }

        if (_itineraryCard is not { IsOpen: true } && _pinnedRoad is null)
        {
            return;
        }

        int here = World.LocationOf(hero);
        if (_itineraryCard is { IsOpen: true })
        {
            for (int i = 0; i < _itineraryChoices.Count; i++)
            {
                Draw(_itineraryChoices[i], here, 0, i == 0 ? UiPalette.Jade : UiPalette.Gold);
            }
        }
        else if (_pinnedRoad is { } path)
        {
            int start = NextRoadLeg(path, here);
            if (start >= 0 && (hero.TravelTo < 0 || path.Itinerary.Regions[start] == hero.TravelTo))
            {
                Draw(path.Itinerary, hero.TravelTo >= 0 ? hero.TravelTo : here, hero.TravelTo >= 0 ? start + 1 : start, UiPalette.Jade);
            }
        }

        void Draw(RoadItinerary route, int from, int start, Color tint)
        {
            for (int i = start; i < route.Regions.Count; i++)
            {
                int to = route.Regions[i];
                if (!MapKnowsRegion(from) || !MapKnowsRegion(to))
                {
                    break;
                }
                DrawMapRouteLeg(canvas, from, to, tint, 2f, 0f, preview: true);
                from = to;
            }
        }
    }
}
