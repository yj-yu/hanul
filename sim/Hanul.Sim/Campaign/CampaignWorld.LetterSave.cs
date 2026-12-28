using Hanul.Sim.Serialization;

namespace Hanul.Sim.Campaign;

public sealed partial class CampaignWorld
{
    private const uint LetterTag = 0x31544c48; // HLT1

    // The fruit receipt supplies the immutable identities, so an old shipment can never
    // be relabelled with a different hero, governor or friend by the new section.
    private SimWriter? LetterBlock()
    {
        if (_letters.Count == 0)
            return null;
        var data = new SimWriter();
        foreach (var l in _letters)
        {
            data.WriteInt32(l.Battle);
            data.WriteInt32(l.To);
            data.WriteInt32(l.Faction);
            data.WriteInt32((int)l.Kind);
            data.WriteInt32((int)l.Stage);
            data.WriteInt32((int)l.Reply);
            data.WriteInt32(l.Node);
            data.WriteInt32(l.Next);
            data.WriteInt32(l.Due);
            data.WriteInt32(l.Sent);
            data.WriteInt32(l.Tick);
            data.WriteInt32(l.Amount);
            data.WriteInt32(l.Court);
            data.WriteInt32(l.Issuer);
            data.WriteInt32(l.Origin);
            data.WriteInt32(l.Portions);
            data.WriteInt32(l.Collecting ? 1 : 0);
        }
        return data;
    }

    private void LoadLetters(SimReader reader)
    {
        _letters.Clear();
        if (!reader.TryReadTag(LetterTag))
            return;
        var data = new SimReader(reader.ReadBytes());
        if (data.EndOfData)
            throw new InvalidDataException("Empty letter section.");
        var seen = new HashSet<int>();
        while (!data.EndOfData)
        {
            int battle = data.ReadInt32();
            if (!seen.Add(battle) || _fruitRuns.Find(f => f.Battle == battle) is not { Stage: FruitStage.Delivered } gift)
                throw new InvalidDataException("Invalid letter origin.");
            var l = new HearthLetter(battle, gift.Hero, gift.Carer, gift.Guest, gift.To, data.ReadInt32(), data.ReadInt32(),
                (LetterKind)data.ReadInt32(), (LetterStage)data.ReadInt32(), (LetterReply)data.ReadInt32(),
                data.ReadInt32(), data.ReadInt32(), data.ReadInt32(), data.ReadInt32(), data.ReadInt32(),
                data.ReadInt32(), data.ReadInt32(), gift.Faction, data.ReadInt32(), data.ReadInt32(), data.ReadInt32(),
                data.ReadInt32() switch { 0 => false, 1 => true, _ => throw new InvalidDataException("Invalid seal.") });
            if (!ValidLetter(l, gift))
                throw new InvalidDataException("Invalid letter record.");
            _letters.Add(l);
        }
    }

    private bool ValidLetter(HearthLetter l, FruitJourney gift)
    {
        bool Land(int id) => (uint)id < (uint)RegionCount && !_sea[id];
        bool grant = l.Reply == LetterReply.Grant;
        if (!Enum.IsDefined(l.Kind) || !Enum.IsDefined(l.Stage) || !Enum.IsDefined(l.Reply)
            || (uint)l.Faction >= (uint)_factions.Length || !Land(l.To) || !Land(l.Node) || !Land(l.Next)
            || l.Origin != l.From && l.Origin != gift.Home
            || l.Sent <= gift.Tick || l.Sent - gift.Tick > 30 * TicksPerDay
            || l.Tick < l.Sent || l.Tick > Tick || l.Due < l.Tick
            || l.Tick == l.Sent && (l.Node != l.Origin || l.Stage is not (LetterStage.Outbound or LetterStage.Lost)
                || l.Collecting != (l.Origin != l.From) || l.Court != -1)
            || l.Stage is not (LetterStage.Outbound or LetterStage.Lost) && l.Tick - l.Sent < TicksPerHour
            || l.Court != -1 && (!Land(l.Court) || l.Kind != LetterKind.Petition)
            || (grant ? l.Issuer < 0 || CharacterById(l.Issuer) == null : l.Issuer != -1)
            || l.Collecting && (l.Stage is not (LetterStage.Outbound or LetterStage.Lost) || l.Origin == l.From)
            || l.AwaitingSeal && Tick - l.Tick >= LetterSealDays * TicksPerDay)
            return false;
        bool settled = l.Stage is LetterStage.Served or LetterStage.Returned or LetterStage.Expired;
        if (l.Due - l.Sent > (LetterTravelDays + (settled ? LetterSealDays : 0)) * TicksPerDay
            || l.Stage == LetterStage.Served && (l.Portions < 1 || l.Amount != LetterKitchenCost)
            || l.Stage != LetterStage.Served && (l.Portions != 0
                || l.Amount != (l.Stage == LetterStage.Delivered && l.Reply == LetterReply.Help ? LetterGift(l) : 0)))
            return false;
        if (l.InTransit)
        {
            if (l.Due <= Tick || l.Due - l.Tick < TicksPerHour
                || (l.Next != l.Node ? !Adjacent(l.Node, l.Next) : l.Due - l.Tick != TicksPerHour))
                return false;
        }
        else if (l.Next != l.Node || l.Due != l.Tick || l.Stage != LetterStage.Lost && l.Node != l.From)
            return false;
        if (l.Stage == LetterStage.Lost)
            return l.Reply == LetterReply.Pending;
        if (l.Stage == LetterStage.Outbound)
            return l.Reply == LetterReply.Pending && l.Court == -1;
        if (l.Stage == LetterStage.Court)
            return l.Reply == LetterReply.Report && l.Court >= 0;
        if (settled && !grant)
            return false;
        return l.Reply switch
        {
            LetterReply.Help => l.Kind == LetterKind.Private,
            LetterReply.Refuse => l.Court == -1,
            LetterReply.Grant or LetterReply.Denied => l.Court >= 0,
            _ => false,
        };
    }
}
