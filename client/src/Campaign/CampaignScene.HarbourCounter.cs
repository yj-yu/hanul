using Hanul.Shared.Presentation;
using Hanul.Sim.Campaign;
using Hanul.Sim.Campaign.People;

namespace Hanul.Client.Campaign;

public partial class CampaignScene
{
    private int _harbourRoutePage;

    private (string, string, IReadOnlyList<DoorChoice>) HarbourCounterCard()
    {
        CampaignRun run = _run!;
        CampaignWorld world = run.World;
        Character hero = run.Hero!;
        int here = _townView!.Region;
        IReadOnlyList<RoadItinerary> routes = hero.Region == here ? world.SailingItineraries(hero) : Array.Empty<RoadItinerary>();
        string message = routes.Count == 0
            ? Loc.T("지금 이 나루에서 확인할 수 있는 해로가 없다.")
            : Loc.T("행선지를 고르면 경유 해역과 도착 시각을 본다.");
        HarbourRoutePage page = HarbourRoutePage.For(routes.Count, _harbourRoutePage, DoorCard.MaxChoices);
        _harbourRoutePage = page.Index;
        if (page.PageCount > 1)
        {
            message += $"  ({page.Index + 1}/{page.PageCount})";
        }

        var choices = new List<DoorChoice>(DoorCard.MaxChoices);
        foreach (RoadItinerary route in routes.Skip(page.Start).Take(page.Length))
        {
            int destination = route.Regions[^1];
            string caption = Loc.F("{0}, 약 {1}시간", run.RegionName(destination), route.TravelHours);
            string? waters = route.Regions.Count > 1
                ? string.Join(" → ", route.Regions.Take(route.Regions.Count - 1).Select(run.RegionName))
                : null;
            choices.Add(new DoorChoice(caption, null, () => _peoplePanel?.OpenRoadDestination(run, destination,
                sailingOnly: true), waters));
        }

        if (page.Index > 0)
        {
            choices.Add(new DoorChoice(Loc.T("이전 쪽"), null, () => _harbourRoutePage--, KeepOpen: true));
        }
        if (page.Index + 1 < page.PageCount)
        {
            choices.Add(new DoorChoice(Loc.T("다음 쪽"), null, () => _harbourRoutePage++, KeepOpen: true));
        }

        choices.Add(new DoorChoice(Loc.T("나루에서 할 일을 본다"), null, () => OpenActionMenu(venue: "harbour")));
        choices.Add(new DoorChoice(Loc.T("물러난다"), null, () => { }));
        return (Loc.F("{0} 나루", run.RegionName(here)), message, choices);
    }
}
