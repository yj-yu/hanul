using Godot;
using Hanul.Sim.Campaign;
using Hanul.Sim.Campaign.People;
using Hanul.Sim.Content;

namespace Hanul.Client.Campaign;

public partial class TownView
{
    // Keep only the destination. The guide may finish across the square.
    private Vector2I? _hostErrand;
    private string? _hostVenue;

    private Vector2I? HostDestination(Npc npc)
    {
        _hostVenue = null;
        if (_run is not { } run || _plan == null || npc.Indoors
            || run.World.CharacterById(npc.Id) is not { Army: < 0, Follows: < 0 } person
            || !CanShowResident(person)) return null;

        var world = run.World;
        if (world.IsWorkingMarketShift(person))
        {
            if (npc.PaidMarketStand.HasValue) _hostVenue = "market";
            return npc.PaidMarketStand;
        }
        if (world.IsAsleep(person) || world.IsBusy(person) || world.IsOfficer(person)
            || world.MissionOf(npc.Id) != null) return null;

        // Named residents keep their own hours. FamilyAtHome includes the
        // hero's spouse and children, and an inn keeps a room through tomorrow.
        if (Daylight.IsNight(Hour))
        {
            if (FamilyDoor(person) is { } home && Beside(home) is { } doorstep) return doorstep;
            if (world.SoulOf(npc.Id)?.Memories.Any(m => m.Region == _region && world.Day - m.Day is 0 or 1
                    && m.Kind is MemoryKind.InnLodged or MemoryKind.InnLodgedAlong) == true
                && Visit("tavern") is { } inn)
                return inn;
        }
        else if (AimVenue(person) is { } target && Visit(target) is { } goal) return goal;

        // A fellow traveller can pause outside a public house without
        // booking a room. A local can resume the walk interrupted at the gate.
        if (run.ArrivedTogether(npc.Id, _region) && (Visit("tavern") ?? Visit("market")) is { } stop)
            return stop;
        return _hostErrand is { } tile && FreeStreetStop(npc, tile) ? tile : null;

        Vector2I? Visit(string venue)
        {
            foreach (var place in _townDoors)
            {
                if (place.Venue != venue || Beside(place) is not { } at) continue;
                _hostVenue = venue;
                return at;
            }
            return null;
        }

        Vector2I? Beside(Placed place)
        {
            foreach (var tile in WaitingPlaces(npc, place))
                if (FreeStreetStop(npc, tile)) return tile;
            return null;
        }
    }

    private Placed? FamilyDoor(Character person) => _run?.Hero is { } hero
        && (hero.Spouse == person.Id || person.Father == hero.Id || person.Mother == hero.Id) ? _homeDoor : null;

    // Visiting a public door never starts a shift or completes the traveller's aim.
    private string? AimVenue(Character person)
    {
        var world = _run!.World;
        if (world.SoulOf(person.Id) is not { } soul || soul.Target != _region || world.Day < soul.RestUntil
            || world.AimOf(person) is not { } aim || world.Day - soul.Since > aim.Days) return null;
        return aim.Kind switch
        {
            AimKind.Service => "office",
            AimKind.Fortune => "market",
            AimKind.Pilgrimage => "temple",
            AimKind.Learning => "school",
            AimKind.Wander => "tavern",
            _ => null,
        };
    }

    // The far side of the gate sees only a cropped piece of the street.
    // Resolve the actual door in the full plan before choosing a roof.
    internal static TownLot? HostAddress(CampaignWorld world, SavedHostStop stop)
    {
        var (plan, stamp, _) = GateStamp(world, stop.Region);
        if (stamp != stop.Layout || stop.Venue == null) return null;
        var feet = new Vector2I(stop.X, stop.Y);
        foreach (var lot in plan.Lots)
        {
            var def = world.StructureList[lot.Structure];
            if (def.Decor || def.Venue != stop.Venue) continue;
            var (w, h) = TownPlan.Footprint(def.Width, def.Depth, lot.Facing);
            var (x, y) = TownPlan.DoorTile(lot.X, lot.Y, w, h, lot.Facing);
            if (Doorsteps(new Vector2I(x, y), (Vector2I)DoorOutward(lot.Facing), false).Contains(feet))
                return lot;
        }
        return null;
    }

    private static Vector2I[] Doorsteps(Placed place, bool shift = false) =>
        Doorsteps(TileOf(VenueDoor(place)), (Vector2I)DoorOutward(place), shift);

    // Keep the sill free for anyone walking into or out of the building.
    private static Vector2I[] Doorsteps(Vector2I door, Vector2I forward, bool shift)
    {
        var side = new Vector2I(-forward.Y, forward.X);
        Vector2I[] steps = [door + forward, door + side, door - side, door + forward + side, door + forward - side];
        // A whole shift may arrive together. Use the length of the facade
        // without expanding the set of recognised campaign guest addresses.
        if (!shift) return steps;
        var left = door - 2 * side;
        var right = door + 2 * side;
        return [.. steps, left, right, left + forward, right + forward, left - side, right + side];
    }

    // Keep the five historic stops valid (including old host saves), but
    // fill the sides before the approach. Score once per trip, never per frame.
    // The street, not the player's camera angle, determines who goes where.
    private IEnumerable<Vector2I> WaitingPlaces(Npc walker, Placed place, bool shift = false)
    {
        var sill = VenueDoor(place);
        var lane = sill + DoorOutward(place) * Tile;
        var rack = ReturnStackFeet;
        var front = TownSpatialView.DefaultReliefForeground;
        return Doorsteps(place, shift)
            .Where(tile => IsLocalStop(tile) && (rack == null || rack.Value.DistanceSquaredTo(TileCentre(tile)) >= Tile * Tile))
            .OrderBy(Cost);

        float Cost(Vector2I tile)
        {
            var point = TileCentre(tile);
            float cost = point == lane ? 48f : 0f;
            if ((point - sill).Dot(lane - sill) > 0) cost += 7f;
            cost += Math.Abs(point.DistanceTo(sill) - (shift ? 2 : 1) * Tile) * .4f;
            if (rack is { } shelf)
            {
                var offset = point - shelf;
                cost += 3f * Math.Max(0f, 34f - offset.Length())
                    + 2f * Math.Max(0f, 23f - Math.Abs(offset.Cross(front)));
            }
            foreach (var other in _npcs)
            {
                if (other == walker || other.Indoors) continue;
                // Reserve the destination of a different shift even if that
                // person is still several streets away. Through traffic can pass.
                if (other.Path.Count == 0)
                    cost += Math.Max(0f, 30f - point.DistanceTo(other.Position));
                else
                {
                    if (other.Path[^1] == tile) cost += 64f;
                    else if (WalkingAfterWork(other))
                        cost += Math.Max(0f, 32f - point.DistanceTo(TileCentre(other.Path[^1])));
                    if (other.Path[0] == tile) cost += 8f;
                }
            }
            return cost;
        }
    }

    private bool FreeStreetStop(Npc npc, Vector2I at)
    {
        var feet = TileCentre(at);
        return at != TileOf(npc.Position) && StallShoulder(at) && !IsTownExit(at)
            && ClearPost(feet) && FindNearbyDoor(feet) == null
            && feet.DistanceTo(Inside ? _streetHero : _hero) >= MeetingGap
            && (_stall == null || at != TileOf(_stallStep) && !_stallShoppers.Exists(s => s.Stand == at))
            && (_deliveryAt is not { } cart || at != _deliveryStand && at != TileOf(cart))
            && !_npcs.Exists(n => n.PaidMarketStand == at || !n.Indoors && n.Position.DistanceTo(feet) < 12f);
    }
}
