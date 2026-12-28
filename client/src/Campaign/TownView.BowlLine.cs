using Godot;
using Hanul.Sim.Campaign;

namespace Hanul.Client.Campaign;

public partial class TownView
{
    // A shared meal releases two dishes for the neighbourhood. The kitchen
    // uses the existing town walkers, even after the regular stalls close.
    // No sale or simulation command is issued by the rendering clock.
    private readonly List<BowlRoute> _bowlLine = new(2);
    private float _bowlRetry, _bowlTime;
    private const float PassTime = 2.2f;
    private BowlRoute? _passing;
    private readonly Vector2?[] _doorBowls = new Vector2?[3];

    private bool ServingBowls(Npc guest) => CarriesDishes(guest)
        && guest.Path.Count == 0 && _hostTrip?.Venue is "market" or "temple" or "office" or "school"
        && _run?.LastHostStop is { } stop && stop.Day == _run.World.Day
        && stop.Region == _region && stop.Layout == _signature && stop.Person == guest.Id;

    private int BowlsGiven(Npc guest) => !ServingBowls(guest) ? 0
        : _run!.LastHostStop!.SecondBowl != null ? 2 : _run.LastHostStop.FirstBowl != null ? 1 : 0;

    private float BowlPassing(Npc guest) => _passing != null && ServingBowls(guest)
        ? Mathf.Clamp(_bowlTime / PassTime, 0f, 1f) : -1f;

    private Npc? BowlReceiver(Npc guest) => ServingBowls(guest) ? _passing?.Walker : null;

    private BowlRoute? Collecting(Npc npc)
    {
        foreach (var route in _bowlLine)
            if (route.Walker == npc) return route;
        return null;
    }

    private bool HasWarmBowl(Npc npc) => Collecting(npc) is { } route && npc.Path == route.Back;

    private int _bowlDay = -1;

    // The server can be called away by a shift after a handoff.
    private void ResetBowlLine(bool keepDelivered = false)
    {
        for (int i = _bowlLine.Count - 1; i >= 0; --i)
        {
            var route = _bowlLine[i];
            if (keepDelivered && route.Walker.Path == route.Back) continue;
            CancelBowlRoute(i);
        }
        _passing = null;
        _bowlTime = _bowlRetry = 0f;
        if (keepDelivered) return;
        _bowlDay = -1;
        ClearSills();
    }

    private void CancelBowlRoute(int i)
    {
        var route = _bowlLine[i];
        RestoreDroppedBowl(route);
        if (_passing == route) _passing = null;
        if (route.Walker.Path == route.Outward || route.Walker.Path == route.Back)
        {
            route.Walker.Path.Clear();
            route.Walker.Wait = 0f;
        }
        _bowlLine.RemoveAt(i);
    }

    // Restore only actual residential doors on this layout. A receipt saves
    // the destination, as for the guide. Never replay a completed handoff.
    private void PlaceDoorBowl(BowlHome? home, int index)
    {
        if (home is not { } at) return;
        var tile = new Vector2I(at.X, at.Y);
        if (_plan == null || !HomeDoors().Contains(tile)) return;
        var place = _placed.Find(p => p.Door is { } d && d.X == at.X && d.Y == at.Y);
        if (place == null || _townDoors.Contains(place)) return;
        _bowlDay = _run!.World.Day;
        var feet = TileCentre(tile);
        var ledge = feet + DoorOutward(place) * 4f;
        _doorBowls[index] = OpenHostLane(feet, ledge, true) ? ledge : feet;
    }

    private void StepBowlLine(float delta)
    {
        if (_bowlDay >= 0 && _bowlDay != _run!.World.Day)
        {
            ResetBowlLine(keepDelivered: true);
            _bowlDay = _run.World.Day;
        }
        StepBowlReturns();
        for (int i = _bowlLine.Count - 1; i >= 0; i--)
        {
            var route = _bowlLine[i];
            var npc = route.Walker;
            if ((npc.Path == route.Outward && !DueAtWork(npc) || npc.Path == route.Back)
                && !npc.Indoors && _npcs.Contains(npc) && !npc.PaidMarketShift && OnOrdinaryRoute(npc)) continue;
            CancelBowlRoute(i);
        }

        if (_hostTrip is not { Returning: true, Walker: var guest } || !ServingBowls(guest)) return;
        _bowlDay = _run!.World.Day;
        int count = BowlsGiven(guest);
        if (count >= 2) return;
        BowlRoute? front = null;
        int waiting = 0;
        foreach (var route in _bowlLine)
            if (route.ReturnSlot < 0 && route.Walker.Path == route.Outward)
            {
                front ??= route;
                waiting++;
            }

        if (waiting + count < 2 && _time >= _bowlRetry)
        {
            var next = FindBowlRoute(guest, front);
            _bowlRetry = _time + (next == null ? 5f : .8f);
            if (next != null)
            {
                var person = next.Walker;
                if (person.Indoors) person.Position = TileCentre(next.Origin);
                person.Indoors = person.Homeward = false;
                person.Jitter = Vector2.Zero;
                person.Wait = 0f;
                person.Path = next.Outward;
                _bowlLine.Add(next);
            }
        }

        if (front == null || front.Outward.Count > 0 || front.Walker == _pendingNpc || guest == _pendingNpc) return;
        var walker = front.Walker;
        if (TileOf(walker.Position) != front.Stand)
        {
            _bowlLine.Remove(front);
            if (_passing == front) _passing = null;
            return;
        }
        // Leave room for the first household to turn before the next
        // person advances. Use the same stone on the return leg.
        if (front.Front is { } ahead)
        {
            if (!FreeStreetStop(guest, ahead)) return;
            int slot = _bowlLine.IndexOf(front);
            front.Back.Insert(0, front.Stand);
            front.Outward.Add(ahead);
            _bowlLine[slot] = front with { Stand = ahead, Front = null };
            return;
        }
        walker.FaceAlong(guest.Position - walker.Position);
        guest.FaceAlong(walker.Position - guest.Position);
        if (_passing != front)
        {
            _passing = front;
            _bowlTime = 0f;
        }
        if ((_bowlTime += delta) < PassTime) return;

        var stop = _run!.LastHostStop!;
        var home = new BowlHome(front.Home.X, front.Home.Y);
        _run.LastHostStop = count == 0 ? stop with { FirstBowl = home } : stop with { SecondBowl = home };
        RememberBowl(front, count);
        _passing = null;
        walker.Path = front.Back;
        walker.Wait = 1.5f;
    }

    private void WalkForBowl(BowlRoute route, float delta, bool dark)
    {
        var npc = route.Walker;
        if (!AcceptsWorldInput || InnOpen || Chatting || Building || _pendingNpc == npc || _exitCrossing.Resident == npc) return;
        if (npc.Wait > 0f) { npc.Wait -= delta; return; }
        if (npc.Path.Count > 0)
        {
            WalkNpcRoute(npc, NpcSpeed * delta);
            if (npc.Path.Count == 0 && npc.Path == route.Back)
            {
                npc.Wait = route.ReturnSlot >= 0 ? ReturnPause : 1.2f;
                if (route.ReturnSlot >= 0 && _stackFeet is { } ledge) npc.FaceAlong(ledge - npc.Position);
            }
            return;
        }
        if (npc.Path != route.Back)
        {
            if (route.ReturnSlot >= 0) { LiftBowl(route); return; }
            if (_hostTrip is { } visit) npc.FaceAlong(visit.Walker.Position - npc.Position);
            return;
        }
        _bowlLine.Remove(route);
        if (TileOf(npc.Position) != route.Home) { RestoreDroppedBowl(route); return; }
        if (route.ReturnSlot >= 0)
        {
            FinishBowlReturn(route);
            return;
        }
        if (_run?.BowlRound is not { } stop) return;
        var home = new BowlHome(route.Home.X, route.Home.Y);
        PlaceDoorBowl(home, stop.First.Home == home ? 0 : 1);
        if (dark) npc.Indoors = npc.Homeward = true;
        else npc.Wait = 2f;
    }

    private Npc? BowlCarrier
    {
        get
        {
            // Prefer the more recent departure when both are in sight.
            for (int i = _bowlLine.Count - 1; i >= 0; --i)
            {
                var npc = _bowlLine[i].Walker;
                if (HasWarmBowl(npc) && npc.Position.DistanceSquaredTo(_hero) < 88 * 88
                    && CanFollowResident(npc) && new Rect2(6, 27, Width - 12, Height - 40).HasPoint(ToView(npc.Position)))
                    return npc;
            }
            return null;
        }
    }

    private bool FollowBowlAt(Vector2 pointer)
    {
        if (WalkToBowlStack(pointer)) return true;
        if (_warmBowls.Count == 0 || Building) return false;
        if (!Inside) return NpcAtView(pointer, direct: true) is { } npc && WarmBowlAt(npc, pointer) && TryFollowResident(npc);
        if (!TryWindowResident(pointer, out var person) || !HasWarmBowl(person)
            || !WindowBowlAt(person, pointer, out _)) return false;
        ClearWalk();
        if (WalkDownSteps()) _exitCrossing = new DoorTurn(0, Resident: person, Accompany: true);
        return true;
    }
}
