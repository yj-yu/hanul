using Godot;
using Hanul.Sim.Campaign;

namespace Hanul.Client.Campaign;

public partial class TownView
{
    // A sidestep cancels all automatic actions, but the chosen door can
    // still be found by following the same paving marks on foot.
    private Placed? _detour;
    private bool _detourKeeper;
    private bool HasDetour => _detour != null || _pausedSortie != null;
    private TownDirections? StreetSortie => _outboundRoad is { Sortie: not null } or { News: not null }
        ? _outboundRoad : _pausedSortie;

    private void ForgetDetour()
    {
        if (_detour == null) return;
        _detour = null;
        _detourKeeper = false;
        ClearStreetWalk();
    }

    private (Placed? Door, bool Keeper) StreetDestination =>
        _walkingToPlaza && _firstWalkCaption == null && _pendingDoor != null
            ? (_pendingDoor, _meetInstructor) : (_detour, _detourKeeper);

    private void PauseVenueWalk()
    {
        var destination = StreetDestination;
        var sortie = StreetSortie;
        var post = _barracksWalk;
        int? speaker = destination.Door == _newsDoor ? _newsSpeaker : null;
        ClearWalk();
        if (destination.Door?.Venue == "barracks") _barracksWalk = post;
        if (speaker != null) { _newsDoor = destination.Door; _newsSpeaker = speaker; }
        (_detour, _detourKeeper) = destination;
        _pausedSortie = sortie;
    }

    // StartChat stops the walk. Keep only the visual route through the
    // conversation, never a queued interaction with the door or keeper.
    private void InteractOnStreet(Npc? selected = null)
    {
        if (selected == null && _nearNpc == null) ForgetDetour();
        var destination = StreetDestination;
        var sortie = StreetSortie;
        if (selected != null) SpeakToResident(selected);
        else Interact();
        if (Chatting && !Inside) _pausedSortie = sortie;
        if (Chatting && !Inside && destination.Door != null && _placed.Contains(destination.Door))
            (_detour, _detourKeeper) = destination;
    }

    private List<Vector2I>? DoorRoute(Placed place)
    {
        if (place.Door is not { } door || !_plan!.InBounds(door.X, door.Y) || HeroBlocked(TileCentre(door)))
            return null;
        var from = TileOf(_hero);
        var to = new Vector2I(door.X, door.Y);
        // A marked walk should use the lane, not cut across a plot. Allow
        // a short detour around a corner but not a circuit of the walls.
        var path = PathTo(from, to);
        // On a two-lane approach, stay in the open lane until the turn
        // into the door. Never add steps just to reach it head on.
        if (path.Count > 1 && place.Lot is { } lot)
        {
            var approach = to + (lot.Facing switch
            {
                Facing.North => Vector2I.Up,
                Facing.East => Vector2I.Right,
                Facing.West => Vector2I.Left,
                _ => Vector2I.Down,
            });
            if (path[^2] != approach && _plan.InBounds(approach.X, approach.Y)
                && _street[Index(approach)] && !_blocked[Index(approach)])
            {
                var lane = PathTo(from, approach);
                if (lane.Count == path.Count - 1)
                {
                    lane.Add(to);
                    path = lane;
                }
            }
        }
        int direct = Math.Abs(to.X - from.X) + Math.Abs(to.Y - from.Y);
        if (direct > 0 && (path.Count == 0 || path.Count > direct + 4 || path.Any(t => _blocked[Index(t)])))
            path = PathTo(from, to, streetsOnly: false);
        return path.Count == 0 && direct > 0 ? null : path;
    }

    private bool PlanDoorWalk(Placed place)
    {
        var path = DoorRoute(place);
        if (path == null) return false;
        if (path.Count == 0) _walkPath.Add(VenueDoor(place));
        foreach (var tile in path) _walkPath.Add(TileCentre(tile));
        return true;
    }

    // Only rebuild on stopping, never on every frame of manual movement.
    // The preview has no pending action and never advances WalkStep.
    private void ShowDetour()
    {
        if (_streetWalk != null || _pendingNpc != null || !CanOpenTownGuide) return;
        var path = _pausedSortie != null ? GateRoute() : _detour != null ? DoorRoute(_detour) : null;
        if (path == null || path.Count == 0)
        {
            _pausedSortie = null;
            ForgetDetour();
            return;
        }
        var lane = new Vector2[path.Count + 1];
        lane[0] = _hero;
        for (int i = 0; i < path.Count; i++) lane[i + 1] = TileCentre(path[i]);
        SetStreetWalk(lane);
    }

    private bool AtDetourMark(Vector2 screen)
    {
        if (!HasDetour || !CanOpenTownGuide) return false;
        if (_pausedSortie != null && AtCompanyFlag(screen)) return true;
        if (_streetWalk == null || _streetDistances == null
            || TownActionBounds()?.HasPoint(screen) == true || NpcAtView(screen) != null) return false;
        if (_pausedSortie != null && ToView(_streetWalk[^1]).DistanceTo(screen) <= 8f * _zoom) return true;
        const float step = 37f * TownSpatialView.StreetRibbonScale;
        float mark = step * .5f;
        for (int i = 1; i < _streetWalk.Length; ++i)
        {
            Vector2 a = _streetWalk[i - 1];
            var heading = a.DirectionTo(_streetWalk[i]);
            for (; mark < _streetDistances[i]; mark += step)
            {
                if (mark > _streetDistances[^1] - 1f) return false;
                var feet = a + heading * (mark - _streetDistances[i - 1]);
                if (ToView(feet).DistanceTo(screen) <= 8f * _zoom) return true;
            }
        }
        return false;
    }

    private bool ResumeAtMark(Vector2 screen)
    {
        if (_detour is not { } place || !AtDetourMark(screen)) return false;
        WalkToGuidedDoor(place);
        return true;
    }
}
