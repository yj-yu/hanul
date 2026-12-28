using Godot;
using Hanul.Client.Ui;
using Hanul.Sim.Campaign;
using Hanul.Sim.Campaign.People;

namespace Hanul.Client.Campaign;

public partial class TownView
{
    // A second view of the paid resident. Do not move their street position,
    // take a customer seat, spend a simulation tick or pay the wage again.
    private sealed class RoomWorker(Character person, int look, Vector2 stack, int until, bool returning)
    {
        public Character Person { get; } = person;
        public int Look { get; } = look;
        public Vector2 Stack { get; } = stack;
        public int Until { get; } = until;
        public bool Returning { get; } = returning;
        public Vector2 Feet = RoomExitPoint - new Vector2(13, 5);
        // Face each other across one sack in front of the stock, clear of the cutaway.
        public Vector2 Delivery => Stack + new Vector2(2, 7);
        public Vector2 Stand => Delivery + Vector2.Right * 11;
        public Vector2 HeroStand => Delivery + Vector2.Left * 11;
        public float Walked;
        public float AtStack;
        public float Together;
        public bool Leading;
        public bool Leaving;
        public Vector2 Destination => Leaving ? RoomExitPoint - new Vector2(5, 1) : Stand;
        public bool Moving => Feet != Destination;
    }

    private RoomWorker? _roomPartner;
    private Vector2? _roomDrop;
    private Vector2? ShelfTrace => SackOnShelf ? _roomDrop : null;
    private Vector2? StoredSack => _sackOpened ? null : ShelfTrace;
    private (Character Person, int Until)? _lastUnload;

    private sealed class SoloLoad(Character hero, int until, Vector2 drop)
    {
        public Character Hero { get; } = hero;
        public int Until { get; } = until;
        public Vector2 Drop { get; } = drop;
        public Vector2 Stand => Drop + Vector2.Right * 11f;
        public float AtDrop = -1f;
        public float Progress => AtDrop < 0 ? 0f : UiFx.Still ? 1f : Mathf.SmoothStep(.15f, .95f, AtDrop);
    }
    private SoloLoad? _soloLoad;

    // BusyUntil alone could be a lesson, another job, or time in jail. The
    // activity log is session-local, so a reload without the note shows no load.
    private bool WorkingSolo(CampaignRun run)
    {
        CampaignWorld world = run.World;
        if (!run.HeroMode || run.Hero is not { IsAlive: true } hero || run.StationaryTownOf(hero) != _region
            || world.LifeOf(hero.Id) is not { } life || life.BusyUntil <= world.Tick
            || world.IsWorkingMarketShift(hero) || world.IsAsleep(hero)) return false;

        var notes = world.LifeNotes;
        for (int i = notes.Count - 1; i >= 0; i--)
        {
            var note = notes[i];
            if (note.Person != hero.Id || note.Kind != LifeNoteKind.Activity) continue;
            return note.Success && note.Other < 0 && note.Region == _region && note.Tick <= world.Tick
                && (uint)note.Def < (uint)world.ActivityList.Count
                && world.ActivityList[note.Def] is { Venue: "market", Hours: > 0 } work
                && work.Id == CampaignWorld.MarketShiftActivity
                && note.Tick + (long)work.Hours * CampaignWorld.TicksPerHour == life.BusyUntil;
        }
        return false;
    }

    // The street and the storeroom agree even after reloading a completed shift.
    // Work is remembered by town and day, not by the time the player entered a room.
    private int? UnloadedOn(CampaignRun run, Character hero)
    {
        if (run.World.SoulOf(hero.Id) is not { } soul) return null;
        int? latest = null;
        foreach (var memory in soul.Memories)
            if (memory.Kind == MemoryKind.SharedMarketShift && memory.Region == _region
                && run.World.Day - memory.Day is 0 or 1 && (latest == null || memory.Day > latest))
                latest = memory.Day;
        return latest;
    }

    private void PrepareShiftPartner()
    {
        _roomPartner = null;
        _soloLoad = null;
        _roomDrop = null;
        if (_inside?.Venue != "market" || _run is not { Hero: { IsAlive: true } hero } run) return;
        // Preparing a room must never change stock or replay a transaction.
        var pile = _adornments.Find(a => a.Piece == "ir_sacks");
        if (pile.Piece == null) return;
        _roomDrop = pile.Feet + new Vector2(16, 5);
        if (run.World.RecentMarketDelivery(hero, _region) is not { Working: true } shift
            || run.World.ActiveMarketPartnerOf(hero) is not { } id || shift.Partner != id
            || run.World.CharacterById(id) is not { IsAlive: true } partner || !CanShowResident(partner)
            || run.World.ActiveMarketPartnerOf(partner) != hero.Id
            || _sprites is null) return;

        // The market's south aisle leads from the threshold to the sack pile.
        // Leave the patrons at the counter and table in their assigned places.
        int look = _npcs.Find(n => n.Id == id)?.Look ?? _sprites.FolkLookFor(partner.Sex == Sex.Female, id);
        bool returning = run.World.SoulOf(id)?.Memories.Any(m => m.Kind == MemoryKind.SharedMarketShift
            && m.Other == hero.Id && m.Region == _region && run.World.Day - m.Day is > 0 and <= 7) == true;
        var worker = new RoomWorker(partner, look, pile.Feet, shift.Until, returning);
        if (_lastUnload == (partner, shift.Until))
        {
            worker.Feet = worker.Stand;
            worker.AtStack = 5f;
        }
        _roomPartner = worker;
    }

    private bool WalkToMarketLoad()
    {
        if (_roomPartner == null && _roomDrop is { } drop && _run is { Hero: { } hero } run
            && WorkingSolo(run) && run.World.LifeOf(hero.Id) is { } life)
        {
            // An earlier crew's consignment can still be on the pallet.
            if (ShelfTrace.HasValue) drop += Vector2.Right * 16f;
            var load = new SoloLoad(hero, life.BusyUntil, drop);
            if (_lastUnload == (hero, life.BusyUntil))
            {
                load.AtDrop = 1f;
                _soloLoad = load;
                return false;
            }
            if (!FollowRoomAisle([new(RoomExitPoint.X, load.Stand.Y), load.Stand])) return false;
            _soloLoad = load;
            return true;
        }
        // A visitor who followed the guide can reach the same pile. Leave
        // the west side to the worker and the whole aisle open to turn back.
        if (_checkingShelf && _roomPartner == null && ShelfTrace is { } trace)
            return FollowRoomAisle([new(RoomExitPoint.X, trace.Y), trace + Vector2.Right * 32f]);
        if (_roomPartner is not { AtStack: 0 } worker) return false;

        // The ordinary pathfinder treats the sacks and seated patrons as decoration.
        // Pass between the crates and the customer, then round the west end of the pile.
        float aisle = worker.Stack.Y - 21f;
        float end = worker.Stack.X - 18f;
        worker.Leading = FollowRoomAisle([
            new(RoomExitPoint.X, aisle), new(end, aisle),
            new(end, worker.HeroStand.Y), worker.HeroStand,
        ]);
        return worker.Leading;
    }

    private bool FollowRoomAisle(ReadOnlySpan<Vector2> path)
    {
        Vector2 from = _hero;
        foreach (var step in path)
        {
            if (!RoomSegmentOpen(from, step, RoomShortcutClearance)) return false;
            from = step;
        }
        foreach (var step in path) _walkPath.Add(step);
        _steppingIn = true;
        return true;
    }

    // Arrival and manual approaches use the same physical reach. Walking away or
    // selecting a new destination immediately releases the load, without re-routing.
    private void HandleMarketLoad(float delta)
    {
        if (_soloLoad is { } load && !_steppingIn)
        {
            if (_moving || _walkPath.Count != 0 || _hero.DistanceSquaredTo(load.Stand) > 4f)
            {
                if (load.AtDrop < 0f) _soloLoad = null;
                else load.AtDrop = 1f;
                return;
            }
            if (load.AtDrop < 0f)
            {
                _lastUnload = (load.Hero, load.Until);
                FaceHero(load.Drop - _hero);
                load.AtDrop = 0f;
            }
            load.AtDrop += delta;
            return;
        }
        if (_roomPartner is not { Leaving: false } worker) return;
        if (worker.Moving || worker.AtStack < .7f || _moving || _walkPath.Count > 0
            || _hero.DistanceSquaredTo(worker.HeroStand) > 5f * 5f)
        {
            worker.Together = 0f;
            return;
        }
        FaceHero(worker.Feet - _hero);
        worker.Together += delta;
    }

    // Lift, steady, lower. Between lifts the same bag rests on its contact shadow.
    private static float SharedLift(RoomWorker worker)
    {
        if (worker.Together <= 0f || worker.Leaving) return 0f;
        if (UiFx.Still) return 1f;
        float t = worker.Together % 5f;
        return Mathf.SmoothStep(.2f, .85f, t) - Mathf.SmoothStep(2.35f, 3.1f, t);
    }

    private void MoveShiftPartner(float delta)
    {
        if (_soloLoad is { } solo && (_run is not { } session || session.Hero != solo.Hero
            || session.World.Tick >= solo.Until || !WorkingSolo(session)))
        {
            if (_steppingIn && solo.AtDrop < 0f) ClearWalk();
            _soloLoad = null;
        }
        if (_roomPartner is not { } worker) return;
        worker.Leading &= _steppingIn;
        if (_run is not { Hero: { IsAlive: true } hero } run || !worker.Person.IsAlive
            || !CanShowResident(worker.Person))
        {
            if (worker.Leading) ClearWalk();
            _roomPartner = null;
            return;
        }
        if (run.World.Tick >= worker.Until)
        {
            if (worker.Leading) ClearWalk();
            worker.Together = 0f;
            worker.Leaving = true;
            if (!worker.Moving)
            {
                _roomPartner = null;
                // The street copy was hidden while its owner worked inside.
                // Resume at the door just crossed, never back at the spawn point.
                if (_inside is { Venue: "market", Door: { } door } && _plan != null
                    && _delivery is { Working: false } load && load.Partner == worker.Person.Id
                    && load.Until == worker.Until && _npcs.Find(n => n.Id == load.Partner) is { } outside
                    && AvailableToUnload(outside))
                {
                    outside.Position = TileCentre(door);
                    outside.Jitter = Vector2.Zero;
                    outside.Path.Clear();
                    outside.FaceAlong(DoorOutward(_inside));
                    RefreshDelivery();
                }
                return;
            }
        }
        else if (run.World.RecentMarketDelivery(hero, _region) is not { Working: true } shift
            || shift.Partner != worker.Person.Id || shift.Until != worker.Until)
        {
            if (worker.Leading) ClearWalk();
            _roomPartner = null;
            return;
        }
        if (worker.Moving)
        {
            Vector2 next = worker.Feet.MoveToward(worker.Destination, Math.Min(delta, .1f) * 35f * run.Time.LocalWalkMultiplier);
            worker.Walked += worker.Feet.DistanceTo(next);
            worker.Feet = next;
            return;
        }
        if (worker.AtStack == 0) _lastUnload = (worker.Person, worker.Until);
        worker.AtStack += delta;
    }

    private (bool Left, bool Rear, int Pose) ShiftPose(RoomWorker worker, TownSpatialView? view)
    {
        Vector2 heading = worker.Moving ? worker.Destination - worker.Feet : worker.Delivery - worker.Feet;
        (bool left, bool rear) = FacingAlong(view?.FieldDirection(heading) ?? heading, true, false);
        int pose = worker.AtStack < 1.25f
            ? UiFx.Still ? -1 : (int)(worker.AtStack * 6f)
            : VenueWorkPose(worker.Person.Culture, "market", false);
        if (worker.Together > 0f)
            pose = UiFx.Still ? -1 : Mathf.RoundToInt(SharedLift(worker) * 7f);
        return (left, rear, pose);
    }

    private void StageShiftPartner(TownSpatialView view, Color tint)
    {
        StageHallCargo(view, tint);
        if (_roomPartner is not { } worker) return;
        var (left, rear, pose) = ShiftPose(worker, view);
        AddSpatialPerson(view, worker.Person.Culture, worker.Feet, left, worker.Walked, worker.Moving,
            tint, worker.Look, worker.Person, rear, "market", workPose: pose, paletteSeed: worker.Person.Id);
        view.ShowRoomSack(worker.Feet, worker.Delivery, UnloadProgress(worker), left, tint, _hero, SharedLift(worker));
    }

    private static float UnloadProgress(RoomWorker worker) =>
        worker.Leaving ? 1f : UiFx.Still ? (worker.Moving ? 0f : 1f) : Mathf.SmoothStep(0f, 0.65f, worker.AtStack);

    private void QueueShiftPartner(Node2D canvas, List<(float Y, Action Draw)> order)
    {
        if (_roomPartner is not { } worker)
        {
            if (_soloLoad is { } load)
                QueueRoomSack(canvas, order, _hero, load.Drop, load.Progress, _faceLeft);
            QueueHallPorter(canvas, order);
            if (ShelfTrace is { } at)
                order.Add((at.Y, () =>
                {
                    if (_sackOpened)
                    {
                        canvas.DrawRect(new Rect2(at.Round() - new Vector2(7, 4), 14, 5), new Color("#875536"));
                        canvas.DrawRect(new Rect2(at.Round() - new Vector2(6, 5), 12, 4), new Color("#deb77b"));
                        canvas.DrawRect(new Rect2(at.Round() - new Vector2(3, 4), 12, 2), DeliveryBand);
                        return;
                    }
                    if (DeliveredGrain)
                    {
                        WorldContactShadow.Draw(canvas, at, .8f);
                        canvas.DrawTexture(GrainSackArt, (at - new Vector2(6, 13)).Round());
                        return;
                    }
                    var sack = TownSpatialView.PorterTexture(true, false);
                    canvas.DrawTexture(sack, (at + Vector2.Up * 5 - sack.GetSize() * .5f).Round(), TownSpatialView.SackTint(1f));
                }));
            return;
        }
        var (left, rear, pose) = ShiftPose(worker, null);
        order.Add((worker.Feet.Y, () =>
        {
            DrawPerson(canvas, worker.Person.Culture, worker.Feet, left, worker.Walked, worker.Moving,
                look: worker.Look, person: worker.Person, rear: rear, trade: "market", workPose: pose,
                paletteSeed: worker.Person.Id);
        }));
        QueueRoomSack(canvas, order, worker.Feet, worker.Delivery, UnloadProgress(worker), left, SharedLift(worker));
    }

    private void QueueRoomSack(Node2D canvas, List<(float Y, Action Draw)> order, Vector2 feet,
        Vector2 drop, float progress, bool left, float lift = 0f, bool grain = false)
    {
        float front = Mathf.Lerp(feet.Y, drop.Y, progress);
        if (lift > 0f) front = Mathf.Max(front, _hero.Y);
        order.Add((front + .2f, () =>
        {
            var sack = grain ? GrainSackArt : TownSpatialView.PorterTexture(true, false);
            var hand = feet + new Vector2(left ? -7 : 7, -8);
            var centre = hand.Lerp(drop + Vector2.Up * 5, progress);
            centre = centre.Lerp((_hero + feet) * .5f + Vector2.Up * 8f, lift);
            if (progress >= .9f) WorldContactShadow.Draw(canvas, drop, .65f - .25f * lift);
            var size = sack.GetSize() * .8f;
            canvas.DrawTextureRect(sack, new Rect2((centre - size * .5f).Round(), size), false,
                grain ? Colors.White : TownSpatialView.SackTint(progress - lift));
        }));
    }

    private void PaintShiftGreeting(Node2D canvas)
    {
        if (_roomPartner is not { Leaving: false } worker || !AcceptsWorldInput || NearKeeper || _fixture >= 0) return;
        bool together = worker.Together > 0f;
        if (together ? worker.Together > 2.5f : worker.AtStack is <= .45f or >= 4f) return;
        string line = together
            ? Loc.IsEnglish ? "Together, on three!" : "하나, 둘, 영차!"
            : worker.Returning
            ? Loc.IsEnglish ? "Same corner as last time." : "지난번처럼 이쪽에 쌓죠."
            : Loc.IsEnglish ? "I'll stack the sacks here." : "이쪽에 자루를 쌓을게요.";
        Vector2 tip = CameraView is { } room
            ? room.ProjectRoomSpeech(worker.Feet, TownActorAtlasSize * RoomPersonScale)
            : ToView(worker.Feet) - Vector2.Down * SpriteSize * _zoom;
        if (tip.X < 0 || tip.X > Width || tip.Y < HeaderHeight || tip.Y > Height) return;
        _font ??= PixelFont.Small;
        _fontSize = PixelFont.SmallSize;
        canvas.DrawSetTransformMatrix(canvas.Transform.AffineInverse());
        DrawBubble(canvas, tip, line, _run!.PersonName(worker.Person.Id), 160f, 1f,
            CaptionClock?.CaptionBoundsIn(this) ?? default);
        canvas.DrawSetTransformMatrix(Transform2D.Identity);
    }
}

internal sealed partial class TownSpatialView
{
    // A billboard stays upright in the camera even when the floor tilts.
    internal Vector2 ProjectRoomSpeech(Vector2 feet, float height) =>
        ProjectToView(SpriteOrigin(feet) + _camera.GlobalTransform.Basis.Y * height);

    private static readonly Color HandSack = new("#c6ab8e"), RestingSack = new("#99815f");
    internal static Color SackTint(float progress) => HandSack.Lerp(RestingSack, progress);

    internal void ShowRoomSack(Vector2 feet, Vector2 stack, float progress, bool left, Color tint, Vector2 hero = default, float lift = 0f)
    {
        var sack = PorterTexture(true, false);
        Basis basis = _camera.GlobalTransform.Basis;
        // Carry in front of the hip. Keep the street bag at its native pixel size
        // rather than enlarging it a second time under the room lens.
        Vector2 grip = new(left ? -8f : 8f, -10f);
        Vector3 hand = SpriteOrigin(feet) + basis.X * grip.X - basis.Y * grip.Y + basis.Z * 0.25f;
        Vector3 centre = hand.Lerp(SpriteOrigin(stack) + basis.Y * 5.1f, progress);
        if (lift > 0f)
        {
            // Meet between the two belts in screen space. Keep the sack just
            // ahead of the nearer sleeve when the player orbits the room.
            Vector3 span = SpriteOrigin(hero) - SpriteOrigin(feet);
            Vector3 held = SpriteOrigin(feet) + span * .5f + basis.Y * 10f
                + basis.Z * (.25f + Mathf.Abs(span.Dot(basis.Z)) * .5f);
            centre = centre.Lerp(held, lift);
        }
        if (progress >= 0.9f) AddContact(stack, scale: .5f - .2f * lift);
        AddBillboard(sack, new Rect2(Vector2.Zero, sack.GetSize()), centre, Vector2.Zero, tint * SackTint(progress - lift),
            flip: left, markOcclusion: false, pixelSize: 0.86f);
    }
}
