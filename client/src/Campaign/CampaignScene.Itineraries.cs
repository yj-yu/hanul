using Godot;
using Hanul.Client.Ui;
using Hanul.Shared.Time;
using Hanul.Sim.Campaign;
using Hanul.Sim.Campaign.People;

namespace Hanul.Client.Campaign;

public partial class CampaignScene
{
    private DoorCard? _itineraryCard;
    private IReadOnlyList<RoadItinerary> _itineraryChoices = Array.Empty<RoadItinerary>();
    private RoadItinerary? _pinnedItinerary;

    private bool OfferRoadItineraries(Character rider, int destination)
    {
        if (_hudLayer is not { } layer || World.RoadItineraries(rider, destination) is not { Count: > 0 } itineraries)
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
        CampaignRun run = _run!;
        run.Time.Hold(ClockHold.Encounter);
        card.Open(() =>
        {
            var choices = new List<DoorChoice>(itineraries.Count + 1);
            for (int i = 0; i < itineraries.Count; i++)
            {
                RoadItinerary route = itineraries[i];
                int hours = (int)((route.Ticks + (long)CampaignWorld.TicksPerHour - 1) / CampaignWorld.TicksPerHour);
                string kind = i == 0 ? Loc.T("가장 빠른 길") : Loc.T("길세를 아끼는 길");
                string label = Loc.F("{0} · 약 {1}시간 · 길세 {2}", kind, hours, route.GateFees);
                string hint = Loc.F("첫 경유지 {0} · 전체 {1}구간", run.RegionName(route.Regions[1]), route.Regions.Count - 1);
                choices.Add(new DoorChoice(label, null, () => RideItinerary(rider, route), hint));
            }

            choices.Add(new DoorChoice(Loc.T("돌아간다"), null, () => { }));
            return (Loc.F("{0}까지 가는 길", run.RegionName(destination)),
                Loc.T("지도에 알려진 길의 예상 시간과 길세입니다. 고른 길의 첫 구간을 출발하고 나머지는 지도에 표시합니다."),
                choices);
        });
        return true;
    }

    private void RideItinerary(Character rider, RoadItinerary route)
    {
        if (_run is not { } run || run.Hero != rider || rider.TravelTo >= 0 || World.LocationOf(rider) != route.Regions[0]
            || World.TravelObstacle(rider, route.Regions[1]) is not null)
        {
            return;
        }

        _pinnedItinerary = route;
        run.Travel(route.Regions[1]);
        run.Note(Loc.F("{0}까지 가는 길 · 첫 경유지 {1}", run.RegionName(route.Regions[^1]), run.RegionName(route.Regions[1])));
    }

    private void DrawRoadItineraries(CanvasItem canvas)
    {
        if (_itineraryCard is { IsOpen: true })
        {
            for (int i = 0; i < _itineraryChoices.Count; i++)
            {
                Draw(_itineraryChoices[i], 0, i == 0 ? UiPalette.Jade : UiPalette.Gold);
            }
            return;
        }

        if (_pinnedItinerary is not { } route || _run?.Hero is not { } hero || !World.MayTravel(hero))
        {
            return;
        }

        int here = World.LocationOf(hero);
        for (int i = 0; i + 1 < route.Regions.Count; i++)
        {
            if (route.Regions[i] == here && (hero.TravelTo < 0 || hero.TravelTo == route.Regions[i + 1]))
            {
                Draw(route, hero.TravelTo < 0 ? i : i + 1, UiPalette.Jade);
                break;
            }
        }

        void Draw(RoadItinerary path, int start, Color tint)
        {
            for (int i = start; i + 1 < path.Regions.Count; i++)
            {
                int from = path.Regions[i];
                int to = path.Regions[i + 1];
                if (MapKnowsRegion(from) && MapKnowsRegion(to))
                {
                    DrawMapRouteLeg(canvas, from, to, tint, 2f, 0f, preview: true);
                }
            }
        }
    }
}
