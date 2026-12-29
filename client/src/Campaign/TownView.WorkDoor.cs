using Godot;
using Hanul.Client.Ui;

namespace Hanul.Client.Campaign;

public partial class TownView
{
    // A deliberate follow owns the last step, never the worker's appointment.
    // Steering away clears _doorWorker just like any other street destination.
    private Npc? _doorWorker, _followedWorker, _callingHand;
    private BowlFrame? _flatVisitorTool;
    private float _handAnswerUntil, _handFocusUntil;
    private Npc? WorkTrail => _doorWorker ?? (StreetPartner is { } person && WalkingToWork(person) ? person : null);

    private bool AtPost(Npc worker, Placed? place) =>
        worker.AtWork && worker.Indoors && DueAtWork(worker) && place?.Door is { } sill &&
        worker.Work == new Vector2I(sill.X, sill.Y) && worker.Trade == place.Venue && _npcs.Contains(worker);

    private void ApproachWorkDoor(Npc worker, Vector2I door)
    {
        if (!CanOpenTownGuide || worker.Work != door) return;
        foreach (var place in _townDoors)
        {
            if (place == _homeDoor || !AtPost(worker, place)) continue;
            // The shop door and its outdoor counter are different destinations.
            if (!PlanDoorWalk(place)) return;
            _doorWorker = worker;
            _pendingDoor = place;
            _walkingToPlaza = true;
            LightResidentWalk();
            return;
        }
    }

    private void WelcomeRoomHand(Npc person)
    {
        _followedWorker = person;
        // Waiting at the entrance must not change the first call into a
        // trip to the innkeeper. A step or a greeting releases this focus.
        // Use the same clock as their walk so late first frames cannot
        // consume the seven seconds to greet them after they arrive.
        _handFocusUntil = VisitingInn(person, _inside) || KnownHand(person) != null ? float.PositiveInfinity
            : IsVisitingHand(person) ? Mathf.Max(VisitorWorkTime, VisitorAisleSeconds) + 7f : _time + 9f;
    }

    private void ForgetRoomHands()
    {
        if (_innBreak is { } visit) visit.HeroSeated = visit.WaitingForGuest = false;
        _roomHands.Clear();
        _handToolSlots.Clear();
        _flatVisitorTool = null;
        _callingHand = _followedWorker = null;
        _workContact = _workRelease = -1;
        _familiarReply = null;
    }

    private bool CanCallHand(Npc person) => AtPost(person, _inside) || VisitingInn(person, _inside)
        || IsVisitingHand(person);

    private void UpdateHandFocus()
    {
        if (_innBreak is { } visit) UpdateLunchSeat(visit);
        if (_callingHand is { } hand && (InnOpen || _time >= _handAnswerUntil || !CanCallHand(hand)
            || _moving && _workContact >= 0))
            _callingHand = null;
        if (_followedWorker is { } worker && (!worker.LeavingWork && !CanCallHand(worker) || InnOpen || _moving && !_steppingIn))
            _followedWorker = null;
    }

    private bool CanAnswerWorker => !_steppingIn && !InnOpen && !_moving && _walkPath.Count == 0
        && _fixture < 0 && !NearKeeper && !RoomExitInReach && _pausedSortie == null && _outboundRoad == null
        && _roomPartner == null && !_pendingKeeper.HasValue && !OfferBench && ShiftCompanion == null;

    // Call across the room once on entry. A guest on break can also be
    // greeted up close, leaving the counter, fixtures and exit available.
    private Npc? OfferedHand
    {
        get
        {
            if (!CanAnswerWorker) return null;
            if (_callingHand is { } reply)
                return (_workContact >= 0 || reply.Id >= 0 && IsVisitingHand(reply))
                    && TryRoomHand(reply, out _) ? reply : null;
            if (_followedWorker is { } worker && (IsVisitingHand(worker) ? VisitorWorkTime : _time) < _handFocusUntil
                && TryRoomHand(worker, out _)) return worker;
            if (_innBreak is { Person: var guest } && VisitingInn(guest, _inside) && TryRoomHand(guest, out var feet)
                && _hero.DistanceSquaredTo(feet) < ChatReach * ChatReach) return guest;
            // From the threshold, the next E belongs to the keeper after
            // the reply fades. Walking up to the worker offers a new call.
            return VisitingWorker(_inside) is { } hand && hand != _followedWorker && TryRoomHand(hand, out var at)
                && _hero.DistanceSquaredTo(at) < ChatReach * ChatReach ? hand : FamiliarHandInReach();
        }
    }

    private Vector2? HandToFrame
    {
        get
        {
            if (UiFx.Still || _steppingIn || _moving || InnOpen || _pendingKeeper.HasValue || NearKeeper || _fixture >= 0) return null;
            var person = ShiftCompanion ?? _callingHand ?? ClosingHand ?? OfferedHand;
            return person != null && TryRoomHand(person, out var feet) ? feet : null;
        }
    }

    private Npc? RoomHandAt(Vector2 pointer)
    {
        if (!Inside || _roomHands.Count == 0 || !AcceptsWorldInput || InnOpen) return null;
        if (TownActionBounds()?.HasPoint(pointer) == true) return ClosingHand ?? OfferedHand;
        if (AtHallOrder(pointer) || CameraView == null && KeeperAtPointer(pointer) != null) return null;
        foreach (var hand in _roomHands)
        {
            // The grip can extend beyond the coat. Test its opaque pixels
            // against the same foreground people as the worker's face.
            var (slot, bounds, seatStart) = _handToolSlots.GetValueOrDefault(hand.Person, (-1, default(Rect2), -1));
            if (seatStart >= 0 && CameraView is { } room)
            {
                // The three seated rows have separate depths. Pick the same
                // visible pixels as supper, including the bowl in either hand.
                if ((bounds.HasPoint(pointer) || room.TrySpritePixel(pointer, hand.Feet,
                        new Vector2(52, 34) * RoomPersonScale, Vector2.Up * (14 * RoomPersonScale), out _, out _))
                    && room.AtSupperInk(pointer, seatStart, slot + 1)) return hand.Person;
                continue;
            }
            bool onTool = CameraView != null ? bounds.HasPoint(pointer)
                : hand.GuestTrade != null && _flatVisitorTool is { } tool && BowlInk(tool, ToWorld(pointer));
            if (!onTool && !OverKeeper(pointer, hand.Feet)) continue;
            if (CameraView is { } view && !view.RoomHandVisible(pointer, hand.Feet, slot)) continue;
            return hand.Person;
        }
        return null;
    }

    private void CallRoomHand(Npc person)
    {
        if (person.LeavingWork || LeavingLunch(person)) { JoinClosingHand(person); return; }
        if (!CanCallHand(person) || !TryRoomHand(person, out var feet)) return;
        if (_innBreak is { } visit && VisitingInn(person, _inside))
        {
            if (!AtLunchSeat) TakeLunchSeat(visit);
            return;
        }
        if (_callingHand == person)
        {
            if (IsVisitingHand(person)) MeetWorkingResident(person);
            else if (_workContact >= 0) AcceptWorkContact(person);
            return;
        }
        FaceHero(feet - _hero);
        AnswerRoomHand(person);
    }

    private void AnswerRoomHand(Npc person)
    {
        _callingHand = person;
        AnswerFamiliarHand(person);
        _handAnswerUntil = _time + (_workContact >= 0 ? 8f : IsVisitingHand(person) || _familiarReply != null ? 5f : 3.2f);
        if (_innBreak is not { } guest || guest.Person != person || guest.Elapsed >= InnGuestWalkSeconds)
            _handFocusUntil = 0;
    }

    private void PaintHandAnswer(Node2D canvas)
    {
        if (_callingHand is not { } worker || !TryRoomHand(worker, out var feet) || InnOpen || !AcceptsWorldInput) return;
        var tip = CameraView is { } room ? room.ProjectRoomSpeech(feet, TownActorAtlasSize * RoomPersonScale)
            : ToView(feet) - Vector2.Down * SpriteSize * _zoom;
        if (AtLunchSeat && CameraView is { } table)
            tip.Y = Mathf.Min(tip.Y, table.ProjectRoomSpeech(_hero, TownActorAtlasSize * RoomPersonScale).Y);
        if (tip.X < 0 || tip.X > Width || tip.Y < HeaderHeight || tip.Y > Height) return;
        string line = _familiarReply ?? (IsVisitingHand(worker)
            ? WorkReply(_inside?.Venue)
            : _innBreak is { } visit && visit.Person == worker
            ? InnGuestReply(visit)
            : worker.OpeningDay == _run!.World.Day
            ? (Loc.IsEnglish ? "Thanks for supper. I’m on the early shift!" : "잘 먹었어요. 오늘은 제가 첫 당번이에요!")
            : (worker.Trade, Loc.IsEnglish) switch
        {
            ("office", true) => "Hold on. The ink's still wet.",
            ("office", false) => "잠깐만요. 먹이 덜 말랐어요.",
            ("smithy", true) => "Stand back from the sparks!",
            ("smithy", false) => "불똥 튀어요. 한 발만 물러서요!",
            ("market" or "harbour", true) => "Leave the heavy ones to me.",
            ("market" or "harbour", false) => "무거운 건 제가 들게요.",
            ("tavern", true) => "Careful, the pot's hot.",
            ("tavern", false) => "솥이 뜨거워요. 조심하세요.",
            (_, true) => "I've just a moment. I'm on duty.",
            _ => "잠깐이라면 괜찮아요. 일하는 중이라서요."
        });
        _font ??= PixelFont.Small;
        _fontSize = PixelFont.SmallSize;
        canvas.DrawSetTransformMatrix(canvas.Transform.AffineInverse());
        Rect2 clock = CaptionClock?.CaptionBoundsIn(this) ?? default;
        // Reserve the clock's column at the back of the room. Moving the
        // bubble down would hide the speaker and their clickable tool.
        if (clock.HasArea() && tip.Y < clock.End.Y + 48f)
            clock.End = new Vector2(clock.End.X, Height);
        DrawBubble(canvas, tip, line, RoomHandName(worker), 166f, 1f, clock);
        canvas.DrawSetTransformMatrix(Transform2D.Identity);
    }

    private static string InnGuestReply(InnBreak visit)
    {
        if (visit.Elapsed >= InnBreakSeconds - InnGuestWalkSeconds)
            return Loc.IsEnglish ? "That hit the spot. See you!" : "잘 먹었어요. 이따 봐요!";
        if (visit.Elapsed < InnGuestWalkSeconds)
            return Loc.T("잠깐만요. 자리에 좀 앉고요.");
        return Loc.IsEnglish ? "I'll have a bowl of soup before I go." : "국 한 그릇 먹고 갈게요.";
    }
}

internal sealed partial class TownSpatialView
{
    // Room cameras are orthographic. Inspect the actual atlas frame, including
    // its transparent edges and any nearer person or furniture sprite.
    internal bool RoomHandVisible(Vector2 pointer, Vector2 feet, int toolSlot)
    {
        Vector3 target = SpriteOrigin(feet);
        Transform3D camera = _camera.GlobalTransform;
        Vector2 pixel = (pointer * _renderDensity).Floor() + Vector2.One * .5f;
        Vector3 origin = _camera.ProjectRayOrigin(pixel);
        float closest = _camera.Far;
        bool found = false;
        for (int i = 0; i < _visibleBillboards; i++)
        {
            BillboardSlot sprite = _billboards[i];
            float depth = (camera.Origin - sprite.Feet).Dot(camera.Basis.Z);
            if (depth <= _camera.Near || depth - sprite.Attachment.Bias > closest) continue;
            Vector3 gap = origin - sprite.Feet;
            Vector2 offset = new Vector2(gap.Dot(camera.Basis.X), -gap.Dot(camera.Basis.Y))
                / sprite.PixelSize - sprite.Offset;
            if (!StreetInk(sprite, offset + sprite.Source.Size * .5f, out float bias) || depth - bias > closest) continue;
            found = i == toolSlot || sprite.Feet.IsEqualApprox(target);
            closest = depth - bias;
        }
        if (!found || !RoomLaneVisible(pointer, closest)) return false;
        var end = origin - camera.Basis.Z * (closest - _camera.Near - .025f);
        return !HallFurnitureInFront(origin, end) && !RoomWallInFront(origin, end);
    }
}
