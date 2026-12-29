using Godot;
using Hanul.Client.Ui;
using Hanul.Sim.Campaign;

namespace Hanul.Client.Campaign;

public partial class TownView
{
    // A search ends at a real resident's workplace. Reuse the ordinary
    // after-work route, so the same person can be followed, stopped and met.
    private sealed record SearchShift(Npc Person, Vector2I Stop, int Key)
    {
        public bool Working;
        public bool GreetedAtWork;
        public Placed? Entering;
        public Placed? LampPost;
        public float? WaitBeforeChat;
        public float? LampCentre;
        public float LampTime;
    }

    private SearchShift? _searchShift;
    private const float SearchWalkSpeed = 28f;

    private void BeginSearchShift(CampaignRun run, int id, bool rebuilding = false)
    {
        var npc = SearchNeighbour.TryRead(id, out var hand) ? FindSearchHand(hand) : _npcs.Find(n => n.Id == id);
        if (npc == null || !CanWaitForVisitor(npc) || !rebuilding && BusyAtStop(npc)) return;

        List<string> venues;
        if (npc.Id < 0)
        {
            if (!FreeToSearch(npc)) return;
            venues = SearchPosts(npc);
        }
        else
        {
            if (IsPassGuest(id) || ResidentForStop(npc) is not { Army: < 0 } person
                || run.World.IsBusy(person) || run.World.IsAsleep(person)) return;
            venues = ResidentVenues(person, rice: false);
            if (!venues.Contains("office")) venues.Add("office");
        }

        var saved = run.SearchWatchWalk(_region, id);
        var origin = npc.Position;
        // Look for an open shoulder only on first entry. A saved walker
        // already has a place on the street, even halfway round a bend.
        if (!rebuilding)
        {
            if (saved is { } walk)
            {
                var feet = new Vector2(walk.X16, walk.Y16);
                npc.Position = IsLocalStep(TileOf(feet)) ? feet : TileCentre(NearestStreet(TileOf(feet)));
            }
            else if (_roadGate is { } gate && _arrivalPending
                && !_npcs.Exists(n => n != npc && !n.Indoors && TileOf(n.Position) == gate.Arch))
                npc.Position = TileCentre(gate.Arch);
            else if (PartingLane(npc) is { } lane) npc.Position = TileCentre(lane);
            else return;
        }

        (List<Vector2I> Path, string? Venue)? trip = null;
        if (saved is { } previous)
        {
            var stop = new Vector2I(previous.ToX, previous.ToY);
            var from = TileOf(npc.Position);
            if (IsLocalStop(stop) && _townDoors.Find(p => p.Venue is { } key && venues.Contains(key)
                && Doorsteps(p).Contains(stop)) is { } door)
            {
                if (from == stop) trip = ([stop], door.Venue);
                else if (FolkPath(from, stop) is { } path) trip = (path, door.Venue);
            }
        }

        // An unfinished saved walk keeps its actual last stone. Only a
        // new route can try another stop if this doorway is crowded.
        var preferred = npc.Id < 0 ? HouseholdSearchDoor(venues) : null;
        trip ??= ResidentDoorRoute(npc, preferred, venues, nearby: false);
        if (trip is not { Venue: { } venue, Path: var route })
        {
            npc.Position = origin;
            return;
        }
        var turn = TileOf(npc.Position);
        // The door route can include the gate we are already standing on.
        // Face the first actual stride before the first frame is drawn.
        if (route.Count > 1 && npc.Position == TileCentre(route[0])) route.RemoveAt(0);
        Vector2 stride = TileCentre(route[0]) - npc.Position;
        if (stride.X != 0 && stride.Y != 0) route.Insert(0, turn);
        _searchShift = new(npc, route[^1], id);
        if (preferred != null && preferred.Venue == venue && Doorsteps(preferred).Contains(route[^1]))
            _searchShift.LampPost = preferred;
        StartAfterWorkRoute(npc, route, venue);
        // The bearer is already walking in from the road. Only someone
        // waiting inside town turns back to greet us before setting out.
        if (saved.HasValue || _arrivalPending && _roadGate?.Arch == turn) npc.Wait = 0;
        else npc.FaceAlong(_hero - npc.Position);
        RecordSearchStep(run, _searchShift);
    }

    private void RecordSearchStep(CampaignRun run, SearchShift shift)
    {
        Vector2I feet = (Vector2I)shift.Person.Position.Round();
        run.MoveSearchWatch(_region, shift.Key, feet.X, feet.Y, shift.Stop.X, shift.Stop.Y);
    }

    // Both the street and the window onto it advance this one route. Check
    // the last footfall, since a change of job can also empty the path.
    private bool StepSearchShift(Npc npc, float delta)
    {
        if (_searchShift is not { } shift || npc != shift.Person || _run is not { } run) return false;
        if (!CanWaitForVisitor(npc) || npc.Path != npc.AfterWorkRoute
            || (shift.Working ? !RestingAfterWork(npc) : !WalkingAfterWork(npc) || !run.OnSearchShift(_region, shift.Key)))
        {
            _searchShift = null;
            npc.AfterWorkRoute = null;
            npc.AfterWorkVenue = null;
            return false;
        }
        // A real conversation may occupy this resident for a while. Keep
        // their next turn and hand load intact until they are free again.
        if (!AcceptsWorldInput || Building || InnOpen || npc == _chatNpc || npc == _streetSpeaker
            || !shift.Working && run.ReturnedSearcher(_region) != shift.Key) return true;
        // EndChat gives passers-by a short pause. This worker still owes
        // the visitor the rest of the stop and the choice to enter together.
        if (shift.WaitBeforeChat is { } remaining)
        {
            shift.WaitBeforeChat = null;
            npc.Wait = remaining;
            if (_lastVisitor == npc && _walkPath.Count == 0 && WorkDoorWith(npc) != null)
                _restPartner = npc;
        }
        // Talking holds the stop above. Standing by the door still lets
        // the bearer finish the shift and go inside. Complete the walk
        // even on frames where the walk clock trails the wait clock.
        if (npc.Wait > 0)
        {
            if (shift.Working && npc.Wait <= 3f && StepToWorkDoor(shift, delta)) return true;
            npc.Wait -= delta;
            return true;
        }

        Vector2 before = npc.Position.Round();
        WalkNpcRoute(npc, SearchWalkSpeed * ResidentWalkTime(delta));
        if (npc.Path.Count != 0)
        {
            if (npc.Position.Round() != before) RecordSearchStep(run, shift);
            return true;
        }
        if (npc.Position != TileCentre(shift.Stop)) return false;

        shift.Working = true;
        RestAtAfterWorkStop(npc);
        run.FinishSearchWatch(_region, shift.Key);
        shift.LampPost = WorkStop(npc);
        if (npc.Id >= 0 && (run.RecentHost(_region) is not { } visit || visit.Person == npc.Id
            && visit.FirstBowl == null && visit.SecondBowl == null && !SharedTableToday(npc)
            && run.RecentRiceHandoff(_region)?.Receiver != npc.Id))
            run.LastHostStop = new(run.HeroId, npc.Id, _region, run.World.Day, _signature,
                shift.Stop.X, shift.Stop.Y, npc.AfterWorkVenue);
        if (_inside != null && VisitingWorker(_inside) == null) ReceiveWorker(_inside);
        return true;
    }

    // The pennant and the resident retain their road colours. Only the
    // hand load changes when the walker reaches the actual door.
    private static ImageTexture? _leftSearchLamp;

    private static ImageTexture SearchLampArt(bool left)
    {
        var lamp = (ImageTexture)TownSpatialView.PorterTexture(grain: false, lead: true);
        if (!left) return lamp;
        if (_leftSearchLamp != null) return _leftSearchLamp;
        using var art = lamp.GetImage();
        art.FlipX();
        return _leftSearchLamp = ImageTexture.CreateFromImage(art);
    }

    // Turning back to the traveller moves the sleeve inwards. Keep the
    // staff in the same outside hand on both sides of the gate.
    internal static Vector2 SearchLampGrip(bool turned)
    {
        var offset = TownSpatialView.PorterOffset(grain: false, lead: true);
        if (turned) offset.X -= 4f;
        return offset;
    }

    private void StageSearchGear(TownSpatialView? view, Node2D? flat, SearchShift shift, bool left, Color lit, Vector2? window)
    {
        var npc = shift.Person;
        bool facingLeft = left;
        // Keep the light and the staff outside the pair even as the street
        // camera eases into the conversation or the walker turns to listen.
        if (window == null && (npc == _chatNpc || npc == _streetSpeaker
            || npc.Position.DistanceSquaredTo(_hero) <= ChatReach * ChatReach))
        {
            left = view != null ? view.GroundToView(npc.Position).X < view.GroundToView(_hero).X
                : npc.Position.X < _hero.X;
        }

        var offset = SearchLampGrip(!shift.Working && facingLeft != left);
        if (left) offset.X = -offset.X;
        // The cage sits off centre on the pole. Move the light itself
        // through the turn, then mirror the grip around that same point.
        const float cage = 2.5f;
        bool passing = false;
        if (!shift.Working && !window.HasValue && !UiFx.Still)
        {
            float centre = offset.X + (left ? -cage : cage);
            if (shift.LampCentre is { } old)
                centre = Mathf.MoveToward(old, centre, Math.Min(5.25f, (_time - shift.LampTime) * 52.5f));
            shift.LampCentre = centre;
            shift.LampTime = _time;
            passing = Math.Abs(centre) < 3f;
            left = centre < 0f;
            offset.X = centre + (left ? cage : -cage);
        }
        else shift.LampCentre = null;
        if (shift.Working)
        {
            offset.Y = -10f;
            if (!UiFx.Still && !GameOptions.LowGraphics && npc != _chatNpc && npc != _streetSpeaker)
                offset.Y -= 2f * Mathf.Max(0f, Mathf.Sin(_time * 3.5f));
        }
        else if (npc.Moving && !UiFx.Still && !GameOptions.LowGraphics)
            offset.Y += .65f * Mathf.Sin(npc.Walked * Mathf.Tau / 24f);

        if (!shift.Working && !window.HasValue && !GameOptions.LowGraphics)
        {
            var flame = offset + new Vector2(left ? -cage : cage, 4f);
            float night = TownSpatialView.OutdoorNightStrength(Hour);
            if (view != null) view.ShowSearchLeadGlow(npc.Position, flame, night);
            else if (flat != null)
                flat.DrawTextureRect(WorldLight.Glow, new Rect2(npc.Position + flame - Vector2.One * 12f, Vector2.One * 24f),
                    false, new Color(1f, .55f, .14f, .22f + .2f * night));
        }
        var art = shift.Working ? WorkGearArt(npc.AfterWorkVenue, left) : SearchLampArt(left);
        _workGear[npc] = DrawHeldBowl(view, flat, npc, window ?? npc.Position, offset.X, -offset.Y, art,
            passing, shift.Working ? lit : Colors.White, window.HasValue);
    }

    private string? SearchShiftGreeting(Npc npc)
    {
        if (_searchShift is not { } shift || shift.Person != npc) return null;
        if (shift.Working && shift.Entering == null) shift.WaitBeforeChat ??= npc.Wait;
        if (shift.Working ? shift.GreetedAtWork : npc.Talked != 0) return null;
        if (!shift.Working) return Loc.IsEnglish
            ? $"Back to the {AfterWorkPlace(npc)} for me. I'll put the lantern away there."
            : $"이제 {AfterWorkPlace(npc)} 쪽으로 가요. 이 등도 거기다 걸어 둬야죠.";
        shift.GreetedAtWork = true;
        return (npc.AfterWorkVenue, Loc.IsEnglish) switch
        {
            ("market", false) => "등은 내려놨어요. 비워 둔 좌판에 물건부터 다시 펴야죠.",
            ("market", true) => "I've put the lantern away. Time to lay out my stall again.",
            ("tavern", false) => "등은 껐어요. 이번엔 부엌에 불을 지펴야죠.",
            ("tavern", true) => "The lantern's out. Time to light the kitchen fire.",
            ("school", false) => "이제 아이들한테 큰길에서 길 잃지 않는 법도 가르쳐야겠어요.",
            ("school", true) => "I'll teach the children how to find their way on the road.",
            ("temple", false) => "길에서 쓰던 등잔에 기름을 채워 두고 있어요.",
            ("temple", true) => "I'm refilling the lamp we took on the road.",
            (_, false) => "큰길에서 본 걸 적어 두려고요. 다음 당번이 읽을 수 있게요.",
            (_, true) => "I'm writing down what we saw on the road for the next watch.",
        };
    }
}
