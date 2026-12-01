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

    private bool OfferRoadItineraries(Character rider, int destination)
    {
        if (_hudLayer is not { } layer || _run is not { } run || _peoplePanel is not { } guide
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
                int first = route.Regions[0];
                string kind = i == 0 ? Loc.T("가장 빠른 길") : Loc.T("다른 길");
                string label = Loc.F("{0} · 약 {1}시간 · 관문 통행세 은 {2}", kind, route.TravelHours, route.GateToll);
                string hint = Loc.F("첫 경유지 {0} · 전체 {1}구간", run.RegionName(first), route.Regions.Count);
                choices.Add(new DoorChoice(label, null, () =>
                {
                    if (run.Hero == rider && rider.TravelTo < 0 && World.TravelObstacle(rider, first) is null)
                    {
                        guide.PinRoad(run, rider, route.Regions);
                        OpenRoadMap(first);
                        run.Travel(first);
                        run.Note(Loc.F("{0}까지 가는 길 · 첫 경유지 {1}", run.RegionName(destination), run.RegionName(first)));
                    }
                }, hint));
            }

            choices.Add(new DoorChoice(Loc.T("돌아간다"), null, () => { }));
            return (Loc.F("{0}까지 가는 길", run.RegionName(destination)),
                Loc.T("지도에 알려진 길의 예상 시간과 길세입니다. 고른 길의 첫 구간을 출발하고 나머지는 지도에 표시합니다."),
                choices);
        });
        return true;
    }

    private bool DrawMapItineraryChoices(CanvasItem canvas)
    {
        if (_itineraryCard is not { IsOpen: true } || _run?.Hero is not { } rider)
        {
            return false;
        }

        for (int i = 0; i < _itineraryChoices.Count; i++)
        {
            int from = World.LocationOf(rider);
            Color tint = i == 0 ? UiPalette.Jade : UiPalette.Gold;
            foreach (int to in _itineraryChoices[i].Regions)
            {
                if (!MapKnowsRegion(from) || !MapKnowsRegion(to))
                {
                    break;
                }
                DrawMapRouteLeg(canvas, from, to, tint, 2f, 0f, preview: true);
                from = to;
            }
        }
        return true;
    }
}
