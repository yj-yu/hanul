using Godot;
using Hanul.Sim.Campaign;
using Hanul.Sim.Campaign.People;

namespace Hanul.Client.Campaign;

public partial class FieldView
{
    private static bool CanResumeField(CampaignRun run, SavedLocalStep step) =>
        run.CanResumeWalk && run.Hero is { } hero
        && step.Scene == SavedLocalScene.Field && step.Fits(run.World, run.HeroId)
        && !run.World.IsBusy(hero);

    internal SavedLocalStep? CaptureLocalStep()
    {
        // A save panel can already own input. An ordinary walk saves only the feet, never its destination.
        bool onPlan = _guide is { Returning: false, Plan: { } plan } && ReferenceEquals(_run?.RoadPlan, plan);
        if (!Active || !Visible || !OnTownGround || JourneyHeader || OnContact || _voyage.HasValue
            || _postcardFrame || InteractionOpen || InPassage || _run is not { } run
            || _pendingDeparture.HasValue || _pendingNode != null || _pendingBeast != null
            || _fieldArrival != null && !(onPlan && _followingSwallow && _fieldArrival == ReachSwallow)
            || _rallyWalk != null || _waitingCart != null || _guide != null && !onPlan || _directions != null || _cacheRequest >= 0
            || _bond != null || _terms != null || _exchanging != null
            || _archive != null || _grain != null || _vein != null || _sealScene != null || AtPotWithLetter
            || _teaBirds.Count != 0 || !_hero.IsFinite() || !Walkable(_hero)
            || LocalFoot.Quantise(_hero, Walkable) is not { } foot) return null;

        var step = new SavedLocalStep(run.HeroId, _region, run.World.Tick, SavedLocalScene.Field, 0, foot.X, foot.Y,
            OutdoorTurn: _spatial?.LocalTurn ?? 0);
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

    private void RestoreLocalFoot(SavedLocalStep step)
    {
        // Keep the normal arrival if the terrain changed. Never enqueue the validation route as a walk.
        Vector2 foot = new(step.X16 / 16f, step.Y16 / 16f);
        if (Walkable(foot) && (CanWalkStraight(_hero, foot) || PlanFieldWalk(_hero, foot, new Queue<Vector2>())))
            _hero = foot;
    }

    private void PresentLocalStep(CampaignWorld world, Character hero, int turn)
    {
        _moving = false;
        _walked = 0f;
        UpdateNear();
        UpdateHeader(world, hero);
        FrameFieldCamera(world, onWay: false, delta: 0f);
        UpdateFollowerMotion(world, hero, 0f);
        UpdateSpatial(world, 0f, visualStateChanged: true, initialTurn: turn);
        PositionFieldAction();
    }
}
