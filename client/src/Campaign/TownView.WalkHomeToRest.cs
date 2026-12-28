using Godot;

namespace Hanul.Client.Campaign;

public partial class TownView
{
    // The offer belongs to this uninterrupted walk. Only a completed crossing
    // may carry it past ClearWalk. A detour can remember the door alone.
    private readonly record struct HomeWalk(Placed Door, InnTerms Terms);
    private HomeWalk? _homeWalk;
    private bool WalkingHomeToRest => _homeWalk.HasValue;

    private bool StillOurHome(HomeWalk walk) =>
        walk.Door == _homeDoor && walk.Terms.Region == _region && _spatialDetails != null
        && _run is { HeroMode: true, Autoplay: false, Hero: { IsAlive: true } hero } run
        && hero.Id == walk.Terms.Hero && hero.Region == _region && run.World.HomeOf(hero) == _region
        && run.World.LocationOf(hero) == _region && run.StationaryTownOf(hero) == _region;

    private bool TryWalkHomeToRest(InnTerms shown)
    {
        if (!shown.Home || !AtInnKeeper || _inside?.Door == null || WalkingHomeToRest) return false;
        if (_homeDoor is not { Door: not null } home || HeroBlocked(VenueDoor(home))) return false;
        var walk = new HomeWalk(home, shown);
        if (!StillOurHome(walk)) return false;

        ClearWalk();
        // A route to an inaccessible floor point may end on the nearest tile.
        // The last waypoint added by WalkDownSteps is beyond the sill.
        if (!WalkDownSteps() || _hero.Y < RoomHeight && (_walkPath.Count < 2 || _walkPath[^2] != RoomExitPoint))
        {
            ClearWalk();
            return false;
        }
        _homeWalk = walk;
        return true;
    }

    private void WalkHomeOnStreet(HomeWalk walk)
    {
        if (CanOpenTownGuide && StillOurHome(walk) && TryGuidedDoor(walk.Door, useFoodStall: false))
            _homeWalk = walk;
        else HomeWalkBlocked();
    }

    private void ArriveHome(HomeWalk walk)
    {
        var destination = _pendingDoor;
        ClearWalk();
        if (!StillOurHome(walk)) { HomeWalkBlocked(); return; }
        if (Inside)
        {
            if (_inside != walk.Door || RoomQuilt is not { } quilt
                || _hero.DistanceSquaredTo(QuiltEdge(quilt)) > 1f)
            {
                HomeWalkBlocked();
                return;
            }
            _nearKeeperFeet = quilt;
            FaceHero(quilt - _hero);
            FinishHomeRest(walk.Terms);
            return;
        }

        UpdatePrompts();
        if (destination != walk.Door || _atDoor != destination) { HomeWalkBlocked(); return; }
        OpenHomeDoor(walk.Door);
        if (_inside != walk.Door || RoomQuilt is not { } mat) { HomeWalkBlocked(); return; }

        // Replace the default aisle walk. The quilt centre blocks movement
        // and a keeper route would open the card a full counter's width away.
        ClearWalk();
        Vector2 target = QuiltEdge(mat);
        if (WalkInsideTo(target, null) && _walkPath.Count != 0 && _walkPath[^1] == target)
            _homeWalk = walk;
        else HomeWalkBlocked();
    }

    private static Vector2 QuiltEdge(Vector2 quilt) => quilt + Vector2.Down * 9f;

    private void HomeWalkBlocked()
    {
        ClearWalk();
        SetBuilderFooter(Loc.T("이곳까지 걸어서 갈 길을 찾지 못했다."));
        _flash = 2.5f;
    }
}
