using Hanul.Sim.Campaign.People;
using Hanul.Sim.Core;

namespace Hanul.Sim.Campaign;

public readonly record struct MemorialInvitation(int Mourner, int Fallen, int Town, int DueDay);

public sealed record HearMemorialStoryCommand : SimCommand
{
    public required MemorialInvitation Invitation { get; init; }
}

public sealed partial class CampaignWorld
{
    private const int MemorialVisitDays = 21;
    public const int MemorialStoryHours = 1;

    private void InviteMemorialVisit(Character patron, int town, IReadOnlyList<MemorialWitness> mourners)
    {
        if (!IsHero(patron.Id) || SoulOf(patron.Id) is not { } soul)
            return;

        // One family speaks for this town. The invitation gives the town they named even if they later travel.
        foreach (MemorialWitness mourner in mourners)
        {
            if (!mourner.Family || soul.Memories.Any(memory => memory.Other == mourner.Person && memory.Value == mourner.Fallen
                && memory.Kind is MemoryKind.MemorialVisitInvitation or MemoryKind.MemorialStoryHeard))
                continue;

            soul.Memories.RemoveAll(memory => memory.Kind == MemoryKind.MemorialVisitInvitation && memory.Other == mourner.Person);
            soul.Remember(new Memory(Day, MemoryKind.MemorialVisitInvitation, mourner.Person, town, mourner.Fallen));
            if (ExplorerOf(patron.Id) is { } map && map.Regions[town] == RegionKnowledge.Unknown)
                map.Regions[town] = RegionKnowledge.Known;
            break;
        }
    }

    public IEnumerable<MemorialInvitation> MemorialInvitations(Character hero)
    {
        if (!IsHero(hero.Id) || !hero.IsAlive || SoulOf(hero.Id) is not { } soul)
            yield break;

        foreach (Memory memory in soul.Memories)
        {
            if (memory.Kind == MemoryKind.MemorialVisitInvitation && memory.Day <= Day && Day - memory.Day <= MemorialVisitDays
                && HasTown(memory.Region) && CharacterById(memory.Other) is { IsAlive: true }
                && CharacterById(memory.Value) is { IsAlive: false })
            {
                yield return new MemorialInvitation(memory.Other, memory.Value, memory.Region, memory.Day + MemorialVisitDays);
            }
        }
    }

    public bool CanHearMemorialStory(Character hero, MemorialInvitation invitation) =>
        MemorialInvitations(hero).Contains(invitation)
        && Tick + (long)MemorialStoryHours * TicksPerHour <= ((long)invitation.DueDay + 1) * TicksPerDay
        && LocationOf(hero) == invitation.Town
        && CharacterById(invitation.Mourner) is { } mourner && LocationOf(mourner) == invitation.Town
        && CanMeetForMemorial(hero) && CanMeetForMemorial(mourner);

    private bool CanMeetForMemorial(Character person) => CanDiscussRumour(person)
        && IsStationaryMemorialVisitor(person);

    private bool IsStationaryMemorialVisitor(Character person)
    {
        Character traveler = CharacterById(person.Follows) ?? person;
        return traveler.TravelTo < 0
            && (ArmyById(traveler.Army) ?? OfficerArmyOf(traveler)) is not { State: not ArmyState.Idle };
    }

    private void HearMemorialStory(HearMemorialStoryCommand command)
    {
        MemorialInvitation visit = command.Invitation;
        if (CharacterById(HeroOf(command.PlayerId)) is not { } hero || !CanHearMemorialStory(hero, visit)
            || CharacterById(visit.Mourner) is not { } mourner)
            return;

        Soul soul = SoulOf(hero.Id)!;
        soul.Memories.RemoveAll(memory => memory.Kind == MemoryKind.MemorialVisitInvitation
            && memory.Other == visit.Mourner && memory.Region == visit.Town && memory.Value == visit.Fallen);
        soul.Remember(new Memory(Day, MemoryKind.MemorialStoryHeard, visit.Mourner, visit.Town, visit.Fallen));
        LifeOrNew(hero).BusyUntil = Tick + MemorialStoryHours * TicksPerHour;
        LifeOrNew(mourner).BusyUntil = Tick + MemorialStoryHours * TicksPerHour;
        SoulOf(mourner.Id)?.Remember(new Memory(Day, MemoryKind.MemorialStoryShared, hero.Id, visit.Town, visit.Fallen));
        AddStress(mourner, -6);
        mourner.ChangeRelation(hero.Id, 7);
    }
}
