using Godot;
using Hanul.Sim.Content;

namespace Hanul.Client.Campaign;

public partial class TownView
{
    // One of the returning levy takes the shafts. Like the guard on the
    // road this figure represents a survivor, never a new recruit or host.
    private sealed class WatchCart(WatchCartRoad road, Vector2 depot, UnitType unit, int sacks, float start)
    {
        internal readonly WatchCartRoad Road = road;
        internal readonly Vector2 Depot = depot;
        internal readonly Npc Guard = new(-1, unit.Culture, -1);
        internal readonly ContentId Unit = unit.Id;
        internal readonly float Start = start;
        internal Vector2 Feet, Heading;
        internal float Distance, Roll, Pause, CarryTime;
        internal bool Carrying, Resting;
        internal Vector2 Aside;
        internal int Remaining = sacks;
        internal int Aboard => Remaining - (Carrying ? 1 : 0);
    }

    private WatchCart? _watchCart;

    private void PrepareWatchCart(Npc lead, int first, bool settled)
    {
        if (_watchTrail is not { Report: { Won: true, Grain: > 0 } report } trail
            || !report.Local && report.Grain < 2
            || report.Offer.Guards <= report.Losses || _run?.RallyUnits(_region).Front is not { } unit) return;
        var road = WatchCartRoad.Trace(this, trail.Route);
        if (road == null || WatchDepotSite(trail,
            spot => road.TryPark(this, spot, _rice?.Stop ?? _stallStep, _rice?.Place)) is not { } depot) return;
        // Keep the same bay on re-entry without replaying a delivery.
        trail.Bay = depot;
        if (settled && !report.Local) return;
        // The local patrol came back while we were away. Use the final
        // pose on this street with the sacks already in the depot.
        var cart = new WatchCart(road, depot, unit, settled ? 0 : report.Grain - 1, first * Tile - lead.Walked)
            { Distance = settled ? road.Length : 0, Resting = settled };
        (cart.Feet, cart.Heading, cart.Guard.Position) = road.Sample(cart.Distance);
        cart.Guard.FaceAlong(settled ? depot - cart.Guard.Position : cart.Heading);
        _watchCart = cart;
    }

    private void StepWatchCart(Npc lead, float delta)
    {
        if (_watchCart is not { Resting: false } cart || _watchTrail == null) return;
        var guard = cart.Guard;
        guard.Moving = false;
        if (_watchStopped || Inside || _watchPause > 0 && lead.Path.Count > 0 && lead.Position.DistanceTo(_hero) < 62f) return;
        Vector2 before = guard.Position;
        if (cart.Distance < cart.Road.Length)
        {
            // Measure on the file's paving, including turns. The player can
            // leave the file and the guard will still bring the cart home.
            const float file = 4 * Tile;
            float lane = Math.Max(Tile, (_watchTrail.Route.Length - 1) * Tile - file);
            float target = lead.Path.Count == 0 ? cart.Road.Length :
                Math.Clamp((cart.Start + lead.Walked - file) / lane, 0f, 1f) * cart.Road.Length;
            float limit = Math.Min(cart.Distance + 47f * delta, target);
            bool following = SharingWatchRoad(lead);
            while (cart.Distance < limit)
            {
                float next = Math.Min(limit, cart.Distance + 2f);
                var (feet, heading, hands) = cart.Road.Sample(next);
                // A curve is shorter than the square steps of the hero.
                // Yield only when closing in, so rejoining from behind works.
                float gap = hands.DistanceSquaredTo(_hero);
                if (following && gap < 15 * 15 && gap < guard.Position.DistanceSquaredTo(_hero)
                    && cart.Aside.IsZeroApprox()) break;
                Vector2 aside = PassingRoom(cart, feet, hands, heading, next, following);
                cart.Roll += TownSpatialView.WatchWheelTravel(feet + aside - cart.Feet);
                (cart.Feet, cart.Heading, guard.Position) = (feet + aside, heading, hands + aside);
                cart.Aside = aside;
                cart.Distance = next;
            }
            guard.FaceAlong(cart.Heading);
        }
        else if (_watchTrail.Settled)
        {
            // Pick up at the handles and walk the clear stretch to the stack.
            // A sack stays outstanding until it leaves the guard's hands.
            if (cart.Carrying) cart.CarryTime += delta;
            Vector2 handles = cart.Road.Sample(cart.Road.Length).Puller;
            Vector2 drop = cart.Depot.MoveToward(handles, 10f);
            Vector2 goal = cart.Carrying ? drop : handles;
            guard.Position = before.MoveToward(goal, 36f * delta);
            guard.FaceAlong(goal - before);
            if (guard.Position == goal)
            {
                guard.FaceAlong((cart.Carrying ? cart.Depot : cart.Feet) - goal);
                if (cart.Remaining == 0)
                {
                    guard.FaceAlong(cart.Depot - handles);
                    cart.Resting = true;
                }
                else if ((cart.Pause += delta) >= .36f)
                {
                    cart.Pause = 0;
                    if (cart.Carrying) cart.Remaining--;
                    cart.CarryTime = 0f;
                    cart.Carrying = !cart.Carrying;
                }
            }
        }
        guard.Moving = guard.Position != before;
        guard.Walked += before.DistanceTo(guard.Position);
    }

    // Ease to the open shoulder when passing a traveller who stopped.
    // Keep the axle and the hands together, including on the way back in.
    private Vector2 PassingRoom(WatchCart cart, Vector2 feet, Vector2 hands, Vector2 heading, float next, bool following)
    {
        float step = (next - cart.Distance) * .85f;
        float clearance = _hero.DistanceTo(Geometry2D.GetClosestPointToSegment(_hero, feet, hands));
        float room = Math.Min(14f, Math.Min(28f - clearance, (cart.Road.Length - next) * .8f));
        if (!following && room > 0)
        {
            var side = heading.Orthogonal();
            if (side.Dot(cart.Aside.IsZeroApprox() ? hands - _hero : cart.Aside) < 0f) side = -side;
            if (Clear(side * room)) return cart.Aside.MoveToward(side * room, step);
            if (cart.Aside.IsZeroApprox() && Clear(-side * room)) return -side * Math.Min(room, step);
        }
        Vector2 retreat = cart.Aside.MoveToward(Vector2.Zero, step);
        return retreat.IsZeroApprox() || Clear(retreat) ? retreat : Vector2.Zero;

        bool Clear(Vector2 offset) => OpenHostLane(feet, feet + offset) && OpenHostLane(hands, hands + offset)
            && OpenHostLane(feet + offset, hands + offset);
    }

    // The tail of the file reaches the square after the cart has stopped.
    // Walk round the parked wheels if the whole shoulder is open. Keep the
    // destination and the number of steps used by WatchGap unchanged.
    private void PassParkedCart(WatchCart cart)
    {
        var (axle, heading, handles) = cart.Road.Sample(cart.Road.Length);
        var side = heading.Orthogonal();
        if ((cart.Depot - axle).Dot(side) > 0) side = -side;
        int first = _walkPath.Count, last = -1;
        for (int i = 0; i < _walkPath.Count - 1; i++)
        {
            var p = _walkPath[i];
            if (Geometry2D.GetClosestPointToSegment(p, axle, handles).DistanceSquaredTo(p) >= 14 * 14) continue;
            first = Math.Min(i, first);
            last = i;
        }
        if (last < 0) return;
        foreach (float gap in new[] { 16f, -16f, 12f, -12f })
        {
            Vector2 offset = (side * gap).Round();
            if (!Open(offset)) continue;
            for (int i = first; i <= last; i++) _walkPath[i] += offset;
            return;
        }

        bool Open(Vector2 offset)
        {
            Vector2 prev = first == 0 ? _hero : _walkPath[first - 1];
            for (int i = first; i <= last; i++)
            {
                Vector2 at = _walkPath[i] + offset;
                if (at.DistanceTo(cart.Depot) < 13 || _stall?.DistanceTo(at) < 14
                    || _deliveryAt?.DistanceTo(at) < 13 || !OpenHostLane(prev, at, true)) return false;
                prev = at;
            }
            return OpenHostLane(prev, _walkPath[last + 1], true);
        }
    }

    private void StageWatchGuard(TownSpatialView view, Color tint)
    {
        if (Building || _watchCart is not { } cart) return;
        var guard = cart.Guard;
        var (left, rear) = guard.ProjectFacing(view.FieldDirection(guard.Heading));
        var (sheet, frame) = PersonArt(guard.Culture, null, -1, rear, guard.Moving, guard.Walked,
            trade: "watch", unit: cart.Unit);
        StageSpatialPerson(view, sheet, frame, guard.Position, left, tint);
        if (cart.Carrying)
            view.ShowWatchParcel(guard.Position, left, guard.Walked, guard.Moving,
                cart.Feet, cart.Depot, cart.Pause, cart.Aboard, cart.CarryTime);
    }

    private static Rect2 FlatCartBounds(WatchCart cart, Texture2D art)
    {
        var size = art.GetSize() * TownSpatialView.RallyCartScale;
        return new((cart.Feet + TownSpatialView.RallyCartOffset - size * .5f).Round(), size);
    }

    private bool HitsLocalCartAtStall(Vector2 point) => WatchReport is { Local: true, Won: true }
        && WatchSpeaker is { Indoors: false } lead && _hero.DistanceTo(lead.Position) <= ChatReach
        && (HitsWatchCart(point) || HitsWatchCart(point + Vector2.Down * 2f, includeHand: false)
            || HitsWatchCart(point + Vector2.Up * 2f, includeHand: false));

    private bool HitsWatchCart(Vector2 point, bool includeHand = true)
    {
        if (Building || _watchCart is not { } cart || cart.Remaining <= 0 && !LocalDelivery) return false;
        if (SpatialActive) return _spatial!.HitsWatchCart(point, includeHand);
        var art = TownSpatialView.RallyCartTexture(1, cart.Aboard);
        return TownSpatialView.RallyInk(art, (ToWorld(point) - FlatCartBounds(cart, art).Position)
            / TownSpatialView.RallyCartScale);
    }
}
