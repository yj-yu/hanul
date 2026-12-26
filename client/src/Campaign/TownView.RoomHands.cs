using Godot;
using Hanul.Client.Ui;

namespace Hanul.Client.Campaign;

public partial class TownView
{
    // The same floor coordinates as Furnish, measured from the back wall.
    // Face the tool at the end of the aisle. Keep the market's west loading
    // lane and the two ranks of the muster hall clear even when unoccupied.
    private const float PackSeconds = 2.5f;

    private sealed class WorkAisle
    {
        public readonly Vector2 Tool, Start;
        public readonly Vector2[] Steps;
        public readonly float Length, WalkSeconds, Pace;

        public WorkAisle((int X, int Y) tool, params (int X, int Y)[] steps)
        {
            Tool = new(tool.X, RoomWall + tool.Y);
            Start = RoomExitPoint + Vector2.Right * (steps[0].X > RoomWidth / 2f ? 12f : -12f);
            Steps = new Vector2[steps.Length];
            Vector2 from = Start;
            for (int i = 0; i < steps.Length; i++)
            {
                Steps[i] = new(steps[i].X, RoomWall + steps[i].Y);
                Length += from.DistanceTo(Steps[i]);
                from = Steps[i];
            }
            // Even in a small shop leave time to recognise the departing worker.
            WalkSeconds = Math.Max(2.5f, Length / (NpcSpeed * 2f));
            Pace = Length / WalkSeconds;
        }
    }
    private static readonly Dictionary<string, WorkAisle[]> WorkAisles = new()
    {
        ["market"] =
        [
            new((200, 96), (182, 96)),
            new((260, 110), (241, 110)),
            new((256, 40), (215, 110), (241, 76), (249, 54)),
            new((120, 100), (172, 111), (149, 105), (133, 78), (101, 80), (101, 100)),
            new((64, 40), (172, 111), (149, 105), (133, 78), (90, 52)),
            new((260, 110), (267, 134), (276, 112), (275, 80)),
        ],
        ["smithy"] =
        [
            new((160, 60), (179, 60)),
            new((60, 110), (79, 110)),
            new((260, 104), (241, 104)),
            new((160, 22), (113, 75), (132, 26)),
            new((40, 30), (61, 30)),
            new((280, 30), (212, 75), (257, 30)),
        ],
        ["temple"] =
        [
            new((160, 46), (148, 81), (133, 46)),
            new((90, 40), (93, 136), (107, 40)),
            new((230, 40), (231, 136), (230, 85), (214, 40)),
            new((24, 30), (93, 136), (44, 30)),
            new((296, 30), (231, 136), (276, 30)),
            new((90, 40), (93, 136), (72, 40)),
        ],
        ["tavern"] =
        [
            new((40, 40), (104, 134), (80, 95), (71, 47)),
            new((200, 66), (197, 124), (225, 66)),
            new((130, 66), (110, 135), (107, 100), (157, 80), (156, 66)),
            new((250, 104), (267, 134), (275, 104)),
            new((280, 12), (208, 124), (210, 88), (246, 69), (278, 52), (276, 26)),
            new((80, 14), (104, 134), (92, 55), (80, 31)),
        ],
        ["school"] =
        [
            new((130, 80), (148, 80)),
            new((190, 80), (172, 80)),
            new((130, 114), (113, 137), (105, 114)),
            new((190, 114), (207, 137), (215, 114)),
            new((36, 14), (87, 136), (87, 60), (62, 26)),
            new((284, 14), (233, 136), (233, 60), (256, 26)),
        ],
        ["office"] =
        [
            new((160, 50), (136, 50)),
            new((160, 50), (184, 50)),
            new((84, 16), (87, 87), (84, 35)),
            new((280, 14), (229, 87), (260, 18)),
            new((40, 30), (75, 87), (58, 30)),
            new((160, 24), (234, 88), (217, 42), (177, 24)),
        ],
        ["harbour"] =
        [
            new((200, 112), (210, 133), (218, 112)),
            new((140, 100), (133, 129), (122, 94)),
            new((250, 50), (177, 83), (198, 55), (225, 50)),
            new((60, 40), (172, 78), (94, 40)),
            new((250, 50), (284, 131), (277, 50)),
            new((250, 100), (265, 131), (268, 100)),
        ],
        ["barracks"] =
        [
            new((160, 30), (183, 72), (178, 30)),
            new((120, 30), (142, 45)),
            new((40, 24), (124, 68), (124, 46), (61, 46), (60, 36)),
            new((230, 24), (190, 65), (190, 42), (232, 34)),
            new((280, 24), (190, 65), (190, 46), (259, 46), (278, 38)),
            new((90, 24), (124, 68), (124, 43), (94, 34)),
        ],
    };

    // Take the west aisle around the occupied stools. The far side of the
    // first table is clear of the staff's posts and the shared supper bench.
    private static readonly WorkAisle InnGuestAisle = new((130, 66),
        (145, 139), (109, 133), (94, 91), (94, 55), (111, 38), (130, 38));
    private const float InnGuestWalkSeconds = 4f;
    private const int WorkPostCount = 6;
    private readonly List<RoomHand> _roomHands = new(WorkPostCount + 2);

    private readonly record struct RoomHand(Npc Person, Vector2 Feet, Vector2 Heading, float Walked, bool Moving, int Pose,
        float Packed = 0f, string? GuestTrade = null)
    {
        public void Deconstruct(out Npc person, out Vector2 feet) => (person, feet) = (Person, Feet);
    }

    // Reserve a post on arrival. Re-entering the room or a neighbour going
    // off duty must never send the remaining workers to different benches.
    private int FreeWorkPost(Vector2I door)
    {
        Span<int> used = stackalloc int[WorkPostCount];
        used.Clear();
        foreach (var npc in _npcs)
            if (npc.AtWork && npc.Work == door) used[npc.WorkPost]++;
        int best = 0;
        for (int i = 1; i < used.Length; i++)
            if (used[i] < used[best]) best = i;
        return best;
    }

    private bool TryRoomHand(Npc npc, out Vector2 feet)
    {
        foreach (var hand in _roomHands)
        {
            if (hand.Person != npc) continue;
            feet = hand.Feet;
            return true;
        }
        feet = default;
        return false;
    }

    private void RefreshRoomHands()
    {
        _roomHands.Clear();
        if (_inside is not { Venue: { } trade, Door: { } door }
            || !WorkAisles.TryGetValue(trade, out var aisles)) return;

        if (_innBreak is { } visit && VisitingInn(visit.Person, _inside))
            _roomHands.Add(InnGuestHand(visit));

        if (GuestAisles.TryGetValue(trade, out var aisle) && VisitingWorker(_inside) is { } worker)
            _roomHands.Add(VisitingHand(worker, trade, aisle));

        Vector2I tile = new(door.X, door.Y);
        int occupied = 0;
        // Give the walker we came in with first claim in a crowded shop.
        for (int pass = 0; pass < 2; ++pass)
        foreach (var npc in _npcs)
        {
            if ((npc == _followedWorker || npc == _callingHand) != (pass == 0)
                || !npc.AtWork || !npc.Indoors || npc.Id >= 0 || npc.Role != NpcRole.Folk
                || npc.Work != tile || npc.Trade != trade || npc.Stint <= 0 || !npc.LeavingWork && !DueAtWork(npc)) continue;
            int place = 1 << npc.WorkPost;
            if ((occupied & place) != 0) continue;
            occupied |= place;
            _roomHands.Add(WorkAtPost(npc, aisles[npc.WorkPost]));
        }
    }

    // Read the same route even while the player is outside. If closing
    // time catches a late arrival in the aisle, turn on the current step.
    private static float WorkAisleSeconds(Npc npc)
    {
        if (npc.Trade is not { } trade || !WorkAisles.TryGetValue(trade, out var aisles)) return 0f;
        var aisle = aisles[npc.WorkPost];
        float elapsed = Math.Max(0f, npc.StintLength - npc.Stint);
        return elapsed < aisle.WalkSeconds ? elapsed : aisle.WalkSeconds + PackSeconds;
    }

    private static RoomHand? WalkAisle(Npc npc, WorkAisle aisle, float distance, float stride, bool leaving)
    {
        Vector2 feet = aisle.Start;
        float walked = 0f;
        foreach (Vector2 step in aisle.Steps)
        {
            float length = feet.DistanceTo(step);
            if (distance < walked + length)
            {
                Vector2 heading = leaving ? feet - step : step - feet;
                feet = feet.MoveToward(step, distance - walked);
                return new RoomHand(npc, feet, heading, npc.Walked + stride, !UiFx.Still, -1, npc.LeavingWork ? 1f : 0f);
            }
            walked += length;
            feet = step;
        }
        return null;
    }

    private static RoomHand InnGuestHand(InnBreak visit)
    {
        var aisle = InnGuestAisle;
        float left = InnBreakSeconds - visit.Elapsed;
        bool leaving = left < InnGuestWalkSeconds;
        float distance = aisle.Length * Math.Min(visit.Elapsed, left) / InnGuestWalkSeconds;
        float stride = leaving ? 2f * aisle.Length - distance : distance;
        var rest = aisle.Steps[^1];
        return WalkAisle(visit.Person, aisle, distance, stride, leaving)
            ?? new RoomHand(visit.Person, rest, aisle.Tool - rest, 0f, false, -1);
    }

    private RoomHand WorkAtPost(Npc npc, WorkAisle aisle)
    {
        // Read the street clock in either direction. The last few seconds
        // retrace this very walk, without advancing the NPC a second time.
        float elapsed = Math.Max(0f, npc.StintLength - npc.Stint);
        bool leaving = npc.LeavingWork;
        float distance = (leaving ? npc.Stint : elapsed) * aisle.Pace;
        if (WalkAisle(npc, aisle, distance, elapsed * aisle.Pace, leaving) is { } walking) return walking;
        Vector2 feet = aisle.Steps[^1];

        if (leaving)
        {
            // Lift the tool first, then face the bend that leads to the door.
            float left = npc.Stint - aisle.WalkSeconds;
            float packed = UiFx.Still ? 1f : Mathf.SmoothStep(0f, PackSeconds * .6f, PackSeconds - left);
            var bend = aisle.Steps.Length > 1 ? aisle.Steps[^2] : aisle.Start;
            return new(npc, feet, (packed >= 1f ? bend : aisle.Tool) - feet, 0f, false, -1, packed);
        }

        return WorkAtTool(npc, aisle, elapsed - aisle.WalkSeconds, npc.Trade);
    }

    private static RoomHand WorkAtTool(Npc npc, WorkAisle aisle, float atTool, string? trade)
    {
        // Work on arrival, then pause between turns as the keeper does.
        // Ordinary outfits carry a short reach in the same eight frames.
        (float cycle, float rate) = trade switch
        {
            "smithy" => (6.8f, 5.5f),
            "market" or "tavern" => (10f, 6f),
            "harbour" => (11.4f, 5f),
            "temple" => (12f, 5f),
            _ => (10f, 5f),
        };
        Vector2 feet = aisle.Steps[^1];
        int pose = (int)(atTool % cycle * rate);
        return new(npc, feet, aisle.Tool - feet, 0f, false, UiFx.Still || pose >= 8 ? -1 : pose);
    }

    private RoomHand FaceRoomHand(RoomHand hand) => !hand.Person.LeavingWork && (_streetSpeaker == hand.Person
        || _callingHand == hand.Person && (hand.Person.AtWork || !hand.Moving))
        ? hand with { Heading = _streetSpeaker == hand.Person && _turnedAway ? hand.Feet - _hero : _hero - hand.Feet, Moving = false, Pose = -1 }
        : hand;

    // Carry the street tool through the aisle. At the bench the same hand
    // reaches towards the fixture on the worker's existing eight-frame beat.
    private readonly Dictionary<Npc, (int Slot, Rect2 Bounds)> _handToolSlots = new(WorkPostCount);
    private void StagePostTool(TownSpatialView? view, Node2D? flat, RoomHand hand, bool left, bool rear, Color tint)
    {
        if (!hand.Person.AtWork && hand.GuestTrade == null)
        {
            if (_innBreak is { } visit && visit.Person == hand.Person && visit.Elapsed >= InnGuestWalkSeconds
                && visit.Elapsed < InnBreakSeconds - InnGuestWalkSeconds)
                StageLunchBowl(view, flat, hand, left, tint, visit.Elapsed - InnGuestWalkSeconds);
            return;
        }
        string? trade = hand.GuestTrade ?? hand.Person.Trade;
        bool working = hand.Pose >= 0 && !UiFx.Still && !GameOptions.LowGraphics;
        float reach = working ? Mathf.Sin(Mathf.Pi * hand.Pose / 7f) : 0f;
        float scale = view == null ? 1f : WindowRiceScale;
        float side = (left ? -1f : 1f) * ((rear ? 8.5f : 7f) + reach * 2.5f) * scale;
        float height = (hand.Moving ? 11f : 9.5f + reach * (trade == "smithy" ? 5 : 2)) * scale;
        // A departing worker carries the tool beside the shoulder, leaving
        // the face visible and the actual grip available for a click.
        if (hand.Person.LeavingWork)
        {
            side += (left ? -2.5f : 2.5f) * hand.Packed * scale;
            height = Mathf.Lerp(9.5f, 15f, hand.Packed) * scale;
        }
        else if (_callingHand == hand.Person) height = 6.5f * scale;
        var art = WorkGearArt(trade, left, held: hand.Moving || hand.Packed > 0f);
        if (view != null)
        {
            var (_, bounds, _) = view.StageHeldMeasure(art, hand.Feet, view.RiceGroundRight * side, rear, height, scale, HandLoadTint(tint));
            _handToolSlots[hand.Person] = (view.StreetSpriteCount - 1, bounds);
        }
        else
        {
            var corner = (hand.Feet + new Vector2(side, -height) - art.GetSize() * .5f).Round();
            flat!.DrawTexture(art, corner);
            if (hand.GuestTrade != null)
                _flatVisitorTool = new(art, new Rect2(corner, art.GetSize()), hand.Feet.Y, -1);
        }
    }

    private void StageRoomHands(TownSpatialView view, Color tint)
    {
        _handToolSlots.Clear();
        foreach (var worker in _roomHands)
        {
            var hand = FaceRoomHand(worker);
            var npc = hand.Person;
            var (left, rear) = FacingAlong(view.FieldDirection(hand.Heading), hand.Heading.X < 0, false);
            Color light = tint;
            if (hand.GuestTrade != null && hand.Feet.Y > RoomHeight)
            {
                Color street = TownSpatialView.OutdoorActorMoonlight(TownTint(Hour) * _grade,
                    TownSpatialView.OutdoorNightStrength(Hour));
                light = tint.Lerp(street, .8f * Mathf.SmoothStep(RoomHeight, RoomHeight + 18f, hand.Feet.Y));
            }
            AddSpatialPerson(view, npc.Culture, hand.Feet, left, hand.Walked, hand.Moving, light, npc.Look,
                HallPerson(npc), rear, npc.CostumeTrade, workPose: hand.Pose, paletteSeed: npc.Id >= 0 ? npc.Id : npc.Serial);
            StagePostTool(view, null, hand, left, rear, light);
        }
    }

    private void QueueRoomHands(Node2D canvas, List<(float Y, Action Draw)> order)
    {
        _flatVisitorTool = null;
        foreach (var worker in _roomHands)
        {
            var hand = FaceRoomHand(worker);
            var npc = hand.Person;
            var (left, rear) = FacingAlong(hand.Heading, hand.Heading.X < 0, false);
            order.Add((hand.Feet.Y, () =>
            {
                DrawPerson(canvas, npc.Culture, hand.Feet, left, hand.Walked, hand.Moving,
                    look: npc.Look, person: HallPerson(npc), trade: npc.CostumeTrade, rear: rear,
                    workPose: hand.Pose, paletteSeed: npc.Id >= 0 ? npc.Id : npc.Serial);
                StagePostTool(null, canvas, hand, left, rear, Colors.White);
            }));
        }
    }
}
