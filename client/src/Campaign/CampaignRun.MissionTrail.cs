using Hanul.Sim.Campaign;
using Hanul.Sim.Campaign.People;

namespace Hanul.Client.Campaign;

internal readonly record struct MissionTrail(int MissionId, int Faction, int From, int Next, int Destination);

public sealed partial class CampaignRun
{
    private (CampaignWorld World, int Tick, int Hero, int Mission, int From, int Destination,
        long JournalRevision, CampaignRoadPlan? Plan)? _trailSource;
    private MissionTrail? _missionTrail;

    // The atlas, street and milestones can all ask on the same frame. Keep
    // one answer, including a missing route, until the journey changes.
    internal MissionTrail? CurrentMissionTrail()
    {
        if (Autoplay || AwaitingBattle != null || Hero is not { IsAlive: true, Army: < 0, TravelTo: < 0 } hero
            || World.MissionOf(hero.Id) is not { } mission
            || World.MissionRoadLead(hero, mission) is not { } lead
            || Explorer is not { } explorer || explorer.Regions[lead.Region] == RegionKnowledge.Unknown)
            return null;

        int from = World.LocationOf(hero);
        var source = (World, World.Tick, hero.Id, mission.Id, from, lead.Region, explorer.JournalRevision, RoadPlan);
        if (_trailSource == source) return _missionTrail;
        _trailSource = source;
        _missionTrail = null;
        if (from < 0 || StationaryTownOf(hero) != from)
            return null;

        int next = MissionFirstStop(hero, from, lead.Region);
        if ((uint)next >= (uint)World.RegionCount || World.IsSea(next)
            || explorer.Regions[next] == RegionKnowledge.Unknown || World.TravelObstacle(hero, next) != null)
            return null;

        return _missionTrail = new MissionTrail(mission.Id, mission.Faction, from, next, lead.Region);
    }

    private int MissionFirstStop(Character hero, int from, int destination)
    {
        // Keep the player's choice of detour or cheaper road to this same
        // destination, including stops reached after reloading a save.
        if (RoadPlan is { Stops.Count: > 0 } plan && plan.Hero == hero.Id && plan.Stops[^1] == destination)
        {
            if (plan.Origin == from) return plan.Stops[0];
            for (int i = 1; i < plan.Stops.Count; i++)
                if (plan.Stops[i - 1] == from) return plan.Stops[i];
        }

        // An office quotes the direct leg to a neighbouring town. Keep that
        // promise unless the crossing closed, then look for a known detour.
        if (World.TravelObstacle(hero, destination) == null) return destination;
        var first = World.RoadFirstStops(hero);
        return destination < first.Count ? first[destination] : -1;
    }
}
