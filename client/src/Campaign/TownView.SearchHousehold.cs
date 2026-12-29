using Godot;
using Hanul.Sim.Campaign;

namespace Hanul.Client.Campaign;

public partial class TownView
{
    // Locals are identified by their household slot, never by the shared -1
    // used for anonymous passers-by. Do not pull the cook off a supper visit.
    private Npc? FindSearchHand(SearchNeighbour hand) =>
        _npcs.Find(n => n.Householder && n.Serial == hand.Serial && n.Look == hand.Look);

    private bool FreeToSearch(Npc npc) => npc.Householder && FreeForLocalLead(npc)
        && npc != _rice?.Neighbour && SearchDutyFree(npc);

    private string? StreetCostume(Npc npc) =>
        npc.Householder && (InWatch(npc) && !CarryGrain
            || _searchShift is { Working: false } shift && shift.Person == npc) ? null : npc.CostumeTrade;

    // Put recovered things in familiar hands. A scholar takes the roll to
    // the office, a merchant tends the stall, a family keeps the fire lit.
    private List<string> SearchPosts(Npc npc)
    {
        List<string> stops = ["tavern", "market", "office", "temple", "school"];
        string first = TradeOf(npc) switch
        {
            "merchant" or "porter" => "market",
            "scholar" => "office",
            "monk" => "temple",
            "elder" => "school",
            _ => "tavern",
        };
        stops.Remove(first);
        stops.Insert(0, first);
        return stops;
    }

    // A finished household watch remembers the bearer, not a lot number.
    // Rank the same usable doors on both visits, never by the hero's saved
    // room or the new position rolled for this resident on the street.
    private Placed? HouseholdSearchDoor(List<string> venues)
    {
        if (_plan is not { } plan) return null;
        var from = _landGate?.Arch ?? new Vector2I(plan.CenterX, plan.CenterY);
        var gate = TileCentre(from);
        foreach (var door in _townDoors.Where(p => p.Venue is { } v && venues.Contains(v))
            .OrderBy(p => venues.IndexOf(p.Venue!))
            .ThenBy(p => gate.DistanceSquaredTo(VenueDoor(p)))
            .ThenBy(p => p.Lot?.Id))
        {
            var sill = VenueDoor(door);
            if (!Doorsteps(door).Any(tile => IsLocalStop(tile) && StallShoulder(tile)
                && ClearPost(TileCentre(tile)) && FindNearbyDoor(TileCentre(tile)) == null
                && OpenHostLane(TileCentre(tile), sill, stayInside: true))) continue;
            if (from == TileOf(sill) || FolkPath(from, TileOf(sill)) != null) return door;
        }
        return null;
    }

    private void RestoreSearchWork(CampaignRun run)
    {
        if (!run.SearchWatchFinished(_region) || run.SearchHousehold(_region) is not { } hand
            || FindSearchHand(hand) is not { } npc || !CanWaitForVisitor(npc) || BusyAtStop(npc)
            || !CanLendHand(npc)) return;
        if (HouseholdSearchDoor(SearchPosts(npc)) is { } door && VisitingWorker(door) == null)
            BeginWorkVisit(door, npc, resumed: true);
    }
}
