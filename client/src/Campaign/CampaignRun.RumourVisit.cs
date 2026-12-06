using Hanul.Sim.Campaign;
using Hanul.Sim.Campaign.People;

namespace Hanul.Client.Campaign;

public sealed partial class CampaignRun
{
    internal SavedRumourVisit? RumourVisit { get; set; }

    private void CheckRumourVisit()
    {
        if (RumourVisit is not { } visit)
            return;
        Rumour? rumour = World.Rumours.FirstOrDefault(item => item.Id == visit.Rumour && item.Region == visit.Region);
        if (Hero is not { IsAlive: true } hero || hero.Id != visit.Hero || rumour is null || rumour.Debunked
            || World.Day - rumour.Day > CampaignWorld.RumourDays
            || World.RumourReportOf(hero.Id, rumour.Id) is { Kind: not MemoryKind.RumourFabricated })
            RumourVisit = null;
    }

    internal Rumour? RumourVisitHere()
    {
        if (RumourVisit is not { } visit || Hero is not { IsAlive: true } hero || visit.Hero != hero.Id
            || StationaryTownOf(hero) != visit.Region || AwaitingBattle is not null || AutoResolvingBattle is not null)
            return null;

        Rumour? rumour = World.Rumours.FirstOrDefault(item => item.Id == visit.Rumour && item.Region == visit.Region);
        if (rumour is null || rumour.Debunked || World.Day - rumour.Day > CampaignWorld.RumourDays)
            return null;
        var report = World.RumourReportOf(hero.Id, rumour.Id);
        return report is { Kind: MemoryKind.RumourFabricated }
            || !report.HasValue && World.RumourInquiryObstacle(hero, rumour, RumourInquiryAction.Investigate) is null or "busy" or "silver"
            ? rumour : null;
    }
}
