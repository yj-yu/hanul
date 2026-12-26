using Hanul.Sim.Campaign;
using Hanul.Sim.Campaign.People;

namespace Hanul.Client.Campaign;

public sealed partial class CampaignRun
{
    // Directions only. The player can still be spending time with the speaker.
    // Passage, fare and orders are checked again at the actual milestone.
    internal int NewsRoad(int from, StreetNews news)
    {
        int goal = news.Destination;
        if ((uint)from >= (uint)World.RegionCount || (uint)goal >= (uint)World.RegionCount || from == goal
            || Hero is not { IsAlive: true, TravelTo: < 0 } hero || World.LocationOf(hero) != from
            || Explorer is not { } map) return -1;

        if (hero.Army < 0)
            return World.RoadContinuation(hero, from, goal) is { Regions.Count: > 0 } road
                ? road.Regions[0] : -1;

        // March uses the company's charts. Show only its first known land
        // branch, the same one the gate can offer for a direct departure.
        if (World.ArmyById(hero.Army) is not { State: ArmyState.Idle, AtSea: false, Raiding: false, Pursuing: < 0, Path.Count: 0 } army
            || World.IsDazed(army) || army.General != hero.Id || army.Node != from || !Commands(army)
            || World.FindPath(army, from, goal) is not { Count: > 0 } path) return -1;

        int next = path[0];
        int way = World.WayBetween(from, next);
        return map.Regions[next] != RegionKnowledge.Unknown && !World.IsSea(next)
            && way >= 0 ? next : -1;
    }
}
