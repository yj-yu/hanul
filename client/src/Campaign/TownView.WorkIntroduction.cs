using Godot;
using Hanul.Client.Ui;
using Hanul.Sim.Campaign;

namespace Hanul.Client.Campaign;

public partial class TownView
{
    // An introduction is only a reply, until the player answers it.
    // Never add anyone to the street or draw from the town RNG here.
    private int _workContact = -1, _workRelease = -1;
    private string? _familiarReply;

    private Npc? KnownWorkerAt(Placed place)
    {
        if (_run?.SharedBreaks.Count is not > 0 || place.Door is not { } door) return null;
        foreach (var person in _npcs)
            if (person is { AtWork: true, LeavingWork: false, Stint: > 0 } && person.Work == new Vector2I(door.X, door.Y)
                && AtPost(person, place) && KnownHand(person) != null) return person;
        return null;
    }

    private void RecogniseRoomHand(Placed room)
    {
        if (_innBreak is { } visit && VisitingInn(visit.Person, room)) WelcomeRoomHand(visit.Person);
        else if (_followedWorker == null && VisitingWorker(room) == null && KnownWorkerAt(room) is { } person)
            WelcomeRoomHand(person);
    }

    private Npc? FamiliarHandInReach()
    {
        if (_run?.SharedBreaks.Count is not > 0) return null;
        Npc? nearest = null;
        float distance = ChatReach * ChatReach;
        foreach (var hand in _roomHands)
        {
            float d = _hero.DistanceSquaredTo(hand.Feet);
            if (d >= distance || hand.Person.LeavingWork || !AtPost(hand.Person, _inside)
                || KnownHand(hand.Person) == null) continue;
            (nearest, distance) = (hand.Person, d);
        }
        return nearest;
    }

    private bool CanIntroduce(int id)
    {
        if (_run?.World.CharacterById(id) is not { } person || !CanShowResident(person)
            || _streetSpeaker?.Id == id || _joinedWatch || IsPassGuest(id)) return false;
        var walker = _npcs.Find(n => n.Id == id);
        if (walker == null) return HasVisitorSpace();
        return CanWaitForVisitor(walker) || walker.PaidMarketShift && OnOrdinaryRoute(walker)
            && _run.MarketRelease(id, _region) > _run.World.Tick;
    }

    private void AnswerFamiliarHand(Npc worker)
    {
        _workContact = _workRelease = -1;
        _familiarReply = null;
        if (_run is not { } run || worker.Id >= 0 || worker.Trade is not { } trade) return;
        if (_innBreak is { Arrival: { } lunch } visit && visit.Person == worker && VisitingInn(worker, _inside))
        {
            if (visit.Elapsed < InnGuestWalkSeconds || visit.Elapsed >= InnBreakSeconds - InnGuestWalkSeconds) return;
            run.ShareLunch(lunch, trade);
            if (KnownHand(worker) != null)
                _familiarReply = Loc.T("점심 뒤에 일터로 와요. 이 매듭을 찾아요.");
            return;
        }
        if (!AtPost(worker, _inside) || KnownHand(worker) is not { } shared) return;
        // Keep a specific promise until we know the original person cannot come.
        _workContact = shared.Contact >= 0 && shared.MeetingTick / CampaignWorld.TicksPerDay == run.World.Day
            ? run.WorkContact(shared, candidate => candidate == shared.Contact && CanIntroduce(candidate))
            : run.WorkContact(shared, CanIntroduce);
        if (_workContact < 0)
        {
            _familiarReply = Loc.T("같이 국 먹던 분이네요! 지금은 다들 바쁘대요.");
            return;
        }
        var name = run.PersonName(_workContact);
        _workRelease = run.MarketRelease(_workContact, _region);
        if (_workRelease > run.World.Tick)
        {
            _familiarReply = Loc.IsEnglish
                ? $"You found the knot! Meet {name} after the last delivery?"
                : $"매듭 보고 오셨군요! {name} 짐 다 내리면 만나 볼래요?";
            return;
        }
        _familiarReply = Loc.IsEnglish
            ? $"You found the knot! Want to meet {name}?"
            : $"매듭 보고 오셨군요! {name} 만나 볼래요?";
    }

    private void AcceptWorkContact(Npc worker)
    {
        if (!AcceptsWorldInput || !CanAnswerWorker || _workContact < 0 || !AtPost(worker, _inside)
            || KnownHand(worker) is not { } meal || _run is not { } run) return;
        int id = _workContact;
        // A different visitor may be free by now. Never silently substitute
        // them for the person who was actually named in the reply.
        if (run.WorkContact(meal, candidate => candidate == id && CanIntroduce(id)) != id)
        {
            _workContact = -1;
            _familiarReply = Loc.T("방금 나갔대요. 다음에 또 와요.");
            return;
        }
        int release = run.MarketRelease(id, _region);
        if (release > run.World.Tick && release != _workRelease)
        {
            AnswerFamiliarHand(worker);
            return;
        }
        run.ArrangeMeeting(meal, id, Math.Max(release, run.World.Tick));
        _workContact = -1;
        _callingHand = null;
        ClearWalk();
        if (WalkDownSteps()) _exitCrossing = new DoorTurn(0, Contact: id);
        else ReportGuideWalkFailure();
    }
}
