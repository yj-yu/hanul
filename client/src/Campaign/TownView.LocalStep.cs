using Godot;
using Hanul.Sim.Campaign;

namespace Hanul.Client.Campaign;

public partial class TownView
{
    private int _loadedStreetTurn, _loadedRoomTurn;

    // An ordinary street greeting stops the walker without opening a panel.
    // Keep the same pace while reading a lunch invitation.
    internal bool OnTownWalk => Active && Visible && !Building && !InnOpen
        && !_settled.HasValue && !RestingInTown && _plan != null;

    // The surveyed field entrance is a walkable road through the wall.
    // A cancelled walk can still leave the traveller under that arch.
    private bool CanSaveStreetTile(Vector2I tile) => IsLocalStop(tile)
        || _roadGate is { } gate && tile == gate.Arch && IsGatePassage(tile);

    internal SavedLocalStep? CaptureLocalStep()
    {
        // A street greeting takes place on the same ground. Restore the step,
        // never the transient speech bubble. Road encounters own their exit.
        if (!OnTownWalk || RoadTalkActive || _run is not { } run || !_hero.IsFinite()) return null;
        // Only an occupied bench may round to its exact centre. A standing
        // hero keeps the nearest free sixteenth, even just after getting up.
        bool CanStand(Vector2 at) => Inside
            ? !RoomBlocked(at) && (at != GuestBench || TableGuest == null || TogetherAtBench)
            : CanSaveStreetTile(TileOf(at)) && !HeroBlocked(at);
        if (LocalFoot.Quantise(_hero, CanStand) is not { } foot) return null;
        int turn = _loadedStreetTurn;
        if (turn == 0)
            turn = !Inside && _spatialDetails != null && IncomingGate is { } frame
                ? TownSpatialView.ArrivalTurn(_spatial, AlignEntrance(frame), _plan!, Tile, run.World.RegionData(_region).Terrain, _region)
                : _spatial?.LocalTurn ?? 0;
        var step = new SavedLocalStep(run.HeroId, _region, run.World.Tick,
            Inside ? SavedLocalScene.Room : SavedLocalScene.Street, _signature,
            foot.X, foot.Y, _inside?.Lot?.Id ?? -1,
            OutdoorTurn: turn,
            RoomTurn: Inside ? _roomSpatial?.LocalTurn ?? 0 : 0,
            Square: CaptureSquareWalk());
        return step.Fits(run.World, run.HeroId) ? step : null;
    }

    internal void ResumeLocalStep(CampaignRun run, UnitSprites? sprites, SavedLocalStep step)
    {
        if (Active || step.Scene is not (SavedLocalScene.Street or SavedLocalScene.Room)
            || !step.Fits(run.World, run.HeroId)) return;
        OpenStreet(run, sprites, step.Region, step);
    }

    // Resolve the actual public door or the hero's own home. Keep the normal
    // entrance as the origin for residents, saved appointments and the guard.
    private (Vector2 Feet, Placed? Room)? SavedStreetLanding(SavedLocalStep step)
    {
        if (step.Layout != _signature) return null;
        Placed? room = null;
        Vector2 feet = new(step.X16 / 16f, step.Y16 / 16f);
        if (step.Scene == SavedLocalScene.Room)
        {
            room = _townDoors.Find(p => p.Lot?.Id == step.Door);
            if (room?.Door is not { } door || room.Venue == null
                && (room != _homeDoor || !HeroHasHomeHere() || _spatialDetails == null)) return null;
            feet = TileCentre(door);
        }
        var from = TileOf(_hero);
        var to = TileOf(feet);
        if (!CanSaveStreetTile(to) || HeroBlocked(feet) || room != null && !_street[Index(to)]
            || from != to && PathTo(from, to, streetsOnly: false, local: true).Count == 0) return null;
        return (feet, room);
    }

    private void RestoreLocalFeet(SavedLocalStep step, Vector2 street, Placed? room)
    {
        // Returning workers and guests have first claim on a remembered spot.
        // Leave the starting position alone if the entire doorstep is busy.
        if (!ClearOfResidents(street))
        {
            Vector2? nearby = null;
            foreach (var (dx, dy) in Steps)
            {
                var tile = TileOf(street) + new Vector2I(dx, dy);
                var next = TileCentre(tile);
                if (!IsLocalStop(tile) || !_street[Index(tile)] || HeroBlocked(next) || !ClearOfResidents(next)) continue;
                nearby = next;
                break;
            }
            if (!nearby.HasValue) return;
            street = nearby.Value;
        }
        _hero = street;
        _loadedStreetTurn = step.OutdoorTurn;
        ZoomTo(_zoom);
        if (room == null) return;

        // Rebuild only what is already in the room. EnterInterior would
        // cross the threshold, start an aisle walk and welcome a visitor.
        _streetHero = _hero;
        _streetZoom = _zoom;
        _inside = room;
        _roomPresented = false;
        _hero = new Vector2(step.X16 / 16f, step.Y16 / 16f);
        UseRoom(PlanRoom(room));
        GatherHousehold();
        PrepareShiftPartner();
        BeginTableWalk();
        // Only a guest at this inn's own door can pass BeginTableWalk.
        // Restore the occupied stool before checking the route to the exit.
        bool resumeBench = _hero == GuestBench && TableGuest != null;
        if (resumeBench) TableSeated = true;
        RefreshRoomHands();
        if (!CanStandInRoom())
        {
            EndTableWalk();
            ForgetRoomHands();
            _roomPartner = null;
            _roomDrop = null;
            _inside = null;
            _hero = _streetHero;
            return;
        }
        _loadedRoomTurn = step.RoomTurn;
        RecogniseRoomHand(room);
        if (_hero == LunchSeat && _innBreak is { Arrival: { } lunch } visit && SittingAtLunch(visit)
            && KnownHand(visit.Person)?.Tick == lunch.Tick) visit.HeroSeated = true;
        if (room.Venue == "barracks") RememberGateDuty();
        if (resumeBench)
        {
            _benchGuest = TableGuest;
            _seatedVisit = _run!.LastHostStop;
        }
        _nearKeeperFeet = KeeperInReach(_keeper) ? _keeper
            : _secondKeeper is { } second && KeeperInReach(second) ? second : null;
        FindFixture();
        _faceRear = true;
        _heroHeading = Vector2.Up;
        ZoomTo(_streetZoom);
    }

    private bool CanStandInRoom()
    {
        // RoomBlocked leaves the doorway open. Apply MoveInside's outer
        // limit too, so a save on the last tread stays on the stairs.
        float edge = RoomHeight + (_spatialDetails == null ? 0f : TownSpatialView.RoomStreetEdge - 2f);
        if (_hero.Y > edge || RoomBlocked(_hero)
            || TableGuest != null && _hero.DistanceSquaredTo(TableFeet) < 64f
            || _roomHands.Exists(hand => _hero.DistanceSquaredTo(hand.Feet) < 64f)
            || _roomPartner is { } worker && _hero.DistanceSquaredTo(worker.Feet) < 64f) return false;
        for (int i = 0; i < _atHomeCount; ++i)
            if (_hero.DistanceSquaredTo(HouseholdFeet(i)) < 64f) return false;

        // A floor click may accept the nearest reachable point. Restoring
        // requires an exact route to the sill, with no pending walk or talk.
        bool reachable = WalkInsideTo(RoomExitPoint, null) && _walkPath.Count > 0 && _walkPath[^1] == RoomExitPoint;
        _walkPath.Clear();
        return reachable;
    }
}
