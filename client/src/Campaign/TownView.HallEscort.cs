using Godot;
using Hanul.Client.Ui;
using Hanul.Sim.Campaign;
using Hanul.Sim.Content;

namespace Hanul.Client.Campaign;

public partial class TownView
{
    // One member of the live roll call carries the colours. Keep the same
    // shoulder through the turn, even when the camera swings past the pole.
    private sealed class HallEscort(Army company, float side)
    {
        public Army Company { get; } = company;
        public float Side { get; } = side;
        public ContentId? StreetUnit;
        public int StreetLook;
        public Vector2 Feet = HallLane(side, HallPost);
        public Vector2 Heading;
        public float Walked;
        public float Progress, Previous;
        public float Duty, PreviousDuty;
        public GateDuty? Relieved;
        public bool Waiting;
        public bool Moving;
        public (bool Left, bool Rear)? Facing;

        // The street can fit fewer files than the hall. If the bearer is
        // no longer represented, the first surviving rank takes the pole.
        public int Bearer(ReadOnlySpan<int> slots)
        {
            int first = -1;
            for (int i = 0; i < slots.Length; i++)
            {
                if (slots[i] < 0) continue;
                if (first < 0) first = i;
                if (StreetUnit == Company.Squads[slots[i]].Unit) return i;
            }
            return first;
        }
    }

    private HallEscort? _hallEscort;
    private const float EscortGap = 14f;
    private static float HallPost => RoomHeight - 18f;

    private static Vector2 HallLane(float side, float y)
    {
        float turn = Mathf.SmoothStep(0f, RoomHeight - HallPost, RoomHeight - y);
        return new Vector2(RoomWidth / 2f + side * Mathf.Lerp(13.5f, 19f, turn), y);
    }

    private void BeginHallEscort()
    {
        _hallEscort = null;
        if (_inside?.Venue != "barracks" || TownCompany is not { Strength: > 0 } army) return;
        bool fromStreet = _streetArmy == army && _companySize > 0;
        var escort = new HallEscort(army, fromStreet ? _companySilkSide : -1f);
        if (fromStreet)
        {
            escort.StreetUnit = _companyFile[0].Unit;
            escort.StreetLook = _companyFile[0].Slot;
        }
        if (!UiFx.Still)
        {
            // Keep the street silhouette on the very first courtyard frame.
            // The flat room ends at the sill and has no apron to stand on.
            escort.Waiting = _spatialDetails == null;
            float start = escort.Waiting ? RoomHeight - 1f : RoomHeight + TownSpatialView.LastRoomStep + EscortGap;
            escort.Feet = HallLane(escort.Side, start);
        }
        _hallEscort = escort;
    }

    // Called only after a successful handover. The old watch steps aside
    // while the actual file (including any unfinished turn) takes over.
    private void RelieveHall(GateDuty before, Army army)
    {
        if (_inside?.Venue != "barracks" || _run?.DutyAt(_region).Company != army
            || _hallEscort is not { } escort || escort.Company != army)
        {
            _hallEscort = null;
            return;
        }
        escort.Relieved = before;
        escort.Waiting = false;
    }

    private bool AtHallOrder(Vector2 screen)
    {
        if (InnOpen || _inside?.Venue != "barracks" || _sprites == null) return false;
        if (SortieArmy is { } army)
        {
            if (TownActionBounds()?.HasPoint(screen) == true) return true;
            return _hallEscort is { Waiting: false } escort && escort.Company == army
                && OverCompanyFlag(screen, escort.Feet, escort.Side);
        }

        // A click on the waiting ranks goes to the officer, never straight
        // to an appointment. Follow the actual bearer and relief in transit.
        if (_outboundRoad != null || _pendingKeeper != null || TownCompany != null
            || TownActionBounds()?.HasPoint(screen) == true
            || _run?.DutyAt(_region).Company is not { State: ArmyState.Idle } watch) return false;
        Span<int> slots = stackalloc int[CompanyLimit];
        var file = _hallEscort?.Company == watch ? _hallEscort : null;
        var (bearer, sentry) = HallPosts(watch, slots, file);
        if (bearer < 0) return false;
        var standard = file?.Feet ?? HallStandardPost(watch);
        if (OverCompanyFlag(screen, standard, file?.Side ?? -1f) || OverKeeper(screen, standard)) return true;
        for (int i = 0; i < slots.Length; i++)
        {
            if (slots[i] < 0 || i == bearer) continue;
            if (OverKeeper(screen, HallRankFeet(i, bearer, sentry, file?.Progress ?? 0f, file?.Duty ?? 1f)))
                return true;
        }
        return false;
    }

    private void StepHallEscort(float delta)
    {
        if (_inside?.Venue != "barracks") return;
        float pace = HeroSpeed * _run!.Time.LocalWalkMultiplier * Mathf.Min(delta, 0.1f);
        if (TownCompany is not { Strength: > 0 } army)
        {
            if (_hallEscort is not { Relieved: not null } guard
                || _run.DutyAt(_region).Company != guard.Company || guard.Company.State != ArmyState.Idle)
            {
                _hallEscort = null;
                return;
            }
            guard.Previous = guard.Progress;
            guard.Progress = UiFx.Still ? 0f : Mathf.MoveToward(guard.Progress, 0f, pace / 76f);
            guard.PreviousDuty = guard.Duty;
            guard.Duty = UiFx.Still ? 1f : Mathf.MoveToward(guard.Duty, 1f, pace / 75f);
            var post = HallStandardPost(guard.Company);
            Vector2 feet = guard.Feet.MoveToward(post, pace * .66f);
            guard.Heading = feet - guard.Feet;
            guard.Walked += guard.Heading.Length();
            guard.Feet = UiFx.Still ? post : feet;
            guard.Moving = !UiFx.Still && guard.Heading != Vector2.Zero;
            return;
        }

        if (_hallEscort == null || _hallEscort.Company != army)
        {
            _hallEscort = new HallEscort(army, -1f);
            if (_entryRoster?.Company == army)
            {
                _hallEscort.Feet = HallStandardPost(army);
                _hallEscort.Duty = 1f;
            }
        }
        var escort = _hallEscort;
        escort.Relieved = null;
        escort.Moving = false;
        escort.Previous = escort.Progress;
        escort.PreviousDuty = escort.Duty;
        if (_pausedSortie?.Sortie == army.Id) return;
        escort.Duty = UiFx.Still ? 0f : Mathf.MoveToward(escort.Duty, 0f, pace / 75f);

        // The commander sets the pace. Reversing an order opens the aisle
        // again, and an overlay can't run the ranks ahead of the hero.
        bool march = _outboundRoad?.Sortie == army.Id;
        float end = RoomHeight + (_spatialDetails == null ? 0f : TownSpatialView.RoomStreetEdge) - 5f;
        float limit = _spatialDetails == null ? .68f : 1f;
        float target = march ? limit * Mathf.Clamp(Mathf.InverseLerp(RoomWall + 76f, end, _hero.Y), 0f, 1f) : 0f;
        if (UiFx.Still)
        {
            escort.Waiting = false;
            escort.Feet = HallLane(escort.Side, march ? end - 12f : HallPost);
            escort.Progress = escort.Previous = march ? limit : 0f;
            return;
        }
        escort.Progress = Mathf.MoveToward(escort.Progress, target, pace / 76f);
        if (escort.Waiting && escort.Feet.Y - _hero.Y < EscortGap) return;
        escort.Waiting = false;
        bool atDoor = Mathf.Abs(_hero.X - RoomWidth / 2f) < Tile && _hero.Y > escort.Feet.Y;
        float goal = atDoor || SortieArmy == escort.Company ? Mathf.Max(HallPost, _hero.Y - 16f) : HallPost;
        // Keep a step behind a commander who stops or turns on the stairs.
        // Once inside, finish the turn to the post even if the hero stops.
        if (goal == HallPost && escort.Feet.Y > RoomHeight && _hero.Y > RoomHeight - EscortGap)
            goal = Mathf.Min(escort.Feet.Y, _hero.Y + EscortGap);
        Vector2 next = escort.Feet.MoveToward(HallLane(escort.Side, goal), pace);
        if (next == escort.Feet) return;
        float gap = next.DistanceSquaredTo(_hero);
        if (gap < 144f && gap < escort.Feet.DistanceSquaredTo(_hero)) return;
        escort.Heading = next - escort.Feet;
        escort.Walked += escort.Heading.Length();
        escort.Feet = next;
        escort.Moving = true;
    }
}
