using Godot;
using Hanul.Sim.Campaign;

namespace Hanul.Client.Campaign;

public partial class TownView
{
    // Only the town's incidental walkers come here. Their normal street movement,
    // meetings and conversations still run in MoveNpcs. Nobody buys on their behalf.
    private sealed record StallShopper(Npc Person, Vector2I Origin, Vector2I Stand, List<Vector2I> Route)
    {
        public bool Waiting { get; set; }
    }

    private readonly List<StallShopper> _stallShoppers = new(4);
    private Vector2? _queueStall;
    private bool _queueShortage;
    private float _nextShopper;

    private void ResetStallQueue()
    {
        _stallShoppers.Clear();
        _queueStall = null;
        _nextShopper = 0f;
    }

    private bool CanBrowseStall(Npc npc) =>
        npc is { Id: < 0, Role: NpcRole.Folk, AtWork: false, OnNewsRoute: false }
        && Collecting(npc) == null && npc != _rice?.Neighbour && npc != _hostTrip?.Walker && npc.Trip == null && npc != _caller?.Speaker && npc != _approachingLead?.Speaker && npc != _chatNpc
        && npc != _pendingNpc && npc != _exitCrossing.Resident && !RestingAfterWork(npc) && !RestingOnPorch(npc) && CanGiveLocalLead(npc);

    private bool InStallQueue(Npc npc)
    {
        foreach (StallShopper shopper in _stallShoppers)
            if (shopper.Person == npc) return true;
        return false;
    }

    private void UpdateStallQueue(Vector2? stall, bool shortage, float delta)
    {
        if (Building || (stall != null && Daylight.IsNight(Hour))) stall = null;
        bool changed = stall != _queueStall || shortage != _queueShortage;
        if (changed)
        {
            _queueStall = stall;
            _queueShortage = shortage;
            _nextShopper = _stallShoppers.Count > 0 && !shortage ? 3f : 0f;
        }

        for (int i = _stallShoppers.Count - 1; i >= 0; --i)
        {
            StallShopper shopper = _stallShoppers[i];
            Npc person = shopper.Person;
            // Another activity can take the walker or replace the route at any time.
            if (person.Path == shopper.Route && (person == _pendingNpc || person == _chatNpc
                || person == _exitCrossing.Resident)) continue;
            if (person.Path != shopper.Route || !CanBrowseStall(person))
            {
                _stallShoppers.RemoveAt(i);
                continue;
            }
            if (changed || stall == null || (DueAtWork(person) && !shopper.Waiting && Hour >= 10f))
            {
                person.Path.Clear();
                person.Wait = i * 0.25f;
                _stallShoppers.RemoveAt(i);
                continue;
            }
            if (person.Path.Count != 0) continue;
            var here = TileOf(person.Position);
            if (!shopper.Waiting && here != shopper.Stand && FolkPath(here, shopper.Stand) is { } resumed)
            {
                person.Path.AddRange(resumed);
                continue;
            }
            if (here != shopper.Stand || (shopper.Waiting && person.Wait <= 0f))
            {
                _stallShoppers.RemoveAt(i);
                if (shopper.Waiting && here == shopper.Stand) LeaveStall(shopper);
                _nextShopper = shortage ? 0.4f : 3f;
                continue;
            }
            if (!shopper.Waiting)
            {
                person.FaceAlong(stall!.Value - person.Position);
                person.Wait = shortage ? 14f : 2.5f;
                person.LastShopDay = _run!.World.Day;
                shopper.Waiting = true;
            }
        }

        if (stall is not { } counter || _stallShoppers.Count >= (shortage ? 4 : 1)
            || (_nextShopper -= delta) > 0f) return;

        // Choose at a natural break between walks. Keep the central approach and
        // doors clear, even where the street only has room for one or two people.
        Npc? next = null;
        float nearest = float.MaxValue;
        foreach (Npc npc in _npcs)
        {
            // Before ten a worker can stop once on the way to a shift.
            if (npc.Path.Count != 0 || npc.SaidFor > 0f || InStallQueue(npc) || !CanBrowseStall(npc)
                || npc.LastShopDay == _run!.World.Day || DueAtWork(npc) && Hour >= 10f)
                continue;
            float distance = npc.Position.DistanceSquaredTo(counter);
            if (distance >= nearest || distance < 4 * Tile * Tile) continue;
            nearest = distance;
            next = npc;
        }
        if (next == null) return;

        _nextShopper = 0.45f;
        Vector2I from = TileOf(next.Position);
        Vector2I front = TileOf(counter) + Vector2I.Down;
        ReadOnlySpan<Vector2I> places =
        [
            new(-1, 0), new(-2, 0), new(-3, 0), new(-4, 0),
            new(2, 0), new(3, 0), new(4, 0),
            new(-1, 1), new(1, 1), new(-1, 2), new(1, 2),
        ];
        foreach (Vector2I offset in places)
        {
            Vector2I stand = front + offset;
            if (!StallShoulder(stand) || _deliveryAt is { } load && TileOf(load) == stand
                || (_unloader != null || _cartPorter != null) && stand == _deliveryStand
                || stand == TileOf(Inside ? _streetHero : _hero) || FindNearbyDoor(TileCentre(stand)) != null
                || _stallShoppers.Exists(s => s.Stand == stand)
                || _bowlLine.Exists(r => r.Walker.Path == r.Outward && (r.Stand == stand || r.Front == stand))
                || _npcs.Exists(n => n.PaidMarketStand == stand || !n.Indoors && TileOf(n.Position) == stand))
                continue;
            var path = FolkPath(from, stand);
            if (path == null) continue;
            next.Jitter = Vector2.Zero;
            next.Path = path;
            _stallShoppers.Add(new StallShopper(next, from, stand, path));
            return;
        }
    }

    private bool StallShoulder(Vector2I stand)
    {
        var plan = _plan!;
        if (!plan.InBounds(stand.X, stand.Y) || _blocked[Index(stand)] || _occupancy[Index(stand)] != 0)
            return false;
        if (plan[stand.X, stand.Y] != TownTile.Open)
            return plan[stand.X, stand.Y] is TownTile.Road or TownTile.Lane or TownTile.Plaza;

        // PathTo allows the last step off the street. Keep an open exit too.
        foreach ((int dx, int dy) in Steps)
        {
            Vector2I at = stand + new Vector2I(dx, dy);
            if (plan.InBounds(at.X, at.Y) && _street[Index(at)] && !_blocked[Index(at)]) return true;
        }
        return false;
    }
}
