using Godot;
using Hanul.Shared.Faces;

namespace Hanul.Client.Campaign;

public partial class FieldView
{
    private sealed record DepartureView(CampaignRun Run, UnitSprites? Sprites, int Hero, int Region, bool Compact);
    private enum DepartureStep { Art, Layout, Camera, Landscape, Ready }

    private DepartureView? _openingLandscape;
    private DepartureStep _openingStep;
    private float _openingSeconds, _openingPan, _openingYaw;
    private int _openingDraw;
    private Vector2 _openingSize;
    private bool _openingShown;

    private bool HasOpeningLandscape(CampaignRun run, int region) =>
        _openingLandscape is { } scene && scene.Run == run && scene.Hero == run.HeroId
        && scene.Compact == GameOptions.LowGraphics
        && scene.Region == region && run.World.Tick == 0;

    // Only the prologue sees the viewport. The field itself stays hidden and
    // inactive, with no input, event subscription or field clock until Enter.
    private DepartureView? Departure(CampaignRun run, UnitSprites? sprites)
    {
        if (!UseSpatial || Active || Visible || Peek || _run != null
            || run is not { HeroMode: true, Autoplay: false, RulesCourt: false, AwaitingBattle: null,
                HeroInCustody: false, Hero: { Army: < 0, Follows: < 0 } hero }
            || run.World.Tick != 0 || !run.Time.PlayerPaused) return null;
        var world = run.World;
        int region = run.StationaryTownOf(hero);
        if (region < 0 || world.LocationOf(hero) != region || world.IsSea(region)) return null;

        if (!HasOpeningLandscape(run, region))
        {
            _spatial?.EndFirstView();
            _openingLandscape = new(run, sprites, hero.Id, region, GameOptions.LowGraphics);
            _openingSeconds = _openingPan = 0f;
            _openingStep = DepartureStep.Art;
        }
        return _openingLandscape;
    }

    // Use the existing chapter's reading time. Never wait for a specific
    // page or defer a button press when the player advances or skips early.
    internal bool PrepareDeparture(CampaignRun run, UnitSprites? sprites)
    {
        if (_openingShown || Departure(run, sprites) == null) return true;
        if (_openingStep == DepartureStep.Ready) return _spatial!.DrawFirstViewSlice();
        DrawOpeningLandscape(0f, oneStep: true);
        if (_openingStep == DepartureStep.Ready)
        {
            _spatial!.SetActive(false);
            _spatial.BeginFirstView();
        }
        return false;
    }

    internal Texture2D? OpeningLandscape(CampaignRun run, UnitSprites? sprites)
    {
        if (Departure(run, sprites) == null) return null;
        _spatial?.EndFirstView();
        if (!_openingShown) DrawOpeningLandscape(0f);
        _openingShown = true;
        return _spatial!.LandscapeTexture;
    }

    internal void AnimateOpeningLandscape(bool last, float delta)
    {
        if (!_openingShown || Active || _openingLandscape is not { } scene || _spatial is not { } view) return;
        if (GameOptions.LowGraphics || TownSpatialView.SteadyCamera)
        {
            // Keep the viewport texture, but don't draw the same scene every
            // frame. A window resize invalidates the underlying render target.
            if (_openingSeconds > 0f || _openingSize != view.LandscapeTexture.GetSize())
            {
                _openingSeconds = _openingPan = 0f;
                DrawOpeningLandscape(0f);
            }
            else if (view.Visible && Engine.GetFramesDrawn() != _openingDraw) view.SetActive(false);
            return;
        }

        // Both panels share one arc. Reversing or advancing partway through
        // starts at the current pose. Neither the feet nor the sun move.
        float step = Mathf.Clamp(delta, 0f, 1f / 6f);
        int idle = TravellerIdleTiming.Frame(_openingSeconds, scene.Hero, false);
        _openingSeconds += step;
        _openingPan = Mathf.MoveToward(_openingPan, last ? 0f : 1f, step / (last ? 1.1f : 4.5f));
        float yaw = 3f * Mathf.SmoothStep(0f, 1f, _openingPan);
        if (view.Visible && (yaw == _openingYaw || yaw is > 0f and < 3f && Mathf.Abs(yaw - _openingYaw) < .02f)
            && idle == TravellerIdleTiming.Frame(_openingSeconds, scene.Hero, false)) return;
        DrawOpeningLandscape(yaw);
    }

    private void DrawOpeningLandscape(float yaw, bool oneStep = false)
    {
        var scene = _openingLandscape!;
        float fieldTime = _time;
        _run = scene.Run;
        _sprites = scene.Sprites;
        try
        {
            var world = scene.Run.World;
            if (_openingStep == DepartureStep.Art)
            {
                LoadFieldArt();
                _openingStep = DepartureStep.Layout;
                if (oneStep) return;
            }
            if (_openingStep == DepartureStep.Layout)
            {
                LayOut(scene.Region);
                _hero = RegionalArrival(null);
                _openingStep = DepartureStep.Camera;
                if (oneStep) return;
            }
            if (_openingStep == DepartureStep.Camera)
            {
                FrameFieldCamera(world, onWay: false, delta: 0f);
                UpdateFollowerMotion(world, scene.Run.Hero!, 0f);
                _openingStep = DepartureStep.Landscape;
                if (oneStep) return;
            }
            _time = _openingSeconds;
            _spatial!.SetCameraYaw(yaw);
            UpdateSpatial(world, 0f, visualStateChanged: true);
            _openingStep = DepartureStep.Ready;
            _openingYaw = yaw;
            _openingSize = _spatial.LandscapeTexture.GetSize();
            _openingDraw = Engine.GetFramesDrawn();
        }
        finally
        {
            // Enter uses this identity to subscribe to EventSeen exactly once.
            _time = fieldTime;
            _run = null;
            _sprites = null;
        }
    }

    // Stop rendering when going back to an earlier panel or leaving the
    // story. Keep the prepared terrain available for the first real entry.
    internal void EndOpeningLandscape()
    {
        _spatial?.EndFirstView();
        if (!_openingShown || Active) return;
        _openingShown = false;
        if (_openingSeconds > 0f)
        {
            _openingSeconds = _openingPan = 0f;
            DrawOpeningLandscape(0f);
        }
        _spatial?.SetActive(false);
    }

    internal void CancelDeparture()
    {
        _openingLandscape = null;
        _openingShown = false;
        _spatialDirty = true;
        _spatial?.EndFirstView();
        _spatial?.SetActive(false);
    }

    private bool TakeOpeningLandscape(CampaignRun run, int region)
    {
        if (_openingLandscape == null) return false;
        _spatial?.EndFirstView();
        bool reuse = HasOpeningLandscape(run, region) && _openingStep == DepartureStep.Ready
            && region == _region && !_spatialDirty && _spatial != null;
        _openingShown = false;
        _openingLandscape = null;
        _spatial?.SetActive(reuse);
        return reuse;
    }
}
