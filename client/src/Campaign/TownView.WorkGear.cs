using Godot;
using Hanul.Client.Ui;

namespace Hanul.Client.Campaign;

public partial class TownView
{
    private readonly Dictionary<Npc, BowlFrame> _workGear = new();
    private static readonly Dictionary<(string? Trade, bool Left, bool Held, bool Stand, bool Knotted), ImageTexture> WorkTools = new();

    private bool OnWorkWalk(Npc npc) => WalkingAfterWork(npc) || WalkingToWork(npc);

    // Keep the chosen worker recognisable at the door without advertising
    // a second walk after the last step.
    private bool WaitingWithGear(Npc npc) => RestingAfterWork(npc) && (npc == RememberedWalker || npc == _searchShift?.Person);

    // Only walkers and the chosen worker get a street shortcut or a
    // reserved place in a crowded window. Other hands keep their tools.
    private bool HasWorkPriority(Npc npc) => OnWorkWalk(npc) || WaitingWithGear(npc);

    private bool CanCarryWorkTool(Npc npc) =>
        npc is { Householder: true, Work: not null, Trade: not null } && CanWaitForVisitor(npc)
        && !BusyAtStop(npc) && Collecting(npc) == null && npc != _rice?.Neighbour
        && npc != _hostTrip?.Walker && npc != TableGuest && npc != _searchShift?.Person;

    // A call or a rebuild can empty the route far short of the doorstep.
    // Match the actual last footfall, never the occupant of a nearby tile.
    private bool AtOrdinaryWorkStop(Npc npc) =>
        RestingAfterWork(npc) && npc.AfterWorkStop is { } stop && npc.Position == TileCentre(stop)
        && (Hour is >= 12f and < 13f or >= 17f and < 19.5f) && CanCarryWorkTool(npc);

    private bool CanVisitWorkStop(Npc npc) => WaitingWithGear(npc) || AtOrdinaryWorkStop(npc);

    // An invitation replaces the street route before the guest walks the
    // last few steps. CheckIn takes the tool off the shoulder at the sill.
    private bool CarryingToLunch(Npc npc) =>
        _innBreak is { } visit && visit.Person == npc && npc.Path == visit.Route && npc.AfterWorkStop.HasValue
        && Hour is >= 12f and < 13f && CanCarryWorkTool(npc)
        && (npc.Path.Count > 0 || npc.Position == VenueDoor(visit.Door));

    private bool ShowsWorkGear(Npc npc) => OnWorkWalk(npc) || CanVisitWorkStop(npc) || CarryingToLunch(npc);

    // Use a spare opening in the eaves. A cart or a second traveller
    // keeps its place. Hover must never move the wall under the pointer.
    private Vector2? WaitingHandInSight(Vector2? framed, out float radius)
    {
        radius = 23f;
        if (Building || Chatting || Hour is not (>= 12 and < 13 or >= 17 and < 19.5f)) return null;
        Npc? target = null;
        float nearest = 68f * 68f;
        foreach (var npc in _npcs)
        {
            if (npc.Position == framed || !AtOrdinaryWorkStop(npc)) continue;
            float distance = npc.Position.DistanceSquaredTo(_hero);
            if (distance >= nearest || distance < 13f * 13f) continue;
            target = npc;
            nearest = distance;
        }
        if (target == null) return null;
        float span = Mathf.Sqrt(nearest);
        radius *= Mathf.SmoothStep(13, 22, span) * (1f - Mathf.SmoothStep(52, 68, span));
        if (!UiFx.Still && !GameOptions.ReduceCameraMotion)
            radius *= Mathf.SmoothStep(0f, .3f, Mathf.Min(target.Wait, ShiftStopSeconds - target.Wait));
        return target.Position;
    }

    // The hand on a held 13px-wide tool is four pixels inside its
    // centre, one below the midpoint. Reach the sleeve, even in profile.
    private static float ToolReach(bool rear, bool packed) => (rear ? 7.6f : 7.1f) + (packed ? .6f : 0f);
    private const float PackedToolHeight = 9.5f;

    private void ClearWorkGear() => _workGear.Clear();

    private void StageWorkGear(TownSpatialView? view, Node2D? flat, Npc npc, bool left, bool rear, Color lit,
        Vector2? windowFeet = null)
    {
        if (HasBasket(npc)) return;
        if (_searchShift is { } shift && shift.Person == npc)
        {
            StageSearchGear(view, flat, shift, left, lit, windowFeet);
            return;
        }
        float step = npc.Moving && !UiFx.Still && !GameOptions.LowGraphics
            ? .6f * Mathf.Sin(npc.Walked * Mathf.Tau / 24f) : 0f;
        bool waiting = RestingAfterWork(npc) || npc == _innBreak?.Person;
        bool packed = WalkingAfterWork(npc) || waiting;
        // At talking distance keep the tool clear of the visitor's face.
        if (waiting && !windowFeet.HasValue && npc.Position.DistanceSquaredTo(_hero) <= 23 * 23)
        {
            var away = npc.Position - _hero;
            left = (view?.FieldDirection(away) ?? away).X < 0;
        }
        float side = (left ? -1f : 1f) * ToolReach(rear, packed);
        var frame = DrawHeldBowl(view, flat, npc, windowFeet ?? npc.Position, side, (packed ? PackedToolHeight : 8f) + step,
            WorkGearArt(npc.Trade, left, knotted: KnownHand(npc) != null), rear, lit, windowFeet.HasValue);
        _workGear[npc] = frame;
    }

    private bool WindowWorkGearAt(Npc npc, Vector2 pointer, out float depth)
    {
        depth = 0f;
        if (!_workGear.TryGetValue(npc, out var frame)
            || !CanVisitWorkStop(npc) && (npc != _searchShift?.Person || !WalkingAfterWork(npc))
            || !BowlInk(frame, pointer)) return false;
        depth = frame.Depth;
        return true;
    }

    // Follow only on the visible tool, using its last rendered pose. A click
    // on the worker's coat or face still belongs to the normal conversation.
    private bool FollowWorkGearAt(Vector2 pointer)
    {
        if (Inside || Building || Chatting || _workGear.Count == 0 || StreetCaptionAt(pointer)) return false;
        if (SpatialActive)
        {
            int slot = _spatial!.StreetSpriteAt(pointer, direct: true);
            return slot >= 0 && _streetNpcSlots.TryGetValue(slot, out var worker)
                && _workGear.TryGetValue(worker, out var frame) && frame.Slot == slot
                && !_spatial.HitsDelivery(pointer) && PickTool(worker);
        }

        Vector2 point = (pointer - _world!.Position) / _zoom;
        Npc? front = null;
        float depth = float.NegativeInfinity;
        foreach (var (npc, tool) in _workGear)
        {
            if (tool.Slot >= 0 || tool.Depth < depth || !BowlInk(tool, point)
                || !FlatGearVisible(npc, point, pointer)) continue;
            front = npc;
            depth = tool.Depth;
        }
        return front != null && PickTool(front);

        bool PickTool(Npc npc)
        {
            if (OnWorkWalk(npc)) return TryFollowResident(npc);
            if (CarryingToLunch(npc) && _innBreak is { } visit)
            {
                WalkToGuidedDoor(visit.Door);
                return true;
            }
            return VisitWaitingWorker(npc);
        }
    }

    private bool VisitWaitingWorker(Npc npc)
    {
        if (!CanVisitWorkStop(npc) || !CanAccompany(npc)) return false;
        if (WorkStop(npc) is { } place)
        {
            FollowThroughDoor(place);
            return true;
        }
        PauseVenueWalk();
        if (WithinMeetingGap(npc))
        {
            InteractOnStreet(npc);
            _lastVisitor = npc;
        }
        else ApproachResident(npc);
        return true;
    }

    // Ten columns for the tool alone. Extend towards the wrist and mirror
    // the whole grip once, so the same object can be set down at the bench.
    private static ImageTexture WorkGearArt(string? trade, bool left, bool held = true, bool stand = false, bool knotted = false)
    {
        var key = (trade, left, held, stand, knotted);
        if (WorkTools.TryGetValue(key, out var texture)) return texture;
        string[] rows = trade switch
        {
            "market" => // Produce in a split bamboo basket.
            [
                "......kk..",
                "..kk.klgk.",
                ".klgkllgk.",
                "..kgkgkk..",
                ".kookkyrk.",
                "kwyorkorkk",
                "kyyyyyyyok",
                "khbobobohk",
                ".kyoyoyhk.",
                ".khyhyhok.",
                ".koyoyohk.",
                "..khhhbk..",
                "...kkkk...",
            ],
            "tavern" => // Glazed wine jug with a knotted cord.
            [
                "...kkkk...",
                "..kyyyok..",
                "...khhk...",
                "...kook...",
                "..kcccckk.",
                "..kssskck.",
                ".kwyoooksk",
                "kwyohhhokk",
                "kyohrrrhhk",
                "kohhyyohhk",
                ".khhrrhbk.",
                "..kbbbbk..",
                "...kkkk...",
            ],
            "smithy" => // A broad iron head on a sloping haft.
            [
                "...kkkk...",
                "..kwccsk..",
                ".kwcccskk.",
                "kwcssscckk",
                "kcssnnkwck",
                ".ksnnkkssk",
                "..kkhokkk.",
                "...kohk...",
                "..kohk....",
                ".koyk.....",
                "koyk......",
                "khk.......",
                ".k........",
            ],
            "temple" => // A votive flame in a bronze lotus cup.
            [
                ".....k....",
                "....kok...",
                "...koykk..",
                "...kywok..",
                ".kkkwykkk.",
                ".kprkkppk.",
                "kkrpppprkk",
                "kykrrrrkyk",
                ".koyyyyok.",
                "..khhhhk..",
                "...kyok...",
                "..kyyyok..",
                "..kkkkkk..",
            ],
            "office" => // Sealed scroll.
            [
                "..kkkkkk..",
                ".kyyyyyok.",
                ".kwwwwyhk.",
                ".kwbhhyhk.",
                ".kwwwwyhk.",
                ".kwbhwyhk.",
                ".kwwwwyhk.",
                "krrroorrrk",
                "krroyyorrk",
                ".kwwrryhk.",
                ".kwyrroyk.",
                ".kyyrryok.",
                "..kkkkkk..",
            ],
            "school" => // Stitched book with a paper title slip.
            [
                "..........",
                ".kkkkkkkk.",
                "kcccsssssk",
                "kwsssyyybk",
                "kcsssyhybk",
                "kwsssyhybk",
                "kcsssyyybk",
                "kwssssssnk",
                "kcssssssnk",
                "kwnnnnnnnk",
                "kywwwwwwyk",
                ".kbbbbbbbk",
                "..kkkkkkk.",
            ],
            "harbour" => // Iron grapnel.
            [
                "...kkkk...",
                "..kyyyok..",
                "..ko..ok..",
                "...kssk...",
                ".kkkcckkk.",
                ".kccwwcsk.",
                "..kkcckk..",
                ".k.kcsk.k.",
                "kckkcskkck",
                "kcskcskssk",
                ".kcccssnk.",
                "..knssnk..",
                "...kkkk...",
            ],
            "barracks" => // Shield with a sun boss.
            [
                "..........",
                "....kk....",
                "..kkwwkk..",
                ".kysrrsyk.",
                ".ksrrrrsk.",
                ".ksrywrok.",
                ".ksryyrok.",
                ".knrrrrok.",
                ".knhrrhnk.",
                "..ksrrnk..",
                "...kyok...",
                "....kk....",
                "..........",
            ],
            _ =>
            [
                "..........",
                "..kk..kk..",
                ".kllkkglk.",
                "..kggggk..",
                "...kyyk...",
                "..kyglyk..",
                ".klgglglk.",
                "kllgglgggk",
                "klgglyggnk",
                "kgggoygnnk",
                ".kgnoynnk.",
                "..knnnnk..",
                "...kkkk...",
            ],
        };
        if (knotted) TieToolKnot(rows, trade);
        for (int y = 0; y < rows.Length; ++y)
        {
            string row = rows[y];
            if (held)
                row = y switch
                {
                    6 => ".kkk" + row[1..],
                    7 => "kffak" + row[2..],
                    8 => "kaffk" + row[2..],
                    9 => ".kkk" + row[1..],
                    _ => "..." + row,
                };
            if (left)
            {
                char[] pixels = row.ToCharArray();
                Array.Reverse(pixels);
                row = new string(pixels);
            }
            rows[y] = row;
        }
        if (stand) rows = OnLunchStand(rows);
        return WorkTools[key] = PaintHandLoad(rows, "kwfayorhbcsnglp" + HandKnotInk,
        [
            new("#22192d"), new("#fff8de"), new("#ffc99d"), new("#b56043"),
            new("#ffde70"), new("#ef9537"), new("#cd393f"), new("#994b2e"),
            new("#582839"), new("#91eee9"), new("#4385aa"), new("#313764"),
            new("#22a27c"), new("#b4eb73"), new("#ff8a99"),
            KnotCloth, KnotSilk, KnotFold,
        ]);
    }
}
