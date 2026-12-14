using Hanul.Sim.Campaign.People;
using Hanul.Sim.Core;
using Hanul.Sim.Hashing;
using Hanul.Sim.Serialization;

namespace Hanul.Sim.Campaign;

public readonly record struct BanditRoadNotice(int Way, int Town, JournalEntry Evidence);

public sealed record PostBanditRoadNoticeCommand : SimCommand
{
    public required BanditRoadNotice Notice { get; init; }
}

public sealed partial class CampaignWorld
{
    public const int BanditRoadNoticeDays = 3;
    private const int RoadNoticeCaution = 24;
    private const uint BanditRoadNoticeTag = 0x544E5242; // BRNT
    private readonly SortedDictionary<(int Way, int Town), List<int>> _banditRoadNotices = new();

    public BanditRoadNotice? QuoteBanditRoadNotice(Character hero, int index)
    {
        if ((uint)index >= (uint)_ways.Count || !IsHero(hero.Id) || !MayTravel(hero) || hero.TravelTo >= 0
            || DailyObstacle(hero) is not null || ExplorerOf(hero.Id) is not { } explorer
            || CityAt(hero.Region) is not { Peril: < 2 })
            return null;

        Way way = _ways[index];
        int here = hero.Region;
        if ((way.A != here && way.B != here) || way.Camp <= 0 || BanditRoadNoticeUntil(index, here) is not null
            || BanditTestimony(explorer, index, JournalKind.BanditRoadNoticePosted) is not { } evidence)
            return null;

        return new BanditRoadNotice(index, here, evidence);
    }

    public int? BanditRoadNoticeUntil(int way, int from) =>
        ActiveBanditNoticePostedAt(way, from) is int posted ? posted + BanditRoadNoticeDays * TicksPerDay : null;

    public bool PasserHeardBanditWarning(Passer passer) => passer.Start <= Tick && NoticeHeardBy(passer).HasValue;

    private int? UnheardPasserWarning(Character hero, Passer passer)
    {
        if (NoticeHeardBy(passer) is not int posted || ExplorerOf(hero.Id) is not { } explorer)
            return null;

        int day = posted / TicksPerDay;
        return Day - day <= RoadReportRecentDays && !HasBanditNewsAtLeastAsRecent(explorer, passer.Way, day) ? day : null;
    }

    private bool HasBanditNewsAtLeastAsRecent(Explorer explorer, int way, int day) =>
        explorer.Journal.Any(entry => entry.Value == way && entry.Day <= Day
            && (entry.IsBanditReport || entry.IsBanditClearance) && entry.BanditNewsDay >= day);

    private void HearPasserBanditWarning(Character hero, Passer passer)
    {
        if (UnheardPasserWarning(hero, passer) is not int day)
            return;

        Explorer explorer = ExplorerFor(hero);
        See(explorer, passer.From, RegionKnowledge.Known);
        AddJournal(explorer, JournalKind.BanditRoadWarningRelayed, passer.From, site: day, value: passer.Way);
        _events.Add(new CampaignEvent(Tick, CampaignEventKind.PasserNews, LocationOf(hero), -1, -1, -1,
            hero.Id, passer.Id, People: passer.From, Value: passer.Way, Amount: (int)PasserNewsKind.CarriedBanditWarning));
    }

    private int? ActiveBanditNoticePostedAt(int way, int from) =>
        (uint)way < (uint)_ways.Count && _ways[way].Camp > 0
        && _banditRoadNotices.TryGetValue((way, from), out var notices) && NoticeCoversDeparture(notices[^1], Tick)
            ? notices[^1] : null;

    private static bool NoticeCoversDeparture(int posted, int departure) =>
        departure >= posted && departure - posted < BanditRoadNoticeDays * TicksPerDay;

    private int? NoticeHeardBy(Passer passer)
    {
        if ((uint)passer.Way < (uint)_ways.Count && _ways[passer.Way].Camp > 0
            && _banditRoadNotices.TryGetValue((passer.Way, passer.From), out var notices))
        {
            for (int i = notices.Count - 1; i >= 0; i--)
                if (NoticeCoversDeparture(notices[i], passer.Start))
                    return notices[i];
        }
        return null;
    }

    private void PostBanditRoadNotice(PostBanditRoadNoticeCommand command)
    {
        BanditRoadNotice notice = command.Notice;
        if (CharacterById(HeroOf(command.PlayerId)) is not { } hero || QuoteBanditRoadNotice(hero, notice.Way) != notice)
            return;

        var key = (notice.Way, notice.Town);
        if (!_banditRoadNotices.TryGetValue(key, out var notices))
            _banditRoadNotices.Add(key, notices = new List<int>());
        DiscardFinishedNotices(key, notices);
        notices.Add(Tick);
        Life(hero).BusyUntil = Tick + TicksPerHour;
        AddJournal(ExplorerFor(hero), JournalKind.BanditRoadNoticePosted, notice.Town, site: notice.Evidence.Day, value: notice.Way);
    }

    internal int PasserRobberyOdds(Passer passer, int guards, bool escorted, bool ignoreNotice = false)
    {
        int camp = _ways[passer.Way].Camp;
        if (camp <= 0)
            return 0;

        bool warned = !ignoreNotice && NoticeHeardBy(passer).HasValue;
        return Math.Clamp(camp * 8 - guards * 12 - (escorted ? 60 : 0) - (warned ? RoadNoticeCaution : 0), 0, 85);
    }

    private void RecordCargoSavedByBanditNotice(Passer passer, int roll, int guards, bool escorted)
    {
        if (roll < 0 || NoticeHeardBy(passer) is not int posted
            || roll >= PasserRobberyOdds(passer, guards, escorted, ignoreNotice: true))
            return;

        int day = posted / TicksPerDay;
        Explorer? author = _explorers.FirstOrDefault(explorer => explorer.Journal.Any(entry =>
            entry.Kind == JournalKind.BanditRoadNoticePosted && entry.Day == day
            && entry.Region == passer.From && entry.Value == passer.Way));
        if (author is not null)
            AddJournal(author, JournalKind.BanditRoadCargoNewsPending, passer.From, site: passer.Units, value: passer.Way);
    }

    private void HearBanditRoadCargoNews(Character hero, Explorer explorer, int town)
    {
        if (!IsHero(hero.Id) || !MayTravel(hero) || hero.TravelTo >= 0 || hero.Army >= 0 || hero.Follows >= 0
            || CityAt(town) is not { Peril: < 2 }
            || !explorer.Journal.Any(entry => entry.Kind == JournalKind.BanditRoadCargoNewsPending && entry.Region == town))
            return;

        JournalEntry[] pending = explorer.Journal.Where(entry => entry.Kind == JournalKind.BanditRoadCargoNewsPending
            && entry.Region == town).ToArray();
        foreach (JournalEntry entry in pending)
            explorer.Journal.Remove(entry);
        foreach (var route in pending.GroupBy(entry => entry.Value))
        {
            int units = route.Sum(entry => entry.Site);
            AddJournal(explorer, JournalKind.BanditRoadCargoNewsHeard, town, site: units, value: route.Key);
            AddRepute(hero, town, 2);
            _events.Add(new CampaignEvent(Tick, CampaignEventKind.BanditRoadCargoNewsHeard, town, -1, -1, hero.Faction,
                hero.Id, Value: route.Key, Amount: units));
        }
    }

    private void ExpireBanditRoadNotices()
    {
        if (_banditRoadNotices.Count == 0)
            return;

        foreach (var (key, notices) in _banditRoadNotices.ToArray())
        {
            DiscardFinishedNotices(key, notices);
            if (notices.Count == 0)
                _banditRoadNotices.Remove(key);
        }
    }

    private void DiscardFinishedNotices((int Way, int Town) key, List<int> notices) =>
        // A notice can stop reaching new travelers while the people who heard it are still on the road.
        notices.RemoveAll(posted => !NoticeCoversDeparture(posted, Tick)
            && !_passers.Any(passer => passer.Way == key.Way && passer.From == key.Town
                && NoticeCoversDeparture(posted, passer.Start)));

    private SimWriter? BanditRoadNoticeBlock()
    {
        if (_banditRoadNotices.Count == 0)
            return null;

        var writer = new SimWriter();
        writer.WriteInt32(_banditRoadNotices.Values.Sum(notices => notices.Count));
        foreach (var (key, notices) in _banditRoadNotices)
        {
            foreach (int posted in notices)
            {
                writer.WriteInt32(key.Way);
                writer.WriteInt32(key.Town);
                writer.WriteInt32(posted);
            }
        }
        return writer;
    }

    private void LoadBanditRoadNotices(SimReader reader)
    {
        _banditRoadNotices.Clear();
        if (!reader.TryReadTag(BanditRoadNoticeTag))
            return;

        var notices = new SimReader(reader.ReadBytes());
        int count = notices.ReadInt32();
        if (count < 1 || count > notices.Remaining / (3 * sizeof(int)))
            throw new InvalidDataException("Invalid bandit notice count.");

        for (int i = 0; i < count; i++)
        {
            int way = notices.ReadInt32();
            int town = notices.ReadInt32();
            int posted = notices.ReadInt32();
            if ((uint)way >= (uint)_ways.Count || (_ways[way].A != town && _ways[way].B != town)
                || posted < 0 || posted > Tick)
                throw new InvalidDataException("Invalid bandit road notice.");
            var key = (way, town);
            if (!_banditRoadNotices.TryGetValue(key, out var history))
                _banditRoadNotices.Add(key, history = new List<int>());
            if (history.Count > 0 && posted - history[^1] < BanditRoadNoticeDays * TicksPerDay)
                throw new InvalidDataException("Overlapping bandit road notices.");
            history.Add(posted);
        }
        if (!notices.EndOfData)
            throw new InvalidDataException("Unexpected data after bandit road notices.");
    }
}
