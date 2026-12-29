using Godot;
using Hanul.Sim.Campaign;
using Hanul.Sim.Campaign.People;

namespace Hanul.Client.Campaign;

public partial class TownView
{
    private Placed? _newsDoor;
    private int? _newsSpeaker, _musterForNews;

    private string? _contactCaption;
    private int? _pausedContact;
    private HostTrip? _dinnerContact;

    private void ResumeContact(int person)
    {
        _pausedContact = null;
        var visit = _dinnerContact?.Walker.Id == person ? _dinnerContact : null;
        _dinnerContact = null;
        if (visit == null && TryMeeting(person)) return;
        if (!PlanContactWalk(person, preview: false, atStop: visit)) ReportGuideWalkFailure();
    }

    private bool WalkingToContact => _contactCaption != null;

    private bool FollowingStreetNews => WalkingToContact || _approachingLead?.Trail != null || _outboundRoad?.News != null
        || (_newsDoor != null && _pendingDoor == _newsDoor);

    internal bool WalkToContact(int person) => PlanContactWalk(person, preview: false);

    // Both sides of the gate use the same recorded address. A meal at the
    // inn only opens a public visit once the guest has taken the dishes out.
    internal static SavedHostStop? PublicHostAt(CampaignRun run, int region)
    {
        if (run.RecentHost(region) is not { Person: >= 0, Venue: not null, SecondBowl: null } stop) return null;
        int id = stop.Person;
        var world = run.World;
        if (run.OnSearchShift(region, id) || world.MissionOf(id) != null
            || world.CharacterById(id) is not { } person || !run.IsNewsContact(person, region)
            || world.IsWorkingMarketShift(person) || run.RecentRiceHandoff(region)?.Receiver == id) return null;
        if (!world.SharedTableToday(run.HeroId, id, region)) return stop;
        if (stop.Venue is not ("market" or "temple" or "office" or "school")
            || run.Hero is not { } hero || world.IsBusy(hero)
            || ResidentForStop(world, id) == null || run.ReturnedSearcher(region) == id || run.FinishedSearchHand(region, id)
            || run.DayPay(id) is { Left: true } || run.WorkMeeting(region)?.Contact == id
            || world.KitchenVisitFor(run.HeroId)?.Visitor == id
            || world.SpouseVisitFor(run.HeroId) is { Finished: false } v && (id == v.Host || id == v.Visitor || id == v.Cover)
            || world.TestimonyFor(run.HeroId) is { Stage: not TestimonyStage.Closed } t && (id == t.Witness || id == t.Listener))
            return null;
        return stop;
    }

    // After ResumeHostTrip and the work/meal restores, only an ordinary
    // approach to the square may yield to the person actually at the stop.
    private void VisitRestoredHost(SavedHostStop stop)
    {
        if (_firstWalkCaption == null || _returningToLoad != null || _gateHost != null
            || _pendingNpc != null || _pendingDoor != null || _pausedContact != null
            || _hostTrip is not { } trip || _run?.LastHostStop != stop) return;
        PlanContactWalk(stop.Person, preview: false, atStop: trip);
    }

    private bool StillAtDoor(HostTrip trip)
    {
        if (!ReferenceEquals(trip, _hostTrip) || trip.Rice || trip.Path.Count != 0 || WatchHasPriority
            || _run is not { } run || PublicHostAt(run, _region) is not { } stop) return false;
        var npc = trip.Walker;
        var tile = new Vector2I(stop.X, stop.Y);
        return npc.Id == stop.Person && npc.Path == trip.Path && trip.Venue == stop.Venue
            && TileOf(npc.Position) == tile
            && _townDoors.Any(place => place.Venue == stop.Venue && Doorsteps(place).Contains(tile))
            && !BusyAtStop(npc) && npc != _innBreak?.Person && npc != _rice?.Neighbour
            && !HasWarmBowl(npc) && CanGiveLocalLead(npc) && trip.Returning == SharedTableToday(npc)
            && (!trip.Returning || ServingBowls(npc));
    }

    // A spread cloth is a request to watch, just like the lantern outside.
    // A direct click on the resident still opens their conversation.
    private bool FollowHostGear(HostTrip trip, Vector2 pointer)
    {
        var guest = trip.Walker;
        if (!RiceCarrierAt(guest, pointer))
            return (RoadBundleAt(guest, pointer) || HostLanternAt(guest, pointer)) && TryFollowResident(guest);
        if (!trip.Returning || !ServingBowls(guest) || !StillAtDoor(trip)) return TryFollowResident(guest);
        if (!WithinMeetingGap(guest)) return PlanContactWalk(guest.Id, preview: false, atStop: trip);
        ClearWalk();
        FaceHero(guest.Position - _hero);
        _lastVisitor = guest;
        return true;
    }

    private bool PlanContactWalk(int person, bool preview, HostTrip? atStop = null)
    {
        if (!CanOpenTownGuide || _plan == null || _streetSpeaker?.Id == person || _joinedWatch
            || (_walkPath.Count != 0 && atStop == null) || _run is not { } run
            || run.World.CharacterById(person) is not { } target || !CanShowResident(target)
            || !run.IsNewsContact(target, _region)) return false;

        // A crowded town draws only a sample of its residents. Reserve a free
        // visitor place on connected paving without displacing a scheduled guest.
        // Merely reading the reply must not add a walker or advance the town RNG.
        var npc = _npcs.Find(n => n.Id == person);
        if (atStop != null && (npc != atStop.Walker || !StillAtDoor(atStop))) return false;
        Vector2I? meeting = null;
        Vector2 origin;
        if (npc == null)
        {
            if (!HasVisitorSpace() || IsPassGuest(person)
                || NeighbourStreet() is not { } stand) return false;
            meeting = stand;
            origin = TileCentre(stand);
        }
        else
        {
            if (!CanWaitForVisitor(npc)) return false;
            origin = npc.Position;
        }

        var lane = new List<Vector2>();
        if (!TraceWalk(MeetingPoint(origin, npc), lane)) return false;
        if (preview)
        {
            PreviewNewsWalk([_hero, .. lane]);
            return true;
        }

        if (npc == null)
        {
            AddNamedResident(target, meeting: meeting);
            npc = _npcs[^1];
            if (!CanWaitForVisitor(npc))
            {
                _npcs.RemoveAt(_npcs.Count - 1);
                return false;
            }
        }
        ClearWalk();
        ApproachResident(npc, lane);
        if (_pendingNpc != npc) return false;
        // Stopping for a moment can let the second household collect its
        // dish. Never turn a cancelled serving visit into a generic summons.
        _dinnerContact = atStop is { Returning: true } ? atStop : null;
        _walkingToPlaza = true;
        string name = run.PersonName(person);
        _contactCaption = Loc.IsEnglish ? $"E Stop    Meet {name}" : $"E 멈춤    {name} 만나러 가는 길";
        return true;
    }

    // A tick can intervene between refreshing residents and reaching the
    // last stone. Never send the player to another town or another speaker.
    private bool CheckContactWalk()
    {
        if (!WalkingToContact || _pendingNpc is not { } npc) return true;
        if (CanWaitForVisitor(npc) && _run is { } run && run.World.CharacterById(npc.Id) is { } person
            && run.IsNewsContact(person, _region) && (_dinnerContact == null || StillAtDoor(_dinnerContact))) return true;
        ClearWalk();
        SetBuilderFooter(Loc.IsEnglish ? "We can't meet here just now." : "지금은 이곳에서 만날 수 없다.");
        _flash = 2.5f;
        return false;
    }

    // A ruler without a company cannot take a civilian ride. Walk to the
    // actual barracks, leaving enlistment and any march to separate decisions.
    internal string? NewsWalk(int speaker, bool preview)
    {
        if (_streetSpeaker?.Id != speaker || !CanOpenTownGuide || _plan == null
            || _run is not { Hero: { } hero } run || run.NewsFrom(speaker) is not { } news) return null;

        if (news.Destination == _region && run.NewsTalentHere(news, _region) is { } local)
        {
            if (!PlanContactWalk(local.Id, preview)) return null;
            string name = run.PersonName(local.Id);
            return Loc.IsEnglish ? $"Walk over to {name}" : $"{name} 만나러 가기";
        }

        int next = run.NewsRoad(_region, news);
        if (next >= 0)
        {
            var trip = TownDirections.ForNews(_region, next, hero.Army, news);
            if (!CanContinue(trip) || !CanReachGate(trip)) return null;
            if (preview)
            {
                if (GateRoute() is not { } path) return null;
                PreviewNewsWalk([_hero, .. path.Select(TileCentre)]);
            }
            else if (!WalkOutToRoad(trip)) return null;
            string name = run.RegionName(next);
            if (next != news.Destination)
            {
                string goal = run.RegionName(news.Destination);
                return Loc.IsEnglish ? $"To {goal} via {name}" : $"{goal} 가는 길  {name} 방면 이정표";
            }
            return Loc.IsEnglish ? $"Walk to the {name} road" : $"{name} 방면 이정표까지 걷기";
        }

        string? venue = news.Destination == _region
            ? (RumorKind)news.Rumor.Def == RumorKind.Wealth ? "market" : null
            : hero.Army < 0 && hero.Post is CharacterPost.Ruler or CharacterPost.Governor ? "barracks" : null;
        if (venue == null) return null;
        foreach (var place in _townDoors)
        {
            if (place.Venue != venue || DoorRoute(place) is not { } lane) continue;
            if (preview) PreviewNewsWalk([_hero, .. lane.Select(TileCentre)]);
            else
            {
                if (!TryGuidedDoor(place, useFoodStall: false)) continue;
                _newsDoor = place;
                _newsSpeaker = speaker;
            }
            if (venue == "barracks")
                return Loc.IsEnglish ? $"{run.RegionName(news.Destination)}  Muster at barracks"
                    : $"{run.RegionName(news.Destination)} 원정 준비  병영까지 걷기";
            return Loc.IsEnglish ? "Walk to market" : "장터까지 걷기";
        }
        return null;
    }
}
