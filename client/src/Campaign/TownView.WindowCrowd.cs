using System.Diagnostics.CodeAnalysis;
using Godot;

namespace Hanul.Client.Campaign;

public partial class TownView
{
    // Keep the last staged feet for picking. A street walker can move between
    // two draws, especially when the room viewport runs at a lower rate.
    private const int WindowCrowdLimit = 6;
    private readonly List<(Npc Person, Vector2 Feet, int Slot)> _windowCrowd = new(WindowCrowdLimit);

    private TownSpatialView.DeliveryGrip? _windowGrip;
    private const float WindowRiceScale = RoomPersonScale / PersonScale;
    private (Npc Person, Texture2D Art, Rect2 Bounds, float Depth)? _windowRice;

    private void DrawWindowCrowd(TownSpatialView view, Color street)
    {
        _windowCrowd.Clear();
        _windowGrip = null;
        _windowRice = null;
        _warmBowls.Clear();
        ClearWorkGear();
        _basketHits.Clear();
        view.BeginMarketLoads();
        if (_inside is { Door: not null } door)
        {
            Vector2 outward = DoorOutward(door);
            Vector2 across = outward.Orthogonal();
            Vector2 depth = door.Venue == "market" && outward.Y < 0 ? -outward : outward;

            Vector2? rack = null;
            if (door.Venue == "tavern" && _doorBowls[2] is { } stack && TryMarketPoint(stack, out var step))
            {
                rack = step;
                var art = DoorBowlArt(2);
                view.ShowRiceMeasure(art, step, art.GetHeight() * .5f, 1f, HandLoadTint(street), null, false, WindowRiceScale);
            }
            // Keep the street's placement order, even on a direct room load.
            var tool = ShowWindowStand(view, street, door, outward, PrepareLunchTool(throughDoor: true), rack);
            ShowWindowStand(view, street, door, outward, PrepareWorkLamp(throughDoor: true), rack, tool);

            // Reserve the first places for the actual queue and paid workers.
            // Do not pull anyone from another street to fill an empty view.
            for (int pass = 0; pass < 2 && _windowCrowd.Count < WindowCrowdLimit; ++pass)
            foreach (Npc npc in _npcs)
            {
                if (npc == TableGuest || npc.Indoors || npc.Id == _roomPartner?.Person.Id || InWatch(npc)) continue;
                bool carrying = CarriesTablewareOrRice(npc);
                bool working = npc == _cartPorter || npc == _unloader || npc.PaidMarketStand.HasValue || HasBasket(npc)
                    || carrying || Collecting(npc) != null || HasWorkPriority(npc) || npc == AtOurDoor;
                if (working != (pass == 0) || !TryMarketPoint(npc.Position, out Vector2 feet)
                    || !WindowSpaceFree(feet) || !view.ClearOfWindowWatch(feet)) continue;

                // Turning the room toward the camera must not change the
                // facing remembered by the street's own camera.
                Vector2 heading = new(npc.Heading.Dot(across), npc.Heading.Dot(depth));
                var (left, rear) = FacingAlong(view.FieldDirection(heading), heading.X < 0, heading.Y < 0);
                var (sheet, source) = SpatialStreetArt(npc, rear);
                if (sheet == null) continue;
                StageSpatialPerson(view, sheet, source, feet, left, street);
                int slot = view.StreetSpriteCount - 1;
                bool hauling = npc == _cartPorter && CartLift >= 1f || npc == _unloader && DeliveryLift(npc) > .5f;
                if (hauling)
                    _windowGrip = new(feet, left, npc.Walked, npc.Moving);
                if (HasBasket(npc)) StageBasket(view, npc, feet, left, rear);
                else if (carrying) StageRiceCarrier(view, null, npc, left, rear, street, feet);
                else if (HasWarmBowl(npc)) StageWarmBowl(view, null, npc, left, rear, street, feet);
                else if (ShowsWorkGear(npc)) StageWorkGear(view, null, npc, left, rear, street, feet);
                else if (!hauling) StagePatrolLight(view, npc, left);
                _windowCrowd.Add((npc, feet, slot));
                if (_windowCrowd.Count == WindowCrowdLimit) break;
            }

            foreach (var (npc, _, _) in _windowCrowd)
            {
                if (!npc.PaidMarketStand.HasValue) continue;
                Npc? other = MarketCoworker(npc);
                if (other != null && other.Id < npc.Id && WindowShows(other)) continue;
                Vector2 at = MarketLoadPosition(npc, other, out Vector2 facing);
                if (TryMarketPoint(at, out var load))
                    view.PlaceMarketLoad(load, new(facing.Dot(across), facing.Dot(depth)), MarketSackLift(npc, other),
                        SharedGrainLoad(npc, other));
            }
        }
        view.EndMarketLoads();
    }

    // Draw each stand once before passing walkers. The outdoor pick slot
    // belongs to the street and the person is already inside.
    private Vector2? ShowWindowStand(TownSpatialView view, Color street, Placed room, Vector2 outward,
        DoorStand? stand, Vector2? rack, Vector2? other = null)
    {
        if (stand is not { Feet: { } at }) return null;
        Vector2 step;
        Vector2 sill = VenueDoor(room);
        if (stand.Door == room)
        {
            // The centre of our own landing is excluded from side-lane projection.
            var local = (at - sill) / Tile;
            if (room.Venue != "market" || !TryMarketPoint(at, out step))
                step = view.DoorstepPoint(RoomExitPoint, local.Dot(outward.Orthogonal()), local.Dot(outward));
        }
        else if ((at - sill).Dot(outward) < 0f || !TryMarketPoint(at, out step)
            || !TryMarketPoint(VenueDoor(stand.Door), out _) || !OpenHostLane(sill, at, stayInside: true)) return null;

        if (rack?.DistanceSquaredTo(step) < 16 * 16 || other?.DistanceSquaredTo(step) < 16 * 16
            || !WindowSpaceFree(step) || !view.ClearOfWindowWatch(step)) return null;
        view.ShowRiceMeasure(stand.Art, step, stand.Art.GetHeight() * .5f, 1f,
            HandLoadTint(street), null, false, WindowRiceScale);
        return step;
    }

    private bool WindowShows(Npc person)
    {
        foreach (var entry in _windowCrowd)
            if (entry.Person == person) return true;
        return false;
    }

    private bool WindowSpaceFree(Vector2 at)
    {
        // The cutaway compresses both shoulders. Keep a clear body width
        // when separate walkers project to almost the same patch of paving.
        if (_laneStall is { } counter && Mathf.Abs(counter.X - at.X) < 20f && Mathf.Abs(counter.Y - at.Y) < 12f)
            return false;
        if (_courtBoard is { } board && Mathf.Abs(board.X - at.X) < 15f && Mathf.Abs(board.Y - at.Y) < 6f)
            return false;
        if (TableGuest != null && TableFeet.DistanceSquaredTo(at) < 12 * 12) return false;
        foreach (var entry in _windowCrowd)
            if (entry.Feet.DistanceSquaredTo(at) < 12 * 12) return false;
        return true;
    }

    private bool TryWindowResident(Vector2 pointer, [NotNullWhen(true)] out Npc? person)
    {
        person = null;
        if (!Inside || CameraView is not { } room) return false;
        float nearest = float.PositiveInfinity;
        // Trim the transparent margins of the 40px frame as for the keeper.
        Vector2 size = new Vector2(22, 36) * RoomPersonScale;
        Vector2 offset = (PersonSpriteOffset + Vector2.Down * 2f) * RoomPersonScale;
        foreach (var (npc, feet, slot) in _windowCrowd)
        {
            if (npc.Indoors || npc == _cartPorter) continue;
            bool light = room.WindowAttachmentAt(slot, feet, pointer, out float depth);
            if (light && !room.RoomHandVisible(pointer, feet, slot)) continue;
            if (!light
                    && !room.TrySpritePixel(pointer, feet, size, offset, out _, out depth)
                    && !WindowRiceAt(npc, pointer, out depth) && !WindowBowlAt(npc, pointer, out depth)
                    && !WindowWorkGearAt(npc, pointer, out depth)
                || depth >= nearest || !room.RoomLaneVisible(pointer, depth)
                || (_laneStall.HasValue && room.HitsFoodStall(pointer, depth))
                || !_npcs.Contains(npc) || (npc.Id >= 0 && !ResidentStillHere(npc))) continue;
            nearest = depth;
            person = npc;
        }
        return person != null;
    }

    private bool WindowRiceAt(Npc npc, Vector2 pointer, out float depth)
    {
        depth = 0f;
        if (_windowRice is not { } load || load.Person != npc || !CarriesTablewareOrRice(npc)
            || !load.Bounds.HasPoint(pointer)) return false;
        depth = load.Depth;
        Vector2 size = load.Art.GetSize();
        Vector2 pixel = (pointer - load.Bounds.Position) * size / load.Bounds.Size;
        return FlatGearInk(load.Art, new Rect2(Vector2.Zero, size), pixel, false);
    }
}

internal sealed partial class TownSpatialView
{
    internal bool ClearOfWindowWatch(Vector2 at)
    {
        foreach (var stand in _streetStands)
            if (stand != null && stand.Feet.DistanceSquaredTo(at) < 16 * 16) return false;
        for (int i = _windowFirst; i < _windowEnd; ++i)
        {
            var feet = _billboards[i].Feet;
            if (new Vector2(feet.X, feet.Z / DepthScale).DistanceSquaredTo(at) < 16 * 16) return false;
        }
        return true;
    }
}
