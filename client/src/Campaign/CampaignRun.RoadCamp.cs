using Hanul.Sim.Campaign;
using Hanul.Sim.Campaign.People;

namespace Hanul.Client.Campaign;

public sealed partial class CampaignRun
{
    internal ReportedBanditLeg? PinnedRoadBandits(Character hero)
    {
        if (RoadPlan is not { Stops.Count: > 0 } plan || plan.Hero != hero.Id)
            return null;

        int here = World.LocationOf(hero);
        if (here == plan.Origin)
            return World.FirstReportedBanditLeg(hero, plan.Stops, 0);

        for (int i = 0; i < plan.Stops.Count - 1; i++)
            if (plan.Stops[i] == here)
                return World.FirstReportedBanditLeg(hero, plan.Stops, i + 1);

        return null;
    }

    internal string RoadCampSupplyLine(RoadCampSupplies supplies)
    {
        string line = supplies.RationsAtBedtime > 0
            ? Loc.F("야영할 때 길양식 {0}끼가 남을 전망이다.", supplies.RationsAtBedtime)
            : Loc.T("야영 전에 길양식이 떨어져 피로가 더디게 풀릴 전망이다.");
        if (supplies.TheftRisk)
            line += " " + Loc.T("혼자 자면 돈을 도둑맞을 수 있다.");
        if (supplies.BanditReportDay is int day)
            line += " " + Loc.F("야영할 길에서 산적 제보가 있었다 ({0}).", DayOf(day * CampaignWorld.TicksPerDay));
        return line;
    }

    internal string RoadCalendarDate(int tick, string date)
    {
        int year = World.YearOf(tick / CampaignWorld.TicksPerDay);
        int currentYear = World.YearOf(World.Day);
        if (year == currentYear + 1)
            return Loc.F("내년 {0}", date);
        return year == currentYear || World.SeasonAt(tick).Season is null ? date : Loc.F("{0}년 {1}", year, date);
    }

    internal readonly record struct RoadCampJourney(IReadOnlyList<int> Stops, int Leg, RoadLead? Deadline);

    internal RoadCampJourney? PinnedCampJourney(Character hero)
    {
        if (RoadPlan is not { Stops.Count: > 0 } plan || plan.Hero != hero.Id || hero.TravelTo < 0)
            return null;

        int here = World.LocationOf(hero);
        int leg = 0;
        if (here != plan.Origin)
        {
            while (leg < plan.Stops.Count && plan.Stops[leg] != here)
                leg++;
            leg++;
        }
        if (leg >= plan.Stops.Count || plan.Stops[leg] != hero.TravelTo)
            return null;

        return new RoadCampJourney(plan.Stops, leg, CampJourneyDeadline(hero, plan.Stops[^1], plan.Lead));
    }

    private RoadLead? CampJourneyDeadline(Character hero, int end, RoadLead? lead)
    {
        if (lead is null or { Kind: RoadLeadKind.ChildhoodLesson }
            && FamilyVisit is { } family && family.Hero == hero.Id && family.Region == end
            && World.CharacterById(family.Person) is { } child && StationaryTownOf(child) == end
            && ChildhoodVisitLead(family.Person, end, lead) is { DueDay: int lessonDue } lesson && World.Day <= lessonDue)
            return lesson;

        if (lead is not { DueDay: int due } timed || timed.Region != end)
            return null;

        switch (timed.Kind)
        {
            case RoadLeadKind.Mission when World.MissionById(timed.Id) is { } mission
                && (mission.State == MissionState.Taken && mission.Assignee == hero.Id
                    || mission.State == MissionState.Open && World.TakeObstacle(hero, mission) is null)
                && end == (mission.Kind == MissionKind.Introduce ? World.CapitalOf(mission.Faction) : mission.Region):
                timed = timed with { DueDay = mission.DueDay };
                break;
            case RoadLeadKind.Rumour when World.Rumours.FirstOrDefault(item => item.Id == timed.Id) is { Debunked: false } rumour
                && rumour.Planter != hero.Id && World.Day - rumour.Day <= CampaignWorld.RumourDays
                && (end == rumour.Region && World.RumourReportOf(hero.Id, rumour.Id) is null
                    || World.CanCheckRumourWitness(hero, rumour, end)):
                timed = CampaignWorld.RumourWitnessLead(rumour, end);
                break;
            case RoadLeadKind.MemorialVisit when World.MemorialInvitations(hero).Any(visit =>
                visit.Mourner == timed.Id && visit.Town == end && visit.DueDay == due):
                break;
            default:
                return null;
        }

        return timed.DueDay >= World.Day ? timed : null;
    }
}
