using Godot;
using Hanul.Client.Ui;
using Hanul.Sim.Campaign;
using Hanul.Sim.Campaign.People;

namespace Hanul.Client.Campaign;

public partial class FieldView
{
    private int _gateHostTick = -1;
    private SavedHostStop? _eavesStop;
    private TownLot? _eavesDoor;
    private int _eavesTick = -1;
    private Character? _waitingHost;
    private Vector2? _waitingFeet, _hostVerge;
    private (RoadGuide Road, int Host, int Traveller, Vector2 Feet)? _farewell;

    // Resolve this after the watch and muster have claimed their ground.
    // The former companion stays here when the hero walks away. A named
    // guide or searcher already on the road cannot also stand at the gate.
    private void StageGateGuests(TownSpatialView? view, Color tint, List<(float Y, Action Draw)>? order)
    {
        // Membership and silver change on world steps. Recheck on input too.
        var rescue = InCustody ? _rescueTick == _run!.World.Tick ? _rescue : FindRescuer() : null;
        _rescueTick = InCustody ? _run!.World.Tick : -1;
        if (_rescue != rescue)
        {
            _stranded = null;
            _rescue = rescue;
        }
        int id = rescue?.Person ?? (_hasTown && !OnWay && !_sea && !Peek && MarchArmy == null && !OnGateMarch
            ? _run!.StrandedAt(_region) : -1);
        if (id < 0
            || _gateGuide is { Visible: true } guide && guide.Person.Id == id
            || _searchLead?.Id == id)
            _stranded = null;
        else if (_stranded?.Person.Id != id)
        {
            _stranded = null;
            if (rescue is { } offer && _run!.World.CharacterById(id) is { } friend)
                _stranded = RescueWalk(friend, offer.Price > 0);
            else if (_run!.World.CharacterById(id) is { } person && WaitingVerge(stranded: true) is { } goal)
            {
                Vector2 start = _partingFoot is { } old && old.Person == id
                    && old.Feet.DistanceSquaredTo(goal) < 90 * 90 && Walkable(old.Feet)
                    && CanWalkStraight(old.Feet, goal) ? old.Feet : goal;
                _stranded = new GateWalker(person, start, goal, start);
            }
        }
        if (_stranded is { Moving: true } guest)
        {
            Vector2 feet = rescue != null && !UiFx.Still
                ? guest.Start.MoveToward(guest.Goal, 32f * (_time - _rescueSince))
                : !UiFx.Still && _fieldPaySince is { } since
                ? guest.Start.MoveToward(guest.Goal, HeroSpeed * (_time - since)) : guest.Goal;
            _stranded = guest with { Feet = feet };
        }
        StageWaitingHost(view, tint, order);
        if (_run is not { LastHostStop.Venue: not null } run || !TownWalkAllowed
            || OnGateMarch || _guide != null || SortieProgress != null || InCustody)
        {
            _eavesStop = null;
            _eavesDoor = null;
            _eavesTick = -1;
        }
        else if (_eavesTick != run.World.Tick)
        {
            _eavesStop = ReturningHost(out _eavesDoor);
            _eavesTick = run.World.Tick;
        }
        StageHostEaves(view, order, _eavesStop?.Venue, _eavesDoor);
    }

    // Leave the hand lantern at a public stop. A family door, a porter
    // carrying rice or a new duty is not an invitation to follow.
    private SavedHostStop? ReturningHost(out TownLot? door)
    {
        door = null;
        if (_run is not { } run || !TownWalkAllowed || OnGateMarch || _guide != null
            || SortieProgress != null || InCustody
            || TownView.PublicHostAt(run, _region) is not { } stop) return null;
        int id = stop.Person;
        if (_gateGuide?.Person.Id == id || _stranded?.Person.Id == id || _searchLead?.Id == id
            || _traveller?.Id == id) return null;
        door = TownView.HostAddress(run.World, stop);
        return door == null ? null : stop;
    }

    private bool VisitHostEaves(Vector2? point)
    {
        if (_eavesStop is not { } stop || _onTownRoad || !TownWalkAllowed
            || (point is { } at ? !HostEavesAt(at) : HostEavesScreen == null)) return false;
        if (SpatialActive && (_spatialDirty || _spatial!.OrbitDragging)
            || stop != ReturningHost(out var door) || door != _eavesDoor) return true;
        if (_nearGate) CrossTownGate(_region, square: true, venue: null, hostStop: stop);
        else WalkToTownGate(square: true, hostStop: stop);
        return true;
    }

    // Both grids resolve this person independently. Walking out, changing
    // allegiance or reassigning someone before entering leaves no reservation.
    private void StageWaitingHost(TownSpatialView? view, Color tint, List<(float Y, Action Draw)>? order)
    {
        _waitingFeet = null;
        _streetHostSlots = null;
        view?.HideHostLantern();
        // The same lane can be stopped or retraced, even after parting.
        // Only somebody already standing here may see that traveller off.
        if (_farewell?.Road != _guide) _farewell = null;
        if (_run is not { } run || !_hasTown || _sea || OnWay || OnGateMarch || Peek
            || SortieProgress != null || _guide != null && _farewell == null) return;
        if ((_hero.DistanceSquaredTo(_gate) > 120 * 120 || !InView(_gate, 84f))
            && (_farewell is not { } last || !InView(last.Feet, 32f))) return;

        var world = run.World;
        if (_gateHostTick != world.Tick)
        {
            _gateHostTick = world.Tick;
            int id = run.GateHostAt(_region);
            _waitingHost = id < 0 ? null : world.CharacterById(id);
            _hostVerge = _waitingHost == null ? null : WaitingVerge();
        }
        if (_waitingHost is not { } person || _gateGuide?.Person == person || _stranded?.Person == person
            || _farewell is { } pair && (pair.Host != person.Id || pair.Traveller == person.Id)
            || _searchLead?.Id == person.Id || run.OnSearchShift(_region, person.Id)
            || _traveller?.Id == person.Id) return;

        var street = HostOnStreet(view, run);
        if ((street ?? _hostVerge) is not { } feet || _farewell is { } sentry && sentry.Feet != feet) return;
        var heading = FieldScreenDirection((street.HasValue ? GateApproachFoot : _gate + Vector2.Down * 26) - feet);
        bool left = heading.X < 0;
        var pose = new RoadPose(heading, left, heading.Y < -.1f, 0, false);
        var (sheet, frame) = RoadWalkerArt(world, person, pose);
        if (sheet == null) return;
        var offset = new Vector2(left ? -8 : 8, -12);
        bool fellow = run.ArrivedTogether(person.Id, _region);
        bool bowl = !fellow && _farewell == null && _searchLead == null && _gateGuide == null
            && TownView.SharedSupperYesterday(run, _region, person.Id);
        _waitingFeet = feet;
        if (view != null)
        {
            view.AddContact(feet, field: true, scale: PersonScale);
            int first = view.StreetSpriteCount;
            view.AddSprite(sheet, frame, feet, PersonSpriteOffset, ColumnLight(tint), left, pixelSize: PersonScale);
            view.ShowHostLantern(TownView.HostLantern, feet, offset, left);
            if (fellow) ShowTravelPack(view, this, feet, left);
            else if (bowl) TownView.ShowSupperBowl(view, this, feet, left, feet.DistanceTo(_hero));
            if (street.HasValue) _streetHostSlots = (first, view.StreetSpriteCount);
            if (_openingLandscape != null) _openingHostSlots = (first, view.StreetSpriteCount);
        }
        else order!.Add((feet.Y, () =>
        {
            DrawRoadWalker(world, person, pose, feet - _camera);
            TownView.DrawFlatHostLantern(this, feet - _camera, offset, left);
            if (fellow) ShowTravelPack(null, this, feet - _camera, left);
            else if (bowl) TownView.ShowSupperBowl(null, this, feet - _camera, left, feet.DistanceTo(_hero));
        }));
    }

    private Vector2? WaitingVerge(bool stranded = false)
    {
        // The far side of the muster must stay clear of both sentries, the
        // fish rack and the route to the drill ground. A verge may sit
        // inside a road's clearance margin on the bend into town.
        ReadOnlySpan<int> rows = stranded ? [31, 50, 16] : [48, 23];
        foreach (int y in rows)
        for (int i = 0; i < 8; i++)
        {
            int x = (stranded ? 54 : 48) + 14 * (i / 2);
            var feet = _gate + new Vector2(i % 2 == 0 ? x : -x, y);
            if (!Walkable(feet) || IsWater(feet) || _rackFeet is { } rack &&
                (rack.DistanceSquaredTo(feet) < 27 * 27 || (rack + new Vector2(19, 7)).DistanceSquaredTo(feet) < 21 * 21
                || (rack + new Vector2(6, 20)).DistanceSquaredTo(feet) < 19 * 19)
                || _posts.Any(p => p?.Fire?.DistanceSquaredTo(feet) < 16 * 16)
                || _townLights.Exists(p => p.Feet.DistanceSquaredTo(feet) < 14 * 14)
                || _sites.Exists(p => p.Feet.DistanceSquaredTo(feet) < 24 * 24)
                || _decor.Exists(p => p.Feet.DistanceSquaredTo(feet) < 11 * 11)
                || GateCompany != null && _musterFeet.Exists(p => p.DistanceSquaredTo(feet) < 17 * 17)
                || !stranded && _stranded?.Goal.DistanceSquaredTo(feet) < 20 * 20
                || CrowdsCompanions(feet)
                || stranded && !CanWalkStraight(_gate + Vector2.Down * 18, feet))
                continue;
            return feet;
        }
        return null;
    }

    private bool CrowdsCompanions(Vector2 feet)
    {
        foreach (var (slot, _, _) in _companyFile)
            if (_followerMotion[slot].Index < 0 && _joiningFeet[slot].Goal.DistanceSquaredTo(feet) < 14 * 14)
                return true;
        return false;
    }

    private bool ClickWaitingHost(Vector2 click)
    {
        if (_waitingFeet is not { } feet || !TownWalkAllowed || _onTownRoad || _guide != null) return false;
        bool cameraBusy = SpatialActive && (_spatialDirty || _spatial!.OrbitDragging);
        if (_streetHostSlots is { } slots)
        {
            // Hover is disabled during a turn. Still consume a click on the
            // displayed sprite so it cannot become a walk to the ground below.
            if (cameraBusy) return _spatial!.HitsFieldParty(click, slots.First, slots.End, exactGate: true);
            if (PointedStreetHost(click) == null) return false;
        }
        else if (RackPoint(feet, 10).DistanceSquaredTo(click) > 14 * 14) return false;

        // The post or search duty can change between staging and the click.
        if (cameraBusy || _waitingHost is not { } host || _run is not { } run
            || _gateGuide?.Person == host || _stranded?.Person == host
            || _searchLead?.Id == host.Id || _traveller?.Id == host.Id
            || run.GateHostAt(_region) != host.Id || run.OnSearchShift(_region, host.Id)) return true;
        if (_nearGate) CrossTownGate(_region, square: true, venue: null);
        else WalkToTownGate(square: true);
        return true;
    }
}
