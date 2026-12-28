using Hanul.Sim.Campaign;
using Hanul.Sim.Campaign.People;

namespace Hanul.Client.Campaign;

public sealed partial class CampaignRun
{
    // A blocked civilian route can still be a real muster opportunity.
    // Preview only the local companies that the barracks can hand over now.
    internal void CollectMusterRoads(int from, HashSet<int> roads)
    {
        roads.Clear();
        if (Hero is not { IsAlive: true, Army: < 0, TravelTo: < 0, Faction: >= 0,
                Post: CharacterPost.Ruler or CharacterPost.Governor } hero
            || Sleeping || !CanLeaveBarracks || StationaryTownOf(hero) != from) return;

        // One search per eligible company on a new quote, not per sign or frame.
        foreach (var army in World.MusterAt(from, hero.Faction))
        {
            if (army.General == hero.Id || World.TakeFieldObstacle(hero, army, AwaitingInitialClaim) != null
                || !ReadyAtGate(army, from)) continue;
            var table = World.MarchTable(army, from);
            foreach (int to in World.TravelLinksOf(from))
                if (table.Previous[to] == from && KnownLandRoad(from, to)) roads.Add(to);
        }
    }

    internal bool CanMusterForRoad(int from, int to)
    {
        if (Hero is not { Army: < 0 } hero || !KnownLandRoad(from, to)
            || World.QuoteRoadDeparture(hero, to, initialClaim: AwaitingInitialClaim) != null) return false;
        var roads = new HashSet<int>();
        CollectMusterRoads(from, roads);
        return roads.Contains(to);
    }

    internal bool CanLeadToPost(int armyId, TownDirections tip) =>
        tip.Hero == HeroId && KnownLandRoad(tip.From, tip.To)
        && World.ArmyById(armyId) is { } army && army.General == HeroId && Commands(army)
        && ReadyAtGate(army, tip.From) && World.MarchTable(army, tip.From).Previous[tip.To] == tip.From;

    private bool KnownLandRoad(int from, int to) =>
        (uint)from < (uint)World.RegionCount && (uint)to < (uint)World.RegionCount && from != to
        && Explorer is { } map && map.Regions[to] != RegionKnowledge.Unknown && !World.IsSea(to)
        && World.WayBetween(from, to) >= 0;

    private bool ReadyAtGate(Army army, int from) =>
        army is { IsAlive: true, State: ArmyState.Idle, AtSea: false, Raiding: false, Pursuing: < 0, Path.Count: 0 }
        && army.Node == from && !World.IsDazed(army);
}
