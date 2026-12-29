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

    private static bool CanKeepFieldStep(CampaignRun run, SavedLocalStep step, bool forSave) =>
        (forSave ? run.CanSaveWalk : run.CanResumeWalk) && run.Hero is { } hero
        && step.Scene == SavedLocalScene.Field && step.Fits(run.World, run.HeroId)
        && !run.World.IsBusy(hero);

    private SavedWaypost? CaptureWaypost()
    {
        if (_guide is not { Plan: null, Watcher: < 0, ReturnCourse: null } guide
            || _run is not { RoadPlan: null } run || IsSailingExit(run.World, guide.Exit)) return null;
        if (guide.Directions == null)
            return guide.Personal ? new(guide.Exit.Region, guide.Returning ? -1 : guide.Beyond, guide.Returning) : null;

        // A search, a market walk and a lead from a resident are safe
        // pedestrian stops. Leave orders and appointments to their owners.
        var tip = guide.Directions;
        if (tip.From != _region || tip.To != guide.Exit.Region || tip.Hero != run.HeroId
            || tip.Sortie != null || tip.Watch != null || tip.Mission != null || tip.Contact != null
            || guide.Beyond >= 0 || !tip.WalkToSign) return null;
        // No invitation on the return walk. A stale lead may keep the
        // foothold, but must not turn into a different person's invitation.
        if (guide.Returning) return new(tip.To, Returning: true);
        SavedSignGuide? lead = tip.HasSearcher && _searchLead is { Homeward: false } walker && walker.Id == tip.Searcher
            ? new(SavedGuideKind.Search, tip.Searcher)
            {
                SearchFoot = walker.Feet.IsFinite() && LocalFoot.Quantise(walker.Feet, Walkable) is { } at
                    ? (at.X, at.Y) : null,
            }
            : tip.Market && run.CanLeadMarketRoad(tip) ? new(SavedGuideKind.Market)
            : tip.News is { } news && run.NewsFrom(news.Speaker)?.Rumor == news.Rumor
                ? new(SavedGuideKind.News, news.Speaker)
            : tip.LocalSpeaker is int speaker && tip.Venue is "market" or "tavern"
                ? new(tip.Venue == "market" ? SavedGuideKind.MarketTip : SavedGuideKind.InnTip, speaker) : null;
        return new(tip.To) { Guide = lead == null ? null : lead with { Landed = guide.Landed } };
    }

    internal SavedLocalStep? CaptureLocalStep(bool forSave = false)
    {
        // Save a bend to look toward, never a move or its callback.
        bool onPlan = _guide is { Returning: false, Plan: { } plan } && ReferenceEquals(_run?.RoadPlan, plan);
        var post = CaptureWaypost();
        bool keepGuide = onPlan || post != null;
        // A withdrawn offer still gives us a safe foothold. Only a sign
        // chosen by the player may outlive its invitation as a private pin.
        if (post is { Returning: false, Guide: null } && _guide?.Directions != null) post = null;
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
        return CanKeepFieldStep(run, step, forSave) ? step : null;
    }

    internal void ResumeLocalStep(CampaignRun run, UnitSprites? sprites, SavedLocalStep step)
    {
        if (Active || Peek || _postcardFrame || !CanKeepFieldStep(run, step, forSave: false)) return;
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
        if (post.Guide is { } lead && _guide is { } guide && !RestoreSignGuide(run, guide, lead))
            _guide = null;
    }

    // A pin alone does not prove the player accepted a lead. Recheck each
    // actual invitation without starting the walk, a crossing or a payment.
    private bool RestoreSignGuide(CampaignRun run, RoadGuide guide, SavedSignGuide lead)
    {
        int to = guide.Exit.Region;
        if (lead.Kind is SavedGuideKind.MarketTip or SavedGuideKind.InnTip)
        {
            string who = lead.Person < 0 ? "" : run.PersonName(lead.Person);
            guide.Directions = new(_region, to, run.HeroId, who, -1,
                lead.Kind == SavedGuideKind.MarketTip ? "market" : "tavern") { LocalSpeaker = lead.Person };
            return true;
        }
        if (lead.Kind == SavedGuideKind.News)
        {
            if (run.NewsFrom(lead.Person) is not { } news || run.NewsRoad(_region, news) != to) return false;
            guide.Directions = TownDirections.ForNews(_region, to, -1, news);
            return true;
        }

        TownDirections tip;
        if (lead.Kind == SavedGuideKind.Search)
        {
            UpdateRally(run.World);
            // Yesterday's cart can leave the gate before an accepted search
            // expires. Recheck the saved bearer, never recruit today's one.
            if (run.World.RallyAt(_region) is not { Won: false } report || report.Offer.To != to
                || WaitingSearcher != -1 || !AvailableSearcher(run.World, _region, lead.Person)
                || (_rallyReport == report ? _searchVolunteer : SearchVolunteer(run, report)) != lead.Person) return false;
            tip = new(_region, to, run.HeroId, SearchName(lead.Person), -1, null, Searcher: lead.Person);
        }
        else if (lead.Kind == SavedGuideKind.Market && run.ResumeMarketRoad(_region, to) is { } market)
            tip = market;
        else return false;

        // The lantern takes its own path around the cart and may have a
        // different lead even after joining the lane. At rest it looks back.
        // E will plan a fresh approach from this foot, never from a saved queue.
        if (tip.HasSearcher && lead.SearchFoot is { } saved)
        {
            var at = new Vector2(saved.X16 / 16f, saved.Y16 / 16f);
            if (Reachable(at))
            {
                PlaceSearcher(at, 0f);
                guide.Directions = tip;
                return true;
            }
        }

        // A missing or obstructed footprint falls back to today's shoulder.
        var walk = PlanVergeWalk(guide, guide.Lane);
        var (join, foot) = NearestLaneStep(guide.Lane);
        float along = guide.Lane[join - 1].DistanceTo(foot);
        for (int i = 1; i < join; i++) along += guide.Lane[i - 1].DistanceTo(guide.Lane[i]);
        walk.AdvanceTo(guide.Landed ? walk.Stop : along + 76f);
        if (!Reachable(walk.Feet)) return false;
        if (tip.Market)
        {
            walk.Heading = walk.Feet.DirectionTo(_hero);
            _marketWalk = walk;
        }
        else PlaceSearcher(walk.Feet, walk.Distance);
        guide.Directions = tip;
        return true;

        bool Reachable(Vector2 feet) => Walkable(feet)
            && (CanWalkStraight(_hero, feet) || PlanFieldWalk(_hero, feet, new Queue<Vector2>()));

        void PlaceSearcher(Vector2 feet, float walked)
        {
            _searchWalk = null;
            _searchApproach.Clear();
            _searchLead = new(lead.Person, feet, feet.DirectionTo(_hero), walked, false);
        }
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
