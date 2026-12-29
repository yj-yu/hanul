using Godot;
using Hanul.Sim.Campaign;

namespace Hanul.Client.Campaign;

public partial class TownView
{
    private (CampaignRun Run, int Region)? _firstStreet;
    private TownView? _streetLayout;
    private bool _slicingFirstStreet;

    // The opening story owns the display. Never wait for pavement, compile
    // more than one group per draw, or activate the walk on the player's behalf.
    internal bool PrepareFirstStreet(CampaignRun run, int region, bool roadReady, UnitSprites? sprites = null)
    {
        var world = run.World;
        if (_firstStreet.HasValue && _firstStreet != (run, region)) CancelFirstStreet();
        if (Active || Visible || _run != null || _spatialDetails is not { } details
            || !TownSpatialView.ExplorationEnabled || world.Tick != 0 || !run.Time.PlayerPaused
            || run is not { HeroMode: true, Autoplay: false, RulesCourt: false, AwaitingBattle: null,
                HeroInCustody: false, Hero: { Army: < 0, Follows: < 0 } hero }
            || (uint)region >= (uint)world.RegionCount || world.IsSea(region)
            || world.LocationOf(hero) != region || run.StationaryTownOf(hero) != region)
        {
            CancelFirstStreet();
            return true;
        }

        if (!_firstStreet.HasValue)
        {
            if (PrepareGround(run, region)) _firstStreet = (run, region);
            return false;
        }
        // The pavement task can overlap the road. Only one of the two
        // viewports may submit a preparation draw on a given frame.
        if (!roadReady) return false;
        return AdvanceFirstStreet(run, region, details, sprites, prepareOutfits: true);
    }

    // Paint the paving during the journey, but wait for the actual entrance
    // before placing houses and crops. A missing gate is a valid layout for
    // some towns and cannot itself be used to detect an unfinished field.
    internal bool WarmApproach(CampaignRun run, int region, UnitSprites? sprites)
    {
        if (Active || Visible || _spatialDetails is not { } details
            || !TownSpatialView.ExplorationEnabled || run.World.IsSea(region)) return true;
        if (_firstStreet != (run, region))
        {
            CancelFirstStreet();
            _firstStreet = (run, region);
        }
        if (_preparingGround == null && GateField is { } field && !field.CanSurveyStreet(run, region))
            return false;
        return AdvanceFirstStreet(run, region, details, sprites, prepareOutfits: false);
    }

    private bool _streetReady;

    private bool AdvanceFirstStreet(CampaignRun run, int region, TownLayer details, UnitSprites? sprites, bool prepareOutfits)
    {
        var world = run.World;
        if (_slicingFirstStreet)
        {
            if (!_spatial!.DrawFirstViewSlice()) return false;
            // The last draw has finished and the temporary actors are gone.
            // An early arrival bypasses this step and can still pick on demand.
            _spatial.PrepareStreetPickIndex();
            _streetReady = true;
            CancelFirstStreet();
            return true;
        }
        if (_preparingGround is { } pending)
        {
            if (!pending.Paint.IsCompleted) return false;
            if (!pending.Paint.IsCompletedSuccessfully || pending.Stop.IsCancellationRequested
                || !pending.Tiles.SequenceEqual(pending.Stamp.Plan.Tiles))
            {
                CancelGroundPreparation();
                return true;
            }
            RefreshGround(pending.Stamp, pending.Occupancy);
            return false;
        }

        if (_streetLayout != null) return AdvanceStreetLayout();
        // A return to the same pavement can have a freshly surveyed gate.
        // Let Present compare the actual lots and verge once on approach.
        if (_streetReady && _spatial?.StreetReadyFor(region, _ground, StreetApproach?.Invoke(run, region)) == true)
        {
            CancelFirstStreet();
            return true;
        }
        if (_groundStamp is not { } stamp || !ReferenceEquals(stamp.Plan, world.TownPlanOf(region))
            || stamp.Signature != Signature(stamp.Plan) || !GroundCurrent(stamp, stamp.Plan.Occupancy(world.StructureList)))
        {
            CancelFirstStreet();
            return true;
        }

        // Use only static lots, planters and the real overland gate. Keep the
        // live town's plan, visit history, street random stream and roster untouched.
        var layout = new TownView
        {
            _run = run, _region = region, _plan = stamp.Plan, _sheets = stamp.Sheets,
            _defs = world.StructureList, _ground = _ground, _signature = stamp.Signature,
            StreetApproach = StreetApproach,
        };
        // Own the temporary scene before any fallible work. The same
        // cancellation path handles skipping the story and changing course.
        _streetLayout = layout;
        layout.LoadAmbience();
        layout.LayoutStreetTiles(stamp.Plan);
        layout.LayOut(rosterOnly: true);
        // A resumed journey has the same lit hero and contact shadows.
        // The outfit queue, however, belongs only to the opening story.
        layout._sprites = sprites;
        if (prepareOutfits && sprites != null) CollectOpeningResidents(layout, sprites);
        layout._roadGate = layout.LandGate();
        layout.ResolveStreetSurvey();
        var view = _spatial ??= AttachSpatialTown(details);
        layout.PresentStreetGeometry(view, prepare: true);
        if (!view.StreetBuilt) _streetReady = false;
        return false;
    }

    private bool AdvanceStreetLayout()
    {
        var view = _spatial!;
        if (!view.AdvanceStreetBuild()) return false;
        if (!view.StreetBuilt)
        {
            CancelFirstStreet();
            return true;
        }
        var layout = _streetLayout!;
        view.ShowGateFork(layout._streetSurvey);
        if (_streetReady)
        {
            // The previous street survived. Its materials and picking
            // index are still live, so skip the hidden viewport passes.
            CancelFirstStreet();
            return true;
        }
        layout.FrameFirstStreet(view);
        view.BeginFirstView();
        _slicingFirstStreet = true;
        _streetLayout = null;
        layout.Free();
        return false;
    }

    private void FrameFirstStreet(TownSpatialView view, Vector2? doorway = null)
    {
        var world = _run!.World;
        var centre = doorway ?? RoadLanding(_roadGate.HasValue ? -1 : 1);
        var offset = new Vector2(Width, Height) * .5f - centre * StreetZoom;
        // Prepare the outdoor light the player will see at the door.
        int tick = _settled?.Wake ?? world.Tick;
        float hour = tick % CampaignWorld.TicksPerDay / (float)CampaignWorld.TicksPerHour;
        var sun = TownSpatialView.LightOnStreet(hour, _grade);
        float moon = sun.Moon;
        view.SetStreetNorth(-90f * ((doorway.HasValue ? _landGate : _roadGate)?.Inward.X ?? 0));
        view.SetOutdoorNightAmbient(moon);
        view.SetSkyMoon(world.MoonCycleDay, hour);
        // Set up the real camera and its visible street batches, then leave
        // the viewport disabled until the next single material submission.
        view.SetActive(true);
        try
        {
            if (view.BeginFrame(offset, StreetZoom, sun.Paving, hour, 0f, 0f, false)) view.EndFrame();
        }
        finally { view.SetActive(false); }
        var hall = _placed.Find(p => p.Venue == "market" && p.Door.HasValue);
        Vector2? market = hall != null && world.CityAt(_region) != null ? VenueDoor(hall) : null;
        // The real room shares pathfinding buffers with the street.
        // Only the disposable gate layout may try a route to the square.
        view.PrepareFirstActors(centre, doorway.HasValue ? null : FirstPlazaLane(centre), hour, moon, SpatialChimneys(), market);
        if (view.PreparingStreetActors && _sprites != null && _run.Hero is { } hero)
        {
            var (sheet, pose) = PersonArt(hero.Culture, hero, -1, rear: false, moving: false, 0f);
            StageSpatialPerson(view, sheet, pose, centre, left: false, sun.People, markOcclusion: true);
            view.EndFrame();
        }
    }

    private void CancelFirstStreet(bool entering = false)
    {
        if (!_firstStreet.HasValue) return;
        _firstStreet = null;
        _slicingFirstStreet = false;
        _streetLayout?.Free();
        _streetLayout = null;
        // A real visit can finish a partially built street in Present.
        // Its current gate and props are checked before anything is reused.
        if (!entering) _spatial?.CancelStreetBuild();
        _spatial?.EndFirstView();
    }
}

public partial class FieldView
{
    internal bool CanSurveyStreet(CampaignRun run, int region) =>
        _run == run && _region == region && !OnWay && !Peek && !_spatialDirty;
}
