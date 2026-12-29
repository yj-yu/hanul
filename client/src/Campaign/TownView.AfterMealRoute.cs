using Godot;

namespace Hanul.Client.Campaign;

public partial class TownView
{
    // Only a fresh visit can skip the part of a walk we missed. Loading
    // at the table still restores the seat. Use the same end-of-meal
    // clock as StepDinnerBreak, and resolve a real, open route today.
    private (Vector2I Feet, string? Venue)? DestinationAfterAbsence(Npc guest, Vector2I from)
    {
        if (guest.Id < 0 || _run is not { Hero: { } hero } run || run.World.IsBusy(hero)
            || run.RecentRiceHandoff(_region)?.Receiver == guest.Id
            || run.OnSearchShift(_region, guest.Id) || run.FinishedSearchHand(_region, guest.Id)
            || !_townDoors.Any(p => p.Venue == "tavern" && Doorsteps(p).Contains(from)))
            return null;

        // A doorstep is all we can infer. The queue and each handoff
        // still require real residents to arrive and take their bowls.
        return AfterMealRoute(guest, rice: false) is { } next ? (next.Path[^1], next.Venue) : null;
    }

    // The guest may still be hidden by the room. Their position and the
    // doorsteps are street coordinates, even while the hero is at the table.
    private (List<Vector2I> Path, string? Venue)? AfterMealRoute(Npc npc, bool rice)
    {
        if (_run is not { HeroMode: true } run || _plan == null || Building
            || npc.Role != NpcRole.Folk || npc.Homeward || npc.AtWork || npc.PaidMarketShift
            || !OnOrdinaryRoute(npc) || BusyAtStop(npc) || npc == _rice?.Neighbour
            || !_npcs.Contains(npc) || !SharedTableToday(npc) || !AtTableToday(npc))
            return null;

        // The parcel goes back to the market first. Only public venues
        // understood by SavedHostStop can stand in for a worker's trade.
        List<string> venues = rice ? ["market", "temple"] : [];
        if (npc.Work.HasValue && npc.Trade is "office" or "school" or "market" or "temple"
            && !venues.Contains(npc.Trade)) venues.Add(npc.Trade);

        Placed? home = null;
        if (npc.Id >= 0)
        {
            if (ResidentForStop(npc) is not { Army: < 0 } person || run.World.IsAsleep(person)
                || run.World.IsBusy(person) || run.World.IsWorkingMarketShift(person)) return null;
            if (!rice) home = FamilyDoor(person);
            foreach (var venue in ResidentVenues(person, rice: false))
                if (venue != "tavern" && !venues.Contains(venue)) venues.Add(venue);
        }
        else if (!rice) return null;

        // A real destination can be across town, beyond a casual walk.
        return ResidentDoorRoute(npc, home, venues, nearby: false);
    }
}
