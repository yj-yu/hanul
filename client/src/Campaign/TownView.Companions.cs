using Godot;
using Hanul.Sim.Campaign;
using Hanul.Sim.Campaign.People;

namespace Hanul.Client.Campaign;

public partial class TownView
{
    private readonly List<Npc> _streetCompanions = new(CampaignWorld.MaxCompanions);
    private Vector2 _streetHeading;
    private sealed record GateWaiter(Npc Person, Vector2I Lane, ulong Layout);
    private GateWaiter? _parted;

    // The riders come in with us. Leave all the local slots available for
    // people we came to see, including the person who declined our offer.
    private void PlaceStreetCompanions()
    {
        _streetHeading = EntryDirection;
        _parted = null;
        if (_run is not { Hero: { IsAlive: true } } run) return;
        int slot = 0;
        foreach (var person in run.World.People.Where(IsOurCompanion).OrderBy(p => PayRank(run.DayPay(p.Id))))
        {
            if (!CanShowResident(person) || _npcs.Exists(n => n.Id == person.Id)) continue;
            Vector2 place = CompanionShoulder(slot++, run.DayPay(person.Id));
            bool beside = place != _hero && ClearOfResidents(place);
            AddNamedResident(person, meeting: beside ? TileOf(place) : NeighbourStreet());
            if (beside && CanWaitForVisitor(_npcs[^1]))
                _npcs[^1].Position = place;
        }
    }

    private bool IsOurCompanion(Character? person) =>
        person is { Post: CharacterPost.Companion, Follows: >= 0 } && person.Follows == _run!.HeroId;

    private bool HasVisitorSpace() =>
        _npcs.Count(n => n.Id >= 0 && !IsOurCompanion(_run!.World.CharacterById(n.Id))) < ResidentSlots + VisitorSlots;

    private bool JoinsStreetWalk(Npc npc) => npc.Id >= 0 && _run is { } run
        && run.World.CharacterById(npc.Id) is { IsAlive: true } person && IsOurCompanion(person)
        && CanWaitForVisitor(npc) && npc != _approachingLead?.Speaker
        && !run.World.IsBusy(person) && !run.World.IsAsleep(person);

    // The departing companion keeps their street identity. Only the first
    // frame of a return may put them directly at the gate.
    private int PlaceStranded(CampaignRun run, bool entering)
    {
        int id = run.StrandedAt(_region);
        if (_parted is { } last && last.Person.Id == id && last.Layout == _signature && _npcs.Contains(last.Person))
            return 0;
        _parted = null;
        if (id < 0 || IsPassGuest(id) || run.World.CharacterById(id) is not { } person
            || !CanShowResident(person)) return 0;

        var walker = _npcs.Find(n => n.Id == id);
        if (PartingLane(walker) is not { } lane) return 0;
        bool added = walker == null;
        if (walker == null)
        {
            AddNamedResident(person, meeting: lane);
            walker = _npcs[^1];
        }
        _parted = new GateWaiter(walker, lane, _signature);
        if (entering && FreeToPart(walker))
        {
            walker.Position = TileCentre(lane);
            walker.FaceAlong(_hero - walker.Position);
        }
        return added ? 1 : 0;
    }

    // Choose paving inside the arch, off the main arrival file if there
    // is room. The two watch fires and the doorways keep their own space.
    private Vector2I? PartingLane(Npc? walker)
    {
        var plan = _plan!;
        var landing = RoadLanding(inset: 1);
        var entry = TileOf(landing);
        var front = TownSpatialView.DefaultReliefForeground;
        bool[]? inside = plan.Walled ? plan.Inside() : null;
        Vector2I? best = null;
        float cost = float.PositiveInfinity;
        for (int y = -5; y <= 3; ++y)
        for (int x = -5; x <= 5; ++x)
        {
            var tile = entry + new Vector2I(x, y);
            if (tile == entry || !plan.InBounds(tile.X, tile.Y) || !_street[Index(tile)] || IsTownExit(tile)
                || (inside != null && !inside[Index(tile)])) continue;
            Vector2 feet = TileCentre(tile);
            if (!ClearPost(feet) || FindNearbyDoor(feet) != null || _tideStaff?.Foot.DistanceTo(feet) < Tile
                || feet.DistanceTo(Inside ? _streetHero : _hero) < 14
                || _innerPosts.Any(p => p is { } post && (post.Feet.DistanceTo(feet) < 13 || post.Hearth.DistanceTo(feet) < 13))
                || _npcs.Exists(n => n != walker && !n.Indoors && n.Position.DistanceTo(feet) < 13)) continue;

            Vector2 gap = feet - landing;
            float score = Math.Abs(gap.Length() - 23f) + (x == 0 ? 6f : 0f)
                + Math.Max(0, 16f - Math.Abs(gap.Cross(front)))
                + (gap.Length() > ChatReach || !OpenHostLane(landing, feet) ? 30f : 0f);
            if (score >= cost || FolkPath(entry, tile) == null) continue;
            (best, cost) = (tile, score);
        }
        return best;
    }

    private bool FreeToPart(Npc npc) => npc.Pay is { Left: true } && CanWaitForVisitor(npc)
        && npc != _unloader && npc != _approachingLead?.Speaker && !IsPassGuest(npc.Id);

    private bool WalkToGate(Npc npc, float delta)
    {
        if (_parted is not { } stop || stop.Person != npc || !FreeToPart(npc)) return false;
        if (npc == _chatNpc || npc == _streetSpeaker) return true;
        if (npc.Position == TileCentre(stop.Lane))
        {
            npc.FaceAlong(!Inside && npc.Position.DistanceTo(_hero) < 42f ? _hero - npc.Position : Vector2.Down);
            return true;
        }
        if (npc.Path.Count == 0 || npc.Path[^1] != stop.Lane || npc.Jitter != Vector2.Zero)
        {
            var from = TileOf(npc.Position);
            var path = PathTo(from, stop.Lane, streetsOnly: false);
            if (from != stop.Lane && path.Count == 0) return false;
            path.Insert(0, from);
            npc.Path = path;
            npc.Jitter = Vector2.Zero;
        }
        WalkNpcRoute(npc, NpcSpeed * 1.4f * delta);
        return true;
    }

    private Npc? WaitingByGate => _parted is { } stop && stop.Person.Position == TileCentre(stop.Lane)
        && _hero.DistanceTo(stop.Person.Position) <= ChatReach && FreeToPart(stop.Person)
        && OpenHostLane(_hero, stop.Person.Position) ? stop.Person : null;

    private CompanionPay? StreetReceipt(Npc npc)
    {
        if (Building || npc == _unloader || npc.Pay is not { } pay || _framedSpeaker != null && _framedSpeaker != npc) return null;
        if (pay.Left) return _parted?.Person == npc && FreeToPart(npc) ? pay : null;
        return JoinsStreetWalk(npc) && !IsPassGuest(npc.Id) ? pay : null;
    }

    private float PayElapsed(Npc npc) => npc.PaySince is { } start ? _time - start : -1f;

    // A click on the hand belongs to the walker, not to a neighbour whose
    // centre happens to be closer. Remember the feet from the last rendered
    // frame, including when low graphics skips a street update.
    private readonly List<(Npc Person, Vector2 Feet, Vector2 Hand)> _purseHits = new(CampaignWorld.MaxCompanions + 1);

    private bool TryPurseOwner(Vector2 pointer, out Npc? owner)
    {
        owner = null;
        if (_purseHits.Count == 0) return false;
        var view = SpatialActive ? _spatial : null;
        Vector2 body = new(12f, 18f), centre = PersonSpriteOffset * PersonScale;
        float nearest = float.PositiveInfinity;
        foreach (var (npc, feet, hand) in _purseHits)
        {
            if (npc.Indoors || !_npcs.Contains(npc) || !ResidentStillHere(npc)) continue;
            // The moving purse alone is not a target halfway through a throw.
            if (!Hit(feet, body, centre, out float depth)
                && (hand.LengthSquared() > 15 * 15 || !Hit(feet, new(9f, 11f), hand, out depth))) continue;
            if (depth >= nearest) continue;
            (owner, nearest) = (npc, depth);
        }
        if (owner == null) return false;

        foreach (var other in _npcs)
        {
            if (other == owner || other.Indoors || _conversationCutaway.Contains(other)
                || !Hit(other.Position, body, centre, out float depth) || depth >= nearest) continue;
            (owner, nearest) = (other, depth);
        }
        if (Hit(view == null ? _hero : _framedHero, body, centre, out float heroDepth) && heroDepth <= nearest
            || view?.HitsFoodStall(pointer, nearest) == true) owner = null;
        return true;

        bool Hit(Vector2 feet, Vector2 size, Vector2 offset, out float depth)
        {
            if (view != null) return view.TrySpritePixel(pointer, feet, size, offset, out _, out depth);
            depth = -feet.Y;
            return new Rect2(feet + offset - size * .5f, size).HasPoint(ToWorld(pointer));
        }
    }

    // A paid walker keeps the near shoulder. A walker still owed silver
    // lets the rest of the company pass, but stays within a click on the road.
    private static int PayRank(CompanionPay? pay) => pay == null ? 1 : pay.Paid ? 0 : 2;

    private Vector2 CompanionShoulder(int slot, CompanionPay? pay)
    {
        // Pavement can be narrower than the walkable ground. Keep the
        // file on it past roadside trees and fold in under a narrow gate.
        bool paved = _street[Index(TileOf(_hero))];
        var (back, across, gap) = pay switch
        {
            { Paid: true } => (9f, 14f, 16f),
            { Paid: false } => (27f, 17f, 32f),
            _ => (16f, 14f, 18f),
        };
        Vector2 rear = _hero - _streetHeading * (back + slot / 2 * 18f);
        Vector2 side = _streetHeading.Orthogonal() * (slot % 2 == 0 ? across : -across);
        if (Free(rear + side)) return rear + side;
        Vector2 single = _hero - _streetHeading * (gap + slot * 18f);
        if (Free(single)) return single;
        // The first step inside the gate may have no street behind it.
        // Fold onto the inner paving until the rear rank clears the arch.
        Vector2 beside = _hero + side.Normalized() * (gap + slot / 2 * 18f);
        if (Free(beside)) return beside;
        Vector2 forward = _hero + _streetHeading * (gap + slot * 18f);
        return !_moving && Free(forward) ? forward : _hero;

        bool Free(Vector2 feet)
        {
            Vector2I tile = TileOf(feet);
            return _plan!.InBounds(tile.X, tile.Y) && (!paved || _street[Index(tile)])
                && !_dressed.Contains((tile.X, tile.Y)) && OpenHostLane(_hero, feet, stayInside: true);
        }
    }

    private void WalkStreetCompanions(float delta)
    {
        if (_moving) _streetHeading = _heroHeading;
        if (_streetCompanions.Count == 0) return;
        // The order of encounters need not match the marching order on the road.
        if (_streetCompanions.Count > 1) _streetCompanions.Sort(static (a, b) =>
            (PayRank(a.Pay), a.Id).CompareTo((PayRank(b.Pay), b.Id)));
        Vector2 lead = _hero;
        for (int i = 0; i < _streetCompanions.Count; ++i)
        {
            Npc npc = _streetCompanions[i];
            if (npc != _chatNpc && npc != _streetSpeaker && npc != _lastVisitor)
                WalkAtShoulder(npc, lead, CompanionShoulder(i, npc.Pay), delta);
            lead = npc.Position;
        }
    }

    private void WalkAtShoulder(Npc npc, Vector2 lead, Vector2 shoulder, float delta)
    {
        Vector2 from = npc.Position;
        if (_rejoining is { } meeting && meeting.Worker == npc)
        {
            if (_moving || _hero != meeting.Hero || _delivery?.Partner != npc.Id) _rejoining = null;
            else shoulder = meeting.Place;
        }
        float stride = HeroSpeed * 1.4f * _run!.Time.LocalWalkMultiplier * Math.Min(delta, .1f);
        // Narrow streets collapse the pair into single file. Around a blind
        // bend use the same open tiles as a click, then rejoin on sight.
        bool wide = shoulder != _hero && lead.DistanceSquaredTo(shoulder) >= 12 * 12
            && OpenHostLane(from, shoulder);
        if (!wide && !OpenHostLane(from, lead))
        {
            var tile = TileOf(from);
            if (npc.Path.Count == 0 && (npc.Wait -= delta) <= 0f)
            {
                npc.Path = PathTo(tile, TileOf(lead), streetsOnly: false);
                if (npc.Path.Count != 0) npc.Path.Insert(0, tile);
                npc.Wait = .25f;
            }
            WalkNpcRoute(npc, stride);
            return;
        }
        npc.Path.Clear();
        npc.Jitter = Vector2.Zero;
        npc.Wait = 0;
        float gap = npc.Pay is { Paid: false } && lead == _hero ? 32f : 18f;
        Vector2 goal = wide ? shoulder : lead.MoveToward(from, gap);
        // If the hero reverses in a narrow lane, fall back into the space
        // they just left instead of stopping on their feet and taking E.
        if (!wide && from.DistanceSquaredTo(lead) < (gap - 4f) * (gap - 4f))
        {
            Vector2 behind = lead - _streetHeading * gap;
            if (OpenHostLane(from, behind, stayInside: true)) goal = behind;
        }
        Vector2 step = from.MoveToward(goal, stride) - from;
        if (step.LengthSquared() <= .0001f)
        {
            npc.FaceAlong(_hero - from);
            return;
        }
        npc.FaceAlong(step);
        npc.Position += step;
        npc.Walked += step.Length();
        npc.Moving = true;
    }
}

internal sealed partial class TownSpatialView
{
    // Put the purse in the carrier's billboard plane. SpriteOrigin includes
    // relief and bridges, and the depth bias keeps the cord above the sleeve.
    internal Vector2 ShowCompanyPurse(Vector2 heroFeet, Vector2 otherFeet, CompanionPay pay,
        float elapsedSeconds, float scale = 1f)
    {
        Vector3 origin = SpriteOrigin(otherFeet);
        Basis camera = _camera.GlobalTransform.Basis;
        Vector3 delta = SpriteOrigin(heroFeet) - origin;
        Vector2 hero = new(delta.Dot(camera.X), -delta.Dot(camera.Y));
        Vector2 hand = CompanyPurse.Hand(hero / scale, Vector2.Zero, pay, elapsedSeconds);
        ShowHandPurse(otherFeet, hand, CompanyPurse.Texture(pay), scale);
        return hand * scale;
    }

    internal void ShowHandPurse(Vector2 feet, Vector2 hand, Texture2D purse, float scale)
    {
        Vector3 origin = SpriteOrigin(feet);
        Basis camera = _camera.GlobalTransform.Basis;
        // Sprite3D also scales its offset. Keep the grip and its hit target
        // in the same place while leaving the carrier's face visible.
        const float purseScale = .68f;
        AddBillboard(purse, new Rect2(Vector2.Zero, purse.GetSize()), origin + camera.Z * .25f, hand / purseScale,
            Colors.White, flip: false, markOcclusion: false, pixelSize: scale * purseScale);
    }
}
