using Hanul.Sim.Campaign.People;
using Hanul.Sim.Serialization;

namespace Hanul.Sim.Campaign;

public sealed partial class CampaignWorld
{
    private const uint HouseRepaymentsTag = 0x59415052; // RPAY
    private readonly record struct HouseRepayment(int Payer, int Recipient, int Day, int Silver);

    private bool InHouseLine(Character person, int house)
    {
        Span<HouseLineEntry> line = stackalloc HouseLineEntry[HouseLineSize];
        return FindHouseBranch(line[..DescribeHouseLine(person, line)], house) >= 0;
    }

    private bool RepaymentIsCurrent(HouseRepayment? repayment) =>
        repayment is { } deed && Day - deed.Day < 12 * DaysPerYear;

    private HouseSettlement RememberHouseSupport(HouseSettlement settlement, HouseConnection tie,
        Character payer, Character recipient, int silver)
    {
        var deed = new HouseRepayment(payer.Id, recipient.Id, Day, silver);
        return InHouseLine(payer, tie.HouseA) && InHouseLine(recipient, tie.HouseB)
            ? settlement with { FromA = deed } : settlement with { FromB = deed };
    }

    // The family that received the silver remembers. The story can pass independently down either side.
    public bool RemembersHouseSupport(Character recipient, Character payer) =>
        HouseConnectionOf(payer, recipient) is { Regard: > 0 } tie
        && HouseSupportCredit(payer, recipient, _houseSettlements.GetValueOrDefault((tie.HouseA, tie.HouseB))) > 0;

    private int HouseSupportCredit(Character payer, Character recipient, HouseSettlement state) =>
        Math.Max(CreditForRepayment(state.FromA, payer, recipient), CreditForRepayment(state.FromB, payer, recipient));

    private int CreditForRepayment(HouseRepayment? repayment, Character payer, Character recipient)
    {
        static bool PartOfStory(Character person, int witness) =>
            person.Id == witness || person.Mother == witness || person.Father == witness;

        if (!RepaymentIsCurrent(repayment) || repayment is not { } deed
            || !PartOfStory(payer, deed.Payer) || !PartOfStory(recipient, deed.Recipient))
            return 0;

        int credit = Math.Min(10, deed.Silver);
        return payer.Id == deed.Payer && recipient.Id == deed.Recipient ? credit : credit * 2 / 3;
    }

    private SimWriter? HouseRepaymentBlock()
    {
        var entries = _houseSettlements.Where(entry => entry.Value.FromA.HasValue || entry.Value.FromB.HasValue).ToArray();
        if (entries.Length == 0)
            return null;

        var block = new SimWriter();
        block.WriteUInt32(HouseRepaymentsTag);
        block.WriteInt32(entries.Length);
        foreach (var (key, state) in entries)
        {
            block.WriteInt32(key.A);
            block.WriteInt32(key.B);
            WriteRepayment(block, state.FromA);
            WriteRepayment(block, state.FromB);
        }
        return block;
    }

    private static void WriteRepayment(SimWriter block, HouseRepayment? repayment)
    {
        block.WriteInt32(repayment?.Payer ?? -1);
        if (repayment is { } deed)
        {
            block.WriteInt32(deed.Recipient);
            block.WriteInt32(deed.Day);
            block.WriteInt32(deed.Silver);
        }
    }

    private void LoadHouseRepayments(SimReader block, int settlements)
    {
        if (!block.TryReadTag(HouseRepaymentsTag))
            throw new InvalidDataException("Invalid house repayment section.");

        int count = block.ReadInt32();
        if (count < 1 || count > settlements)
            throw new InvalidDataException("Invalid house repayment count.");

        for (int i = 0; i < count; i++)
        {
            var key = (block.ReadInt32(), block.ReadInt32());
            if (!_houseSettlements.TryGetValue(key, out var state) || state.FromA.HasValue || state.FromB.HasValue)
                throw new InvalidDataException("Invalid house repayment key.");

            HouseRepayment? fromA = ReadRepayment(block);
            HouseRepayment? fromB = ReadRepayment(block);
            if (!fromA.HasValue && !fromB.HasValue)
                throw new InvalidDataException("Missing house repayment.");

            _houseSettlements[key] = state with { FromA = fromA, FromB = fromB };
        }

        if (!block.EndOfData)
            throw new InvalidDataException("Unexpected house repayment data.");
    }

    private HouseRepayment? ReadRepayment(SimReader block)
    {
        int payer = block.ReadInt32();
        if (payer == -1)
            return null;

        int recipient = block.ReadInt32();
        int day = block.ReadInt32();
        int silver = block.ReadInt32();
        if (CharacterById(payer) is null || CharacterById(recipient) is null || recipient == payer
            || day < 0 || day > Day || silver <= 0)
            throw new InvalidDataException("Invalid house repayment.");

        return new HouseRepayment(payer, recipient, day, silver);
    }
}
