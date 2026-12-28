using Godot;
using Hanul.Sim.Campaign;
using Hanul.Sim.Campaign.People;
using Hanul.Sim.Content;

namespace Hanul.Client.Campaign;

public partial class TownView
{
    // A stop is a walk on this street only. Leave the resident's old route
    // intact until a different, reachable door has room for them.
    private (List<Vector2I> Path, string? Venue)? ResidentStop(Npc npc, bool rice)
    {
        if (_run is not { HeroMode: true } || _plan == null || Inside || Building
            || !CanWaitForVisitor(npc) || !CanGiveLocalLead(npc) || BusyAtStop(npc) || npc == _hostTrip?.Walker
            || _rice is { } share && share.Neighbour == npc && (!rice || !share.Served))
            return null;

        Placed? home = null;
        List<string> venues;
        if (npc.Id < 0)
        {
            if (!rice || !IsRicePorter(npc)) return null;
            venues = ["tavern"];
        }
        else
        {
            if (ResidentForStop(npc) is not { } person) return null;
            // The watch sent this measure to the inn, even across town.
            // If the kitchen has no free doorstep, keep the resident's own plans.
            if (rice && LocalDelivery && ResidentDoorRoute(npc, null, ["tavern"], nearby: false) is { } inn)
                return inn;
            home = FamilyDoor(person);
            venues = ResidentVenues(person, rice);
            // The outdoor stall can be far from the market hall. Try other doors first.
            if (rice || _stall?.DistanceTo(npc.Position) < 3 * Tile
                || _marketDoor is { } market && TileCentre(market).DistanceTo(npc.Position) < 3 * Tile)
            {
                venues.Remove("market");
                venues.Add("market");
            }
        }

        return ResidentDoorRoute(npc, home, venues, nearby: npc.Id >= 0);
    }

    private bool BusyAtStop(Npc npc) => HasBasket(npc) || npc == _parted?.Person || npc == _unloader
        || npc == _errandWalk?.Leader || npc == _approachingLead?.Speaker || npc == _roadTalk?.Speaker
        || npc == _marketHand || npc.Path == _handRoute;

    private Character? ResidentForStop(Npc npc) => ResidentForStop(_run!.World, npc.Id);

    // The same worker must be eligible when seen from the field and
    // when the street accepts a request to join their route.
    internal static Character? ResidentForStop(CampaignWorld world, int id)
    {
        if (world.CharacterById(id) is not { IsAlive: true, Follows: < 0, Governs: < 0 } person
            || person.Post is not (CharacterPost.Drifter or CharacterPost.Courtier)
            || world.IsHero(id) || world.IsOfficer(person) || world.MissionOf(id) != null)
            return null;
        return person;
    }

    private (List<Vector2I> Path, string? Venue)? ResidentDoorRoute(Npc npc, Placed? home, List<string> venues, bool nearby, bool shift = false)
    {
        var from = TileOf(npc.Position);
        var doors = _townDoors.Where(p => p == home || p.Venue is { } key && venues.Contains(key))
            .OrderBy(p => p == home ? -1 : venues.IndexOf(p.Venue!))
            .ThenBy(p => npc.Position.DistanceSquaredTo(VenueDoor(p)));
        foreach (var place in doors)
        foreach (var stop in WaitingPlaces(npc, place, shift))
        {
            if (!FreeStreetStop(npc, stop) || !ClearForResident(npc, stop)
                || FolkPath(from, stop) is not { Count: > 0 } path
                || nearby && path.Count is < 3 or > 20) continue;
            // A conversation can end mid-step. Turn at the tile centre
            // when the direct first stride would clip a wall.
            if (!OpenHostLane(npc.Position, TileCentre(path[0]), true)) path.Insert(0, from);
            return (path, place.Venue);
        }
        return null;
    }

    private bool ClearForResident(Npc npc, Vector2I stop)
    {
        var feet = TileCentre(stop);
        return !_npcs.Exists(n => n != npc && n.Path.Count != 0 && n.Path[^1] == stop)
            && !_innerPosts.Any(p => p is { } post && (post.Feet.DistanceTo(feet) < 13 || post.Hearth.DistanceTo(feet) < 13))
            && (_postHall == null || VenueDoor(_postHall).DistanceTo(feet) > Tile * 1.5f)
            && _tideStaff?.Foot.DistanceTo(feet) is not < Tile && _watchTrail?.Depot?.DistanceTo(feet) is not < Tile;
    }

    // Keep these public doors within SavedHostStop's existing venue list.
    // A family doorstep has a position and a null venue, just as for a guide.
    private List<string> ResidentVenues(Character person, bool rice)
    {
        var world = _run!.World;
        var venues = new List<string>();
        void Prefer(string? venue)
        {
            if (venue != null && !venues.Contains(venue)) venues.Add(venue);
        }

        if (Daylight.IsNight(Hour)) Prefer("tavern");
        if (rice && world.HouseOf(person)?.Seat == _region) Prefer("temple");
        if (rice && person.Silver < CampaignWorld.MealPrice) Prefer("tavern");
        Prefer(AimVenue(person));
        int calling = world.CallingOf(person.Id).Calling;
        if (calling >= 0)
            Prefer(world.CallingList[calling].Skill.Name switch
            {
                "arms" => "office",
                "letters" => "school",
                "faith" or "divination" => "temple",
                "trade" or "hunting" or "medicine" or "smithing" or "seafaring" => "market",
                "cooking" or "performance" or "gambling" => "tavern",
                _ => null,
            });
        Prefer(world.HabitOf(person)?.Place switch
        {
            HabitPlace.Shrine => "temple",
            HabitPlace.Inn => "tavern",
            HabitPlace.Market => "market",
            _ => null,
        });
        if (person.HasTrait(CharacterTrait.Pious)) Prefer("temple");
        if (person.HasTrait(CharacterTrait.Scholarly)) Prefer("school");
        if (rice) Prefer("tavern");
        Prefer(person.BestAbility() switch
        {
            Ability.Wisdom => "school",
            Ability.Command or Ability.Governance => "office",
            Ability.Charm => "tavern",
            _ => "market",
        });
        Prefer("tavern");
        Prefer("temple");
        if (person.Post == CharacterPost.Courtier) Prefer("office");
        Prefer("market");
        return venues;
    }
}
