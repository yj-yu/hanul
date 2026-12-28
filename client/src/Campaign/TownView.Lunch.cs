using Godot;
using Hanul.Client.Ui;
using Hanul.Sim.Campaign;

namespace Hanul.Client.Campaign;

public partial class TownView
{
    // One spare place by the kitchen. Like a work stint, this local visit
    // claims no campaign food, relationship reward or persistent table seat.
    private const float InnBreakSeconds = SavedInnLunch.DurationMs / 1000f;
    private sealed record InnBreak(Npc Person, Placed Door, List<Vector2I> Route)
    {
        public SavedInnLunch? Arrival { get; set; }
        public float Elapsed { get; set; }
        public bool HeroSeated { get; set; }
        public bool WaitingForGuest { get; set; }
    }

    private InnBreak? _innBreak;
    private bool _joinLunch;

    private bool VisitingInn(Npc person, Placed? place) =>
        _innBreak is { } visit && visit.Person == person && visit.Door == place && person.Dining;

    private bool OnLunchTrip(Npc person) => person.Id < 0 && _innBreak == null
        && person != _hearthNeighbour && person.AfterWorkVenue == "tavern"
        && Hour is >= 12f and < 13f && person != _hostTrip?.Walker
        && !HasBasket(person) && !HasWarmBowl(person) && CanWaitForVisitor(person);

    // Speaking to a walker is an invitation to walk together. Don't pin
    // the worker in the road or turn a follow-only gesture into a chat.
    private bool WalkToLunchTogether(Npc person)
    {
        if (!WalkingAfterWork(person) || !OnLunchTrip(person) || HasDetour || _pausedContact != null
            || !TryFollowResident(person)) return false;
        if (_errandWalk is { Following: true } walk && walk.Leader == person)
            _errandWalk = walk with { AskAtInn = true };
        return true;
    }

    // The neighbour leads the way in. Ending the chat or ignoring
    // their lead leaves the hero where they are.
    private void InviteToLunch(Npc person)
    {
        if (_chatNpc != person || !RestingAfterWork(person) || !OnLunchTrip(person)) return;

        var here = TileOf(person.Position);
        var inn = _townDoors.Find(p => p.Venue == "tavern" && Doorsteps(p, shift: true).Contains(here));
        // The far end of a shift queue is three tiles along the facade.
        // Stepping out to the lane and back to the sill takes two more.
        if (inn == null || FolkPath(here, TileOf(VenueDoor(inn))) is not { Count: <= 5 } route) return;
        person.AfterWorkRoute = null;
        person.AfterWorkVenue = null;
        person.Path = route;
        _innBreak = new(person, inn, route);
        _joinLunch = true;
    }

    private Placed? LunchDoor => _joinLunch && _innBreak is { } visit && CanOpenTownGuide
        && !_moving && _walkPath.Count == 0 && _pausedSortie == null && _pausedContact == null
        && _detour == null && _atDoor == null && !_atBoard && !_atGate && !_atTideStaff && _atSpot == null
        && !AtFoodStall && _hero.DistanceSquaredTo(VenueDoor(visit.Door)) < 20 * Tile * Tile
        ? visit.Door : null;

    // Keep the bowl in both hands while eating. The same opaque pixels
    // as an on-duty tool can be clicked, even with animation disabled.
    private static readonly ImageTexture?[] LunchBowls = new ImageTexture?[4];

    private bool SittingAtLunch(InnBreak visit) =>
        VisitingInn(visit.Person, _inside) && visit.Elapsed >= InnGuestWalkSeconds
        && visit.Elapsed < InnBreakSeconds - InnGuestWalkSeconds;

    // The east stool of the first table. Use the indoor path and the same
    // stop and cancel gestures as a supper invitation at the other table.
    private static Vector2 LunchSeat => new(146f, RoomWall + 69f);
    private bool LunchTableInUse => _innBreak is { } visit && VisitingInn(visit.Person, _inside);
    private bool AtLunchSeat => _innBreak is { HeroSeated: true } visit && _hero == LunchSeat
        && LunchTableInUse && !LeavingLunch(visit.Person);

    private void TakeLunchSeat(InnBreak visit)
    {
        if (InnOpen || !AcceptsWorldInput) return;
        ClearWalk();
        if (_hero.DistanceSquaredTo(LunchSeat) < 4f) SettleAtLunch(visit);
        else if (WalkInsideTo(LunchSeat, null) && _walkPath.Count > 0 && _walkPath[^1] == LunchSeat)
            _walkingToBench = visit.Person;
        else
        {
            ClearWalk();
            SetBuilderFooter(Loc.T("이곳까지 걸어서 갈 길을 찾지 못했다."));
            _flash = 2.5f;
        }
    }

    private void SettleAtLunch(InnBreak visit)
    {
        if (!VisitingInn(visit.Person, _inside) || LeavingLunch(visit.Person)
            || RoomBlocked(LunchSeat) || _hero.DistanceSquaredTo(LunchSeat) >= 4f) return;
        _hero = LunchSeat;
        FaceHero(InnGuestAisle.Steps[^1] - _hero);
        visit.HeroSeated = visit.WaitingForGuest = true;
    }

    private void UpdateLunchSeat(InnBreak visit)
    {
        if (_walkingToBench == visit.Person && LeavingLunch(visit.Person)) ClearWalk();
        if (!visit.HeroSeated) return;
        if (!AtLunchSeat || _walkPath.Count > 0)
        {
            visit.HeroSeated = visit.WaitingForGuest = false;
            return;
        }
        if (!visit.WaitingForGuest || !SittingAtLunch(visit) || InnOpen || !AcceptsWorldInput) return;
        visit.WaitingForGuest = false;
        AnswerRoomHand(visit.Person);
    }

    private bool SeatLunchGuest(TownSpatialView? view, Node2D? flat, RoomHand hand, Vector2 projected,
        bool left, bool rear, Color tint)
    {
        // Reduced motion also suppresses the walk cycle. Only the actual
        // stop on the aisle, between the two walks, owns the kitchen seat.
        var npc = hand.Person;
        if (_innBreak is not { } visit || visit.Person != npc || npc.AtWork || hand.GuestTrade != null
            || !SittingAtLunch(visit)
            || hand.Feet != InnGuestAisle.Steps[^1]) return false;

        var (sheet, source) = PersonArt(npc.Culture, HallPerson(npc), npc.Look, rear, false, 0f,
            npc.CostumeTrade, paletteSeed: npc.Id >= 0 ? npc.Id : npc.Serial);
        if (sheet == null) return false;
        int first = view?.StreetSpriteCount ?? 0;
        if (view != null || !rear) SeatAtTable(view, flat, hand.Feet, sheet, source, left, projected, tint);
        HoldLunchBowl(view, flat, hand.Feet, left, rear, tint, visit.Elapsed - InnGuestWalkSeconds, npc, first);
        if (view == null && rear) SeatAtTable(null, flat, hand.Feet, sheet, source, left, projected, tint);
        return true;
    }

    private void HoldLunchBowl(TownSpatialView? view, Node2D? flat, Vector2 feet, bool left, bool rear,
        Color tint, float elapsed, Npc? guest = null, int first = -1)
    {
        float phase = elapsed % 5f;
        bool sip = (guest == null || _callingHand != guest) && !UiFx.Still && !GameOptions.LowGraphics;
        float lift = sip ? Mathf.SmoothStep(1.4f, 2.2f, phase) * (1f - Mathf.SmoothStep(2.7f, 3.5f, phase)) : 0f;
        // The large serving dish on the street is wider than this
        // diner's shoulders. Keep the steam beside the face at full lift.
        bool curl = sip && phase % 1f < .5f;
        bool knotted = guest != null && KnownHand(guest) != null;
        int frame = (curl ? 1 : 0) + (knotted ? 2 : 0);
        var bowl = LunchBowls[frame] ??= PaintLunchBowl(curl, knotted);
        // The seated torso is six source pixels lower. Give the bowl the
        // same depth as the seated grip so the coat can hide it on a turn.
        float side = (left ? -1f : 1f) * (2.6f - lift * 1.8f);
        float height = 5.3f + lift * 2.4f;
        if (view != null)
        {
            Vector2 grip = new(side * WindowRiceScale, bowl.GetHeight() * .5f - height * WindowRiceScale);
            var (_, bounds, _) = view.StageTableDish(bowl, feet, 1f, HandLoadTint(tint),
                feet, grip, 1f, rear);
            if (guest != null) _handToolSlots[guest] = (view.StreetSpriteCount - 1, bounds, first);
        }
        else
        {
            var size = bowl.GetSize() / WindowRiceScale;
            var corner = (feet + new Vector2(side, -height) - size * .5f).Round();
            flat!.DrawTextureRect(bowl, new Rect2(corner, size), false);
        }
    }

    private static ImageTexture PaintLunchBowl(bool curl, bool knotted)
    {
        string[] rows =
        [
            curl ? ".......s." : "......s..",
            curl ? "......s.." : ".......s.",
            "..kkkkk..",
            ".kwygywk.",
            "kfwwwwwfk",
            "kakccbkak",
            ".kkbcbkk.",
            "...kkk...",
        ];
        if (knotted) TieHandKnot(rows, 2, 4, bowl: true);
        return PaintHandLoad(rows, "kwcbygfas" + HandKnotInk, [new("#291d33"), new("#fff9df"),
            new("#64ccef"), new("#335595"), new("#ffaa40"), new("#87b951"), new("#ffc292"),
            new("#bc6240"), new(1f, .94f, .8f, .58f), KnotCloth, KnotSilk, KnotFold]);
    }

    // Only a completed walk through the door can survive a scene change.
    // Saving the approach would reserve a place for someone who never arrived.
    private void CheckIn(InnBreak visit)
    {
        var guest = visit.Person;
        if (_run is not { } run || !guest.Householder || guest.Work is not { } work
            || visit.Door.Door is not { } door) return;
        run.ShiftWalk = null;
        _shiftWalk = null;
        visit.Arrival = run.InnLunch = new SavedInnLunch(run.HeroId, _region, _signature,
            run.World.Tick, 0, guest.Serial, guest.Look,
            guest.Home is { } home ? new BowlHome(home.X, home.Y) : null,
            new BowlHome(work.X, work.Y), new BowlHome(door.X, door.Y));
    }

    // Reuse the same walker before anyone can hire them or send them on
    // another errand. Never move the returning hero or reopen the old chat.
    private void RestoreInnLunch(CampaignRun run)
    {
        if (run.InnLunch is not { } meal || meal.Region != _region) return;
        if (!meal.Fits(run.World, run.HeroId) || meal.Layout != _signature
            || _townDoors.Find(p => p.Venue == "tavern" && p.Door == (meal.Inn.X, meal.Inn.Y)) is not { } inn
            || FindLunchGuest(meal) is not { } guest || !CanWaitForVisitor(guest))
        {
            run.InnLunch = null;
            return;
        }

        guest.Position = VenueDoor(inn);
        guest.Jitter = Vector2.Zero;
        guest.Wait = 0f;
        guest.Path.Clear();
        guest.Talked = 1;
        guest.Dining = true;
        _innBreak = new(guest, inn, guest.Path)
        {
            Arrival = meal,
            Elapsed = meal.ElapsedAt(run.World.Tick) / 1000f,
        };
    }

    private bool LeavingLunch(Npc guest) =>
        _innBreak is { } visit && VisitingInn(guest, _inside)
        && visit.Elapsed >= InnBreakSeconds - InnGuestWalkSeconds;

    // The stand empties when its owner reaches the door. Use the same
    // follow, cancellation and arrival rules as the walk out of work.
    private bool CollectToolAndReturn(Npc guest)
    {
        if (guest.Work is not { } work || guest.Trade is not { } trade || !CanWaitForVisitor(guest)
            || !_npcs.Contains(guest) || !HasWorkDoor(guest, work)
            || _townDoors.Find(p => p.Venue == trade && p.Door == (work.X, work.Y)) is not { } workplace)
            return false;

        foreach (var stop in WaitingPlaces(guest, workplace, shift: true))
            if (TryAfterWorkStop(guest, stop, trade))
            {
                RememberShiftWalk(guest);
                return true;
            }
        return false;
    }

    // Arrival must be on the actual sill, not just the same tile or the
    // end of a different route. Both cameras read one clock and one NPC.
    private void StepInnBreak(float delta)
    {
        if (_innBreak is not { } visit) return;
        var guest = visit.Person;
        bool finished = false;
        if (guest.Path == visit.Route && _npcs.Contains(guest) && _townDoors.Contains(visit.Door)
            && _run is { } run && (visit.Arrival == null || visit.Arrival.Hero == run.HeroId
                && visit.Arrival.Layout == _signature && visit.Arrival.Tick / CampaignWorld.TicksPerDay == run.World.Day)
            && OnOrdinaryRoute(guest) && !DueAtWork(guest) && Hour is >= 12f and < 13f)
        {
            if (guest.Dining)
            {
                // When the map clock is paused, browsing the lane or
                // looking up the inn should not use up the seated meal.
                bool walking = visit.Elapsed < InnGuestWalkSeconds
                    || visit.Elapsed >= InnBreakSeconds - InnGuestWalkSeconds;
                float local = walking || _inside == visit.Door ? delta : 0;
                visit.Elapsed = visit.Arrival == null ? visit.Elapsed + local : run.AdvanceInnLunch(local);
                if (visit.Elapsed < InnBreakSeconds) return;
                finished = true;
                guest.FaceAlong(DoorOutward(visit.Door));
                guest.Wait = .4f;
            }
            else if (guest.Path.Count > 0 && !guest.Indoors) return;
            else if (!guest.Indoors && guest.Position.IsEqualApprox(VenueDoor(visit.Door)))
            {
                guest.Moving = false;
                guest.Dining = true;
                CheckIn(visit);
                if (_inside == visit.Door) WelcomeRoomHand(guest);
                return;
            }
        }
        if (visit.Arrival != null && _run != null) _run.InnLunch = null;
        if (_walkingToBench == guest) ClearWalk();
        guest.Dining = false;
        _innBreak = null;
        _joinLunch = false;
        if (!finished || !CollectToolAndReturn(guest)) OnAfterWorkBlocked(guest);
    }
}
