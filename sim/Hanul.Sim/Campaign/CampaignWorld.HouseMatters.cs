using Hanul.Sim.Campaign.People;
using Hanul.Sim.Content;
using Hanul.Sim.Hashing;
using Hanul.Sim.Serialization;

namespace Hanul.Sim.Campaign;

public enum HouseNegotiationMood : byte { Opposed, Hesitant, Receptive }

public enum HouseMediatorStanding : byte { LocalWisdom, LocalOffice, MutualTrust }

public readonly record struct HouseMediatorOffer(Character Person, HouseMediatorStanding Standing);

/// <summary>What a reconciliation can draw on from a previous mediation.</summary>
public readonly record struct HouseMediationTrust(int Mediator, bool Available)
{
    public bool Inherited { get; init; }
}

public sealed partial class CampaignWorld
{
    private const uint HouseSettlementsTag = 0x53544350; // PCTS
    private const uint HouseTrucesTag = 0x45435254; // TRCE
    private const uint HousePactReviewsTag = 0x56524350; // PCRV
    private const int HouseMeetingInterval = 9;
    private const int KeptTruceTrust = 10;
    private const int KeptPactTrust = 8;
    private const string HousePactReview = "house_pact_review";
    private const string HouseMemorialMeeting = "house_memorial";
    internal const string HouseMediationMeeting = "house_feud_mediation";
    private const int HouseHesitationMargin = 6;
    private const int RememberedMediationTrust = 6;
    private const int ReturningMediatorTrust = 4;
    private const int HouseMediatorTrust = 12;
    private const int HouseMediatorWisdom = 65;
    private static readonly ContentId KeeperOfRitesSeat = ContentId.Parse("core:seat/chaplain");
    private int HouseTruceReviewDays => Math.Max(1, DaysPerYear / 4);
    private int HouseReconciliationRetryDays => Math.Max(1, DaysPerYear / 4);
    private readonly record struct HouseSettlement(int ReviewDay, int PactUntil, int Pending, int NextAidDay = 0, int TruceUntil = 0,
        HouseRepayment[]? FromA = null, HouseRepayment[]? FromB = null, int ReviewedPactUntil = 0);
    private readonly SortedDictionary<(int A, int B), HouseSettlement> _houseSettlements = new();
    private ILookup<string?, CourtEventDef>? _houseMatterDefs;

    internal static bool IsHouseMatter(CourtEventDef def) =>
        def.Other is "house_favor" or "house_crown" or "house_feud" or "house_aid" or "house_truce_review"
            or HouseMemorialMeeting or HousePactReview or HouseMediationMeeting;

    public int HousePactEndOf(Character first, Character second) =>
        HouseConnectionOf(first, second) is { Regard: > 0 } tie
            && _houseSettlements.TryGetValue((tie.HouseA, tie.HouseB), out var state)
            && state.PactUntil > Day ? state.PactUntil : 0;

    public int HouseTruceEndOf(Character first, Character second) =>
        HouseConnectionOf(first, second) is { Regard: < 0 } tie ? HouseTruceEnd(tie) : 0;

    private int HouseTruceEnd(HouseConnection tie)
    {
        int ends = _houseSettlements.GetValueOrDefault((tie.HouseA, tie.HouseB)).TruceUntil;
        return ends > Day ? ends : 0;
    }

    /// <summary>When ordinary house talks can resume after the last meeting, if they are still paused.</summary>
    public int HouseDiscussionResume(HouseConnection tie)
    {
        HouseSettlement state = _houseSettlements.GetValueOrDefault((tie.HouseA, tie.HouseB));
        return state.TruceUntil <= Day && state.PactUntil <= Day && state.ReviewDay > Day
            && _houseConnections.ContainsKey((tie.HouseA, tie.HouseB)) ? state.ReviewDay : 0;
    }

    private void BreakHouseTruce(Character winner, Character loser, int where)
    {
        if (HouseConnectionOf(winner, loser) is not { Regard: < 0 } tie || HouseTruceEnd(tie) == 0)
            return;

        var key = (tie.HouseA, tie.HouseB);
        _houseSettlements[key] = _houseSettlements[key] with { TruceUntil = 0, ReviewDay = Day };
        NoteHouseEcho(winner, loser, tie, HouseEcho.TruceBroken, where);
    }

    public IEnumerable<(int OtherHouse, int Regard, int PactDays, int TruceDays)> HouseRelationsOf(int house)
    {
        foreach (HouseConnection tie in _houseConnections.Values)
        {
            if (tie.HouseA != house && tie.HouseB != house)
            {
                continue;
            }

            int regard = HouseRegard(tie);
            if (regard != 0)
            {
                int pact = regard > 0 ? _houseSettlements.GetValueOrDefault((tie.HouseA, tie.HouseB)).PactUntil - Day : 0;
                int truce = regard < 0 ? Math.Max(0, HouseTruceEnd(tie) - Day) : 0;
                yield return (tie.HouseA == house ? tie.HouseB : tie.HouseA, regard, Math.Max(0, pact), truce);
            }
        }
    }

    private bool DescendedFromHouseWitness(Character person, HouseConnection tie, int generations = 3) =>
        tie.IsParentOf(person) || generations > 1
        && (CharacterById(person.Father) is { } father && DescendedFromHouseWitness(father, tie, generations - 1)
            || CharacterById(person.Mother) is { } mother && DescendedFromHouseWitness(mother, tie, generations - 1));

    private bool CanDiscussHouseMatter(Character person) =>
        person.IsAdultAt(Day, DaysPerYear) && AtRestForSaga(person) && !IsBusy(person)
        && person.Army < 0 && person.Follows < 0 && !Awaiting(person.Id);

    private bool CanOfferHouseAlliance(Character a, Character b) =>
        a.Faction >= 0 && b.Faction >= 0 && a.Faction != b.Faction
        && RulerOf(a.Faction)?.Id == a.Id && RulerOf(b.Faction)?.Id == b.Id
        && RegionsHeld(a.Faction) > 0 && RegionsHeld(b.Faction) > 0
        && StanceOf(a.Faction, b.Faction) == Stance.Peace
        && (Neighbours(a.Faction, b.Faction) || SharedEnemy(a.Faction, b.Faction))
        && OpinionOf(a.Faction, b.Faction) >= -10 && OpinionOf(b.Faction, a.Faction) >= -10;

    private string? HouseMatterKind(Character a, Character b, HouseConnection tie, HouseSettlement settlement, bool planningVisit = false)
    {
        if (a.Faction >= 0 && b.Faction >= 0 && AtWar(a.Faction, b.Faction))
            return null;

        if (tie.Regard >= HouseConnectionThreshold)
        {
            if (PactReviewWindow(settlement))
                return HousePactReview;
            if (CanOfferHouseAlliance(a, b))
                return "house_crown";
        }
        if (!planningVisit && (LocationOf(a) != LocationOf(b) || !HasTown(LocationOf(a))))
            return null;

        if (tie.Regard <= -HouseConnectionThreshold)
        {
            if (settlement.TruceUntil > Day)
                return TruceReviewWindow(settlement) ? "house_truce_review" : null;

            return tie.Memorial is { Included: false } && HouseMatterDefinitions(HouseMemorialMeeting).Any()
                ? HouseMemorialMeeting : "house_feud";
        }

        if (tie.Regard < HouseConnectionThreshold)
        {
            return null;
        }

        if (settlement.PactUntil <= Day)
            return "house_favor";

        return !planningVisit && CanGivePactAid(a, b, settlement) ? "house_aid" : null;
    }

    private bool PactReviewWindow(HouseSettlement state) =>
        state.PactUntil > Day && state.PactUntil - Day <= Math.Max(1, DaysPerYear / 4)
        && HouseMatterDefinitions(HousePactReview).Any();

    private bool HouseTieOldEnoughForTalk(HouseConnection tie, HouseSettlement state) =>
        Day - tie.Day >= DaysPerYear / 12 || tie.Regard > 0 && PactReviewWindow(state);

    private bool TruceReviewWindow(HouseSettlement state) =>
        state.TruceUntil > Day && state.TruceUntil - Day <= HouseTruceReviewDays;

    private bool HouseMeetingDue(HouseSettlement state)
    {
        if (state.TruceUntil > Day)
            return state.ReviewDay == state.TruceUntil && TruceReviewWindow(state);
        if (PactReviewWindow(state))
            return state.ReviewedPactUntil != state.PactUntil && PendingCourtEventById(state.Pending) is null;
        return state.ReviewDay <= Day;
    }

    private bool CanGivePactAid(Character donor, Character receiver, HouseSettlement state) =>
        state.NextAidDay <= Day && NeedsHouseAid(receiver) && donor.Silver >= 12 && donor.Silver - receiver.Silver > 8;

    private static bool NeedsHouseAid(Character person) => person.Silver <= 12 || person.Stress >= 50;

    private bool CanRepresentHouse(Character subject) => IsHero(subject.Id)
        || subject.Faction >= 0 && RulerOf(subject.Faction)?.Id == subject.Id;

    private HouseConnection? HouseMeetingTie(Character subject, Character other)
    {
        if (!CanRepresentHouse(subject)
            || AreKin(subject, other)
            || HouseConnectionOf(subject, other) is not { } tie
            || !HouseTieOldEnoughForTalk(tie, _houseSettlements.GetValueOrDefault((tie.HouseA, tie.HouseB)))
            || !DescendedFromHouseWitness(subject, tie) && !DescendedFromHouseWitness(other, tie))
            return null;
        return tie;
    }

    public bool HasHouseTruceReviewWindow(Character subject)
    {
        Span<HouseLineEntry> line = stackalloc HouseLineEntry[HouseLineSize];
        int length = DescribeHouseLine(subject, line);
        foreach ((var pair, HouseSettlement state) in _houseSettlements)
        {
            if (TruceReviewWindow(state) && HouseMeetingDue(state)
                && (FindHouseBranch(line[..length], pair.A) >= 0 || FindHouseBranch(line[..length], pair.B) >= 0))
                return true;
        }
        return false;
    }

    /// <summary>What the families can still discuss, before checking whether the representatives are in the same town.</summary>
    public (HouseConnection Tie, int Ends)? HouseTruceReviewWith(Character subject, Character other)
    {
        if (!subject.IsAlive || !other.IsAlive || !subject.IsAdultAt(Day, DaysPerYear) || !other.IsAdultAt(Day, DaysPerYear)
            || (subject.Faction >= 0 && other.Faction >= 0 && AtWar(subject.Faction, other.Faction))
            || HouseMeetingTie(subject, other) is not { Regard: <= -HouseConnectionThreshold } tie)
            return null;

        var state = _houseSettlements.GetValueOrDefault((tie.HouseA, tie.HouseB));
        return TruceReviewWindow(state) && HouseMeetingDue(state) && HouseMatterDefinitions("house_truce_review").Any()
            ? (tie, state.TruceUntil) : null;
    }

    public (HouseConnection Tie, string Kind)? HouseMeetingWith(Character subject, Character other)
    {
        if (!CanDiscussHouseMatter(subject) || !CanDiscussHouseMatter(other)
            || LocationOf(subject) != LocationOf(other) || !HasTown(LocationOf(subject))
            || HouseMeetingTie(subject, other) is not { } tie)
            return null;

        var state = _houseSettlements.GetValueOrDefault((tie.HouseA, tie.HouseB));
        if (HouseMatterKind(subject, other, tie, state) is not { } kind)
            return null;

        if (HouseMeetingDue(state))
            return HouseMatterDefinitions(kind).Any() ? (tie, kind) : null;

        return kind == "house_feud" && CanMediateBeforeReview(state) && HouseMatterDefinitions(HouseMediationMeeting).Any()
            && FindHouseMediator(subject, other, tie, state) is not null ? (tie, HouseMediationMeeting) : null;
    }

    private bool CanMediateBeforeReview(HouseSettlement state) =>
        state.TruceUntil <= Day && state.PactUntil <= Day && state.ReviewDay - Day > HouseReconciliationRetryDays
        && PendingCourtEventById(state.Pending) is null;

    /// <summary>A topic for a future visit, independent of the other person's current location or availability.</summary>
    public (HouseConnection Tie, string Kind)? HouseMeetingProspect(Character subject, Character other)
    {
        if (!CanDiscussHouseMatter(subject) || !other.IsAlive || !other.IsAdultAt(Day, DaysPerYear)
            || HouseMeetingTie(subject, other) is not { } tie)
            return null;

        HouseSettlement state = _houseSettlements.GetValueOrDefault((tie.HouseA, tie.HouseB));
        return HouseMeetingDue(state) && HouseMatterKind(subject, other, tie, state, planningVisit: true) is { } kind
            && kind != "house_truce_review" && HouseMatterDefinitions(kind).Any()
            ? (tie, kind) : null;
    }

    /// <summary>The last personal mediation of this feud, even while a new meeting is unavailable.</summary>
    public Memory? RecentHouseMediation(Character subject, HouseConnection tie, int otherId = -1)
    {
        HouseSettlement state = _houseSettlements.GetValueOrDefault((tie.HouseA, tie.HouseB));
        if (tie.Regard >= 0 || state.TruceUntil > Day || SoulOf(subject.Id) is not { } soul)
            return null;

        for (int i = soul.Memories.Count - 1; i >= 0; i--)
        {
            Memory memory = soul.Memories[i];
            if (memory.Kind == MemoryKind.HouseAccountsHeard && memory.Day <= Day && memory.Day >= tie.Day
                && Day - memory.Day <= DaysPerYear && (otherId < 0 || otherId == memory.Other)
                && CharacterById(memory.Other) is { } other && HouseConnectionOf(subject, other) is { } current
                && current.HouseA == tie.HouseA && current.HouseB == tie.HouseB)
                return memory;
        }
        return null;
    }

    /// <summary>A mediated feud can be revisited before the next meeting is due, but can only be discussed from that date.</summary>
    public (HouseConnection Tie, int Reopens)? HouseMediationFollowUp(Character subject, Character other)
    {
        if (!CanDiscussHouseMatter(subject) || !CanRepresentHouse(subject) || !other.IsAlive
            || !other.IsAdultAt(Day, DaysPerYear) || AreKin(subject, other)
            || HouseConnectionOf(subject, other) is not { } tie
            || RecentHouseMediation(subject, tie, other.Id) is null && EarlierHouseMediationBetween(subject, other, tie) is null)
            return null;

        HouseSettlement state = _houseSettlements.GetValueOrDefault((tie.HouseA, tie.HouseB));
        if (state.ReviewDay <= Day || PendingCourtEventById(state.Pending) is not null
            || HouseMatterKind(subject, other, tie, state, planningVisit: true) != "house_feud")
            return null;

        return (tie, state.ReviewDay);
    }

    public HouseConnection? HouseConnectionForMeeting(int pending)
    {
        foreach (var (key, state) in _houseSettlements)
        {
            if (state.Pending == pending && _houseConnections.TryGetValue(key, out HouseConnection tie))
                return tie;
        }

        return null;
    }

    private IEnumerable<CourtEventDef> HouseMatterDefinitions(string kind)
    {
        _houseMatterDefs ??= CourtEventDefs.Where(IsHouseMatter).ToLookup(def => def.Other);
        return _houseMatterDefs[kind];
    }

    private void DiscussHouseTie(DiscussHouseTieCommand command)
    {
        Character? subject = CharacterById(HeroOf(command.PlayerId)) ?? RulerOf(command.PlayerId);
        if (subject is null || CharacterById(command.Other) is not { } other
            || HouseMeetingWith(subject, other) is not { } meeting)
            return;

        BeginHouseMeeting(subject, other, meeting.Tie, meeting.Kind, waitForPlayer: true);
    }

    private bool BeginHouseMeeting(Character subject, Character other, HouseConnection tie, string kind, bool waitForPlayer)
    {
        CourtEventDef[] defs = HouseMatterDefinitions(kind).ToArray();
        if (defs.Length == 0)
            return false;

        CourtEventDef def = defs[(Day + subject.Id + other.Id) % defs.Length];
        int id = _nextCourtEventId++;
        var key = (tie.HouseA, tie.HouseB);
        HouseSettlement state = _houseSettlements.GetValueOrDefault(key);
        bool reviewingTruce = kind == "house_truce_review";
        bool reviewingPact = kind == HousePactReview;
        int expires = reviewingTruce ? Math.Min(Day + CourtEventDays, state.TruceUntil)
            : reviewingPact ? Math.Min(Day + CourtEventDays, state.PactUntil) : Day + CourtEventDays;
        var pending = new PendingCourtEvent(id, def.Id, subject.Id, other.Id, subject.Faction, Day, expires);
        // Each agreement has one renewal meeting before it expires.
        int reviewDay = kind == HouseMediationMeeting ? state.ReviewDay
            : reviewingTruce ? Day : reviewingPact ? state.PactUntil : Day + DaysPerYear;
        _houseSettlements[key] = state with { ReviewDay = reviewDay, Pending = id,
            ReviewedPactUntil = reviewingPact ? state.PactUntil : state.ReviewedPactUntil };
        _events.Add(new CampaignEvent(Tick, CampaignEventKind.CourtEventFired, LocationOf(subject), -1, -1,
            pending.Court, subject.Id, other.Id, Value: IndexOfEvent(def.Id), Amount: id));
        if (waitForPlayer)
            _pendingCourtEvents.Add(pending);
        else
            Resolve(pending, NaturalChoice(def, subject, pending));
        return true;
    }

    private void HouseMattersDaily()
    {
        if (_houseConnections.Count == 0)
        {
            return;
        }

        var eligible = _houseConnections.Values.Where(tie =>
        {
            if (Math.Abs(HouseRegard(tie)) < HouseConnectionThreshold || (Day + tie.HouseA + tie.HouseB) % HouseMeetingInterval != 0)
                return false;
            HouseSettlement state = _houseSettlements.GetValueOrDefault((tie.HouseA, tie.HouseB));
            return HouseTieOldEnoughForTalk(tie, state) && HouseMeetingDue(state);
        }).ToArray();
        if (eligible.Length == 0)
        {
            return;
        }

        var byHouse = new Dictionary<int, List<Character>>();
        Span<HouseLineEntry> line = stackalloc HouseLineEntry[HouseLineSize];
        foreach (Character person in _people.Where(CanDiscussHouseMatter))
        {
            int length = DescribeHouseLine(person, line);
            for (int i = 0; i < length; i++)
                IndexHouseRepresentative(byHouse, line[i].House, person);
        }

        var seen = new HashSet<int>();
        foreach (HouseConnection tie in eligible)
        {
            var key = (tie.HouseA, tie.HouseB);
            HouseSettlement prior = _houseSettlements.GetValueOrDefault(key);
            if (!byHouse.TryGetValue(tie.HouseA, out var first) || !byHouse.TryGetValue(tie.HouseB, out var second)
                || FindHouseMeeting(tie, prior, first, second, seen) is not { } meeting)
            {
                continue;
            }

            Character subject = meeting.Subject;
            Character other = meeting.Other;
            if (BeginHouseMeeting(subject, other, tie, meeting.Kind, IsHero(subject.Id) || subject.Post == CharacterPost.Ruler))
            {
                seen.Add(subject.Id);
                seen.Add(other.Id);
            }
        }
    }

    private static void IndexHouseRepresentative(Dictionary<int, List<Character>> index, int house, Character person)
    {
        if (house < 0)
        {
            return;
        }

        if (!index.TryGetValue(house, out var people))
        {
            index[house] = people = new List<Character>();
        }

        people.Add(person);
    }

    private (Character Subject, Character Other, string Kind)? FindHouseMeeting(HouseConnection lineage, HouseSettlement state,
        List<Character> first, List<Character> second, HashSet<int> seen)
    {
        (Character Subject, Character Other, string Kind)? best = null;
        int bestScore = int.MinValue;
        foreach (Character a in first)
        {
            if (seen.Contains(a.Id) || Awaiting(a.Id))
            {
                continue;
            }

            foreach (Character b in second)
            {
                if (b.Id == a.Id || seen.Contains(b.Id) || Awaiting(b.Id) || AreKin(a, b)
                    || HouseConnectionOf(a, b) is not { } tie || tie.HouseA != lineage.HouseA || tie.HouseB != lineage.HouseB)
                {
                    continue;
                }

                bool heirA = DescendedFromHouseWitness(a, tie);
                bool heirB = DescendedFromHouseWitness(b, tie);
                if (!heirA && !heirB)
                {
                    continue;
                }

                bool swap = IsHero(b.Id) || (!IsHero(a.Id) && (b.Post == CharacterPost.Ruler && a.Post != CharacterPost.Ruler
                    || (b.Post == a.Post && heirB && !heirA)));
                Character subject = swap ? b : a;
                Character other = swap ? a : b;
                if (state.PactUntil > Day && !PactReviewWindow(state) && NeedsHouseAid(subject) && !IsHero(subject.Id))
                {
                    (subject, other) = (other, subject);
                }

                if (HouseMatterKind(subject, other, tie, state) is not { } kind)
                {
                    continue;
                }

                int score = (kind == "house_crown" ? 8 : 0) + (IsHero(subject.Id) ? 6 : 0) + (heirA && heirB ? 4 : 0)
                    + (subject.Id == tie.WitnessA || subject.Id == tie.WitnessB ? 0 : 1)
                    + (other.Id == tie.WitnessA || other.Id == tie.WitnessB ? 0 : 1);
                if (score > bestScore)
                {
                    best = (subject, other, kind);
                    bestScore = score;
                }
            }
        }

        return best;
    }

    private (HouseConnection Tie, HouseSettlement Settlement)? ActiveHouseMatter(
        PendingCourtEvent pending, CourtEventDef def, Character subject, Character other)
    {
        if (!AtRestForSaga(other) || !AtRestForSaga(subject)
            || subject.Faction != pending.Court || subject.Army >= 0 || other.Army >= 0
            || HouseConnectionOf(subject, other) is not { } tie)
        {
            return null;
        }

        var key = (tie.HouseA, tie.HouseB);
        if (!_houseSettlements.TryGetValue(key, out var state) || state.Pending != pending.Id)
            return null;
        string? kind = HouseMatterKind(subject, other, tie, state);
        // Existing meetings can still conclude when a more specific topic becomes available.
        return (def.Other == kind || def.Other == "house_feud" && kind == HouseMemorialMeeting
            || def.Other == HouseMediationMeeting && kind == "house_feud" && state.TruceUntil <= Day && state.PactUntil <= Day
            || kind == HousePactReview && (def.Other == "house_aid" && CanGivePactAid(subject, other, state)
                || def.Other == "house_crown" && CanOfferHouseAlliance(subject, other))) ? (tie, state) : null;
    }

    /// <summary>How the other house seems to receive this proposal. Near the threshold, either answer is possible.</summary>
    public HouseNegotiationMood? HouseProposalMood(PendingCourtEvent pending, CourtEffectKind kind)
    {
        if (!RequiresHouseConsent(kind) || CharacterById(pending.Subject) is not { } subject
            || CharacterById(pending.Other) is not { } other || !Content.TryGetCourtEvent(pending.EventId, out var def) || def is null
            || ActiveHouseMatter(pending, def, subject, other) is not { } matter)
            return null;

        var (margin, support, _) = HouseConsent(subject, other, matter.Tie, matter.Settlement, kind, def.Other);
        return (margin + support) switch
        {
            < -HouseHesitationMargin => HouseNegotiationMood.Opposed,
            >= HouseHesitationMargin => HouseNegotiationMood.Receptive,
            _ => HouseNegotiationMood.Hesitant,
        };
    }

    public HouseMediationTrust? HouseReconciliationSupport(PendingCourtEvent pending)
    {
        if (!_content.TryGetCourtEvent(pending.EventId, out var def) || def?.Other != "house_feud"
            || CharacterById(pending.Subject) is not { } subject || CharacterById(pending.Other) is not { } other
            || ActiveHouseMatter(pending, def, subject, other) is not { } matter)
            return null;

        return EarlierHouseMediationBetween(subject, other, matter.Tie);
    }

    /// <summary>Both families can carry the same account forward when a delegate's child takes their place.</summary>
    public HouseMediationTrust? EarlierHouseMediationBetween(Character subject, Character other, HouseConnection tie)
    {
        if (MatchingAccounts(subject, other) is { } personal)
            return Trust(personal, inherited: false);

        ReadOnlySpan<int> firstFamily = [subject.Id, subject.Father, subject.Mother];
        ReadOnlySpan<int> secondFamily = [other.Id, other.Father, other.Mother];
        Memory? earlier = null;
        foreach (int firstId in firstFamily)
        {
            if (CharacterById(firstId) is not { } first)
                continue;
            foreach (int secondId in secondFamily)
            {
                if (firstId == secondId || firstId == subject.Id && secondId == other.Id
                    || CharacterById(secondId) is not { } second || MatchingAccounts(first, second) is not { } account)
                    continue;
                if (!earlier.HasValue || account.Day > earlier.Value.Day)
                    earlier = account;
            }
        }
        return earlier is { } inherited ? Trust(inherited, inherited: true) : null;

        Memory? MatchingAccounts(Character first, Character second) =>
            RecentHouseMediation(first, tie, second.Id) is { } record
            && RecentHouseMediation(second, tie, first.Id) is { } reciprocal
            && record.Day == reciprocal.Day && record.Region == reciprocal.Region && record.Value == reciprocal.Value
                ? record : null;

        HouseMediationTrust Trust(Memory account, bool inherited)
        {
            bool available = CharacterById(account.Value) is { } mediator && CanHearHouseMediator(subject, other, tie, mediator,
                Math.Min(subject.RelationWith(mediator.Id), other.RelationWith(mediator.Id)), LocationOf(subject));
            return new HouseMediationTrust(account.Value, available) { Inherited = inherited };
        }
    }

    public Character? HouseMediatorFor(PendingCourtEvent pending) => QuoteHouseMediator(pending)?.Person;

    /// <summary>Finds someone both houses can hear out while a direct reconciliation would be refused.</summary>
    public HouseMediatorOffer? QuoteHouseMediator(PendingCourtEvent pending)
    {
        if (!_content.TryGetCourtEvent(pending.EventId, out var def) || def?.Other is not ("house_feud" or HouseMediationMeeting)
            || CharacterById(pending.Subject) is not { } subject || CharacterById(pending.Other) is not { } other
            || ActiveHouseMatter(pending, def, subject, other) is not { } matter
            || HouseMatterKind(subject, other, matter.Tie, matter.Settlement) != "house_feud")
            return null;

        return FindHouseMediator(subject, other, matter.Tie, matter.Settlement);
    }

    private HouseMediatorOffer? FindHouseMediator(Character subject, Character other, HouseConnection tie, HouseSettlement state)
    {
        var (margin, support, _) = HouseConsent(subject, other, tie, state, CourtEffectKind.HouseReconciliation, "house_feud");
        if (margin + support >= 0)
            return null;

        int where = LocationOf(subject);
        int owner = _regions[where].Owner;
        int governor = GovernorOf(where)?.Id ?? -1;
        int ruler = RulerOf(owner)?.Id ?? -1;
        int keeper = MinisterOf(owner, SeatIndexOf(KeeperOfRitesSeat))?.Id ?? -1;
        HouseMediatorOffer? best = null;
        int bestTrust = -1;
        foreach (Character person in _people)
        {
            int trust = Math.Min(subject.RelationWith(person.Id), other.RelationWith(person.Id));
            if (!CanHearHouseMediator(subject, other, tie, person, trust, where))
                continue;

            HouseMediatorStanding? standing = trust >= HouseMediatorTrust ? HouseMediatorStanding.MutualTrust
                : person.Id == governor || person.Id == ruler || person.Id == keeper ? HouseMediatorStanding.LocalOffice
                : person.Wisdom >= HouseMediatorWisdom && !person.HasTrait(CharacterTrait.Cruel) ? HouseMediatorStanding.LocalWisdom
                : null;
            if (standing is not { } reason)
                continue;

            if (best is not { } prior || reason > prior.Standing
                || reason == prior.Standing && (trust > bestTrust || trust == bestTrust && person.Wisdom > prior.Person.Wisdom))
            {
                best = new HouseMediatorOffer(person, reason);
                bestTrust = trust;
            }
        }
        return best;
    }

    private bool CanHearHouseMediator(Character subject, Character other, HouseConnection tie, Character person, int trust, int where) =>
        trust >= 0 && person.Id != subject.Id && person.Id != other.Id && !IsHero(person.Id)
        && CanDiscussHouseMatter(person) && LocationOf(person) == where
        && person.House != tie.HouseA && person.House != tie.HouseB
        && !AreKin(person, subject) && !AreKin(person, other) && person.Spouse != subject.Id && person.Spouse != other.Id
        && person.RelationWith(subject.Id) >= 0 && person.RelationWith(other.Id) >= 0
        && (person.Faction < 0 || (subject.Faction < 0 || !AtWar(person.Faction, subject.Faction))
            && (other.Faction < 0 || !AtWar(person.Faction, other.Faction)));

    private static bool RequiresHouseConsent(CourtEffectKind kind) =>
        kind is CourtEffectKind.HousePact or CourtEffectKind.HouseTruce or CourtEffectKind.HouseReconciliation or CourtEffectKind.HouseMemorial;

    private (int Margin, int Support, ChildhoodEpisode? Lesson) HouseConsent(Character subject, Character other, HouseConnection tie,
        HouseSettlement state, CourtEffectKind kind, string? topic)
    {
        int regard = other.RelationWith(subject.Id);
        Soul? soul = SoulOf(other.Id);
        int mercy = soul?.FacetOf(Facet.Compassion) ?? 0;
        if (kind == CourtEffectKind.HousePact)
            return (regard + tie.Regard * 2 + mercy / 4 + 5 + (topic == HousePactReview ? KeptPactTrust : 0),
                HouseSupportCredit(subject, other, state), null);

        int patience = soul?.FacetOf(Facet.Temperance) ?? 0;
        int baseMargin = regard + (mercy + patience) / 4 + tie.Regard;
        ChildhoodEpisode? lesson = null;
        if (kind is CourtEffectKind.HouseTruce or CourtEffectKind.HouseReconciliation
            && _housePeace.TryGetValue((tie.HouseA, tie.HouseB), out HousePeace peace))
        {
            baseMargin += RememberedHousePeaceTrust;
            bool otherWitness = PeaceMealSupport(subject, other, peace).HasValue || PeaceWeddingSupport(subject, other, peace).HasValue;
            if (!otherWitness)
                lesson = PeaceLessonSupport(subject, other, peace, kind);
            if (otherWitness || lesson.HasValue)
                baseMargin += PersonalPeaceReconciliationTrust;
        }
        return kind switch
        {
            CourtEffectKind.HouseMemorial => (baseMargin + 55, 0, null),
            CourtEffectKind.HouseTruce => (baseMargin + 45, 0, lesson),
            CourtEffectKind.HouseReconciliation when topic == "house_feud" && EarlierHouseMediationBetween(subject, other, tie) is { } trust =>
                (baseMargin + 27, (trust.Inherited ? RememberedMediationTrust / 2 : RememberedMediationTrust)
                    + (trust.Available ? ReturningMediatorTrust : 0), lesson),
            _ => (baseMargin + 27, topic == "house_truce_review" ? KeptTruceTrust : 0, lesson),
        };
    }

    private void ResolveHouseMatter(PendingCourtEvent pending, CourtEventDef def, Character subject,
        Character? other, CourtEffect effect)
    {
        if (other is null || ActiveHouseMatter(pending, def, subject, other) is not { } matter)
        {
            return;
        }

        var (tie, state) = matter;
        Character? mediator = effect.Kind == CourtEffectKind.HouseMediation ? HouseMediatorFor(pending) : null;
        if (effect.Kind == CourtEffectKind.HouseMediation && mediator is null)
            return;

        var key = (tie.HouseA, tie.HouseB);
        _houseSettlements[key] = state with { Pending = -1 };
        int paid = 0;
        int where = LocationOf(subject);
        HouseEcho echo;
        bool reviewingTruce = def.Other == "house_truce_review";
        bool reviewingPact = def.Other == HousePactReview;
        int consentMargin = 0;
        ChildhoodEpisode? decisiveLesson = null;
        if (RequiresHouseConsent(effect.Kind))
        {
            var (margin, support, lesson) = HouseConsent(subject, other, tie, state, effect.Kind, def.Other);
            if (margin + support < 0)
            {
                HouseEcho refusal = effect.Kind switch
                {
                    CourtEffectKind.HousePact => reviewingPact ? HouseEcho.PactRenewalRefused : HouseEcho.PactRefused,
                    CourtEffectKind.HouseMemorial => HouseEcho.MemorialRefused,
                    CourtEffectKind.HouseTruce => reviewingTruce ? HouseEcho.TruceRenewalRefused : HouseEcho.TruceRefused,
                    _ => reviewingTruce ? HouseEcho.TruceReconciliationRefused : HouseEcho.ReconciliationRefused,
                };
                if (refusal == HouseEcho.ReconciliationRefused && margin + support >= -HouseHesitationMargin)
                {
                    // A hesitant refusal leaves room to come back with a smaller proposal.
                    HouseSettlement closed = _houseSettlements[key];
                    _houseSettlements[key] = closed with { ReviewDay = Math.Min(state.ReviewDay, Day + HouseReconciliationRetryDays) };
                }
                NoteHouseEcho(subject, other, tie, refusal, where, courtEvent: pending.Id);
                return;
            }
            consentMargin = margin;
            if (margin + support < PersonalPeaceReconciliationTrust)
                decisiveLesson = lesson;
        }

        switch (effect.Kind)
        {
            case CourtEffectKind.HousePact:
                _houseSettlements[key] = state with
                {
                    Pending = -1, PactUntil = (reviewingPact ? state.PactUntil : Day) + 4 * DaysPerYear,
                    ReviewDay = Day + DaysPerYear / 2, ReviewedPactUntil = 0,
                };
                StrengthenHouseTie(subject, other, tie, 8, 4);
                if (def.Other == "house_crown")
                {
                    SendHouseAllianceOffer(subject, other);
                }

                echo = reviewingPact ? HouseEcho.PactRenewed : HouseEcho.Pact;
                break;

            case CourtEffectKind.HouseRepayment:
            case CourtEffectKind.HouseAid:
                bool honoringPact = effect.Kind == CourtEffectKind.HouseAid;
                paid = honoringPact ? SpendableHouseAid(subject, other, effect.Amount)
                    : Math.Min(effect.Amount, Math.Min(subject.Silver, int.MaxValue - other.Silver));
                if (paid <= 0)
                {
                    NoteHouseEcho(subject, other, tie, HouseEcho.AidDeferred, where, courtEvent: pending.Id);
                    return;
                }

                GiveHouseSupport(subject, other, tie, paid);
                HouseSettlement remembered = RememberHouseSupport(state with { Pending = -1 }, tie, subject, other, paid);
                _houseSettlements[key] = honoringPact
                    ? remembered with { NextAidDay = Day + Math.Max(1, DaysPerYear / 2) }
                    : remembered;
                echo = honoringPact ? HouseEcho.Aid : HouseEcho.Repayment;
                break;

            case CourtEffectKind.HouseMemorial:
                if (tie.Memorial is not { Included: false } omitted)
                    return;
                // Repair this omission, using the unattenuated tie so maternal branches give the same result.
                HouseConnection source = _houseConnections[key];
                int remaining = HouseRegard(source) + MemorialOmissionCost;
                var restored = omitted with { Included = true, Region = where };
                StrengthenHouseTie(subject, other, tie, 4, remaining >= 0 ? 2 - HouseRegard(source) : MemorialOmissionCost);
                tie = _houseConnections[key] with { Memorial = restored };
                _houseConnections[key] = tie;
                _houseSettlements[key] = state with { Pending = -1, ReviewDay = Day + HouseReconciliationRetryDays };
                echo = HouseEcho.MemorialRestored;
                break;

            case CourtEffectKind.HouseTruce:
                int ends = (reviewingTruce ? state.TruceUntil : Day) + DaysPerYear;
                _houseSettlements[key] = state with { Pending = -1, TruceUntil = ends, ReviewDay = ends };
                subject.ChangeRelation(other.Id, 5);
                other.ChangeRelation(subject.Id, 5);
                AddStress(subject, -3);
                AddStress(other, -3);
                echo = reviewingTruce ? HouseEcho.TruceRenewed : HouseEcho.Truce;
                break;

            case CourtEffectKind.HouseMediation:
                // Keep the original witnesses and any memorial while easing the feud.
                int easing = Math.Clamp(-HouseConnectionThreshold - tie.Regard, 0, 4);
                StrengthenHouseTie(subject, other, tie, 5, easing);
                tie = _houseConnections[key];
                int mediationReview = Day + HouseReconciliationRetryDays;
                _houseSettlements[key] = state with { Pending = -1,
                    ReviewDay = def.Other == HouseMediationMeeting ? Math.Min(state.ReviewDay, mediationReview) : mediationReview };
                SoulOf(subject.Id)?.Remember(new Memory(Day, MemoryKind.HouseAccountsHeard, other.Id, where, mediator!.Id));
                SoulOf(other.Id)?.Remember(new Memory(Day, MemoryKind.HouseAccountsHeard, subject.Id, where, mediator!.Id));
                echo = HouseEcho.Mediated;
                break;
            case CourtEffectKind.HouseReconciliation:
                RememberHousePeace(tie, subject, other, where);
                _houseConnections.Remove(key);
                _houseSettlements[key] = new HouseSettlement(Day + 2 * DaysPerYear, 0, -1);
                subject.ChangeRelation(other.Id, 18);
                other.ChangeRelation(subject.Id, 18);
                AddStress(subject, -9);
                AddStress(other, -9);
                echo = HouseEcho.Reconciliation;
                break;

            case CourtEffectKind.HouseRetaliation:
                int regard = other.RelationWith(subject.Id);
                if (other.HasTrait(CharacterTrait.Brave) || other.Valour + regard / 2 >= subject.Valour - 12)
                {
                    echo = Duel(subject, other, where) ? HouseEcho.RetaliationWon : HouseEcho.RetaliationLost;
                }
                else
                {
                    AddStress(subject, 3);
                    AddStress(other, 6);
                    echo = HouseEcho.Reproach;
                }

                StrengthenHouseTie(subject, other, tie, -8, -4);
                break;

            default:
                return;
        }

        if (decisiveLesson is { } account)
        {
            int listener = account.Child == subject.Id ? other.Id : subject.Id;
            SoulOf(listener)?.Remember(new Memory(Day, MemoryKind.AcceptedAfterHouseLesson, account.Child, where, (int)account.Response));
        }

        NoteHouseEcho(subject, other, tie, echo, where, paid, pending.Id,
            (echo is HouseEcho.Pact or HouseEcho.PactRenewed) && consentMargin < 0,
            echo == HouseEcho.Reconciliation && consentMargin < 0 && decisiveLesson is null, mediator?.Id ?? -1,
            decisiveLesson?.Child ?? -1);
    }

    private void StrengthenHouseTie(Character subject, Character other, HouseConnection tie, int personal, int house)
    {
        subject.ChangeRelation(other.Id, personal);
        other.ChangeRelation(subject.Id, personal);
        var key = (tie.HouseA, tie.HouseB);
        HouseConnection source = _houseConnections[key];
        _houseConnections[key] = source with { Regard = Math.Clamp(HouseRegard(source) + house,
            -HouseConnectionLimit, HouseConnectionLimit), Day = Day };
    }

    private void SendHouseAllianceOffer(Character subject, Character other)
    {
        int from = subject.Faction;
        int to = other.Faction;
        ChangeOpinion(from, to, 6);
        ChangeOpinion(to, from, 6);
        if (PendingOffer(from, to, DiplomaticAction.ProposeAlliance) is null
            && PendingOffer(to, from, DiplomaticAction.ProposeAlliance) is null)
        {
            MakeOffer(from, to, DiplomaticAction.ProposeAlliance, 0, -1);
            _events.Add(new CampaignEvent(Tick, CampaignEventKind.AllianceOffered, CapitalOf(from), -1, -1,
                from, subject.Id, other.Id, Value: to));
        }
    }

    private void HouseSettlementsYearly()
    {
        foreach (var (key, state) in _houseSettlements.ToArray())
        {
            HouseRepayment[]? fromA = RetainCurrentRepayments(state.FromA);
            HouseRepayment[]? fromB = RetainCurrentRepayments(state.FromB);
            if (state.ReviewDay <= Day && state.PactUntil <= Day && state.TruceUntil <= Day && fromA is null && fromB is null)
                _houseSettlements.Remove(key);
            else if (fromA != state.FromA || fromB != state.FromB)
                _houseSettlements[key] = state with { FromA = fromA, FromB = fromB };
        }
    }

    private SimWriter? HousePactReviewBlock()
    {
        var reviews = _houseSettlements.Where(entry => entry.Value.ReviewedPactUntil > 0).ToArray();
        if (reviews.Length == 0)
            return null;

        var block = new SimWriter();
        block.WriteUInt32(HousePactReviewsTag);
        block.WriteInt32(reviews.Length);
        foreach (var (key, state) in reviews)
        {
            block.WriteInt32(key.A);
            block.WriteInt32(key.B);
            block.WriteInt32(state.ReviewedPactUntil);
        }
        return block;
    }

    private void HashHouseSettlements(StateHasher hasher)
    {
        if (_houseSettlements.Count == 0)
        {
            return;
        }

        hasher.Add(HouseSettlementsTag);
        hasher.Add(_houseSettlements.Count);
        foreach (var (key, state) in _houseSettlements)
        {
            hasher.Add(key.A);
            hasher.Add(key.B);
            hasher.Add(state.ReviewDay);
            hasher.Add(state.PactUntil);
            hasher.Add(state.Pending);
        }

        var aid = _houseSettlements.Where(entry => entry.Value.NextAidDay > 0).ToArray();
        var truces = _houseSettlements.Where(entry => entry.Value.TruceUntil > 0).ToArray();
        var reviews = HousePactReviewBlock();
        var repayments = HouseRepaymentBlock();
        if (aid.Length > 0 || truces.Length > 0 || reviews is not null || repayments is not null)
        {
            hasher.Add(aid.Length);
            foreach (var (key, state) in aid)
            {
                hasher.Add(key.A);
                hasher.Add(key.B);
                hasher.Add(state.NextAidDay);
            }
        }

        if (truces.Length > 0)
        {
            hasher.Add(HouseTrucesTag);
            hasher.Add(truces.Length);
            foreach (var (key, state) in truces)
            {
                hasher.Add(key.A);
                hasher.Add(key.B);
                hasher.Add(state.TruceUntil);
            }
        }
        if (reviews is not null)
            hasher.Add(reviews.WrittenMemory.Span);
        if (repayments is not null)
            hasher.Add(repayments.WrittenMemory.Span);
    }

    private void SaveHouseSettlements(SimWriter writer)
    {
        if (_houseSettlements.Count == 0)
        {
            return;
        }

        var block = new SimWriter();
        block.WriteInt32(_houseSettlements.Count);
        foreach (var (key, state) in _houseSettlements)
        {
            block.WriteInt32(key.A);
            block.WriteInt32(key.B);
            block.WriteInt32(state.ReviewDay);
            block.WriteInt32(state.PactUntil);
            block.WriteInt32(state.Pending);
        }

        // Older snapshots end after the settlements. Store aid dates only for houses that have used the pact.
        var aid = _houseSettlements.Where(entry => entry.Value.NextAidDay > 0).ToArray();
        var truces = _houseSettlements.Where(entry => entry.Value.TruceUntil > 0).ToArray();
        var reviews = HousePactReviewBlock();
        var repayments = HouseRepaymentBlock();
        if (aid.Length > 0 || truces.Length > 0 || reviews is not null || repayments is not null)
        {
            block.WriteInt32(aid.Length);
            foreach (var (key, state) in aid)
            {
                block.WriteInt32(key.A);
                block.WriteInt32(key.B);
                block.WriteInt32(state.NextAidDay);
            }
        }

        if (truces.Length > 0)
        {
            block.WriteUInt32(HouseTrucesTag);
            block.WriteInt32(truces.Length);
            foreach (var (key, state) in truces)
            {
                block.WriteInt32(key.A);
                block.WriteInt32(key.B);
                block.WriteInt32(state.TruceUntil);
            }
        }

        if (reviews is not null)
        {
            foreach (byte value in reviews.WrittenMemory.Span)
                block.WriteByte(value);
        }
        if (repayments is not null)
            block.WriteBytes(repayments.WrittenMemory.Span);

        writer.WriteUInt32(HouseSettlementsTag);
        writer.WriteBytes(block.WrittenMemory.Span);
    }

    private void LoadHouseSettlements(SimReader reader)
    {
        _houseSettlements.Clear();
        if (!reader.TryReadTag(HouseSettlementsTag))
        {
            return;
        }

        var block = new SimReader(reader.ReadBytes());
        int count = block.ReadInt32();
        if (count < 0 || count > (long)_houses.Count * (_houses.Count - 1) / 2)
        {
            throw new InvalidDataException("Invalid house settlements count.");
        }

        for (int i = 0; i < count; i++)
        {
            int a = block.ReadInt32();
            int b = block.ReadInt32();
            var state = new HouseSettlement(block.ReadInt32(), block.ReadInt32(), block.ReadInt32());
            if (a < 0 || a >= b || b >= _houses.Count || state.ReviewDay < 0 || state.PactUntil < 0
                || state.Pending < -1 || state.Pending >= _nextCourtEventId || !_houseSettlements.TryAdd((a, b), state))
            {
                throw new InvalidDataException("Invalid house settlement.");
            }
        }

        if (!block.EndOfData)
        {
            int aidCount = block.ReadInt32();
            if (aidCount < 0 || aidCount > count)
                throw new InvalidDataException("Invalid house aid count.");

            for (int i = 0; i < aidCount; i++)
            {
                var key = (block.ReadInt32(), block.ReadInt32());
                int nextAidDay = block.ReadInt32();
                if (nextAidDay <= 0 || nextAidDay > Day + DaysPerYear
                    || !_houseSettlements.TryGetValue(key, out var state) || state.NextAidDay != 0)
                    throw new InvalidDataException("Invalid house aid date.");

                _houseSettlements[key] = state with { NextAidDay = nextAidDay };
            }
        }

        if (block.TryReadTag(HouseTrucesTag))
        {
            int truceCount = block.ReadInt32();
            if (truceCount < 1 || truceCount > count)
                throw new InvalidDataException("Invalid house truce count.");

            for (int i = 0; i < truceCount; i++)
            {
                var key = (block.ReadInt32(), block.ReadInt32());
                int ends = block.ReadInt32();
                if (ends <= 0 || ends > Day + DaysPerYear + HouseTruceReviewDays
                    || !_houseSettlements.TryGetValue(key, out var state) || state.TruceUntil != 0)
                    throw new InvalidDataException("Invalid house truce date.");

                _houseSettlements[key] = state with { TruceUntil = ends };
            }
        }

        if (block.TryReadTag(HousePactReviewsTag))
        {
            int reviewCount = block.ReadInt32();
            if (reviewCount < 1 || reviewCount > count)
                throw new InvalidDataException("Invalid house pact review count.");
            for (int i = 0; i < reviewCount; i++)
            {
                var key = (block.ReadInt32(), block.ReadInt32());
                int end = block.ReadInt32();
                if (end <= 0 || !_houseSettlements.TryGetValue(key, out var state)
                    || state.PactUntil != end || state.ReviewedPactUntil != 0)
                    throw new InvalidDataException("Invalid house pact review date.");
                _houseSettlements[key] = state with { ReviewedPactUntil = end };
            }
        }

        if (!block.EndOfData)
            LoadHouseRepayments(new SimReader(block.ReadBytes()), count);

        if (!block.EndOfData)
        {
            throw new InvalidDataException("Unexpected house settlement data.");
        }
    }
}
