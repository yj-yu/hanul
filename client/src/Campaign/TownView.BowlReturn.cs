using Godot;
using Hanul.Sim.Campaign;

namespace Hanul.Client.Campaign;

public partial class TownView
{
    private int _returnedCount;
    private int _stackSlot = -1;
    private const float ReturnPause = 2f;

    private Placed? BowlTavern => _tavernDoor is { } tile
        ? _townDoors.Find(p => p.Venue == "tavern" && p.Door is { } d && d.X == tile.X && d.Y == tile.Y) : null;
    private Vector2? _stackFeet;
    private Vector2? ReturnStackFeet => _doorBowls[2];

    private void LocateStack()
    {
        if (_stackFeet != null || BowlTavern is not { } place) return;
        // In a walled-in doorway the delivery must still complete.
        _stackFeet = FindDoorShoulder(place) ?? VenueDoor(place);
    }

    private Vector2? FindDoorShoulder(Placed place, bool lunch = false, Vector2? avoid = null)
    {
        Vector2? chosen = null;
        var feet = VenueDoor(place);
        var forward = DoorOutward(place);
        var across = forward.Orthogonal();
        var front = TownSpatialView.DefaultReliefForeground;
        float best = float.NegativeInfinity;
        // Keep the rack on the same shoulder after loading or turning the
        // camera. A lane one tile wide has room for 21px either side indoors.
        for (int side = -1; side <= 1; side += 2)
        {
            if (lunch || FindLane(TileOf(feet), forward, side).Steps > 0)
            {
                TryShoulder(side * 21, 4);
                TryShoulder(side * 21, -3);
            }
            TryShoulder(side * 16, 3);
            TryShoulder(side * 16, -3);
            TryShoulder(side * 13, 12);
            TryShoulder(side * 10, 0);
        }
        // A neighbouring wall can leave the rack on the only free side.
        // Try the outer edge of the next paving stone, never the sill itself.
        if (lunch && chosen == null)
        {
            TryShoulder(-10, 24);
            TryShoulder(10, 24);
        }
        return chosen;

        void TryShoulder(int along, int outwards)
        {
            var offset = across * along + forward * outwards;
            var at = feet + offset;
            if (avoid is { } other && at.DistanceSquaredTo(other) < 16 * 16) return;
            if (!OpenHostLane(feet, at, true)) return;
            var tile = TileOf(at);
            float score = Math.Abs(along) + Math.Abs(offset.Cross(front)) + .2f * offset.Dot(front);
            if (lunch)
            {
                if (!IsLocalStop(tile)) return;
                if (ReturnStackFeet is { } shelf)
                {
                    if (at.DistanceSquaredTo(shelf) < 20 * 20) return;
                    score -= 2f * Math.Max(0f, 18f - Math.Abs((at - shelf).Cross(front)));
                }
            }
            if (_street[Index(tile)]) score -= Math.Max(0f, 12f - at.DistanceTo(TileCentre(tile)));
            if (_placed.Exists(p => p != place && (p.Door != null && VenueDoor(p).DistanceSquaredTo(at) < 19 * 19
                    || p.Lot == null && !p.Flat && BillboardFeet(p).DistanceSquaredTo(at) < 14 * 14))
                || _stall?.DistanceTo(at) < 24f || _deliveryAt?.DistanceTo(at) < 19f || _board?.DistanceTo(at) < 15f)
                score -= 50;
            if (score <= best) return;
            best = score;
            chosen = at;
        }
    }

    private bool WalkToBowlStack(Vector2 screen)
    {
        if (_returnedCount == 0 || ReturnStackFeet is not { } feet
            || !DoorstepInk(screen, feet, DoorBowlArt(2), _stackSlot) || BowlTavern is not { } inn) return false;
        WalkToGuidedDoor(inn);
        return true;
    }

    private bool DoorstepInk(Vector2 screen, Vector2 feet, ImageTexture art, int slot)
    {
        if (!CanOpenTownGuide || StreetCaptionAt(screen)) return false;
        if (SpatialActive)
            return slot >= 0 && _spatial!.StreetSpriteAt(screen, direct: true) == slot && !_spatial.HitsDelivery(screen);

        var corner = feet - new Vector2(art.GetWidth() / 2, art.GetHeight());
        var point = (screen - _world!.Position) / _zoom;
        if (!BowlInk(new(art, new Rect2(corner, art.GetSize()), feet.Y, -1), point)
            || !FlatGearVisible(feet.Y, point, screen) || NpcAtView(screen, direct: true) != null) return false;
        foreach (var tool in _workGear.Values)
            if (tool.Depth > feet.Y && BowlInk(tool, point)) return false;
        return true;
    }

    // From inside, keep each dish on its side of the same doorstep.
    private bool BowlAtThreshold(Vector2 position)
    {
        if (_doorBowls[2] == position) return true;
        foreach (var route in _bowlLine)
            if (route.ReturnSlot >= 0 && route.Walker.Position == position && route.Walker.Path == route.Back)
                return true;
        return false;
    }

    private float _nextReturn;

    private bool ReturningBowl(Npc npc) => Collecting(npc) is { ReturnSlot: >= 0 };

    private ImageTexture DoorBowlArt(int slot) => slot == 2 ? ReturnedBowlsArt(_returnedCount)
        : _run?.BowlRound is { } round && round.ReturnDay == _run.World.Day && Hour >= 5.5f
            ? EmptyBowlArt() : WarmBowlArt();

    private void ClearSills()
    {
        ResetHousePaths();
        Array.Clear(_porchRests);
        Array.Clear(_doorBowls);
        _returnedCount = 0;
        _stackSlot = -1;
        _stackFeet = null;
        _nextReturn = 0f;
    }

    private void EndBowlRound()
    {
        for (int i = _bowlLine.Count - 1; i >= 0; --i)
            if (_bowlLine[i].ReturnSlot >= 0) CancelBowlRoute(i);
        ClearSills();
        _run!.BowlRound = null;
    }

    private void RememberBowl(BowlRoute route, int count)
    {
        var run = _run!;
        var bearer = RememberBearer(route.Walker, route.Home);
        if (count == 0 || run.BowlRound is not { } round || round.Region != _region || round.Layout != _signature)
        {
            EndBowlRound();
            run.BowlRound = new(run.HeroId, _region, run.World.Day, _signature, bearer, null, Hour < 5.5f);
        }
        else if (round.First.Serial != bearer.Serial && round.First.Home != bearer.Home)
            run.BowlRound = round with { Second = bearer };
    }

    private void RestoreBowlRound(SavedHostStop? visit)
    {
        var run = _run!;
        var round = run.BowlRound;
        // A v44 receipt knows the homes but predates the identities.
        if (round == null && visit?.Layout == _signature && visit.FirstBowl is { } first)
        {
            SavedBowlBearer? Resident(BowlHome at)
            {
                var tile = new Vector2I(at.X, at.Y);
                return LegacyBearer(tile) is { } npc ? RememberBearer(npc, tile) : null;
            }
            if (Resident(first) is { } one)
                round = new(run.HeroId, _region, visit.Day, _signature, one,
                    visit.SecondBowl is { } second ? Resident(second) : null, Hour < 5.5f);
        }
        if (round == null || round.Region != _region || round.Layout != _signature || !round.Fits(run.World, run.HeroId)) return;
        run.BowlRound = round;
        Restore(round.First, 0);
        if (round.Second is { } other) Restore(other, 1);
        SetTavernStack();

        void Restore(SavedBowlBearer bearer, int slot)
        {
            if (FindBearer(bearer) is not { } npc || npc.Home is not { } home) return;
            if (bearer.Returned)
            {
                if (run.World.Day == round.ReturnDay) RestoreOpeningShift(npc);
                return;
            }
            PlaceDoorBowl(bearer.Home, slot);
            if (_doorBowls[slot] == null) return;
            if (run.World.Day == round.ReturnDay && Hour >= 9f && _tavernDoor is { } inn && FolkPath(home, inn) != null)
            {
                // Returning after the morning shift: do not replay yesterday's walk.
                DepositBowl(slot);
                RestoreOpeningShift(npc);
                return;
            }
            if ((run.World.Day == round.ReturnDay || Daylight.IsNight(Hour)) && FreeForBowl(npc, returning: true))
            {
                npc.Position = TileCentre(home);
                npc.Indoors = npc.Homeward = true;
                npc.Jitter = Vector2.Zero;
                npc.Wait = 0f;
                npc.Path.Clear();
            }
        }
    }

    private void StepBowlReturns()
    {
        if (_run?.BowlRound is not { } round || round.Region != _region || round.Layout != _signature) return;
        if (_run.World.Day > round.ReturnDay) { EndBowlRound(); return; }
        if (_run.World.Day != round.ReturnDay || Hour < 5.5f || Hour >= 19.5f
            || _time < _nextReturn || _tavernDoor is not { } inn) return;
        _nextReturn = _time + 2f;
        if (round.First.Returned && round.Second is not { Returned: false }) return;
        LocateStack();
        if (_stackFeet == null) return;
        Dispatch(round.First, 0);
        if (round.Second is { } other) Dispatch(other, 1);

        void Dispatch(SavedBowlBearer bearer, int slot)
        {
            if (bearer.Returned || _doorBowls[slot] == null || FindBearer(bearer) is not { } npc
                || npc.Home is not { } home || !FreeForBowl(npc, returning: true)) return;
            var start = npc.Indoors ? home : TileOf(npc.Position);
            // Dispatch adds a staggered wait. Let a passing walker clear the arch first.
            if (IsTownExit(start)) return;
            var outward = start == home ? new List<Vector2I>() : FolkPath(start, home);
            if (outward == null || FolkPath(home, inn) is not { } back) return;
            if (!npc.Indoors && outward.Count > 0 && !OpenHostLane(npc.Position, TileCentre(outward[0]), true))
                outward.Insert(0, start);
            if (npc.Indoors) npc.Position = TileCentre(home);
            npc.Indoors = npc.Homeward = false;
            npc.Jitter = Vector2.Zero;
            npc.Path = outward;
            npc.Wait = .7f;
            // Keep the last step wide enough for one person to put a bowl down.
            foreach (var prior in _bowlLine)
                if (prior.ReturnSlot >= 0)
                    npc.Wait = Mathf.Max(npc.Wait, prior.Walker.Wait + ReturnPause + 3.5f
                        + (prior.Walker.Path.Count - outward.Count - back.Count) * Tile / NpcSpeed);
            _bowlLine.Add(new(npc, home, inn, outward, back, start, ReturnSlot: slot));
        }
    }

    private void LiftBowl(BowlRoute route)
    {
        var npc = route.Walker;
        if (TileOf(npc.Position) != route.Stand || _doorBowls[route.ReturnSlot] == null)
        {
            _bowlLine.Remove(route);
            return;
        }
        _doorBowls[route.ReturnSlot] = null;
        _doorBowls[2] = _stackFeet;
        npc.Path = route.Back;
        npc.Wait = 2.6f;
    }

    private void RestoreDroppedBowl(BowlRoute route)
    {
        if (route.ReturnSlot < 0 || _run?.BowlRound is not { } round || round.Region != _region
            || round.Layout != _signature || _doorBowls[route.ReturnSlot] != null) return;
        var owner = route.ReturnSlot == 0 ? round.First : round.Second;
        if (owner is { Returned: false } && owner.Serial == route.Walker.Serial)
            PlaceDoorBowl(owner.Home, route.ReturnSlot);
        if (_returnedCount == 0 && !_bowlLine.Exists(other => other != route && other.ReturnSlot >= 0
                && other.Walker.Path == other.Back))
            _doorBowls[2] = null;
    }

    private void FinishBowlReturn(BowlRoute route)
    {
        DepositBowl(route.ReturnSlot);
        SetTavernStack();
        route.Walker.WorkRouteChecked = false;
        if (!BeginOpeningShift(route.Walker)) route.Walker.Wait = 3f;
        ContinueAfterBowl(route.Walker);
    }

    private void DepositBowl(int slot)
    {
        if (_run?.BowlRound is not { } round) return;
        _doorBowls[slot] = null;
        _run.BowlRound = slot == 0 ? round with { First = round.First with { Returned = true } }
            : round with { Second = round.Second! with { Returned = true } };
    }

    private void SetTavernStack()
    {
        if (_run?.BowlRound is not { } round || _tavernDoor == null) return;
        _returnedCount = (round.First.Returned ? 1 : 0) + (round.Second?.Returned == true ? 1 : 0);
        if (_returnedCount == 0) return;
        LocateStack();
        _bowlDay = _run.World.Day;
        _doorBowls[2] = _stackFeet;
    }
}
