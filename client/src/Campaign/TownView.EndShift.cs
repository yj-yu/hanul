using Godot;

namespace Hanul.Client.Campaign;

public partial class TownView
{
    private Npc? ShiftCompanion => _exitCrossing.AfterWork ? _exitCrossing.Resident : null;

    private Npc? ClosingHand
    {
        get
        {
            if (!Inside || _steppingIn || _moving || _walkPath.Count != 0 || InnOpen || !AcceptsWorldInput
                || _fixture >= 0 || NearKeeper || RoomExitInReach || _pendingKeeper.HasValue || OfferBench
                || _pausedSortie != null || _outboundRoad != null || _roomPartner != null) return null;
            Npc? nearest = null;
            float best = float.PositiveInfinity;
            foreach (var hand in _roomHands)
            {
                var person = hand.Person;
                if (!person.LeavingWork && !LeavingLunch(person)) continue;
                if (person == _followedWorker) return person;
                float distance = _hero.DistanceSquaredTo(hand.Feet);
                if (distance >= best) continue;
                best = distance;
                nearest = person;
            }
            return nearest;
        }
    }

    // Reserve only the visitor's next action. The worker finishes packing and
    // walks the aisle at their own pace even if we change our mind or leave.
    private void JoinClosingHand(Npc person)
    {
        if (!Inside || (!person.LeavingWork && !LeavingLunch(person)) || !TryRoomHand(person, out var feet)) return;
        ClearWalk();
        FaceHero(feet - _hero);
        _exitCrossing = new DoorTurn(0, Resident: person, Accompany: true, AfterWork: true);
    }

    private void OnAfterWorkStarted(Npc person)
    {
        if (ShiftCompanion != person) return;
        var turn = _exitCrossing;
        ClearWalk();
        if (Inside && WalkingAfterWork(person) && WalkDownSteps()) _exitCrossing = turn;
    }

    private void OnAfterWorkBlocked(Npc person)
    {
        if (ShiftCompanion == person) ClearWalk();
    }

    private bool HandleShiftKey(InputEventKey key)
    {
        if (ShiftCompanion != null && key.Keycode is Key.Escape or Key.E or Key.Enter or Key.KpEnter)
        {
            if (!key.Echo) ClearWalk();
            return true;
        }
        if (key.Keycode != Key.E || ClosingHand is not { } person) return false;
        if (!key.Echo) JoinClosingHand(person);
        return true;
    }

    private bool ShowShiftWalk()
    {
        string text;
        if (ShiftCompanion != null) text = Loc.IsEnglish ? "E Stop" : "E 멈춤";
        else if (ClosingHand is { } person)
        {
            string name = FolkName(person);
            text = Loc.IsEnglish ? $"E Follow {name}" : $"E {name} 따라가기";
        }
        else return false;
        ShowTownAction(text, ToView(_hero) + Vector2.Down * 10f, below: true);
        return true;
    }

    // A busy doorstep may have no free shoulder. Keep the person we
    // explicitly followed for one E, even when the inn is also in reach.
    private Npc? _restPartner;
    private Npc? RestPartner => _restPartner is { } npc && npc == _lastVisitor && !Inside && !Chatting
        && RestingAfterWork(npc) && WithinMeetingGap(npc) ? npc : null;

    private string? AfterWorkGreeting(Npc npc)
    {
        if (!RestingAfterWork(npc)) return null;
        if (npc.Talked == 0 && npc.AfterWorkVenue == "tavern" && _run is { BowlRound: { } meal } run
            && meal.Region == _region && meal.Layout == _signature && meal.ReturnDay == run.World.Day
            && (meal.First.Returned && FindBearer(meal.First) == npc
                || meal.Second is { Returned: true } second && FindBearer(second) == npc))
            return Loc.IsEnglish ? "I brought your bowl back here at dawn. Hungry again?"
                : "새벽에 여기다 그릇 돌려놨어요. 또 출출하시죠?";

        // Lunch started with a conversation at the inn. Only the return
        // walk ends at the worker's own trade, including a market stall.
        if (npc.Talked == 1 && npc.AfterWorkVenue is { } trade && trade == npc.Trade)
            return trade switch
            {
                "office" => Loc.IsEnglish ? "How many more papers came in over lunch?"
                    : "점심 먹는 새 문서가 또 얼마나 쌓였을까요?",
                "harbour" => Loc.IsEnglish ? "I'd better get the ropes ready for the next boat."
                    : "곧 배가 들어올 테니 밧줄부터 챙겨야겠어요.",
                "smithy" => Loc.IsEnglish ? "Time to get the bellows going again."
                    : "이제 다시 풀무를 밟아야겠어요.",
                "market" => Loc.IsEnglish ? "I'll put this basket down and open up the stall."
                    : "이 바구니만 내려놓고 다시 좌판을 펴야죠.",
                "school" => Loc.IsEnglish ? "I wonder if the children have their books open yet."
                    : "아이들이 벌써 책을 펴고 있을까요?",
                "temple" => Loc.IsEnglish ? "I'd best top up the lamp oil."
                    : "등잔에 기름을 좀 더 채워야겠어요.",
                "barracks" => Loc.IsEnglish ? "This shield feels lighter on a full stomach!"
                    : "배가 든든하니 방패도 가뿐하네요!",
                _ => Loc.IsEnglish ? "That was a good meal. Back to work!"
                    : "잘 먹었으니 이제 일하러 가야죠!",
            };
        if (npc.Talked > 0) return null;
        return (npc.AfterWorkVenue, Loc.IsEnglish) switch
        {
            ("home", true) => "That’s my door. Time to put my feet up.",
            ("home", false) => "여기가 우리 집이에요. 이제 좀 쉬어야죠.",
            ("tavern", true) => "I can smell the broth from here!",
            ("tavern", false) => "여기까지 국 냄새가 나네요!",
            ("market", true) => "Let's see what the stalls have left.",
            ("market", false) => "좌판에 뭐가 남았나 좀 볼까요?",
            ("plaza", true) => "Let's catch our breath here in the square.",
            ("plaza", false) => "여기 광장에서 잠깐 숨 좀 돌려요.",
            _ => null,
        };
    }
}
