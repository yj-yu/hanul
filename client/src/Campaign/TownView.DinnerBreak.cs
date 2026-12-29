using Godot;
using Hanul.Client.Ui;

namespace Hanul.Client.Campaign;

public partial class TownView
{
    private bool CarriesDishes(Npc npc) => _hostTrip is { Returning: true } trip && trip.Walker == npc
        && npc.Path == trip.Path && !npc.Indoors && !npc.PaidMarketShift;

    // The street owns the visit. Closing the room only discards the view of
    // the stairs. Other walkers, proximity tests and picking see an indoor NPC.
    private static void StartDinnerBreak(HostTrip visit)
    {
        visit.Walker.Dining = true;
        visit.Walker.Moving = false;
        visit.MealLeft = 12f;
    }

    private void StepDinnerBreak(float delta)
    {
        if (_hostTrip is not { Venue: "tavern", Path.Count: 0, Walker: var guest } visit
            || guest.Path != visit.Path || _run is not { Hero: { } hero } run
            || run.LastHostStop is not { Venue: "tavern" } stop || stop.Person != guest.Id
            || stop.Day != run.World.Day || stop.Region != _region || !OnOrdinaryRoute(guest)
            || guest.PaidMarketShift || !_npcs.Contains(guest)) return;

        if (!guest.Dining)
        {
            if (guest.Indoors || !SharedTableToday(guest)) return;
            StartDinnerBreak(visit);
        }

        // Even when the campaign clock is paused, walking and eating in
        // town continue. A full campaign hour away also finishes the meal.
        visit.MealLeft -= delta;
        if (visit.NextStop == null && (visit.MealLeft > 0f && run.World.IsBusy(hero)
            || visit.RetryAt > _time)) return;
        if (!FreeForLocalLead(guest)) return;
        visit.NextStop ??= AfterMealRoute(guest, visit.Rice);
        if (visit.NextStop is not { } next)
        {
            // A crowded town should not keep searching all doors each frame.
            visit.RetryAt = _time + 5f;
            return;
        }
        if (!WalkOutFromTable(guest, delta)) return;
        StartHostTrip(guest, next.Path, next.Venue, visit.Rice, returning: true);
    }

    private Npc? OutgoingDiner
    {
        get
        {
            if (_inside?.Venue != "tavern" || !AcceptsWorldInput || InnOpen || _hostTrip is not { Walker: var guest })
                return null;
            if (LeavingTable && TableGuest == guest) return guest;
            return CarriesDishes(guest) && guest.Path.Count > 0 && WindowShows(guest) ? guest : null;
        }
    }

    private Npc? DinerInReach => !_steppingIn && !NearKeeper && !_pendingKeeper.HasValue
        && !RoomExitInReach && !_moving && _walkPath.Count == 0 && _pausedSortie == null
        && _hero.DistanceSquaredTo(TableSeat) < 54f * 54f ? OutgoingDiner : null;

    private bool FollowingDiner => _exitCrossing is { Accompany: true, Resident: { } person }
        && _hostTrip?.Walker == person && (person.Dining || CarriesDishes(person));

    private bool ShowDinerWalk()
    {
        if (FollowingDiner)
        {
            ShowTownAction(Loc.IsEnglish ? "E Stop" : "E 멈춤", ToView(_hero) + Vector2.Down * 10f, below: true);
            return true;
        }
        if (DinerInReach is not { } guest) return false;
        string name = guest.Id < 0 ? FolkName(guest) : _run!.PersonName(guest.Id);
        // Keep the prompt on the same side as the bench action. The
        // departing guest passes above the table during the pullback.
        ShowTownAction(Loc.IsEnglish ? $"E Follow {name}" : $"E {name} 따라가기",
            ToView(_hero) + Vector2.Down * 10f, below: true);
        return true;
    }

    private bool DinerPointer(Vector2 pointer, bool click)
    {
        if (FollowingDiner && TownActionBounds()?.HasPoint(pointer) == true)
        {
            if (click) ClearWalk();
            return true;
        }
        if (OutgoingDiner is not { } guest) return false;
        if (!(DinerInReach == guest && TownActionBounds()?.HasPoint(pointer) == true)
            && !(LeavingTable && TableSettingAt(pointer))
            && !(TryWindowResident(pointer, out var resident) && resident == guest && WindowRiceAt(guest, pointer, out _)))
            return false;
        if (click) FollowThroughDoor(guest);
        return true;
    }

    private void FollowThroughDoor(Npc guest)
    {
        ClearWalk();
        if (WalkDownSteps()) _exitCrossing = new DoorTurn(0, Resident: guest, Accompany: true);
    }
}
