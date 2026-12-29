using Godot;
using Hanul.Shared.Faces;

namespace Hanul.Client.Campaign;

public partial class FieldView
{
    // Expand symmetrically past the field's HUD without moving its centre.
    internal static readonly Vector2I OpeningPixels = new(Width + 12, Height + 50);

    private sealed record DepartureView(CampaignRun Run, UnitSprites? Sprites, int Hero, int Region, int Tick,
        bool Compact, bool Atlas);
    private enum DepartureStep { Art, Layout, Camera, Landscape, Actors, Ready }

    private DepartureView? _openingLandscape;
    private DepartureStep _openingStep;
    private float _openingSeconds, _openingAge, _openingFrom, _openingPose;
    private int _openingShot = -1;
    private Vector2 _openingSize;
    private Vector2? _openingFoot;
    private bool OpeningShown => _openingShot >= 0;
    private static bool HoldOpening => GameOptions.LowGraphics || TownSpatialView.SteadyCamera;

    private bool MatchesDeparture(CampaignRun run, int region) =>
        _openingLandscape is { } scene && scene.Run == run && scene.Hero == run.HeroId
        && scene.Compact == GameOptions.LowGraphics
        && scene.Region == region && scene.Tick == run.World.Tick;

    // A direct town visit from the map must not acquire a field gate from
    // an unseen preview. Only the story borrows the field before Enter.
    private bool HasOpeningLandscape(CampaignRun run, int region) =>
        _openingLandscape is { Atlas: false } && MatchesDeparture(run, region);

    // Only the prologue sees the viewport. The field itself stays hidden and
    // inactive, with no input, event subscription or field clock until Enter.
    private DepartureView? Departure(CampaignRun run, UnitSprites? sprites, bool atlas = false)
    {
        if (!UseSpatial || Active || Visible || Peek || _run != null
            || run is not { HeroMode: true, Autoplay: false, RulesCourt: false, AwaitingBattle: null,
                HeroInCustody: false, Hero: { Army: < 0, Follows: < 0 } hero }
            || (!atlas && run.World.Tick != 0) || !run.Time.PlayerPaused) return null;
        var world = run.World;
        int region = run.StationaryTownOf(hero);
        if (region < 0 || world.LocationOf(hero) != region || world.IsSea(region)) return null;

        if (_openingLandscape == null || _openingLandscape.Atlas != atlas || !MatchesDeparture(run, region))
        {
            _spatial?.EndFirstView();
            ReleaseOpeningCamera();
            _openingLandscape = new(run, sprites, hero.Id, region, world.Tick, GameOptions.LowGraphics, atlas);
            _openingStep = DepartureStep.Art;
        }
        return _openingLandscape;
    }

    // Use the existing chapter's reading time. Never wait for a specific
    // page or defer a button press when the player advances or skips early.
    internal bool PrepareDeparture(CampaignRun run, UnitSprites? sprites)
    {
        if (OpeningShown || Departure(run, sprites) == null) return true;
        // The first view is wider than the gate choice. Include the roofline
        // and the far road in the hidden render, at the player's motion setting.
        return AdvanceDeparture(OpeningPose(3));
    }

    internal bool PrepareAtlasField(CampaignRun run, UnitSprites? sprites, int region)
    {
        if (_openingLandscape is { Atlas: false }) return true;
        // A second pause elsewhere must not start another speculative build.
        if (_openingLandscape != null && !MatchesDeparture(run, region))
        {
            CancelDeparture();
            return true;
        }
        if (Departure(run, sprites, atlas: true) == null) return true;
        return AdvanceDeparture(0f);
    }

    private bool AdvanceDeparture(float pose)
    {
        if (_openingStep == DepartureStep.Ready) return _spatial!.DrawFirstViewSlice();
        DrawOpeningLandscape(pose, oneStep: true);
        if (_openingStep == DepartureStep.Ready)
        {
            _spatial!.SetActive(false);
            _spatial.BeginFirstView(atlas: _openingLandscape is { Atlas: true });
        }
        return false;
    }

    // Negative positions reveal the region. Positive positions bring the
    // traveller and lamp closer. Zero is the live, clickable field camera.
    private static float OpeningPose(int shot) => shot switch
    {
        3 => -2f, // Strife. Look down past the gate at the roofs of this settlement.
        0 => TownSpatialView.SteadyCamera ? -.18f : HoldOpening ? -1.22f : -1.75f,
        1 => TownSpatialView.SteadyCamera ? .10f : 1f,
        _ => 0f
    };

    internal Texture2D? OpeningLandscape(CampaignRun run, UnitSprites? sprites, int shot)
    {
        // Strife can still use its plate if the reader races ahead. Let the
        // existing preparation finish in the background, including the last
        // small shader pass. Never advance a partial survey from this page.
        if (shot == 3 && (_openingStep != DepartureStep.Ready || _spatialDirty
            || _spatial is not { FirstViewReady: true } || !HasOpeningLandscape(run, _region)
            || _openingLandscape?.Sprites != sprites)) return null;
        if (Departure(run, sprites) == null) return null;
        _spatial?.EndFirstView();
        bool first = !OpeningShown;
        _openingShot = shot;
        _openingAge = 0f;
        // The choice must already be pickable on the first frame, even
        // if a rapid advance interrupted the dolly towards the gate.
        if (first || HoldOpening || shot == 2)
        {
            _openingSeconds = 0f;
            DrawOpeningLandscape(OpeningPose(shot));
        }
        _openingFrom = _openingPose;
        return _spatial!.LandscapeTexture;
    }

    internal void AnimateOpeningLandscape(int shot, float delta)
    {
        if (!OpeningShown || shot != _openingShot || Active || _openingLandscape is not { } scene
            || _spatial is not { } view) return;
        if (HoldOpening)
        {
            float still = OpeningPose(shot);
            if (_openingPose != still || _openingSeconds > 0f || _openingSize != view.LandscapeTexture.GetSize())
            {
                _openingSeconds = 0f;
                DrawOpeningLandscape(still);
            }
            return;
        }

        // Descend from the ramparts, pass the gate and coast back to the
        // starting lens. Reversals start at the last visible camera pose.
        float step = Mathf.Clamp(delta, 0f, 1f / 6f);
        int idle = TravellerIdleTiming.Frame(_openingSeconds, scene.Hero, false);
        _openingSeconds += step;
        _openingAge += step;
        float pose = shot switch
        {
            3 when _openingFrom == -2f => Mathf.Lerp(-2f, -1.52f, Mathf.SmoothStep(0f, 5f, _openingAge)),
            3 => Mathf.Lerp(_openingFrom, -2f, Mathf.SmoothStep(0f, 3.4f, _openingAge)),
            0 when _openingFrom <= -1f => Mathf.Lerp(_openingFrom, -.68f, Mathf.SmoothStep(0f, 5f, _openingAge)),
            0 => Mathf.Lerp(_openingFrom, -1f, Mathf.SmoothStep(0f, 2.6f, _openingAge)),
            1 when _openingAge < 2.4f => Mathf.Lerp(_openingFrom, 1f, Mathf.SmoothStep(0f, 2.4f, _openingAge)),
            1 => 1f - Mathf.SmoothStep(2.9f, 6f, _openingAge),
            _ => 0f
        };
        if (pose == _openingPose && _openingSize == view.LandscapeTexture.GetSize()
            && idle == TravellerIdleTiming.Frame(_openingSeconds, scene.Hero, false)) return;
        DrawOpeningLandscape(pose);
    }

    private void DrawOpeningLandscape(float pose, bool oneStep = false)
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
                if (!scene.Atlas) StageOpeningRoad();
                _openingStep = DepartureStep.Landscape;
                if (oneStep) return;
            }
            // Keep the first survey and terrain upload on a separate map
            // frame. The field remains hidden until the camera and actors
            // have been staged. V can already keep the finished geometry.
            if (scene.Atlas && _openingStep == DepartureStep.Landscape)
            {
                _rankLines = null;
                if (!AdvanceSpatialWarmup(world, _spatial!)) return;
                _spatialDirty = false;
                StampLandscape(world, _spatial!);
                _openingStep = DepartureStep.Actors;
                return;
            }
            _time = _openingSeconds;
            if (!scene.Atlas)
            {
                _spatial!.SetOpeningFrustum(OpeningShown);
                _spatial.SetOpeningCamera(pose);
            }
            UpdateSpatial(world, 0f, visualStateChanged: true);
            if (OpeningShown && HoldOpening) _spatial!.HoldOpeningFrame();
            _openingStep = DepartureStep.Ready;
            _openingPose = pose;
            _openingSize = _spatial!.LandscapeTexture.GetSize();
        }
        finally
        {
            // Enter uses this identity to subscribe to EventSeen exactly once.
            _time = fieldTime;
            _run = null;
            _sprites = null;
        }
    }

    private void ReleaseOpeningCamera(bool holdPicture = false)
    {
        // A skip can go directly from the wide shot to the field. Neither
        // an interrupted shot nor a stale run may own the player's zoom.
        // Skipping before the first landscape also leaves a prepared wide lens.
        if (_openingPose != 0f) _spatial?.SetOpeningCamera(0f);
        if (!holdPicture) _spatial?.SetOpeningFrustum(false);
        _openingShot = -1;
        _openingSeconds = _openingPose = 0f;
    }

    // Stop rendering when going back to an earlier panel or leaving the
    // story. Keep the prepared terrain available for the first real entry.
    internal void EndOpeningLandscape()
    {
        _spatial?.EndFirstView();
        if (!OpeningShown || Active) return;
        // The door can be crossed before the next process tick. Deactivating
        // this view would discard the displayed feet and bearing just before
        // GateProjection hands both to the street.
        if (_openingShot == 2) _spatial?.PauseOpeningFrame();
        else _spatial?.SetActive(false);
        // The reader may have turned back. Resizing the viewport would erase
        // the outgoing image under the fade. TakeOpeningLandscape and cancel
        // restore its play size before handing over the camera.
        ReleaseOpeningCamera(holdPicture: true);
    }

    internal void CancelDeparture()
    {
        _openingLandscape = null;
        ReleaseOpeningCamera();
        _spatialDirty = true;
        _spatial?.EndFirstView();
        _spatial?.SetActive(false);
    }

    private bool TakeOpeningLandscape(CampaignRun run, int region)
    {
        _openingFoot = null;
        if (_openingLandscape == null) return false;
        _spatial?.EndFirstView();
        // LayOut already surveyed the gate by the time Camera is next.
        // A skip or a map click can take that layout before the first draw.
        bool layout = MatchesDeparture(run, region) && region == _region && !Peek
            && _openingLandscape.Sprites == _sprites
            && _openingStep is DepartureStep.Camera or DepartureStep.Landscape or DepartureStep.Actors or DepartureStep.Ready;
        bool ready = layout && _openingStep == DepartureStep.Ready && !_spatialDirty && _spatial != null;
        if (_openingLandscape.Atlas)
        {
            // Resolve the waiting host after the live escort and companions
            // have claimed their places, even if the map clock never moved.
            _gateHostTick = -1;
            _waitingFeet = null;
            _streetHostSlots = null;
        }
        if (ready && SpatialActive && _openingPose == 0f) _openingFoot = _hero;
        ReleaseOpeningCamera();
        _openingLandscape = null;
        _spatial?.SetActive(ready);
        return layout;
    }

    // Let the first strides earn the look ahead. On a slow first frame,
    // the whole bend would otherwise move into view before the traveller.
    private void EaseOpeningLook(ref Vector2 offset, float lens)
    {
        if (_openingFoot is not { } origin || !Active) return;
        float weight = 1f - Mathf.SmoothStep(0f, 54f, _hero.DistanceTo(origin));
        if (weight <= 0f || OnWay || (!_onTownRoad && !_followingSwallow && _townLook == Vector2.Zero))
            _openingFoot = null;
        else
            offset += _townLook * (lens * weight);
    }
}

internal sealed partial class TownSpatialView
{
    private bool _openingFrustum;

    internal void SetOpeningFrustum(bool expanded)
    {
        if (_openingFrustum == expanded) return;
        _openingFrustum = expanded;
        ApplyViewportQuality();
        SetCameraFov(_viewFov);
    }

    internal bool FirstViewReady => _firstView == null;

    internal void SetOpeningCamera(float pose)
    {
        // A suspended field supplies zero simulation delta. Take the pose
        // directly, including the coast offset that depends on optical zoom.
        _followReady = false;
        // The high overlook is an orbit of the same field, including on a
        // still page. Keep its pitch relative to the local shore or pass.
        float rise = Mathf.Max(0f, -pose - 1f);
        float high = Mathf.SmoothStep(0f, 1f, rise);
        SetCameraYaw(SteadyCamera ? 0f : -7f * pose + 9f * high);
        _orbitTilt = 16f * high;
        // Keep the .20 slope at the homeland lens and soften the last
        // .04 of zoom so the field reaches its .76 limit only at the top.
        SetFieldZoom(rise > 0f ? .8f - .2f * rise / (1f + 4f * rise)
            : 1f + pose * (pose < 0f ? .20f : .36f));
    }

    // Keep the real camera and sprite hit tests alive on a held page.
    internal void HoldOpeningFrame() => _viewport.RenderTargetUpdateMode = SubViewport.UpdateMode.Once;
    internal void PauseOpeningFrame() => _viewport.RenderTargetUpdateMode = SubViewport.UpdateMode.Disabled;
}
