using Godot;
using Hanul.Sim.Campaign;

namespace Hanul.Client.Campaign;

public partial class TownView
{
    // Keep the street actor's world position and job intact. Only the cutaway
    // walks from that actor's projected feet, up the treads and into the aisle.
    private Npc? TableGuest { get; set; }
    private bool TableSeated { get; set; }
    private bool LeavingTable { get; set; }
    private PatrolWalk? _tableWalk;
    private SavedHostStop? _seatedVisit;
    private const float TableWalkSpeed = 36f;
    private static Vector2 TableSeat => new(166f, RoomWall + 119f);
    private Vector2 TableHeading => TableSeated ? Vector2.Left
        : _tableWalk is { Travel: > 0 } walk ? walk.Heading.Normalized() : Vector2.Up;
    private float TableWalked => _tableWalk?.Travel ?? 0f;
    private bool TableMoving => !TableSeated && _tableWalk is { Stride: > 0 };

    private Vector2 TableFeet
    {
        get
        {
            if (TableSeated) return TableSeat;
            if (_tableWalk != null) return _tableWalk.Feet;
            // Lanes are built after Furnish, when the first frame is presented.
            if (TableGuest is { } npc && _roomPresented && TryMarketPoint(npc.Position, out var feet))
                return feet;
            return RoomExitPoint;
        }
    }

    private void EndTableWalk()
    {
        ResetBench();
        TableGuest = null;
        TableSeated = false;
        LeavingTable = false;
        _tableWalk = null;
    }

    // The watch can be entirely local. Only the actual recipient can
    // take a seat, never another passerby with the same anonymous id.
    private bool AtTableToday(Npc guest) => guest.Id >= 0 ? ResidentStillHere(guest)
        : _hostTrip is { Rice: true, Walker: var porter } && guest == porter
            && _run?.RecentRiceHandoff(_region) is { Receiver: -1 } handoff
            && handoff.Day == _run.World.Day && _npcs.Contains(guest);

    private void BeginTableWalk()
    {
        EndTableWalk();
        // Reopening the door during a descent must not reseat the guest.
        if (_inside?.Venue != "tavern" || _hostTrip?.NextStop is not null || AtOurDoor is not { } guest
            || _run?.LastHostStop is not { } visit || visit.Person != guest.Id
            || visit.Day != _run.World.Day || !AtTableToday(guest)) return;

        TableGuest = guest;
        // The room is furnished afresh on each visit. Don't put a background
        // patron back on top of the player when their guest steps outside.
        _patrons.RemoveAll(static patron => patron.Feet == GuestBench);
        // The same stop survives leaving the building. A new stop, even for
        // this person, gets its own arrival. Shared meals also survive a load.
        TableSeated = ReferenceEquals(visit, _seatedVisit) || SharedTableToday(guest);
    }

    private PatrolWalk TableRoute(Npc guest, bool leaving)
    {
        // Leave the centre of the treads to the player. Pick the other side
        // once, so stopping or turning on the stairs can't stall the guest.
        var sill = RoomExitPoint;
        if (leaving) sill.X += _steppingIn || _hero.X > sill.X ? -10f : 10f;
        var aisle = sill + new Vector2(leaving ? 0f : 2f, -13f);
        // Turn on the actual cross street. The flat room ends at the sill.
        return new PatrolWalk(_roomPresented && TryMarketPoint(guest.Position, out var street) && street.Y > RoomHeight
            ? [street, new Vector2(sill.X, street.Y), sill, aisle, TableSeat]
            : [sill, aisle, TableSeat]);
    }

    private bool WalkOutFromTable(Npc guest, float delta)
    {
        if (_inside?.Venue != "tavern" || TableGuest != guest) return true;
        if (!LeavingTable)
        {
            if (_spatialDetails != null && !_roomPresented) return false;
            if (_walkingToBench == guest) ClearWalk();
            ResetBench();
            LeavingTable = true;
            TableSeated = false;
            // A restored meal has no incoming walk. Project this same
            // visitor's street position again before retracing the route.
            _tableWalk = TableRoute(guest, leaving: true);
            _tableWalk.Segment = _tableWalk.Points.Length - 1;
            _tableWalk.Feet = TableSeat;
        }

        var walk = _tableWalk!;
        walk.Step(-TableWalkSpeed * delta);
        if (walk.Segment > 0 || walk.Along > .001f) return false;
        EndTableWalk();
        return true;
    }

    private void StepTableWalk(float delta)
    {
        if (_inside?.Venue != "tavern") return;
        // The resident may have been behind us on the street when we entered.
        if (TableGuest != AtOurDoor) BeginTableWalk();
        if (TableGuest == null) return;
        if (_run?.LastHostStop is not { } visit || visit.Day != _run.World.Day
            || visit.Person != TableGuest.Id || TableGuest.PaidMarketShift)
        {
            EndTableWalk();
            return;
        }
        if (LeavingTable || TableSeated || (_spatialDetails != null && !_roomPresented)) return;
        var walk = _tableWalk ??= TableRoute(TableGuest, leaving: false);
        walk.Stride = 0;
        float remaining = TableWalkSpeed * delta;
        while (remaining > .001f && walk.Segment + 1 < walk.Points.Length)
        {
            // Yield on the stairs when the player turns back. Substeps avoid
            // slipping past the player on a long frame or a corner.
            float stride = Mathf.Min(remaining, 2f);
            var next = walk.Feet.MoveToward(walk.Points[walk.Segment + 1], stride);
            float gap = next.DistanceSquaredTo(_hero);
            // The automatic entry can stop two pixels short of the aisle
            // mark, twelve pixels to the right of the guest's stool.
            if (gap < 9f * 9f && gap < walk.Feet.DistanceSquaredTo(_hero)) break;
            walk.Step(stride);
            remaining -= stride;
        }
        if (walk.Segment + 1 < walk.Points.Length) return;
        TableSeated = true;
        _seatedVisit = visit;
    }
}
