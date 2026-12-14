using Hanul.Sim.Campaign.People;
using Hanul.Sim.Serialization;

namespace Hanul.Sim.Campaign;

public readonly record struct HouseSupportMemory(int Giver, int Receiver, int Day, int Silver);

public sealed partial class CampaignWorld
{
    private const uint HouseRepaymentsTag = 0x59415052; // RPAY
    private const uint HouseRepaymentHistoryTag = 0x32595052; // RPY2
    private const int HouseSupportYears = 12;
    private const int HouseSupportLegacyYears = 48;
    // A pact can normally be called in once every half year.
    private const int HouseSupportHistoryLimit = 2 * HouseSupportLegacyYears;
    private readonly record struct HouseRepayment(int Payer, int Recipient, int Day, int Silver);
    private readonly record struct HouseSupportMatch(HouseRepayment Deed, int Credit)
    {
        public HouseSupportMemory? Memory => Credit > 0
            ? new HouseSupportMemory(Deed.Payer, Deed.Recipient, Deed.Day, Deed.Silver)
            : null;
    }

    private bool InHouseLine(Character person, int house)
    {
        Span<HouseLineEntry> line = stackalloc HouseLineEntry[HouseLineSize];
        return FindHouseBranch(line[..DescribeHouseLine(person, line)], house) >= 0;
    }

    private bool RepaymentCanBeInherited(HouseRepayment deed) => Day - deed.Day < HouseSupportLegacyYears * DaysPerYear;

    private HouseRepayment[]? RetainCurrentRepayments(HouseRepayment[]? history)
    {
        if (history is null || RepaymentCanBeInherited(history[0]))
            return history;

        int firstCurrent = Array.FindIndex(history, RepaymentCanBeInherited);
        return firstCurrent < 0 ? null : history[firstCurrent..];
    }

    private HouseRepayment[] AppendHouseSupport(HouseRepayment[]? history, HouseRepayment deed)
    {
        history = RetainCurrentRepayments(history);
        if (history is null)
            return [deed];

        return history.Length < HouseSupportHistoryLimit ? [..history, deed] : [..history.AsSpan(1), deed];
    }

    private HouseSettlement RememberHouseSupport(HouseSettlement settlement, HouseConnection tie,
        Character payer, Character recipient, int silver)
    {
        var deed = new HouseRepayment(payer.Id, recipient.Id, Day, silver);
        return InHouseLine(payer, tie.HouseA) && InHouseLine(recipient, tie.HouseB)
            ? settlement with { FromA = AppendHouseSupport(settlement.FromA, deed) }
            : settlement with { FromB = AppendHouseSupport(settlement.FromB, deed) };
    }

    // The family that received the silver remembers. The story can pass independently down either side.
    public bool RemembersHouseSupport(Character recipient, Character payer) =>
        RememberedHouseSupport(recipient, payer) is not null;

    public HouseSupportMemory? RememberedHouseSupport(Character recipient, Character payer) =>
        RememberedHouseSupportMatch(recipient, payer).Memory;

    private HouseSupportMatch RememberedHouseSupportMatch(Character recipient, Character payer)
    {
        if (HouseConnectionOf(payer, recipient) is not { Regard: > 0 } tie)
            return default;

        HouseSettlement state = _houseSettlements.GetValueOrDefault((tie.HouseA, tie.HouseB));
        return BestHouseSupport(payer, recipient, state);
    }

    private int HouseSupportCredit(Character payer, Character recipient, HouseSettlement state) =>
        BestHouseSupport(payer, recipient, state).Credit;

    private HouseSupportMatch BestHouseSupport(Character payer, Character recipient, HouseSettlement state) =>
        FindHouseSupport(state.FromB, payer, recipient, FindHouseSupport(state.FromA, payer, recipient, default));

    private HouseSupportMatch FindHouseSupport(HouseRepayment[]? history, Character payer, Character recipient,
        HouseSupportMatch best)
    {
        if (history is null)
            return best;

        foreach (HouseRepayment deed in history)
        {
            int payerDepth = HouseSupportWitnessDepth(payer, deed.Payer);
            int recipientDepth = HouseSupportWitnessDepth(recipient, deed.Recipient);
            if (payerDepth < 0 || recipientDepth < 0)
                continue;

            int depth = Math.Max(payerDepth, recipientDepth);
            int memoryYears = depth switch { 0 => HouseSupportYears, 1 => 2 * HouseSupportYears, _ => HouseSupportLegacyYears };
            if (Day - deed.Day >= memoryYears * DaysPerYear)
                continue;

            int silver = Math.Min(10, deed.Silver);
            int credit = depth switch { 0 => silver, 1 => silver * 2 / 3, _ => silver / 2 };
            if (credit > best.Credit || credit > 0 && credit == best.Credit && deed.Day > best.Deed.Day)
                best = new HouseSupportMatch(deed, credit);
        }
        return best;
    }

    private int HouseSupportWitnessDepth(Character person, int witness)
    {
        if (person.Id == witness)
            return 0;
        if (ParentWasWitness(person))
            return 1;
        if ((CharacterById(person.Father) is { } father && ParentWasWitness(father))
            || (CharacterById(person.Mother) is { } mother && ParentWasWitness(mother)))
            return 2;
        return -1;

        bool ParentWasWitness(Character child) => child.Father == witness || child.Mother == witness;
    }

    private SimWriter? HouseRepaymentBlock()
    {
        var entries = _houseSettlements.Where(entry => entry.Value.FromA is not null || entry.Value.FromB is not null).ToArray();
        if (entries.Length == 0)
            return null;

        // Keep the original bytes for a world with no more than one deed in either direction.
        bool legacy = !entries.Any(entry => entry.Value.FromA is { Length: > 1 } || entry.Value.FromB is { Length: > 1 });
        var block = new SimWriter();
        block.WriteUInt32(legacy ? HouseRepaymentsTag : HouseRepaymentHistoryTag);
        block.WriteInt32(entries.Length);
        foreach (var (key, state) in entries)
        {
            block.WriteInt32(key.A);
            block.WriteInt32(key.B);
            WriteRepaymentHistory(block, state.FromA, legacy);
            WriteRepaymentHistory(block, state.FromB, legacy);
        }
        return block;
    }

    private static void WriteRepaymentHistory(SimWriter block, HouseRepayment[]? history, bool legacy)
    {
        if (!legacy)
            block.WriteInt32(history?.Length ?? 0);
        if (history is null)
        {
            if (legacy)
                block.WriteInt32(-1);
            return;
        }

        foreach (HouseRepayment deed in history)
        {
            block.WriteInt32(deed.Payer);
            block.WriteInt32(deed.Recipient);
            block.WriteInt32(deed.Day);
            block.WriteInt32(deed.Silver);
        }
    }

    private void LoadHouseRepayments(SimReader block, int settlements)
    {
        bool legacy = block.TryReadTag(HouseRepaymentsTag);
        if (!legacy && !block.TryReadTag(HouseRepaymentHistoryTag))
            throw new InvalidDataException("Invalid house repayment section.");

        int count = block.ReadInt32();
        if (count < 1 || count > settlements)
            throw new InvalidDataException("Invalid house repayment count.");

        for (int i = 0; i < count; i++)
        {
            var key = (block.ReadInt32(), block.ReadInt32());
            if (!_houseSettlements.TryGetValue(key, out var state) || state.FromA is not null || state.FromB is not null)
                throw new InvalidDataException("Invalid house repayment key.");

            HouseRepayment[]? fromA = ReadRepaymentHistory(block, legacy);
            HouseRepayment[]? fromB = ReadRepaymentHistory(block, legacy);
            if (fromA is null && fromB is null)
                throw new InvalidDataException("Missing house repayment.");

            _houseSettlements[key] = state with { FromA = fromA, FromB = fromB };
        }

        if (!block.EndOfData)
            throw new InvalidDataException("Unexpected house repayment data.");
    }

    private HouseRepayment[]? ReadRepaymentHistory(SimReader block, bool legacy)
    {
        if (legacy)
        {
            int payer = block.ReadInt32();
            return payer == -1 ? null : [ReadRepayment(block, payer)];
        }

        int count = block.ReadInt32();
        if (count < 0 || count > HouseSupportHistoryLimit)
            throw new InvalidDataException("Invalid house repayment history length.");
        if (count == 0)
            return null;

        var history = new HouseRepayment[count];
        for (int i = 0; i < count; i++)
        {
            history[i] = ReadRepayment(block, block.ReadInt32());
            if (i > 0 && history[i].Day < history[i - 1].Day)
                throw new InvalidDataException("Unordered house repayment history.");
        }
        return history;
    }

    private HouseRepayment ReadRepayment(SimReader block, int payer)
    {
        int recipient = block.ReadInt32();
        int day = block.ReadInt32();
        int silver = block.ReadInt32();
        if (CharacterById(payer) is null || CharacterById(recipient) is null || recipient == payer
            || day < 0 || day > Day || silver <= 0)
            throw new InvalidDataException("Invalid house repayment.");

        return new HouseRepayment(payer, recipient, day, silver);
    }
}
