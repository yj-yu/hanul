using Hanul.Sim.Campaign.People;
using Hanul.Sim.Content;
using Hanul.Sim.Core;

namespace Hanul.Sim.Campaign;

public enum VisitStage { Outbound, Together, Returning, Home, Stranded, Missed }
public readonly record struct VisitOffer(int Battle, int Hero, int Carer, int Guest, int CarerSpouse,
    int GuestSpouse, int From, int To, int Preferred, int Tick);
public readonly record struct SpouseVisit(int Battle, int Hero, int Host, int Visitor, int Friend, int OtherVisitor,
    int From, int To, int Cover, int Round, VisitStage Stage, int Tick, int Due, bool Promised, bool Met)
{
    public bool OnRoad => Stage is VisitStage.Outbound or VisitStage.Returning;
    public bool Finished => Stage is VisitStage.Home or VisitStage.Missed;
    public bool Broken => Promised && Round == 1 && Cover != Hero;
    public int Destination => Stage == VisitStage.Returning ? From : To;
}

/// <summary>The host is the official whose shift the player offers to cover. -1 releases the choice to the pair.</summary>
public sealed record StandWatchCommand : SimCommand
{
    public required VisitOffer Offer { get; init; }
    public required int Host { get; init; }
}

public sealed partial class CampaignWorld
{
    public const int FamilyTableHours = 8;
    private readonly List<SpouseVisit> _spouseVisits = new();

    public SpouseVisit? SpouseVisitFor(int hero)
    {
        for (int i = _spouseVisits.Count - 1; i >= 0; i--)
            if (_spouseVisits[i].Hero == hero)
                return _spouseVisits[i];
        return null;
    }

    // Meet is also used by the daily town conversation. Both paths must respect the
    // existing marriage during a visit, without changing the lottery in older worlds.
    private bool AtSpouseVisit(Character a, Character b)
    {
        if (a.Spouse != b.Id) return false;
        foreach (var visit in _spouseVisits)
            if (visit.Stage is VisitStage.Outbound or VisitStage.Together &&
                (visit.Host == a.Id && visit.Visitor == b.Id || visit.Visitor == a.Id && visit.Host == b.Id))
                return true;
        return false;
    }

    private bool FreeAtPost(Character p, int town, int faction) =>
        p.IsAlive && !IsHero(p.Id) && p.Faction == faction && p.Region == town && p.TravelTo < 0
        && p.Post is CharacterPost.Governor or CharacterPost.Courtier && p.HeldBy < 0 && p.Army < 0
        && p.Follows < 0 && !IsJailed(p) && !IsBusy(p) && !IsOfficer(p) && MissionOf(p.Id) is null
        && p.IsAdultAt(Day, DaysPerYear) && SoulOf(p.Id) is not null;

    private bool CanWelcome(Character host, Character visitor, int town, int from) =>
        FreeAtPost(host, town, _regions[town].Owner) && host.Spouse == visitor.Id && visitor.Spouse == host.Id
        && visitor.Post == CharacterPost.Courtier && visitor.Governs < 0 && FreeAtPost(visitor, from, host.Faction)
        && visitor.Stress < 90 && OpinionOf(visitor, host) > 0 && OpinionOf(host, visitor) > 0;

    private bool SameVisitRoad(int from, int to, int faction) => faction >= 0 && from != to
        && _regions[from].Owner == faction && _regions[to].Owner == faction && LetterRoadOpen(from, to);

    private bool CanRideForVisit(int from, int to, int faction, int at) =>
        SameVisitRoad(from, to, faction) && CanCompleteSeasonalCrossing(from, to, at, TravelTicksAt(from, to, at));

    // A spouse who has already spent time with their partner will more readily wait.
    // The other household must actually want to take the desk, even when no hero is watching.
    private int NeedForVisit(Character host, Character visitor)
    {
        Soul soul = SoulOf(host.Id)!;
        int last = soul.LastWith(visitor.Id, MemoryKind.Met);
        int waited = last < 0 ? 30 : Math.Clamp(Day - last, 0, 30);
        return waited + host.Stress + OpinionOf(host, visitor) / 4 + OpinionOf(visitor, host) / 4
            - (AimOf(host)?.Kind == AimKind.Duty ? host.Loyalty / 5 : 0)
            - (AimOf(visitor)?.Kind == AimKind.Rank ? Math.Max(0, SoulOf(visitor.Id)!.FacetOf(Facet.Ambition)) / 5 : 0);
    }

    private bool WillStandFor(Character deputy, Character host) =>
        deputy.IsSwornTo(host.Id) && host.IsSwornTo(deputy.Id) && deputy.Stress < 85
        && OpinionOf(deputy, host) + (SoulOf(deputy.Id)?.FacetOf(Facet.Honor) ?? 0) / 4
           + (AimOf(deputy)?.Kind == AimKind.Duty ? 10 : 0) >= 40;

    private bool TakingWatch(int hero, int town) => CharacterById(hero) is { } leader && IsHero(hero)
        && MayWriteFrom(leader, town) && !IsAsleep(leader);

    public VisitOffer? VisitOfferFor(int hero) =>
        LetterFor(hero) is { } l && TakingWatch(hero, l.From) && HouseholdChoice(l, Tick + 1) is { } offer
            ? offer with { Tick = Tick } : null;

    private VisitOffer? HouseholdChoice(HearthLetter l, int at)
    {
        if (l.InTransit || l.AwaitingSeal || l.Stage == LetterStage.Lost
            || _spouseVisits.Exists(v => v.Battle == l.Battle)
            || CharacterById(l.Carer) is not { Spouse: >= 0 } carer || carer.Spouse == l.Guest
            || CharacterById(l.Guest) is not { Spouse: >= 0 } guest || !carer.IsSwornTo(guest.Id)
            || !guest.IsSwornTo(carer.Id) || CharacterById(carer.Spouse) is not { Region: >= 0 } a
            || CharacterById(guest.Spouse) is not { } b || a.Region != b.Region
            || carer.Faction != l.Sponsor || !CanWelcome(carer, a, l.From, a.Region)
            || !CanWelcome(guest, b, l.From, a.Region) || !CanRideForVisit(a.Region, l.From, carer.Faction, at)
            || _spouseVisits.Exists(v => !v.Finished && (v.To == l.From || v.From == l.From || v.To == a.Region
                || v.From == a.Region || v.Hero == l.Hero)))
            return null;
        bool aFirst = WillStandFor(guest, carer);
        bool bFirst = WillStandFor(carer, guest);
        if (!aFirst && !bFirst)
            return null;
        int preferred = aFirst && (!bFirst || NeedForVisit(carer, a) >= NeedForVisit(guest, b)) ? carer.Id : guest.Id;
        return new VisitOffer(l.Battle, l.Hero, l.Carer, l.Guest, a.Id, b.Id, a.Region, l.From, preferred, at);
    }

    private void StandWatch(StandWatchCommand command)
    {
        VisitOffer o = command.Offer;
        if (HeroOf(command.PlayerId) != o.Hero || VisitOfferFor(o.Hero) != o
            || command.Host != -1 && command.Host != o.Carer && command.Host != o.Guest)
            return;
        StartWatch(o, command.Host, Tick + 1);
    }

    private void StartWatch(VisitOffer o, int requested, int now)
    {
        bool carerFirst = (requested < 0 ? o.Preferred : requested) == o.Carer;
        int friend = carerFirst ? o.Guest : o.Carer;
        var v = new SpouseVisit(o.Battle, o.Hero, carerFirst ? o.Carer : o.Guest,
            carerFirst ? o.CarerSpouse : o.GuestSpouse, friend, carerFirst ? o.GuestSpouse : o.CarerSpouse,
            o.From, o.To, requested < 0 ? friend : o.Hero, 1, VisitStage.Outbound, now, now, requested >= 0, false);
        _spouseVisits.Add(SendVisitor(v, VisitStage.Outbound, now));
    }

    // Use the existing rider list, actual arrival, road wear and normal city location.
    // Only the assigned courtier on this specific leg is allowed to travel independently.
    private bool IsVisitingRider(Character p)
    {
        if (p.TravelTo < 0 || p.Governs >= 0 || p.Post != CharacterPost.Courtier || IsHero(p.Id)) return false;
        foreach (var v in _spouseVisits)
            if (v.Visitor == p.Id && v.OnRoad && v.Destination == p.TravelTo && p.ArriveTick == v.Due - 1
                && p.Region == (v.Stage == VisitStage.Returning ? v.To : v.From))
                return !IsOfficer(p) && MissionOf(p.Id) is null && !IsBusy(p)
                    && SameVisitRoad(p.Region, p.TravelTo, p.Faction);
        return false;
    }

    private SpouseVisit SendVisitor(SpouseVisit v, VisitStage stage, int now)
    {
        Character rider = _people[v.Visitor];
        int destination = stage == VisitStage.Outbound ? v.To : v.From;
        int due = now + TravelTicksAt(rider.Region, destination, now);
        rider.ArriveTick = due - 1;
        rider.TravelTo = destination;
        return v with { Stage = stage, Tick = now, Due = due };
    }

    private void StepSpouseVisits()
    {
        int now = Tick + 1;
        for (int i = 0; i < _spouseVisits.Count; ++i)
            if (!_spouseVisits[i].Finished)
                _spouseVisits[i] = AdvanceVisit(_spouseVisits[i], now);
        if (now % TicksPerDay == 6 * TicksPerHour)
            foreach (var l in _letters)
                if (LetterFor(l.Hero) == l && HouseholdChoice(l, now) is { } o)
                    StartWatch(o, -1, now);
    }

    private SpouseVisit AdvanceVisit(SpouseVisit v, int now)
    {
        Character visitor = _people[v.Visitor], host = _people[v.Host], friend = _people[v.Friend];
        SpouseVisit Stop(VisitStage stage) => v with { Stage = stage, Tick = now, Due = now };
        if (v.Stage is VisitStage.Outbound or VisitStage.Together)
        {
            // A departing general cannot collect a second shift by racing back to town.
            if (v.Cover == v.Hero && !TakingWatch(v.Hero, v.To))
                v = v with { Cover = v.Friend };
        }

        if (v.OnRoad)
        {
            if (visitor.TravelTo == v.Destination && visitor.ArriveTick == v.Due - 1 && now < v.Due)
                return v;
            if (visitor.TravelTo >= 0 || !visitor.IsAlive || visitor.Post != CharacterPost.Courtier
                || visitor.Army >= 0 || visitor.Follows >= 0 || visitor.HeldBy >= 0 || IsJailed(visitor))
                return Stop(VisitStage.Missed);
            if (v.Stage == VisitStage.Returning)
            {
                if (visitor.Region == v.From && now >= v.Due)
                {
                    // A second visitor must still be the person who was waiting when the watch began.
                    var other = _people[v.OtherVisitor];
                    if (v is { Met: true, Round: 1 } && v.Cover == v.Hero
                        && host.Spouse == visitor.Id && visitor.Spouse == host.Id && WillStandFor(host, friend)
                        && FreeAtPost(host, v.To, visitor.Faction) && CanWelcome(friend, other, v.To, v.From)
                        && CanRideForVisit(v.From, v.To, visitor.Faction, now))
                        return SendVisitor(v with { Round = 2, Host = friend.Id, Friend = host.Id, Cover = host.Id,
                            Visitor = other.Id, OtherVisitor = visitor.Id, Met = false }, VisitStage.Outbound, now);
                    return Stop(v.Met ? VisitStage.Home : VisitStage.Missed);
                }
                if (visitor.Region != v.To) return Stop(VisitStage.Missed);
                return Stop(VisitStage.Stranded) with { Due = now + TicksPerHour };
            }
            if (visitor.Region != v.To || now < v.Due)
                return Stop(VisitStage.Missed);
        }

        if (!visitor.IsAlive || visitor.Post != CharacterPost.Courtier || visitor.Region != v.To
            || visitor.TravelTo >= 0 || visitor.Follows >= 0 || visitor.Army >= 0 || visitor.HeldBy >= 0
            || visitor.Governs >= 0 || IsJailed(visitor) || visitor.Faction != _regions[v.To].Owner)
            return Stop(VisitStage.Missed);

        if (v.Stage is VisitStage.Outbound or VisitStage.Together && CanWelcome(host, visitor, v.To, v.To)
            && (v.Cover == v.Hero || FreeAtPost(friend, v.To, visitor.Faction) && WillStandFor(friend, host)))
        {
            if (v.Stage == VisitStage.Outbound)
            {
                Meet(host, visitor, v.To, forced: false);
                return v with { Stage = VisitStage.Together, Tick = now, Due = now + FamilyTableHours * TicksPerHour, Met = true };
            }
            if (now < v.Due) return v;
        }

        if (v.Stage == VisitStage.Stranded)
        {
            if (now < v.Due) return v;
            // After a week of failed crossings the posting ends where the traveller actually is.
            if (now - v.Tick >= 7 * TicksPerDay) return Stop(VisitStage.Missed);
        }
        if (!IsBusy(visitor) && !IsOfficer(visitor) && MissionOf(visitor.Id) is null
            && CanRideForVisit(v.To, v.From, visitor.Faction, now))
            return SendVisitor(v, VisitStage.Returning, now);
        return v with { Stage = VisitStage.Stranded, Tick = v.Stage == VisitStage.Stranded ? v.Tick : now, Due = now + TicksPerHour };
    }
}
