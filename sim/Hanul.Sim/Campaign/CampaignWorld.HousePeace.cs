using Hanul.Sim.Campaign.People;
using Hanul.Sim.Serialization;

namespace Hanul.Sim.Campaign;

public readonly record struct HousePeace(int HouseA, int HouseB, int WitnessA, int WitnessB,
    int DelegateA, int DelegateB, int Region, int Day);

public readonly record struct HousePeaceRecord(HousePeace Peace, int OtherHouse, HouseTieBranch Branch, bool FeudReturned);

public sealed partial class CampaignWorld
{
    private const uint HousePeaceTag = 0x43414550; // PEAC
    private const int RememberedHousePeaceTrust = 6;
    private readonly SortedDictionary<(int A, int B), HousePeace> _housePeace = new();

    private void RememberHousePeace(HouseConnection source, Character first, Character second, int region) =>
        _housePeace[(source.HouseA, source.HouseB)] = new HousePeace(source.HouseA, source.HouseB,
            source.WitnessA, source.WitnessB, first.Id, second.Id, region, Day);

    /// <summary>The last reconciliation for each pair of houses, including a person's inherited lines.</summary>
    public IReadOnlyList<HousePeaceRecord> HousePeaceOf(Character person)
    {
        if (_housePeace.Count == 0)
            return [];

        Span<HouseLineEntry> line = stackalloc HouseLineEntry[HouseLineSize];
        line = line[..DescribeHouseLine(person, line)];
        var records = new List<HousePeaceRecord>();
        foreach (var (pair, peace) in _housePeace)
        {
            int first = FindHouseBranch(line, pair.A);
            int second = FindHouseBranch(line, pair.B);
            if (first < 0 && second < 0)
                continue;

            bool fromFirst = first >= 0 && (second < 0 || first <= second);
            bool renewed = _houseConnections.TryGetValue(pair, out HouseConnection tie) && HouseRegard(tie) < 0;
            records.Add(new HousePeaceRecord(peace, fromFirst ? pair.B : pair.A,
                line[fromFirst ? first : second].Branch, renewed));
        }

        return records;
    }

    /// <summary>The latest peace that two people remember from opposite sides of their family lines.</summary>
    public (HousePeace Peace, int? FeudDay)? HousePeaceBetween(Character first, Character second)
    {
        if (_housePeace.Count == 0 || first.Id == second.Id || !first.IsAlive || !second.IsAlive)
            return null;

        Span<HouseLineEntry> firstLine = stackalloc HouseLineEntry[HouseLineSize];
        Span<HouseLineEntry> secondLine = stackalloc HouseLineEntry[HouseLineSize];
        firstLine = firstLine[..DescribeHouseLine(first, firstLine)];
        secondLine = secondLine[..DescribeHouseLine(second, secondLine)];
        HousePeace? latest = null;
        foreach (HouseLineEntry home in firstLine)
        {
            foreach (HouseLineEntry guest in secondLine)
            {
                var pair = HousePair(home.House, guest.House);
                if (home.House == guest.House || !_housePeace.TryGetValue(pair, out HousePeace peace)
                    || FindHouseBranch(firstLine, guest.House) >= 0 && FindHouseBranch(secondLine, home.House) >= 0)
                    continue;

                if (latest is not { } prior || peace.Day > prior.Day
                    || peace.Day == prior.Day && pair.CompareTo((prior.HouseA, prior.HouseB)) < 0)
                    latest = peace;
            }
        }

        if (latest is not { } agreement)
            return null;

        int? feudDay = _houseConnections.TryGetValue((agreement.HouseA, agreement.HouseB), out HouseConnection tie)
            && HouseRegard(tie) < 0 ? tie.Day : null;
        return (agreement, feudDay);
    }

    public HousePeace? HousePeacePrecedent(PendingCourtEvent pending) =>
        CharacterById(pending.Subject) is { } subject && CharacterById(pending.Other) is { } other
        && _content.TryGetCourtEvent(pending.EventId, out var def) && def is not null && IsHouseMatter(def)
        && ActiveHouseMatter(pending, def, subject, other) is { } matter
        && _housePeace.TryGetValue((matter.Tie.HouseA, matter.Tie.HouseB), out HousePeace peace) ? peace : null;

    private SimWriter? HousePeaceBlock()
    {
        if (_housePeace.Count == 0)
            return null;

        var block = new SimWriter();
        block.WriteInt32(_housePeace.Count);
        foreach (HousePeace peace in _housePeace.Values)
        {
            block.WriteInt32(peace.HouseA);
            block.WriteInt32(peace.HouseB);
            block.WriteInt32(peace.WitnessA);
            block.WriteInt32(peace.WitnessB);
            block.WriteInt32(peace.DelegateA);
            block.WriteInt32(peace.DelegateB);
            block.WriteInt32(peace.Region);
            block.WriteInt32(peace.Day);
        }
        return block;
    }

    private void LoadHousePeace(SimReader reader)
    {
        _housePeace.Clear();
        if (!reader.TryReadTag(HousePeaceTag))
            return;

        var block = new SimReader(reader.ReadBytes());
        int count = block.ReadInt32();
        if (count < 1 || count > (long)_houses.Count * (_houses.Count - 1) / 2 || count > block.Remaining / (8 * sizeof(int)))
            throw new InvalidDataException("Invalid house peace count.");

        for (int i = 0; i < count; i++)
        {
            var peace = new HousePeace(block.ReadInt32(), block.ReadInt32(), block.ReadInt32(), block.ReadInt32(),
                block.ReadInt32(), block.ReadInt32(), block.ReadInt32(), block.ReadInt32());
            if (peace.HouseA < 0 || peace.HouseA >= peace.HouseB || peace.HouseB >= _houses.Count
                || peace.Day < 0 || peace.Day > Day || !HasTown(peace.Region)
                || peace.WitnessA == peace.WitnessB || peace.DelegateA == peace.DelegateB
                || CharacterById(peace.WitnessA) is null || CharacterById(peace.WitnessB) is null
                || CharacterById(peace.DelegateA) is null || CharacterById(peace.DelegateB) is null
                || !_housePeace.TryAdd((peace.HouseA, peace.HouseB), peace))
                throw new InvalidDataException("Invalid house peace entry.");
        }

        if (!block.EndOfData)
            throw new InvalidDataException("Unexpected house peace data.");
    }
}
