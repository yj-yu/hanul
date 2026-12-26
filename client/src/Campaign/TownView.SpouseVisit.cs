using Godot;
using Hanul.Sim.Campaign;
using Hanul.Sim.Campaign.People;
using Hanul.Sim.Content;

namespace Hanul.Client.Campaign;

public partial class TownView
{
    private sealed record StreetMeeting(Npc Left, Npc Right, Vector2I Lane, bool Decorate, ulong Layout, StreetPair Pair);
    private StreetMeeting? _streetMeeting;

    // The two feet are less than fourteen pixels from the gate walk-in point. Their separation
    // also reads across the default camera yaw. Walking away never makes them follow the hero.
    private static readonly Vector2 MeetingShoulder = new(13f, -3.5f);

    private readonly record struct StreetPair(int Left, int Right, int ArrivingFrom, bool Ashore = false, Testimony? Account = null);

    private StreetPair? LocalVisit(CampaignRun run)
    {
        if (!run.HeroMode || run.World.SpouseVisitFor(run.HeroId) is not { } visit)
            return null;
        if (visit.From == _region && run.AtMissedCrossing(visit))
            return new StreetPair(visit.OtherVisitor, visit.Visitor, visit.To, Ashore: true);
        if (visit.Stage != VisitStage.Together || visit.To != _region || run.Hero is not { } hero || run.StationaryTownOf(hero) != _region
            || run.World.CharacterById(visit.Host) is not { } host || host.Spouse != visit.Visitor
            || run.World.CharacterById(visit.Visitor) is not { } guest || guest.Spouse != host.Id
            || !CanShowResident(host) || !CanShowResident(guest)
            || run.World.IsWorkingMarketShift(host) || run.World.IsWorkingMarketShift(guest))
            return null;
        return new StreetPair(visit.Host, visit.Visitor, visit.From);
    }

    // Reserve both named slots when the player walks in. An arrival while the street is open
    // instead walks from the real entrance, reusing anyone already on the street.
    private int PlaceStreetPair(CampaignRun run, bool entering)
    {
        if (entering)
            _streetMeeting = null;
        // Match the priority of the testimony card on the map when a visit overlaps.
        var current = LocalTestimony(run) ?? LocalVisit(run);
        if (_streetMeeting is { } old)
        {
            if (current == old.Pair && old.Layout == _signature)
                return 0;

            // The relief shift can end mid-sentence. Keep both speakers in place, update the rack,
            // and let E ask the listener how the watch ended once the player closes the current line.
            if (old.Layout == _signature && current is { Account: { } next } updated
                && old.Pair.Account is { } previous && previous.Opened == next.Opened
                && old.Pair.Left == updated.Left && old.Pair.Right == updated.Right)
            {
                _streetMeeting = old with { Pair = updated };
                old.Right.Talked = 0;
                return 0;
            }

            _streetMeeting = null;
            foreach (Npc person in new[] { old.Left, old.Right })
            {
                person.NewsAtHand = false;
                person.Path.Clear();
                if (_chatNpc == person)
                    EndChat();
            }
        }
        if (current is not { } visit || Inside || Building || Chatting || FindMeetingLane(visit.Account.HasValue) is not { } spot)
            return 0;

        int added = 0;
        var left = Join(visit.Left, -1);
        var right = Join(visit.Right, visit.ArrivingFrom);
        if (!CanReach(left) || !CanReach(right))
            return added;

        _streetMeeting = new StreetMeeting(left, right, spot.Lane, spot.Decorate, _signature, visit);
        if (entering)
            _hero = TileCentre(spot.Lane);
        Approach(left, -MeetingShoulder);
        Approach(right, MeetingShoulder);
        return added;

        Npc Join(int id, int from)
        {
            if (_npcs.Find(n => n.Id == id) is { } resident)
                return resident;
            AddNamedResident(run.World.CharacterById(id)!, entering ? -1 : from);
            added++;
            return _npcs[^1];
        }

        bool CanReach(Npc npc) => entering || TileOf(npc.Position) == spot.Lane
            || PathTo(TileOf(npc.Position), spot.Lane).Count > 0;

        void Approach(Npc npc, Vector2 shoulder)
        {
            UpdateResidentMarketShift(npc, run.World.CharacterById(npc.Id)!);
            npc.Wait = 0;
            npc.Talked = 0;
            npc.NewsAtHand = false;
            npc.BringingNews = false;
            npc.OnNewsRoute = false;
            npc.Jitter = Vector2.Zero;
            _barks.RemoveAll(b => b.Npc == npc);
            if (entering)
                npc.Position = TileCentre(spot.Lane) + shoulder;
            else
                npc.Path = PathTo(TileOf(npc.Position), spot.Lane);
        }
    }

    // Give the two introductions priority without the courier lamps, which would hide their faces.
    private bool WaitingToSpeak(Npc npc) => _streetMeeting is { } pair
        ? npc == pair.Left || npc == pair.Right
        : npc.NewsAtHand && (npc == _hearthNeighbour || IsPassGuest(npc.Id));

    private bool WalkToMeeting(Npc npc, float delta)
    {
        if (_streetMeeting is not { } pair || npc != pair.Left && npc != pair.Right)
            return false;
        if (npc == _chatNpc)
            return true;

        Vector2 centre = TileCentre(pair.Lane);
        // Chatting with an arriving visitor clears their route. Rejoin the street before
        // stepping sideways, so an early conversation cannot send them through houses.
        if (npc.Path.Count == 0 && npc.Position.DistanceSquaredTo(centre) > Tile * Tile)
        {
            npc.Path = PathTo(TileOf(npc.Position), pair.Lane);
            if (npc.Path.Count == 0)
                return true;
        }
        float pace = NpcSpeed * delta;
        if (npc.Path.Count != 0)
        {
            WalkNpcRoute(npc, pace);
            return true;
        }

        Vector2 side = npc == pair.Left ? -MeetingShoulder : MeetingShoulder;
        Vector2 goal = centre + side;
        if (npc.Position != goal)
        {
            Vector2 next = npc.Position.MoveToward(goal, pace);
            npc.FaceAlong(goal - npc.Position);
            npc.Walked += next.DistanceTo(npc.Position);
            npc.Position = next;
            npc.Moving = true;
        }
        else
            npc.FaceAlong(-side);
        return true;
    }

    // StartPoint can itself be an exit on an oblique wall. Pick a connected lane just inside,
    // leaving room for the hero's E prompt. On a cramped street omit the lantern stands.
    private (Vector2I Lane, bool Decorate)? FindMeetingLane(bool testimony)
    {
        TownPlan plan = _plan!;
        var gate = TileOf(StartPoint());
        bool[]? inside = plan.Walled ? plan.Inside() : null;
        (Vector2I, bool)? best = null;
        int score = int.MaxValue;
        int radius = testimony ? 11 : 7;
        int maxSteps = testimony ? 18 : 12;
        for (int y = gate.Y - radius; y <= gate.Y + radius; y++)
        {
            for (int x = gate.X - radius; x <= gate.X + radius; x++)
            {
                var tile = new Vector2I(x, y);
                if (!plan.InBounds(x, y) || !_street[Index(tile)] || IsTownExit(tile)
                    || plan[x, y] == TownTile.Bridge || inside is not null && !inside[Index(tile)])
                    continue;
                Vector2 at = TileCentre(tile);
                if (!Open(at) || !Open(at - MeetingShoulder) || !Open(at + MeetingShoulder)
                    || FindNearbyDoor(at) is not null || _board is { } board && board.DistanceTo(at) < 14f
                    || _tideStaff is { } tide && tide.Approach.DistanceTo(at) < 13f
                    || _spots.Any(s => SpotPoint(s).DistanceTo(at) < SpotReach && SpotFresh(s)))
                    continue;
                // The five-place rack and cloth occupy the two outer shoulders of the lane.
                bool dress = testimony
                    ? Open(at + new Vector2(-28, 6)) && Open(at + new Vector2(19, -14))
                    : Open(at + new Vector2(-22, 4)) && Open(at + new Vector2(16, -12))
                        && Open(at + new Vector2(-4, -6));
                int cost = Math.Abs(x - gate.X) + Math.Abs(y - gate.Y);
                if (!dress)
                    cost += testimony ? 44 : 12;
                // A gate roof can hide a whole conversation, even several steps inside.
                cost += WallPenalty(tile);
                if (testimony && cost < score && BehindTree(at))
                    cost += 26;
                if (cost >= score)
                    continue;
                if (tile != gate)
                {
                    int steps = PathTo(gate, tile).Count;
                    if (steps == 0 || steps > maxSteps)
                        continue;
                }

                best = (tile, dress);
                score = cost;
            }
        }
        return best;

        bool BehindTree(Vector2 at)
        {
            // Avoid planting either speaker under a canopy in the default camera's sightline.
            Vector2 front = TownSpatialView.DefaultReliefForeground;
            foreach (Placed p in _placed)
            {
                if (!p.SpatialTree) continue;
                Vector2 offset = BillboardFeet(p) - at;
                if (offset.Dot(front) is > 0 and < 42 && Mathf.Abs(offset.Cross(front)) < 35)
                    return true;
            }
            return false;
        }

        int WallPenalty(Vector2I t)
        {
            int penalty = 0;
            for (int y = t.Y; y <= t.Y + 4; y++)
                for (int x = t.X - 1; x <= t.X + 3; x++)
                {
                    if (!plan.InBounds(x, y)) continue;
                    if (plan[x, y] is TownTile.Gate or TownTile.Tower) return 24;
                    if (plan[x, y] is TownTile.Wall) penalty = testimony ? 16 : 24;
                }
            return penalty;
        }

        bool Open(Vector2 at)
        {
            var tile = TileOf(at);
            return plan.InBounds(tile.X, tile.Y) && !HeroBlocked(at)
                && !_dressed.Contains((tile.X, tile.Y)) && plan[tile.X, tile.Y] is not (TownTile.Gate or TownTile.Bridge)
                && (_reliefSite is not { } cargo || cargo.DistanceTo(at) > 20f)
                && (_cityWorkNotice is null || _cityWorkSite is not { } work || work.DistanceTo(at) > 20f);
        }
    }

    private string? SpouseGreeting(Npc npc)
    {
        if (npc.Talked > 0 || _run is not { } run || LocalVisit(run) is not { } scene
            || run.World.SpouseVisitFor(run.HeroId) is not { } visit || run.World.CharacterById(npc.Id) is not { } speaker)
            return null;
        var aim = run.World.AimOf(speaker)?.Kind;
        if (scene.Ashore)
        {
            if (npc.Id == scene.Right)
                return Loc.F("저는 {0} 님 얼굴을 보고 왔는데… 제 옆 보따리는 끈도 그대로예요.", run.PersonName(visit.Host));
            if (npc.Id != scene.Left) return null;
            return aim == AimKind.Rank
                ? Loc.F("벼슬 때문에 안 갔다고요? 장수님이 떠나서 {0} 님이 당번을 섰잖아요.", run.PersonName(visit.Friend))
                : Loc.T("두 번째 배를 기다렸어요. 장수님이 여기 내리실 때까지는요.");
        }
        if (npc.Id == visit.Host)
        {
            if (visit.Round > 1)
                return Loc.F("아까는 제가 기다렸지요. 이번엔 {0} 님이 제 몫까지 맡아 주셨어요.", run.PersonName(visit.Friend));
            if (visit.Broken)
                return Loc.F("장수님이 비운 자리를 {0} 님이 메웠어요. 그 집도 오래 기다렸는데.", run.PersonName(visit.Friend));
            if (visit.Cover == visit.Hero)
                return aim == AimKind.Duty
                    ? Loc.F("장수님이 당번을 맡아 주셨는데도 자꾸 관아 쪽을 봐요. {0} 님이 웃네요.", run.PersonName(visit.Visitor))
                    : Loc.T("장수님 덕에 둘이 앉아 보따리를 풀 시간이 났어요.");
            return Loc.F("‘늦기 전에 가 봐.’ {0} 님이 제 장부를 덮었어요. 그 집도 기다리는 이가 있는데.", run.PersonName(visit.Friend));
        }
        if (npc.Id != visit.Visitor)
            return null;

        if (aim == AimKind.Rank)
        {
            if (speaker.HasTrait(CharacterTrait.Greedy))
                return Loc.T("녹봉을 타면 꼭 두 몫씩 떼어 뒀어요. 오늘은 둘이 쓸 수 있겠네요.");
            if (speaker.HasTrait(CharacterTrait.Stubborn))
                return Loc.T("벼슬길에 눈이 멀었다고요? 이 먼 길도 왔잖아요. 보고 싶어서.");
            return Loc.F("벼슬이 오르면 뭐 하나요. {0}에서 이 얼굴 한번 보러 오기도 힘든데.", run.RegionName(visit.From));
        }
        return Loc.F("올 때는 {0}에서 여기까지 참 멀었는데, 벌써 돌아갈 길이 아쉬워요.", run.RegionName(visit.From));
    }
}

internal sealed partial class TownSpatialView
{
    private Node3D? _visitLights;
    private Node3D? _visitKnot;
    private Vector2? _visitSite;

    // A pair of silk lanterns and their shared knot. All geometry is batched when the pair arrives.
    // The knot hangs from its own pivot, so neither light source nor stand shifts as the wind turns.
    internal void ShowSpouseLanterns(Vector2? site, float time)
    {
        if (_visitSite != site)
        {
            _visitSite = site;
            if (_visitLights is { } old)
            {
                _viewport.RemoveChild(old);
                old.QueueFree();
                _visitKnot = _visitLights = null;
            }
            if (site is { } centre)
                BuildSpouseLanterns(centre);
        }

        if (_visitKnot is { } knot)
            knot.Rotation = new Vector3(0, 0, 0.15f * Mathf.Sin(2.5f * time));
    }

    private void BuildSpouseLanterns(Vector2 centre)
    {
        var stand = new Node3D
        {
            Name = "TwoHouseholds",
            Position = Spatial(centre),
            Rotation = new Vector3(0, 0.572f, 0),
        };
        _viewport.AddChild(stand);
        _visitLights = stand;

        using var frame = FieldSurface();
        using var lamps = FieldSurface();
        using var tassel = FieldSurface();
        frame.SetMaterial(FabricMaterial());
        var light = FabricMaterial();
        light.ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded;
        lamps.SetMaterial(light);
        tassel.SetMaterial(light);

        var lacquer = new Color("#713732");
        var ink = new Color("#332339");
        var brass = new Color("#f9bd59");
        var coral = new Color("#ef5648");
        var blue = new Color("#1fa493");
        var linen = new Color("#fff3c9");
        foreach (int side in new[] { -1, 1 })
        {
            Vector3 foot = new(side * 22.5f, 0f, -6f);
            Vector3 arm = foot + Vector3.Up * 28;
            Vector3 hook = arm + Vector3.Right * (side * 5);
            Color silk = side < 0 ? blue : coral;
            Rod(frame, foot, arm + Vector3.Up * 2, 1.2f, lacquer);
            Rod(frame, foot, foot + Vector3.Up * 2, 4.4f, ink);
            Rod(frame, arm, arm + Vector3.Up * 1.6f, 1.8f, brass);
            Rod(frame, arm - Vector3.Right * (side * 1.5f), hook, 1f, ink);
            Rod(frame, hook, hook + Vector3.Down * 3, 0.6f, brass);
            // Octagonal paper ribs, a luminous belt and a fine silk fringe.
            var top = hook + Vector3.Down * 3f;
            Rod(frame, top, top + Vector3.Down, 3.5f, ink);
            Rod(lamps, top + Vector3.Down, top + Vector3.Down * 4.4f, 5.5f, silk);
            Rod(lamps, top + Vector3.Down * 4.4f, top + Vector3.Down * 7.5f, 5.5f, linen);
            Rod(lamps, top + Vector3.Down * 7.5f, top + Vector3.Down * 8, 5.5f, brass);
            Rod(frame, top + Vector3.Down * 8, top + Vector3.Down * 9, 3.5f, ink);
            Rod(lamps, top + Vector3.Down * 9, top + Vector3.Down * 12, 1.1f, silk);
            for (int j = 0; j < 6; j++)
            {
                Vector3 rib = top + Vector3.Right.Rotated(Vector3.Up, j * Mathf.Tau / 6) * 2.82f;
                Rod(frame, rib + Vector3.Down, rib + Vector3.Down * 8, 0.21f, lacquer);
            }
            // Silk bundle, crossed ties, and a sprig of plum by the foot of each stand.
            Vector3 bundle = foot + new Vector3(side * 5f, 0f, 3f);
            Rod(frame, bundle, bundle + Vector3.Up * 4f, 6f, silk);
            Rod(frame, bundle + Vector3.Up * 4f, bundle + Vector3.Up * 5f, 2.5f, linen);
            Rod(frame, bundle + new Vector3(-3, 4.05f, 0), bundle + new Vector3(3, 4.05f, 0), 0.6f, linen);
            var branch = foot + Vector3.Up * 3;
            for (int j = 1; j <= 3; j++)
            {
                var bud = branch + new Vector3(-side * 1.6f, 2.2f, j % 2 == 0 ? 1.6f : -1);
                Rod(frame, branch, bud, 0.58f, ink);
                Rod(lamps, bud, bud + Vector3.Up * 1.2f, 1.9f, j % 2 == 0 ? linen : coral);
                branch = bud;
            }
        }

        Vector3 Cord(float u) => new(22.5f * u, 24 + 4f * u * u, -6);
        for (int i = -8; i < 8; i++)
        {
            var a = Cord(i / 8f);
            var b = Cord((i + 1) / 8f);
            Rod(lamps, a, b, 0.41f, brass);
            if ((i & 1) == 1)
                Rod(lamps, a, a + Vector3.Down * 1.75f, 0.85f, i < 0 ? blue : coral);
        }

        _visitKnot = new Node3D { Position = Cord(0) };
        stand.AddChild(_visitKnot);
        foreach (int side in new[] { -1, 1 })
        {
            Vector3 loop = new(1.35f * side, -1.5f, 0);
            var silk = side < 0 ? blue : coral;
            Rod(tassel, Vector3.Zero, loop, 0.8f, silk);
            Rod(tassel, loop, Vector3.Down * 3, 0.8f, silk);
            Rod(tassel, Vector3.Down * 3, new Vector3(0.9f * side, -5.2f, 0), 0.8f, silk);
        }
        Finish(stand, frame);
        Finish(stand, lamps);
        Finish(_visitKnot, tassel);

        static void Finish(Node3D parent, SurfaceTool surface)
        {
            surface.GenerateNormals();
            parent.AddChild(new MeshInstance3D { Mesh = surface.Commit(), CastShadow = GeometryInstance3D.ShadowCastingSetting.Off });
        }

        static void Rod(SurfaceTool surface, Vector3 a, Vector3 b, float diameter, Color colour)
        {
            var axis = (b - a).Normalized();
            var radius = axis.Cross(Mathf.Abs(axis.Z) > 0.9f ? Vector3.Up : Vector3.Back).Normalized() * (diameter / 2);
            for (int i = 0; i < 8; i++)
            {
                var from = radius.Rotated(axis, Mathf.Tau * i / 8);
                var to = radius.Rotated(axis, Mathf.Tau * (i + 1) / 8);
                ColoredQuad(surface, a + from, a + to, b + from, b + to, colour);
                surface.AddVertex(a);
                surface.AddVertex(a + to);
                surface.AddVertex(a + from);
                surface.AddVertex(b);
                surface.AddVertex(b + from);
                surface.AddVertex(b + to);
            }
        }
    }
}
