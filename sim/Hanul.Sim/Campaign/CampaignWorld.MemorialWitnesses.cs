using Hanul.Sim.Campaign.People;

namespace Hanul.Sim.Campaign;

/// <summary>A local mourner whose fallen loved one can be named or passed over at the rite.</summary>
public readonly record struct MemorialWitness(int Person, int Fallen, bool Included, bool Family = false);

public sealed partial class CampaignWorld
{
    public const int OwnArmyMemorialMorale = 6;
    public const int SharedMemorialRepute = 4;
    private const int MemorialRegardDays = 120;
    private const int MemorialMourningDays = 48;
    private const int MemorialOmissionCost = 10;
    private const int DistantMemorialFavor = 5;

    public bool CanHonorOwnArmy(Character patron) =>
        ArmyLedBy(patron.Id) is { Node: >= 0, State: ArmyState.Idle } army && SideOf(army) >= 0;

    public IEnumerable<MemorialWitness> MemorialWitnesses(Character patron, bool ownArmyOnly)
    {
        if (ownArmyOnly && !CanHonorOwnArmy(patron))
            return [];

        int region = LocationOf(patron);
        if ((uint)region >= (uint)RegionCount || IsSea(region))
            return [];

        int side = ArmyLedBy(patron.Id) is { } own ? SideOf(own) : -1;
        return MemorialMourners(patron.Id, region, region, Day, ownArmyOnly ? side : null);
    }

    private IEnumerable<MemorialWitness> MemorialMourners(int patron, int heardAt, int battlefield, int riteDay, int? honoredSide)
    {
        foreach (Character person in _people)
        {
            if (person.Id == patron || !person.IsAlive || person.HeldBy >= 0 || person.TravelTo >= 0
                || LocationOf(person) != heardAt || !person.IsAdultAt(Day, DaysPerYear) || IsJailed(person)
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
                if (riteDay - grief.Day > MemorialMourningDays)
                    break;
                if (grief.Day > riteDay || grief.Kind != MemoryKind.MournedBattleDead || grief.Region != battlefield
                    || CharacterById(grief.Other) is not { IsAlive: false } fallen)
                {
                    continue;
                }

                bool included = honoredSide is null || fallen.Faction < 0 || fallen.Faction == honoredSide;
                if (soul.Memories.Any(memory => memory.Value == fallen.Id
                    && (memory.Kind is MemoryKind.HonoredMyFallen or MemoryKind.HeardMyFallenHonored
                        || !included && memory.Kind == MemoryKind.PassedOverMyFallen && memory.Other == patron)))
                {
                    continue;
                }

                bool family = grief.Value is (int)BondKind.Kin or (int)BondKind.Spouse;
                yield return new MemorialWitness(person.Id, fallen.Id, included, family);
                break;
            }
        }
    }

    private void HearSharedMemorial(Character patron, int town, Rumour rite)
    {
        MemorialWitness[] mourners = MemorialMourners(patron.Id, town, rite.Region, rite.Day, honoredSide: null).ToArray();
        RememberMemorialBetweenHouses(patron, rite.Region, mourners, heardFromAway: true);
        foreach (MemorialWitness mourner in mourners)
        {
            SoulOf(mourner.Person)!.Remember(new Memory(Day, MemoryKind.HeardMyFallenHonored, patron.Id, rite.Region, mourner.Fallen));
        }
    }

    private void RememberMemorialBetweenHouses(Character patron, int region, IReadOnlyList<MemorialWitness> witnesses, bool heardFromAway = false)
    {
        if (HouseOf(patron) is null)
            return;

        // An omission outweighs an inclusion if the same house remembers losses on both sides.
        var heard = new HashSet<int>();
        foreach (MemorialWitness witness in witnesses.Where(witness => witness.Family).OrderBy(witness => witness.Included))
        {
            if (CharacterById(witness.Person) is not { } person || person.House == patron.House
                || HouseOf(person) is null || !heard.Add(person.House))
            {
                continue;
            }

            var memorial = new HouseMemorial(witness.Person, witness.Fallen, region, witness.Included);
            HouseConnection prior = _houseConnections.GetValueOrDefault(HousePair(patron.House, person.House));
            bool repair = witness.Included && prior.Memorial is { Included: false } previous
                && previous.Fallen == witness.Fallen && previous.Region == region;
            if (heardFromAway && prior.Memorial is not null && !repair)
                continue;
            if (heardFromAway && repair)
                memorial = prior.Memorial!.Value with { Included = true };

            const int favor = 8;
            int regard = witness.Included ? favor + (repair ? MemorialOmissionCost : 0) : -MemorialOmissionCost;
            ApplyHouseDeed(patron, person, regard, memorial);
        }
    }

    public HouseMemorial? InheritedMemorialFor(Character speaker, Character other)
    {
        if (HouseConnectionOf(speaker, other) is not { Memorial: { } memorial })
            return null;

        bool ChildOfMourner(Character person) => person.Mother == memorial.Mourner || person.Father == memorial.Mourner;
        return ChildOfMourner(speaker)
            || (CharacterById(speaker.Mother) is { } mother && ChildOfMourner(mother))
            || (CharacterById(speaker.Father) is { } father && ChildOfMourner(father)) ? memorial : null;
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
        kind is MemoryKind.HonoredMyFallen or MemoryKind.PassedOverMyFallen or MemoryKind.HeardMyFallenHonored;
}
