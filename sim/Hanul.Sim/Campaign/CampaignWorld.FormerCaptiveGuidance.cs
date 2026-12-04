using Hanul.Sim.Campaign.People;
using Hanul.Sim.Content;

namespace Hanul.Sim.Campaign;

public sealed partial class CampaignWorld
{
    private const int CaptiveAdviceDays = 45;

    private void RememberCaptiveRelease(Character captive, Character ruler, int where)
    {
        if (!IsHero(ruler.Id) || (uint)where >= (uint)_regions.Length || _sea[where])
        {
            return;
        }

        EnsureSouls();
        _souls[captive.Id].Remember(new Memory(Day, MemoryKind.ReleasedBy, ruler.Id, where, 0));
        _souls[ruler.Id].Remember(new Memory(Day, MemoryKind.ReleasedCaptive, captive.Id, where, 0));
    }

    private void ClearCaptiveRelease(Character person) =>
        SoulOf(person.Id)?.Memories.RemoveAll(memory => memory.Kind == MemoryKind.ReleasedBy);

    private void CaptiveGuidanceOnRiderArrival(Character person, int where)
    {
        if (SoulOf(person.Id) is { } soul && LatestCaptiveReleaseOf(soul, awaitingAdvice: false) is { } release
            && CharacterById(release.Other) is { } hero && LocationOf(hero) == where
            && ExplorerOf(hero.Id) is { } explorer)
        {
            ConsiderCaptiveGuidance(hero, explorer, where);
        }
    }

    private void ConsiderCaptiveGuidance(Character hero, Explorer explorer, int where)
    {
        if ((uint)where >= (uint)_regions.Length || _sea[where] || LifeStateObstacle(hero) is not null
            || (hero.Army >= 0 && ArmyById(hero.Army) is not { IsAlive: true, Node: >= 0, State: ArmyState.Idle })
            || SoulOf(hero.Id) is not { } heroSoul)
        {
            return;
        }

        if (ReleasedCaptiveReunitedHere(hero, where) is >= 0 and var guest)
        {
            RecordHeroSagaAt(hero, where, when => when.FreedCaptiveReunion, guest);
        }

        for (int i = heroSoul.Memories.Count - 1; i >= 0; i--)
        {
            Memory release = heroSoul.Memories[i];
            if (release.Kind != MemoryKind.ReleasedCaptive || release.Region == where || Day <= release.Day
                || Day - release.Day > CaptiveAdviceDays || CharacterById(release.Other) is not { } guide
                || guide.Region != where || !Mingles(guide) || IsBusy(guide)
                || SoulOf(guide.Id) is not { } guideSoul || OpenCaptiveReleaseOf(guideSoul) is not { } source
                || source.Other != hero.Id || source.Day != release.Day || source.Region != release.Region)
            {
                continue;
            }

            int relation = guide.RelationWith(hero.Id);
            if (relation < 10 || relation + guideSoul.FacetOf(Facet.Compassion) / 4 < 15)
            {
                continue;
            }

            (int via, int destination) = UnchartedLandRoute(hero, explorer, where);
            if (destination < 0)
            {
                return;
            }

            See(explorer, destination, RegionKnowledge.Known);
            guideSoul.Remember(new Memory(Day, MemoryKind.CaptiveAdviceGiven, hero.Id, where, destination));
            heroSoul.Remember(new Memory(Day, MemoryKind.CaptiveAdviceReceived, guide.Id, where, destination));
            _events.Add(new CampaignEvent(Tick, CampaignEventKind.CaptiveRoadAdvice, where, -1, -1, -1,
                guide.Id, hero.Id, Value: destination, Amount: via));
            return;
        }
    }

    private int ReleasedCaptiveReunitedHere(Character hero, int where)
    {
        if (!HasTown(where) || SoulOf(hero.Id) is not { } soul)
        {
            return -1;
        }

        for (int i = soul.Memories.Count - 1; i >= 0; i--)
        {
            Memory release = soul.Memories[i];
            if (Day - release.Day > CaptiveAdviceDays)
            {
                break;
            }

            if (release.Kind == MemoryKind.ReleasedCaptive && release.Region != where && Day > release.Day
                && CharacterById(release.Other) is { } guest && guest.Region == where && Mingles(guest) && !IsBusy(guest)
                && SoulOf(guest.Id) is { } guestSoul
                && LatestCaptiveReleaseOf(guestSoul, awaitingAdvice: false) is { } source
                && source.Other == hero.Id && source.Day == release.Day && source.Region == release.Region)
            {
                return WarIn(where) ? -1 : guest.Id;
            }
        }

        return -1;
    }

    private static Memory? OpenCaptiveReleaseOf(Soul guide) => LatestCaptiveReleaseOf(guide, awaitingAdvice: true);

    private static Memory? LatestCaptiveReleaseOf(Soul guide, bool awaitingAdvice)
    {
        for (int i = guide.Memories.Count - 1; i >= 0; i--)
        {
            Memory memory = guide.Memories[i];
            if (awaitingAdvice && memory.Kind == MemoryKind.CaptiveAdviceGiven)
            {
                return null;
            }

            if (memory.Kind == MemoryKind.ReleasedBy)
            {
                return memory;
            }
        }

        return null;
    }

    private (int Via, int Destination) UnchartedLandRoute(Character hero, Explorer explorer, int where)
    {
        Army? host = hero.Army >= 0 ? ArmyById(hero.Army) : null;
        int via = -1;
        int destination = -1;
        foreach (int neighbour in _links[where])
        {
            if (_sea[neighbour] || explorer.Regions[neighbour] == RegionKnowledge.Unknown
                || (host is not null && !CanEnter(host, where, neighbour)))
            {
                continue;
            }

            foreach (int next in _links[neighbour])
            {
                if (_sea[next] || explorer.Regions[next] != RegionKnowledge.Unknown || Adjacent(where, next)
                    || (host is not null && !CanEnter(host, neighbour, next)))
                {
                    continue;
                }

                if (destination < 0 || next < destination || (next == destination && neighbour < via))
                {
                    via = neighbour;
                    destination = next;
                }
            }
        }

        return (via, destination);
    }
}
