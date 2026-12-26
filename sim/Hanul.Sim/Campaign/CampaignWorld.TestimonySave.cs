using Hanul.Sim.Serialization;

namespace Hanul.Sim.Campaign;

public sealed partial class CampaignWorld
{
    private const uint TestimonyTag = 0x31545354; // TST1

    private SimWriter? TestimonyBlock()
    {
        if (_testimonies.Count == 0) return null;
        var data = new SimWriter();
        foreach (var t in _testimonies)
        {
            data.WriteInt32(t.Hero);
            data.WriteInt32(t.Witness);
            data.WriteInt32(t.Listener);
            data.WriteInt32(t.Town);
            data.WriteInt32(t.Region);
            data.WriteInt32(t.Faction);
            data.WriteInt32(t.PledgeDay);
            data.WriteInt32((int)t.Meal);
            data.WriteInt32(t.Portions);
            data.WriteInt32(t.Silver);
            data.WriteInt32(t.Opened);
            data.WriteInt32(t.Tick);
            data.WriteInt32((int)t.Stage);
            data.WriteInt32(t.Diverted);
            data.WriteInt32(t.Grain);
            data.WriteInt32((int)t.Verdict);
        }
        return data;
    }

    private void LoadTestimonies(SimReader reader)
    {
        _testimonies.Clear();
        if (!reader.TryReadTag(TestimonyTag)) return;
        var bytes = reader.ReadBytes();
        if (bytes.Length == 0 || bytes.Length % 64 != 0)
            throw new InvalidDataException("Invalid testimony length.");
        var data = new SimReader(bytes);
        var active = new HashSet<int>();
        while (!data.EndOfData)
        {
            var t = new Testimony(data.ReadInt32(), data.ReadInt32(), data.ReadInt32(), data.ReadInt32(),
                data.ReadInt32(), data.ReadInt32(), data.ReadInt32(), ReadMeal(data),
                data.ReadInt32(), data.ReadInt32(), data.ReadInt32(), data.ReadInt32(),
                (TestimonyStage)data.ReadInt32(), data.ReadInt32(), data.ReadInt32(), (TestimonyStage)data.ReadInt32());
            // Facts about the signatories must survive a later move, death or change of allegiance.
            if (TestimonyFor(t.Hero) != null || CharacterById(t.Hero) is null || CharacterById(t.Listener) is null
                || CharacterById(t.Witness) is null || t.Witness == t.Hero || t.Witness == t.Listener || t.Listener == t.Hero
                || (uint)t.Town >= RegionCount || _sea[t.Town] || (uint)t.Region >= RegionCount
                || (uint)t.Faction >= _factions.Length
                || !_letters.Exists(l => l.Hero == t.Hero && l.From == t.Town && l.Sponsor == t.Faction
                    && (l.Guest == t.Listener || l.Carer == t.Listener) && l.Guest != t.Witness && l.Carer != t.Witness)
                || t.Stage != TestimonyStage.Closed && !active.Add(t.Town)
                || t.Opened <= 0 || t.Opened % TicksPerDay != 0 || t.Tick < t.Opened || t.Tick > Tick
                || t.PledgeDay < 0 || t.Opened / TicksPerDay - t.PledgeDay is < 1 or > PledgeDays
                || !Enum.IsDefined(t.Meal) || (t.Meal == FieldKitchenChoice.Keep ? t.Portions != 0 : t.Portions <= 0)
                || t.Silver is < 1 or >= ReliefPlaces || t.Diverted < 0 || t.Diverted > t.Hands
                || (t.Verdict == TestimonyStage.Supplied ? t.Grain <= 0 : t.Grain != 0)
                || !ValidHearingTime(t))
                throw new InvalidDataException("Invalid testimony record.");
            _testimonies.Add(t);
        }
    }

    private static FieldKitchenChoice ReadMeal(SimReader reader)
    {
        int value = reader.ReadInt32();
        if ((uint)value > byte.MaxValue) throw new InvalidDataException("Invalid testimony meal.");
        return (FieldKitchenChoice)value;
    }

    private bool ValidHearingTime(Testimony t)
    {
        const int work = ReliefHours * TicksPerHour;
        bool verdict = t.Verdict is TestimonyStage.Kept or TestimonyStage.Supplied or TestimonyStage.Local or TestimonyStage.Broken;
        if (t.Stage == TestimonyStage.Closed)
            return t.Tick == t.Muster + TicksPerDay && verdict
                || t.Tick < t.Muster + TicksPerDay && (verdict || t.Verdict == TestimonyStage.Heard && t.Tick <= t.Muster)
                    && (t.Tick > t.Muster || t.Diverted == 0);
        if (t.Due <= Tick) return false;
        if (t.Stage == TestimonyStage.Mustered)
            return verdict && t.Tick == t.Muster;
        if (t.Diverted != 0 || t.Due > t.Muster) return false;
        return t.Stage switch
        {
            TestimonyStage.Heard => t.Verdict == t.Stage && t.Tick == t.Opened,
            TestimonyStage.Serving => t.Verdict == TestimonyStage.Heard && t.Tick < Tick,
            _ => verdict && t.Verdict == t.Stage && t.Tick >= t.Opened + (t.Stage == TestimonyStage.Kept ? work : 1),
        };
    }
}
