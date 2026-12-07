using Hanul.Sim.Campaign.People;

namespace Hanul.Sim.Campaign;

/// <summary>A local mourner whose fallen loved one can be named or passed over at the rite.</summary>
public readonly record struct MemorialWitness(int Person, int Fallen, bool Included);

public sealed partial class CampaignWorld
{
    public const int OwnArmyMemorialMorale = 6;
    public const int SharedMemorialRepute = 4;
    private const int MemorialRegardDays = 120;
    private const int MemorialMourningDays = 48;

    public bool CanHonorOwnArmy(Character patron) =>
        ArmyLedBy(patron.Id) is { Node: >= 0, State: ArmyState.Idle } army && SideOf(army) >= 0;

    public IEnumerable<MemorialWitness> MemorialWitnesses(Character patron, bool ownArmyOnly)
    {
        if (ownArmyOnly && !CanHonorOwnArmy(patron))
            yield break;

        int region = LocationOf(patron);
        if ((uint)region >= (uint)RegionCount || IsSea(region))
            yield break;

        int side = ArmyLedBy(patron.Id) is { } own ? SideOf(own) : -1;
        foreach (Character person in _people)
        {
            if (person.Id == patron.Id || !person.IsAlive || person.HeldBy >= 0 || person.TravelTo >= 0
                || LocationOf(person) != region || !person.IsAdultAt(Day, DaysPerYear) || IsJailed(person)
                || SoulOf(person.Id) is not { } soul)
            {
                continue;
            }

            Character traveler = CharacterById(person.Follows) ?? person;
            if (traveler.TravelTo >= 0 || (ArmyById(traveler.Army) ?? OfficerArmyOf(traveler)) is { State: not ArmyState.Idle })
                continue;

            for (int i = soul.Memories.Count - 1; i >= 0; i--)
            {
                Memory grief = soul.Memories[i];
                if (Day - grief.Day > MemorialMourningDays)
                    break;

                if (grief.Kind != MemoryKind.MournedBattleDead || grief.Region != region
                    || CharacterById(grief.Other) is not { IsAlive: false } fallen)
                {
                    continue;
                }

                bool included = !ownArmyOnly || fallen.Faction < 0 || fallen.Faction == side;
                if (soul.Memories.Any(memory => memory.Value == fallen.Id
                    && (memory.Kind == MemoryKind.HonoredMyFallen
                        || !included && memory.Kind == MemoryKind.PassedOverMyFallen && memory.Other == patron.Id)))
                {
                    continue;
                }

                yield return new MemorialWitness(person.Id, fallen.Id, included);
                break;
            }
        }
    }

    public Memory? RememberedMemorial(int witness, int patron, int days = MemorialRegardDays)
    {
        if (SoulOf(witness) is not { } soul)
            return null;

        for (int i = soul.Memories.Count - 1; i >= 0; i--)
        {
            Memory memory = soul.Memories[i];
            if (Day - memory.Day > days)
                break;

            if (memory.Other == patron && IsMemorialWitnessMemory(memory.Kind))
                return memory;
        }

        return null;
    }

    private static bool IsMemorialWitnessMemory(MemoryKind kind) =>
        kind is MemoryKind.HonoredMyFallen or MemoryKind.PassedOverMyFallen;
}
