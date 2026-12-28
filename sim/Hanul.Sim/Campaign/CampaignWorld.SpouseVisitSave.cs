using Hanul.Sim.Serialization;

namespace Hanul.Sim.Campaign;

public sealed partial class CampaignWorld
{
    private const uint SpouseVisitTag = 0x31565348; // HSV1

    private SimWriter? SpouseVisitBlock()
    {
        if (_spouseVisits.Count == 0)
            return null;
        var data = new SimWriter();
        foreach (var v in _spouseVisits)
        {
            data.WriteInt32(v.Battle);
            data.WriteInt32(v.Host);
            data.WriteInt32(v.Visitor);
            data.WriteInt32(v.OtherVisitor);
            data.WriteInt32(v.From);
            data.WriteInt32(v.Cover);
            data.WriteInt32(v.Round);
            data.WriteInt32((int)v.Stage);
            data.WriteInt32(v.Tick);
            data.WriteInt32(v.Due);
            data.WriteInt32((v.Promised ? 1 : 0) | (v.Met ? 2 : 0));
        }
        return data;
    }

    private void LoadSpouseVisits(SimReader reader)
    {
        _spouseVisits.Clear();
        if (!reader.TryReadTag(SpouseVisitTag)) return;
        var data = new SimReader(reader.ReadBytes());
        if (data.EndOfData) throw new InvalidDataException("Empty spouse visits.");
        var battles = new HashSet<int>();
        var activeTowns = new HashSet<int>();
        while (!data.EndOfData)
        {
            int battle = data.ReadInt32();
            int index = _letters.FindIndex(l => l.Battle == battle);
            if (!battles.Add(battle) || index < 0 || _letters[index] is not { InTransit: false,
                AwaitingSeal: false } letter || letter.Stage == LetterStage.Lost)
                throw new InvalidDataException("No matching visit invitation.");
            int host = data.ReadInt32(), visitor = data.ReadInt32(), other = data.ReadInt32();
            int from = data.ReadInt32(), cover = data.ReadInt32(), round = data.ReadInt32();
            VisitStage stage = (VisitStage)data.ReadInt32();
            int tick = data.ReadInt32(), due = data.ReadInt32(), flags = data.ReadInt32();
            int friend = host == letter.Carer ? letter.Guest : letter.Carer;
            var v = new SpouseVisit(battle, letter.Hero, host, visitor, friend, other, from, letter.From,
                cover, round, stage, tick, due, (flags & 1) != 0, (flags & 2) != 0);
            if ((uint)from >= (uint)RegionCount || _sea[from] || from == v.To || !Adjacent(from, v.To)
                || host != letter.Carer && host != letter.Guest
                || new HashSet<int> { host, friend, visitor, other, letter.Hero }.Count != 5
                || CharacterById(visitor) is not { } rider || CharacterById(other) is null
                || flags is < 0 or > 3 || round is < 1 or > 2 || !Enum.IsDefined(stage)
                || cover != v.Friend && (cover != letter.Hero || !v.Promised || round != 1)
                || round == 2 && !v.Promised || tick < letter.Tick || tick > Tick
                || (v.Finished ? due != tick : due <= Tick || !activeTowns.Add(from) || !activeTowns.Add(v.To))
                || stage == VisitStage.Outbound && v.Met || stage is VisitStage.Home or VisitStage.Together && !v.Met
                || stage == VisitStage.Together && (due - tick != FamilyTableHours * TicksPerHour || rider.Region != v.To)
                || stage == VisitStage.Stranded && (rider.Region != v.To || due - Tick > TicksPerHour)
                || v.OnRoad && (rider.ArriveTick != due - 1 || rider.TravelTo != v.Destination
                    || rider.Region != (stage == VisitStage.Returning ? v.To : from)))
                throw new InvalidDataException("Invalid spouse visit record.");
            _spouseVisits.Add(v);
        }
    }
}
