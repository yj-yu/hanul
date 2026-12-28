using Godot;
using Hanul.Sim.Campaign;

namespace Hanul.Client.Campaign;

public partial class TownView
{
    // OpenStreet only, after appointments and deliveries have claimed their
    // people and before RestoreLocalFeet checks room occupancy.
    private void RestoreWorkingHands(SavedLocalStep? resume, Placed? savedRoom)
    {
        if (!_arrivalPending || Inside || _run is not { } run || _plan == null
            || resume != null && resume.Layout != _signature) return;

        Vector2I? savedDoor = null;
        Vector2? savedFeet = null;
        if (resume is { Scene: SavedLocalScene.Room } && savedRoom is { Door: { } door, Venue: { } venue }
            && WorkAisles.TryGetValue(venue, out var roomAisles))
        {
            savedDoor = new Vector2I(door.X, door.Y);
            savedFeet = new Vector2(resume.X16, resume.Y16) / 16f;
            // A returned bowl can put a worker at the bench before nine.
            // Keep that appointment, but leave the saved floor space clear.
            foreach (var worker in _npcs)
            {
                if (!worker.AtWork || worker.Work != savedDoor || worker.Trade != venue
                    || savedFeet.Value.DistanceSquaredTo(roomAisles[worker.WorkPost].Steps[^1]) >= 64f) continue;
                int next = ClearWorkPost(savedDoor.Value, roomAisles, savedFeet);
                if (next >= 0) worker.WorkPost = next;
            }
        }

        int start = Hour switch { >= 9f and < 12f => 9, >= 13f and < 17f => 13, _ => -1 };
        if (start < 0) return;
        // Use the same local minutes as ResumeShiftWalk, irrespective of how
        // quickly the calendar ran while the hero was out of town.
        int ticks = run.World.Tick % CampaignWorld.TicksPerDay - start * CampaignWorld.TicksPerHour;
        float elapsed = ticks * (60f / CampaignWorld.TicksPerHour);
        if (elapsed <= 0f) return;

        var search = run.SearchHousehold(_region);
        var bowls = ReturningRound();
        var first = bowls?.First is { Returned: false } one ? FindBearer(one) : null;
        var second = bowls?.Second is { Returned: false } two ? FindBearer(two) : null;
        // Hold the existing assignments. Among ordinary workers give a
        // familiar face first choice, even in a displaced household slot.
        for (int pass = run.SharedBreaks.Count == 0 ? 1 : 0; pass < 2; pass++)
        foreach (var npc in _npcs)
        {
            if (npc is not { Id: -1, Householder: true, Work: { } work, Trade: { } trade,
                Path.Count: 0, AfterWorkRoute: null, OpeningDay: < 0 }
                || !CanCommute(npc) || BusyAtStop(npc) || WaitingForDeliveryTalk(npc)
                || npc == RememberedWalker || npc == _innBreak?.Person || npc == _searchShift?.Person
                || npc == _hostTrip?.Walker || npc == _rice?.Neighbour || npc == TableGuest
                || npc.Serial == search?.Serial || npc == first || npc == second
                || !WorkAisles.TryGetValue(trade, out var aisles) || HouseholdTrade(new(work.X, work.Y)) != trade)
                continue;

            var meal = KnownHand(npc);
            if ((meal != null) != (pass == 0)) continue;
            int post = ClearWorkPost(work, aisles, work == savedDoor ? savedFeet : null);
            if (post < 0) continue;

            // Only today's guest left this inn. A town with no homes has
            // no better starting point than the worker's own street tile.
            var from = meal != null && meal.Tick / CampaignWorld.TicksPerDay == run.World.Day && start == 13
                ? new Vector2I(meal.Inn.X, meal.Inn.Y) : npc.Home ?? TileOf(npc.Position);
            if (!IsLocalStep(from)) continue;
            float inside = elapsed - npc.Wait;
            if (from != work)
            {
                int minimum = Math.Abs(work.X - from.X) + Math.Abs(work.Y - from.Y);
                if (inside < minimum * Tile / NpcSpeed + aisles[post].WalkSeconds
                    || FolkPath(from, work) is not { } path) continue;
                inside -= path.Count * Tile / NpcSpeed;
            }
            if (inside < aisles[post].WalkSeconds) continue;

            npc.Position = TileCentre(work);
            npc.Wait = 0f;
            npc.Jitter = Vector2.Zero;
            OccupyWorkPost(npc, post);
            npc.StintLength += inside;
        }
    }

    // Instant restoration needs an empty bench. A later live arrival can
    // share a crowded bench as before, but never the hero's standing spot.
    private int ClearWorkPost(Vector2I door, WorkAisle[] aisles, Vector2? avoid, bool share = false)
    {
        Span<int> used = stackalloc int[WorkPostCount];
        used.Clear();
        foreach (var worker in _npcs)
            if (worker.AtWork && worker.Work == door) used[worker.WorkPost]++;
        int best = -1;
        for (int post = 0; post < aisles.Length; post++)
        {
            if (avoid?.DistanceSquaredTo(aisles[post].Steps[^1]) < 64f) continue;
            if (used[post] == 0) return post;
            if (share && (best < 0 || used[post] < used[best])) best = post;
        }
        return best;
    }
}
