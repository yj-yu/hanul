using Hanul.Sim.Campaign.People;
using Hanul.Sim.Hashing;
using Hanul.Sim.Serialization;

namespace Hanul.Sim.Campaign;

public sealed partial class CampaignWorld
{
    private const uint BanditClearanceTag = 0x52434E42; // BNCR
    private readonly SortedDictionary<int, (int Day, int Hunter)> _banditClearances = new();

    private void PostBanditClearance(int way, int hunter) => _banditClearances[way] = (Day, hunter);

    private void ExpireBanditClearances()
    {
        foreach (int way in _banditClearances.Where(item => Day - item.Value.Day >= RoadReportRecentDays)
                     .Select(item => item.Key).ToArray())
            _banditClearances.Remove(way);
    }

    private void HearBanditClearances(Character hero, Explorer explorer, int town)
    {
        if (!IsHero(hero.Id) || !MayTravel(hero) || hero.TravelTo >= 0 || hero.Army >= 0 || hero.Follows >= 0
            || CityAt(town) is not { Peril: < 2 })
            return;

        foreach (int way in WaysOf(town))
        {
            if (way < 0 || !_banditClearances.TryGetValue(way, out var clearance) || _ways[way].Camp > 0
                || Day - clearance.Day > RoadReportRecentDays)
                continue;

            for (int i = explorer.Journal.Count - 1; i >= 0; i--)
            {
                JournalEntry entry = explorer.Journal[i];
                if (Day - entry.Day > RoadReportRecentDays || entry.Value == way && entry.IsBanditClearance)
                    break;
                if (entry.Value != way || !entry.IsBanditReport && entry.Kind != JournalKind.BanditComplaint)
                    continue;

                if (entry.BanditNewsDay <= clearance.Day)
                {
                    See(explorer, _ways[way].A, RegionKnowledge.Known);
                    See(explorer, _ways[way].B, RegionKnowledge.Known);
                    AddJournal(explorer, JournalKind.BanditClearanceHeard, town, site: clearance.Hunter, value: way);
                }
                break;
            }
        }
    }

    private void HashBanditClearances(StateHasher hasher)
    {
        if (_banditClearances.Count == 0)
            return;

        hasher.Add(BanditClearanceTag);
        hasher.Add(_banditClearances.Count);
        foreach (var (way, notice) in _banditClearances)
        {
            hasher.Add(way);
            hasher.Add(notice.Day);
            hasher.Add(notice.Hunter);
        }
    }

    private void SaveBanditClearances(SimWriter writer)
    {
        if (_banditClearances.Count == 0)
            return;

        writer.WriteUInt32(BanditClearanceTag);
        writer.WriteInt32(_banditClearances.Count);
        foreach (var (way, notice) in _banditClearances)
        {
            writer.WriteInt32(way);
            writer.WriteInt32(notice.Day);
            writer.WriteInt32(notice.Hunter);
        }
    }

    private void LoadBanditClearances(SimReader reader)
    {
        _banditClearances.Clear();
        if (!reader.TryReadTag(BanditClearanceTag))
            return;

        int count = reader.ReadInt32();
        if (count < 1 || count > _ways.Count)
            throw new InvalidDataException("Invalid road clearance count.");

        for (int entry = 0; entry < count; entry++)
        {
            int way = reader.ReadInt32();
            int day = reader.ReadInt32();
            int hunter = reader.ReadInt32();
            if ((uint)way >= (uint)_ways.Count || day < 0 || day > Day
                || (hunter != -1 && CharacterById(hunter) is null)
                || !_banditClearances.TryAdd(way, (day, hunter)))
                throw new InvalidDataException("Invalid road clearance.");
        }
    }
}
