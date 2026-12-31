using Godot;
using Hanul.Client.Story;
using Hanul.Client.Ui;
using Hanul.Sim.Campaign;

namespace Hanul.Client.Campaign;

public sealed partial class CampaignRun
{
    private bool _openedMap;
    private SavedLocalStep? _loadedStep;

    internal bool RestoresStreet(int region, ulong layout) =>
        _loadedStep is { Scene: SavedLocalScene.Street or SavedLocalScene.Room } step
        && step.Region == region && step.Layout == layout;

    // The pinned itinerary already records the next stop. A separate local save needs
    // only the feet and the camera, never a queued walk, ride or confirmation.
    internal int IntermediateStop
    {
        get
        {
            if (RoadPlan is not { Stops.Count: > 1 } plan || plan.Hero != HeroId ||
                Hero is not { Army: < 0, TravelTo: < 0 } hero) return -1;
            for (int i = 0; i + 1 < plan.Stops.Count; i++)
                if (plan.Stops[i] == hero.Region) return i;
            return -1;
        }
    }

    // A distant battle can finish on a worker while the clock is paused.
    // Saving the current feet needs no result. A live return must still wait.
    internal bool CanResumeWalk => !FightingElsewhere && CanSaveWalk;

    internal bool CanSaveWalk => HeroMode && !Autoplay && !HeroInCustody && !Sleeping
        && Hero is { IsAlive: true, Follows: < 0, TravelTo: < 0, Army: < 0 }
        && AwaitingBattle == null && AutoResolvingBattle == null
        && (RoadPlan == null || IntermediateStop >= 0 && RoadPlan.Shelter == null)
        && !WaitingForRoadWake && !ReadyAfterRoadWake
        && SeasonalRoadDestination == null && RoadEbbDestination == null
        && !WaitingForTraining && WaitingForPractice == null && PendingArmyManeuver() == null;

    internal bool OnPersonalRoad => HeroMode && !Autoplay && Hero is { IsAlive: true, Army: < 0, TravelTo: >= 0 } hero
        && !HeroInCustody && World.WayOfTraveller(hero) is >= 0 and var way
        // The tidal flats between two towns have a walkable field even though
        // the simulation uses sea travel for the tide and night watch.
        && (!World.IsAfloat(hero) || World.WildOf(World.Ways[way]).Tidal
            && !World.IsSea(hero.Region) && !World.IsSea(hero.TravelTo));

    internal bool OnPersonalVoyage => HeroMode && !Autoplay && Hero is { IsAlive: true, Army: < 0, TravelTo: >= 0 } hero
        && !HeroInCustody && FieldVoyage.OnLink(World, hero);

    // The passenger can still be asleep on deck between legs. There is no
    // destination here, so this must stay separate from the route marker.
    internal bool OnPersonalAnchorage => HeroMode && !Autoplay
        && Hero is { IsAlive: true, Army: < 0, Follows: < 0, TravelTo: < 0, Region: >= 0 } hero
        && hero.Region < World.RegionCount && World.IsSea(hero.Region) && !HeroInCustody;

    // Rebuild the view from the live commander. Never preserve a walk,
    // an old screen coordinate or an unchosen destination in a save.
    internal Army? PersonalGarrison => Hero is { IsAlive: true, Army: >= 0 } hero
        && World.ArmyById(hero.Army) is { IsAlive: true, AtSea: false, State: ArmyState.Idle, Node: >= 0 } army
        && army.General == hero.Id && army.Node == StationaryTownOf(hero) && Commands(army) ? army : null;

    internal bool TakeOpeningMap(out SavedLocalStep? step)
    {
        // A load creates a run. Returning from battle rebuilds the scene on
        // the same run, so consume the first visit even on a fresh campaign.
        step = _loadedStep;
        _loadedStep = null;
        if (_openedMap) return false;
        _openedMap = true;
        return true;
    }
}

public partial class CampaignScene
{
    private const string KeyboardCameraHint = "회전 [ ], 기울기 Shift+[ ], 풍경 시점 F7";
    private const string MouseCameraHint = "휠 드래그, 휠 확대, Home 초기화";
    private static readonly Vector2 ExplorationPosition = new(7f, 31f);
    private const float ExplorationWidth = ViewWidth - 14f;
    private static readonly Vector2 FocusedClockPosition = new(
        CampaignHud.PortraitLeft - UiTheme.Space2 - TimeBar.BarWidth, ExplorationPosition.Y + 1f);
    private const float ExplorationDockRight = 634f;
    private const float ExplorationDockTop = 338f;
    private const int ExplorationDockHeight = 18;
    private const float FocusControlWidth = 82f;
    private const float CameraControlWidth = 56f;
    private const float HelpControlWidth = 43f;
    private bool _wantsExplorationFocus = true;
    private bool _explorationFocused;
    private Button? _explorationFocusButton;
    private Button? _explorationCameraButton;
    private Button? _guideButton;
    private Button? _explorationControlsButton;
    private Panel? _explorationControlsDock;
    private FirstSteps? _heroGuide;
    private FirstSteps? _realmGuide;
    private bool _focusGuideOpen;

    private bool CanFocusExploration => _fieldView is { OnContact: true } || _run is { AwaitingBattle: null }
        && (_townView is { Active: true } || _fieldView is { Active: true, Visible: true });

    private void DrawExplorationBorder()
    {
        // Both exploration views cover the same opaque rectangle. Keep a
        // one-pixel overlap for the snapped edge at fractional panel scales.
        float left = ExplorationPosition.X + 1f;
        float top = ExplorationPosition.Y + 1f;
        float bottom = Mathf.Floor(ExplorationPosition.Y + ExplorationWidth * TownView.Height / TownView.Width) - 1f;
        DrawRect(new Rect2(0, 0, ViewWidth, top), Backdrop);
        DrawRect(new Rect2(0, bottom, ViewWidth, ViewHeight - bottom), Backdrop);
        DrawRect(new Rect2(0, top, left, bottom - top), Backdrop);
        DrawRect(new Rect2(ViewWidth - left, top, left, bottom - top), Backdrop);
    }

    // A last step can leave the street after the parent has already placed
    // this frame. Reveal the atlas now, unless the road took over at the gate.
    private void RevealMapAfterWalk()
    {
        if (_openingWalk || ExploringLocally) return;
        _clip?.Show();
        if (_explorationFocused) PlaceExplorationViews(false);
    }

    private (Vector2 Centre, float Zoom, int From, int To)? _localAtlas;
    private bool _waitingForMapPointer;
    private bool _resumePersonalField;
    private SavedLocalStep? _pendingLocalStep;

    private SavedLocalStep? CaptureLocalStep()
    {
        if (CampaignHandoff.Active || CampaignPanelOpen || _run is not { CanSaveWalk: true }) return null;
        if (_pendingLocalStep is { } waiting) return waiting;
        if (_townView is { Active: true } town)
            return town.CaptureLocalStep() is { } street
                ? street with { FromField = _fieldView is { Active: true, Visible: false } } : null;
        var paused = _fieldView?.MapWaypost(_run);
        if (paused is { Escort: { Ready: false } escort } fromMap)
            return fromMap with { Escort = escort with { OnAtlas = true } };
        if (paused?.Waypost is { Guide: { } lead } post)
            return paused with { Waypost = post with { Guide = lead with { OnAtlas = true } } };
        return _fieldView?.CaptureLocalStep(forSave: true);
    }

    private void ResumeLocalStep(SavedLocalStep step)
    {
        if (_run is not { CanResumeWalk: true, Hero: { } hero } run || !run.Time.PlayerPaused
            || ExploringLocally || CampaignHandoff.Active || CampaignOverlayOpen || _openNextUp || _selectedArmy >= 0
            || _fieldView is not { Active: false, Peek: false } field || _townView is not { Active: false } town
            || !step.Fits(run.World, run.HeroId) || run.StationaryTownOf(hero) != step.Region) return;

        if (step.Escort is { OnAtlas: true } escort)
        {
            field.RememberMapWaypost(run, step with { Escort = escort with { OnAtlas = false } });
            return;
        }
        if (step.Waypost is { Guide: { OnAtlas: true } lead } post)
        {
            field.RememberMapWaypost(run, step with { Waypost = post with { Guide = lead with { OnAtlas = false } } });
            return;
        }
        PrepareWalkCode();
        if (step.Scene == SavedLocalScene.Field) field.ResumeLocalStep(run, _sprites, step);
        else
        {
            // Rebuild the other side of the gate before resolving the street.
            // Its survey, picking faces and escape route belong to the same
            // suspended field as on a walk in from the countryside.
            if (step.FromField)
            {
                field.ResumeOutsideGate(run, _sprites);
                if (field.Active) field.Suspend();
            }
            town.ResumeLocalStep(run, _sprites, step);
            if (!town.Active) field.Resume();
        }
        if (!ExploringLocally) return;
        _clip?.Hide();
        ShowTime(0f);
        PresentExplorationFocus();
        UpdateHud(exploring: true);
    }

    // The atlas can reopen a voyage. Camp and work orders still require
    // CampaignRun.OnPersonalRoad, which excludes open water.
    private bool OnPersonalJourney() => _run is { OnPersonalRoad: true } or { OnPersonalVoyage: true };
    private bool CanReopenPersonalField => OnPersonalJourney() || _run?.OnPersonalAnchorage == true;

    // Rebuild from the live location. EnterFields also announces a departure
    // and dismisses panels, neither of which belongs to a load or a map glance.
    private bool ReopenPersonalField()
    {
        if (!CanReopenPersonalField || ExploringLocally || CampaignHandoff.Active || CampaignOverlayOpen
            || _run!.AwaitingBattle != null || _fieldView is not { Peek: false } field) return false;
        PrepareWalkCode();
        field.Enter(_run, _sprites);
        return field.Active;
    }

    // Loading a sleeping household member should not wake them up on the
    // atlas or require a second journey through the town gate. Use neither
    // a saved camera nor a stored room id. A collapsed traveller outdoors,
    // a company or a waiting event still owns its usual return view.
    private bool ResumeAtBed()
    {
        if (_run is not { Sleeping: true, Autoplay: false, AwaitingBattle: null, HeroInCustody: false,
                Hero: { IsAlive: true, Army: < 0, TravelTo: < 0, Follows: < 0 } hero } run
            || ExploringLocally || CampaignHandoff.Active || CampaignOverlayOpen || _openNextUp
            || _townView is not { Active: false } town || !run.Time.PlayerPaused
            || run.World.DailyOf(hero.Id) is not { RoughSleep: false } day
            || hero.Region < 0 || (day.Home != hero.Region && day.LodgedRegion != hero.Region)
            || run.StationaryTownOf(hero) != hero.Region || run.PendingArmyManeuver() != null) return false;
        PrepareWalkCode();
        town.Enter(run, _sprites, hero.Region);
        run.BeginTownRest(hero.Region, hero.Id, loading: true);
        _clip?.Hide();
        ShowTime(0f);
        PresentExplorationFocus();
        UpdateHud(exploring: true);
        return true;
    }

    private sealed partial class MapLayer
    {
        // A pin slid beneath a stationary cursor by the camera isn't a
        // destination. A real click must still work without a prior hover.
        public override void _Input(InputEvent @event)
        {
            if (RepeatsMapEntry(@event))
            {
                GetViewport().SetInputAsHandled();
                return;
            }
            if (!_scene._waitingForMapPointer || !IsVisibleInTree() || _scene.CampaignOverlayOpen) return;
            if (@event is InputEventMouseButton { Pressed: true }
                || @event is InputEventMouseMotion motion && !motion.Relative.IsZeroApprox())
            {
                _scene._waitingForMapPointer = false;
                _scene._lastRegionPick = null;
            }
        }
    }

    private void OpenLocalAtlas()
    {
        Ready -= OpenLocalAtlas;
        ResolveOpeningWalk();
        // A scene change can run deferred calls after the last 3D transform
        // flush. Stage the restored camera and street or room here, before
        // the first draw. Later gate crossings still supply their own frame.
        _townView?.PresentArrival();
    }

    private void ResolveOpeningWalk()
    {
        bool opening = _run!.TakeOpeningMap(out var step);
        bool resume = _resumePersonalField;
        _resumePersonalField = false;
        if (_screenshotPath != null || _fieldsPeek || _pingOnStart >= 0 || _prologueFrom >= 0
            || Array.Exists(OS.GetCmdlineUserArgs(), a => a.StartsWith("--zoom=", StringComparison.Ordinal)
                || a.StartsWith("--look=", StringComparison.Ordinal) || a.StartsWith("--select=", StringComparison.Ordinal)))
            return;
        // A battle owns its return view. A later trip out of the gate can
        // still show the company if the player left that view untouched.
        _localAtlas = (_camera, _zoom, -1, -1);
        if (opening)
        {
            // An explicit walk, a restored local step and a battle return
            // already have their own entry. Only the bare atlas has time
            // to prepare a first field while the player studies the map.
            _prepareAtlasField = TownSpatialView.ExplorationEnabled && !resume && step == null && !_enterTown && !_enterFields
                && _run is { HeroMode: true, Autoplay: false, RulesCourt: false };
            FramePlayerRoad();
            _waitingForMapPointer = _localAtlas.Value.From >= 0;
            if (!resume && !_enterTown && !_enterFields && _selectedArmy < 0)
            {
                if (ResumeAtBed()) return;
                if (step != null && !_openNextUp)
                {
                    if (_menu is { IsOpen: true }) _pendingLocalStep = step;
                    else ResumeLocalStep(step);
                }
            }
            // Load already paused the clock. Keep the underlying atlas framed
            // for V, without stealing explicit scene requests or a battle return.
            if (resume && !_enterTown && !_enterFields && _selectedArmy < 0
                && _run.PendingArmyManeuver() == null)
            {
                // A settings page opened on load pauses the tree before Ready.
                // Leave this one return pending until the menu releases input.
                if (_menu is { IsOpen: true }) _resumePersonalField = true;
                else if (!_openNextUp && ReopenPersonalField())
                {
                    // A replacement scene can draw before its first process turn.
                    // Present the restored journey without advancing the clock or orders.
                    _clip?.Hide();
                    ShowTime(0f);
                    PresentExplorationFocus(openingRoad: true);
                    UpdateHud(exploring: true);
                }
            }
        }
    }

    private void FramePlayerRoad()
    {
        if (_run is not { Autoplay: false, AwaitingBattle: null, AutoResolvingBattle: null,
                Hero: { IsAlive: true } hero } run || _fieldView is { Peek: true } || _followedArmy >= 0)
            return;

        var leg = ArmyRoad.Current(run);
        Army? army = leg?.Army ?? run.PersonalGarrison;
        if (hero.Army >= 0 && (army == null || army.Delegated || !CanPreviewArmy(army))) return;
        if (run.PendingArmyManeuver() is { } order && order.Army != army?.Id) return;

        int from = leg?.From ?? World.LocationOf(hero);
        int to = leg?.To ?? hero.TravelTo;
        if ((uint)from >= (uint)_regionPixels.Length || !MapKnowsRegion(from)
            || (to < 0 && !run.OnPersonalAnchorage && run.StationaryTownOf(hero) != from)
            || (to >= 0 && ((uint)to >= (uint)_regionPixels.Length || !MapKnowsRegion(to)))) return;

        if (army != null)
        {
            CancelMarchTarget();
            _selectedArmy = army.Id;
        }

        // A field visit only changes the framing when the actual leg changed.
        // A manual pan, zoom, Home or another map action owns the camera.
        if (_localAtlas is { } previous && (previous.Centre != _camera || previous.Zoom != _zoom
            || (previous.From, previous.To) == (from, to))) return;
        if (to >= 0)
        {
            _zoom = CommandMapZoom * 1.4f;
            FrameRoadRegions(from, new[] { to }, signRoom: 42f);
        }
        else
        {
            _zoom = MinZoom;
            FrameLocalAtlas(from);
        }
        _localAtlas = (_camera, _zoom, from, to);
    }

    private TownSpatialView? _gradingView;
    private bool _coveredByStory;
    private bool? _gradedFocus;

    // A doorway, the map or settings can change views after the parent
    // processes. Grade only the live room or landscape, before the HUD.
    private void SelectExplorationGrade()
    {
        // Consume at most one preparation step per rendered atlas, including
        // when several process turns pass without a draw.
        if (_prepareAtlasField) _atlasFrame = _clip?.IsVisibleInTree() == true;
        var view = GameOptions.LowGraphics && _explorationFocused == true
            ? _townView?.ExplorationView ?? _fieldView?.OutdoorView
            : null;
        // Each prologue page owns an opaque background, including its cross-fades.
        // The optional road inset has its own viewport and must still be prepared.
        bool covered = PhoneCovered || _prologue is { Playing: true };
        if (covered && !_openingWalk)
        {
            _fieldView?.OutdoorView?.SkipCoveredFrame();
            _townView?.ExplorationView?.SkipCoveredFrame();
        }
        if (view == _gradingView && _coveredByStory == covered && _gradedFocus == _explorationFocused) return;
        _gradedFocus = _explorationFocused;
        _coveredByStory = covered;
        _gradingView?.SetExplorationGrade(false);
        _gradingView = view;
        view?.SetExplorationGrade(true);
        var panel = _explorationFocused
            ? new Rect2(ExplorationPosition, MapFrame.Size * (ExplorationWidth / TownView.Width))
            : MapFrame;
        PostFx.SetExplorationGrade(this, view != null, covered, panel);
    }

    private void BuildExplorationFocus()
    {
        // Ready runs after the fresh-game camera and the loaded order selection.
        Ready += OpenLocalAtlas;
        RenderingServer.FramePreDraw += SelectExplorationGrade;
        TreeExiting += () => RenderingServer.FramePreDraw -= SelectExplorationGrade;

        _hudView!.ContactCardSide = () => _fieldView is { OnContact: true } field ? field.ContactCardLeft : null;
        _townView!.SortieMap = OpenWarMap;
        _townView.StreetApproach = _fieldView!.LandingFor;
        _townView.GateField = _fieldView;
        _fieldView.ReadGateFloor = _townView.GateFloor;
        _townView.FollowTownRoad = tip =>
        {
            if (tip.From == tip.To && tip.News == null && tip.Sortie is int company)
            {
                var feet = _townView.GateScreenFoot;
                EnterMapFields(-1);
                _fieldView!.LeadFromTown(company, feet);
                return;
            }
            var crossing = _townView.OutgoingGate;
            if (tip.Watch is { } watch)
            {
                // This is a local defence. Never ask the travel guide to put
                // this governor on a journey into the neighbouring region.
                EnterMapFields(-1);
                _fieldView!.IncomingGate = crossing;
                if (!_fieldView.BeginRallyWalk(watch))
                    _run?.Note(Loc.IsEnglish ? "The watch could not set out." : "호위대가 출발하지 못했다.");
                return;
            }
            EnterMapFields(tip.To);
            _fieldView!.IncomingGate = crossing;
            _fieldView.AttachDirections(tip);
        };
        // The opening town can also exit directly to the atlas.
        _townView.Left += () =>
        {
            // Esc and walking off the street resume the suspended field.
            // Guided departures above reopen it and supply their own frame.
            if (!_enteringMapFields && _fieldView is { Active: true } field && _townView.LeavingGate is { } frame)
                field.ResumeAtGate(frame);
            RevealMapAfterWalk();
            if (!ExploringLocally && _localAtlas is { From: >= 0 }) _waitingForMapPointer = true;
        };
        // Return from the road to the column the player just saw.
        _fieldView!.Left += () =>
        {
            RevealMapAfterWalk();
            if (_fieldView.Peek) return;
            if (_localAtlas.HasValue) FramePlayerRoad();
            _waitingForMapPointer = _localAtlas is { From: >= 0 }
                || _run is { } run && _fieldView.MapWaypost(run) != null;
        };
        _explorationControlsDock = Widgets.Panel("map_card", new Vector2(0f, ExplorationDockTop), Vector2.Zero);
        _explorationControlsDock.Visible = false;
        _hudView!.AddChild(_explorationControlsDock);
        _explorationFocusButton = ExplorationDockButton(FocusControlWidth, emphasized: true);
        _explorationFocusButton.Visible = false;
        _explorationFocusButton.Pressed += ToggleExplorationFocus;
        _explorationCameraButton = ExplorationDockButton(CameraControlWidth);
        _explorationCameraButton.Text = Loc.T("카메라");
        _explorationCameraButton.ToggleMode = true;
        EnableCameraControlFocus(_explorationCameraButton);
        _explorationCameraButton.Visible = false;
        _explorationCameraButton.TooltipText = $"{Loc.T(KeyboardCameraHint)}\n{Loc.T(MouseCameraHint)}";
        _explorationCameraButton.Pressed += ToggleExplorationCameraPanel;
        BuildExplorationCameraPanel();
        _explorationControlsButton = ExplorationDockButton(HelpControlWidth);
        _explorationControlsButton.Text = Loc.T("조작");
        _explorationControlsButton.Visible = false;
        _explorationControlsButton.TooltipText = Loc.T("조작 안내 열기 (F1)");
        _explorationControlsButton.Pressed += ToggleExplorationControls;
        _hudView.ExplorationCameraRequested += ToggleExplorationCameraPanel;
        _guideButton = Widgets.Button(string.Empty, new Vector2(370f, 339f), new Vector2(69f, 17f), small: true);
        _guideButton.Visible = false;
        _guideButton.Pressed += ToggleFocusGuide;
        _hudView.AddChild(_guideButton);
        UpdateExplorationFocusLabel();
    }

    private Button ExplorationDockButton(float width, bool emphasized = false)
    {
        var button = Widgets.Button(string.Empty, Vector2.Zero, new Vector2(width, ExplorationDockHeight - 2), small: true, padding: 2);
        button.ClipText = true;
        button.TextureFilter = TextureFilterEnum.Linear;
        StyleBoxFlat fill = UiTheme.Flat(emphasized ? UiTheme.SurfaceRaised : Colors.Transparent, Colors.Transparent,
            UiTheme.RadiusSmall, borderWidth: 0);
        button.AddThemeStyleboxOverride("normal", fill);
        button.AddThemeColorOverride("font_color", emphasized ? UiPalette.GoldHi : UiPalette.Cream);
        _explorationControlsDock!.AddChild(button);
        return button;
    }

    private void UpdateExplorationDock(bool available, bool overlayOpen)
    {
        if (_explorationControlsDock is not { } dock)
        {
            return;
        }

        Button focusButton = _explorationFocusButton!;
        Button cameraButton = _explorationCameraButton!;
        Button helpButton = _explorationControlsButton!;
        bool helpOpen = _hudView is { HelpOpen: true };
        bool controls = available && (!overlayOpen || helpOpen);
        bool camera = controls && (helpOpen ? cameraButton.Visible
            : AdjustableExplorationCamera is not null);
        UpdateExplorationCameraPanel(camera && !overlayOpen ? AdjustableExplorationCamera : null);
        focusButton.Disabled = overlayOpen;
        cameraButton.Disabled = overlayOpen;
        if (focusButton.Visible == controls && cameraButton.Visible == camera && helpButton.Visible == controls)
        {
            return;
        }

        float x = 2f;
        Place(helpButton, controls, HelpControlWidth);
        Place(cameraButton, camera, CameraControlWidth);
        Place(focusButton, controls, FocusControlWidth);
        float width = x + 1f;
        dock.Position = new Vector2(ExplorationDockRight - width, ExplorationDockTop);
        dock.Size = new Vector2(width, ExplorationDockHeight);
        dock.Visible = controls;

        void Place(Button button, bool visible, float width)
        {
            button.Visible = visible;
            if (visible)
            {
                button.Position = new Vector2(x, 1f);
                x += width + 1f;
            }
        }
    }

    private void ToggleExplorationControls()
    {
        _hudView?.ToggleExplorationHelp(_townView is { Active: true }, _fieldView is { Active: true, OnWay: true },
            AdjustableExplorationCamera,
            _fieldView is { CanSellAtGate: true }, _fieldView is { CanSearchField: true },
            _fieldView?.FieldGuidePrice);
    }

    private void ToggleExplorationFocus()
    {
        if (CanFocusExploration && !CampaignOverlayOpen)
        {
            _wantsExplorationFocus = !_wantsExplorationFocus;
            UpdateExplorationFocus();
        }
    }

    private bool CanPlanOnAtlas => !ExploringLocally && _selectedArmy < 0 && !_dragging
        && !CampaignHandoff.Active && !CampaignOverlayOpen
        && _run is { AwaitingBattle: null, Sleeping: false, ReadyAfterRoadWake: false, OnPersonalRoad: true };

    private bool ToggleAtlasReturn(bool echo)
    {
        if (!CanPlanOnAtlas || _run?.RoadFooting is not { } site) return false;
        if (site.ReturnAfterWork == 0)
        {
            int until = World.LifeOf(_run.HeroId)?.BusyUntil ?? 0;
            site = site with { ReturnAfterWork = until };
            if (until <= World.Tick || !site.CanReturnAfterWork(World, _run.HeroId)) return false;
        }
        else site = site with { ReturnAfterWork = 0 };
        if (!echo)
        {
            _run.RoadFooting = site;
            _map?.QueueRedraw();
        }
        return true;
    }

    // Cross the deadline only once. V must still allow a second look at
    // the atlas during the walk back from the worksite.
    private (int Way, int Until)? _finishingOnAtlas;

    private void FollowWorkHome()
    {
        var last = _finishingOnAtlas;
        _finishingOnAtlas = null;
        if (_run?.RoadFooting is not { ReturnAfterWork: > 0 } site || ExploringLocally) return;
        var job = (site.Way, site.ReturnAfterWork);
        if (World.Tick < site.ReturnAfterWork)
            _finishingOnAtlas = job;
        else if (last == job && CanPlanOnAtlas && site.CanReturnAfterWork(World, _run.HeroId))
            ReopenPersonalField();
    }

    private bool _prepareAtlasField, _atlasFrame;
    private ulong _atlasResume;

    private void PrepareAtlasField()
    {
        if (!_prepareAtlasField || _fieldView is not { } field) return;
        if (field.Active || field.Peek || _openingWalk)
        {
            _prepareAtlasField = false;
            return;
        }
        if (!_atlasFrame) return;
        _atlasFrame = false;
        if (_run is not { Time.PlayerPaused: true } run || _selectedArmy >= 0 || SceneFade.Busy
            || _dragging || CampaignOverlayOpen || Input.IsAnythingPressed() || Time.GetTicksMsec() < _atlasResume) return;
        int region = MapWalkOrigin();
        if (region < 0 || !run.CanResumeWalk) return;
        _idleCode.RequestField();
        try
        {
            _prepareAtlasField = !field.PrepareAtlasField(run, _sprites, region);
        }
        catch (Exception failure) when (failure is not OutOfMemoryException)
        {
            _prepareAtlasField = false;
            field.CancelDeparture();
            GD.PushWarning($"Could not prepare the field behind the atlas: {failure}");
        }
    }

    private int _approachingTown = -1;
    private bool _groundRequested, _approachReady, _approachFailed;
    private int _approachTick = -1;
    private (TownPlan Plan, ulong Signature, string? Season)? _gateStamp;

    // Draw the paving while the traveller is on the last stretch of road.
    // Allow a frame for a new destination to settle. Town entry itself owns
    // the plan, the actor roster and the clock, including a direct map entry.
    private void PrepareTownApproach()
    {
        if (_townView is not { } town) return;
        int next = -1;
        if (_fieldView is { Active: true, Visible: true, Peek: false } && !town.Active
            && _run is { HeroMode: true, Autoplay: false, AwaitingBattle: null,
                Hero: { IsAlive: true, Army: < 0 } hero } && !_run.HeroInCustody)
        {
            if (hero.TravelTo < 0)
                next = World.LocationOf(hero);
            else if (hero.ArriveTick - World.Tick <= CampaignWorld.TicksPerHour && !World.IsHalted(hero))
                next = hero.TravelTo;
        }

        // A new owner may have rebuilt the settlement while we were still
        // outside. Check only on simulation steps and destination changes.
        if (next >= 0 && World.IsSea(next)) next = -1;
        try
        {
            bool changed = next != _approachingTown;
            if (changed || next >= 0 && _approachTick != World.Tick)
            {
                _approachTick = World.Tick;
                (TownPlan Plan, ulong Signature, string? Season)? stamp =
                    next < 0 ? null : TownView.GateStamp(World, next);
                bool rebuild = !changed && _gateStamp is { } old && stamp is { } current
                    && (old.Plan != current.Plan || old.Signature != current.Signature);
                changed |= _gateStamp != stamp;
                _gateStamp = stamp;
                if (rebuild) _fieldView?.RefreshGate();
            }
            if (changed)
            {
                if (_groundRequested) town.CancelGroundPreparation();
                _approachingTown = next;
                _groundRequested = _approachReady = _approachFailed = false;
                return;
            }
            if (next < 0 || _approachFailed) return;
            if (!_groundRequested)
            {
                _groundRequested = town.PrepareGround(_run!, next);
                return;
            }
            if (!_approachReady) _approachReady = town.WarmApproach(_run!, next, _sprites);
            _fieldView?.ShareGateFloor(town, World);
        }
        catch (Exception failure) when (failure is not OutOfMemoryException)
        {
            // An optional offscreen pass must not block movement or retry
            // on every frame. A new destination or plan can prepare again.
            _approachingTown = next;
            _groundRequested = _approachReady = false;
            _approachFailed = true;
            town.CancelGroundPreparation();
            GD.PushWarning($"Could not prepare the approach to town: {failure}");
        }
    }

    private void UpdateExplorationFocus()
    {
        if (_pendingLocalStep is { } step && _menu is not { IsOpen: true })
        {
            _pendingLocalStep = null;
            ResumeLocalStep(step);
        }
        if (_resumePersonalField && _menu is not { IsOpen: true })
        {
            _resumePersonalField = false;
            if (!_openNextUp && _selectedArmy < 0 && _run?.PendingArmyManeuver() == null) ReopenPersonalField();
        }
        FollowWorkHome();
        PrepareAtlasField();
        PrepareTownApproach();
        PresentExplorationFocus();
    }

    private void PresentExplorationFocus(bool openingRoad = false)
    {
        bool available = CanFocusExploration;
        bool overlayOpen = CampaignOverlayOpen;
        bool focused = available && _wantsExplorationFocus;
        _hudView?.SetExplorationFocus(focused, available);
        _loreToast?.Dock(focused ? new Rect2(ExplorationPosition.X, 17, 230, 14) :
            available ? CampaignHud.TravelNoticeDock : LoreToast.MapDock);
        if (!focused)
        {
            _focusGuideOpen = false;
        }
        UpdateFocusGuide(focused, overlayOpen);
        if (_explorationFocused != focused) PlaceExplorationViews(focused);
        // The wake panel needs the final scale, and the camera control needs the live viewport.
        if (openingRoad) _fieldView!.PresentLoadedRoad();
        UpdateExplorationDock(available, overlayOpen);
    }

    private void PlaceExplorationViews(bool focused)
    {
        _explorationFocused = focused;
        QueueRedraw();
        Vector2 viewPosition = focused ? ExplorationPosition : MapFrame.Position;
        if (_townView is { } town)
        {
            float scale = focused ? ExplorationWidth / TownView.Width : 1f;
            town.Scale = Vector2.One * scale;
            town.Position = viewPosition;
            town.PlaceHeader(HeaderRight(TownView.Width, scale));
        }
        if (_fieldView is { } field)
        {
            float scale = focused ? ExplorationWidth / FieldView.Width : 1f;
            field.Scale = Vector2.One * scale;
            field.Position = viewPosition;
            field.PlaceHeader(HeaderRight(FieldView.Width, scale));
        }
        if (_timeBar is { } clock)
        {
            clock.Position = focused ? FocusedClockPosition : new Vector2(ViewWidth - TimeBar.BarWidth - 4, 47);
        }
        UpdateExplorationFocusLabel();

        float HeaderRight(int width, float scale) => focused && _timeBar is not null
            ? (FocusedClockPosition.X - ExplorationPosition.X - 7f) / scale : width - 1f;
    }

    private void ToggleFocusGuide()
    {
        if (_explorationFocused)
        {
            _focusGuideOpen = !_focusGuideOpen;
            UpdateFocusGuide(focused: true, CampaignOverlayOpen);
        }
    }

    private void UpdateFocusGuide(bool focused, bool overlayOpen)
    {
        overlayOpen |= _witnessLetter is { Visible: true };
        if (_realmGuide is { } realmGuide && GodotObject.IsInstanceValid(realmGuide) && !realmGuide.Complete)
        {
            realmGuide.Visible = !overlayOpen && _run?.AwaitingBattle is null;
        }

        if (_guideButton is not { } button)
        {
            return;
        }
        if (_heroGuide is not { } guide || !GodotObject.IsInstanceValid(guide) || guide.Complete)
        {
            button.Visible = false;
            return;
        }

        bool interactionOpen = overlayOpen || _run?.AwaitingBattle is not null
            || _townView is { Active: true, InnOpen: true }
            || _fieldView is { Active: true, InteractionOpen: true };
        button.Visible = focused && !interactionOpen;
        if (focused && button.Text != guide.CurrentStep)
        {
            button.Text = guide.CurrentStep;
        }
        if (focused && button.TooltipText != guide.CurrentInstruction)
        {
            button.TooltipText = guide.CurrentInstruction;
        }
        // Reserve the map for travel. The chronicle leaves space beside it
        // for the guide, including its close control and English second line.
        guide.Position = ExploringLocally ? new Vector2(34, 50) : FirstSteps.MapDock;
        guide.Visible = !interactionOpen && (!focused || _focusGuideOpen);
    }

    private void ResetExplorationCamera()
    {
        if (_townView is { CanAdjustCamera: true } town)
        {
            town.ResetViewCamera();
        }
        else if (_fieldView is { CanAdjustCamera: true } field)
        {
            field.ResetViewCamera();
        }
    }

    private void UpdateExplorationFocusLabel()
    {
        if (_explorationFocusButton is { } button)
        {
            string label = Loc.T(_explorationFocused ? "기본 화면" : "넓게 보기");
            button.Text = label;
            button.TooltipText = Loc.T("여행 화면을 넓게 보거나 기본 배치로 돌아간다") + "  [F8]";
        }
    }
}
