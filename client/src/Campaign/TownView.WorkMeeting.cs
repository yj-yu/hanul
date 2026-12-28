using Godot;
using Hanul.Client.Ui;
using Hanul.Sim.Campaign;

namespace Hanul.Client.Campaign;

public partial class TownView
{
    private SavedSharedBreak? _waitingOutside;

    // A direction may already be held when the player accepts. The parent
    // advances time before the child's normal movement pass.
    internal void CheckHeldDirectionBeforeWait()
    {
        if (_waitingOutside != null && CanOpenTownGuide && HeldDirection() != Vector2.Zero)
            StopWaitingOutside(offerAgain: true);
    }

    private static string WaitForName(string name, int tick)
    {
        int hour = tick % CampaignWorld.TicksPerDay / CampaignWorld.TicksPerHour;
        int minute = tick % CampaignWorld.TicksPerHour * 60 / CampaignWorld.TicksPerHour;
        return Loc.IsEnglish
            ? $"E Wait for {name} ({hour:00}:{minute:00})"
            : $"E {name} 기다리기 ({hour:00}:{minute:00})";
    }

    private Npc? Introducer(SavedSharedBreak meal)
    {
        foreach (var npc in _npcs)
            if (npc.Serial == meal.Serial && KnownHand(npc) == meal) return npc;
        return null;
    }

    private void OfferSavedMeeting()
    {
        if (!Inside && _run?.WorkMeeting(_region) is { } meal && _walkPath.Count == 0 && !_walkingToPlaza
            && _pausedContact == null && _pausedDoor == null && _pausedSortie == null && _pendingNpc == null
            && _pendingDoor == null && _gateHost == null && Introducer(meal) != null)
            _pausedContact = meal.Contact;
    }

    // Choosing a different path stops the fast clock. It does not revoke
    // the invitation or silently schedule another visit when we come back.
    private void StopWaitingOutside(bool offerAgain)
    {
        if (_waitingOutside is not { } meal) return;
        _waitingOutside = null;
        _run?.StopPorterWait();
        if (offerAgain && _run?.WorkMeeting(_region) == meal) _pausedContact = meal.Contact;
    }

    private bool TryMeeting(int person)
    {
        if (_run is not { } run || run.WorkMeeting(_region) is not { } meal
            || meal.Contact != person) return false;
        // A shift can finish between the 0.3 s resident refreshes. Read the
        // same worker's new assignment before deciding that they stood us up.
        if (run.World.Tick >= meal.MeetingTick && _npcs.Find(n => n.Id == person) is { PaidMarketShift: true } porter
            && run.World.CharacterById(person) is { } resident && CanShowResident(resident))
            UpdateResidentMarketShift(porter, resident);
        if (Introducer(meal) != null && run.WorkContact(meal, id => id == person && CanIntroduce(id)) == person)
        {
            if (meal.MeetingTick > run.World.Tick && run.WaitForPorter(meal))
            {
                _waitingOutside = meal;
                return true;
            }
            if (meal.MeetingTick <= run.World.Tick && WalkToContact(person)) return true;
        }
        // They can leave or take on new work. Keep the shared meal.
        SetBuilderFooter(Loc.T("약속한 사람이 오지 못했다. 나중에 다시 물어보자."));
        _flash = 3f;
        run.ArrangeMeeting(meal, -1, -1);
        return true;
    }

    private void CheckWaitingOutside()
    {
        if (_waitingOutside is not { } meal || _run is not { } run) return;
        if (run.WaitingForPorter != null && CanOpenTownGuide && _walkPath.Count == 0 && !_moving) return;
        StopWaitingOutside(offerAgain: true);
        if (_pausedContact == meal.Contact && run.World.Tick == meal.MeetingTick && CanOpenTownGuide
            && _walkPath.Count == 0 && !_moving && AcceptsWorldInput)
            ResumeContact(meal.Contact);
    }

    private SavedSharedBreak? _greetingFromWork;

    private bool BeginWorkGreeting(Npc npc)
    {
        if (_run is not { } run || run.WorkMeeting(_region) is not { } meal || meal.Contact != npc.Id
            || run.World.Tick < meal.MeetingTick || Introducer(meal) is not { } worker
            || run.World.CharacterById(npc.Id) is not { } person || !run.IsNewsContact(person, _region)
            || run.WorkContact(meal, id => id == npc.Id) != npc.Id) return false;
        string name = FolkName(worker);
        StartChat(npc, Loc.IsEnglish
            ? $"You had lunch with {name}? I was told to look for you."
            : $"{name}하고 같이 국 드셨죠? 만나 보라고 귀띔해 주더군요.");
        // Saving during the first line should still let Enter find this
        // person again, even if the street repopulates differently on load.
        _greetingFromWork = meal;
        return true;
    }

    private void FinishWorkGreeting()
    {
        if (_greetingFromWork is not { } meal) return;
        _greetingFromWork = null;
        if (_run is { } run && run.WorkMeeting(_region) == meal)
            run.ArrangeMeeting(meal, -1, -1);
    }
}
