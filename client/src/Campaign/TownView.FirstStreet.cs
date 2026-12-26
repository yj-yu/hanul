using Godot;
using Hanul.Sim.Campaign;

namespace Hanul.Client.Campaign;

public partial class TownView
{
    private (CampaignRun Run, int Region)? _firstStreet;
    private bool _slicingFirstStreet;

    // The opening story owns the display. Never wait for pavement, compile
    // more than one group per draw, or activate the walk on the player's behalf.
    internal bool PrepareFirstStreet(CampaignRun run, int region, bool roadReady)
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
        return AdvanceFirstStreet(run, region, details);
    }

    // Loading a roadside save skips the opening story. Start the same cold
    // material passes behind that road. Never change a previously visited
    // street or build another set of residents to do this.
    internal bool WarmApproach(CampaignRun run, int region)
    {
        if (Active || Visible || _spatialDetails is not { } details
            || !TownSpatialView.ExplorationEnabled || run.World.IsSea(region)) return true;
        if (_firstStreet != (run, region))
        {
            CancelFirstStreet();
            _firstStreet = (run, region);
        }
        return AdvanceFirstStreet(run, region, details);
    }

    private bool _streetReady;

    private bool AdvanceFirstStreet(CampaignRun run, int region, TownLayer details)
    {
        var world = run.World;
        if (_slicingFirstStreet)
        {
            if (!_spatial!.DrawFirstViewSlice()) return false;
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

        if (_run != null || _streetReady)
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
        try
        {
            layout.LoadAmbience();
            layout.LayoutStreetTiles(stamp.Plan);
            layout.LayOut(rosterOnly: true);
            layout._roadGate = layout.LandGate();
            layout.ResolveStreetSurvey();
            var view = _spatial ??= AttachSpatialTown(details);
            layout.PresentStreetGeometry(view);
            layout.FrameFirstStreet(view);
            view.BeginFirstView();
            _slicingFirstStreet = true;
        }
        finally { layout.Free(); }
        return false;
    }

    private void FrameFirstStreet(TownSpatialView view)
    {
        var world = _run!.World;
        var centre = RoadLanding(_roadGate.HasValue ? -1 : 1);
        var offset = new Vector2(Width, Height) * .5f - centre * StreetZoom;
        float hour = world.Tick % CampaignWorld.TicksPerDay / (float)CampaignWorld.TicksPerHour;
        float moon = TownSpatialView.OutdoorNightStrength(hour);
        view.SetStreetNorth(-90f * (_roadGate?.Inward.X ?? 0));
        view.SetOutdoorNightAmbient(moon);
        view.SetSkyMoon(world.MoonCycleDay, hour);
        var tint = TownSpatialView.OutdoorGroundMoonlight(Daylight.Tint(hour) * _grade, moon);
        // Set up the real camera and its visible street batches, then leave
        // the viewport disabled until the next single material submission.
        view.SetActive(true);
        try
        {
            if (view.BeginFrame(offset, StreetZoom, tint, hour, 0f, 0f, false)) view.EndFrame();
        }
        finally { view.SetActive(false); }
        view.PrepareFirstActors(centre, FirstPlazaLane(centre), hour, moon, SpatialChimneys());
    }

    internal void CancelFirstStreet()
    {
        if (!_firstStreet.HasValue) return;
        _firstStreet = null;
        _slicingFirstStreet = false;
        _spatial?.EndFirstView();
    }
}
