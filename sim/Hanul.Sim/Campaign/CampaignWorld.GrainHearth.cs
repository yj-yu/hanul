using Hanul.Sim.Serialization;

namespace Hanul.Sim.Campaign;

public sealed partial class CampaignWorld
{
    // A pot belongs to the gate, so a new month's sponsorship replaces the old
    // patron there. Keep at most one entry per town. The singers are cosmetic.
    private const uint GrainHearthTag = 0x31544847; // GHT1
    private readonly SortedDictionary<int, (int Patron, int Day)> _grainHearths = new();

    public int GrainHearthDays(int hero, int region) =>
        _grainHearths.TryGetValue(region, out var hearth) && hearth.Patron == hero
            ? Math.Max(0, MonthDays - (Day - hearth.Day)) : 0;

    private SimWriter? GrainHearthBlock()
    {
        if (_grainHearths.Count == 0) return null;
        var data = new SimWriter();
        foreach (var (region, hearth) in _grainHearths)
        {
            data.WriteInt32(region);
            data.WriteInt32(hearth.Patron);
            data.WriteInt32(hearth.Day);
        }
        return data;
    }

    private void LoadGrainHearths(SimReader reader)
    {
        _grainHearths.Clear();
        if (!reader.TryReadTag(GrainHearthTag)) return;
        var bytes = reader.ReadBytes();
        if (bytes.Length == 0 || bytes.Length % 12 != 0 || bytes.Length / 12 > RegionCount)
            throw new InvalidDataException("Invalid grain hearth count.");
        var data = new SimReader(bytes);
        int previous = -1;
        while (!data.EndOfData)
        {
            int region = data.ReadInt32(), patron = data.ReadInt32(), day = data.ReadInt32();
            if (region <= previous || region >= RegionCount || _sea[region] || CharacterById(patron) == null
                || day < 0 || day > Day || GratitudeIndex(patron, region) < 0)
                throw new InvalidDataException("Invalid grain hearth.");
            _grainHearths.Add(region, (patron, day));
            previous = region;
        }
    }
}
