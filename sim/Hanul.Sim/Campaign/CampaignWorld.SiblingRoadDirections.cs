using Hanul.Sim.Campaign.People;
using Hanul.Sim.Core;

namespace Hanul.Sim.Campaign;

public sealed record AskSiblingRoadCommand : SimCommand
{
    public required int Sibling { get; init; }
    public required int Destination { get; init; }
}

public sealed partial class CampaignWorld
{
    private const int LocalDirectionsLegs = 3;
    public const int AskSiblingRoadHours = 2;

    /// <summary>The unknown settlements that people in this town can mark along a nearby road.</summary>
    public IReadOnlyList<int> SiblingRoadDirections(Character hero, Character sibling, int destination)
    {
        if (!IsHero(hero.Id) || !MayTravel(hero) || LifeStateObstacle(hero) is not null || IsAsleep(hero)
            || !sibling.IsAlive || !sibling.IsAdultAt(Day, DaysPerYear) || sibling.HeldBy >= 0 || IsJailed(sibling)
            || (ArmyById(sibling.Army) ?? OfficerArmyOf(sibling)) is { IsAlive: true, State: not ArmyState.Idle }
            || SharedSiblingLesson(hero, sibling) is not { } lesson || !HasPendingSiblingReunion(hero, sibling, lesson)
            || ExplorerOf(hero.Id) is not { } explorer
            || !HasTown(destination) || ChildhoodPlace(sibling) != destination)
            return Array.Empty<int>();

        int here = LocationOf(hero);
        if (!HasTown(here) || here == destination || RoadItineraries(hero, destination).Count > 0)
            return Array.Empty<int>();

        var previous = new Dictionary<int, int> { [here] = -1 };
        var pending = new Queue<(int Region, int Legs)>();
        pending.Enqueue((here, 0));
        while (pending.TryDequeue(out var stop))
        {
            if (stop.Region == destination)
            {
                var path = new List<int>();
                for (int region = destination; region != here; region = previous[region])
                    path.Add(region);
                path.Reverse();
                int[] missing = path.Where(region => explorer.Regions[region] == RegionKnowledge.Unknown).ToArray();
                return missing.Length > 0 && ForecastPinnedRoad(hero, path, 0, Tick + AskSiblingRoadHours * TicksPerHour) is not null
                    ? missing : Array.Empty<int>();
            }
            if (stop.Legs >= LocalDirectionsLegs)
                continue;

            foreach (int neighbour in TravelLinksOf(stop.Region))
            {
                if (HasTown(neighbour) && IsRoad(stop.Region, neighbour) && previous.TryAdd(neighbour, stop.Region))
                    pending.Enqueue((neighbour, stop.Legs + 1));
            }
        }
        return Array.Empty<int>();
    }

    private void AskSiblingRoad(AskSiblingRoadCommand command)
    {
        if (CharacterById(HeroOf(command.PlayerId)) is not { } hero || CharacterById(command.Sibling) is not { } sibling)
            return;

        IReadOnlyList<int> advice = SiblingRoadDirections(hero, sibling, command.Destination);
        if (advice.Count == 0)
            return;

        Explorer explorer = ExplorerFor(hero);
        foreach (int region in advice)
            See(explorer, region, RegionKnowledge.Known);

        Life(hero).BusyUntil = Tick + AskSiblingRoadHours * TicksPerHour;
        _events.Add(new CampaignEvent(Tick, CampaignEventKind.SiblingRoadDirections, LocationOf(hero), -1, -1,
            hero.Faction, hero.Id, sibling.Id, Value: command.Destination, Amount: advice.Count));
    }
}
