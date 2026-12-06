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
        Rumour? rumour = World.Rumours.FirstOrDefault(item => item.Id == visit.Rumour);
        if (Hero is not { IsAlive: true } hero || hero.Id != visit.Hero || rumour is null || rumour.Debunked
            || World.Day - rumour.Day > CampaignWorld.RumourDays
            || World.RumourReportOf(hero.Id, rumour.Id) is { Kind: MemoryKind.RumourCorroborated
                or MemoryKind.RumourCorrected or MemoryKind.RumourNamed }
            || World.RumourReportOf(hero.Id, rumour.Id) is { Kind: MemoryKind.RumourUnclear, Region: var region }
                && region != rumour.Region)
            RumourVisit = null;
    }

    internal Rumour? RumourVisitHere()
    {
        if (RumourVisit is not { } visit || Hero is not { IsAlive: true } hero || visit.Hero != hero.Id
            || StationaryTownOf(hero) != visit.Region || AwaitingBattle is not null || AutoResolvingBattle is not null)
            return null;

        Rumour? rumour = World.Rumours.FirstOrDefault(item => item.Id == visit.Rumour);
        if (rumour is null || rumour.Debunked || World.Day - rumour.Day > CampaignWorld.RumourDays)
            return null;
        var report = World.RumourReportOf(hero.Id, rumour.Id);
        if (visit.Region == rumour.Region && report is { Kind: MemoryKind.RumourFabricated }
            || report is { Kind: MemoryKind.RumourFabricated, Region: var target } && target == visit.Region)
            return rumour;

        if (visit.Region == rumour.Region && report is { Kind: MemoryKind.RumourUnclear })
            return rumour.Regions.Any(town => World.CanCheckRumourWitness(hero, rumour, town)) ? rumour : null;

        var inquiry = visit.Region == rumour.Region ? RumourInquiryAction.Investigate : RumourInquiryAction.CheckWitness;
        return World.RumourInquiryObstacle(hero, rumour, inquiry) is null or "busy" or "silver" ? rumour : null;
    }
}
