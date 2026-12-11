using Hanul.Sim.Campaign.People;
using Hanul.Sim.Content;
using Hanul.Sim.Serialization;

namespace Hanul.Sim.Campaign;

public enum RoadRestStopKind : byte { PublicWell, TeaHouse }
public enum RoadRestArrangement : byte { None, WellCare, WellSupplies, TeaNotice, TeaWelcome }

public readonly record struct RoadRestBenefits(int ReuseDays, int Comfort, bool Supplies);

public readonly record struct RoadRestStop(int Region, RoadRestStopKind Kind)
{
    public int Hours => Kind == RoadRestStopKind.PublicWell ? 2 : 1;
}

public sealed partial class CampaignWorld
{
    private const int RoadRestStopReuseDays = 7;
    public const int TendedRestStopReuseDays = 4;
    public const int TeaHouseRestComfort = 2;
    public const int TeaWelcomeComfort = 4;
    public const int RenewTeaWelcomeHours = 1;
    private const uint RoadRestStoryLinksTag = 0x4B4E4C52; // RLNK

    public static RoadRestStopKind? ArrangementPlace(RoadRestArrangement arrangement) => arrangement switch
    {
        RoadRestArrangement.WellCare or RoadRestArrangement.WellSupplies => RoadRestStopKind.PublicWell,
        RoadRestArrangement.TeaNotice or RoadRestArrangement.TeaWelcome => RoadRestStopKind.TeaHouse,
        _ => null,
    };

    private RoadRestStopKind? RestKindForFollowUp(ContentId id)
    {
        if (!_content.TryGetCourtEvent(id, out CourtEventDef? def))
            return null;

        foreach (var option in def!.Options)
        foreach (CourtEffect effect in option.Effects)
        {
            if (effect.Kind == CourtEffectKind.ArrangeRoadRestFollowUp)
                return ArrangementPlace((RoadRestArrangement)effect.Amount);
        }
        return null;
    }

    private void RecordDirectionsRestStop(Character hero, PendingCourtEvent pending, RoadRestStopKind kind)
    {
        if (ExplorerOf(hero.Id) is { } map && RoadRestStopFromDirections(hero, pending, kind) is { } stop
            && !KnownRoadRestStops(hero).Contains(stop))
            AddJournal(map, JournalKind.RoadRestStopRecorded, stop.Region, pending.Other, (int)stop.Kind);
    }

    private RoadRestStop? RoadRestStopFromDirections(Character hero, PendingCourtEvent pending, RoadRestStopKind kind)
    {
        if (RoadDirectionsReunionDestination(hero.Id, pending.Other, pending.Day) is not int destination)
            return null;

        Memory? meeting = SoulOf(hero.Id)?.Memories.LastOrDefault(note => note.Kind == MemoryKind.RoadDirectionsReunionHeld
            && note.Other == pending.Other && note.Day == pending.Day && note.Value == destination);
        int region = kind == RoadRestStopKind.PublicWell ? destination
            : meeting is { Kind: MemoryKind.RoadDirectionsReunionHeld } record ? record.Region : LocationOf(hero);
        return ValidRoadRestStop(region, kind) ? new(region, kind) : null;
    }

    private bool ValidRoadRestStop(int region, RoadRestStopKind kind) =>
        (uint)region < (uint)RegionCount && !_sea[region] && (kind == RoadRestStopKind.PublicWell || HasTown(region));

    public RoadRestStop? RoadRestStopForFollowUp(PendingCourtEvent pending)
    {
        if (pending.RestStop is { } stop)
            return stop;

        // A saved reunion from before the link was stored can still identify a unique stop.
        if (RestKindForFollowUp(pending.EventId) is not { } kind || pending.Other < 0 || ExplorerOf(pending.Subject) is not { } map)
            return null;
        RoadRestStop[] matches = map.Journal.Where(note => note.Kind == JournalKind.RoadRestStopRecorded
            && note.Site == pending.Other && note.Value == (int)kind
            && pending.Day - note.Day is >= 0 and <= RoadReunionWaitDays + 7 && ValidRoadRestStop(note.Region, kind))
            .Select(note => new RoadRestStop(note.Region, kind)).Distinct().Take(2).ToArray();
        return matches.Length == 1 ? matches[0] : null;
    }

    private void ArrangeRoadRestFollowUp(Character hero, PendingCourtEvent pending, RoadRestArrangement arrangement)
    {
        if (RoadRestStopForFollowUp(pending) is not { } stop || ArrangementPlace(arrangement) != stop.Kind
            || ExplorerOf(hero.Id) is not { } map || RoadRestArrangementAt(hero, stop) == arrangement)
            return;

        AddJournal(map, JournalKind.RoadRestStopArranged, stop.Region, pending.Other, (int)arrangement);
    }

    public RoadRestArrangement RoadRestArrangementAt(Character hero, RoadRestStop stop)
    {
        if (ExplorerOf(hero.Id) is not { } map)
            return RoadRestArrangement.None;

        for (int i = map.Journal.Count - 1; i >= 0; i--)
        {
            JournalEntry note = map.Journal[i];
            if (note.Kind == JournalKind.RoadRestStopArranged && note.Region == stop.Region
                && ArrangementPlace((RoadRestArrangement)note.Value) == stop.Kind)
                return (RoadRestArrangement)note.Value;
        }
        return RoadRestArrangement.None;
    }

    public RoadRestBenefits RoadRestBenefitsAt(Character hero, RoadRestStop stop)
    {
        RoadRestArrangement arrangement = RoadRestArrangementAt(hero, stop);
        int days = arrangement is RoadRestArrangement.WellCare or RoadRestArrangement.TeaNotice
            ? TendedRestStopReuseDays : RoadRestStopReuseDays;
        int comfort = arrangement == RoadRestArrangement.TeaWelcome ? TeaWelcomeComfort
            : stop.Kind == RoadRestStopKind.TeaHouse ? TeaHouseRestComfort : 0;
        return new(days, comfort, Supplies: arrangement == RoadRestArrangement.WellSupplies);
    }

    public IEnumerable<RoadRestStop> KnownRoadRestStops(Character hero) =>
        IsHero(hero.Id) && ExplorerOf(hero.Id) is { } map ? RecordedRoadRestStops(map) : [];

    private IEnumerable<RoadRestStop> RecordedRoadRestStops(Explorer map)
    {
        var seen = new HashSet<RoadRestStop>();
        for (int i = map.Journal.Count - 1; i >= 0; i--)
        {
            JournalEntry note = map.Journal[i];
            RoadRestStopKind? kind = note.Kind switch
            {
                JournalKind.RoadRestStopRecorded or JournalKind.RoadRestStopInherited
                    when note.Value is (int)RoadRestStopKind.PublicWell or (int)RoadRestStopKind.TeaHouse => (RoadRestStopKind)note.Value,
                JournalKind.RoadRestStopArranged => ArrangementPlace((RoadRestArrangement)note.Value),
                JournalKind.RoadRestWelcomePassed => RoadRestStopKind.TeaHouse,
                _ => null,
            };
            if (kind is not { } place || !ValidRoadRestStop(note.Region, place))
                continue;

            var stop = new RoadRestStop(note.Region, place);
            if (seen.Add(stop))
                yield return stop;
        }
    }

    public bool CanRestAtRoadStop(Character hero, RoadRestStop stop)
    {
        if (!MayTravel(hero) || LocationOf(hero) != stop.Region || !KnownRoadRestStops(hero).Contains(stop)
            || DailyOf(hero.Id) is not { Fatigue: >= RoughRestPerHour } || Awaiting(hero.Id) || _sea[stop.Region] || WarIn(stop.Region))
            return false;

        string? obstacle = DailyObstacle(hero);
        if (obstacle is not null && !(obstacle == "place" && stop.Kind == RoadRestStopKind.PublicWell))
            return false;

        return RoadRestStopAvailableDay(hero, stop) is null;
    }

    public int? RoadRestStopAvailableDay(Character hero, RoadRestStop stop)
    {
        if (ExplorerOf(hero.Id) is not { } map)
            return null;

        int lastUsed = LastRoadRestDay(map, stop);
        int reuse = RoadRestBenefitsAt(hero, stop).ReuseDays;
        return lastUsed > Day - reuse ? lastUsed + reuse : null;
    }

    private int LastRoadRestDay(Explorer map, RoadRestStop stop) => map.Journal
        .Where(note => note.Kind is JournalKind.RoadRestStopUsed or JournalKind.RoadRestStopUseInherited
            && note.Region == stop.Region && note.Value == (int)stop.Kind)
        .Select(note => note.Kind == JournalKind.RoadRestStopUsed ? note.Day : note.Site)
        .Where(day => day >= 0 && day <= Day).DefaultIfEmpty(int.MinValue).Max();

    public int? InheritedTeaWelcomeFrom(Character hero, RoadRestStop stop)
    {
        if (stop.Kind != RoadRestStopKind.TeaHouse || ExplorerOf(hero.Id) is not { } map
            || RoadRestArrangementAt(hero, stop) != RoadRestArrangement.None)
            return null;

        for (int i = map.Journal.Count - 1; i >= 0; i--)
        {
            JournalEntry note = map.Journal[i];
            if (note.Kind == JournalKind.RoadRestWelcomePassed && note.Region == stop.Region)
                return note.Site;
        }
        return null;
    }

    private bool PassTravelNotes(Character elder, Character heir)
    {
        if (ExplorerOf(elder.Id) is not { } source)
            return false;

        Explorer notebook = ExplorerFor(heir);
        bool passed = false;
        for (int region = 0; region < RegionCount; region++)
        {
            if (source.Regions[region] == RegionKnowledge.Unknown || notebook.Regions[region] != RegionKnowledge.Unknown)
                continue;

            See(notebook, region, RegionKnowledge.Known);
            passed = true;
        }

        var familiar = RecordedRoadRestStops(notebook).ToHashSet();
        foreach (RoadRestStop stop in RecordedRoadRestStops(source).Reverse())
        {
            if (familiar.Add(stop))
            {
                See(notebook, stop.Region, RegionKnowledge.Known);
                AddJournal(notebook, JournalKind.RoadRestStopInherited, stop.Region, elder.Id, (int)stop.Kind);
                passed = true;
            }

            if (RoadRestArrangementAt(heir, stop) == RoadRestArrangement.None)
            {
                RoadRestArrangement arrangement = RoadRestArrangementAt(elder, stop);
                int? hostKnows = arrangement == RoadRestArrangement.TeaWelcome ? elder.Id : InheritedTeaWelcomeFrom(elder, stop);
                if (hostKnows is int remembered && InheritedTeaWelcomeFrom(heir, stop) is null)
                {
                    AddJournal(notebook, JournalKind.RoadRestWelcomePassed, stop.Region, remembered);
                    passed = true;
                }
                else if (arrangement is not (RoadRestArrangement.None or RoadRestArrangement.TeaWelcome))
                {
                    AddJournal(notebook, JournalKind.RoadRestStopArranged, stop.Region, elder.Id, (int)arrangement);
                    passed = true;
                }
            }

            int lastUsed = LastRoadRestDay(source, stop);
            if (lastUsed >= Day - RoadRestBenefitsAt(heir, stop).ReuseDays + 1 && lastUsed > LastRoadRestDay(notebook, stop))
            {
                AddJournal(notebook, JournalKind.RoadRestStopUseInherited, stop.Region, lastUsed, (int)stop.Kind);
                passed = true;
            }
        }
        return passed;
    }

    public bool CanRenewTeaWelcome(Character hero, RoadRestStop stop) =>
        IsHero(hero.Id) && MayTravel(hero) && LocationOf(hero) == stop.Region && ValidRoadRestStop(stop.Region, stop.Kind)
        && !WarIn(stop.Region) && !Awaiting(hero.Id) && DailyObstacle(hero) is null
        && InheritedTeaWelcomeFrom(hero, stop) is not null;

    private void RenewTeaWelcome(RenewTeaWelcomeCommand command)
    {
        if (CharacterById(HeroOf(command.PlayerId)) is not { } hero || !CanRenewTeaWelcome(hero, command.Stop)
            || InheritedTeaWelcomeFrom(hero, command.Stop) is not int elder)
            return;

        Life(hero).BusyUntil = Tick + RenewTeaWelcomeHours * TicksPerHour;
        AddJournal(ExplorerFor(hero), JournalKind.RoadRestStopArranged, command.Stop.Region, elder, (int)RoadRestArrangement.TeaWelcome);
        _events.Add(new CampaignEvent(Tick, CampaignEventKind.RoadRestWelcomeRenewed, command.Stop.Region, -1, -1,
            hero.Faction, hero.Id, elder));
    }

    private void RestAtRoadStop(RestAtRoadStopCommand command)
    {
        if (CharacterById(HeroOf(command.PlayerId)) is not { } hero || !CanRestAtRoadStop(hero, command.Stop))
            return;

        RoadRestStop stop = command.Stop;
        DailyRecord daily = Daily(hero);
        RoadRestBenefits benefits = RoadRestBenefitsAt(hero, stop);
        BeginDailySleep(hero, daily, stop.Hours, rough: false);
        if (benefits.Comfort > 0)
            AddStress(hero, -benefits.Comfort);
        bool packedMeal = benefits.Supplies && daily.Rations < MaxRations;
        if (packedMeal)
            daily.Rations++;
        AddJournal(ExplorerFor(hero), JournalKind.RoadRestStopUsed, stop.Region, site: packedMeal ? 1 : -1, value: (int)stop.Kind);
        _events.Add(new CampaignEvent(Tick, CampaignEventKind.RestedAtRoadStop, stop.Region, -1, -1, hero.Faction,
            hero.Id, Value: (int)stop.Kind, Amount: stop.Hours));
    }

    private SimWriter? RoadRestStoryLinks()
    {
        if (!_chains.Any(step => step.RestStop.HasValue) && !_pendingCourtEvents.Any(pending => pending.RestStop.HasValue))
            return null;
        var scheduled = _chains.Select((step, index) => (step.RestStop, Index: index)).Where(link => link.RestStop.HasValue).ToArray();
        var open = _pendingCourtEvents.Select((pending, index) => (pending.RestStop, Index: index)).Where(link => link.RestStop.HasValue).ToArray();

        var writer = new SimWriter();
        WriteLinks(scheduled);
        WriteLinks(open);
        return writer;

        void WriteLinks((RoadRestStop? RestStop, int Index)[] links)
        {
            writer.WriteInt32(links.Length);
            foreach (var (stop, index) in links)
            {
                writer.WriteInt32(index);
                writer.WriteInt32(stop!.Value.Region);
            }
        }
    }

    private void LoadRoadRestStoryLinks(SimReader reader)
    {
        if (!reader.TryReadTag(RoadRestStoryLinksTag))
            return;

        reader = new SimReader(reader.ReadBytes());
        ReadLinks(_chains.Count, index => _chains[index].EventId,
            (index, stop) => _chains[index] = _chains[index] with { RestStop = stop });
        ReadLinks(_pendingCourtEvents.Count, index => _pendingCourtEvents[index].EventId,
            (index, stop) => _pendingCourtEvents[index].RestStop = stop);
        if (!reader.EndOfData)
            throw new InvalidDataException("Unexpected roadside story links.");

        void ReadLinks(int size, Func<int, ContentId> eventId, Action<int, RoadRestStop> bind)
        {
            int count = reader.ReadInt32();
            if (count < 0 || count > size)
                throw new InvalidDataException("Invalid roadside story link count.");

            int previous = -1;
            for (int i = 0; i < count; i++)
            {
                int index = reader.ReadInt32();
                int region = reader.ReadInt32();
                if (index <= previous || index >= size || RestKindForFollowUp(eventId(index)) is not { } kind
                    || !ValidRoadRestStop(region, kind))
                    throw new InvalidDataException("Invalid roadside story link.");

                bind(index, new RoadRestStop(region, kind));
                previous = index;
            }
        }
    }
}
