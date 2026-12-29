using Godot;

namespace Hanul.Client.Campaign;

public partial class TownView
{
    private sealed record ErrandWalk(Npc Leader, List<Vector2I> Route, bool Following = false,
        float SharedLength = float.PositiveInfinity, bool Commuting = false,
        Vector2? StoppedAt = null, bool FinalStep = false, bool Rejoining = false, bool AskAtInn = false,
        InnTurn? Inn = null);
    private ErrandWalk? _errandWalk;
    private bool CrossingWithBasket => _atGate && _errandWalk is { Following: false };

    private readonly List<(Npc Person, Vector2 Feet, Rect2 Bounds)> _basketHits = new(4);

    private void StageBasket(TownSpatialView view, Npc npc, Vector2 feet, bool left, bool rear)
    {
        var bounds = view.PlaceErrandBasket(feet, left, rear, npc.Walked, npc.Moving);
        _basketHits.Add((npc, feet, bounds));
    }

    private Npc? BasketAt(Vector2 pointer)
    {
        if (_basketHits.Count == 0 || CameraView is not { } view) return null;
        if (!Inside && StreetCaptionAt(pointer)) return null;
        Npc? result = null;
        float nearest = float.PositiveInfinity;
        foreach (var (person, feet, bounds) in _basketHits)
        {
            if (!bounds.HasPoint(pointer) || person.Indoors || !HasBasket(person) || !_npcs.Contains(person)) continue;
            float depth = view.BasketDepth(feet);
            if (depth >= nearest || (Inside ? !view.RoomLaneVisible(pointer, depth) || view.HitsFoodStall(pointer, depth)
                : view.BasketObscured(pointer, depth))) continue;
            result = person;
            nearest = depth;
        }
        return result;
    }

    // A click on the basket or a secondary click on its owner joins the walk.
    // A normal click on the person still means "talk".
    private bool TryJoinErrand(Vector2 pointer, bool secondary)
    {
        if (_chatNpc != null) return false;
        var carrier = BasketAt(pointer);
        if (carrier == null && !secondary) return false;
        if (Inside)
        {
            DoorTurn turn;
            if (carrier != null && CameraView is { } room && TryMarketPoint(carrier.Position, out var feet))
                turn = new DoorTurn(room.LaneStepAt(feet.X - RoomExitPoint.X), Resident: carrier);
            else if (!RoomExitAtPointer(pointer, ToWorld(pointer), out turn)
                || turn.Resident is not { } passer || !HasBasket(passer)) return false;
            ClearWalk();
            if (WalkDownSteps()) _exitCrossing = turn with { Accompany = true };
        }
        else
        {
            if ((carrier ?? NpcAtView(pointer)) is not { } person || !HasBasket(person)) return false;
            ClearWalk();
            BeginErrandWalk(person);
        }
        return true;
    }

    private void BeginErrandWalk(Npc person)
    {
        if (person.Indoors || !_npcs.Contains(person) || !HasBasket(person)) return;
        WalkTo(person.Position);
        if (_walkPath.Count == 0) return;
        // Keep the same bends round houses as the walker. Repath only when
        // the customer takes a new route, e.g. leaving the stall for work.
        foreach (var step in person.Path) _walkPath.Add(TileCentre(step));
        _errandWalk = new ErrandWalk(person, person.Path);
        LightStreetWalk();
    }

    // The bowl can still be picked while it is being set down. Keep the
    // same resident selected through the pause, even with no steps left.
    private bool SettingDownBowl(Npc npc) => npc.Path.Count == 0 && ReturningBowl(npc)
        && HasWarmBowl(npc) && TileOf(npc.Position) == _tavernDoor;

    // The load belongs to the same guest on both sides of supper. Otherwise
    // prefer a known worker to a visitor's ordinary walk across the square.
    private Npc? StallCompanion
    {
        get
        {
            if (!AtFoodStall || _atMeasure || _marketReturn != null || _requestedShift != null) return null;
            if (_hostTrip is { Walker: var carrier } && CarriesTablewareOrRice(carrier) && CanAccompany(carrier))
                return carrier;
            if (RejoinWorker is { } worker && _searchShift?.Entering == null
                && (WalkingAfterWork(worker) || RestingAfterWork(worker))) return worker;
            return !WatchHasPriority && _gateHost == null
                && _hostTrip is { Rice: false, Returning: false, Walker: var guest } trip
                && guest.Path == trip.Path && CanAccompany(guest) ? guest : null;
        }
    }

    private void JoinStallCompanion(Npc guide)
    {
        if (!AcceptsWorldInput || guide != StallCompanion) return;
        if (TryFollowResident(guide) && _errandWalk is { } walk)
            _errandWalk = walk with { Rejoining = true };
    }

    private bool CanFollowResident(Npc npc) =>
        (npc.Path.Count > 0 || SettingDownBowl(npc)
            || (AtFoodStall ? npc == StallCompanion : npc == RiceWalker && !WithinMeetingGap(npc)))
        && CanAccompany(npc);

    private bool CanAccompany(Npc npc)
    {
        if (!CanOpenTownGuide || HasBasket(npc)
            || (!CanWaitForVisitor(npc) && !WalkingToWork(npc))
            || npc == _unloader || npc == _parted?.Person || npc == _approachingLead?.Speaker
            || npc == _streetSpeaker || npc.Path == _handRoute || !_npcs.Contains(npc)) return false;
        if (npc.Id < 0) return npc == _searchShift?.Person || HasWarmBowl(npc) || CarriesTablewareOrRice(npc) || !Daylight.IsNight(Hour);
        return _run is { } run && run.World.CharacterById(npc.Id) is { IsAlive: true, Army: < 0, Follows: < 0 } person
            && CanShowResident(person) && !run.World.IsBusy(person) && !run.World.IsAsleep(person)
            && run.World.MissionOf(npc.Id) == null;
    }

    private bool TryFollowResident(Npc npc)
    {
        // A new commute can request a follow from StepFolkRoutine while
        // an overlay has paused the hero and their next ErrandPace check.
        if (_errandWalk is { Rejoining: true } prior && prior.Leader == npc && prior.Route != npc.Path)
        {
            ClearWalk();
            return true;
        }
        if (!CanFollowResident(npc)) return false;
        ClearWalk();
        if (JoinResidentRoute(npc))
        {
            // Choosing to go together ends the square farewell. Leave work,
            // pickups and later stops on their own clocks.
            if (_hostTrip is { SayingGoodbye: true, Rice: false, Returning: false, Path.Count: > 0 } trip
                && trip.Walker == npc && trip.Path == npc.Path && npc != _chatNpc && npc != _streetSpeaker)
            {
                trip.SayingGoodbye = false;
                npc.Wait = 0f;
            }
            if (WalkingAfterWork(npc) && npc != RememberedWalker && npc != _searchShift?.Person) RememberShiftWalk(npc);
        }
        else
        {
            SetBuilderFooter(Loc.T("이곳까지 걸어서 갈 길을 찾지 못했다."));
            _flash = 2.5f;
        }
        return true;
    }

    private bool JoinResidentRoute(Npc npc)
    {
        if (npc.Path.Count == 0)
        {
            // Catch up at the actual stop. A pending interaction here would
            // open a conversation or enter the workshop on arrival.
            if (!IsLocalStop(TileOf(npc.Position)) || HeroBlocked(npc.Position)
                || !TraceResidentStop(npc)) return false;
            _errandWalk = new ErrandWalk(npc, npc.Path, Following: true, StoppedAt: npc.Position);
            LightResidentWalk();
            return true;
        }

        // Join at the first shared stone. If the walker is coming our way,
        // let them pass instead of walking back over the same paving twice.
        var here = TileOf(_hero);
        var route = npc.Path;
        int join = route.IndexOf(here);
        if (join < 0)
        {
            var entry = PathTo(here, route[0], streetsOnly: false);
            if (entry.Count == 0) return false;
            foreach (var tile in entry)
            {
                join = route.IndexOf(tile);
                if (join >= 0) break;
                _walkPath.Add(TileCentre(tile));
            }
        }

        // Crossing alongside the lantern bearer, take the diagonal over
        // the open paving. An axis-first step can face back out of the
        // arch. Never shorten the resident's route or a shared segment.
        if (_arrivalPending && _searchShift?.Person == npc && _walkPath.Count >= 2
            && CanJoinDiagonally(here, TileOf(_walkPath[1])))
            _walkPath.RemoveAt(0);

        bool CanJoinDiagonally(Vector2I from, Vector2I to)
        {
            Vector2I reach = to - from;
            return Math.Abs(reach.X) == 1 && Math.Abs(reach.Y) == 1
                && reach.X * EntryDirection.X + reach.Y * EntryDirection.Y == 1
                && IsLocalStep(new Vector2I(to.X, from.Y)) && IsLocalStep(new Vector2I(from.X, to.Y))
                && OpenHostLane(_hero, TileCentre(to), stayInside: true);
        }

        // The walker can hug a wall more closely than the hero's collision
        // footprint. Use the centres for the hero, including at each turn.
        for (int i = join; i < route.Count; i++)
        {
            var at = TileCentre(route[i]);
            if (HeroBlocked(at))
            {
                ClearWalk();
                return false;
            }
            _walkPath.Add(at);
        }
        // Until the resident reaches the junction, approach it from our
        // own street. A traveller already on that stone can wait in place.
        float shared = join == 0 ? float.PositiveInfinity : (route.Count - 1 - join) * Tile;
        _errandWalk = new ErrandWalk(npc, route, Following: true, SharedLength: shared, Commuting: WalkingToWork(npc));
        LightResidentWalk();
        return true;
    }

    private void ContinueAfterBowl(Npc npc)
    {
        // Check the live walk. A key, a click elsewhere or a conversation
        // during the drop must not put the player back on the route.
        if (_errandWalk is not { Following: true } walk || walk.Leader != npc) return;
        if (WalkingToWork(npc) && TryFollowResident(npc)) return;
        if (!npc.AtWork || npc.Work is not { } door) return;
        ClearWalk();
        ApproachWorkDoor(npc, door);
    }

    private float ErrandPace(ErrandWalk walk)
    {
        var person = walk.Leader;
        bool sameRoute = person.Path == walk.Route;
        // A new shift can still be followed, but it is no longer a visit.
        if (walk.Inn is { } inn && (!sameRoute || !ReferenceEquals(_hostTrip, inn.Trip)
            || _run is not { } run || !ReferenceEquals(run.LastHostStop, inn.Stop) || inn.Stop.Day != run.World.Day
            || inn.Trip.NextStop != null))
            _errandWalk = walk = walk with { Inn = null };
        // A stall invitation ends with this errand. Do not carry it over
        // to an unrelated wander or a new shift on the same resident.
        if (walk.Rejoining && (!sameRoute || !CanWaitForVisitor(person)
            || person != _hostTrip?.Walker && person != RejoinWorker))
        {
            ClearWalk();
            return 0f;
        }
        if (sameRoute && walk.Route.Count == 0 && person.AtWork && person.Work is { } door
            && DueAtWork(person) && _npcs.Contains(person) && CanOpenTownGuide)
        {
            ClearWalk();
            ApproachWorkDoor(person, door);
            return 0f;
        }

        // MoveHero runs before MoveNpcs. At the change of hour give the
        // same walker this frame to choose the bend towards their workplace.
        if (walk.Following && sameRoute && !person.WorkRouteChecked && CanCommute(person)
            && CanOpenTownGuide && _npcs.Contains(person))
        {
            _stuck = 0f;
            return 0f;
        }
        // An empty route alone can also mean a cancelled appointment. Verify
        // the actual last footfall, including the resident's offset. A named
        // resident can queue another route while still resting on this stone.
        if (walk.Following && !walk.Commuting && walk.Route.Count == 0 && _walkPath.Count > 0
            && CanAccompany(person) && CanWaitForVisitor(person)
            && (walk.StoppedAt is { } stop ? person.Position == stop
                : sameRoute && person.Position == _walkPath[^1] + person.Jitter))
            return FinishResidentWalk(walk);
        if (walk.Following ? !CanFollowResident(person) || walk.Route.Count == 0
                || walk.Commuting && (!sameRoute || !WalkingToWork(person))
            : !HasBasket(person) || person.Indoors || !_npcs.Contains(person))
        {
            ClearWalk();
            FaceHero(person.Position - _hero);
            return 0f;
        }
        if (!sameRoute)
        {
            ClearWalk();
            if (walk.Following) JoinResidentRoute(person);
            else BeginErrandWalk(person);
            if (_errandWalk is not { } replacement) return 0f;
            walk = replacement;
        }
        else if (walk.Following && !walk.Commuting && WalkingToWork(person))
            _errandWalk = walk = walk with { Commuting = true };
        if (_walkPath.Count == 0) return 0f;

        // Both paths end with the same cardinal steps. Measuring the gap
        // along them keeps us behind the leader even on opposite sides of a wall.
        float left = person.Path.Count == 0 ? 0f
            : person.Position.DistanceTo(TileCentre(person.Path[0]) + person.Jitter) + (person.Path.Count - 1) * Tile;
        float gap = StreetDistanceLeft() - Math.Min(left, walk.SharedLength);
        // Through a clear bend, match the actual feet. A walker on the
        // inside shoulder can be much closer than the route length suggests.
        if (walk.Following && gap > Tile / 2f && person.Position.DistanceSquaredTo(_hero) < 25 * 25
            && OpenHostLane(person.Position, _hero)) gap = person.Position.DistanceTo(_hero);
        float spacing = !walk.Following ? 10f
            : CarriesRoadBundle(person) || CarriesTablewareOrRice(person) ? MeetingGap : Tile - 1f;
        // A shopper standing in line can pause longer than CheckStuck's
        // timeout. Stop cleanly instead of creeping into that threshold.
        if (gap < (walk.Following ? 13f : spacing) || (!person.Moving && gap <= spacing + 2f))
        {
            _stuck = 0;
            FaceHero(person.Position - _hero);
            return 0f;
        }
        if (!walk.Following) return Math.Min(HeroSpeed, (person.Moving ? NpcSpeed : 0f) + (gap - spacing) * 3f);
        // Residents walk on local time. The hero's step applies the
        // calendar multiplier afterwards, so compensate as we match pace.
        float speed = person == _searchShift?.Person ? SearchWalkSpeed : person.Id < 0 ? NpcSpeed : NpcSpeed * .8f;
        float pace = (person.Moving ? speed : 0f) + (gap - spacing) * 5f;
        return Math.Min(HeroSpeed, pace / _run!.Time.LocalWalkMultiplier);
    }

    private float FinishResidentWalk(ErrandWalk walk)
    {
        var npc = walk.Leader;
        if (walk.StoppedAt == null)
            _errandWalk = walk = walk with { StoppedAt = npc.Position };

        // Keep the shared turns up to the last open stretch. In particular,
        // never substitute a straight approach across the inside of a wall.
        bool beforeTurn = _walkPath.Count == 2 && _hero.DistanceTo(_walkPath[0]) >= 2f;
        if (_walkPath.Count > 2 || beforeTurn && !OpenHostLane(_hero, npc.Position, stayInside: true))
            return HeroSpeed;

        if (!walk.FinalStep && BesideResident(npc) is { } beside)
        {
            _walkPath.Clear();
            _walkPath.Add(beside);
            _errandWalk = walk = walk with { FinalStep = true };
            LightStreetWalk();
        }
        else if (beforeTurn) return HeroSpeed;

        // Stop before WalkStep consumes the final waypoint. Ordinary
        // follows wait for E. A requested chat belongs to this route only.
        if (walk.FinalStep && _hero.DistanceTo(_walkPath[0]) >= 2f) return HeroSpeed;
        if (SettingDownBowl(npc))
        {
            _stuck = 0f;
            FaceHero(npc.Position - _hero);
            return 0f;
        }
        ClearWalk();
        FaceHero(npc.Position - _hero);
        if (RestingAfterWork(npc) && WithinMeetingGap(npc)) _restPartner = npc;
        if (_restPartner == npc || WithinMeetingGap(npc) && FreeToTalk(npc, _hero))
        {
            npc.FaceAlong(_hero - npc.Position);
            _lastVisitor = npc;
            if (walk.AskAtInn && _restPartner == npc && walk.Route == npc.Path && OnLunchTrip(npc))
                InteractOnStreet(npc);
        }
        if (walk.Inn is { } inn && _restPartner == null) FinishInnWalk(inn);
        return 0f;
    }

    private Vector2? BesideResident(Npc npc)
    {
        Vector2? best = null;
        float score = float.NegativeInfinity;
        bool placedRice = _riceRestRoute == npc.Path && CarriesTablewareOrRice(npc);
        // The next household needs the front stone even while it is empty.
        // Allow for WalkStep stopping up to two pixels short of our target.
        Vector2? front = ServingBowls(npc)
            && _bowlLine.Find(r => r.ReturnSlot < 0 && r.Walker.Path == r.Outward) is { } next
            ? TileCentre(next.Front ?? next.Stand) : null;
        bool BlocksLine(Vector2 point) => front is { } stand && point.DistanceTo(stand) < MeetingGap + 2f;
        var from = _hero - npc.Position;
        var space = new MeetingSpace(this, npc.Position, npc);
        if (WithinMeetingGap(npc) && FreeToTalk(npc, _hero))
        {
            var gap = space.FaceGap(_hero);
            // Stay put when already abreast. A passer-by or a doorway can
            // still make a short step preferable to stopping in their way.
            if (Mathf.Abs(gap.X) >= 14f && Mathf.Abs(gap.Y) <= 8f && space.Obstruction(_hero, gap) == 0f
                && !BlocksLine(_hero) && (!placedRice || _hero.DistanceTo(_riceRestFeet) >= Tile)) return _hero;
            best = _hero;
            score = Score(_hero, gap);
        }
        float clearance = Math.Min(10f, from.Length());
        // Leave room for WalkStep's two-pixel tolerance. Try the inside
        // shoulder too when the street is narrow or another walker is near.
        for (int i = 0; i < 32; i++)
        {
            var offset = Vector2.FromAngle(i % 16 * Mathf.Tau / 16f) * (i < 16 ? MeetingGap : 14f);
            var point = npc.Position + offset;
            if (!OpenHostLane(npc.Position, point, stayInside: true)
                || !OpenHostLane(_hero, point, stayInside: true) || !FreeToTalk(npc, point)
                || !FreeToTalk(npc, point.MoveToward(_hero, 2f))) continue;
            var closest = Geometry2D.GetClosestPointToSegment(npc.Position, _hero, point);
            if (closest.DistanceTo(npc.Position) < clearance - .01f) continue;
            float value = Score(point, space.FaceGap(point));
            if (value <= score) continue;
            best = point;
            score = value;
        }
        return best;

        float Score(Vector2 point, Vector2 gap)
        {
            float across = Mathf.Abs(gap.X);
            float value = Math.Min(20f, across) - .6f * Mathf.Abs(gap.Y) - .3f * _hero.DistanceTo(point)
                - 1.5f * Math.Max(0f, 14f - across) - space.Obstruction(point, gap);
            if (BlocksLine(point)) value -= 100f;
            if (placedRice) value -= 2f * Math.Max(0f, Tile - point.DistanceTo(_riceRestFeet));
            return value;
        }
    }

    // Keep E clear of doorways and of other people in ordinary talk range.
    private bool FreeToTalk(Npc npc, Vector2 point) =>
        !IsTownExit(TileOf(point)) && FindNearbyDoor(point) == null
        && _board?.DistanceTo(point) is not < 14 && _tideStaff?.Approach.DistanceTo(point) is not < 13
        && _deliveryAt?.DistanceTo(point) is not < 16 && _stall?.DistanceTo(point) is not < 16
        && (_reliefNotice == null || _reliefSite?.DistanceTo(point) is not < 32)
        && (_cityWorkNotice == null || _cityWorkSite?.DistanceTo(point) is not < 38)
        && !_spots.Any(s => SpotPoint(s).DistanceTo(point) < SpotReach && SpotFresh(s))
        && !_npcs.Exists(n => !n.Indoors && n.Position.DistanceTo(point) < (n == npc ? 12f : 14f));
}
