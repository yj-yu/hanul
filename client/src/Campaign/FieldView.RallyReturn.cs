using Godot;

namespace Hanul.Client.Campaign;

public partial class FieldView
{
    internal bool ReturnWatchToGate(CampaignRun run, int region)
    {
        if (_run != run || _region != region || !RallyReady || _rallyWalk is not { } outing
            || outing.Town != region || outing.Hero != run.HeroId || run.Hero is not { } hero
            || run.World.RallyAt(region) is not { Local: false } report || report.Offer != outing
            || Peek || _postcardFrame || OnWay || !_hasTown || _sea || InteractionOpen
            || _guide != null || _gateGuide != null || _traveller is { Joined: true }
            || (run.NewsArrival ?? run.TrackedMarketRoad)?.To == region) return false;

        // Keep the surveyed gate, paving and player's orbit. Drop the old
        // milestone and its column before placing any of the survivors.
        _spatial?.SetActive(false);
        IncomingGate = null;
        ReturnLane = null;
        ClearDirections();
        ClearCrossroads();
        CancelFieldWalk();
        ResetSortie();
        ResetFieldTrail();
        _townLook = Vector2.Zero;
        _hero = RegionalArrival(null);
        _fieldHeading = Vector2.Down;
        _moving = _faceLeft = _faceRear = false;
        _walked = 0f;
        _rallyStamp = null;
        _gateHostTick = -1;
        _waitingFeet = null;
        _roadFoot = null;

        // Restage in one draw, even in Light mode. Calling _Process here
        // would poll movement, claim events and potentially start orders.
        var world = run.World;
        FrameFieldCamera(world, onWay: false, delta: 0f);
        UpdateFollowerMotion(world, hero, 0f);
        CheckCrossroads();
        UpdateRally(world);
        FollowSearchParty(world, hero);
        UpdateNear();
        UpdateHeader(world, hero);
        UpdateSpatial(world, 0f, visualStateChanged: true);
        PositionFieldAction();
        QueueFieldFrame(0, world.Tick, changed: true);
        return true;
    }
}
