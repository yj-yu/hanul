using Godot;
using Hanul.Sim.Campaign;

namespace Hanul.Client.Campaign;

public partial class TownView
{
    private enum BoardVisitKind { Watch, SearchWalk, SearchPost, RiceWalk, RiceHand, Stall }
    private readonly record struct BoardVisit(RallyReport Report, BoardVisitKind Kind, Npc? Person,
        Vector2 StallStep = default, Placed? Workshop = null);

    // The paper follows the people already on this street. Looking out from
    // a room must not find a route from the hero's indoor coordinates.
    private BoardSignal HomecomingSignal() => CurrentBoardVisit(checkDuty: false) is { } visit
        ? visit.Report.Won ? BoardSignal.Rice : BoardSignal.Search : BoardSignal.None;

    private BoardVisit? CurrentBoardVisit(bool checkDuty = true)
    {
        if (_plan == null || _board == null || MayArrange() || _run is not { HeroMode: true, Autoplay: false, Sleeping: false,
                AwaitingBattle: null, AutoResolvingBattle: null, Hero: { IsAlive: true, Army: < 0, TravelTo: < 0 } hero } run
            || run.StationaryTownOf(hero) != _region || run.World.IsBusy(hero) || run.World.IsWorkingMarketShift(hero)
            || run.World.RallyAt(_region) is not { } report || report.Offer.Town != _region
            || !report.Local && report.Offer.Hero != hero.Id || run.World.Day - report.Offer.Day is < 0 or > 1
            || (uint)report.Offer.Way >= (uint)run.World.Ways.Count) return null;

        // Once the searcher comes back the lantern party has disbanded.
        // Match the saved hand, including the household key for unnamed folk.
        if (!report.Won && _searchShift is { Entering: null, Person: var worker } shift
            && LanternBearerKey(worker) == shift.Key && worker.Path == worker.AfterWorkRoute && Available(worker))
        {
            if (shift.Working && run.FinishedSearchHand(_region, shift.Key) && WaitingWithGear(worker))
                return new(report, BoardVisitKind.SearchPost, worker);
            if (!shift.Working && run.ReturnedSearcher(_region) == shift.Key && run.OnSearchShift(_region, shift.Key)
                && WalkingAfterWork(worker))
                return new(report, BoardVisitKind.SearchWalk, worker);
        }

        // The card pauses the last stride as well. Follow the same lamp
        // while its owner crosses the sill and after they reach the bench.
        if (!report.Won && PostedLamp(checkDuty) is { } post
            && (post.Person.InWorkshop || _searchShift?.Entering == post.Door))
            return new(report, BoardVisitKind.SearchPost, post.Person, Workshop: post.Door);

        if (_watchTrail is not { } trail || trail.Report != report) return null;
        if (!report.Won)
        {
            int to = report.Offer.To;
            if (run.SearchWatchFinished(_region) || FollowTownRoad == null || to < 0 || to == _region
                || trail.Searcher == -1 || run.World.Ways[report.Offer.Way].Remains < CampaignWorld.SpentStock
                || checkDuty && (!run.World.TravelLinksOf(_region).Contains(to) || SearcherOnTrail(to) == -1)) return null;
        }
        else
        {
            if (report.Grain <= 0 || !report.Local && UnloadedOn(run, hero) >= report.Offer.Day) return null;
            if (!trail.Served && run.RecentRiceHandoff(_region) is { } receipt)
            {
                if (_hostTrip is { Rice: true, Returning: false } && RiceWalker is { } carrier && CarriesRice(carrier)
                    && receipt.Receiver == Math.Max(-1, carrier.Id) && Available(carrier))
                    return new(report, BoardVisitKind.RiceWalk, carrier);
                if (_rice is { Served: true, Neighbour: var hand } share && hand.Path == share.Approach
                    && hand.Path.Count == 0 && receipt.Receiver == Math.Max(-1, hand.Id) && Available(hand))
                    return new(report, BoardVisitKind.RiceHand, hand);
            }
            if (_stall == null && _marketDoor == null) return null;
        }

        // UpdateWatch already validates the leader when the clock advances.
        // Only reread their assignment for a real choice. SearcherOnTrail
        // has already done this for a search party.
        if (WatchReport == report && WatchSpeaker is { Indoors: false, PaidMarketShift: false, BringingNews: false } lead
            && _npcs.Contains(lead) && lead != _hearthNeighbour && lead != _streetMeeting?.Left && lead != _streetMeeting?.Right
            && (report.Won || trail.Searcher == LanternBearerKey(lead) && CanCarrySearchLamp(lead))
            && (!checkDuty || !BesideLantern && _lanternWalk?.Table == null && FishAction() == null)
            && (!checkDuty || !report.Won || (lead.Id < 0 ? !LocalDelivery || !DueAtWork(lead)
                : LocalDelivery ? FreeToReceiveCart(run, lead.Id) : run.World.GrainWatchLeader(_region)?.Id == lead.Id)))
            return new(report, BoardVisitKind.Watch, lead);

        // A captain can go back on duty while the actual sacks remain.
        return report.Won && trail.Settled && trail.Depot.HasValue && _stall.HasValue && UnloadedSacks(trail) > 0
            ? new(report, BoardVisitKind.Stall, null, _stallStep) : null;

        bool Available(Npc npc) => _npcs.Contains(npc) && CanWaitForVisitor(npc) && !HasBasket(npc)
            && npc != _unloader && npc != _parted?.Person && npc != _streetSpeaker && npc.Path != _handRoute
            && (npc.Id < 0 || FreeToReceiveCart(run, npc.Id));
    }

    private bool CanVisitFromBoard(BoardVisit visit)
    {
        if (!FreeAtNotice || _plan is not { } plan) return false;
        if (visit.Workshop is { } door) return _townDoors.Contains(door) && DoorRoute(door) != null;
        var from = TileOf(_hero);
        // JoinResidentRoute catches up at the next paving stone, not the
        // position occupied when the paper was first opened.
        var to = visit.Kind is BoardVisitKind.SearchWalk or BoardVisitKind.RiceWalk && visit.Person is { Path.Count: > 0 } walker
            ? walker.Path[0] : TileOf(visit.Person?.Position ?? visit.StallStep);
        return plan.InBounds(to.X, to.Y) && !_blocked[Index(to)]
            && (from == to || PathTo(from, to, streetsOnly: false).Count > 0);
    }

    private DoorChoice? BoardHomecoming()
    {
        if (_run is not { } run || CurrentBoardVisit() is not { } visit || !CanVisitFromBoard(visit)) return null;
        var plan = _plan;
        var route = visit.Person?.Path;
        int hero = run.HeroId;
        bool en = Loc.IsEnglish;
        string name = visit.Person is not { } person ? "" : person.Id < 0 ? FolkName(person) : run.PersonName(person.Id);
        string label = visit.Kind == BoardVisitKind.Stall
            ? en ? "Walk to the stall with the relief rice" : "구휼미를 내린 좌판으로 간다"
            : !visit.Report.Won
                ? en ? $"Meet {name}  search party" : $"수색꾼 {name} 만나기"
                : en ? $"Meet {name}  relief rice" : $"구휼미를 맡은 {name} 만나기";
        return new DoorChoice(label, null, () =>
        {
            _boardEdition = null;
            // The card closes before this callback. Never substitute a new
            // speaker, enlist a replacement, or answer their invitation here.
            if (_run != run || run.HeroId != hero || _plan != plan || !CanOpenTownGuide || !AcceptsWorldInput
                || visit.Person?.Path != route || CurrentBoardVisit() != visit
                || !CanVisitFromBoard(visit) || !StartBoardVisit(visit))
                DispatchChanged();
        });
    }

    private bool StartBoardVisit(BoardVisit visit)
    {
        if (visit.Kind == BoardVisitKind.Stall)
        {
            WalkOnSquare(SquareStop.Stall);
            return _streetSquare == SquareStop.Stall;
        }
        if (visit.Person is not { } npc) return false;
        if (visit.Kind == BoardVisitKind.Watch)
        {
            if (!CanMeetCaller || WatchInvitation() is not { } call || call.Speaker != npc
                || call.Watch != visit.Report || !LeadStillHere(call)) return false;
            ApproachCaller(call);
            return true;
        }
        if (visit.Workshop is { } door)
            return PostedLampAt(npc, door) && TryGuidedDoor(door, useFoodStall: false);
        if (visit.Kind == BoardVisitKind.SearchPost) return VisitWaitingWorker(npc);
        if (visit.Kind != BoardVisitKind.RiceHand && TryFollowResident(npc)) return true;
        if (visit.Kind == BoardVisitKind.SearchWalk || npc.Path.Count > 0) return false;
        ClearWalk();
        ApproachResident(npc);
        return _walkPath.Count != 0;
    }
}
