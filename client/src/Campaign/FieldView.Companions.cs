using Godot;
using Hanul.Client.Ui;
using Hanul.Sim.Campaign;
using Hanul.Sim.Campaign.People;

namespace Hanul.Client.Campaign;

public partial class FieldView
{
    internal event Action<int>? PersonMet;

    private const float FollowerGap = 24f;
    private int _fieldPayDay = -1;
    private float? _fieldPaySince;
    // A negative mouse hit can never be addressed by a numbered shortcut.
    private const int StrandedPick = -1;
    private readonly record struct GateWalker(Character Person, Vector2 Start, Vector2 Goal, Vector2 Feet)
    {
        public bool Moving => Feet != Goal;
        public float Walked => Feet.DistanceTo(Start);
    }
    private GateWalker? _stranded;
    private (int Person, Vector2 Feet)? _partingFoot;
    private readonly Dictionary<int, Vector2> _purseOffsets = new(MaxVisualFollowers + 1);
    private struct FollowerPlace
    {
        public bool? Paid;
        public bool FromGate;
        public int Rank;
        public float Gap, Since;
        public Vector2? Start, JoiningFrom;
        public Vector2 Goal, Heading;
    }
    private readonly FollowerPlace[] _joiningFeet = new FollowerPlace[MaxCompanyPlaces + 1];

    private float SetFollowerGap(int rank, float delta)
    {
        var (slot, person, loss) = _companyFile[rank];
        ref var place = ref _joiningFeet[slot];
        bool same = _followerMotion[slot].Gait.Person == person.Id;
        if (!same)
        {
            // All gaps are resolved before any old motion slot is overwritten.
            // A release can renumber both the walking file and the remaining ropes.
            place = default;
            if (loss != null) place.Start = FormerCompanyFoot(person.Id, marker: true);
            else if (!UiFx.Still && !OnWay && MarchArmy == null)
                place.JoiningFrom = LeavingCompanionFoot(person.Id) ?? FormerCompanyFoot(person.Id, marker: false);
        }
        if (loss != null) return 0f;
        bool? paid = _run!.DayPay(person.Id)?.Paid;
        if (!same || place.Paid != paid || place.Rank != rank)
        {
            place.Paid = paid;
            place.Rank = rank;
            // Later shoulders may have to yield this person's new spot.
            for (int i = rank; i < _companyFile.Count; i++)
                if (_companyFile[i].Loss == null) _joiningFeet[_companyFile[i].Slot].Start = null;
        }
        float gap = paid switch { true => 18f, false => 38f, null => FollowerGap };
        place.Gap = same && !UiFx.Still ? Mathf.MoveToward(place.Gap, gap, delta * 28f) : gap;
        return place.Gap;
    }

    // A fresh view has no footprints. Spread beside the leader, then join
    // the first accepted step one at a time. Keep the cart's real trail intact.
    private (Vector2 Feet, int Index) JoiningFollower(int rank, float join)
    {
        var (slot, person, _) = _companyFile[rank];
        Vector2 origin = _trail.Count == 0 ? _hero : _trail[^1];
        ref var place = ref _joiningFeet[slot];
        if (place.Start == null)
        {
            Vector2 oldGoal = place.Goal;
            place.Goal = CompanionVerge(origin, rank, place.Paid);
            place.Start = place.Goal;
            place.Since = _time;
            place.FromGate = false;
            if (!UiFx.Still && place.JoiningFrom == null)
            {
                // The join fraction below already accounts for any distance
                // walked. Blend the shoulder itself while the trail is short.
                var previous = _followerMotion[slot];
                Vector2 first = place.Goal;
                if (previous.Gait.Person == person.Id && previous.Index < 0)
                    first = _trail.Count == 0 ? previous.Feet : oldGoal;
                else if (_trail.Count == 0 && !OnWay && _hasTown && origin.DistanceSquaredTo(_gate) <= Reach * Reach)
                {
                    first = _gate.Lerp(place.Goal, .48f);
                    place.FromGate = true;
                }
                if (first != place.Goal && Walkable(first) && CanWalkStraight(first, place.Goal))
                    place.Start = first;
            }
        }

        float emerge = UiFx.Still ? 1f : Mathf.Clamp((_time - place.Since) / .32f, 0f, 1f);
        Vector2 feet = place.Start.Value.Lerp(place.Goal, emerge);
        if (_trail.Count > 0)
        {
            // A player may move while the party is still coming out. Return
            // along a checked segment, never across the corner of a gate.
            if (place.Start != place.Goal && emerge < 1f)
            {
                if (!CanWalkStraight(feet, origin)) feet = place.Goal;
                if (place.FromGate) place.Start = place.Goal = feet;
            }
            feet = feet.Lerp(origin, join);
        }
        place.Heading = emerge < 1f && place.Start != place.Goal ? place.Goal - place.Start.Value
            : _trail.Count > 0 ? origin - feet : Vector2.Down;
        return (feet, -slot);
    }

    private static readonly Vector2[] VergeOffsets =
    [
        new(-24, 13), new(24, 13), new(-39, 19), new(39, 19),
        new(-16, 29), new(16, 29), new(-21, -6), new(21, -6),
        new(-32, 40), new(32, 40), new(-12, 46), new(12, 46),
    ];

    private static readonly Vector2[] MemorialOffsets =
    [
        new(58, 23), new(80, 23), new(-66, 48), new(-88, 48),
        new(66, 48), new(88, 48), new(-58, 23), new(-80, 23),
        new(58, 70), new(80, 70), new(-58, 70), new(-80, 70),
        new(58, 7), new(80, 7), new(-58, 7), new(-80, 7),
    ];

    private Vector2 CompanionVerge(Vector2 origin, int rank, bool? paid)
    {
        // Fan out in front of the sentries at the gate. On a narrow
        // ridge use shorter steps or wait at the trailhead.
        int posted = !OnWay && GateArmy() is { } army ? PlaceMuster(army.FullStrength) : 0;
        bool memorial = _companyFile[rank].Loss != null && !OnWay;
        // A dropped bundle need not walk from the commander. Try the
        // solid ground outside the braziers first. Their posts may not
        // have been drawn yet on the first frame after loading.
        int shoulders = memorial ? MemorialOffsets.Length : 0;
        for (int i = -shoulders; i < VergeOffsets.Length * 2; i++)
        {
            Vector2 offset = i < 0
                ? MemorialOffsets[(i + shoulders + rank) % shoulders]
                : VergeOffsets[(i + rank) % VergeOffsets.Length];
            if (OnWay && i == 0 && rank == 0) offset = (_reverseFord ? Vector2.Right : Vector2.Left) * 22f;
            // Keep the front pair in front of the gate watch even when
            // paid. Leave a missed wage's wider step on firm ground.
            if (paid == true) offset.X *= .74f;
            if (paid == false) offset *= 1.62f;
            Vector2 target = origin + offset * (i < VergeOffsets.Length ? 1f : .6f);
            if (memorial && (i >= 0 && (Mathf.Abs(offset.X) < 29 || offset.Y < 10) || NearGatePost(target)
                || _posts[0]?.Fire?.DistanceSquaredTo(target) < 22 * 22
                || _posts[1]?.Fire?.DistanceSquaredTo(target) < 22 * 22)) continue;
            if (!Walkable(target) || (memorial ? IsWater(target) : !CanWalkStraight(origin, target))
                || _stranded?.Goal.DistanceSquaredTo(target) < 14 * 14
                || !OnWay && _waitingFeet?.DistanceSquaredTo(target) < 14 * 14
                || posted > 0 && NearGatePost(target)) continue;
            bool free = true;
            for (int post = 0; post < posted; post++)
                if (target.DistanceSquaredTo(_musterFeet[post]) < 13 * 13) free = false;
            for (int other = 0; other < rank; other++)
                if (target.DistanceSquaredTo(_joiningFeet[_companyFile[other].Slot].Goal) < 14 * 14) free = false;
            if (free) return target;
        }
        return origin;
    }

    // The gate's wider lens enlarges the sprite. Share the exact scale
    // between staging and picking, including after an orbit or zoom.
    private float FieldActorScale => _hasTown && !OnWay && _gateGuide == null && !Peek
        && _spatial is not { HasScaledGate: true }
        ? PersonScale * Mathf.Lerp(1.23f, 1f, Mathf.SmoothStep(52f, 155f, FieldCommanderPose.Feet.DistanceTo(_gate)))
        : PersonScale;

    private Vector2 StrandedHeading(GateWalker guest) =>
        guest.Moving ? guest.Goal - guest.Start : _rescue is { } offer
            ? offer.Price > 0 ? _hero - guest.Feet : guest.Feet - _hero
            : _gate + Vector2.Down * 52f - guest.Feet;

    private void ObservePayDay(CampaignWorld world)
    {
        if (_fieldPayDay == world.Day) return;
        // A reload or change of view opens with the purse already at rest.
        _fieldPaySince = _fieldPayDay >= 0 && !UiFx.Still ? _time : null;
        _fieldPayDay = world.Day;
        _partingFoot = null;
        if (_fieldPaySince == null || !_hasTown || OnWay || _sea) return;
        int id = _run!.StrandedAt(_region);
        if (id < 0) return;
        // Read the old file before this tick's membership change closes it.
        foreach (var old in _followerMotion)
            if (old.Gait.Person == id && old.Feet.DistanceSquaredTo(_gate) < 90 * 90)
                _partingFoot = (id, old.Feet);
    }

    private float PayElapsed(CompanionPay pay) =>
        !UiFx.Still && pay.Tick / CampaignWorld.TicksPerDay == _fieldPayDay && _fieldPaySince is { } since
            ? _time - since : -1f;

    // Both renderers attach the purse in the carrier's depth pass. A pouch
    // still in flight between two people is not an extra conversation target.
    private void RememberPurse(CompanionPay pay, Vector2 offset, float scale)
    {
        if (offset.LengthSquared() <= 16f * 16f * scale * scale)
            _purseOffsets[pay.Person] = offset;
    }

    private void OrderFieldCompany(List<(float Y, Action Draw)> order, Vector2 offset, Character hero)
    {
        if (!SpatialActive) _purseOffsets.Clear();
        if (_stranded is { } guest)
        {
            Vector2 heading = StrandedHeading(guest);
            Order(guest.Person, guest.Feet, heading.X < 0, heading.Y < 0, guest.Walked, guest.Moving);
        }
        int slot = 0;
        foreach (var person in VisualFollowers(_run!.World, hero))
        {
            var motion = _followerMotion[++slot];
            if (motion.Gait.Person != person.Id) continue;
            var facing = FlatFollowerFacing(person.Id, slot, motion.Index);
            Order(person, motion.Feet, facing.Left, facing.Rear, motion.Gait.Phase, motion.Gait.Moving);
        }

        if (!SpatialActive) DrawCompanyLosses(null, Colors.White, order);

        void Order(Character person, Vector2 at, bool left, bool rear, float stride, bool moving)
        {
            order.Add((FieldDepth(at), () =>
            {
                Vector2 feet = FieldPoint(at, offset);
                DrawPerson(person.Culture, feet, left, stride, moving, person: person, rear: rear);
                if (SpatialActive) return;
                if (_rescue is { Price: > 0 } offer && offer.Person == person.Id)
                {
                    var hand = new Vector2(left ? -7f : 7f, -7f);
                    DrawTextureRect(CompanyPurse.Pouch(true), new Rect2((feet + hand).Round() - new Vector2(3, 4), new Vector2(7, 8)), false);
                    _purseOffsets[person.Id] = hand;
                    return;
                }
                if (_run!.DayPay(person.Id) is not { } pay) return;
                Vector2 leader = FieldPoint(FieldCommanderPose.Feet, offset);
                float age = PayElapsed(pay);
                CompanyPurse.Draw(this, leader, feet, pay, age);
                RememberPurse(pay, CompanyPurse.Hand(leader, feet, pay, age) - feet, 1f);
            }));
        }
    }

    private Character? TalkableFieldPerson(int slot)
    {
        if (slot != StrandedPick && (slot < 1 || slot > _visualFollowers.Count) ||
            PersonMet == null || !AcceptsWorldInput ||
            InteractionOpen || !Active || !Visible || _paintedWorldTick < 0 || _postcardFrame ||
            _sea || SailingPastField ||
            _run is not { Hero: { } hero } run || run.Actor != hero) return null;

        if (MarchArmy is { } army && (slot == StrandedPick || OnContact || run.AwaitingBattle != null
            || run.AutoResolvingBattle != null || ArmyRoad.Current(run)?.Army != army)) return null;

        if (slot == StrandedPick)
            return !OnWay && _stranded is { } guest && run.StrandedAt(_region) == guest.Person.Id
                ? guest.Person : null;

        var person = _visualFollowers[slot - 1];
        return person.Follows == hero.Id && _followerMotion[slot].Gait.Person == person.Id &&
            run.ContactWith(hero, person) == CampaignRun.PersonContact.Companion ? person : null;
    }

    // The menu owns input while we talk. Read the last staged feet even
    // though the field itself is no longer accepting a second click.
    internal Vector2? CompanionScreenPoint(int person)
    {
        if (!Active || !Visible || _sea) return null;
        if (!OnWay && _stranded is { } guest && guest.Person.Id == person && _run?.StrandedAt(_region) == person)
            return GetGlobalTransformWithCanvas() * FieldPoint(guest.Feet, -_camera);
        for (int i = 0; i < _visualFollowers.Count; i++)
        {
            var rider = _followerMotion[i + 1];
            if (rider.Gait.Person == person && _visualFollowers[i].Id == person)
                return GetGlobalTransformWithCanvas() * FieldPoint(rider.Feet, -_camera);
        }
        return null;
    }

    private bool MeetFieldPerson(int slot, bool repeat)
    {
        if (TalkableFieldPerson(slot) is not { } person) return false;
        if (!repeat)
        {
            if (MarchArmy == null) CancelFieldWalk();
            PersonMet?.Invoke(person.Id);
        }
        return true;
    }

    private int PointedFieldPerson(Vector2 point, bool includeLosses = false)
    {
        if ((_companyFile.Count == 0 && _stranded == null) || _paintedWorldTick < 0 || _sea || _run?.Hero == null ||
            point.Y < (JourneyHeader ? WayHeaderHeight : FieldHeaderHeight)
            || MarchArmy != null && (_captionClockBounds.HasPoint(point) || FieldActionOverlaps(new Rect2(point, Vector2.One)))) return 0;
        int closest = 0;
        float nearest = float.PositiveInfinity;
        float scale = SpatialActive ? FieldActorScale : PersonScale;
        // Test the leader too, so a walker passing behind the hero does
        // not intercept a click. Flat depth ties go to the last-drawn hero.
        Test(0, FieldCommanderPose.Feet, scale);
        for (int i = 1; i <= _visualFollowers.Count; i++)
        {
            if (_followerMotion[i].Gait.Person == _visualFollowers[i - 1].Id)
                Test(i, _followerMotion[i].Feet, scale, _visualFollowers[i - 1].Id);
        }
        if (_stranded is { } guest) Test(StrandedPick, guest.Feet, scale, guest.Person.Id);
        if (includeLosses && !(SpatialActive && _spatialDirty))
        {
            for (int rank = 0; rank < _companyFile.Count; rank++)
            {
                var place = _companyFile[rank];
                if (place.Loss == null || _followerMotion[place.Slot].Gait.Person != place.Person.Id) continue;
                var feet = _followerMotion[place.Slot].Feet;
                float depth = -feet.Y;
                bool hit = SpatialActive
                    ? _spatial!.TrySpritePixel(point, feet, TokenSize, TokenOffset, out _, out depth)
                    : TokenBounds(feet - _camera).HasPoint(point);
                if (!hit || depth >= nearest) continue;
                closest = -rank - 2;
                nearest = depth;
            }
        }
        if (closest != 0)
        {
            foreach (var guard in _watchFeet)
                if (guard is { } at) Test(0, at, PersonScale);
            if (_waitingFeet is { } host && !OnWay) Test(0, host, PersonScale);
        }
        return closest;

        void Test(int slot, Vector2 feet, float size, int person = -1)
        {
            float depth = -feet.Y;
            bool hit;
            float ratio = size / PersonScale;
            if (SpatialActive)
            {
                if (_spatialDirty) return;
                hit = _spatial!.TrySpritePixel(point, feet, Vector2.One * PersonAtlasSize * size,
                    PersonSpriteOffset * size, out Vector2 pixel, out depth) && Body(pixel / size);
                if (!hit && _purseOffsets.TryGetValue(person, out var hand))
                    hit = _spatial.TrySpritePixel(point, feet, new Vector2(9, 11) * ratio, hand, out _, out depth);
            }
            else
            {
                Vector2 screen = feet - _camera;
                hit = Body((point - PersonDestination(screen).Position) / size)
                    || _purseOffsets.TryGetValue(person, out var hand)
                    && new Rect2((screen + hand).Round() - new Vector2(4, 5), new Vector2(9, 11)).HasPoint(point);
            }
            if (!hit || depth >= nearest) return;
            closest = slot;
            nearest = depth;
        }

        static bool Body(Vector2 pixel) => pixel.X is >= 9 and <= 31 && pixel.Y is >= 4 and <= 37;
    }

    public override string _GetTooltip(Vector2 atPosition)
    {
        int slot = PointedFieldPerson(atPosition, includeLosses: true);
        if (slot < StrandedPick && _companyFile[-slot - 2].Loss is { } report)
        {
            string name = _run!.PersonName(report.Person);
            if (report.Fallen)
                return $"{name}   {Loc.T("전사 소식")} · {_run.RegionName(report.Region)}";
            return _bond?.Person == report.Person ? string.Empty : BondTooltip(_companyFile[-slot - 2].Person);
        }
        if (TalkableFieldPerson(slot) is not { } person)
            return slot > 0 && MarchArmy != null ? _run!.PersonName(_visualFollowers[slot - 1].Id) : TooltipText;
        string talk = $"{_run!.PersonName(person.Id)}   {Loc.T("말 걸기")}";
        return slot == StrandedPick ? talk : $"{talk}  [Ctrl+{slot}]";
    }
}
