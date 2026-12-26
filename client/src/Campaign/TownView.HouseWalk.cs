using Godot;
using Hanul.Client.Ui;

namespace Hanul.Client.Campaign;

public partial class TownView
{
    private readonly int[] _sillSlots = [-1, -1];
    private int _houseWalk = -1, _houseVisit = -1;
    private Vector2? VisitedSill => _houseVisit >= 0 && HouseResident(_houseVisit) != null
        && _doorBowls[_houseVisit] is { } sill && sill.DistanceSquaredTo(_hero) < 32 * 32 ? sill : null;

    private Npc? OnPorch(int slot) => HouseResident(slot) is { Indoors: false } person
        && RestingOnPorch(person) && CanWaitForVisitor(person) ? person : null;

    // Wait until the last turn to choose where to stand. The family may
    // have come out by then, or a passer-by may be crossing the doorstep.
    private Vector2 PorchShoulder(int slot, Vector2 bowl, Vector2 from)
    {
        var space = new MeetingSpace(this, bowl, null);
        var resident = OnPorch(slot);
        float best = float.NegativeInfinity;
        Vector2 shoulder = from;
        for (int i = 0; i < 32; i++)
        {
            var spot = bowl + Vector2.FromAngle(i * Mathf.Tau / 16f) * (i < 16 ? 18f : 12f);
            if (!IsLocalStop(TileOf(spot)) || FindNearbyDoor(spot) != null
                || !OpenHostLane(from, spot, true) || !OpenHostLane(bowl, spot, true)) continue;
            var gap = space.FaceGap(spot);
            float score = Math.Abs(gap.X) - .5f * Math.Abs(gap.Y) - .25f * from.DistanceTo(spot)
                - space.Obstruction(spot, gap);
            if (resident != null)
            {
                var separation = (gap - space.FaceGap(resident.Position)).Abs();
                score += Math.Min(19f, separation.X) - 2f * Math.Max(0, 14f - separation.X);
                if (spot.DistanceTo(resident.Position) <= ChatReach - 3 && OpenHostLane(spot, resident.Position))
                    score += 22f;
            }
            if (score <= best) continue;
            best = score;
            shoulder = spot;
        }
        return float.IsNegativeInfinity(best) ? MeetingPoint(bowl, null) : shoulder;
    }

    private void FinishHouseWalk()
    {
        if (_houseWalk < 0 || _houseVisit >= 0 || _walkPath.Count != 1 || _doorBowls[_houseWalk] is not { } bowl) return;
        int slot = _houseWalk;
        _walkPath[0] = PorchShoulder(slot, bowl, _hero);
        _houseVisit = slot;
        FaceHero(bowl - _hero);
        LightStreetWalk();
    }

    private int _houseCall = -1, _secondCall = -1;

    private IReadOnlyList<Vector2> VisibleHousePath(int slot) =>
        Building || Inside ? Array.Empty<Vector2>() : HousePath(slot);

    private bool CanReadTracks => CanOpenTownGuide && AcceptsWorldInput && !HasDetour && !BesideOurCart
        && _pausedContact == null && _marketReturn == null && !_joinedWatch && _streetSpeaker == null;

    private int HouseTrackAt(Vector2 point)
    {
        if (HousePath(0).Count < 2 && HousePath(1).Count < 2 || !CanReadTracks || StreetCaptionAt(point)) return -1;
        for (int i = 0; i < 2; i++)
            if (HousePath(i).Count > 1 && _doorBowls[i] is { } at && DoorstepInk(point, at, DoorBowlArt(i), _sillSlots[i]))
                return i;
        if (HitsStall(point) || AtDetourMark(point) || HitsWatchCart(point) || HitsWatchSite(point)
            || !SpatialActive && VenueAtView(point) != null || NpcAtView(point, direct: true) != null) return -1;

        // Both households can use the same stones. Pick the nearer tread,
        // not whichever of the two routes was generated first.
        var ground = ToWorld(point);
        float best = 5f * 5f;
        int hit = -1;
        for (int slot = 0; slot < 2; slot++)
        {
            var path = HousePath(slot);
            for (int i = 1; i < path.Count; i++)
            {
                var start = path[i - 1];
                var run = path[i] - start;
                int count = TownSpatialView.HouseTrackCount(run.Length());
                start += TownSpatialView.HouseTrackOffset(run, slot);
                for (int j = 0; j < count; j++)
                {
                    var tread = start + run * ((j + .5f) / count);
                    float distance = ground.DistanceSquaredTo(tread);
                    if (distance >= best) continue;
                    hit = slot;
                    best = distance;
                }
            }
        }
        if (hit >= 0 && SpatialActive && _spatial!.BasketObscured(point, _spatial.BasketDepth(ground))) return -1;
        return hit;
    }

    private bool HouseTrackKey(InputEventKey key)
    {
        if (!key.Pressed || key.AltPressed || key.MetaPressed || !AcceptsWorldInput || Chatting) return false;
        if (_houseWalk >= 0 && key.Keycode == Key.Escape)
        {
            if (!key.Echo) ClearWalk();
            return true;
        }
        if (_houseCall < 0 || !CanHearCall || key.Keycode != Key.E || key.CtrlPressed == key.ShiftPressed) return false;
        int slot = key.ShiftPressed ? _houseCall : _secondCall;
        if (slot < 0) return false;
        if (!key.Echo) WalkHouseTrack(slot);
        return true;
    }

    private bool PaintHouseCall(Node2D canvas)
    {
        if (!CanHearCall || !CanReadTracks || HousePath(0).Count < 2 && HousePath(1).Count < 2) return false;
        // A live handoff keeps the existing Follow action. Only offer
        // completed walks here, at the cloth or along the way home.
        int first = -1, next = -1;
        Vector2 tip = default;
        for (int slot = 0; slot < 2; slot++)
        {
            var path = HousePath(slot);
            if (path.Count < 2 || _doorBowls[slot] is not { } bowl || _hero.DistanceSquaredTo(bowl) < 24 * 24) continue;
            int nearest = ClosestStone(path);
            if (_hero.DistanceSquaredTo(path[nearest]) > 34 * 34
                && (VisitedSill == null || slot == _houseVisit)) continue;
            if (first >= 0) { next = slot; break; }
            first = slot;
            tip = ToView(path[Math.Min(nearest + 2, path.Count - 1)]).Round();
        }
        if (first < 0) return false;
        string Label(int slot)
        {
            string name = FolkName(HouseResident(slot)!);
            return Loc.IsEnglish ? $"{name}’s home" : $"{name}네";
        }
        _trailCall = true;
        PaintCallAt(canvas, tip, Label(first), next >= 0, otherHome: next >= 0 ? Label(next) : null, house: first);
        if (!_callBounds.HasArea()) { _trailCall = false; return false; }
        _houseCall = first;
        if (_followBounds.HasArea()) _secondCall = next;
        return true;
    }

    private int ClosestStone(IReadOnlyList<Vector2> path)
    {
        int nearest = 0;
        for (int i = 1; i < path.Count; i++)
            if (_hero.DistanceSquaredTo(path[i]) <= _hero.DistanceSquaredTo(path[nearest])) nearest = i;
        return nearest;
    }

    private void WalkHouseTrack(int slot)
    {
        if (!CanReadTracks || HouseResident(slot) is not { } resident || HousePath(slot) is not { Count: >= 2 } path) return;
        if (HasWarmBowl(resident) && !ReturningBowl(resident))
        {
            TryFollowResident(resident);
            return;
        }
        if (_doorBowls[slot] == null) return;

        // Join on the nearest accessible stone. Keep the household's turns
        // and stop beside the dish without opening a door or a conversation.
        int join = ClosestStone(path);
        var approach = PathTo(TileOf(_hero), TileOf(path[join]), streetsOnly: false, local: true);
        if (approach.Count == 0 && TileOf(_hero) != TileOf(path[join])) { ReportGuideWalkFailure(); return; }
        ClearWalk();
        foreach (var tile in approach) _walkPath.Add(TileCentre(tile));
        for (int i = join + 1; i < path.Count; i++) _walkPath.Add(path[i]);
        if (_walkPath.Count == 0) _walkPath.Add(path[^1]);
        LightResidentWalk();
        _houseWalk = slot;
        _houseCall = _secondCall = -1;
        _callBounds = _followBounds = default;
        GameAudio.Play("select_001", -12f, 150);
    }

    private void DrawFlatHouseTracks(Node2D canvas)
    {
        for (int slot = 0; slot < 2; slot++)
        {
            var path = VisibleHousePath(slot);
            for (int i = 1; i < path.Count; i++)
            {
                var run = path[i] - path[i - 1];
                int count = TownSpatialView.HouseTrackCount(run.Length());
                var dir = run.Normalized();
                var start = path[i - 1] + TownSpatialView.HouseTrackOffset(run, slot);
                for (int j = 0; j < count; j++)
                {
                    var at = start + run * ((j + .5f) / count);
                    canvas.DrawLine(at - dir * 3f, at + dir * 3f, new Color("#27202c"), 4);
                    if (slot == 0) canvas.DrawLine(at - dir, at + dir * 3f, new Color("#70f7c6"), 3);
                    else
                    {
                        canvas.DrawLine(at + dir, at + dir * 3f, new Color("#ff9652"), 3);
                        canvas.DrawLine(at - dir * 3f, at - dir * 2f, new Color("#fff1b5"), 2);
                    }
                }
            }
        }
    }
}
