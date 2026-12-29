using Godot;
using Hanul.Client.Ui;
using Hanul.Sim.Campaign;

namespace Hanul.Client.Campaign;

public partial class TownView
{
    private static Vector2 GuestBench => new(134f, RoomWall + 119f);
    private static Vector2 StoolFoot(Vector2 feet) => feet + Vector2.Down * 2.6f;

    // The destination sign may be behind a roof or off camera once
    // the player catches up. Use the door this person actually chose.
    private Placed? GuestDoor => _nearNpc is { } guest ? WorkDoorWith(guest) ?? TavernWith(guest) : null;

    // A bystander can occupy the last free space beside the host. On
    // the sill E still belongs to the inn. Enter follows the same guest
    // to the bench. Never reserve a seat or pay just by passing the door.
    private HostTrip? SillCompanion(Placed door) =>
        _atDoor == door && door.Venue == "tavern" && !_moving && _walkPath.Count == 0
        && _pendingDoor == null && _nearNpc == null
        && _hostTrip is { Walker: { PaidMarketShift: false } guest, Path.Count: 0, NextStop: null } trip
        && guest.Path == trip.Path && TavernWith(guest) == door && WorkDoorWith(guest) == null ? trip : null;

    private bool ShowSharedDoor(string doorText)
    {
        if (_atDoor is not { } door || SillCompanion(door) is not { Walker: var guest }) return false;
        PlaceTownAction(doorText + "\n" + TakeSeatAction(guest), ToView(_hero) + Vector2.Down * 9f,
            keyed: true, below: true, stripKey: true, post: true, invitation: (guest, door));
        return true;
    }

    private Placed? TavernWith(Npc guest) => CanOpenTownGuide
        && _hostTrip is { Venue: "tavern", Path.Count: 0 } trip && trip.Walker == guest
        && _pausedContact == null && _pausedSortie == null && CanWaitForVisitor(guest)
        && guest.Position.DistanceSquaredTo(_hero) <= ChatReach * ChatReach && OpenHostLane(guest.Position, _hero)
        && _run?.LastHostStop is { Venue: "tavern" } visit && visit.Day == _run.World.Day
        && visit.Person == guest.Id && AtTableToday(guest)
        ? _townDoors.Find(p => p.Venue == "tavern" && Doorsteps(p).Contains(TileOf(guest.Position)))
        : null;

    // Reuse the exact pair named by the visible prompt for the crest and
    // threshold. Drawing the invitation must not search the doorsteps again.
    private (Npc Guest, Placed Door)? _guestInvitation;
    private Placed? InvitedEntrance => _guestInvitation is { } offer && (offer.Guest == _nearNpc || offer.Door == _atDoor)
        && _townActionCaption is { Visible: true } && CanOpenTownGuide ? offer.Door : null;

    private bool TryEnterTogether(Placed? selected = null)
    {
        if (selected is { Venue: "tavern" } && ChooseInnOnWay(selected)) return true;
        // The resident may have left to work since we showed the invitation.
        // A click on a different building still means an ordinary visit.
        if (InvitedEntrance is not { } door || selected != null && selected != door
            || _pendingDoor != null || _pausedDoor.HasValue || _walkingToPlaza || AtFoodStall
            || _guestInvitation is not { Guest: var guest } || !_npcs.Contains(guest) || !_townDoors.Contains(door)) return false;
        if (_atDoor == door)
        {
            // Only Enter or the second caption row asks to sit. Clicking
            // the building itself is still an ordinary visit.
            if (selected != null || SillCompanion(door) is not { } trip || trip.Walker != guest) return false;
            if (!TryGuidedDoor(door, useFoodStall: false)) { ReportGuideWalkFailure(); return true; }
            _tableEntry = trip;
            _seatOnArrival = true;
            return true;
        }
        if (GuestDoor != door) return false;
        FollowThroughDoor(door);
        return true;
    }

    // Choosing the same inn during a follow keeps both walkers on their
    // current route. A seat or a keeper is a separate, optional request.
    private enum InnAim { Door, Seat, Keeper }
    private sealed record InnTurn(HostTrip Trip, SavedHostStop Stop, Placed Door, InnAim Aim = InnAim.Door);
    private bool FollowingToInn => _errandWalk?.Inn != null;

    private bool ChooseInnOnWay(Placed door)
    {
        if (_errandWalk is not { Following: true, Commuting: false, AskAtInn: false } walk
            || _hostTrip is not { Venue: "tavern", Rice: false, Returning: false, NextStop: null } trip
            || trip.Walker != walk.Leader || trip.Path != walk.Route || walk.Route != walk.Leader.Path
            || !CanAccompany(walk.Leader) || !CanWaitForVisitor(walk.Leader) || !_townDoors.Contains(door)
            || _run?.RecentHost(_region) is not { Venue: "tavern", Person: >= 0 } stop
            || stop.Person != walk.Leader.Id || stop.Layout != _signature) return false;
        var target = new Vector2I(stop.X, stop.Y);
        if ((walk.Route.Count > 0 ? walk.Route[^1] : TileOf(walk.Leader.Position)) != target
            || !Doorsteps(door).Contains(target)) return false;

        if (walk.Inn is not { } inn) _errandWalk = walk with { Inn = new(trip, stop, door) };
        else if (inn.Door != door) return false;
        else if (inn.Aim == InnAim.Door) ConfirmInnWalk(keeper: false);
        return true;
    }

    private bool ConfirmInnWalk(bool keeper)
    {
        if (_errandWalk is not { Inn: { } inn } walk) return false;
        if (inn.Aim != InnAim.Door) ClearWalk();
        else _errandWalk = walk with { Inn = inn with { Aim = keeper ? InnAim.Keeper : InnAim.Seat } };
        return true;
    }

    private void FinishInnWalk(InnTurn inn)
    {
        // Only now, within speaking distance, can the guest invite us in.
        // A passer-by may own _nearNpc. Check the actual host and their door.
        var guest = inn.Trip.Walker;
        if (!ReferenceEquals(_run?.RecentHost(_region), inn.Stop) || inn.Stop.Layout != _signature
            || TileOf(guest.Position) != new Vector2I(inn.Stop.X, inn.Stop.Y)
            || WorkDoorWith(guest) != null || TavernWith(guest) != inn.Door) return;
        if (!TryGuidedDoor(inn.Door, useFoodStall: false)) { ReportGuideWalkFailure(); return; }
        _tableEntry = inn.Trip;
        _seatOnArrival = inn.Aim == InnAim.Seat;
        _meetOnArrival = inn.Aim == InnAim.Keeper;
    }

    // Only "enter together" carries the resident's invitation across the
    // last stretch of street. A visit resumed from a pause is just a door.
    private HostTrip? _tableEntry;
    private bool _seatOnArrival;
    private Npc? GuestAtSill => _tableEntry is { Walker: var guest, Path.Count: 0, NextStop: null } trip
        && ReferenceEquals(trip, _hostTrip) && guest.Path == trip.Path && !guest.PaidMarketShift
        && _pendingDoor?.Venue == "tavern" && !_meetOnArrival && _walkingToPlaza
        && _run?.LastHostStop is { Venue: "tavern" } visit && visit.Day == _run.World.Day
        && visit.Person == guest.Id && AtTableToday(guest) ? guest : null;

    private string TakeSeatAction(Npc guest)
    {
        string name = guest.Id < 0 ? FolkName(guest) : _run!.PersonName(guest.Id);
        return Loc.IsEnglish ? $"Sit with {name}" : $"{name} 곁에 앉기";
    }

    private void ShowTableEntry(Npc guest)
    {
        bool stop = _seatOnArrival || _errandWalk?.Inn is { Aim: not InnAim.Door };
        string action = stop
            ? (Loc.IsEnglish ? "Stop" : "멈춤")
            : TakeSeatAction(guest) + "\n" + KeeperWalkAction("tavern");
        PlaceTownAction(action, ToView(_hero) + Vector2.Down * 10f,
            keyed: true, below: true, post: !stop);
    }

    private Npc? _walkingToBench;
    private Npc? _benchGuest;
    private TableMeal? _shownMeal;
    private string? _dinnerReply;
    private float _dinnerReplyUntil;
    private float _supperUntil;
    private bool _turnedDown;
    private bool ByBench => _hero.DistanceSquaredTo(GuestBench) < 6f * 6f;
    private bool AtGuestBench => TableGuest != null && _benchGuest == TableGuest && ByBench;
    private bool TogetherAtBench => AtGuestBench && TableSeated;
    private bool SharedTableToday(Npc npc) => _run is { } run && run.World.SharedTableToday(run.HeroId, npc.Id, _region);

    private TableSetting SupperSetting()
    {
        if (TableGuest is { } guest && SharedTableToday(guest))
            return _supperUntil > _time ? TableSetting.Sharing : TableSetting.Finished;
        return _turnedDown && _dinnerReplyUntil > _time ? TableSetting.Refused : TableSetting.Invitation;
    }

    private void ResetBench()
    {
        if (_walkingToBench == TableGuest) _walkingToBench = null;
        _benchGuest = null;
        _shownMeal = null;
        _dinnerReply = null;
        _turnedDown = false;
        _supperUntil = _dinnerReplyUntil = 0;
    }

    // The empty stool and the occupied stool are different actions. Walking
    // to a stool, even by clicking the rice, can never spend the player's silver.
    private void WalkToBench(Npc guest)
    {
        ClearWalk();
        if (ByBench) SitAcross(guest);
        else if (WalkInsideTo(GuestBench, null)) _walkingToBench = guest;
    }

    private void SitAcross(Npc guest)
    {
        if (_innBreak is { } visit && visit.Person == guest) { SettleAtLunch(visit); return; }
        if (LeavingTable || TableGuest != guest || !ByBench) return;
        _hero = GuestBench;
        FaceHero(TableSeat - _hero);
        _benchGuest = guest;
    }

    private bool OfferBench => TableGuest != null && !LeavingTable && _inside?.Venue == "tavern"
        && !InnOpen && AcceptsWorldInput && !NearKeeper && !_pendingKeeper.HasValue
        && (!LunchTableInUse || _hero.DistanceSquaredTo(InnGuestAisle.Tool) >= 24f * 24f)
        && _pausedSortie == null
        && (_steppingIn || (!RoomExitInReach && !_moving && _walkPath.Count == 0
            && (_fixture < 0 || _furniture[_fixture].Feet == new Vector2(150f, RoomWall + 116f))
            && _hero.DistanceSquaredTo(TableSeat) < 54f * 54f));

    private bool ShowBench()
    {
        _shownMeal = null;
        if (ShowDinerWalk()) return true;
        if (AtLunchSeat && AcceptsWorldInput && !InnOpen)
        {
            PlaceTownAction(Loc.IsEnglish ? "Stand up" : "일어서기",
                ToView(_hero) + Vector2.Down * 10f, keyed: true, below: true);
            return true;
        }
        if (_walkingToBench != null && AcceptsWorldInput && !InnOpen)
        {
            ShowTownAction(Loc.IsEnglish ? "E Stop" : "E 멈춤", ToView(_hero) + Vector2.Down * 10f, below: true);
            return true;
        }
        if (!OfferBench || TableGuest is not { } guest || _run is not { } run) return false;
        bool english = Loc.IsEnglish;
        if (!AtGuestBench)
        {
            ShowTableEntry(guest);
            return true;
        }
        if (!TableSeated)
        {
            PlaceTownAction(english ? "Stand up" : "일어서기", ToView(_hero) + Vector2.Down * 10f,
                keyed: true, below: true);
            return true;
        }
        string name = guest.Id < 0 ? FolkName(guest) : run.PersonName(guest.Id);
        string action = english ? $"Talk to {name}" : $"{name} 대화";
        string? second = null;
        if (!SharedTableToday(guest))
        {
            _shownMeal = new TableMeal(run.HeroId, guest.Id, _region, run.World.Day, CarriesRice(guest));
            int cost = CampaignWorld.DinnerPrice;
            second = english ? $"Share dinner  {cost} silver" : $"함께 먹기  은 {cost}";
        }
        var anchor = ToView(new Vector2(150f, RoomWall + 119f)) + Vector2.Down * 12f;
        PlaceTownAction(second == null ? action : action + "\n" + second, anchor,
            keyed: true, below: true, post: second != null);
        return true;
    }

    private void MeetAtTable(Npc guest)
    {
        ClearWalk();
        if (!AtTableToday(guest)) return;
        FaceHero(TableFeet - _hero);
        Input.SetDefaultCursorShape(Input.CursorShape.Arrow);
        GameAudio.Play("select_001", -12f, 150);
        if (guest.Id >= 0)
        {
            MeetInRoom(guest);
            return;
        }

        // Porters have a local voice, but no campaign character sheet.
        _turnedDown = false;
        _dinnerReplyUntil = _time + 3.5f;
        _dinnerReply = (SharedTableToday(guest), Loc.IsEnglish) switch
        {
            (true, true) => "I’ll take the bowls back. Rest your feet.",
            (true, _) => "그릇은 제가 치울게요. 다리 좀 쉬세요.",
            (false, true) when LocalDelivery => "Smell that rice? The town watch brought it in.",
            (false, _) when LocalDelivery => "밥 냄새 나죠? 경비대가 지켜 낸 쌀이에요.",
            (false, true) => "Smell that rice? We hauled it in together.",
            _ => "밥 냄새 나죠? 같이 들여온 쌀이에요.",
        };
    }

    private bool BenchAction(bool second)
    {
        if (FollowingDiner) { ClearWalk(); return true; }
        if (DinerInReach is { } diner)
        {
            if (!second) FollowThroughDoor(diner);
            return true;
        }
        if (_walkingToBench is { } walking)
        {
            ClearWalk();
            if (VisitingInn(walking, _inside)) WelcomeRoomHand(walking);
            return true;
        }
        if (AtLunchSeat && _innBreak is { } lunch)
        {
            lunch.HeroSeated = lunch.WaitingForGuest = false;
            // Move clear of the exact seat. A save after standing must
            // restore the walkable floor rather than reseating the hero.
            WalkInsideTo(LunchSeat + Vector2.Down * 6f, null);
            return true;
        }
        if (!OfferBench || TableGuest is not { } guest) return false;
        if (!AtGuestBench)
        {
            if (second) WalkToRoomKeeper();
            else WalkToBench(guest);
        }
        else if (!TableSeated)
        {
            if (!second) _benchGuest = null;
        }
        else if (second && _shownMeal is { } offer && offer.Guest == guest.Id)
        {
            _shownMeal = null;
            string? why = _run!.ShareDinner(offer);
            _turnedDown = why != null;
            _dinnerReplyUntil = _time + 3.5f;
            _dinnerReply = (why, Loc.IsEnglish) switch
            {
                (null or "served", _) => null,
                ("reserved", true) => "There’s no grain left to spare.",
                ("reserved", _) => "남은 곡식은 아껴야 해요.",
                ("refused", true) => "I'd rather eat alone.",
                ("refused", _) => "오늘은 혼자 먹을게요.",
                ("away" or "duty", true) => "Someone’s waiting for me.",
                ("away" or "duty", _) => "기다리는 사람이 있어요.",
                _ => LifeText.Obstacle(why),
            };
            if (why == null)
            {
                _supperUntil = _time + 7f;
                GameAudio.Play("handleCoins1", -12f, 100);
            }
        }
        else if (!second) MeetAtTable(guest);
        return true;
    }

    private bool TablePointer(Vector2 pointer, bool click)
    {
        if (!Inside || !AcceptsWorldInput || InnOpen) return false;
        if (DinerPointer(pointer, click)) return true;
        if ((_walkingToBench != null || AtLunchSeat || OfferBench) && _townActionCaption is { Visible: true } panel
            && new Rect2(panel.Position, panel.Size * panel.Scale).HasPoint(pointer))
        {
            if (click) BenchAction(_townActionLayout is { Post: true } && !OnLocalAction(pointer));
            return true;
        }
        if (_innBreak is { } lunch && LunchTableInUse
            && CameraView?.AtDiningPlace(pointer, InnGuestAisle.Tool, StoolFoot(LunchSeat)) == true)
        {
            if (click && !AtLunchSeat) CallRoomHand(lunch.Person);
            return true;
        }
        if (LeavingTable || TableGuest is not { } guest) return false;
        if (TableSettingAt(pointer) || TableSeated && (CameraView is { } room
                ? room.AtDiningPlace(pointer, SupperTableFoot, StoolFoot(GuestBench))
                : ToView(GuestBench).DistanceTo(pointer) < 9f))
        {
            if (click && !TableSeated) MeetAtTable(guest);
            else if (click) WalkToBench(guest);
            return true;
        }
        if (!TableGuestAt(pointer)) return false;
        if (click) MeetAtTable(guest);
        return true;
    }

    private void DrawTableReply(Node2D canvas)
    {
        if (_dinnerReply == null || _dinnerReplyUntil < _time || TableGuest == null || !AcceptsWorldInput) return;
        Vector2 tip = CameraView is { } room
            ? room.ProjectRoomSpeech(TableFeet, TownActorAtlasSize * RoomPersonScale)
            : ToView(TableFeet) - Vector2.Down * SpriteSize * _zoom;
        _font ??= PixelFont.Small;
        _fontSize = PixelFont.SmallSize;
        canvas.DrawSetTransformMatrix(canvas.Transform.AffineInverse());
        DrawBubble(canvas, tip, _dinnerReply, null, 174f, 1f, CaptionClock?.CaptionBoundsIn(this) ?? default);
        canvas.DrawSetTransformMatrix(Transform2D.Identity);
    }
}
