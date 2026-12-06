using Hanul.Sim.Campaign;
using Hanul.Sim.Campaign.People;

namespace Hanul.Client.Campaign;

public sealed partial class CampaignRun
{
    internal (IReadOnlyList<int> Stops, int Leg, RoadLead Lead)? RoadCampDeadline(Character hero)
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

        int end = plan.Stops[^1];
        RoadLead? lead = plan.Lead;
        if (lead is null or { Kind: RoadLeadKind.ChildhoodLesson }
            && FamilyVisit is { } family && family.Hero == hero.Id && family.Region == end
            && World.CharacterById(family.Person) is { } child && StationaryTownOf(child) == end
            && ChildhoodVisitLead(family.Person, end, lead) is { DueDay: int lessonDue } lesson && World.Day <= lessonDue)
            return (plan.Stops, leg, lesson);

        if (lead is not { DueDay: int due } timed || timed.Region != end || World.Day > due)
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
            default:
                return null;
        }

        return (plan.Stops, leg, timed);
    }
}
