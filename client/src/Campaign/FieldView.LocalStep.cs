using Godot;
using Hanul.Sim.Campaign;
using Hanul.Sim.Campaign.People;

namespace Hanul.Client.Campaign;

public partial class FieldView
{
    // Esc remembers a safe foothold, with or without a personal guide.
    // A new pin can change the destination without changing the starting point.
    private SavedLocalStep? _mapWaypost;
    private CampaignRun? _mapOwner;

    internal void ForgetMapWaypost()
    {
        _mapWaypost = null;
        _mapOwner = null;
    }

    // A campaign loaded on the map need not have opened a field yet. Keep
    // the owner of the post separate from the live field's event subscription.
    internal void RememberMapWaypost(CampaignRun run, SavedLocalStep? step)
    {
        _mapOwner = step == null ? null : run;
        _mapWaypost = step;
    }

    // Cheap enough for the atlas. Recheck the ground and the road on entry.
    internal SavedLocalStep? MapWaypost(CampaignRun run) =>
        ReferenceEquals(run, _mapOwner) && !Active && run.Time.PlayerPaused && run.RoadPlan == null
        && _mapWaypost is { Scene: SavedLocalScene.Field } step && step.Tick == run.World.Tick
        && step.Hero == run.HeroId && step.Region == run.Hero?.Region ? step : null;

    private static bool CanResumeField(CampaignRun run, SavedLocalStep step) =>
        run.CanResumeWalk && run.Hero is { } hero
        && step.Scene == SavedLocalScene.Field && step.Fits(run.World, run.HeroId)
        && !run.World.IsBusy(hero);

    internal SavedLocalStep? CaptureLocalStep()
    {
        // Save a bend to look toward, never a move or its callback.
        bool onPlan = _guide is { Returning: false, Plan: { } plan } && ReferenceEquals(_run?.RoadPlan, plan);
        var post = _guide is { Personal: true, Directions: null, Plan: null, Watcher: < 0, ReturnCourse: null } guide
            && _run is { RoadPlan: null } active && !IsSailingExit(active.World, guide.Exit)
            ? new SavedWaypost(guide.Exit.Region, guide.Returning ? -1 : guide.Beyond, guide.Returning)
            : null;
        bool keepGuide = onPlan || post != null;
        bool withEscort = _rallyWalk != null || _waitingCart != null;
        bool walkingFile = _onTownRoad && (_rejoiningCart || _rallyWalk != null);
        if (!Active || !Visible || !OnTownGround || JourneyHeader || OnContact || _voyage.HasValue
            || _postcardFrame || InteractionOpen || InPassage || _run is not { } run
            || _pendingDeparture.HasValue || _pendingNode != null || _pendingBeast != null
            || _fieldArrival != null && !walkingFile && !(keepGuide && _followingSwallow && _fieldArrival == ReachSwallow)
            || _guide != null && !keepGuide || _directions != null || _cacheRequest >= 0
            || _bond != null || _terms != null || _exchanging != null
            || _archive != null || _grain != null || _vein != null || _sealScene != null || AtPotWithLetter
            || _teaBirds.Count != 0 || !_hero.IsFinite() || !Walkable(_hero)
            || LocalFoot.Quantise(_hero, Walkable) is not { } foot) return null;

        var step = new SavedLocalStep(run.HeroId, _region, run.World.Tick, SavedLocalScene.Field, 0, foot.X, foot.Y,
            OutdoorTurn: _spatial?.LocalTurn ?? 0, Waypost: post,
            Escort: withEscort && !keepGuide ? CaptureEscortPost(run) : null);
        return CanResumeField(run, step) ? step : null;
    }

    internal void ResumeLocalStep(CampaignRun run, UnitSprites? sprites, SavedLocalStep step)
    {
        if (Active || Peek || _postcardFrame || !CanResumeField(run, step)) return;
        OpenField(run, sprites, null, resuming: true, local: step);
    }

    internal void ResumeOutsideGate(CampaignRun run, UnitSprites? sprites)
    {
        // This field is suspended under the town, even if the hero has started a shift inside.
        if (Active || Peek || _postcardFrame || !run.CanResumeWalk || run.Hero is not { } hero
            || !run.World.HasTown(hero.Region) || run.World.IsOfficer(hero)) return;
        OpenField(run, sprites, null, resuming: true);
    }

    private void RestoreLocalFoot(SavedLocalStep step, bool retained)
    {
        Vector2 foot = new(step.X16 / 16f, step.Y16 / 16f);
        // The walk just made is stronger evidence than a new grid search
        // from the gate, especially in a tight gap at the back of a wall.
        if (retained && LocalFoot.Quantise(_hero, Walkable) is { } here
            && here.X == step.X16 && here.Y == step.Y16)
        {
            _hero = foot;
            return;
        }

        // A loaded or changed landscape must prove the route from the gate.
        _hero = RegionalArrival(null);
        if (Walkable(foot) && (CanWalkStraight(_hero, foot) || PlanFieldWalk(_hero, foot, new Queue<Vector2>())))
            _hero = foot;
    }

    private void RestoreWaypost(SavedLocalStep step, SavedWaypost post)
    {
        if (_run is not { } run || !OnTownGround || _guide != null || _roads.Count != _exits.Count
            || _hero != new Vector2(step.X16 / 16f, step.Y16 / 16f)
            || step.Resolve(run.World, run.HeroId, run.RoadPlan)?.Waypost == null) return;
        int target = _exits.FindIndex(exit => exit.Region == post.Region);
        if (target < 0 || IsSailingExit(run.World, _exits[target])) return;
        Vector2[] branch = BranchLane(target);
        if (branch.Length < 2) return;
        PlaceGuide(_exits[target], branch, post.Returning ? branch.Reverse().ToArray() : branch, null, post);
    }

    private void PresentLocalStep(CampaignWorld world, Character hero, int turn, SavedLocalStep? local)
    {
        _moving = false;
        _walked = 0f;
        UpdateNear();
        if (local is { Escort: { } escort }) RestoreEscortPost(local, escort);
        UpdateHeader(world, hero);
        FrameFieldCamera(world, onWay: false, delta: 0f);
        UpdateFollowerMotion(world, hero, 0f);
        UpdateSpatial(world, 0f, visualStateChanged: true, initialTurn: turn);
        PositionFieldAction();
    }
}
