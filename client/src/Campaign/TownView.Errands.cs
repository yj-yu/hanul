using Godot;

namespace Hanul.Client.Campaign;

public partial class TownView
{
    // Town walkers carry their own baskets. Finishing an errand never books
    // a sale, consumes town stock or grants the player anything.
    private sealed record BasketTrip(Vector2I Door, List<Vector2I> Route);

    private bool HasBasket(Npc npc) => npc.Trip != null || InStallQueue(npc);

    private void LeaveStall(StallShopper shopper)
    {
        var npc = shopper.Person;
        Vector2I from = TileOf(npc.Position);
        Vector2I destination = DueAtWork(npc) ? npc.Work!.Value : npc.Home ?? shopper.Origin;
        var path = FolkPath(from, destination);
        if (path == null && destination != shopper.Origin)
        {
            destination = shopper.Origin;
            path = FolkPath(from, destination);
        }
        if (path == null) return;
        npc.Trip = new BasketTrip(destination, path);
        npc.Path = path;
        npc.Wait = .35f;
        npc.Jitter = Vector2.Zero;
    }

    // Only the usual townsfolk use this clock. Scripted meetings, travellers,
    // named workers and the watch retain their own movement and triggers.
    private bool StepOrdinaryFolk(Npc npc, float delta, bool dark)
    {
        if (npc.Id >= 0 || npc == _searchShift?.Person || npc.Role != NpcRole.Folk || npc.PaidMarketShift || !OnOrdinaryRoute(npc))
            return false;
        // The last porter is still on the job at night. The street and the
        // view from indoors must not send them home between the two doors.
        if (npc == _rice?.Neighbour) return true;
        if (Collecting(npc) is { } route)
        {
            WalkForBowl(route, delta, dark);
            return true;
        }
        if (_hostTrip is { Rice: true } delivery && delivery.Walker == npc && delivery.Path == npc.Path)
        {
            if (!AcceptsWorldInput || npc == _chatNpc || npc == TableGuest) return true;
            if (npc.Wait > 0f) npc.Wait -= delta;
            else if (npc.Path.Count > 0)
            {
                WalkNpcRoute(npc, NpcSpeed * delta);
                if (npc.Path.Count == 0) RestAfterWalk(npc);
            }
            return true;
        }
        if (npc == _chatNpc) return true;
        if (npc == _approachingLead?.Speaker && DueAtWork(npc)) ClearWalk();
        if (npc == _approachingLead?.Speaker || npc == _exitCrossing.Resident && CanWaitForVisitor(npc))
        {
            npc.FaceAlong((Inside ? _streetHero : _hero) - npc.Position);
            return true;
        }
        if (npc.Trip is { } trip && npc.Path != trip.Route)
            npc.Trip = null;
        if (!HasBasket(npc))
        {
            StepFolkRoutine(npc, delta, dark);
            return true;
        }

        if (npc.Wait > 0f)
        {
            npc.Wait -= delta;
            return true;
        }
        if (npc.Path.Count > 0) WalkNpcRoute(npc, NpcSpeed * delta);
        // Complete a basket trip on the very step that reached the door,
        // before a following hero looks for the worker on the next frame.
        if (npc.Path.Count == 0 && npc.Trip is { } journey)
        {
            var here = TileOf(npc.Position);
            // A new duty can interrupt the remaining waypoints. Resume from
            // the actual stopping place, never jump directly to the door.
            if (here != journey.Door && FolkPath(here, journey.Door) is { } resumed)
            {
                npc.Path.AddRange(resumed);
            }
            else
            {
                npc.Trip = null;
                if (here == npc.Work && DueAtWork(npc)) StartStint(npc);
                else if (here == npc.Home && dark) npc.Indoors = npc.Homeward = true;
                else npc.Wait = 2f;
            }
        }
        return true;
    }
}
