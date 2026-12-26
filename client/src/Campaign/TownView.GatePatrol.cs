using Godot;
using Hanul.Client.Ui;
using Hanul.Sim.Campaign;

namespace Hanul.Client.Campaign;

public partial class TownView
{
    // The two uniforms are samples of DutyAt, never extra recruits. The walk
    // lives only in the current street. Re-entering shows the settled watch.
    private sealed class PatrolWalk(Vector2[] points, Army? company = null)
    {
        internal readonly Army? Company = company;
        internal readonly Vector2[] Points = points;
        internal int Segment;
        internal float Along, Travel;
        internal bool Guiding, Relief;
        internal Vector2 Feet = points[0], Heading;
        internal float Stride, HandOff;

        // Reverse on the same paving stones, even halfway round a corner.
        internal void Step(float amount)
        {
            Stride = 0f;
            while (Math.Abs(amount) > .001f)
            {
                bool returning = amount < 0;
                if (returning && Along <= .001f)
                {
                    if (Segment == 0) return;
                    Segment--;
                    Along = Points[Segment].DistanceTo(Points[Segment + 1]);
                }
                if (Segment + 1 >= Points.Length) return;
                var a = Points[Segment];
                var b = Points[Segment + 1];
                float span = a.DistanceTo(b);
                float move = Mathf.Clamp(amount, -Along, span - Along);
                Along += move;
                amount -= move;
                if (move != 0)
                {
                    Heading = returning ? a - b : b - a;
                    Travel += Math.Abs(move);
                    Stride = Travel;
                    Feet = a.MoveToward(b, Along);
                }
                if (!returning && Along >= span)
                {
                    Segment++;
                    Along = 0;
                }
            }
        }
    }

    private readonly PatrolWalk?[] _patrols = new PatrolWalk?[2];
    private readonly Vector2?[] _innerFeet = new Vector2?[2];
    private GateDuty? _entryRoster;
    private GateDuty? _beforeRelief;
    private int _requestedPost = -1;
    private Placed? _postHall;
    private bool LocalGate => _run is { ViewFaction: >= 0 } run &&
        run.World.Regions[_region].Owner == run.ViewFaction;

    private void ResetGatePatrol()
    {
        Array.Clear(_innerFeet);
        Array.Clear(_patrols);
        _entryRoster = _beforeRelief = null;
        _gateFlag = null;
        _postHall = _townDoors.Find(static d => d.Venue == "barracks" && d.Door.HasValue);
    }

    // Build paths only on an actual handover or a request for directions.
    private PatrolWalk? PatrolRoute(int slot, Placed hall, Army? company)
    {
        if (_innerPosts[slot] is not { } post) return null;
        var start = TileOf(post.Feet);
        var end = TileOf(VenueDoor(hall));
        var road = PathTo(start, end);
        if (road.Count == 0 || road.Any(p => _blocked[Index(p)]))
            road = PathTo(start, end, streetsOnly: false);
        if (road.Count == 0) return null;
        var path = new List<Vector2>(road.Count + 2) { post.Feet };
        if (!Add(TileCentre(start))) return null;
        foreach (var tile in road)
            if (!Add(TileCentre(tile))) return null;
        return path.Count < 2 ? null : new PatrolWalk(path.ToArray(), company);

        bool Add(Vector2 target)
        {
            Vector2 from = path[^1];
            if (from.DistanceSquaredTo(target) < 1f) return true;
            for (float s = 0; s < from.DistanceTo(target); s += 3f)
                if (!CompanyGround(from.MoveToward(target, s))) return false;
            if (!CompanyGround(target)) return false;
            path.Add(target);
            return true;
        }
    }

    private void CallGateGuide(Placed hall)
    {
        if (UiFx.Still || hall != _postHall || !LocalGate) return;
        var duty = _run!.DutyAt(_region);
        // A solitary guard, or a watch facing an attack, keeps the post.
        if (duty.Contested || !duty.Posted(-1) || !duty.Posted(1)) return;
        int choice = _requestedPost;
        float best = 7 * Tile;
        for (int i = 0; i < 2; ++i)
        {
            if (_patrols[i] is { Guiding: true }) return;
            if (_requestedPost >= 0 || _innerPosts[i] is not { } berth) continue;
            float gap = berth.Feet.DistanceTo(_hero);
            if (gap < best) { choice = i; best = gap; }
        }
        if (choice < 0 || _patrols[0]?.Relief == true || _patrols[1]?.Relief == true) return;
        if ((_patrols[choice] ??= PatrolRoute(choice, hall, duty.Company)) is { } patrol) patrol.Guiding = true;
    }

    private void RememberGateDuty()
    {
        _beforeRelief = null;
        _entryRoster = LocalGate ? _run!.DutyAt(_region) : null;
    }

    private void RememberRelief(GateDuty before)
    {
        // Taking and returning the same standard can leave the entry roster
        // unchanged. Keep that roster for the hall escort. The street compares
        // the watch just before handover with whoever still serves on exit.
        if (LocalGate && _inside == _postHall) _beforeRelief = before;
    }

    // Retaking command in this visit supersedes the handover. In that
    // case the new watch replaces the one we actually met in the street.
    private GateDuty? HandBackRoster => _run?.Hero is { Army: >= 0 } ? null : _beforeRelief;
    private bool CanSendRelief => LocalGate && _inside == _postHall && !UiFx.Still;

    private static bool ChangedDuty(GateDuty before, GateDuty after, int side) =>
        !before.Posted(side) || before.UnitAt(side) != after.UnitAt(side) || before.Company != after.Company;

    private void SendRelief()
    {
        var roster = HandBackRoster ?? _entryRoster;
        _beforeRelief = null;
        if (roster is not { } before || !CanSendRelief) return;
        var after = _run!.DutyAt(_region);
        for (int i = 0; i < 2; ++i)
        {
            int side = 2 * i - 1;
            if (!after.Posted(side)) { _patrols[i] = null; continue; }
            if (!ChangedDuty(before, after, side)) continue;
            _patrols[i] = PatrolRoute(i, _postHall!, after.Company);
            if (_patrols[i] is not { } patrol) continue;
            patrol.Segment = patrol.Points.Length - 1;
            patrol.Feet = patrol.Points[^1];
            patrol.Relief = true;
            // The player occupies the doorstep. Emerge one stride ahead on
            // the checked route, with the second guard just behind the sill.
            if (i == 0 || _patrols[0] is not { Relief: true }) patrol.Step(-EscortGap);
        }
    }

    private void StepGatePatrol(float delta)
    {
        if (_patrols[0] == null && _patrols[1] == null) return;
        var duty = _run!.DutyAt(_region);
        float step = Math.Min(.1f, delta) * _run.Time.LocalWalkMultiplier * HeroSpeed;
        for (int i = 0; i < 2; i++)
        {
            if (_patrols[i] is not { } patrol || (Inside && !patrol.Relief)) continue;
            if (UiFx.Still || !LocalGate || patrol.Company != duty.Company || !duty.Posted(2 * i - 1))
            {
                _patrols[i] = null;
                continue;
            }
            patrol.Stride = 0;
            if (InnOpen || Building || !AcceptsWorldInput) continue;
            patrol.Guiding &= !duty.Contested && StreetDestination.Door == _postHall;
            if (patrol.Guiding)
            {
                // Wait at a turn when the player stops to talk or steps away.
                if (ApproachingDoor && _pendingDoor == _postHall && patrol.Feet.DistanceTo(_hero) < 5 * Tile)
                    patrol.Step(step * 1.65f);
            }
            else
            {
                // Space the second departure by one tile, not by frame count.
                if (i == 1 && patrol.Relief && patrol.Travel == 0)
                {
                    if (_patrols[0] is { Relief: true, Travel: < Tile + EscortGap }) continue;
                    patrol.Step(-EscortGap);
                }
                else patrol.Step(-step * (patrol.Relief ? 1f : 1.22f));
                if (patrol.Segment != 0 || patrol.Along > .001f) continue;
                if (patrol.Relief && _innerPosts[i] is { } post)
                {
                    patrol.Heading = post.Hearth - post.Feet;
                    patrol.HandOff += step / Tile;
                    if (patrol.HandOff < 1) continue;
                }
                _patrols[i] = null;
            }
        }
    }
}
