using Godot;
using Hanul.Sim.Campaign;

namespace Hanul.Client.Campaign;

public partial class TownView
{
    // The cart was booked into the town stock at the end of battle.
    // Taking a measure to the counter is a local errand, never another grant.
    private sealed class RiceHandoff(Npc neighbour, List<Vector2I> approach, Vector2 place, Vector2 stop)
    {
        internal readonly Npc Neighbour = neighbour;
        internal readonly List<Vector2I> Approach = approach;
        internal readonly Vector2 Place = place;
        internal readonly Vector2 Stop = stop;
        internal float Waiting, Time;
        internal bool Served, Greeted;
        internal int Attempts;
    }

    private const float MeasureTime = 3f;
    private RiceHandoff? _rice;
    private bool _atMeasure;
    private int _offeredMeasureSlot = -1;
    private Vector2? MeasureFocus => _rice is { } share && WatchSpeaker is { } lead
        && (_atMeasure || _joinedWatch && _hero.DistanceTo(share.Stop) < 53)
        ? share.Place.Lerp(lead.Position, .45f) : null;

    private void PrepareRiceHandoff(Npc lead, RallyReport report, bool settled, Npc? spare)
    {
        if (!report.Won || report.Grain <= 0 || _stall is not { } stall || _run is not { } run
            || _watchTrail is not { } trail) return;
        var prior = run.RecentRiceHandoff(_region);
        if (prior != null && prior.Giver != Math.Max(-1, lead.Id)) return;
        // The local patrol parked before we arrived. Its captain can still
        // pass a measure today, even if the cart came in yesterday.
        if (report.Local)
        {
            var visit = run.RecentHost(_region);
            if (lead.Id != report.Offer.Hero || prior != null && prior.Day != run.World.Day
                || visit != null && visit.Person != prior?.Receiver
                || visit == null && trail.Served) return;
        }
        else if (report.Offer.Hero != run.HeroId || settled && prior == null) return;
        var neighbour = RiceNeighbour(lead);
        if (neighbour == null && prior is (null or { Receiver: -1 }))
        {
            if (report.Local) neighbour = LocalRicePorter(lead);
            else if ((spare ?? (_watchParty.Count > 1 ? _watchParty[^1] : null)) is { Id: < 0, AtWork: false } porter
                && !DueAtWork(porter) && !HasBasket(porter)) neighbour = porter;
        }
        if (neighbour == null || neighbour == lead) return;

        // In the square keep the two hands in profile, clear of the player
        // and the awning. Pick once per arrival so orbiting never moves people.
        var end = TileOf(trail.Route[^1]);
        var front = _spatialDetails == null ? Vector2.Down
            : TownSpatialView.ArrivalForeground(_plan!, Tile, run.World.RegionData(_region).Terrain, _region);
        float best = float.NegativeInfinity;
        Vector2I giver = end, receiver = end;
        Vector2 stop = _stallStep;
        var centre = TileOf(_stallStep);
        var paving = new List<Vector2I>();
        for (int y = -2; y <= 2; y++)
        for (int x = -2; x <= 2; x++)
        {
            var tile = centre + new Vector2I(x, y);
            // The stall's right shoulder belongs to the regular market hand.
            if (report.Local && tile == centre + Vector2I.Right) continue;
            if (!StallShoulder(tile) || IsTownExit(tile) || IsWorkplaceDoor(tile)) continue;
            var at = TileCentre(tile);
            if (FindNearbyDoor(at) != null || at.DistanceTo(stall) < 15 || _deliveryAt?.DistanceTo(at) < 15
                || _placed.Exists(p => p.SpatialProp != null && BillboardFeet(p).DistanceSquaredTo(at) < 14 * 14)
                || _npcs.Exists(n => n != lead && n != neighbour && !n.Indoors && n.Position.DistanceTo(at) < 13)) continue;
            paving.Add(tile);
        }
        foreach (var a in paving)
        {
            Vector2 pa = TileCentre(a);
            if (a == centre || pa.DistanceTo(_stallStep) > 25 || pa.DistanceTo(TileCentre(end)) > Tile
                || !OpenHostLane(TileCentre(end), pa, true)) continue;
            foreach (var b in paving)
            {
                Vector2 pb = TileCentre(b);
                if (a == b || b == centre || pa.DistanceTo(pb) > 23 || !OpenHostLane(pa, pb, true)) continue;
                foreach (var c in paving)
                {
                    Vector2 pc = TileCentre(c);
                    if (a == c || b == c || !_street[Index(c)] || pc.DistanceTo(_stallStep) > 34
                        || report.Local && pc.DistanceTo(pa) > ChatReach
                        || pc.DistanceTo(pb) > ChatReach || !OpenHostLane(pc, pb, true)
                        || Geometry2D.GetClosestPointToSegment(pc, pa, pb).DistanceTo(pc) < 14) continue;
                    // Depth can separate a bystander, but the measure must
                    // travel across the screen to read as a handoff.
                    float side = Math.Min(Across(pc, pa), Across(pc, pb));
                    float score = 3f * Across(pa, pb) + 1.8f * Math.Min(17, side)
                        + .2f * (pc - pb).Dot(front) - .22f * pc.DistanceTo(_stallStep)
                        - (a == end ? 0 : 4) - Canopy(pa) - Canopy(pb) - Canopy(pc);
                    if (report.Local && c == centre) score += 40;
                    if (score <= best) continue;
                    (giver, receiver, stop, best) = (a, b, pc, score);
                }
            }
        }
        if (float.IsNegativeInfinity(best)) return;
        // On a short delivery the spare hand belongs at the counter. Have
        // them come down the opposite side of the square to take the grain.
        // Named neighbours still walk from their own door on the ordinary path.
        bool receiving = neighbour == spare || InWatch(neighbour);
        var from = TileOf(neighbour.Position);
        if (receiving && !settled)
        {
            from = receiver;
            float room = 0f;
            foreach (var tile in paving)
            {
                if (tile == giver || tile == receiver || TileCentre(tile) == stop
                    || (tile - receiver).LengthSquared() != 1 || trail.Route.Contains(TileCentre(tile))) continue;
                float clear = Across(TileCentre(tile), TileCentre(giver));
                if (clear <= room) continue;
                from = tile;
                room = clear;
            }
        }
        var path = settled || from == receiver ? new List<Vector2I>() : FolkPath(from, receiver);
        if (path == null) return;
        if (receiving)
        {
            _watchParty.Remove(neighbour);
            neighbour.Position = TileCentre(from);
        }
        if (giver != end && !settled) lead.Path.Add(giver);
        lead.Jitter = Vector2.Zero;
        neighbour.Jitter = Vector2.Zero;
        neighbour.Path = path;
        if (settled) lead.Position = TileCentre(giver);
        if (path.Count == 0) neighbour.Position = TileCentre(receiver);
        _rice = new(neighbour, path, TileCentre(receiver), stop) { Served = prior != null };

        float Across(Vector2 a, Vector2 b) => Mathf.Abs((a - b).Cross(front));
        int Canopy(Vector2 p) => Across(p, stall) < 22 && (p - stall).Dot(front) < 24 ? 42 : 0;
    }

    private void ReleaseRice()
    {
        if (_rice is { } share && share.Neighbour.Path == share.Approach) share.Approach.Clear();
        if (_atMeasure) _serving = false;
        _riceLanding = null;
        _rice = null;
        _atMeasure = false;
    }

    private void StepRice(float delta)
    {
        if (_rice is not { } share || WatchSpeaker is not { } lead || WatchReport is not { } report
            || _run is not { } run) return;
        var npc = share.Neighbour;
        if (npc.Path != share.Approach || !_npcs.Contains(npc) || npc.Indoors || npc.PaidMarketShift
            || npc.BringingNews || npc == _unloader || npc == _hostTrip?.Walker
            // A restored visit has first claim on this guest. If its
            // doorstep is blocked, never send an eaten meal out again.
            || report.Local && (_hostTrip != null || npc == _gateHost || _watchTrail is { Served: true }
                || share.Served && _watchTick != run.World.Tick && run.RecentRiceHandoff(_region)?.Day != run.World.Day)
            || _watchTick != run.World.Tick && (npc.Id >= 0 ? !CanReceiveRice(npc, lead) : DueAtWork(npc)))
        {
            ReleaseRice();
            return;
        }
        if (_watchStopped || npc == _chatNpc || npc == _pendingNpc || Inside) return;
        if (npc.Path.Count != 0) return;
        // The waiting neighbour watches the porter round the last corner.
        // Keep the street and the transfer clock independent of their pose.
        npc.FaceAlong((share.Served && _atMeasure ? _hero : lead.Position) - npc.Position);
        if (lead.Path.Count != 0) return;
        if (share.Served)
        {
            // Allow time to meet at the counter. Away from the player the
            // recipient sets off too, even if nobody ever asked for a walk.
            if (_joinedWatch && !_atMeasure && !report.Local) return;
            // StartHostTrip gives the walker 2.4s to lift the measure.
            float delay = share.Attempts > 0 ? 5f : report.Local ? 3f : 15f;
            share.Time += delta;
            if (!share.Greeted && share.Time < delay) return;
            // Let a crowd clear the doorway. A town with no suitable door
            // keeps the handoff here, available for another conversation.
            if (!share.Greeted && share.Attempts >= 3) return;
            share.Attempts++;
            share.Time = 0f;
            share.Greeted = false;
            TryLeaveMeeting(npc, rice: true);
            return;
        }
        // A local return leads to the ordinary customer step. Leave its
        // trade controls intact. If nobody comes, the kitchen still gets fed.
        share.Waiting += delta;
        if (share.Time == 0 && _hero.DistanceTo(share.Stop) > 18f
            && (!report.Local || _hero.DistanceTo(_stallStep) > 24f)
            && share.Waiting < (_joinedWatch && !report.Local ? 24f : 16f)) return;
        share.Time += delta;
        if (share.Time < .25f + MeasureTime) return;
        share.Served = true;
        share.Time = 0;
        if (run.RecentHost(_region)?.Person == Math.Max(-1, npc.Id)) run.LastHostStop = null;
        int day = report.Local ? run.World.Day : report.Offer.Day;
        run.LastRiceHandoff = new(run.HeroId, _region, day, Math.Max(-1, lead.Id), Math.Max(-1, npc.Id));
    }

    // Anonymous porters share a save sentinel. Only the worker detached from
    // this watch can act on its receipt, and only on the day of the handoff.
    private bool IsRicePorter(Npc npc) => npc.Id < 0 && _rice is { Served: true } share
        && share.Neighbour == npc && _run is { } run
        && run.RecentRiceHandoff(_region) is { Receiver: -1 } receipt && receipt.Day == run.World.Day;

    private bool WalkToMeasure(Npc npc, float delta)
    {
        if (_rice?.Neighbour != npc) return false;
        if (!_watchStopped && !Inside && npc.Path.Count > 0)
        {
            if (npc.Id < 0 && WatchSpeaker is { Path.Count: > 3 } lead)
                npc.FaceAlong(lead.Position - npc.Position);
            else WalkNpcRoute(npc, 36f * delta);
        }
        return true;
    }

    private void ShowRiceTransfer(TownSpatialView? view, Node2D? flat)
    {
        if (_rice is not { } share || WatchSpeaker is not { } lead || (!share.Served && share.Time < .25f)
            || Inside || Building) return;
        int slot = view?.StreetSpriteCount ?? 0;
        StageRiceHands(view, flat, lead.Position, share.Neighbour.Position, (share.Time - .25f) / MeasureTime, share.Served);
        if (view != null && view.StreetSpriteCount > slot)
        {
            _streetNpcSlots[slot] = share.Neighbour;
            if (share.Served) _offeredMeasureSlot = slot;
        }
    }
}
