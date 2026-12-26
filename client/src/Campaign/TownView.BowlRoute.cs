using Godot;

namespace Hanul.Client.Campaign;

public partial class TownView
{
    private sealed record BowlRoute(Npc Walker, Vector2I Stand, Vector2I Home,
        List<Vector2I> Outward, List<Vector2I> Back, Vector2I Origin, Vector2I? Front = null, int ReturnSlot = -1);

    // Night leaves Homeward set even after the resident has gone inside.
    // Only someone already home can come out again. Leave ongoing walks home alone.
    private bool FreeForBowl(Npc npc, bool returning = false) =>
        npc is { Id: < 0, Role: NpcRole.Folk, Householder: true, Dining: false, AtWork: false, PaidMarketShift: false }
        && (npc.Indoors ? npc.Homeward && (returning || Daylight.IsNight(Hour)) && npc.Path.Count == 0 : !npc.Homeward)
        && !DueAtWork(npc) && OnOrdinaryRoute(npc) && !BusyAtStop(npc) && !WaitingForDeliveryTalk(npc)
        && Collecting(npc) == null && npc != _rice?.Neighbour && npc != _hostTrip?.Walker && npc != TableGuest
        && npc != _lastVisitor && npc != _caller?.Speaker && npc != _doorWorker && npc != _followedWorker
        && npc != _callingHand && npc.SaidFor <= 0f;

    // Plan both legs before interrupting anyone. The second place is one
    // step behind the first, leaving the first resident's way home open.
    private BowlRoute? FindBowlRoute(Npc guest, BowlRoute? first)
    {
        if (_plan is not { } plan || _run is not { } run || Building || guest.Indoors
            || run.LastHostStop?.SecondBowl != null) return null;
        var counter = TileOf(guest.Position);
        var ahead = first?.Stand ?? counter;
        var foreground = _spatialDetails == null ? Vector2.Down
            : TownSpatialView.ArrivalForeground(plan, Tile, run.World.RegionData(_region).Terrain, _region);
        var stands = new List<(Vector2I Tile, int Cost)>(8);
        for (int y = -1; y <= 1; y++)
        for (int x = -1; x <= 1; x++)
        {
            var offset = new Vector2I(x, y);
            var stand = ahead + offset;
            if (stand == ahead || stand == first?.Home
                || first != null && (((Vector2)offset).Dot(ahead - counter) <= 0 || (stand - counter).LengthSquared() > 5
                    || first.Outward.Contains(stand) || first.Back.Contains(stand)
                    || !OpenHostLane(TileCentre(ahead), TileCentre(stand), true))
                || !FreeStreetStop(guest, stand) || !ClearForResident(guest, stand)
                || !OpenHostLane(guest.Position, TileCentre(stand), true)) continue;
            // Prefer faces separated across the street, in front of the eaves.
            int cost = (Mathf.Abs(((Vector2)offset).Cross(foreground)) < .5f ? 4 : 0)
                + (offset.LengthSquared() > 1 ? 2 : 0) + Cover(stand);
            stands.Add((stand, cost));
        }
        if (stands.Count == 0) return null;

        // Home assignments can predate a rebuild. Keep the player's door
        // and public entrances free even where two buildings share a sill.
        var homes = HomeDoors().ToHashSet();
        foreach (var place in _townDoors)
            if (place.Door is { } door) homes.Remove(new Vector2I(door.X, door.Y));
        if (first != null) homes.Remove(first.Home);
        if (run.LastHostStop?.FirstBowl is { } served) homes.Remove(new Vector2I(served.X, served.Y));
        BowlRoute? best = null;
        int bestCost = int.MaxValue;
        foreach (var npc in _npcs)
        {
            if (npc == guest || npc == first?.Walker || npc.Home is not { } home
                || !homes.Contains(home) || !IsLocalStop(home) || Reserved(home) || !FreeForBowl(npc)) continue;
            var origin = npc.Indoors ? home : TileOf(npc.Position);
            if (!IsLocalStop(origin) || Reserved(origin) || origin == first?.Origin) continue;
            if (npc.Indoors && ((Inside ? _streetHero : _hero).DistanceTo(TileCentre(home)) < MeetingGap
                || _npcs.Exists(n => !n.Indoors && n.Position.DistanceTo(TileCentre(home)) < 12f))) continue;
            int cover = Cover(home);
            foreach (var (stand, penalty) in stands)
            {
                // A short approach matters most. Skip searches that cannot
                // improve on the best walk even on an empty street.
                int cost = penalty + cover;
                int minimumBack = StepsTo(stand, home);
                if (stand == origin || stand == home || cost + 2 * StepsTo(origin, stand) + minimumBack >= bestCost
                    || Leg(origin, stand) is not { } outward || cost + 2 * outward.Count + minimumBack >= bestCost
                    || Leg(stand, home) is not { } back) continue;
                if (!npc.Indoors && !OpenHostLane(npc.Position, TileCentre(outward[0]), true))
                    outward.Insert(0, origin);
                cost += 2 * outward.Count + back.Count;
                if (cost >= bestCost) continue;
                best = new BowlRoute(npc, stand, home, outward, back, origin, first?.Stand);
                bestCost = cost;
            }
        }
        return best;

        static int StepsTo(Vector2I a, Vector2I b) => Math.Abs(a.X - b.X) + Math.Abs(a.Y - b.Y);

        int Cover(Vector2I tile)
        {
            for (int i = 1; i <= 4; i++)
            {
                var probe = TileOf(TileCentre(tile) + foreground * (i * Tile / 2f));
                if (plan.InBounds(probe.X, probe.Y) && _blocked[Index(probe)]) return 5 - i;
            }
            return 0;
        }

        bool Reserved(Vector2I tile) => tile == counter || tile == first?.Stand
            || _deliveryAt is { } cart && TileOf(cart) == tile;

        List<Vector2I>? Leg(Vector2I from, Vector2I to)
        {
            var path = PathTo(from, to, avoid: Index(counter), local: true);
            bool usable = path.Count > 0 && !path.Exists(Reserved);
            if (usable && path.Count <= StepsTo(from, to) + 4) return path;
            var shortcut = PathTo(from, to, streetsOnly: false, avoid: Index(ahead), local: true);
            if (shortcut.Count > 0 && !shortcut.Exists(Reserved) && (!usable || shortcut.Count < path.Count))
                return shortcut;
            return usable ? path : null;
        }
    }
}
