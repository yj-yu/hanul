using Hanul.Sim.Campaign.People;
using Hanul.Sim.Serialization;

namespace Hanul.Sim.Campaign;

public enum BattlePledge : byte
{
    None,
    Homecoming,
    Victory,
}

public readonly record struct PledgeChoice(int Army, BattlePledge Kind);

/// <summary>Required counts the commander's own soldiers, excluding any borrowed garrison.
/// Trust is the signed modifier already included in Spirit. Witness is -1 for an unwitnessed pledge.</summary>
public readonly record struct PledgeOffer(int Commander, int Witness, int Deployed, int Required, int Spirit, int Trust);

public sealed partial class CampaignWorld
{
    public const int PledgeDays = 60;
    public const int HomecomingRewardDays = 7;
    private const uint HomecomingTag = 0x31434D48; // HMC1
    private readonly SortedList<(int Commander, int Region), int> _homecomings = new();

    /// <summary>Quote the terms without making a promise, taking a random draw, or changing the army.</summary>
    public PledgeOffer? PledgeFor(PendingBattle battle, PledgeChoice choice)
    {
        ArgumentNullException.ThrowIfNull(battle);
        if (choice.Kind is not (BattlePledge.Homecoming or BattlePledge.Victory)
            || (choice.Army != battle.ArmyA && choice.Army != battle.ArmyB)
            || (uint)battle.Region >= (uint)_regions.Length || IsSea(battle.Region)
            || ArmyById(choice.Army) is not { IsAlive: true, Militia: false, Outlaw: false } army
            || CharacterById(army.General) is not { IsAlive: true } commander)
        {
            return null;
        }

        int deployed = army.Strength;
        if (deployed <= 0)
        {
            return null;
        }

        Character? witness = PledgeWitness(army, battle.Region);
        int relation = witness?.RelationWith(commander.Id) ?? 0;
        Memory? last = LastPledge(commander.Id);
        bool broken = last is { Kind: MemoryKind.BattlePledgeBroken };
        // A witness who was let down will only put their seal on a promise to bring the troops home.
        if (broken && choice.Kind == BattlePledge.Victory && witness is not null && last?.Other == witness.Id)
            return null;
        int trust = (last is null ? 0 : broken ? -4 : 2) + (relation >= 25 ? 1 : relation <= -25 ? -1 : 0);
        int spirit = Math.Max(0, (choice.Kind == BattlePledge.Victory ? 4 : 2) + trust);
        return new PledgeOffer(commander.Id, witness?.Id ?? -1, deployed, deployed - deployed / 4, spirit, trust);
    }

    private Character? PledgeWitness(Army army, int region)
    {
        // Resolve ties by character id. Prefer a person riding with the commander, then a
        // resident of this battlefield, then someone at the court receiving the dispatch.
        int side = SideOf(army);
        Character? local = null;
        Character? court = null;
        foreach (Character person in _people)
        {
            if (person.Id == army.General || !person.IsAlive || person.Army >= 0 || person.HeldBy >= 0
                || person.Post is CharacterPost.Child or CharacterPost.Prisoner || person.TravelTo >= 0
                || !person.IsAdultAt(Day, DaysPerYear) || IsJailed(person))
            {
                continue;
            }

            if (person.Follows == army.General || SoulOf(person.Id)?.Officer == army.Id)
            {
                return person;
            }
            if (person.Follows >= 0 || IsOfficer(person) || (person.Faction >= 0 && person.Faction != side))
            {
                continue;
            }

            if (person.Region == region)
            {
                local ??= person;
            }
            if (side >= 0 && person.Faction == side)
            {
                court ??= person;
            }
        }

        return local ?? court;
    }

    private Memory? LastPledge(int commander)
    {
        if (SoulOf(commander) is { } soul)
        {
            // A later promise replaces the old verdict, even if both were made on the same day.
            for (int i = soul.Memories.Count - 1; i >= 0; i--)
            {
                Memory memory = soul.Memories[i];
                if (memory.Kind is MemoryKind.BattlePledgeKept or MemoryKind.BattlePledgeBroken)
                {
                    return Day - memory.Day < PledgeDays ? memory : null;
                }
            }
        }

        return null;
    }

    /// <summary>A village celebrates one homecoming until a week passes without another.
    /// Changing witnesses or interleaving a different pledge does not reset its memory.</summary>
    public bool HasRecentHomecoming(int commander, int region)
    {
        if (_homecomings.TryGetValue((commander, region), out int day))
            return Day - day < HomecomingRewardDays;

        // Older saves have only personal memories. A preview must not mutate their state or hash.
        if (SoulOf(commander) is not { } soul)
            return false;
        for (int i = soul.Memories.Count - 1; i >= 0; i--)
        {
            Memory memory = soul.Memories[i];
            if (Day - memory.Day >= HomecomingRewardDays)
                break;
            if (memory.Region == region && memory.Kind == MemoryKind.BattlePledgeKept
                && memory.Value == (int)BattlePledge.Homecoming)
                return true;
        }
        return false;
    }

    private void PruneHomecomings()
    {
        // Called at the end of the day, before the simulation advances its tick.
        int nextDay = (Tick + 1) / TicksPerDay;
        for (int i = _homecomings.Count - 1; i >= 0; i--)
            if (nextDay - _homecomings.Values[i] >= HomecomingRewardDays)
                _homecomings.RemoveAt(i);
    }

    // The village keeps its own record even after the commander's sixteen memories have turned over.
    // The same sorted triplets feed the save and the state hash. Empty ledgers add no bytes.
    private SimWriter? HomecomingBlock()
    {
        if (_homecomings.Count == 0)
            return null;
        SimWriter? block = null;
        for (int i = 0; i < _homecomings.Count; i++)
        {
            int day = _homecomings.Values[i];
            if (Day - day >= HomecomingRewardDays)
                continue;
            var key = _homecomings.Keys[i];
            block ??= new SimWriter(_homecomings.Count * 3 * sizeof(int));
            block.WriteInt32(key.Commander);
            block.WriteInt32(key.Region);
            block.WriteInt32(day);
        }
        return block;
    }

    private void LoadHomecomings(SimReader reader)
    {
        _homecomings.Clear();
        if (!reader.TryReadTag(HomecomingTag))
            return;
        var block = new SimReader(reader.ReadBytes());
        const int size = 3 * sizeof(int);
        if (block.Remaining == 0 || block.Remaining % size != 0 || block.Remaining / size > (long)_people.Count * _regions.Length)
            throw new InvalidDataException("Invalid homecoming count.");
        while (!block.EndOfData)
        {
            var key = (Commander: block.ReadInt32(), Region: block.ReadInt32());
            int day = block.ReadInt32();
            if (CharacterById(key.Commander) is null || (uint)key.Region >= (uint)_regions.Length || IsSea(key.Region)
                || day < 0 || day > Day || Day - day >= HomecomingRewardDays
                || (_homecomings.Count != 0 && key.CompareTo(_homecomings.Keys[^1]) <= 0))
                throw new InvalidDataException("Invalid homecoming record.");
            _homecomings.Add(key, day);
        }
    }

    /// <summary>Returning soldiers can sketch the field through the witness who signed for them.
    /// The latest promise supersedes the old one. A captive or a new enemy cannot pass on the map.</summary>
    public Character? PledgeSurveyor(int commander, int region)
    {
        if (LastPledge(commander) is not { Kind: MemoryKind.BattlePledgeKept, Value: (int)BattlePledge.Homecoming } last
            || last.Region != region || CharacterById(commander) is not { IsAlive: true } signer
            || CharacterById(last.Other) is not { IsAlive: true, HeldBy: < 0 } witness
            || witness.Post == CharacterPost.Prisoner || IsJailed(witness)
            || RememberedPledge(witness.Id, commander) is not { Kind: MemoryKind.WitnessedBattlePledgeKept } memory
            || memory.Day != last.Day || memory.Region != region || memory.Value != last.Value)
            return null;

        int service = ServiceOf(witness);
        return service < 0 || service == ServiceOf(signer) ? witness : null;
    }

    public Memory? RememberedPledge(int witness, int commander)
    {
        if (SoulOf(witness) is not { } soul)
            return null;
        for (int i = soul.Memories.Count - 1; i >= 0; i--)
        {
            Memory memory = soul.Memories[i];
            if (Day - memory.Day >= PledgeDays)
                break;
            if (memory.Other == commander && memory.Kind is MemoryKind.WitnessedBattlePledgeKept or MemoryKind.WitnessedBattlePledgeBroken)
                return memory;
        }

        return null;
    }

    /// <summary>Use the original signatories even if applying losses has already unseated the commander.</summary>
    internal void SettlePledge(PledgeChoice choice, PledgeOffer offer, int region, int survivors, bool won)
    {
        if (choice.Kind is not (BattlePledge.Homecoming or BattlePledge.Victory)
            || CharacterById(offer.Commander) is not { IsAlive: true } commander)
        {
            return;
        }

        bool homecoming = choice.Kind == BattlePledge.Homecoming;
        bool kept = homecoming ? survivors >= offer.Required : won;
        // A fresh verdict still repairs trust, updates the field survey and leaves both memories.
        bool repeat = homecoming && kept && HasRecentHomecoming(commander.Id, region);
        if (homecoming && kept)
            _homecomings[(commander.Id, region)] = Day;
        int change;
        if (repeat)
        {
            change = 0;
        }
        else if (homecoming)
        {
            int before = GratitudeOf(commander.Id, region);
            int after = Math.Clamp(before + (kept ? 4 : -6), 0, MaxGratitude);
            change = after - before;
            if (change != 0)
            {
                // Settlement is not a good turn and must not restart its cooldown.
                int index = GratitudeIndex(commander.Id, region);
                int lastDay = index >= 0 ? _gratitude[index].LastDay : Day - KindnessEvery;
                SetGratitude(new Gratitude(commander.Id, region, after, lastDay));
            }
        }
        else if (HouseOf(commander) is { } house)
        {
            int before = house.Prestige;
            AddPrestige(house, kept ? 3 : -5);
            change = house.Prestige - before;
            if (!kept)
            {
                commander.Fame = Math.Max(0, commander.Fame - 4);
            }
        }
        else
        {
            int before = commander.Fame;
            commander.Fame = Math.Max(0, before + (kept ? 3 : -5));
            change = commander.Fame - before;
        }

        MemoryKind result = kept ? MemoryKind.BattlePledgeKept : MemoryKind.BattlePledgeBroken;
        SoulOf(commander.Id)?.Remember(new Memory(Day, result, offer.Witness, region, (int)choice.Kind));
        if (kept && !repeat)
        {
            AddStress(commander, -2);
        }
        int regard = 0;
        if (CharacterById(offer.Witness) is { IsAlive: true } witness)
        {
            MemoryKind seen = kept ? MemoryKind.WitnessedBattlePledgeKept : MemoryKind.WitnessedBattlePledgeBroken;
            SoulOf(witness.Id)?.Remember(new Memory(Day, seen, commander.Id, region, (int)choice.Kind));
            if (!repeat)
            {
                int before = witness.RelationWith(commander.Id);
                witness.ChangeRelation(commander.Id, kept ? 4 : -8);
                regard = witness.RelationWith(commander.Id) - before;
                if (kept)
                {
                    AddStress(witness, -1);
                }
            }
        }

        CampaignEventKind kind = kept ? CampaignEventKind.BattlePledgeKept : CampaignEventKind.BattlePledgeBroken;
        _events.Add(new CampaignEvent(Tick, kind, region, choice.Army, -1, commander.Faction,
            commander.Id, offer.Witness, People: survivors, Value: (int)choice.Kind, Amount: change) { WitnessRegard = regard });
    }
}
