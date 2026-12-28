using Godot;

namespace Hanul.Client.Campaign;

public partial class TownView
{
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
