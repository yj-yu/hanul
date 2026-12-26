using Hanul.Sim.Campaign.People;
using Hanul.Sim.Content;

namespace Hanul.Sim.Campaign;

/// <summary>A town's offer of one paid market shift with a particular person.</summary>
public readonly record struct MarketShiftQuote(int Partner, int Region, int Day, int Hours, int Wage, bool Returning);

public sealed partial class CampaignWorld
{
    public static readonly ContentId MarketShiftActivity = ContentId.Parse("core:activity/haul_sacks");
    public const int MarketShiftRestDays = 7;
    public const int MarketShiftWage = 5;
    private const int MarketShiftCost = 2 * MarketShiftWage * 100;
    private const int MarketCrewHour = 9;
    private const int MarketCrewInterval = 3;
    private const int MarketCrewRestDays = 3;
    private const int MarketCrewCandidates = 8;
    private const int CoworkerMemoryDays = 45;
    private List<Character>?[]? _marketCrewScratch;

    // Normal LifeAsked keys are nonnegative interaction indices. Retain one last partner and region
    // per worker in the existing rolling interaction ledger, independent of the bounded story memories.
    private const int MarketShiftPartnerKey = -2;
    private const int MarketShiftRegionKey = -3;

    // A companion's Region can lag behind their leader until the daily muster.
    // Only their own hero can take them on a shift, never an autonomous crew.
    private bool IsMarketCompanion(Character worker, int leader) =>
        FollowsAsCompanion(worker, leader) && IsHero(leader) && !IsHero(worker.Id)
        && worker.Faction < 0 && worker.Army < 0 && !IsOfficer(worker)
        && MissionOf(worker.Id) is null && MissionOf(leader) is null;

    public MarketShiftQuote? QuoteMarketShift(Character hero, Character partner)
    {
        int region = LocationOf(hero);
        if (hero.Id == partner.Id || !IsHero(hero.Id) || IsHero(partner.Id)
            || hero.Army >= 0 || hero.Follows >= 0 || IsOfficer(hero)
            || (!MayTravel(partner) && !IsMarketCompanion(partner, hero.Id)) || LocationOf(partner) != region
            || IsAsleep(hero) || IsAsleep(partner)
            || partner.RelationWith(hero.Id) < 0 || partner.Nemesis == hero.Id || hero.Nemesis == partner.Id
            || CityAt(region) is not { Peril: 0, Hard: 0, Coffer: >= MarketShiftCost }
            || !_content.TryGetActivity(MarketShiftActivity, out ActivityDef? work)
            || work is not { Venue: "market", Hours: > 0, Crime: false, Check: null, Cost: 0 }
            || ActivityObstacle(hero, work) is not null || ActivityObstacle(partner, work) is not null
            || hero.Silver > int.MaxValue - MarketShiftWage || partner.Silver > int.MaxValue - MarketShiftWage)
        {
            return null;
        }

        LifeRecord? heroLife = LifeOf(hero.Id);
        LifeRecord? partnerLife = LifeOf(partner.Id);
        LifeAsked? last = LastMarketShift(heroLife, MarketShiftPartnerKey);
        LifeAsked? lastPartner = LastMarketShift(partnerLife, MarketShiftPartnerKey);
        if ((last is { } mine && Day - mine.Day < MarketShiftRestDays)
            || (lastPartner is { } theirs && Day - theirs.Day < MarketPartnerRestDays(theirs)))
        {
            return null;
        }

        bool returning = last is { } previous && previous.Other == partner.Id
            && lastPartner is { } reciprocal && reciprocal.Other == hero.Id && reciprocal.Day == previous.Day
            && LastMarketShift(heroLife, MarketShiftRegionKey)?.Other == region
            && LastMarketShift(partnerLife, MarketShiftRegionKey)?.Other == region;
        return new MarketShiftQuote(partner.Id, region, Day, work.Hours, MarketShiftWage, returning);
    }

    public MarketShiftQuote? CourtMarketShiftOffer(PendingCourtEvent pending) =>
        CharacterById(pending.Subject) is { } hero && CharacterById(pending.Other) is { } partner
            ? QuoteMarketShift(hero, partner) : null;

    /// <summary>Whether the person is still on a paid market shift at the current tick.</summary>
    public bool IsWorkingMarketShift(Character person) =>
        IsBusy(person) && LastMarketShift(LifeOf(person.Id), MarketShiftRegionKey) is { Day: var end } && Tick < end;

    /// <summary>The current coworker, for presentation of a shift already in progress.</summary>
    public int? ActiveMarketPartnerOf(Character person) => IsWorkingMarketShift(person)
        ? LastMarketShift(LifeOf(person.Id), MarketShiftPartnerKey)?.Other
        : null;

    private static LifeAsked? LastMarketShift(LifeRecord? life, int key)
    {
        if (life is null)
        {
            return null;
        }

        for (int i = life.Asked.Count - 1; i >= 0; i--)
        {
            if (life.Asked[i].Interaction == key)
            {
                return life.Asked[i];
            }
        }

        return null;
    }

    private void ShareMarketShift(Character hero, ActivityDef work, MarketShiftQuote offer)
    {
        if (work.Id != MarketShiftActivity || CharacterById(offer.Partner) is not { } partner
            || QuoteMarketShift(hero, partner) != offer || CityAt(offer.Region) is not { } city)
        {
            return;
        }

        WorkMarketShift(city, hero, partner, work, offer);
    }

    private void StartLocalMarketCrews()
    {
        if (!_content.TryGetActivity(MarketShiftActivity, out var work)
            || work is not { Venue: "market", Hours: > 0, Crime: false, Check: null, Cost: 0 })
        {
            return;
        }

        var byTown = _marketCrewScratch ??= new List<Character>?[_regions.Length];
        foreach (var crew in byTown)
        {
            crew?.Clear();
        }

        foreach (Character person in _people)
        {
            int region = person.Region;
            if ((uint)region >= (uint)byTown.Length || (Day + region) % MarketCrewInterval != 0
                || byTown[region]?.Count >= MarketCrewCandidates
                || CityAt(region) is not { Peril: 0, Hard: 0, Coffer: >= MarketShiftCost }
                || person.TravelTo >= 0 || !HasOwnWill(person) || !MayTravel(person) || IsAsleep(person)
                || person.Silver > int.MaxValue - MarketShiftWage || MissionOf(person.Id) is not null
                || LastMarketShift(LifeOf(person.Id), MarketShiftPartnerKey) is { } last && Day - last.Day < MarketPartnerRestDays(last)
                || ActivityObstacle(person, work) is not null)
            {
                continue;
            }

            (byTown[region] ??= new List<Character>(MarketCrewCandidates)).Add(person);
        }

        for (int region = 0; region < byTown.Length; region++)
        {
            if (byTown[region] is { Count: >= 2 } crew && ChooseMarketCrew(crew) is { } pair)
            {
                var offer = new MarketShiftQuote(pair.B.Id, region, Day, work.Hours, MarketShiftWage, pair.Returning);
                WorkMarketShift(CityAt(region)!, pair.A, pair.B, work, offer);
                if (offer.Returning)
                {
                    ReportSharedBorderWork(pair.A, pair.B, region);
                }
            }
        }
    }

    private int MarketPartnerRestDays(LifeAsked last) => IsHero(last.Other) ? MarketShiftRestDays : MarketCrewRestDays;

    private (Character A, Character B, bool Returning)? ChooseMarketCrew(List<Character> crew)
    {
        (Character A, Character B, bool Returning)? firstPair = null;
        (Character A, Character B, bool Returning)? gratefulPair = null;
        for (int i = 0; i < crew.Count - 1; i++)
        {
            Character a = crew[i];
            for (int j = i + 1; j < crew.Count; j++)
            {
                Character b = crew[j];
                if (a.RelationWith(b.Id) < 0 || b.RelationWith(a.Id) < 0 || a.Nemesis == b.Id || b.Nemesis == a.Id)
                {
                    continue;
                }

                if (RecentSharedMarketDay(a, b).HasValue)
                {
                    return (a, b, true);
                }

                if (gratefulPair is null && RecentReturnedFavor(a, b) != int.MinValue)
                {
                    gratefulPair = (a, b, false);
                }

                firstPair ??= (a, b, false);
            }
        }
        return gratefulPair ?? firstPair;
    }

    private int? RecentSharedMarketDay(Character a, Character b)
    {
        if (a.RelationWith(b.Id) < 0 || b.RelationWith(a.Id) < 0 || a.Nemesis == b.Id || b.Nemesis == a.Id)
        {
            return null;
        }

        int day = SoulOf(a.Id)?.LastWith(b.Id, MemoryKind.SharedMarketShift) ?? int.MinValue;
        return day >= Day - CoworkerMemoryDays && SoulOf(b.Id)?.LastWith(a.Id, MemoryKind.SharedMarketShift) == day
            ? day : null;
    }

    private void WorkMarketShift(City city, Character lead, Character partner, ActivityDef work, MarketShiftQuote offer)
    {
        city.Coffer -= MarketShiftCost;
        _cityDirty = true;
        Note(PayShiftWorker(lead, partner, work, offer));
        LifeNote partnerNote = PayShiftWorker(partner, lead, work, offer);
        if (IsHero(lead.Id))
        {
            Note(partnerNote);
        }
        lead.ChangeRelation(partner.Id, 2);
        partner.ChangeRelation(lead.Id, 2);
    }

    private LifeNote PayShiftWorker(Character person, Character other, ActivityDef work, MarketShiftQuote offer)
    {
        LifeRecord record = BeginActivity(person, work);
        var tally = new LifeTally(person, record.Heat) { Other = other.Id, Detail = offer.Returning ? 1 : 0 };
        person.Silver += offer.Wage;
        ApplyLife(person, null, offer.Region, work.Success, ref tally, skipSilver: true);
        record.Asked.RemoveAll(a => a.Interaction is MarketShiftPartnerKey or MarketShiftRegionKey);
        record.Asked.Add(new LifeAsked(other.Id, MarketShiftPartnerKey, Day));
        record.Asked.Add(new LifeAsked(offer.Region, MarketShiftRegionKey, record.BusyUntil));
        SoulOf(person.Id)?.Remember(new Memory(Day, MemoryKind.SharedMarketShift, other.Id, offer.Region, offer.Wage));
        return tally.Close(Tick, LifeNoteKind.Activity, IndexOf(ActivityList, work), true, offer.Region, -1, record.Heat);
    }
}
