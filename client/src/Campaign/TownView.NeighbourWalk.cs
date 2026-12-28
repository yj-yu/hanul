using Godot;

namespace Hanul.Client.Campaign;

public partial class TownView
{
    private Placed? PickNeighbour(TownSpatialView room, Vector2 pointer)
    {
        if (!_roomPresented || _inside is not { Lot: { } origin, Door: not null } current
            || !AcceptsWorldInput || InnOpen || Building || Chatting || _settled.HasValue
            || TownActionBounds()?.HasPoint(pointer) == true
            || room.RoomLotAt(pointer) is not { } id || id == origin.Id) return null;

        // The touch areas for words, hands and tools extend beyond the
        // visible pixels of their owners. Keep those actions available.
        if (KeeperAtPointer(pointer) != null || _roomPartner is { } partner && OverKeeper(pointer, partner.Feet)
            || CanVisitLoad(pointer) || BasketAt(pointer) != null || TablePointer(pointer, click: false)
            || AtHallOrder(pointer) || RoomHandAt(pointer) != null || !_townDoors.Contains(current)) return null;

        foreach (Placed destination in _townDoors)
            if (destination.Lot?.Id == id && CanEnterNeighbour(destination)) return destination;
        return null;
    }

    // Use the same tie-break as Arrive when two doorsteps coincide.
    private bool CanEnterNeighbour(Placed place) => place.Door is { } door
        && _plan?.InBounds(door.X, door.Y) == true && !HeroBlocked(TileCentre(door))
        && (place.Venue != null || place == _homeDoor && HeroHasHomeHere())
        && FindNearbyDoor(TileCentre(door)) == place;

    // Keep no independent pending command. ClearWalk cancels the turn,
    // and a rebuilt town replaces the old Placed objects even for reused IDs.
    private Placed? NeighbourTarget => Inside && _exitCrossing.Neighbour is { } destination
        && CanEnterNeighbour(destination) ? destination : null;

    // Preserve the stop action up to a house or shop door as well. Going
    // there does not implicitly ask to speak to its keeper.
    private Placed? _streetNeighbour;

    private void WalkToNeighbour(Placed destination)
    {
        if (!CanOpenTownGuide) return;
        if (!CanEnterNeighbour(destination) || !TryGuidedDoor(destination, useFoodStall: false))
        {
            ReportGuideWalkFailure();
            return;
        }
        // Only this uninterrupted approach leads to the counter. A detour
        // can retain the street route but never the invitation to talk.
        _streetNeighbour = destination;
        _meetOnArrival = destination.Venue == "tavern";
    }
}
