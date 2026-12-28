using Godot;
using Hanul.Client.Ui;
using Hanul.Sim.Campaign;
using Hanul.Sim.Content;

namespace Hanul.Client.Campaign;

public partial class TownView
{
    private bool _windowHasPosts;

    // Check the posts and the approach at entry so unrelated
    // interiors never have to scan the town's armies to draw the lane.
    private void PrepareWindowWatch()
    {
        _windowHasPosts = false;
        for (int i = 0; i < _innerPosts.Length; ++i)
        {
            if (_innerPosts[i] is not { } post) continue;
            if (TryLanePoint(post.Hearth, out _) || TryLanePoint(post.Feet, out _)
                || (_patrols[i] is { } patrol && TryLanePoint(patrol.Feet, out _)))
            {
                _windowHasPosts = true;
                break;
            }
        }
    }

    // A second view of the existing posts. Leave the street's feet, flag
    // targets and relief movement to the original patrol.
    private void DrawWindowWatch(TownSpatialView view, Color tint)
    {
        int first = view.StreetSpriteCount;
        if (!_windowHasPosts || !LocalGate || _inside is not { Door: not null } door)
        {
            HideStreetFires(view);
            view.EndWindowWatch(first);
            return;
        }

        var watch = _run!.DutyAt(_region);
        bool hall = door.Venue == "barracks";
        var colours = hall ? null : watch.Company;
        var handBack = CanSendRelief ? HandBackRoster : null;
        var outward = DoorOutward(door);
        for (int i = 0; i < _innerPosts.Length; ++i)
        {
            if (_innerPosts[i] is not { } post)
            {
                view.SetStreetFire(i, null, false, false);
                continue;
            }
            int side = 2 * i - 1;
            var patrol = _patrols[i];
            if (UiFx.Still || patrol?.Company != watch.Company) patrol = null;
            // After a handback the relief still holds the colours indoors.
            // The first flame will come down the street with the bearer.
            bool waiting = handBack is { } before && ChangedDuty(before, watch, side);
            bool posted = watch.Posted(side) && !waiting;
            var unit = watch.UnitAt(side);
            Vector2? hearth = TryLanePoint(post.Hearth, out var at) ? at : null;
            view.SetWindowFire(i, hearth, posted && patrol is not { Relief: true }, unit != null);
            if (!posted || patrol is { Relief: true, Travel: 0 }) continue;

            // Only the first posted guard carries the colours, even when
            // the door looks out on the other end of the line.
            var standard = colours;
            colours = null;
            Vector2 street = patrol?.Feet ?? post.Feet;
            if (!TryLanePoint(street, out var feet)) continue;
            if (hall && SpareWindowGuards(watch, unit) <=
                (view.StreetSpriteCount > first && watch.UnitAt(-1) == unit ? 1 : 0)) continue;
            Vector2 heading = patrol is { Stride: > 0 } or { Relief: true } ? patrol.Heading : VenueDoor(door) - street;
            if (heading.LengthSquared() > 120 * 120) heading = new Vector2(-side, .65f);
            Vector2 facing = new(heading.Dot(outward.Orthogonal()), heading.Dot(outward));
            var actor = new DutyPost(feet, facing, side, unit, standard, patrol is { Relief: true } ? patrol.Stride : 0f);
            DrawDutyPost(actor, view, null, tint.Lerp(new Color(1.28f, 1.10f, .91f), .4f));
            if (patrol is { Relief: true }) view.PassWatchFire(i, feet, patrol.HandOff);
        }
        view.EndWindowWatch(first);
    }

    // Count the same uniforms already standing on the barracks floor. A
    // lone survivor can keep a basket lit without appearing in two places.
    private int SpareWindowGuards(GateDuty watch, ContentId? unit)
    {
        int spare = watch.Recruits;
        if (watch.Company is { } company)
        {
            spare = 0;
            foreach (var squad in company.Squads)
                if (squad.Unit == unit) spare += squad.Count;
            if (spare >= CompanyLimit + 2) return 2;
            if (TownCompany == null && company.State == ArmyState.Idle)
            {
                Span<int> slots = stackalloc int[CompanyLimit];
                HallPosts(company, slots, _hallEscort?.Company == company ? _hallEscort : null);
                foreach (int slot in slots)
                    if (slot >= 0 && company.Squads[slot].Unit == unit) spare--;
                return spare;
            }
        }
        for (int side = -1; side <= 1; side += 2)
            if (watch.Posted(side) && watch.UnitAt(side) == unit) spare--;
        return spare;
    }
}

internal sealed partial class TownSpatialView
{
    private int _windowFirst, _windowEnd;

    internal void SetWindowFire(int slot, Vector2? at, bool lit, bool armed)
    {
        // This viewport has its own stands. Seat the complete street model,
        // including the contact shadow and spill, on the lower paving.
        ref var stand = ref _streetStands[slot];
        var previous = stand;
        SetBrazier(ref stand, at, lit, armed, street: true);
        if (stand == null) return;
        if (!ReferenceEquals(stand, previous)) stand.Hearth.Position = GroundActorSpatial(stand.Feet);
        stand.Torch?.Hide();
    }

    internal void EndWindowWatch(int first) => (_windowFirst, _windowEnd) = (first, _used);

    // Use the shoulder and scale actually drawn, including after an orbit.
    // The result is paving under the object, in room floor coordinates.
    internal bool TryWindowWatchPoint(Vector2 pointer, out Vector2 laneFeet)
    {
        Vector2 point = default;
        float nearest = float.PositiveInfinity;
        foreach (var stand in _streetStands)
        {
            if (stand == null) continue;
            float height = stand.Fire.Visible ? 21f : 13f;
            Hit(stand.Feet, new Vector2(15f, height), Vector2.Up * (height / 2f));
        }
        for (int i = _windowFirst; i < _windowEnd; ++i)
        {
            var sprite = _billboards[i];
            Vector2 at = new(sprite.Feet.X, sprite.Feet.Z / DepthScale);
            Vector2 size = sprite.PixelSize == 1f ? sprite.Source.Size : new Vector2(24, 36) * sprite.PixelSize;
            Hit(at, size, sprite.Offset * sprite.PixelSize);
        }
        laneFeet = point;
        return nearest < float.PositiveInfinity && RoomLaneVisible(pointer, nearest);

        void Hit(Vector2 at, Vector2 size, Vector2 offset)
        {
            if (!TrySpritePixel(pointer, at, size, offset, out _, out float depth) || depth >= nearest) return;
            nearest = depth;
            point = at;
        }
    }
}
