using System.Text.Json;
using Godot;
using Hanul.Client.Ui;
using Hanul.Shared.Presentation;
using Hanul.Sim.Campaign;
using Hanul.Sim.Campaign.People;
using Hanul.Sim.Content;

namespace Hanul.Client.Campaign;

/// <summary>
/// The open country of the region the hero stands in, walked in pixels: the region's ground and growth, its town at
/// the heart, roads running out to every neighbour with a milestone at the edge, rivers with bridges, the sea with a
/// boat at the shore, and the places of the wide world the hero has found (ruins, shrines, caves, lairs, hidden
/// villages, wonders, star shards). Walking up to a place opens its card (visit, delve room by room, carry the haul
/// out); walking off along a road sets out for the neighbour and the next region's country is laid out on arrival.
/// The map's clock keeps running underneath, so the day turns and the road takes its hours.
/// </summary>
public partial class FieldView : Control
{
    public const int Width = 492;
    public const int Height = 234;
    private const float FieldHeaderHeight = 20f;
    private const float WayHeaderHeight = 35f;
    private const float HeroSpeed = 52f;
    private const float PersonScale = UnitSprites.PersonDisplayScale;
    private const float PersonAtlasSize = 40f;
    private const float PersonSize = PersonAtlasSize * PersonScale;
    private static readonly Vector2 PersonSpriteOffset = new(0f, 3f - PersonAtlasSize / 2f);

    private static Rect2 PersonDestination(Vector2 feet) =>
        new((feet + PersonSpriteOffset * PersonScale - Vector2.One * (PersonSize / 2f)).Round(), Vector2.One * PersonSize);
    private const int MaxVisualFollowers = CampaignWorld.MaxCompanions;
    private const double IdleFieldPaintInterval = 1.0 / 30.0;
    private const float Reach = 22f;
    private const float RiverBaseHalf = 10.5f;
    private const string OldTowerSpritePath = "res://assets/explore/old-tower-ledge.png";
    private static readonly Color Shadow = new(0f, 0f, 0f, 0.28f);
    private static readonly Color WaterColor = new("#3f7fae");
    private static readonly Color WaterHi = new("#8cc4e6");
    private static readonly Color Sand = new("#d8c494");

    private readonly List<Exit> _exits = new();
    private readonly List<(Exit Exit, float Priority)> _exitTagCandidates = new();
    private readonly List<(Exit Exit, Rect2 Bounds)> _drawnExitTags = new();
    private Rect2 _captionClockBounds;
    internal TimeBar? CaptionClock { private get; set; }
    private readonly List<FieldSite> _sites = new();
    private readonly List<GroundArt.Decoration> _decor = new();
    private readonly List<(float Y, Action Draw)> _drawOrder = new();
    private static readonly Vector2[] EllipseOutline = EllipseDirections(32);
    private readonly Vector2[] _ellipsePoints = new Vector2[EllipseOutline.Length];
    private readonly List<(Vector2 Centre, Vector2 Radii)> _seas = new();
    private readonly List<Vector2> _bridges = new();
    private readonly List<Rect2> _solid = new();
    private readonly List<(Vector2 Position, string Piece)> _townPieces = new();
    private readonly List<Vector2> _trail = new();
    private float _localRouteTravelled;
    private readonly (Vector2 Feet, int Index, FieldFollowerMotion.Gait Gait)[] _followerMotion =
        new (Vector2, int, FieldFollowerMotion.Gait)[MaxCompanyPlaces + 1];
    private readonly (int Person, (bool Left, bool Rear)? Facing)[] _flatFollowerFacings = new
        (int, (bool, bool)?)[MaxVisualFollowers + 1];
    private readonly List<Character> _visualFollowers = new(MaxVisualFollowers);
    private CampaignWorld? _visualFollowerWorld;
    private (int Tick, int HeroId, bool Marching) _visualFollowerKey;
    private readonly List<Vector2[]> _roads = new();
    private Vector2[]? _gateApproach;
    private int _gateThroughRoad = -1;
    private Vector2[]? _gateThroughPath;
    private readonly List<bool> _roadIsHighway = new();
    private CampaignRun? _run;
    private UnitSprites? _sprites;
    private GroundArt? _ground;
    private TownArt? _town;
    private SiteSheet? _art;
    private Texture2D? _oldTowerSprite;
    private ImageTexture? _tile;
    private ImageTexture? _waterTile;
    private int _region = -1;
    private bool _sea;
    private bool _river;
    private float _riverPhase;
    private bool _hasTown;
    private Vector2 _townAt;
    private Vector2 _gate;
    private Vector2 _hero;
    private Vector2 _camera;
    private float _seaMist;
    private Vector2? _walkTo;
    private Action? _fieldArrival;
    private bool _faceLeft;
    private bool _faceRear;
    private Vector2 _fieldHeading = Vector2.Down;
    private float _boatWakeStrength;
    private float _walked;
    private bool _moving;
    private float _time;
    private double _idleFieldPaintTime;
    private int _paintedWorldTick = -1;
    private FieldSite? _nearSite;
    private (CampaignRoadPlan Plan, int Stop)? _directLeg;
    private RoadDepartureQuote? DirectTownRide(Exit exit)
    {
        if (_run is not { Time.PlayerPaused: true, Autoplay: false, Sleeping: false, AwaitingBattle: null,
                Hero: { Army: < 0, TravelTo: < 0 } hero } run || OnWay
            || run.RoadPlan != null && !AtPlannedPost(exit)
            || run.Time.Holds != Hanul.Shared.Time.ClockHold.None || IsSailingExit(run.World, exit)
            || !run.World.HasTown(exit.Region) || ExitTerrain(run.World, exit) is { Tidal: true }
            || run.World.QuoteRoadDeparture(hero, exit.Region, cliffPath: true) != null) return null;
        return run.World.QuoteRoadDeparture(hero, exit.Region, initialClaim: run.AwaitingInitialClaim);
    }

    // Both shortcuts and the ordinary road can leave from a paused milestone.
    // A battle, interruption or confirmation during submission takes priority.
    private void StartDirectRide(Exit exit, Action submit)
    {
        CampaignRun run = _run!;
        bool direct = DirectTownRide(exit) != null;
        int stops = run.Time.Stops;
        submit();
        if (direct && run.Hero?.TravelTo == exit.Region && run.Time.Stops == stops
            && run.Time.Holds == Hanul.Shared.Time.ClockHold.None && run.AwaitingBattle == null)
        {
            if (run.RoadPlan != null) _directLeg = (run.RoadPlan, exit.Region);
            run.Time.SetLevel(3);
        }
    }

    private Exit? _nearExit;
    private bool _nearGate;
    private FieldSite? _cardSite;
    private Panel? _card;
    private Label? _cardTitle;
    private Label? _cardSub;
    private Label? _cardBody;
    private ScrollContainer? _inscriptionScroll;
    private Label? _inscriptionBody;
    private (CampaignWorld World, int Site, bool Visited, bool English)? _inscriptionReading;
    private Label? _cardState;
    private Label? _cardWhy;
    private Button? _cardPress;
    private Button? _cardSurvey;
    private Button? _cardDetour;
    private Label? _cardDetourTradeoff;
    private Button? _cardLeave;
    private Label? _header;
    private Label? _headerState;
    private Label? _headerFacts;
    private Button? _townRouteButton;
    private Control? _fieldHeader;
    private Panel? _headerPlate;
    private string _fieldTitleHint = string.Empty;
    private string _fieldStateHint = string.Empty;
    private bool _fieldHeaderOnWay;
    private float _headerRight = Width - 7f;
    private Label? _prompt;
    private Panel? _fieldActionCaption;
    private PanelContainer? _fieldActionKey;
    private Button? _fieldActionButton;
    private (string? Text, int? CatchPrice) _fieldActionText;
    private Button? _sellCatchButton;
    private Key? _fieldActionCommand;
    private Vector2 _fieldActionSize;
    private (Vector2 Position, Vector2 Scale)? _fieldActionPlacement;
    private Panel? _fieldNotice;
    private Label? _toast;
    private string? _fieldReceipt;
    private Label? _road;
    private double _toastLeft;
    private Explorer? _journalExplorer;
    private long _journalRevision;

    /// <summary>Raised when the hero walks in at the town gate; the scene opens the walkable town.</summary>
    public event Action? TownEntered;

    /// <summary>Raised when the hero leaves the fields for the map.</summary>
    public event Action? Left;

    /// <summary>Raised when the hero asks for the journal (U).</summary>
    public event Action? JournalWanted;

    internal Func<int, bool>? OpenFieldRoadPlan { get; set; }

    public bool Active { get; private set; }

    /// <summary>Screenshot tooling: draw every place of the region as if found (the hero's knowledge is untouched).</summary>
    public bool Peek { get; set; }

    public bool CardOpen => _card is { Visible: true };

    internal bool InteractionOpen => CardOpen || RoadCardOpen || MemorialOpen || HuntOpen || TrailMealOpen || ShoreDepartureOpen || RoadCampOpen;
    internal Func<bool>? WorldInputBlocked { get; init; }
    private bool AcceptsWorldInput => WorldInputBlocked?.Invoke() != true;

    internal bool CanAdjustCamera => AcceptsWorldInput && Active && Visible && SpatialActive && !InteractionOpen;
    internal bool RestingAtGate => CanAdjustCamera && _hasTown && !_moving && _walkTo == null && !OnWay && !Peek;
    internal TownSpatialView? AdjustableCamera => CanAdjustCamera ? _spatial : null;

    internal void ResetViewCamera()
    {
        if (CanAdjustCamera)
        {
            _spatial!.ResetCamera(fromInput: true);
        }
    }

    public int Region => _region;

    private List<Character> VisualFollowers(CampaignWorld world, Character hero)
    {
        var key = (world.Tick, hero.Id, MarchArmy != null);
        if (ReferenceEquals(_visualFollowerWorld, world) && _visualFollowerKey == key)
        {
            return _visualFollowers;
        }

        // Travel party membership changes on a simulation tick. Both render paths use the same order.
        _visualFollowerWorld = world;
        _visualFollowerKey = key;
        _visualFollowers.Clear();
        world.CompanionsOf(hero.Id, _visualFollowers);
        for (int i = _visualFollowers.Count - 1; i >= 0; i--)
        {
            Character person = _visualFollowers[i];
            if (person.HeldBy >= 0 || world.IsJailed(person)) _visualFollowers.RemoveAt(i);
        }
        if (_visualFollowers.Count > MaxVisualFollowers)
            _visualFollowers.RemoveRange(MaxVisualFollowers, _visualFollowers.Count - MaxVisualFollowers);
        ArrangeFieldCompany(world, hero);
        return _visualFollowers;
    }

    public override void _Ready()
    {
        Size = new Vector2(Width, Height);
        ClipContents = true;
        MouseFilter = MouseFilterEnum.Stop;
        TextureRepeat = TextureRepeatEnum.Enabled;
        ZIndex = 2;
        _fieldHeader = new Control { Name = "FieldHeader", MouseFilter = MouseFilterEnum.Ignore };
        AddChild(_fieldHeader);
        _headerPlate = Widgets.Panel("journey_masthead", new Vector2(3f, 1f), new Vector2(16f, FieldHeaderHeight - 1f));
        _fieldHeader.AddChild(_headerPlate);
        _headerPlate.Draw += DrawWayProgress;
        _header = MakeFieldHeaderLabel(TextStyle.Heading, UiPalette.GoldHi);
        _header.AddThemeFontSizeOverride("font_size", UiTheme.JourneyDisplaySize);
        _headerState = MakeFieldHeaderLabel(TextStyle.Small, UiPalette.Cream);
        _headerState.AddThemeFontOverride("font", PixelFont.Bold);
        _headerState.AddThemeFontSizeOverride("font_size", UiTheme.JourneyDetailSize);
        _headerFacts = MakeFieldHeaderLabel(TextStyle.Small, UiTheme.JourneySecondary);
        _headerFacts.GuiInput += ChartClick;
        _headerFacts.AddThemeFontSizeOverride("font_size", UiTheme.JourneyDetailSize);
        string townRoute = Loc.T("마을 광장");
        float townRouteWidth = Mathf.Ceil(PixelFont.Bold.GetStringSize(townRoute, fontSize: PixelFont.SmallSize).X) + 16f;
        _townRouteButton = Widgets.Button(townRoute, Vector2.Zero, new Vector2(townRouteWidth, FieldHeaderHeight - 2f),
            small: true, padding: 2);
        _townRouteButton.Name = "WalkToTownGate";
        _townRouteButton.Pressed += () =>
        {
            if (AcceptsWorldInput && Active && Visible && !OnWay && _hasTown && !InteractionOpen
                && _run?.Hero is { TravelTo: < 0 })
            {
                WalkToTownGate(square: true);
            }
        };
        _townRouteButton.Hide();
        _fieldHeader.AddChild(_townRouteButton);
        _wayOriginLabel = MakeFieldHeaderLabel(TextStyle.Heading, UiTheme.JourneySecondary);
        _wayDestinationLabel = MakeFieldHeaderLabel(TextStyle.Heading, UiPalette.GoldHi);
        _wayOriginLabel.AddThemeFontSizeOverride("font_size", UiTheme.JourneyPlaceSize);
        _wayDestinationLabel.AddThemeFontSizeOverride("font_size", UiTheme.JourneyDisplaySize);
        _wayDestinationLabel.HorizontalAlignment = HorizontalAlignment.Right;
        _wayOriginLabel.Hide();
        _wayDestinationLabel.Hide();
        _wayProgressHint = new Control
        {
            Name = "JourneyProgress",
            MouseFilter = MouseFilterEnum.Pass,
            Visible = false,
        };
        _wayProgressHint.GuiInput += input =>
        {
            if (input is not InputEventMouseButton { Pressed: true, DoubleClick: false, ButtonIndex: MouseButton.Left }
                || !CanGlanceAtMap || !AcceptsWorldInput || InteractionOpen) return;
            _wayProgressHint.AcceptEvent();
            LeaveField(mapGlance: true);
        };
        _fieldHeader.AddChild(_wayProgressHint);
        _fieldActionCaption = Widgets.Panel("journey_header", Vector2.Zero, Vector2.Zero);
        _fieldActionCaption.Name = "FieldAction";
        _fieldActionCaption.Hide();
        AddChild(_fieldActionCaption);
        _fieldActionButton = new Button
        {
            Name = "ActivateFieldAction",
            FocusMode = FocusModeEnum.None,
            // A press must not start a walk behind the button, which would
            // cancel the offer before the release sends the action key.
            MouseFilter = MouseFilterEnum.Stop,
            MouseDefaultCursorShape = CursorShape.PointingHand,
            Visible = false,
        };
        _fieldActionButton.AddThemeStyleboxOverride("normal", new StyleBoxEmpty());
        _fieldActionButton.AddThemeStyleboxOverride("hover", UiKit.Box("button_hover"));
        _fieldActionButton.AddThemeStyleboxOverride("pressed", UiKit.Box("button_pressed"));
        _fieldActionButton.AddThemeStyleboxOverride("hover_pressed", UiKit.Box("button_pressed"));
        _fieldActionButton.ButtonDown += () =>
        {
            _pressedTerms = _terms;
            _pressedInCustody = _showingCustody;
            _pressedRescue = _shownRescue;
            _pressedHalt = EscortHaltAction;
        };
        _fieldActionButton.Pressed += ActivateFieldAction;
        _fieldActionCaption.AddChild(_fieldActionButton);
        _fieldActionKey = Widgets.KeyCap("E");
        _fieldActionKey.Hide();
        _fieldActionCaption.AddChild(_fieldActionKey);
        _prompt = Widgets.Text(string.Empty, TextStyle.Small, new Vector2(6f, 3f), color: UiPalette.Cream, align: HorizontalAlignment.Center);
        _prompt.AddThemeFontOverride("font", PixelFont.Bold);
        _prompt.AddThemeColorOverride("font_shadow_color", Colors.Transparent);
        _prompt.ClipText = true;
        _prompt.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        _prompt.VerticalAlignment = VerticalAlignment.Center;
        _fieldActionCaption.AddChild(_prompt);
        _sellCatchButton = HotkeyButtons.Make(Loc.T("잡은 것 판매"), keyCaption: "M");
        _sellCatchButton.Name = "SellCatchAtGate";
        _sellCatchButton.FocusMode = FocusModeEnum.None;
        _sellCatchButton.Hide();
        _sellCatchButton.Pressed += SellAtGate;
        _fieldActionCaption.AddChild(_sellCatchButton);
        _fieldNotice = Widgets.Panel("journey_header", Vector2.Zero, Vector2.Zero);
        _fieldNotice.Name = "FieldNotice";
        _fieldNotice.Hide();
        _fieldHeader.AddChild(_fieldNotice);
        _toast = Widgets.Text(string.Empty, TextStyle.Small, new Vector2(UiTheme.Space4, UiTheme.Space2), color: UiPalette.Cream);
        _toast.TextureFilter = TextureFilterEnum.Linear;
        _toast.AddThemeFontSizeOverride("font_size", UiTheme.JourneyDetailSize);
        _toast.AddThemeColorOverride("font_shadow_color", Colors.Transparent);
        _fieldNotice.AddChild(_toast);
        _road = Widgets.Text(string.Empty, TextStyle.Body, new Vector2(0, Height / 2f - 30), new Vector2(Width, 20), UiPalette.GoldHi, HorizontalAlignment.Center);
        _road.Visible = false;
        AddChild(_road);
        _spatialSupported = TownSpatialView.ExplorationEnabled;
        BuildCard();
        Visible = false;
    }

    private void LoadFieldArt()
    {
        _ground ??= GroundArt.Campaign;
        _town ??= TownArt.Load();
        _art ??= SiteSheet.Load();
    }

    /// <summary>Opens the region at the specified road entrance, or at the town gate by default.</summary>
    public void Enter(CampaignRun run, UnitSprites? sprites, ContentId? entrance = null, int destination = -1)
        => OpenField(run, sprites, entrance, resuming: false, destination: destination);

    private void OpenField(CampaignRun run, UnitSprites? sprites, ContentId? entrance, bool resuming,
        SavedLocalStep? local = null, int destination = -1)
    {
        ArgumentNullException.ThrowIfNull(run);
        bool returning = resuming && local != null && _mapWaypost != null;
        ForgetMapWaypost();
        _pendingDeparture = null;
        ForgetWaitingCart();
        IncomingGate = null;
        bool sameRun = ReferenceEquals(_run, run);
        if (!sameRun)
        {
            if (_run is not null)
            {
                _run.EventSeen -= OnFieldEvent;
            }
            _gateTried = null;
            _gateSurvey = null;
            run.EventSeen += OnFieldEvent;
        }
        ReturnLane = null;
        ClearDirections();
        _run = run;
        _sprites = sprites;
        ResetSortie();
        _chaseOffer = null;
        _sortieCompany = null;
        _shoreDepartureCard?.Close();
        LoadFieldArt();
        if (run.Hero is not { } hero)
        {
            return;
        }

        CampaignWorld world = run.World;
        int at = world.LocationOf(hero);
        int way = world.WayOfTraveller(hero);
        bool held = InCustody;
        bool opening = TakeOpeningLandscape(run, !resuming && !held && entrance == null && way < 0 ? at : -1);
        bool retained = TakeLandscape(run, at, returning && !opening && !held && way < 0 && entrance == null);
        _voyage = null;
        bool wasMarch = _march != null;
        _march = null;
        ContactEnemy = null;
        if (!held && ArmyRoad.Current(run) is { } leg)
        {
            if (!FollowGateMarch(leg, entering: true)) BeginMarch(leg);
        }
        else if (!held && way >= 0)
        {
            bool sameJourney = sameRun && !wasMarch && _way == way && _wayFrom == hero.Region && _wayTo == hero.TravelTo
                && _wayCliffDetour == world.IsFollowingCliffDetour(hero);
            if (!sameJourney)
            {
                _region = hero.Region;
                LayOutWay(way, hero.Region, hero.TravelTo);
                _wayTotal = Math.Max(_wayTotal, world.RideTicks(hero.Region, hero.TravelTo));
            }
            // Keep a local walk through a map visit, including before the halt command
            // is consumed. A later stop further along the same road has its own position.
            float progress = WayProgress();
            if (!sameJourney || !HaltedOnWay(world, hero) || _journeyTrackProgress != progress)
            {
                _hero = RestoreRoadFooting(progress);
            }
        }
        else if (!held && FieldVoyage.OnLink(world, hero))
        {
            BeginVoyage(world, hero);
        }
        else if (at >= 0)
        {
            if (!opening) LayOut(at, retained);
            Exit? approach = !held && entrance is { } from && world.TryGetRegionIndex(from, out int origin)
                ? _exits.Find(exit => exit.Region == origin)
                : null;
            if (local != null)
            {
                RestoreLocalFoot(local, retained);
            }
            else
            {
                _hero = RegionalArrival(approach);
                if (!resuming && !held && approach == null) _sortieCompany = GateCompany;
            }
        }
        else
        {
            return;
        }
        ResetFieldTrail();
        _fieldHeading = Vector2.Down;
        _boatWakeStrength = 0f;
        _faceLeft = false;
        _faceRear = false;
        if (_voyage is { } voyage) PlaceVoyage(world, hero, voyage);
        else if (OnWay) FaceFord();
        else if (OnGateMarch)
        {
            GatePoint(GateDistance, out var heading);
            FaceTravel(GateInbound ? -heading : heading);
        }
        CancelFieldWalk();
        _journalExplorer = run.Explorer;
        _journalRevision = _journalExplorer?.JournalRevision ?? 0;
        _fieldReceipt = null;
        EndArchive();
        EndSeal();
        EndGrain();
        EndVein();
        ResetMoonTrail();
        Active = true;
        Visible = true;
        _card!.Visible = false;
        if (resuming)
        {
            // Hiding a viewport releases a held gate bearing. Keep the exact
            // manual orbit if it still agrees with the captured bearing.
            if (retained && local != null && _spatial!.LocalTurn != local.OutdoorTurn)
                _spatial.RestoreLocalTurn(local.OutdoorTurn);
            if (local is { Waypost: { } post }) RestoreWaypost(local, post);
            // The first caption must already know whether E follows the
            // searcher or commits to a ride at the same milestone.
            PresentLocalStep(world, hero, retained ? 0 : local?.OutdoorTurn ?? 0, local);
        }
        else if (JourneyHeader && (run.TrackedNewsRoad ?? run.TrackedMarketRoad) is { } tip && tip.From == _wayFrom && tip.To == _wayTo)
        {
            _directions = tip;
            _wayHeaderStamp = null;
        }
        else if (!held && entrance == null && !JourneyHeader && !_sea && !Peek)
        {
            if (destination >= 0) FollowMapRoad(destination);
            else if ((run.NewsArrival ?? run.TrackedMarketRoad) is { } arrival && arrival.To == _region)
            {
                _directions = arrival;
                FollowDirections(true, null);
            }
        }
        _checkNextPost = !JourneyHeader && !held && entrance == null;
        if (!resuming) GameAudio.Play("open_001", -10f, 150);
        _paintedWorldTick = -1;
        QueueRedraw();
    }

    /// <summary>Screenshot tooling: walks the hero up to the first place of the region and opens its card.</summary>
    public void OpenFirstCard()
    {
        if (_sites.Count > 0)
        {
            _hero = _sites[0].Feet + new Vector2(0, 8);
            OpenCard(_sites[0]);
        }
    }

    private void CloseFieldActivities(bool mapGlance = false)
    {
        _pendingDeparture = null;
        EndArchive();
        EndSeal();
        EndGrain();
        EndVein();
        HideTrailMeal();
        _reportedRoadRetreatButton?.Hide();
        HideRoadCamp();
        // A glance at the route must not cancel a wait or dismiss the wake-up action.
        if (mapGlance) _roadWakePanel?.Hide();
        else HideRoadWake();
        _roadReturnButton?.Hide();
        _turnButton?.Hide();
    }

    private bool CanGlanceAtMap => !Peek && !_postcardFrame && MarchArmy == null
        && (OnWay && _run?.OnPersonalRoad == true || _voyage.HasValue && _run?.OnPersonalVoyage == true
            || _sea && _run?.OnPersonalAnchorage == true);

    public void Leave() => LeaveField(mapGlance: false);

    private void LeaveField(bool mapGlance)
    {
        ReturnLane = null;
        CloseFieldActivities(mapGlance);
        StopWaterfallAudio();
        _reachBell?.Stop();
        if (!mapGlance)
        {
            _run?.StopTideWait();
            _run?.StopBanditDusk();
        }
        Active = false;
        Visible = false;
        _spatial?.SetActive(false);
        ForgetWaitingCart();
        CancelFieldWalk();
        _card!.Visible = false;
        _memorialCard?.Close();
        ResetFieldHunt();
        _shoreDepartureCard?.Close();
        Left?.Invoke();
    }

    /// <summary>Hides the fields without leaving them, for the town walk; <see cref="Resume"/> brings them back.</summary>
    public void Suspend()
    {
        CloseFieldActivities();
        StopWaterfallAudio();
        _reachBell?.Stop();
        _run?.StopTideWait();
        _run?.StopBanditDusk();
        Visible = false;
        _spatial?.SetActive(false);
        ForgetWaitingCart();
        CancelFieldWalk();
        _card!.Visible = false;
        _memorialCard?.Close();
        _huntCard?.Close();
        _shoreDepartureCard?.Close();
    }

    public void Resume()
    {
        if (Active)
        {
            // A paused, low-graphics return can have the same tick and hero position.
            // Refresh projected markers with the reactivated camera just as on Enter.
            _paintedWorldTick = -1;
            _gateHostTick = -1;
            _eavesTick = -1;
            _eavesStop = null;
            ResetFieldTrail();
            Visible = true;
        }
    }

    /// <summary>Keys while the fields are shown; returns true when the key was the fields'.</summary>
    public bool HandleKey(InputEventKey key)
    {
        ArgumentNullException.ThrowIfNull(key);
        if (!Active || !Visible || _run is null)
        {
            return false;
        }

        if (InCustody) return HandleCustodyKey(key);

        if (_memorialCard?.HandleKey(key) == true || _huntCard?.HandleKey(key) == true ||
            _trailMealCard?.HandleKey(key) == true || _shoreDepartureCard?.HandleKey(key) == true || _roadCampCard?.HandleKey(key) == true)
        {
            return true;
        }

        // A repeated road shortcut can land on the first frame of the
        // march. Alt+1 must never fall through as the clock's plain 1.
        if (key.AltPressed && key.Keycode is >= Key.Key1 and <= Key.Key9
            && (_sortieCompany != null || MarchArmy != null))
        {
            if (MarchArmy == null) RoadKey(key);
            return true;
        }
        if (key is { Pressed: true, CtrlPressed: true, AltPressed: false, ShiftPressed: false, MetaPressed: false,
                Keycode: >= Key.Key1 and <= Key.Key6 })
        {
            // A vacated slot must not fall through to the clock's plain number.
            MeetFieldPerson(1 + (int)key.Keycode - (int)Key.Key1, key.Echo);
            return true;
        }
        if (MarchArmy != null) return HandleMarchKey(key);
        if (StandardKey(key) || ReleaseKey(key) || GateChaseKey(key)) return true;
        if (_nearGate && KeyMap.Hotkeys.Match(key, KeyMap.HotkeyScope.HeroMap) == "hero.town_guide" && CanVisitRanks)
        {
            if (!key.Echo) VisitRanks();
            return true;
        }
        if (key is { Keycode: Key.B, CtrlPressed: true, ShiftPressed: false, AltPressed: false, MetaPressed: false }
            && TakeTraderCliff(key.Echo)) return true;
        if (SearchLeadKey(key) || RallyKey(key) || TravellerKey(key) || FoxKey(key) || RoadKey(key)) return true;
        if (ArchiveKey(key)) return true;
        if (CanAdjustCamera && (_spatial!.HandleOrbitKey(key) || _spatial.HandleFieldZoomKey(key)))
        {
            return true;
        }

        if (SealKey(key) || GrainKey(key) || VeinKey(key) || MoonKey(key)) return true;
        if (key is { Keycode: Key.E, AltPressed: true, ShiftPressed: false, CtrlPressed: false, MetaPressed: false }
            && !InteractionOpen && !WayCardOpen && OnTownGround)
        {
            // A missing or hidden lantern must not become an ordinary E.
            if (!key.Echo) VisitHostEaves(null);
            return true;
        }
        if (CanGlanceAtMap &&
            KeyMap.Hotkeys.Match(key, KeyMap.HotkeyScope.Map, KeyMap.HotkeyScope.HeroMap) == "hero.fields")
        {
            if (!key.Echo && !InteractionOpen) LeaveField(mapGlance: true);
            return true;
        }
        if (!InteractionOpen && _guide != null && !key.CtrlPressed &&
            KeyMap.Hotkeys.Match(key, KeyMap.HotkeyScope.Map, KeyMap.HotkeyScope.HeroMap) == "hero.fields")
        {
            if (!key.Echo) ToggleSwallowWalk();
            return true;
        }
        if (key is { Keycode: Key.E, ShiftPressed: true, CtrlPressed: false, AltPressed: false }
            && (CanFollowGateGuide || CanCallCarp))
        {
            if (!key.Echo)
            {
                if (CanFollowGateGuide) FollowGateGuide();
                else FollowCarp();
            }
            return true;
        }
        if (key is { Keycode: Key.E, ShiftPressed: true, CtrlPressed: false, AltPressed: false, MetaPressed: false }
            && ReachDestination() is { } echo)
        {
            if (!key.Echo) FollowReach(echo);
            return true;
        }
        if (key is { Keycode: Key.Enter or Key.KpEnter, ShiftPressed: true, CtrlPressed: false, AltPressed: false, MetaPressed: false }
            && ChartDestination() is { } chart)
        {
            if (!key.Echo) FollowReach(chart, echo: false);
            return true;
        }
        if (!InteractionOpen && !WayCardOpen && KeyMap.Hotkeys.IsCampaignShiftCommand(key))
        {
            return false;
        }
        if (_way >= 0)
        {
            return HandleWayKey(key);
        }
        if (SailingPastField && key.Keycode is (Key.E or Key.Enter or Key.KpEnter or Key.F or Key.G or Key.M))
        {
            return true;
        }

        if (CardOpen)
        {
            switch (key.Keycode)
            {
                case Key.Pageup or Key.Pagedown when _inscriptionScroll is { Visible: true } inscription:
                    inscription.ScrollVertical += (key.Keycode == Key.Pageup ? -1 : 1) * (int)inscription.Size.Y;
                    return true;
                case Key.Key1 or Key.E or Key.Enter or Key.KpEnter:
                    if (!key.Echo) PressOn();
                    return true;
                case Key.Key2:
                    if (!key.Echo) WalkOut();
                    return true;
                case Key.Key3 when _cardDetour is { Visible: true }:
                    if (!key.Echo) PressOn(detour: true);
                    return true;
                case Key.Escape:
                    if (InPassage && _passage!.CancelWalk()) return true;
                    CloseCard();
                    return true;
                default:
                    return key.Keycode is Key.W or Key.A or Key.S or Key.D;
            }
        }

        switch (key.Keycode)
        {
            case Key.Escape:
                if (key.Echo) return true;
                if (_walkingFromGate)
                {
                    CancelFieldWalk();
                    return true;
                }
                RememberMapWaypost(_run, CaptureLocalStep());
                if (_mapWaypost != null) RememberLandscape(_run);
                Leave();
                return true;
            // Shift+E already had its chance to follow a searcher or call
            // another guide. At a sign it must never buy a ride as plain E.
            case Key.E when key.ShiftPressed && _nearSite == null && _nearExit != null:
                return true;
            case Key.E or Key.Enter or Key.KpEnter:
                if (!key.Echo && (_onTownRoad || WalkingCompanyHome)) CancelFieldWalk();
                else if (!key.Echo) Interact();
                return true;
            case Key.F:
                Search();
                return true;
            case Key.G:
                HireGuide();
                return true;
            case Key.U:
                JournalWanted?.Invoke();
                return true;
            case Key.R when CanSeekRack:
                if (!key.Echo) ApproachRack();
                return true;
            case Key.M:
                SellAtGate();
                return true;
            default:
                if (AcceptsWorldInput && _archive == null)
                    _moveTap.Remember(key, GetViewport().GuiGetFocusOwner() is not HSlider);
                return key.Keycode is Key.W or Key.A or Key.S or Key.D or Key.Up or Key.Down or Key.Left or Key.Right;
        }
    }

    /// <summary>Sells the satchel's catch to the market of the town whose country the hero stands in.</summary>
    internal bool CanSellAtGate => LocalFieldHero is { } hero && _hasTown
        && _gate.DistanceSquaredTo(_hero) < Reach * Reach && _run!.World.SellCatchObstacle(hero) is null;

    private void SellAtGate()
    {
        if (!CanSellAtGate || _run is not { } run)
        {
            return;
        }

        run.SellCatch();
        StepPausedField(run);
    }

    private void OnFieldEvent(CampaignEvent entry)
    {
        if (Active && Visible && _way < 0 && _run?.HeroId == entry.CharacterA && entry.Region == _region)
        {
            switch (entry.Kind)
            {
                case CampaignEventKind.CatchSold:
                    Toast(entry.Amount == 0 ? Loc.T("잡은 것을 모두 마을에 기부했다.")
                        : Loc.F("장터에 잡은 것을 넘겼다, 은 {0}", entry.Amount));
                    if (entry.Amount > 0) GameAudio.PlayOneOf("handleCoins", 2, -4f, 300);
                    else GameAudio.Play("open_001", -9f, 150);
                    break;
                case CampaignEventKind.Searched when entry.Amount == 0:
                    _fieldReceipt = Loc.T("고을을 수색했지만 새 장소를 찾지 못했다.");
                    break;
                case CampaignEventKind.GuideHired:
                    _fieldReceipt = Loc.F("길잡이를 고용했다. 은 {0}, {1}일 동행", entry.Amount, CampaignWorld.GuideDays);
                    GameAudio.Play("handleCoins1", -8f, 100);
                    break;
            }
        }

        ObserveRelease(entry);
        OnWayEvent(entry);
    }

    private CampaignMovementInput.Tap _moveTap;

    public override void _Input(InputEvent @event)
    {
        _moveTap.Observe(@event);
        if (_spatial is not { OrbitDragging: true } camera)
        {
            return;
        }
        if (!CanAdjustCamera)
        {
            camera.EndCameraDrag();
        }
        else if (camera.HandleCameraPointer(@event, inView: false, fieldZoom: false))
        {
            GetViewport().SetInputAsHandled();
        }
    }

    public override void _GuiInput(InputEvent @event)
    {
        if (!AcceptsWorldInput || !Active || _run is null || CardOpen || MemorialOpen || HuntOpen || TrailMealOpen || ShoreDepartureOpen || RoadCampOpen)
        {
            return;
        }

        // Pointer events queued with the map or street transition still refer to
        // that scene. Until the first field frame they would use stale hitboxes
        // or a flat offset in place of the terrain under the new camera.
        if (_paintedWorldTick < 0)
        {
            AcceptEvent();
            return;
        }

        bool held = InCustody;
        if (!held && ArchivePointer(@event))
        {
            AcceptEvent();
            return;
        }
        if (CanAdjustCamera && _spatial!.HandleCameraPointer(@event, inView: true, fieldZoom: true))
        {
            AcceptEvent();
            return;
        }

        if (held)
        {
            if (@event is InputEventMouseButton { Pressed: true, ButtonIndex: MouseButton.Left, DoubleClick: false } tap
                && tap.Position.Y >= FieldHeaderHeight && !_postcardFrame)
                TryMeetCompanion(tap.Position);
            if (@event is InputEventMouseButton) AcceptEvent();
            return;
        }

        if (MarchArmy != null)
        {
            if (@event is InputEventMouseButton { ButtonIndex: MouseButton.Left, Pressed: true, DoubleClick: false } order)
            {
                if (PointsAtRearWatch(order.Position)) TurnColumn();
                else if (!FollowDepartingFlag(order.Position))
                    MeetFieldPerson(PointedFieldPerson(order.Position), repeat: false);
            }
            if (@event is InputEventMouseButton) AcceptEvent();
            return;
        }
        if (@event is InputEventMouseButton { Pressed: true, ButtonIndex: MouseButton.Left } click)
        {
            AcceptEvent();
            if (click.Position.Y < (_way >= 0 ? WayHeaderHeight : FieldHeaderHeight)) return;
            if (SailingPastField)
            {
                // Never turn a missed tap into a walk out over the water.
                if (OnWay && !click.DoubleClick && !PickStones(click.Position)) ClickRoadRider(click.Position);
                return;
            }

            if (CampPress(click)) return;
            if (WorkReturnActive && !click.DoubleClick && HitsWorkTrail(click.Position))
            {
                CancelWorkReturn();
                return;
            }
            if (SealClick(click.Position) || GrainClick(click.Position) || VeinClick(click.Position) || MoonClick(click.Position)) return;
            if (AtStandard && (_hireHint.HasPoint(click.Position) || _outlawHint.HasPoint(click.Position)))
            {
                if (!click.DoubleClick) InspectStandard(_outlawHint.HasPoint(click.Position));
                return;
            }
            if (FollowDepartingFlag(click.Position) || FollowReturnTrail(click.Position)) return;
            if (_cliffHint.HasPoint(click.Position) && TakeTraderCliff(click.DoubleClick)) return;
            if (ClickSearchLead(click.Position) || ClickTraveller(click.Position) || ClickFox(click.Position) || TakeRoad(PointedSign(click.Position), click.Position) || ClickRally(click.Position)) return;
            if (ExitAtTag(click.Position) is { } taggedExit)
            {
                // On an active way, endpoint names mark the route. The journey continues underneath them.
                if (!OnWay)
                {
                    ApproachExit(taggedExit);
                }
                return;
            }

            int person = PointedFieldPerson(click.Position, includeLosses: true);
            if (person < StrandedPick)
            {
                if (!click.DoubleClick) ApproachBond(-person - 2);
                return;
            }
            if (MeetFieldPerson(person, click.DoubleClick)) return;
            if (PointsAtCompany(click.Position) || PointsAtWatch(click.Position))
            {
                CancelFieldWalk();
                VisitRanks();
                return;
            }
            if (ClickCache(click.Position) || ClickWaySwallow(click.Position) || ClickGateGuide(click.Position) || ClickCarpTrail(click.Position)
                || VisitHostEaves(click.Position) || ClickTownLight(click.Position) || ClickWaitingHost(click.Position)) return;
            Vector2 at = FieldWorld(click.Position);
            if (PointedReach(click.Position) && ReachDestination() is { } echo)
            {
                FollowReach(echo);
                return;
            }
            if (OnWay && ClickSearchWalker(click.Position)) return;
            if (WorkReturnActive) CancelWorkReturn();
            InterruptFieldWalk();
            if (_way >= 0)
            {
                WayClick(at, click.Position);
                return;
            }
            if (ClickFishRack(click.Position) || ClickMemorial(at) || ClickHunt(at, click.Position))
            {
                return;
            }
            if (PointedSite(at, click.Position) is { } site)
            {
                WalkToFieldPoint(site.Feet + new Vector2(0, 6),
                    IsRumoured(site) ? null : () => OpenCard(site), approach: true);
                return;
            }

            // At sea the projected tag or the mast above is the only target.
            if (!_sea)
            {
                if (PointedLanding(click.Position) is { } landing)
                {
                    ApproachExit(landing);
                    return;
                }
                foreach (Exit exit in _exits)
                {
                    if (exit.Point.DistanceTo(at) >= 18f) continue;
                    ApproachExit(exit);
                    return;
                }
            }

            if (FollowTownRoof(click.Position)) return;
            if (_hasTown && _gate.DistanceTo(at) < 30)
            {
                WalkToTownGate(square: true);
                return;
            }

            WalkToFieldPoint(RiverFootingForClick(at));
        }
    }

    public override void _Process(double delta)
    {
        _localRouteTravelled = 0f;
        if (!Active || !Visible || _run is null || _run.Hero is not { } hero)
        {
            _pendingDeparture = null;
            return;
        }

        _run.CheckPausedEncounter();
        var before = (_region, _way, _camera, _hero, _faceLeft, _faceRear, _walkTo, _moving);
        _time += (float)delta;
        CampaignWorld world = _run.World;
        if (_waitingCart != null && (_rallyStamp is not { } owner || owner.World != world
            || owner.Hero != hero.Id || owner.Town != _region))
            ForgetWaitingCart();
        bool held = InCustody;
        if (held)
        {
            _pendingDeparture = null;
            int region = world.LocationOf(hero);
            if (region < 0)
            {
                Leave();
                return;
            }
            if (!_showingCustody || _paintedWorldTick < 0 || region != _region) BeginCustody(region);
        }
        _showingCustody = held;
        RoadGuide? departing = _guide;
        bool wasOnJourney = JourneyHeader || _voyage.HasValue;
        bool onWay = !held && ProcessWay((float)delta, hero);
        UpdateVoyage(world, hero, onWay, held);
        bool spreading = AdvanceSortie((float)delta, onWay);
        if (Active && !wasOnJourney && OnGateMarch) StartOrderReturn(before._hero, departing);
        else spreading |= AdvanceOrderReturn((float)delta);
        if (!Active) return;
        if (!onWay || MarchArmy == null) HideMarchOrders();
        float mist = onWay && _waySea ? _run.SeaFogOn(_way, hero) : 0f;
        _seaMist = UiFx.Still || GameOptions.LowGraphics || !onWay || !_waySea
            ? mist : Mathf.MoveToward(_seaMist, mist, (float)delta * 0.95f);
        int at = _voyage.HasValue ? -1 : world.LocationOf(hero);
        if (!onWay && at >= 0 && at != _region)
        {
            _shoreDepartureCard?.Close();
            int from = _region;
            LayOut(at);
            Exit? back = _exits.Find(e => e.Region == from);
            _hero = RegionalArrival(back);
            ResetMoonTrail();
            ResetFieldTrail();
            _walkTo = null;
            _card!.Visible = false;
            // A region change repositions the hero; only measured ground movement emits foot contacts.
        }

        if (!held) FollowDirections(wasOnJourney, departing);

        // A ride from a sign promises to stop, even if it also pins the next road.
        // Do not interrupt an unrelated multi-leg itinerary or a deliberate wait.
        if (wasOnJourney && !onWay && _hasTown && !_sea && !Peek && AcceptsWorldInput
            && hero.TravelTo < 0 && !_run.Autoplay && !_run.Sleeping
            && (_run.RoadPlan == null || _directLeg is { } leg && ReferenceEquals(_run.RoadPlan, leg.Plan) && leg.Stop == at)
            && _run.Time.Running && _run.Time.Level >= 3) _run.Time.Pause();
        if (!onWay && hero.TravelTo < 0) _directLeg = null;

        bool guideChanged = !held && !OnGateMarch && TendGateGuide(world, hero, (float)delta);
        guideChanged |= !held && !OnGateMarch && CheckCarpTrail(world, hero, wasOnJourney && !onWay);
        if (_checkNextPost || wasOnJourney && !onWay)
        {
            _checkNextPost = false;
            guideChanged |= !held && !OnGateMarch && PerchAtNextPost();
        }
        bool travelling = !held && hero.TravelTo >= 0;
        if (onWay)
        {
            if (WayCardOpen)
            {
                RefreshWayCard();
            }
        }
        else if (travelling && !_voyage.HasValue)
        {
            Exit? way = _exits.Find(e => e.Region == hero.TravelTo);
            CancelFieldWalk();
            _walkTo = way?.Point;
            _road!.Visible = !SailingPastField;
            if (_road.Visible)
            {
                _road.Text = Loc.F("{0}(으)로 가는 길, {1}시간 남음", _run.RegionName(hero.TravelTo), world.TravelHoursLeft(hero));
            }
        }
        else
        {
            _road!.Visible = false;
        }

        UpdateMemorial(world, hero);
        UpdateFieldHunt(world, hero);
        if (travelling)
        {
            _shoreDepartureCard?.Close();
        }
        if (held)
        {
            ShowCustody(_run, hero);
        }
        else if (!onWay)
        {
            _moving = false;
            if (AcceptsWorldInput && !InteractionOpen && !_voyage.HasValue)
            {
                MoveHero((float)delta, travelling);
                if (!Active || !Visible) return; // A gate callback can suspend this view immediately.
            }

            TendArchive();
            if (_archive == null)
            {
                TendVein();
                if (_sealScene == null) TendGrain();
                TendSeal();
                if (_vein == null && _grain == null && _sealScene == null) TendMoonTrail();
            }
            if (!_voyage.HasValue)
            {
                UpdateNear();
                UpdateHeader(world, hero);
            }
            if (_cardSite is not null && CardOpen)
            {
                RefreshCard();
                CrossPassage((float)delta);
            }
        }

        CheckDig(world);
        string? journalNotice = null;
        if (!ReferenceEquals(_journalExplorer, _run.Explorer))
        {
            _journalExplorer = _run.Explorer;
            _journalRevision = _journalExplorer?.JournalRevision ?? 0;
        }
        if (_journalExplorer is { } explorer && explorer.JournalRevision != _journalRevision)
        {
            int first = explorer.FirstUnreadJournalIndex(_journalRevision);
            for (int i = Math.Max(first, explorer.Journal.Count - 2); i < explorer.Journal.Count; i++)
            {
                JournalEntry entry = explorer.Journal[i];
                if (entry.Kind is JournalKind.Found or JournalKind.Rumour or JournalKind.Feat or JournalKind.Cleared
                    or JournalKind.MemorialHonored)
                {
                    journalNotice = ExploreText.Journal(world, entry, _run.RegionName);
                }
            }

            _journalRevision = explorer.JournalRevision;
        }

        if (_teaBirds.Count > 0) journalNotice = null;
        if (_pendingDeparture.HasValue) ConfirmFieldDeparture(world, hero);
        if (_fieldReceipt is { } receipt)
        {
            Toast(journalNotice is null ? receipt : $"{receipt}\n{journalNotice}");
            _fieldReceipt = null;
        }
        else if (journalNotice is not null)
        {
            Toast(journalNotice);
        }

        if (_toastLeft > 0 && (_toastLeft -= delta) <= 0)
        {
            _fieldNotice!.Hide();
        }

        FrameFieldCamera(world, onWay, (float)delta);
        bool sailing = _voyage.HasValue ? _run.Time.Running
            : _sea && before._region == _region && _hero.DistanceSquaredTo(before._hero) > 0.000001f;
        _boatWakeStrength = _sea ? Mathf.MoveToward(_boatWakeStrength, sailing ? 1f : 0f, (float)delta * (sailing ? 5f : 1.9f)) : 0f;
        bool changed = before != (_region, _way, _camera, _hero, _faceLeft, _faceRear, _walkTo, _moving);
        changed |= guideChanged || spreading || _stranded is { Moving: true };
        SwimCarp();
        changed |= UpdateFollowerMotion(world, hero, (float)delta);
        changed |= UpdateWaySwallow();
        changed |= UpdateMarketBearer();
        changed |= AdvanceSearchTrail(world, hero, (float)delta);
        if (onWay && _march == null) RememberFooting(world, hero);
        changed |= TendFishRack(world, hero, (float)delta);
        CheckCrossroads();
        changed |= FocusMooring();
        changed |= UpdateRally(world);
        changed |= FollowSearchParty(world, hero);
        changed |= TendTraveller(world, hero, (float)delta);
        changed |= UpdateMoonFox(world, hero);
        bool awakened = RefreshReach(_run);
        changed |= awakened;
        UpdateSpatial(world, (float)delta, changed || _moving || world.Tick != _paintedWorldTick);
        if (awakened && _reachAwake && !Peek && !onWay && _hero.DistanceTo(_gate) < 120f) SoundReach();
        UpdateReachSound();
        if (MarchArmy != null) OrientMarchTrack();
        UpdateWaterfallAudio(_run, (float)delta, onWay);
        PositionFieldAction();
        QueueFieldFrame(delta, world.Tick, changed);
    }

    // Enter has restored the saved feet. Stage them once without checking encounters,
    // issuing a halt, walking to a job or recording a new position in the save.
    internal void PresentLoadedRoad()
    {
        if (_run is not { Hero: { } hero } run) return;
        CampaignWorld world = run.World;
        if (_voyage.HasValue || _sea && run.OnPersonalAnchorage)
        {
            UpdateHeader(world, hero);
            FrameFieldCamera(world, onWay: false, delta: 0f);
            UpdateSpatial(world, 0f, visualStateChanged: true);
            return;
        }
        if (!OnWay) return;
        int? restUntil = world.RoadRestUntil(hero);
        bool busy = world.IsBusy(hero);
        if (SearchingAtWreck(world, hero)) FaceTravel((_roadWreckFoot ?? _workedNode!.Feet) - _hero);
        SyncRoadCampFire(restUntil);
        RefreshRoadRiders(world, hero);
        UpdateWayHeader(world, hero, HaltedOnWay(world, hero), busy, restUntil);
        UpdateRoadWakePanel(hero, restUntil);
        UpdateRoadReturnButton(hero);
        UpdateTrailMealButton(hero);
        UpdateRoadCampButton(hero);
        UpdateReportedRoadRetreatButton(hero);
        LayoutRoadActionRow();

        FrameFieldCamera(world, onWay: true, delta: 0f);
        UpdateFollowerMotion(world, hero, 0f);
        // LayOutWay has already checked the loss and remaining stock. Use
        // the saved searcher's real stance, never step a spent site's return.
        if (_searchPartyOut && _searchSite is { Used: false })
            AdvanceSearchTrail(world, hero, 0f);
        UpdateSpatial(world, 0f, visualStateChanged: true);
    }

    private void FrameFieldCamera(CampaignWorld world, bool onWay, float delta)
    {
        Vector2 view = new(Width, Height);
        // With a road card open on the right, the hero and whoever they talk to stand in the left of the view.
        Vector2 bias = RoadCardOpen ? new Vector2(Width * 0.3f, 0) : Vector2.Zero;
        // Frame the actual front file, including its stand-off distance when the
        // scouts close. Leave a little road ahead of a departing bearer.
        float approach = 0f;
        if (OnWay && NearbyColumn() is { Framing: > 0 } incoming
            && (incoming.Approaching || incoming.Behind || incoming.Separating)
            && ColumnPosition(incoming.Front, 0, out Vector2 front, out var heading, incoming.Lane(0)))
        {
            if (incoming.Separating) front -= heading * (FileSpacing * .5f);
            approach = incoming.Framing;
            bias += (front - _hero) * (.5f * approach);
        }
        _marchView = MarchFraming(world);
        if (ReturningOrder) bias += ReturnFoot - _hero;
        if (UseSpatial)
        {
            _spatial ??= CreateSpatial();
            float zoom = _spatial.FieldZoom;
            // Keep the column in frame behind its leader. A lone rider looks ahead.
            float look = MarchArmy == null || OnContact ? 58f : -39f * (1f - approach);
            Vector2 lead = _voyage.HasValue ? _fieldHeading * (30f / zoom)
                : OnGateMarch ? GateFraming()
                : onWay ? new Vector2((_reverseFord ? -look : look) / zoom, 0f)
                : TownRoadLook(delta, zoom);
            if (OnWay && _marchView.Weight > 0f)
                lead = lead.Lerp(-31f * _marchView.Tangent, _marchView.Weight);
            // A mountain vista normally looks over the drop. When travelling with
            // troops centre the file on the road, away from the route labels.
            if (OnWay && MarchArmy != null && _mountainRelief is { } pass)
                lead.Y -= pass.ValleySide * 51f / zoom;
            Vector2 limits = new Vector2(108f, 90f) / zoom;
            Vector2 centre = (_hero + lead + bias).Clamp(limits, new Vector2(FieldWidth, FieldHeight) - limits);
            _camera = centre - view / 2f;
        }
        else
        {
            // The closer we are to the gate, the more room the 2D frame gives the roofs above it.
            if (OnGateMarch) bias += GateFraming();
            else if (_marchView.Weight > 0f) bias -= 31f * _marchView.Weight * _marchView.Tangent;
            float townLead = _way < 0 && _hasTown
                ? 32f * (1f - Mathf.SmoothStep(16f, 78f, FieldCommanderPose.Feet.DistanceTo(_gate))) : 0f;
            // Show the waterline and the road together on narrow, flat coastal views.
            float shoreLead = onWay && _waySea ? Math.Min(view.Y * 0.21f, 50f) : 0f;
            float riverLead = onWay && _wayRiver ? Math.Min(view.Y * 0.14f, 36f) : 0f;
            if (OnContact) bias.X = (onWay ? _reverseFord ? -58f : 58f : 0f) + (ContactCardLeft ? -130f : 130f);
            Vector2 origin = SiteBesideCard && _cardSite is { } focus ? focus.Feet - SiteScreenFoot
                : _hero - (view / 2f) + bias + new Vector2(0f, shoreLead - riverLead - townLead);
            _camera = origin.Clamp(Vector2.Zero, new Vector2(FieldWidth, FieldHeight) - view).Round();
        }
        if (!UseSpatial && _way < 0)
        {
            PrepareFlatTownArt(world);
        }
    }

    private void DrawBoatWake(Vector2 hull)
    {
        Vector2 astern = -_fieldHeading;
        Vector2 across = astern.Orthogonal();
        for (int side = -1; side <= 1; side += 2)
        {
            Vector2 bank = across * side;
            Vector2 start = hull + astern * 9f + bank * 3f;
            Vector2 shoulder = hull + astern * 20f + bank * 8f;
            Vector2 end = hull + astern * 34f + bank * 12f;
            DrawLine(start, shoulder, new Color(TownSpatialView.BoatWakeFoam, _boatWakeStrength * 0.58f), 1.6f, antialiased: true);
            DrawLine(shoulder, end, new Color(TownSpatialView.BoatWakeFoam, _boatWakeStrength * 0.28f), 1f, antialiased: true);
        }
    }

    private void QueueFieldFrame(double delta, int tick, bool changed)
    {
        // The field still processes movement, input and the clock on every frame.
        // Only quiet frames in Light mode pace cosmetic canvas drawing.
        bool idle = GameOptions.LowGraphics && !_moving && !changed && tick == _paintedWorldTick;
        if (idle && SpatialActive)
        {
            // A parked hero can still orbit or zoom. Draw the signs and their
            // hit rectangles with the 3D posts, even as the camera settles.
            _idleFieldPaintTime = 0d;
            if (!_spatial!.DrawingOutdoorFrame) return;
        }
        else if (idle)
        {
            _idleFieldPaintTime += delta;
            if (_idleFieldPaintTime < IdleFieldPaintInterval)
            {
                return;
            }
            _idleFieldPaintTime %= IdleFieldPaintInterval;
        }
        else
        {
            _idleFieldPaintTime = 0d;
        }

        _paintedWorldTick = tick;
        QueueRedraw();
    }

    // ---------------------------------------------------------------- layout

    // Reset the traveller and the greeters on each visit, including a
    // direct return from the atlas that keeps the ground under their feet.
    private void LayOut(int region, bool keepLandscape = false)
    {
        _nearExit = null;
        _nearSite = null;
        _nearGate = false;
        ForgetWaitingCart();
        ResetSortie();
        _fieldHaunt = null;
        _memorialPlace = null;
        _memorialCard?.Close();
        ResetFieldHunt();
        CancelFieldWalk();
        _way = -1;
        _tideFork = null;
        _reverseFord = false;
        _ford = null;
        ResetGateGuide();
        _gateHostTick = -1;
        _eavesTick = -1;
        _eavesStop = null;
        _waitingFeet = null;
        _streetHostSlots = null;
        ClearCarpTrail();
        _hangingSince = null;
        _fordRod = null;
        ClearSearchTrail();
        if (keepLandscape)
        {
            ClearGateVisitors();
            return;
        }

        _spatialDirty = true;
        _rackFeet = null;
        _mountainRelief = null;
        _beasts.Clear();
        _nodes.Clear();
        _mud.Clear();
        _leavings.Clear();
        _region = region;
        ClearFieldPlaces();
        _waterfallSites.Clear();
        _decor.Clear();
        _flatDecorationDrawers = Array.Empty<Action>();
        _seas.Clear();
        _flatBays = null;
        _flatPeatPools = null;
        _bridges.Clear();
        _pierStart = -1;
        _landingSurvey = null;
        _solid.Clear();
        _townPieces.Clear();
        _fieldArchitecture.Clear();
        _fieldArchitectureReady = false;
        _roads.Clear();
        ClearGateApproach();
        _flatRoadSurfaces.Clear();
        _flatPaving = null;
        _roadIsHighway.Clear();
        CampaignWorld world = _run!.World;
        Region data = world.RegionData(region);
        _sea = world.IsSea(region);
        _hasTown = !_sea;
        PlanReachSite(world, data.Id);
        var rng = new Random(unchecked((int)(world.Seed * 2654435761UL) ^ (region * 7919 + 17)));
        string terrain = data.Terrain.ToString().ToLowerInvariant();
        _flatJungleGround = !_sea && data.Terrain == Terrain.Jungle;
        _tile = _ground?.Tile(_sea ? "water" : terrain);
        _waterTile = _ground?.Tile("water");
        _river = !_sea && data.Terrain == Terrain.River;
        _riverPhase = (float)rng.NextDouble() * Mathf.Tau;
        _flatRegionRiver = null;
        var centre = new Vector2(FieldWidth / 2f, FieldHeight / 2f);

        if (_sea)
        {
            foreach (int next in world.TravelLinksOf(region))
                _exits.Add(new Exit(next, centre, world.IsSea(next), false));
            LayOutMoorings(world, centre);
            return;
        }

        // Land exits: one per neighbour, on the border in the neighbour's direction.
        foreach (int next in world.TravelLinksOf(region))
        {
            MapPoint a = data.Position;
            MapPoint b = world.RegionData(next).Position;
            var dir = new Vector2(b.X - a.X, b.Y - a.Y);
            dir = dir == Vector2.Zero ? Vector2.Right : dir.Normalized();
            float tx = Math.Abs(dir.X) < 1e-4f ? float.MaxValue : (FieldWidth / 2f - 26) / Math.Abs(dir.X);
            float ty = Math.Abs(dir.Y) < 1e-4f ? float.MaxValue : (FieldHeight / 2f - 26) / Math.Abs(dir.Y);
            Vector2 point = centre + dir * Math.Min(tx, ty);
            foreach (Exit other in _exits)
            {
                if (other.Point.DistanceTo(point) < 40)
                {
                    point += new Vector2(-dir.Y, dir.X) * 44;
                }
            }

            point = point.Clamp(new Vector2(20, 24), new Vector2(FieldWidth - 20, FieldHeight - 24));
            bool toSea = world.IsSea(next);
            _exits.Add(new Exit(next, point, toSea, !toSea && world.IsRoad(region, next)));
        }

        // The sea beside a coast: a broad bay behind each exit to open water, a boat at the shore.
        foreach (Exit exit in _exits)
        {
            if (!exit.ToSea)
            {
                continue;
            }

            Vector2 outward = (exit.Point - centre).Normalized();
            Vector2 bay = exit.Point + outward * 120;
            _seas.Add((bay, new Vector2(230, 170)));
        }

        if (_seas.Count == 0 && data.Terrain == Terrain.Coast)
        {
            _seas.Add((new Vector2(FieldWidth / 2f, FieldHeight + 90), new Vector2(560, 170)));
        }

        foreach (Exit exit in _exits)
        {
            if (exit.ToSea)
            {
                exit.Point = Shore(centre, exit.Point);
            }
            else if (_seas.Count > 0)
            {
                Vector2 gateApproach = centre + new Vector2(0f, 40f);
                Vector2 landfall = Shore(gateApproach, exit.Point, bayOnly: true);
                if (landfall != exit.Point)
                {
                    // Keep a dry margin for the initial foot position on the return journey.
                    exit.Point = landfall.MoveToward(gateApproach, 16f);
                }
            }
        }

        if (_river)
        {
            foreach (Exit exit in _exits)
            {
                exit.Point = DryRiverBank(exit.Point, RiverSide(exit.Point));
            }
        }

        // The town at the heart.
        _townAt = centre;
        _gate = centre + new Vector2(0, 34);
        LayTown(world, region, rng);

        // Give the gate one approach and let routes split at successive junctions outside the walls.
        Vector2 gateFoot = _gate + new Vector2(0f, 6f);
        Vector2[]? approach = PlanGateApproach(gateFoot);
        int farthestJunction = 0;
        foreach (Exit exit in _exits)
        {
            float bend = (float)(rng.NextDouble() * 60 - 30);
            int junction = approach is null ? 0 : GateJunction(exit.Point, gateFoot);
            Vector2 start = approach is null ? gateFoot : approach[junction];
            int bridgesBeforeRoad = _bridges.Count;
            Vector2[] road = RegionalRoad(start, exit.Point, bend);
            if (junction > 0 && (_river || _seas.Count > 0) && CrossesOpenWater(road))
            {
                // Joining the shared lane may take a shore route over water. Keep its original approach in that case.
                _bridges.RemoveRange(bridgesBeforeRoad, _bridges.Count - bridgesBeforeRoad);
                road = RegionalRoad(gateFoot, exit.Point, bend);
                junction = 0;
            }
            if (junction > farthestJunction
                || (junction > 0 && junction == farthestJunction && exit.Road && !_roadIsHighway[_gateThroughRoad]))
            {
                farthestJunction = junction;
                _gateThroughRoad = _roads.Count;
            }
            _roads.Add(road);
            _roadIsHighway.Add(exit.Road);
        }

        if (approach is not null && farthestJunction > 0)
        {
            _gateApproach = approach[..(farthestJunction + 1)];
            _gateThroughPath = [.. _gateApproach, .. _roads[_gateThroughRoad].AsSpan(1)];
        }

        // The places of the wide world.
        foreach (int id in world.SitesIn(region))
        {
            Site site = world.Sites[id];
            Vector2 feet = centre + new Vector2(site.OffsetX * 9, site.OffsetY * 7);
            for (int tries = 0; tries < 16 && (IsWater(feet) || _solid.Exists(r => r.Grow(24).HasPoint(feet)) || _sites.Exists(o => o.Feet.DistanceTo(feet) < 56) || _gate.DistanceTo(feet) < 70); tries++)
            {
                Vector2 away = feet - centre;
                feet += (away.LengthSquared() < 1 ? Vector2.Down : away.Normalized()) * 26 + (IsWater(feet) ? (centre - feet).Normalized() * 40 : Vector2.Zero);
            }

            feet = feet.Clamp(new Vector2(40, 60), new Vector2(FieldWidth - 40, FieldHeight - 30));
            string piece = SitePieceName(world, site);
            Rect2 source = _art?.Get(piece).Source ?? new Rect2(0, 0, 24, 24);
            ContentId? landmark = world.LandmarkOf(site)?.Id;
            bool saltMirror = landmark == ZaiganSaltMirror;
            bool pavilion = landmark?.Name == "heavenspire_pavilion";
            feet = ClearSiteFromRoad(feet, saltMirror ? 108f : pavilion ? 58f : source.Size.X);
            var hit = new Rect2(feet.X - source.Size.X / 2, feet.Y - source.Size.Y, source.Size.X, source.Size.Y);
            var kind = world.KindOf(site);
            bool cave = kind.Category == SiteCategory.Cave;
            bool cascade = landmark?.Name == "sky_ladder_falls";
            bool oldTower = kind.Id.Name == "old_tower" || landmark?.Name == "the_mist_tower";
            if (oldTower && _oldTowerSprite is null && Godot.FileAccess.FileExists(OldTowerSpritePath))
            {
                using var image = new Image();
                if (image.LoadPngFromBuffer(Godot.FileAccess.GetFileAsBytes(OldTowerSpritePath)) == Error.Ok)
                {
                    _oldTowerSprite = ImageTexture.CreateFromImage(image);
                }
            }
            var fieldSite = new FieldSite(id, feet, piece, hit, cave, cascade, oldTower, saltMirror);
            _sites.Add(fieldSite);
            if (cascade)
            {
                _waterfallSites.Add(fieldSite);
            }
            _solid.Add(pavilion
                ? new Rect2(feet.X - 20, feet.Y - 30, 40, 28)
                : new Rect2(feet.X - source.Size.X / 2 + 4, feet.Y - 8, source.Size.X - 8, 6));
        }

        PlaceFishRack(world);
        PlanTownLights();

        // Growth scattered over the open ground, kept off roads, water, the town and the places.
        IReadOnlyList<string> pieces = _ground?.OpenPieces(terrain) ?? Array.Empty<string>();
        int count = data.Terrain switch
        {
            Terrain.Forest or Terrain.Jungle => 150,
            Terrain.Desert or Terrain.Steppe => 45,
            Terrain.Mountain or Terrain.Hills => 90,
            _ => 75,
        };
        for (int i = 0; i < count && pieces.Count > 0 && _ground is not null; i++)
        {
            var feet = new Vector2(rng.Next(8, FieldWidth - 8), rng.Next(20, FieldHeight - 8));
            if (IsWater(feet) || NearRoad(feet, 14) || _townAt.DistanceTo(feet) < 110 || _sites.Exists(s => s.Feet.DistanceTo(feet) < 36) || _exits.Exists(e => e.Point.DistanceTo(feet) < 30))
            {
                continue;
            }

            if (_ground.Piece(pieces[rng.Next(pieces.Count)], feet) is { } piece)
            {
                if (!_townLights.Exists(l => l.Feet.DistanceSquaredTo(feet) < 24 * 24)) _decor.Add(piece);
            }
        }

        if (_river)
        {
            for (int i = 0; i < 18 && _ground is not null; i++)
            {
                float y = rng.Next(20, FieldHeight - 10);
                var feet = new Vector2(RiverX(y) + (rng.Next(2) == 0 ? -1 : 1) * (RiverHalfAt(y) + 4 + rng.Next(6)), y);
                if (!NearRoad(feet, 12) && _ground.Piece("reeds", feet) is { } reeds)
                {
                    _decor.Add(reeds);
                }
            }
        }

        _decor.Sort(static (a, b) => a.Feet.Y.CompareTo(b.Feet.Y));
        PlaceCacheMark(world);
        _landingSurvey = ReadLanding();
    }

    private Vector2 ClearSiteFromRoad(Vector2 feet, float width)
    {
        var footOffset = new Vector2(0f, -5f);
        float clearance = width * 0.5f + 7f;
        if (!NearRoad(feet + footOffset, clearance))
        {
            return feet;
        }

        var bounds = new Rect2(40f, 60f, FieldWidth - 80f, FieldHeight - 90f);
        for (float radius = 16f; radius <= 112f; radius += 16f)
        {
            for (int direction = 0; direction < 12; direction++)
            {
                Vector2 candidate = feet + Vector2.FromAngle(direction * Mathf.Tau / 12f) * radius;
                if (bounds.HasPoint(candidate) && !IsWater(candidate) && !NearRoad(candidate + footOffset, clearance)
                    && _gate.DistanceSquaredTo(candidate) >= 70f * 70f
                    && !_solid.Exists(rect => rect.Grow(24f).HasPoint(candidate))
                    && !_sites.Exists(site => site.Feet.DistanceSquaredTo(candidate) < 56f * 56f))
                {
                    return candidate;
                }
            }
        }
        return feet;
    }

    private Vector2[] RegionalRoad(Vector2 start, Vector2 end, float bend)
    {
        Vector2 delta = end - start;
        Vector2 mid = (start + end) / 2f + new Vector2(-delta.Y, delta.X).Normalized() * bend;
        var points = new Vector2[14];
        for (int i = 0; i < points.Length; i++)
        {
            float t = i / (points.Length - 1f);
            points[i] = (1 - t) * (1 - t) * start + 2 * (1 - t) * t * mid + t * t * end;
        }

        Vector2[] route = RouteAroundTown(points);
        return _river ? RouteAcrossRiver(route) : route;
    }

    private bool CrossesOpenWater(Vector2[] road)
    {
        for (int i = 1; i < road.Length; i++)
        {
            Vector2 start = road[i - 1];
            Vector2 end = road[i];
            int steps = Mathf.Max(1, Mathf.CeilToInt(start.DistanceTo(end) / 4f));
            for (int step = 1; step <= steps; step++)
            {
                Vector2 point = start.Lerp(end, step / (float)steps);
                // A landing ends at the waterline. Preserve that last short step.
                if (point.DistanceSquaredTo(road[^1]) > 18f * 18f && IsWater(point)
                    && !_bridges.Exists(bridge => RiverBridgeAt(bridge).HasPoint(point)))
                {
                    return true;
                }
            }
        }
        return false;
    }

    private Vector2[] RegionalRoadPath(int index) => index == _gateThroughRoad ? _gateThroughPath! : _roads[index];

    private void ClearGateVisitors()
    {
        ReleaseTraveller();
        _searchLead = null;
        _searchLabel = null;
        _searchWalk = null;
        _searchSortie = null;
        _gateRoster = null;
        _guide = null;
        ClearCrossroads();
        _townLook = Vector2.Zero;
    }

    private void ClearGateApproach()
    {
        _onBypass = null;
        ClearGateVisitors();
        _townLights.Clear();
        _gateApproach = null;
        _gateThroughRoad = -1;
        _gateThroughPath = null;
    }

    private Vector2[]? PlanGateApproach(Vector2 gateFoot)
    {
        if (!_hasTown || _exits.Count < 2)
        {
            return null;
        }

        Vector2[] approach =
        {
            gateFoot,
            gateFoot + new Vector2(0f, 21f),
            gateFoot + new Vector2(-3f, 42f),
            gateFoot + new Vector2(-3f, 63f),
        };
        for (int i = 1; i < approach.Length; i++)
        {
            // Both shoulders must be dry and clear of the walls before using a shared lane.
            Vector2 left = Vector2.Left * 13f;
            Vector2 right = Vector2.Right * 13f;
            if (!CanWalkStraight(approach[i - 1], approach[i])
                || !CanWalkStraight(approach[i - 1] + left, approach[i] + left)
                || !CanWalkStraight(approach[i - 1] + right, approach[i] + right))
            {
                return null;
            }
        }

        return approach;
    }

    private static int GateJunction(Vector2 exit, Vector2 gateFoot)
    {
        Vector2 direction = exit - gateFoot;
        if (direction.Y < -70f)
        {
            return 1;
        }
        if (direction.Y < Mathf.Abs(direction.X) * 0.65f)
        {
            return 2;
        }

        return 3;
    }

    private Vector2[] RouteAroundTown(Vector2[] direct)
    {
        if (!_solid.Exists(rect => direct.Any(point => rect.Grow(14f).HasPoint(point))))
        {
            return direct;
        }

        return AroundTown(direct[0], direct[^1], 148f);
    }

    // Keep the gate approach and the map-facing exit. Once the real ward is
    // measured, the same bend can follow a longer run of the outer wall.
    private Vector2[] AroundTown(Vector2 start, Vector2 end, float reach)
    {
        float side = end.X < _townAt.X ? -1f : 1f;
        float outside = _townAt.X + reach * side;
        var approach = new List<Vector2> { start, start + new Vector2(0f, 22f), new(outside, start.Y + 22f) };
        if (end.Y < _townAt.Y - 83f && Math.Abs(end.X - _townAt.X) < reach)
        {
            approach.Add(new Vector2(outside, _townAt.Y - 96f));
        }
        approach.Add(end);

        using var trail = new Curve2D { BakeInterval = 8f };
        trail.AddPoint(start);
        for (int i = 1; i < approach.Count - 1; i++)
        {
            Vector2 corner = approach[i];
            Vector2 before = corner.MoveToward(approach[i - 1], 20f);
            Vector2 after = corner.MoveToward(approach[i + 1], 20f);
            trail.AddPoint(before, Vector2.Zero, (corner - before) * 0.62f);
            trail.AddPoint(after, (corner - after) * 0.62f);
        }
        trail.AddPoint(end);
        return trail.GetBakedPoints();
    }

    private void LayTown(CampaignWorld world, int region, Random rng)
    {
        if (_town is null)
        {
            return;
        }

        int development = world.RealmOf(region).Development;
        string heart = world.IsSeat(region) || development >= 3 ? "office" : "temple";
        var ring = new List<string> { "house_0", "house_1", "house_2", "tavern", "market" };
        if (development >= 2)
        {
            ring.Add("smithy");
        }

        // Recess the square beyond the gatehouse. Keep the central street
        // clear of eaves, with a view from the gate to both public doors.
        // The colliders, entrance lights and street turn stay at the wall.
        Add(heart, _townAt + new Vector2(0, -28));
        Add(ring[0], _townAt + new Vector2(-54, -31));
        Add(ring[1], _townAt + new Vector2(54, -31));
        Add(ring[3], _townAt + new Vector2(-77, 2));
        Add(ring[4], _townAt + new Vector2(77, 2));
        if (ring.Count > 5)
        {
            Add(ring[5], _townAt + new Vector2(-96, -33));
        }

        Add(ring[2], _townAt + new Vector2(96, -33));
        Add("gate", _gate + new Vector2(0, 2));
        _townPieces.Sort(static (a, b) => a.Position.Y.CompareTo(b.Position.Y));
        _solid.Add(TownFootprint);
        _pierStart = _solid.Count;
        _solid.Add(new Rect2(_townAt.X - 124, _townAt.Y + 22, 100, 14));
        _solid.Add(new Rect2(_townAt.X + 24, _townAt.Y + 22, 100, 14));
        _ = rng;

        void Add(string piece, Vector2 feet)
        {
            if (_town.Has(piece))
            {
                _townPieces.Add((feet, piece));
            }
        }
    }

    private Vector2 Shore(Vector2 from, Vector2 to, bool bayOnly = false)
    {
        Vector2 last = from;
        for (int i = 0; i <= 40; i++)
        {
            Vector2 p = from.Lerp(to, i / 40f);
            if (bayOnly ? IsInBay(p) : IsWater(p))
            {
                return last;
            }

            last = p;
        }

        return to;
    }

    internal static string SitePieceName(CampaignWorld world, Site site)
    {
        if (world.LandmarkOf(site) is { } landmark)
        {
            string kind = landmark.Kind.Name;
            if (kind.Contains("great_ruin", StringComparison.Ordinal) || kind.Contains("hidden_hold", StringComparison.Ordinal))
            {
                return "great_ruin";
            }
        }

        return world.KindOf(site).Category switch
        {
            SiteCategory.Ruin => "ruin",
            SiteCategory.Shrine => "shrine",
            SiteCategory.Cave => "cave",
            SiteCategory.Lair => "lair",
            SiteCategory.Village => "village",
            SiteCategory.Wonder => "wonder",
            SiteCategory.Shard => "shard",
            SiteCategory.Tomb => "tomb",
            SiteCategory.Spring => "spring",
            _ => "relic",
        };
    }

    private float RiverX(float y) => FieldWidth * 0.3f + Mathf.Sin(y / 70f + _riverPhase) * 34f + Mathf.Sin(y / 23f) * 6f;

    private float RiverHalfAt(float y)
    {
        float bends = 0.5f + 0.5f * Mathf.Sin(y * 0.018f + _riverPhase * 1.32f);
        float pools = Mathf.SmoothStep(0.28f, 0.89f, 0.5f + 0.5f * Mathf.Cos(y * 0.012f - 1.7f));
        float natural = RiverBaseHalf + bends * 2.8f + pools * 8.2f;
        float townY = FieldHeight * 0.5f;
        float outsideWalls = Mathf.Max(townY - 82f - y, y - (townY + 37f));
        float setback = FieldWidth * 0.5f - 124f - RiverX(y) - 8f;
        return Mathf.Lerp(Mathf.Min(natural, Mathf.Max(6f, setback)), natural, Mathf.SmoothStep(0f, 40f, outsideWalls));
    }

    private Rect2 RiverBridgeAt(Vector2 centre) =>
        FieldRiverChannel.BridgeSpan(centre, RiverHalfAt(centre.Y));

    private bool IsWater(Vector2 p)
    {
        if (_sea)
        {
            return false;
        }

        return IsInBay(p) || _ford?.BankDistance(p) < 0f || (_river && Math.Abs(p.X - RiverX(p.Y)) < RiverHalfAt(p.Y));
    }

    private bool IsInBay(Vector2 p)
    {
        foreach ((Vector2 centre, Vector2 radii) in _seas)
        {
            Vector2 d = (p - centre) / radii;
            if (d.LengthSquared() < 1f)
            {
                return true;
            }
        }

        return false;
    }

    private bool Walkable(Vector2 p)
    {
        if (p.X < 4 || p.Y < 16 || p.X > FieldWidth - 4 || p.Y > FieldHeight - 4)
        {
            return false;
        }

        if (_sea)
        {
            return true;
        }

        if (_mountainRelief is not null && !_mountainRelief.OnLedge(p))
        {
            return false;
        }

        if (IsWater(p) && _ford?.Deck.HasPoint(p) != true && !_bridges.Exists(bridge => RiverBridgeAt(bridge).HasPoint(p)))
        {
            return false;
        }

        foreach (Rect2 rect in _solid)
        {
            if (rect.HasPoint(p))
            {
                return false;
            }
        }

        return true;
    }

    private bool NearRoad(Vector2 p, float distance)
    {
        if (_gateApproach is { } approach && NearSegments(approach))
        {
            return true;
        }

        foreach (Vector2[] road in _roads)
        {
            if (NearSegments(road))
            {
                return true;
            }
        }
        return false;

        bool NearSegments(Vector2[] road)
        {
            for (int i = 1; i < road.Length; i++)
            {
                if (Geometry2D.GetClosestPointToSegment(p, road[i - 1], road[i]).DistanceTo(p) < distance)
                {
                    return true;
                }
            }
            return false;
        }
    }

    // ---------------------------------------------------------------- movement

    private Vector2 ManualDirection() => AcceptsWorldInput && _archive == null
        ? CampaignMovementInput.ReadDirection(arrows: GetViewport().GuiGetFocusOwner() is not HSlider) : Vector2.Zero;

    private void MoveHero(float delta, bool travelling)
    {
        Vector2 move = travelling ? Vector2.Zero : ManualDirection();
        if (!travelling && _archive == null) move = _moveTap.Take(move, ref delta);
        if (_leadingSortie)
        {
            if (move == Vector2.Zero && !travelling && _walkTo == null)
            {
                StepBeyondGate();
                return;
            }
            _leadingSortie = false;
        }
        bool manualLocal = !travelling && _way < 0 && !_sea && move != Vector2.Zero;

        if (move != Vector2.Zero)
        {
            if (SpatialActive)
            {
                move = _spatial!.FieldWalkDirection(_hero, move);
            }
            InterruptFieldWalk();
        }
        else if (_walkTo.HasValue)
        {
            if (!travelling && _way < 0)
            {
                // A click across the gate has already walked on this frame.
                // Establish its field view on the landing before spending
                // another stride, especially at double speed on a slow frame.
                if (IncomingGate?.Exit != null && UseSpatial && !_spatialDirty) return;
                WalkLocalFieldRoute(delta);
                return;
            }

            // Already reached corners must not insert an idle frame before the next segment.
            if (FieldWaypointSelection.SkipReached(_hero, ref _walkTo, _exitSteps,
                static (position, point) => (point - position).LengthSquared()))
            {
                Arrived();
            }
            else if (_walkTo is { } target)
            {
                move = (target - _hero).Normalized();
            }
        }

        _moving = move != Vector2.Zero;
        if (!_moving)
        {
            return;
        }

        move = move.Normalized();
        float speed = HeroSpeed * _run!.Time.LocalWalkMultiplier * (NearRoad(_hero, 8) ? 1.25f : 1f)
            * (travelling ? 1.4f : 1f) * Footing(_hero);
        Vector2 from = _hero;
        float distance = speed * delta;
        Vector2 next = _walkTo is { } destination ? _hero.MoveToward(destination, distance) : _hero + move * distance;
        if (manualLocal) next = PassHaltedCart(from, next);
        if (travelling || CanWalkStraight(_hero, next))
        {
            _hero = next;
        }
        else if (_walkTo is null && next.X != _hero.X && CanWalkStraight(_hero, new Vector2(next.X, _hero.Y)))
        {
            _hero = new Vector2(next.X, _hero.Y);
        }
        else if (_walkTo is null && next.Y != _hero.Y && CanWalkStraight(_hero, new Vector2(_hero.X, next.Y)))
        {
            _hero = new Vector2(_hero.X, next.Y);
        }
        else
        {
            CancelFieldWalk();
            _moving = false;
            return;
        }

        Vector2 travelled = _hero - from;
        _moving = travelled.LengthSquared() > 0.000001f;
        if (!_moving)
        {
            return;
        }

        FaceTravel(travelled);
        AdvanceFieldStride(travelled.Length());
        if (manualLocal)
        {
            // Manual ground steps use the same bounded follower arc as click routes.
            _localRouteTravelled = travelled.Length();
            CrossMoonStone(from, _hero);
            FieldFollowerMotion.RecordManualStep(_trail, from, _hero, static (a, b) => a.DistanceTo(b),
                this, static (view, a, b) => view.CanWalkStraight(a, b));
            return;
        }
        if (_trail.Count == 0)
        {
            _trail.Add(from);
        }
        if (_trail[0].DistanceTo(_hero) > 6)
        {
            FieldFollowerMotion.PushFootprint(_trail, _hero);
        }
    }

    private float LocalRoutePace(Vector2 at)
    {
        float pace = HeroSpeed * ((_onTownRoad || _followingSwallow) && !_run!.Time.Running ? 1.28f : 1f)
            * (NearRoad(at, 8) ? 1.25f : 1f);
        // Match a loaded porter over the last few stones, including when
        // the game clock is paused. The player can still break away here.
        if (_crossingPorters && ReturningPorterFeet.HasValue)
            pace = Mathf.Lerp(28f, pace, Mathf.SmoothStep(20f, 58f, at.DistanceTo(_gate)));
        return pace * _run!.Time.LocalWalkMultiplier * Footing(at);
    }

    private void WalkLocalFieldRoute(float delta)
    {
        var result = FieldWaypointSelection.Advance(ref _hero, ref _walkTo, _exitSteps, delta, this,
            static (a, b) => (b - a).LengthSquared(),
            static (a, b, distance) => a.MoveToward(b, distance),
            static (view, at) => view.LocalRoutePace(at),
            static (view, a, b) => view.CanWalkStraight(a, b),
            static (view, a, b, corner) => view.RecordLocalFieldLeg(a, b, corner),
            out float travelled);

        _moving = travelled > 0.001f;
        if (_moving)
        {
            _localRouteTravelled = travelled;
            // Sum the actual legs, not the diagonal chord across a corner; emit at most one contact per frame.
            AdvanceFieldStride(travelled);
        }

        if (result == FieldWaypointSelection.RouteResult.Blocked)
        {
            CancelFieldWalk();
        }
        else if (result == FieldWaypointSelection.RouteResult.Arrived)
        {
            // An arrival callback may open an interaction or start another route. Do not walk it this frame.
            Arrived();
        }
    }

    private void RecordLocalFieldLeg(Vector2 from, Vector2 to, bool corner)
    {
        CrossMoonStone(from, to);
        RecordRallyLeg(from, to, corner);
        Vector2 movement = to - from;
        if (movement.LengthSquared() > 0.000001f)
        {
            FaceTravel(movement);
        }

        RecordFieldTrailLeg(_trail, from, to, corner);
    }

    private static void RecordFieldTrailLeg(List<Vector2> trail, Vector2 from, Vector2 to, bool corner)
    {
        FieldFollowerMotion.RecordLocalLeg(trail, from, to, corner, static (a, b) => a.DistanceSquaredTo(b));
    }

    // Use the same 24-pixel gait cycle as UnitSprites.WalkFrame and the town walker.
    private void AdvanceFieldStride(float distance)
    {
        // A tidal shore path is still a road on foot; only a boat carries the hero.
        if (FieldStepCadence.Advance(ref _walked, distance, onLand: !_sea))
        {
            GameAudio.PlayOneOf("footstep0", 4, -28f, 180, 0.06f, first: 0);
        }
    }

    private void FaceTravel(Vector2 movement)
    {
        Vector2 direction = movement.Normalized();
        _fieldHeading = direction;
        // Use the same directional dead band as town and spatial sprites.
        // Small corrections near an axis should not flip the atlas or mirror the pose.
        (_faceLeft, _faceRear) = ProjectedSpriteFacing.Resolve(direction.X, direction.Y, _faceLeft, _faceRear);
    }

    private void ResetFieldTrail()
    {
        _localRouteTravelled = 0f;
        _trail.Clear();
        _visualFollowerWorld = null;
        _bond = null;
        _exchanging = null;
        _companyFile.Clear();
        _stranded = null;
        _rescue = _shownRescue = null;
        _rescueFocus = false;
        _rescueTick = -1;
        _partingFoot = null;
        _fieldPayDay = -1;
        _fieldPaySince = null;
        Array.Clear(_joiningFeet);
        Array.Clear(_followerMotion);
        Array.Clear(_flatFollowerFacings);
        Array.Clear(_fieldSpriteFacings);
    }

    // Resolve once per process frame, not per draw or per projection. Both renderers read the same gait.
    private bool UpdateFollowerMotion(CampaignWorld world, Character hero, float delta)
    {
        ObservePayDay(world);
        bool changed = false;
        int occupied = 0;
        if (!_sea)
        {
            VisualFollowers(world, hero);
            // Give each person a distance behind the preceding one, without
            // reordering the company or changing the cart's retained trail.
            float desired = 0;
            for (int i = 0; i < _companyFile.Count; i++)
                desired += SetFollowerGap(i, delta);
            float available = FieldFollowerMotion.Spacing(_hero, _trail, 1, desired,
                static (a, b) => a.DistanceTo(b));
            // Once the trailhead drops out of a full buffer, compress the
            // whole file proportionally instead of stepping off a tight turn.
            float fit = _trail.Count >= SavedEscortPost.MaxTrail && desired > 0 ? available / desired : 1f;
            float behind = 0;
            float station = OnGateMarch ? GateDistance : MarchArmy != null ? RoadDistance(MarchProgress) : 0f;
            for (int rank = 0; rank < _companyFile.Count; rank++)
            {
                var (slot, person, loss) = _companyFile[rank];
                occupied |= 1 << slot;
                ref var motion = ref _followerMotion[slot];
                if (loss != null)
                {
                    // Leave the belongings at the refuge. They never follow
                    // the hero down a path or start a walk cycle.
                    if (motion.Gait.Person != person.Id || _joiningFeet[slot].Start == null)
                    {
                        var gate = RegionalArrival(null);
                        var foot = _joiningFeet[slot].Start ?? CompanionVerge(gate, rank, null);
                        _joiningFeet[slot].Start = _joiningFeet[slot].Goal = foot;
                        motion.Feet = foot;
                        changed |= motion.Gait.Update(person.Id, foot.X, foot.Y);
                    }
                    continue;
                }
                if (MarchArmy != null)
                {
                    if (MarchCompanion(rank, station) is not { } pose)
                    {
                        changed |= motion.Gait.Person.HasValue;
                        motion = default;
                        continue;
                    }
                    changed |= _joiningFeet[slot].Heading != pose.Heading;
                    _joiningFeet[slot].Heading = pose.Heading;
                    motion.Feet = pose.Feet;
                    motion.Index = -slot;
                    changed |= motion.Gait.Update(person.Id, pose.Feet.X, pose.Feet.Y);
                    continue;
                }
                float gap = _joiningFeet[slot].Gap * fit;
                behind += gap;
                var sample = _trail.Count < SavedEscortPost.MaxTrail && available < behind
                    ? JoiningFollower(rank, Mathf.Clamp(1f - (behind - available) / gap, 0f, 1f))
                    : FieldFollowerMotion.Sample(_hero, _trail, behind,
                        static (a, b) => a.DistanceTo(b), static (a, b, t) => a.Lerp(b, t));
                sample = JoinCompanyStep(slot, sample, delta);
                // Local routes and manual trails retain corners. Bound their arc by the accepted leader step:
                // a loop or changed party spacing must not invent a long gait step.
                float? pathDistance = sample.Index >= 0 && (_fastRoadTrailRecorded || _localRouteTravelled > 0f)
                    && motion.Gait.Person == person.Id
                    ? FieldFollowerMotion.TravelledOnTrail(sample.Feet, sample.Index, motion.Feet, _trail,
                        static (a, b) => a.DistanceTo(b),
                        _fastRoadTrailRecorded ? float.PositiveInfinity : _localRouteTravelled)
                    : null;
                (motion.Feet, motion.Index) = sample;
                changed |= motion.Gait.Update(person.Id, motion.Feet.X, motion.Feet.Y, pathDistance);
            }
        }

        for (int i = 1; i < _followerMotion.Length; i++)
        {
            if ((occupied & (1 << i)) != 0) continue;
            changed |= _followerMotion[i].Gait.Person.HasValue;
            _followerMotion[i] = default;
        }
        return changed;
    }

    // Trail samples run newest to oldest. Even the oldest sample has a newer neighbour.
    private Vector2 FollowerHeading(int index)
    {
        if (index < 0) return _joiningFeet[-index].Heading;
        if (index > 0)
        {
            return _trail[index - 1] - _trail[index];
        }

        Vector2 latest = _hero - _trail[0];
        return latest.LengthSquared() > 0.000001f ? latest : _fieldHeading;
    }

    private (bool Left, bool Rear) FlatFollowerFacing(int person, int slot, int index)
    {
        Vector2 direction = FollowerHeading(index).Normalized();
        var remembered = _flatFollowerFacings[slot];
        (bool left, bool rear) = (remembered.Person == person ? remembered.Facing : null) ?? (_faceLeft, _faceRear);
        var facing = ProjectedSpriteFacing.Resolve(direction.X, direction.Y, left, rear);
        _flatFollowerFacings[slot] = (person, facing);
        return facing;
    }

    private void Arrived()
    {
        _walkingFromGate = false;
        if (ArrivedOnWay())
        {
            return;
        }

        Action? arrival = _fieldArrival;
        _fieldArrival = null;
        arrival?.Invoke();
    }

    private void UpdateNear()
    {
        _nearSite = null;
        _nearExit = null;
        _nearGate = false;
        float best = float.PositiveInfinity;
        foreach (FieldSite site in _sites)
        {
            float d = site.Feet.DistanceTo(_hero);
            if (site.Shown(_run!, Peek) && d < best && d < Reach + site.Hit.Size.X / 3)
            {
                best = d;
                _nearSite = site;
            }
        }

        // Steering brings the bow, not the centre of the hull, to the light.
        float nearestExit = _sea ? 30f * 30f : 20f * 20f;
        foreach (Exit exit in _exits)
        {
            float distance = exit.Point.DistanceSquaredTo(_hero);
            if (distance < nearestExit)
            {
                nearestExit = distance;
                _nearExit = exit;
            }
        }

        _nearGate = _hasTown && _gate.DistanceSquaredTo(_hero) < Reach * Reach;
        string? text = null;
        _rackQuote = null;
        if (_nearSite is { } near)
        {
            Site site = _run!.World.Sites[near.Id];
            text = InvitedToTea(near.Id) ? Loc.T("E 은자와 차를 마신다")
                : IsRumoured(near) ? RumourPrompt() : $"E {ExploreText.SiteName(_run.World, site)}";
        }
        else if (ApproachingSign)
            text = _followingSwallow ? Loc.T("E 멈춤") : Loc.T("E 이정표까지 걷기");
        else if (_nearExit is { } exit)
        {
            text = DirectTownRide(exit) is { } ride
                ? (Loc.IsEnglish ? $"E Ride to {_run!.RegionName(exit.Region)}  Pause on arrival"
                    : $"E {_run!.RegionName(exit.Region)} 출발  도착 시 정지") + "\n" + QuoteText(ride, null)
                : _run is { AwaitingInitialClaim: true, Hero: { Army: < 0 } starting } run
                && !IsSailingExit(run.World, exit) && ExitTerrain(run.World, exit) is not { Tidal: true }
                && run.World.QuoteRoadDeparture(starting, exit.Region, initialClaim: true) is { } first
                ? Loc.F("E {0} 방면으로 출발", run.RegionName(exit.Region)) + "\n" + QuoteText(first, null)
                : FieldExitPrompt(exit);
            if (text != null && BeyondPost(exit) is >= 0 and var onward && _run is { } riding)
                text += Loc.IsEnglish ? $"\nNext road  {riding.RegionName(onward)}" : $"\n다음 길  {riding.RegionName(onward)}";
            if (text != null && _run is { Hero: { Army: < 0 } traveller } active &&
                active.World.ForecastRoadCamp(traveller, exit.Region) is { } camp)
                text += CampTime(camp);
        }
        else if (_nearGate)
        {
            text = _run?.LetterForOffice(_region) != null
                ? Loc.IsEnglish ? "E Take the letter to the office" : "E 봉서를 들고 관아까지 걷기"
                : _run?.ReturningPorters(_region) != null
                ? Loc.IsEnglish ? "E Walk to market with the porters" : "E 짐꾼들과 장터까지 걷기"
                : (_recommendedVenue != null || SoughtContact() != null) && SuggestedWalk() is { } hint ? hint
                : CartAtMarket ? Loc.T("E 구휼미를 따라 장터까지 걷기")
                : SearchHomePrompt() ?? Loc.T("E 마을로 들어간다");
        }
        else if (AtCache) text = CachePrompt();
        else if (BesideRack)
        {
            text = RackPrompt();
        }
        else if (NearMemorial)
        {
            text = Loc.T("E 싸움터 위령비");
        }
        else if (NearHunt && _fieldMonster is { } monster)
        {
            text = Loc.F("E {0} 사냥터", _run!.World.DefOf(monster).Names.Local());
        }

        bool travelling = _run!.Hero is { TravelTo: >= 0 };
        if (AtGuideKnot && text == null)
            text = GuideRoadPrompt();
        else if (CanFollowGateGuide && text == null && _gateGuide is { Planted: true })
            text = FollowGuidePrompt();
        if (WalkingCompanyHome) text = Loc.IsEnglish ? "E Stop    Town square" : "E 멈춤    마을 광장";
        else if (_crossingPorters)
            text = Loc.IsEnglish ? "E Stop    Bring grain to market" : "E 멈춤    장터로 쌀 나르기";
        else if (_onTownRoad && _seeking is int id)
            text = Loc.IsEnglish ? $"E Stop    {_run.PersonName(id)}" : $"E 멈춤    {_run.PersonName(id)}";
        else if (_rejoiningCart)
            text = Loc.IsEnglish ? "E Stop    Rejoin escort" : "E 멈춤    호위대에 합류";
        else if (_onTownRoad && _rallyWalk != null)
            text = Loc.IsEnglish ? "E Halt escort" : "E 호위대 멈추기";
        else if (_onTownRoad || RallyReady) text = null;
        else if (text == null && CanTakeTownRoad) text = SuggestedWalk() ?? SearchHomePrompt() ?? Loc.T("E 마을 광장까지 걷기");
        text = SearchLeadAction() ?? TravellerAction() ?? text;
        text = StandardAction(BondAction(text));
        int? catchPrice = _bond == null && _terms == null && !_onTownRoad && CanSellAtGate ? _run.World.CatchWorth(_run.Hero!) : null;
        SetFieldAction(OnContact || InteractionOpen || travelling || _teaBirds.Count > 0 || _vein != null || _grain != null || _sealScene != null || AtPotWithLetter || _archive != null ? null : text, catchPrice);
    }

    private void SetFieldAction(string? text, int? catchPrice = null)
    {
        Panel panel = _fieldActionCaption!;
        if (text is null || _postcardFrame || !AcceptsWorldInput)
        {
            panel.Hide();
            return;
        }

        if (_fieldActionText != (text, catchPrice))
        {
            _fieldActionText = (text, catchPrice);
            const float maxWidth = 205f;
            const float inset = 6f;
            const int fontSize = PixelFont.SmallSize;
            Key? action = text.Length > 2 && text[1] == ' ' ? text[0] switch
            {
                'E' => Key.E,
                'B' => Key.B,
                'R' => Key.R,
                'F' => Key.F,
                _ => null,
            } : null;
            bool hasKey = action.HasValue;
            PanelContainer key = _fieldActionKey!;
            key.Visible = hasKey && !TouchDeck.Portrait;
            if (hasKey)
            {
                key.GetChild<Label>(0).Text = text[..1];
                key.Size = key.GetCombinedMinimumSize();
            }

            string caption = hasKey ? text[2..] : text;
            _fieldActionCommand = action;
            Button button = _fieldActionButton!;
            button.Visible = _fieldActionCommand.HasValue;
            // The complete, wrapped caption sits over this transparent hit area.
            // A hover tooltip would cover the route and repeat the whole quote.
            button.AccessibilityName = caption;
            float keySpace = key.Visible ? key.Size.X + UiTheme.Space2 : 0f;
            float textWidth = caption.Split('\n').Max(line =>
                Mathf.Ceil(PixelFont.Bold.GetStringSize(line, fontSize: fontSize).X)) + 2f;
            float width = Mathf.Min(maxWidth - keySpace, textWidth);
            bool wrapped = textWidth > width || caption.Contains('\n');
            float height = Mathf.Ceil(PixelFont.Bold.GetHeight(fontSize)) + 1f;
            _prompt!.HorizontalAlignment = hasKey ? HorizontalAlignment.Left : HorizontalAlignment.Center;
            _prompt.Position = new Vector2(inset + keySpace, 3f);
            // Wrap only after applying the new width so the previous short label cannot force a taller panel.
            _prompt.AutowrapMode = TextServer.AutowrapMode.Off;
            _prompt.Size = new Vector2(width, height);
            _prompt.Text = caption;
            if (wrapped)
            {
                _prompt.AutowrapMode = TextServer.AutowrapMode.WordSmart;
                int lines = _prompt.GetLineCount();
                height = 1f + Math.Max(0, lines - 1) * _prompt.GetThemeConstant("line_spacing");
                for (int i = 0; i < lines; i++)
                {
                    height += _prompt.GetLineHeight(i);
                }
            }
            if (hasKey)
            {
                height = Mathf.Max(height, key.Size.Y);
                key.Position = new Vector2(inset, Mathf.Round((height - key.Size.Y) / 2f) + 3f);
            }
            _prompt.Size = new Vector2(width, height);
            float panelWidth = width + keySpace + inset * 2f;
            float topHeight = height + 6f;
            Button sell = _sellCatchButton!;
            sell.Visible = catchPrice.HasValue;
            if (catchPrice is int price)
            {
                sell.Text = price == 0 ? Loc.T("모두 기부 (은 0)") : Loc.F("잡은 것 판매 (은 {0})", price);
                sell.TooltipText = sell.Text;
                panelWidth = Mathf.Max(panelWidth, sell.GetCombinedMinimumSize().X + inset * 2f);
                sell.Position = new Vector2(inset, topHeight);
                sell.Size = new Vector2(panelWidth - inset * 2f, sell.GetCombinedMinimumSize().Y);
            }

            button.Size = new Vector2(panelWidth, topHeight);
            panel.Size = new Vector2(panelWidth, topHeight + (sell.Visible ? sell.Size.Y + 3f : 0f));
            _fieldActionSize = panel.Size;
        }

        panel.Show();
    }

    private Terms? _pressedTerms;
    private RallyOffer? _pressedHalt;
    private RallyOffer? EscortHaltAction => _onTownRoad ? (_rejoiningCart ? _waitingCart?.Offer : _rallyWalk) : null;

    private void ActivateFieldAction()
    {
        var offer = _pressedTerms;
        _pressedTerms = null;
        // A held stop button must never become an order to fight on release.
        if (_pressedHalt != EscortHaltAction) return;
        if (offer != _terms || _pressedInCustody != InCustody || _pressedRescue != _shownRescue) return;
        if (AcceptsWorldInput && Active && Visible && !InteractionOpen && !_postcardFrame
            && _fieldActionCaption is { Visible: true } && _fieldActionCommand is { } command)
        {
            using var key = new InputEventKey { Keycode = command, Pressed = true };
            HandleKey(key);
        }
    }

    private void PositionFieldAction()
    {
        if (_fieldActionCaption is not { Visible: true } panel)
        {
            return;
        }

        // Anchor to the same camera pose used for the actors in this frame.
        Vector2 scale = Vector2.One / Scale;
        Vector2 size = _fieldActionSize * scale;
        Vector2 feet = FieldPoint(_hero, -_camera);
        float header = (_way >= 0 ? WayHeaderHeight : FieldHeaderHeight) * scale.Y + 4f;
        float bottom = Height - size.Y - 15f;
        float below = feet.Y + (_nearGate && SortieProgress.HasValue ? 15f : 7f);
        // The same projected rope must stay available for hovering and switching
        // companions, even when the gate prompt grows to two lines.
        foreach (var place in _companyFile)
        {
            if (place.Loss == null && !_nearGate || _followerMotion[place.Slot].Gait.Person != place.Person.Id) continue;
            AvoidFeet(_followerMotion[place.Slot].Feet);
        }
        if (_rescue != null && _stranded is { } friend) AvoidFeet(friend.Feet);

        if (_foxPost != null && _foxFeet is { } fox) AvoidFeet(fox, 26f);
        if (ReturningPorterFeet is { } leader) AvoidFeet(leader, 24f);
        if (_searchLead is { } searcher) AvoidFeet(searcher.Feet, 23f);
        if (_searchWalker is { } walking) AvoidFeet(walking.Feet, 23f);
        if (_marketWalk is { } bearer) AvoidFeet(bearer.Feet, 23f);
        if (SpatialActive)
            foreach (var boat in _spatialLandingBoats) AvoidFeet(boat, 40f);

        void AvoidFeet(Vector2 ground, float clearance = 12f)
        {
            Vector2 mark = FieldPoint(ground, -_camera);
            if (Mathf.Abs(mark.X - feet.X) < size.X * .5f + clearance && mark.Y < below + size.Y + clearance + 4f)
                below = Mathf.Max(below, mark.Y + 9f);
        }
        bool clearGuide = _nearGate && _gateGuide is { Planted: false };
        float above = feet.Y - PersonSize - size.Y - 3f;
        // On the return leg the walker passes right across the cart. Leave
        // its load, banner and guards visible and directly clickable.
        bool clearEscort = above >= header && (_rallyWalk != null || _waitingCart != null)
            && ColumnCartFeet is { } cart && CoversEscort(new Rect2(feet.X - size.X * .5f, below, size.X, size.Y), cart);
        float y = !clearGuide && !clearEscort && below <= bottom ? below : above;
        var position = new Vector2(
            Mathf.Clamp(Mathf.Round(feet.X - size.X / 2f), 4f, Width - size.X - 4f),
            Mathf.Clamp(Mathf.Round(y), header, bottom));
        position = MoveCaptionBelowClock(new Rect2(position, size)).Position;
        // At a southern exit the prompt moves above the hero, directly over
        // the near shoulder. Keep the bearer and the post visible together.
        if (_marketWalk is { } market)
        {
            var body = SpatialActive ? _marketBody : MarketBearerArt.Destination(market.Feet - _camera);
            if (body.HasArea() && new Rect2(position, size).Intersects(body))
                position.X = Mathf.Clamp(Mathf.Round(body.GetCenter().X < Width / 2f
                    ? body.End.X + 3f : body.Position.X - size.X - 3f), 4f, Width - size.X - 4f);
        }
        // Leave the perch clickable even on the bend towards the camera.
        if (_directions != null && (SpatialActive ? _spatial!.WaySwallowPoint : _flatJourneyWing) is { } bird
            && new Rect2(position, size).Grow(15f).HasPoint(bird) && ContactWingReady)
            position.X = Mathf.Clamp(Mathf.Round(bird.X >= feet.X ? bird.X - size.X - 17f : bird.X + 17f),
                4f, Width - size.X - 4f);
        if (_fieldActionPlacement?.Scale != scale)
        {
            panel.Scale = scale;
        }
        if (_fieldActionPlacement?.Position != position)
        {
            panel.Position = position;
        }
        _fieldActionPlacement = (position, scale);
    }

    private bool FieldActionOverlaps(Rect2 bounds) => _fieldActionCaption is { Visible: true } panel
        && new Rect2(panel.Position, panel.Size * panel.Scale).Grow(3f).Intersects(bounds);

    private bool SailingPastField => _run?.Hero is { TravelTo: >= 0 } hero && _run.World.IsAfloat(hero);

    private void UpdateHeader(CampaignWorld world, Character hero)
    {
        bool sailing = SailingPastField;
        if (sailing || _sea && _run!.OnPersonalAnchorage)
        {
            ShowSeaHeading(world, hero, sailing);
            return;
        }
        _seaHeading = null;

        Region data = world.RegionData(_region);
        string where = _run!.RegionName(_region);
        var chart = ChartDestination();
        string? route = null;
        if (chart != null)
        {
            string name = ExploreText.SiteName(world, world.Sites[chart.Id]);
            route = Loc.IsEnglish ? $"Shift+Enter  Walk to {name}" : $"{name}까지 걷기   Shift+Enter";
        }

        if (_nearGate && ChoosingSortie && _sortieCompany is { } army)
        {
            string unit = army.Free || army.Militia ? _run.ArmyLabel(army.Id) : Loc.F("{0}군", army.Id + 1);
            string count = Loc.IsEnglish ? $"{army.Strength} troops" : $"{army.Strength}명";
            SetFieldHeader(where, unit, count + "   " + (route ?? (Loc.IsEnglish ? "Esc Map" : "Esc 지도")),
                UiPalette.Gold, _run.ArmyName(army.Id), chart: chart);
            return;
        }
        int found = 0;
        int total = 0;
        if (_run.Explorer is { } explorer)
        {
            foreach (int id in world.SitesIn(_region))
            {
                total++;
                if (explorer.Sites[id] >= SiteKnowledge.Found)
                {
                    found++;
                }
            }
        }

        string terrain = _sea ? Loc.T("바다") : CampaignScene.TerrainName(data.Terrain);
        string facts = route == null ? Loc.F("찾은 장소 {0}/{1}", found, total) : $"{route}   {found}/{total}";
        if (_run.Explorer is { } ex && ex.Guided(world.Day))
        {
            facts += UiTheme.JourneyFactSeparator + Loc.F("길잡이 {0}일", ex.GuideUntil - world.Day);
        }
        SetFieldHeader(where, terrain, facts, UiPalette.Cream, chart: chart);
    }

    private Label MakeFieldHeaderLabel(TextStyle style, Color color)
    {
        Label label = Widgets.Text(string.Empty, style, new Vector2(8f, 1f), color: color);
        label.VerticalAlignment = VerticalAlignment.Center;
        label.TextureFilter = TextureFilterEnum.Linear;
        label.AddThemeColorOverride("font_shadow_color", Colors.Transparent);
        label.ClipText = true;
        label.TextOverrunBehavior = TextServer.OverrunBehavior.TrimEllipsis;
        label.MouseFilter = MouseFilterEnum.Pass;
        _fieldHeader!.AddChild(label);
        return label;
    }

    private void SetFieldHeader(string title, string state, string facts, Color stateColor, string? stateHint = null, string? titleHint = null, FieldSite? chart = null, bool seaChart = false)
    {
        if (_chart != chart || _seaChart != seaChart)
        {
            _chart = chart;
            _seaChart = seaChart;
            bool interactive = chart != null || seaChart;
            _headerFacts!.MouseDefaultCursorShape = interactive ? CursorShape.PointingHand : CursorShape.Arrow;
            _headerFacts.AddThemeColorOverride("font_color", interactive ? UiPalette.GoldHi : UiTheme.JourneySecondary);
        }
        stateHint ??= string.Empty;
        titleHint ??= string.Empty;
        bool showTownRoute = !JourneyHeader && _hasTown && !InCustody;
        bool routeChanged = _townRouteButton!.Visible != showTownRoute;
        _townRouteButton.Visible = showTownRoute;
        if (!routeChanged && _header!.Text == title && _headerState!.Text == state && _headerFacts!.Text == facts
            && _headerPlate!.Size.Y == (JourneyHeader ? WayHeaderHeight : FieldHeaderHeight) - 1f
            && _headerState.GetThemeColor("font_color") == stateColor && _fieldTitleHint == titleHint && _fieldStateHint == stateHint)
        {
            return;
        }

        _header!.Text = title;
        _headerState!.Text = state;
        _headerState.AddThemeColorOverride("font_color", stateColor);
        _headerFacts!.Text = facts;
        _fieldStateHint = stateHint;
        _fieldTitleHint = titleHint;
        FitFieldHeader();
    }

    private void FitFieldHeader()
    {
        const float inset = UiTheme.JourneyInset;
        const float gap = UiTheme.Space5;
        // The focused view can scale the landscape by a fractional amount. Keep text at the HUD's native scale.
        _fieldHeader!.Scale = Vector2.One / Scale;
        float plateRight = Mathf.Floor(_headerRight * Scale.X);
        float right = Mathf.Max(plateRight - (JourneyHeader ? inset : 4f), 3f * gap + inset);
        float rowY = JourneyHeader ? FieldHeaderHeight : 1f;
        float rowHeight = JourneyHeader ? WayHeaderHeight - FieldHeaderHeight - 1f : FieldHeaderHeight - 1f;
        Label title = _header!;
        Label state = _headerState!;
        Label facts = _headerFacts!;
        if (_fieldHeaderOnWay != JourneyHeader)
        {
            _fieldHeaderOnWay = JourneyHeader;
            state.HorizontalAlignment = JourneyHeader ? HorizontalAlignment.Right : HorizontalAlignment.Left;
            title.AddThemeFontOverride("font", JourneyHeader ? PixelFont.Bold : PixelFont.Title);
            title.AddThemeFontSizeOverride("font_size", JourneyHeader ? UiTheme.JourneyDetailSize : UiTheme.JourneyDisplaySize);
            title.AddThemeColorOverride("font_color", JourneyHeader ? UiPalette.Cream : UiPalette.GoldHi);
        }

        float start = inset;
        float end;
        if (JourneyHeader)
        {
            float stateWidth = Mathf.Min(FieldLabelWidth(state), right * 0.40f);
            float stateX = right - stateWidth;
            Place(state, stateX, stateWidth, _fieldStateHint);
            start += Place(title, start, right * 0.25f, _fieldTitleHint) + gap;
            Place(facts, start, stateX - start - gap, string.Empty);
            end = plateRight;
        }
        else
        {
            Button townRoute = _townRouteButton!;
            float routeWidth = townRoute.Visible ? townRoute.Size.X + gap : 0f;
            float contentRight = Mathf.Max(inset, right - routeWidth);
            start += Place(title, start, (contentRight - inset) * 0.52f, _fieldTitleHint) + gap;
            start += Place(state, start, (contentRight - start) * 0.48f, _fieldStateHint) + gap;
            start += Place(facts, start, contentRight - start, string.Empty) + gap;
            if (townRoute.Visible)
            {
                townRoute.Position = new Vector2(Mathf.Clamp(start, inset, contentRight), 1f);
                start = townRoute.Position.X + routeWidth;
            }
            end = Mathf.Min(plateRight, start);
        }

        Panel plate = _headerPlate!;
        Vector2 size = new(Mathf.Max(16f, end - plate.Position.X), (JourneyHeader ? WayHeaderHeight : FieldHeaderHeight) - 1f);
        if (plate.Size != size)
        {
            plate.Size = size;
            FitWayProgress();
        }
        if (_toastLeft > 0)
        {
            FitFieldNotice();
        }

        float Place(Label label, float x, float maxWidth, string hint)
        {
            float textWidth = FieldLabelWidth(label);
            float width = Mathf.Clamp(textWidth, 0f, Mathf.Max(0f, maxWidth));
            label.Position = new Vector2(x, rowY);
            label.SetDeferred(Control.PropertyName.Size, new Vector2(width, rowHeight));
            label.TooltipText = textWidth <= width ? hint : hint.Length == 0 ? label.Text : label.Text + "\n" + hint;
            return width;
        }
    }

    private static float FieldLabelWidth(Label label, int? size = null) =>
        Mathf.Ceil(label.GetThemeFont("font").GetStringSize(label.Text, fontSize: size ?? label.GetThemeFontSize("font_size")).X) + 1f;

    // ---------------------------------------------------------------- actions

    private bool IsRumoured(FieldSite site) =>
        _run?.Explorer is { } explorer && explorer.Sites[site.Id] == SiteKnowledge.Rumoured;

    private Character? LocalFieldHero => Active && Visible && AcceptsWorldInput && !InteractionOpen && !_postcardFrame
        && !JourneyHeader && _run is { AwaitingBattle: null, Hero: { IsAlive: true } hero } run
        && !InCustody && run.World.LocationOf(hero) == _region ? hero : null;

    internal bool CanSearchField => LocalFieldHero is { } hero && _run!.World.SearchObstacle(hero) is null;
    internal int? FieldGuidePrice => LocalFieldHero is { } hero && _run!.World.GuideObstacle(hero) is null
        ? _run.World.GuideCost(_region) : null;

    private string RumourPrompt()
    {
        if (LocalFieldHero is not { } hero)
        {
            return Loc.T("소문으로만 들은 곳");
        }

        return _run!.World.SearchObstacle(hero) is { } why
            ? ExploreText.Obstacle(why)
            : Loc.F("F 소문을 따라 주변을 수색한다 ({0}시간)", CampaignWorld.SearchHours);
    }

    private void Interact()
    {
        if (_nearSite is { } site)
        {
            if (IsRumoured(site))
            {
                Toast(CanSearchField ? Loc.T("소문만 들은 곳이다. F 로 고을을 뒤져 찾아야 들어갈 수 있다.") : RumourPrompt());
                return;
            }

            if (InvitedToTea(site.Id) && DrinkMoonTea(site.Id)) return;
            OpenCard(site);
        }
        else if (ApproachingSign) ToggleSwallowWalk();
        else if (_nearExit is { } exit)
        {
            StartDirectRide(exit, () => Depart(exit));
        }
        else if (_nearGate)
        {
            if (_run?.LetterForOffice(_region) != null)
                CrossTownGate(_region, square: true, venue: "office");
            else if (_run?.ReturningPorters(_region) is { } report)
                EnterWithPorters(report);
            else if (CartAtMarket && _rallyReport is { } stored && _recommendedVenue == null && SoughtContact() == null)
                VisitRallyMarket(stored);
            else if (TownWalkAllowed) CrossTownGate(_region, square: true, venue: _recommendedVenue, seek: SoughtContact());
            else TownEntered?.Invoke();
        }
        else if (AtCache) DigAtMark();
        else if (BesideRack)
        {
            UseRack();
        }
        else if (NearMemorial)
        {
            OpenMemorial();
        }
        else if (NearHunt)
        {
            OpenHunt();
        }
        else if (AtGuideKnot) WalkToGuidedExit();
        else if (CanTakeTownRoad) TakeSuggestedWalk();
    }

    private void Search()
    {
        if (LocalFieldHero is not { } hero || _run is not { } run)
        {
            return;
        }

        if (run.World.SearchObstacle(hero) is { } why)
        {
            Toast(ExploreText.Obstacle(why));
            return;
        }

        run.SearchRegion();
        StepPausedField(run);
    }

    private void HireGuide()
    {
        if (LocalFieldHero is not { } hero || _run is not { } run)
        {
            return;
        }

        if (run.World.GuideObstacle(hero) is { } why)
        {
            Toast(ExploreText.Obstacle(why) + (why == "silver" ? Loc.F(" (은 {0})", run.World.GuideCost(_region)) : string.Empty));
            return;
        }

        run.HireGuide();
        StepPausedField(run);
    }

    private void Toast(string text)
    {
        _toast!.Text = text;
        _toastLeft = 4;
        FitFieldNotice();
        _fieldNotice!.Visible = !_postcardFrame;
    }

    private void FitFieldNotice()
    {
        Label label = _toast!;
        Panel panel = _fieldNotice!;
        Panel header = _headerPlate!;
        var padding = new Vector2(UiTheme.Space4, UiTheme.Space2);
        float maxWidth = Mathf.Clamp(header.Size.X - 2f * padding.X - UiTheme.Space2, 1f, 220f);
        float textWidth = FieldLabelWidth(label);
        float width = Mathf.Min(textWidth, maxWidth);
        bool wrap = textWidth > maxWidth || label.Text.Contains('\n');
        label.AutowrapMode = wrap ? TextServer.AutowrapMode.WordSmart : TextServer.AutowrapMode.Off;
        label.Size = new Vector2(width, 0f);
        int lines = label.GetLineCount();
        float height = 1f + Math.Max(0, lines - 1) * label.GetThemeConstant("line_spacing");
        for (int i = 0; i < lines; i++)
        {
            height += label.GetLineHeight(i);
        }
        label.Size = new Vector2(width, height);
        panel.Size = label.Size + padding * 2f;
        panel.Position = new Vector2(header.Position.X + UiTheme.Space2,
            header.Position.Y + header.Size.Y + UiTheme.Space2);
    }

    // ---------------------------------------------------------------- the site card

    private void BuildCard()
    {
        _card = Widgets.Panel("panel_title", new Vector2(Width / 2f - 150, 26), new Vector2(300, 166));
        _card.MouseFilter = MouseFilterEnum.Stop;
        _cardTitle = Widgets.Text(string.Empty, TextStyle.Heading, new Vector2(12, 7), new Vector2(276, 16), UiPalette.GoldHi);
        _card.AddChild(_cardTitle);
        _cardSub = Widgets.Text(string.Empty, TextStyle.Small, new Vector2(12, 26), new Vector2(276, 12), UiPalette.CreamLo);
        _card.AddChild(_cardSub);
        _cardBody = Widgets.Text(string.Empty, TextStyle.Small, new Vector2(12, 40), new Vector2(276, 40), UiPalette.Cream);
        _cardBody.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        _card.AddChild(_cardBody);
        _inscriptionScroll = new ScrollContainer
        {
            Position = _cardBody.Position,
            HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled,
            Visible = false,
        };
        Widgets.StyleVerticalScroll(_inscriptionScroll);
        _inscriptionBody = Widgets.Text(string.Empty, TextStyle.Body, Vector2.Zero);
        _inscriptionBody.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        _inscriptionBody.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        _inscriptionScroll.AddChild(_inscriptionBody);
        _card.AddChild(_inscriptionScroll);
        _cardState = Widgets.Text(string.Empty, TextStyle.Small, new Vector2(12, 82), new Vector2(276, 36), UiPalette.Jade);
        _cardState.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        _card.AddChild(_cardState);
        _cardWhy = Widgets.Text(string.Empty, TextStyle.Small, new Vector2(12, 118), new Vector2(276, 12), UiPalette.Vermilion);
        _card.AddChild(_cardWhy);
        var actions = new HBoxContainer
        {
            Name = "SiteActions",
            Position = new Vector2(12, 130),
            Size = new Vector2(276, 31),
            MouseFilter = MouseFilterEnum.Ignore,
        };
        actions.AddThemeConstantOverride("separation", 6);
        _card.AddChild(actions);
        _cardActions = actions;
        _cardPress = Widgets.Button(Loc.T("들어간다"), Vector2.Zero, new Vector2(104, 22), primary: true, small: true);
        _cardPress.CustomMinimumSize = new Vector2(104, 22);
        _cardPress.Pressed += () => PressOn();
        actions.AddChild(_cardPress);
        _cardSurvey = Widgets.Button(string.Empty, Vector2.Zero, new Vector2(75, 22), small: true);
        _cardSurvey.CustomMinimumSize = new Vector2(75, 22);
        _cardSurvey.Pressed += () => PressOn(survey: true);
        _cardSurvey.Hide();
        actions.AddChild(_cardSurvey);
        _cardLeave = Widgets.Button(Loc.T("짐 챙겨 나온다"), Vector2.Zero, new Vector2(104, 22), small: true);
        _cardLeave.CustomMinimumSize = new Vector2(104, 22);
        _cardLeave.Pressed += WalkOut;
        actions.AddChild(_cardLeave);
        Button close = Widgets.Button(Loc.T("닫기"), Vector2.Zero, new Vector2(52, 22), small: true);
        close.CustomMinimumSize = new Vector2(52, 22);
        close.Pressed += CloseCard;
        actions.AddChild(close);
        _cardDetour = Widgets.Button(string.Empty, Vector2.Zero, new Vector2(110, 22), small: true);
        _cardDetour.Pressed += () => PressOn(detour: true);
        _cardDetour.Hide();
        _card.AddChild(_cardDetour);
        _cardDetourTradeoff = Widgets.Text(Loc.T("부상 위험 0%, 이 방 전리품 포기"), TextStyle.Small, Vector2.Zero, color: UiPalette.CreamLo);
        _cardDetourTradeoff.Hide();
        _card.AddChild(_cardDetourTradeoff);
        _card.VisibilityChanged += () =>
        {
            if (!_card.IsVisibleInTree())
            {
                HideCavePreview();
                LeavePassage();
            }
        };
        _card.Visible = false;
        AddChild(_card);
    }

    private void OpenCard(FieldSite site)
    {
        if (BeginVein(site, visiting: false)) return;
        _cardSite = site;
        _inscriptionScroll!.ScrollVertical = 0;
        _card!.Visible = true;
        RefreshCard();
        UiFx.PopIn(_card);
        GameAudio.Play("bookOpen", -10f, 100);
    }

    private void CloseCard()
    {
        _run?.StopTideWait();
        _card!.Visible = false;
        _cardSurvey?.Hide();
        _cardDetour?.Hide();
        _cardDetourTradeoff?.Hide();
        _cardPress!.TooltipText = string.Empty;
        _cardSite = null;
        _cardBeast = null;
        _cardNode = null;
    }

    private void PressOn(bool survey = false, bool detour = false)
    {
        if (WayCardOpen)
        {
            WayPress(spare: false);
            return;
        }

        if (_run?.Hero is not { } hero || _cardSite is null)
        {
            return;
        }

        int site = _cardSite.Id;
        if (!survey && !detour && _run.World.AgeSiteOf(_run.World.Sites[site])?.Kind == AgeSiteKind.Memorial
            && _run.Explorer?.Sites[site] == SiteKnowledge.Visited)
        {
            if (CanOpenAgeMemorial(_run.World, hero, site))
            {
                OpenAgeMemorialRite(site);
            }
            return;
        }

        if (!survey && !detour && _run.IsWaitingForSiteTide(site))
        {
            _run.StopTideWait();
            RefreshCard();
            return;
        }

        if (_run.World.ExploreObstacle(hero, site) is { } why)
        {
            if (!survey && !detour && why is "tide" or "flood")
            {
                _run.WaitForSiteTide(site);
                RefreshCard();
                return;
            }
            Toast(ExploreText.Obstacle(why));
            return;
        }

        if (survey && !_run.World.CanSurveyDelve(hero, site) || detour && !_run.World.CanDetourDelve(hero, site))
        {
            RefreshCard();
            return;
        }

        if (!survey && !detour && (BeginVein(_cardSite, visiting: true) || DrinkMoonTea(site))) return;
        _passage?.CancelWalk();
        _run.ExploreSite(site, press: true, survey: survey, detour: detour);
        // The clock stops at the gate. Resolve each decision before showing
        // another room, including when the traveller elects to leave.
        StepPausedField(_run);
        GameAudio.UiConfirm();
    }

    private void WalkOut()
    {
        if (WayCardOpen)
        {
            WayPress(spare: true);
            return;
        }

        if (_run?.Explorer is not { } explorer || _cardSite is null || explorer.DelveSite != _cardSite.Id)
        {
            return;
        }

        _passage?.CancelWalk();
        _run.ExploreSite(_cardSite.Id, press: false);
        StepPausedField(_run);
        GameAudio.Play("handleCoins1", -10f, 100);
    }

    private void RefreshCard()
    {
        if (_run?.Hero is not { } hero || _cardSite is null || _run.Explorer is not { } explorer)
        {
            return;
        }

        CampaignWorld world = _run.World;
        Site site = world.Sites[_cardSite.Id];
        SiteKindDef kind = world.KindOf(site);
        LandmarkDef? landmark = world.LandmarkOf(site);
        int rooms = world.RoomsOf(site);
        _cardTitle!.Text = ExploreText.SiteName(world, site);
        _cardSub!.Text = rooms > 0
            ? Loc.F("{0}, {1}, 방 {2}칸", ExploreText.Category(kind.Category), ExploreText.Danger(world.DangerOf(site)), rooms)
            : Loc.F("{0}, 둘러볼 곳", ExploreText.Category(kind.Category));
        bool inscription = kind.Id == CampaignWorld.AgeInscriptionKind;
        bool visited = explorer.Sites[site.Id] == SiteKnowledge.Visited;
        bool readInscription = inscription && visited;
        bool canHonor = readInscription && world.AgeSiteOf(site)?.Kind == AgeSiteKind.Memorial;
        bool? prayer = canHonor ? world.MemorialPrayerOf(hero, site.Id) : null;
        bool tended = canHonor && world.MemorialTendedBy(hero, site.Id);
        bool hasMemorialChoice = canHonor && (prayer is null || !tended);
        bool readingLore = !inscription && visited && rooms == 0 && landmark?.Lore != null;
        _cardBody!.Visible = !inscription && !readingLore;
        _inscriptionScroll!.Visible = inscription || readingLore;
        var reading = (world, site.Id, visited, Loc.IsEnglish);
        if (!(inscription || readingLore) || _inscriptionReading != reading)
        {
            string body = (landmark?.Text ?? kind.Text).Local();
            if (world.AgeSiteOf(site) is { } past)
            {
                string story = Story.AgeText.SiteStory(world, past, visited);
                body = readInscription ? story : body + "\n" + story;
            }

            if (landmark?.Lore is { } lore && visited)
            {
                body += "\n" + lore.Local();
            }

            if (inscription || readingLore)
            {
                _inscriptionBody!.Text = body;
                _inscriptionReading = reading;
            }
            else
            {
                _cardBody.Text = body;
            }
        }

        string? siteTide = world.SiteTide(site);
        bool delving = explorer.DelveSite == site.Id;
        bool passageOpen = delving && rooms > 0 && UseSpatial;
        string state = string.Empty;
        if (delving)
        {
            state = Loc.F("{0}/{1}번째 방, 상처 {2}/{3}, 짐: 은 {4}, 물건 {5}", explorer.DelveRoom, rooms, explorer.DelveWounds, Explorer.MaxWounds, explorer.HaulSilver, explorer.HaulItems.Count);
        }
        else if (world.IsEmptied(site))
        {
            state = Loc.T("누군가 이미 비웠다. 시간이 지나야 다시 찬다.");
        }
        else if (!inscription && visited && rooms == 0)
        {
            state = Loc.T("이미 다녀온 곳이다.");
        }
        else if (siteTide is not null)
        {
            state = SiteTideText(world, low: siteTide == "low");
        }

        if (!inscription && explorer.LastSite == site.Id && explorer.LastOutcome != DelveOutcome.None)
        {
            string room = explorer.LastRoomText >= 0 && explorer.LastRoomText < kind.RoomTexts.Count ? kind.RoomTexts[explorer.LastRoomText].Local() + " " : string.Empty;
            string outcome = room + ExploreText.Outcome(world, explorer);
            if (passageOpen) _cardSub.Text = state;
            state = readingLore || passageOpen ? outcome : (outcome + "\n" + state).Trim();
        }

        _cardState!.Text = state;
        if (prayer is { } prayed)
        {
            _cardState.Text = prayed ? Loc.T("이곳에서 기도를 올렸다.") : Loc.T("이곳에서 말없이 고인을 기렸다.");
        }

        if (tended)
        {
            string care = Loc.T("추모비를 닦았다.");
            _cardState.Text = prayer is null ? care : _cardState.Text + "\n" + care;
        }

        string? why = hasMemorialChoice && !CanOpenAgeMemorial(world, hero, site.Id) ? world.MemorialRiteObstacle(hero, site.Id)
            : readInscription ? null : world.ExploreObstacle(hero, site.Id);
        bool waiting = _run.IsWaitingForSiteTide(site.Id);
        bool canWait = why is "tide" or "flood";
        int? risk = delving && why is null ? world.NextDelveWoundRisk(hero, site.Id) : null;
        bool lastWound = risk is > 0 && explorer.DelveWounds + 1 >= Explorer.MaxWounds;
        _cardWhy!.Text = readingLore ? string.Empty : why is not null ? ExploreText.Obstacle(why)
            : risk is int chance
                ? lastWound ? Loc.F("부상 위험 {0}%, 다치면 탐험 종료", chance) : Loc.F("다음 방의 부상 위험 {0}%", chance)
                : string.Empty;
        _cardPress!.Text = canHonor ? Loc.T("고인을 기린다 (1)")
            : waiting ? Loc.T("기다림 중단 (1)")
            : why == "flood" ? Loc.T("밀물까지 기다린다 (1)") : canWait ? Loc.T("썰물까지 기다린다 (1)")
            : delving ? Loc.T("더 깊이 (1)") : kind.Id == CampaignWorld.AgeInscriptionKind ? Loc.T("비문을 읽는다 (1)")
            : rooms == 0 ? Loc.T("둘러본다 (1)") : Loc.T("들어간다 (1)");
        _cardPress.Visible = !readingLore && (!readInscription || hasMemorialChoice);
        _cardPress.Disabled = why is not null && !canWait && !waiting;
        _cardPress.TooltipText = lastWound ? Loc.T("쓰러지면 주운 물건과 은의 절반을 잃는다.") : string.Empty;
        int? surveyed = risk is > 0 ? world.NextDelveWoundRisk(hero, site.Id, survey: true) : null;
        _cardSurvey!.Visible = surveyed is int reduced && reduced < risk;
        if (_cardSurvey.Visible && surveyed is int safeRisk)
        {
            _cardSurvey.Text = Loc.F("정찰, 식량 1, {0}%", safeRisk);
            _cardSurvey.Disabled = !world.CanSurveyDelve(hero, site.Id);
            _cardSurvey.TooltipText = Loc.T("식량 1을 써서 다음 방을 살핀 뒤 전진한다.");
        }
        LocalizedText? passage = why is null && delving ? world.DelveSidePassage(hero, site.Id) : null;
        _cardDetour!.Visible = passage is not null;
        _cardDetourTradeoff!.Visible = _cardDetour.Visible;
        if (passage is { } sidePassage)
        {
            _cardDetour.Text = Loc.F("{0} 우회 (3), 식량 {1}", sidePassage.Local(), CampaignWorld.DelveDetourRations);
            _cardDetour.Disabled = !world.CanDetourDelve(hero, site.Id);
            _cardDetour.TooltipText = _cardDetour.Disabled
                ? Loc.T("우회할 식량이 부족하다.")
                : Loc.T("부상 위험 없이 다음 방을 지나친다. 그 방의 전리품은 포기한다.");
        }
        _cardLeave!.Visible = delving;
        if (passageOpen)
        {
            HideCavePreview();
            PresentPassage(site, kind.Category, explorer, rooms, risk);
            return;
        }
        LeavePassage();
        bool entranceFlooded = !delving && siteTide == "low" && !world.IsLowTide(world.Tick);
        UpdateCavePreview(hero, site, kind.Id.Name, delving ? explorer.DelveRoom : 0, world.IsEmptied(site), entranceFlooded);
        RefitSiteCard(cave: _cavePreview is { Visible: true });
    }

    // ---------------------------------------------------------------- drawing

    public override void _Draw()
    {
        if (!Active || _run is null || InPassage)
        {
            return;
        }

        UpdateCaptionClockBounds();

        if (_way >= 0)
        {
            DrawWay();
            DrawDepartureAction();
            return;
        }

        _landmarkLabels.Clear();
        _regionalPlaques.Clear();
        Vector2 o = -_camera;
        if (!SpatialActive)
        {
            DrawFlatField(o);
            DrawFlatTownGroundLights(o);
            if (OnGateMarch) DrawGatePath();
            else DrawFlatRoadRibbon(o);
        }

        if (!OnGateMarch && !_voyage.HasValue) DrawExitMarkers(o);
        if (!PotSongPlaying) DrawMoonTrail(o);
        var order = _drawOrder;
        order.Clear();
        OrderFlatDecorations(order, o);
        OrderFlatWorkBundle(order);
        OrderMoonFox(order);
        OrderRally(order);
        OrderTraveller(order);
        if (!SpatialActive) StageMarketBearer(null, Colors.White, order);
        if (_marketBody.HasArea()) _regionalPlaques.Add(_marketBody);
        OrderSearchParty(order);
        OrderTownLights(order);
        OrderColumn(order);
        if (!SpatialActive) StageGateGuests(null, Colors.White, order);
        OrderFlatRack(order);
        OrderFlatGateGuide(order);
        OrderFlatCarpTrail(order);

        foreach ((Vector2 feet, string name) in _townPieces)
        {
            if (!SpatialActive)
            {
                Vector2 f = feet;
                string n = name;
                order.Add((f.Y, () => DrawTownPiece(n, f + o)));
            }
        }

        if (!SpatialActive)
        {
            foreach (Vector2 bridge in _bridges)
            {
                Vector2 b = bridge;
                order.Add((b.Y - 20, () => DrawSitePiece("bridge", b + o + new Vector2(0, 11), Colors.White)));
            }
        }

        foreach (FieldSite site in _sites)
        {
            Vector2 feet = site.Feet + o;
            if (SpatialActive && !_spatial!.TryProjectFieldGround(site.Feet, out feet))
            {
                continue;
            }
            order.Add((SpatialActive ? feet.Y : site.Feet.Y, () => DrawSite(site, feet)));
        }

        if (!SpatialActive && _huntPlace is { } hunt)
        {
            order.Add((FieldDepth(hunt), () => DrawFlatHunt(hunt, o)));
        }

        Character? hero = _run.Hero;
        if (hero is not null && !(_sea && SpatialActive))
        {
            // Match the spatial view: the party travels aboard, not in a walking trail on the water.
            if (!_sea) OrderFieldCompany(order, o, hero);

            var commander = FieldCommanderPose;
            (bool faceLeft, bool faceRear) = (_faceLeft, _faceRear);
            if (ReturningOrder && !SpatialActive)
            {
                var previous = _flatFollowerFacings[0];
                if (previous.Person == hero.Id && previous.Facing is { } facing)
                    (faceLeft, faceRear) = facing;
                (faceLeft, faceRear) = ProjectedSpriteFacing.Resolve(commander.Heading.X, commander.Heading.Y,
                    faceLeft, faceRear);
                _flatFollowerFacings[0] = (hero.Id, (faceLeft, faceRear));
            }
            order.Add((FieldDepth(commander.Feet) + 0.1f, () =>
            {
                if (_sea)
                {
                    Vector2 hull = FieldPoint(_hero, o) + new Vector2(0, 8);
                    if (_boatWakeStrength > 0f)
                    {
                        DrawBoatWake(hull);
                    }
                    DrawSitePiece("boat", hull, Colors.White);
                }

                DrawPerson(hero.Culture, FieldPoint(commander.Feet, o), faceLeft, commander.Walked,
                    commander.Moving, ring: true, person: hero, rear: faceRear);
            }));
        }

        order.Sort((a, b) => a.Y.CompareTo(b.Y));
        foreach ((float _, Action draw) in order)
        {
            draw();
        }
        order.Clear();

        if (!_followingSwallow && !_walkingWithGuide && !_followingCarp && !_onTownRoad && _walkTo is { } target && hero is { TravelTo: < 0 })
        {
            if (ApproachingSeasonBar) DrawSeasonStop(FieldPoint(target, o), 5f);
            else
            {
                float pulse = 3f + Mathf.Sin(_time * 6f);
                DrawArc(FieldPoint(target, o), pulse + 2, 0, Mathf.Tau, 12, new Color(1f, 0.9f, 0.5f, 0.7f), 1f);
            }
        }

        if (!SpatialActive) DrawJourneyWing(o);
        DrawNight(o);
        if (_voyage.HasValue) return;
        if (OnGateMarch)
        {
            DrawDepartureAction();
            return;
        }
        DrawFlatCache(o);
        DrawWaySwallow(o);
        DrawTraderCliff();
        DrawFoxOffer();
        DrawMusterRoute();
        DrawStandardOrders();
        // Reserve the visible walkers before placing their clickable invitations.
        if (!_postcardFrame && AcceptsWorldInput && _postedSortie == null && (_surveyRoads || CanMeetCart))
            ReserveRoadActions();
        DrawRally();
        DrawTraveller();
        DrawDepartureAction();
        PaintCrossroads();
        DrawExitTags(o);
        DrawRackSign();
        DrawGuideGreeting();
        DrawTrailLabel();
        DrawLandmarkLabels();
        ShowTownRoof();
        if (_archive != null)
        {
            DrawArchive(o);
            return;
        }
        if (!PotSongPlaying && _sealScene == null) DrawMoonWords();
        DrawVein(o);
        if (_sealScene == null && _sealSale == null) DrawGrain(o);
        DrawSeal(o);
        DrawArchive(o);
    }

    private void DrawFlatField(Vector2 offset)
    {
        var field = new Rect2(offset, new Vector2(FieldWidth, FieldHeight));
        if (_sea)
        {
            DrawOpenSea(field);
            return;
        }
        if (FlatGroundTile() is { } tile)
        {
            DrawTextureRect(tile, field, tile: true);
        }
        else
        {
            DrawRect(field, new Color("#6a9450"));
        }

        DrawWater(offset);
        DrawRoads(offset);
        DrawFlatMemorial(offset);
    }

    private bool InView(Vector2 p, float margin)
    {
        if (SpatialActive)
        {
            return _spatial!.IsFieldPointInView(p, margin);
        }

        Vector2 screen = p - _camera;
        return screen.X > -margin && screen.X < Width + margin && screen.Y > -margin && screen.Y < Height + margin * 2;
    }

    private sealed record FlatBay(ArrayMesh Sand, ArrayMesh Water);
    private FlatBay?[]? _flatBays;

    private void DrawWater(Vector2 o)
    {
        var view = new Rect2(-o, new Vector2(Width, Height)).Grow(1f);
        // A wave extends four pixels from its centre and can drift three more.
        var waveView = view.Grow(7f);
        _flatBays ??= new FlatBay?[_seas.Count];
        for (int bay = 0; bay < _seas.Count; bay++)
        {
            (Vector2 centre, Vector2 radii) = _seas[bay];
            Vector2 shore = radii + new Vector2(10f, 10f);
            if (!view.Intersects(new Rect2(centre - shore, shore * 2f)))
            {
                continue;
            }

            FlatBay fill = _flatBays[bay] ??= new FlatBay(
                BakeShoreFill(EllipseOutline, Vector2.Zero, shore, texture: null),
                BakeShoreFill(EllipseOutline, Vector2.Zero, radii, texture: null));
            var transform = new Transform2D(0f, centre + o);
            DrawMesh(fill.Sand, texture: null, transform: transform, modulate: Sand);
            DrawMesh(fill.Water, texture: null, transform: transform, modulate: WaterColor);
            for (int i = 0; i < 16; i++)
            {
                float a = i / 16f * Mathf.Tau + _time * 0.05f;
                Vector2 at = centre + new Vector2(Mathf.Cos(a) * radii.X * 0.8f, Mathf.Sin(a) * radii.Y * 0.8f);
                if (!waveView.HasPoint(at))
                {
                    continue;
                }

                float wave = Mathf.Sin(_time * 1.5f + i) * 3f;
                DrawLine(at + o + new Vector2(-4 + wave, 0), at + o + new Vector2(4 + wave, 0), WaterHi, 1f);
            }
        }

        if (_river)
        {
            DrawRegionRiver(o);
        }
    }

    private void DrawEllipse(Vector2 centre, Vector2 radii, Color color)
    {
        for (int i = 0; i < _ellipsePoints.Length; i++)
        {
            _ellipsePoints[i] = centre + EllipseOutline[i] * radii;
        }

        DrawColoredPolygon(_ellipsePoints, color);
    }

    private static Vector2[] EllipseDirections(int steps)
    {
        var outline = new Vector2[steps];
        for (int i = 0; i < steps; i++)
        {
            outline[i] = Vector2.FromAngle(i / (float)steps * Mathf.Tau);
        }
        return outline;
    }

    private void DrawRoads(Vector2 o)
    {
        if (_hasTown)
        {
            UpdateDecorationGround();
            Vector2 centre = (_townAt + o).Round() + new Vector2(0, 4);
            var apron = new Vector2(312, 144);
            Color dirt = _decorationGround.Lerp(new Color("#978366"), 0.48f);
            DrawTextureRect(WorldLight.Glow, new Rect2(centre - apron / 2f, apron), false, new Color(dirt, 0.37f));
        }

        for (int r = 0; r < _roads.Count; r++)
        {
            bool highway = _roadIsHighway[r];
            DrawRoadSurface(RegionalRoadPath(r), o, highway ? 10f : 6f, highway ? 0.94f : 0.86f, highway);
        }
    }

    private StyleBoxFlat? _fieldTagSurface;
    private StyleBoxFlat? _exitTagSurface;
    private StyleBoxFlat? _nearExitTagSurface;
    private sealed record FieldCaption(string Text, string Language, TextLine Line, Vector2 Size);

    private void DrawExitMarkers(Vector2 o)
    {
        _drawnMoorings.Clear();
        foreach (Exit exit in _exits)
        {
            if (!ExitInView(exit))
            {
                continue;
            }
            Vector2 at = FieldPoint(exit.Point, o);
            if (_sea)
            {
                _drawnMoorings.Add((exit, at, SpatialActive ? _spatial!.MooringTop(exit.Point, exit == _returnMooring) : at));
                bool focused = exit == _nearExit || exit == _pointedMooring || exit == _chosenMooring;
                if (focused || !SpatialActive)
                {
                    Color tint = focused || exit == _returnMooring ? UiPalette.GoldHi : UiPalette.Cream;
                    DrawArc(at, focused ? 10f : 6f, 0f, Mathf.Tau, 16, tint, 1f);
                }
            }
            else if (!SpatialActive || !_spatialExitRegions.Contains(exit.Region))
            {
                DrawSitePiece(exit.ToSea ? "boat" : "milestone", exit.ToSea ? at + new Vector2(0f, 6f) : at, Colors.White);
            }
        }
    }

    private void DrawExitTags(Vector2 offset)
    {
        _drawnExitTags.Clear();
        if (_postcardFrame)
        {
            return;
        }

        if (!SpatialActive) StageSeasonBars(null, offset);
        Transform2D local = GetGlobalTransformWithCanvas().AffineInverse();
        Rect2 clock = _captionClockBounds;
        Rect2 notice = ExitTagObstacle(_fieldNotice, local);
        float top = (OnWay ? WayHeaderHeight : FieldHeaderHeight) + 2f;
        _exitTagCandidates.Clear();
        foreach (Exit exit in _exits)
        {
            // The action already names the road. A second clickable badge can
            // hide the traveller when the meal offer moves the prompt aside.
            if (exit == _nearExit && _foxPost == exit && _fieldActionCaption is { Visible: true }) continue;
            if (_sea && exit == _nearExit && _fieldActionCaption is { Visible: true }) continue;
            if (_surveyRoads && SignFor(exit) is { } sign && sign.Bounds.HasArea()) continue;
            if (ExitInView(exit))
            {
                float priority = _sea ? MooringPriority(exit) : exit == _nearExit ? -1f : exit.Point.DistanceSquaredTo(_hero);
                _exitTagCandidates.Add((exit, priority));
            }
        }
        _exitTagCandidates.Sort(static (a, b) =>
        {
            int order = a.Priority.CompareTo(b.Priority);
            return order != 0 ? order : a.Exit.Region.CompareTo(b.Exit.Region);
        });

        foreach (var candidate in _exitTagCandidates)
        {
            if (_sea && _drawnExitTags.Count >= 4) break;
            Exit exit = candidate.Exit;
            bool seasonClosed = SeasonClosed(exit);
            Rect2 anchor = ExitTag(exit, FieldPoint(exit.Point, offset), seasonClosed);
            if (!PlaceExitTag(anchor, top, clock, notice, out Rect2 bounds, exit))
            {
                continue;
            }

            bool near = exit == _nearExit || _sea && (exit == _returnMooring || exit == _pointedMooring || exit == _chosenMooring);
            StyleBoxFlat surface = near
                ? (_nearExitTagSurface ??= UiTheme.Flat(UiTheme.SurfaceRaised, new Color(UiPalette.Gold, 0.44f), UiTheme.RadiusSmall))
                : (_exitTagSurface ??= UiTheme.Flat(UiTheme.Surface, UiTheme.HairlineStrong, UiTheme.RadiusSmall));
            Color tint = seasonClosed ? UiPalette.Muted : near ? UiPalette.GoldHi : UiPalette.Cream;
            DrawFieldTag(exit.Caption!, bounds, tint, surface);
            _drawnExitTags.Add((exit, bounds));
        }
    }

    private bool PlaceExitTag(Rect2 anchor, float top, Rect2 clock, Rect2 notice, out Rect2 bounds, Exit? exit = null)
    {
        Vector2 feet = FieldPoint(_hero, -_camera);
        if (_sea && exit != null)
            return PlaceMooringTag(exit, anchor.Size, top, new(feet - new Vector2(26, 38), new Vector2(52, 53)),
                clock, notice, out bounds);
        Rect2 traveller = new(feet - new Vector2(11, 25), new Vector2(22, 31));
        // A single-line destination can stand in for a fare board at a crowded gate.
        Rect2 invitation = !OnWay && _travellerHint.HasArea() ? _travellerHint.Grow(3f) : default;
        Rect2 fox = _foxFeet is { } at
            ? new Rect2(FieldPoint(at, -_camera) - new Vector2(24, 28), new Vector2(48, 32)) : default;
        float step = Mathf.Ceil(anchor.Size.Y + 3f);
        // A column can occupy all seven rows along the road. Try the
        // verges before losing the exit, keeping the drawn and hit boxes
        // together. Never displace a mooring or a trail marker this way.
        int attempts = exit != null && ProtectRoadLabels ? 13 : 7;
        for (int attempt = 0; attempt < attempts; attempt++)
        {
            int band = attempt < 7 ? attempt : (attempt - 7) / 2;
            int row = (band + 1) / 2 * (band % 2 == 0 ? -1 : 1);
            float side = attempt < 7 ? 0f : (attempt % 2 == 0 ? 1f : -1f) * (anchor.Size.X * .5f + 26f);
            bounds = new Rect2(anchor.Position + new Vector2(side, row * step), anchor.Size);
            if (side != 0f && (bounds.Position.X < 4f || bounds.End.X > Width - 4f)) continue;
            if (bounds.Position.Y >= top && bounds.End.Y <= Height - 14f
                && !traveller.Intersects(bounds) && !invitation.Intersects(bounds)
                && (!fox.HasArea() || !fox.Intersects(bounds))
                && (!_marketBody.HasArea() || !_marketBody.Intersects(bounds))
                && !FieldActionOverlaps(bounds) && !ExitTagCrowded(bounds) && !SwallowOverlaps(bounds)
                && (!ProtectRoadLabels || !LandmarkLabelCrowded(bounds))
                && (!clock.HasArea() || !bounds.Intersects(clock))
                && (!notice.HasArea() || !bounds.Intersects(notice)))
            {
                return true;
            }
        }

        bounds = default;
        return false;
    }

    private static Rect2 ExitTagObstacle(Control? obstacle, Transform2D local)
    {
        if (obstacle is null || !obstacle.IsVisibleInTree())
        {
            return default;
        }

        Transform2D transform = local * obstacle.GetGlobalTransformWithCanvas();
        Vector2 origin = transform * Vector2.Zero;
        return new Rect2(origin, transform * obstacle.Size - origin).Grow(3f);
    }

    private bool ExitTagCrowded(Rect2 bounds)
    {
        Rect2 padded = bounds.Grow(3f);
        foreach (var drawn in _drawnExitTags)
        {
            if (padded.Intersects(drawn.Bounds))
            {
                return true;
            }
        }
        return false;
    }

    private Exit? ExitAtTag(Vector2 pointer)
    {
        if (_postcardFrame)
        {
            return null;
        }
        // Use the displayed frame so a suppressed sign never intercepts a click.
        foreach (var drawn in _drawnExitTags)
        {
            if (drawn.Bounds.HasPoint(pointer) && !FieldActionOverlaps(drawn.Bounds))
            {
                return drawn.Exit;
            }
        }
        return PickMooring(pointer);
    }


    private bool ExitInView(Exit exit) => !SpatialActive || InView(exit.Point, 12f);

    private Rect2 ExitTag(Exit exit, Vector2 at, bool seasonClosed)
    {
        string language = Loc.Language;
        string name = _run!.RegionName(exit.Region);
        if (_sea)
        {
            if (exit == _returnMooring)
                name = exit.ToSea ? Loc.F("{0} 복귀", name) : Loc.F("{0} 귀항", name);
        }
        else if (seasonClosed)
        {
            name = Loc.F("{0} (계절길 닫힘)", name);
        }
        else if (!OnWay && ExitTerrain(_run.World, exit) is { Tidal: true })
        {
            name = Loc.F("{0} (해안길)", name);
        }
        else if (!OnWay && IsSailingExit(_run.World, exit))
        {
            name = Loc.F("{0} (배편)", name);
        }
        else if (!OnWay && _run.World.SeasonalCrossingSeason(_region, exit.Region) is not null)
        {
            name = _run.World.IsIceRoad(_region, exit.Region)
                ? Loc.F("{0} (얼음길)", name) : Loc.F("{0} (계절 여울)", name);
        }
        if (exit.Caption is not { } caption || caption.Language != language || caption.Text != name)
        {
            exit.Caption?.Line.Dispose();
            exit.Caption = caption = ShapeFieldCaption(name, language, PixelFont.Title, UiTheme.JourneyWaymarkSize);
        }
        return FieldTagBounds(caption, at - new Vector2(0f, 22f));
    }

    private static FieldCaption ShapeFieldCaption(string name, string language, Font font, int fontSize)
    {
        var line = new TextLine();
        line.AddString(name, font, fontSize, language);
        line.Width = Mathf.Min(Mathf.Ceil(line.GetLineWidth()), UiTheme.JourneyTagTextWidth);
        line.TextOverrunBehavior = TextServer.OverrunBehavior.TrimEllipsis;
        return new FieldCaption(name, language, line, new Vector2(line.Width, line.GetSize().Y));
    }

    private Rect2 FieldTagBounds(FieldCaption caption, Vector2 bottom)
    {
        var size = new Vector2(caption.Size.X + UiTheme.Space4, Mathf.Max(15f, caption.Size.Y + UiTheme.Space2)) / Scale;
        float headerBottom = (_way >= 0 ? WayHeaderHeight : FieldHeaderHeight) + 2f;
        float x = Mathf.Clamp(bottom.X - size.X / 2f, 4f, Width - size.X - 4f);
        float y = Mathf.Clamp(bottom.Y - size.Y, headerBottom, Height - size.Y - 14f);
        return MoveCaptionBelowClock(new Rect2(new Vector2(x, y), size));
    }

    private void UpdateCaptionClockBounds() =>
        _captionClockBounds = _postcardFrame ? default : CaptionClock?.CaptionBoundsIn(this) ?? default;

    private Rect2 MoveCaptionBelowClock(Rect2 bounds)
    {
        if (_captionClockBounds.HasArea() && bounds.Intersects(_captionClockBounds))
        {
            bounds.Position = new Vector2(bounds.Position.X,
                Mathf.Min(_captionClockBounds.End.Y + 1f, Height - bounds.Size.Y - 14f));
        }
        bounds.Position = (bounds.Position * Scale).Round() / Scale;
        return bounds;
    }

    private void DrawFieldTag(FieldCaption caption, Rect2 bounds, Color tint, StyleBoxFlat? surface = null)
    {
        if (_way < 0)
        {
            _regionalPlaques.Add(bounds.Grow(3f));
        }

        surface ??= _fieldTagSurface ??= UiTheme.Flat(new Color(UiTheme.Surface, 0.77f), UiTheme.Hairline, UiTheme.RadiusSmall);
        // Keep the plaque and glyphs at UI scale while their anchor follows the world camera.
        Vector2 size = bounds.Size * Scale;
        DrawSetTransform(bounds.Position, 0f, Vector2.One / Scale);
        DrawStyleBox(surface, new Rect2(Vector2.Zero, size));
        var inset = new Vector2(UiTheme.Space2, (size.Y - caption.Size.Y) * 0.5f);
        caption.Line.Draw(GetCanvasItem(), inset, tint, 2f);
        DrawSetTransform(Vector2.Zero);
    }

    private void DrawSite(FieldSite site, Vector2 feet)
    {
        Explorer? explorer = _run!.Explorer;
        SiteKnowledge known = explorer?.Sites[site.Id] ?? SiteKnowledge.Unknown;
        if (Peek && known < SiteKnowledge.Found)
        {
            known = SiteKnowledge.Found;
        }

        if (known == SiteKnowledge.Unknown)
        {
            if (explorer is not null && explorer.Guided(_run.World.Day))
            {
                float glint = 0.4f + 0.4f * Mathf.Sin(_time * 3f + site.Id);
                DrawCircle(feet - new Vector2(0, 6), 2f, new Color(1f, 0.95f, 0.6f, glint));
            }

            return;
        }

        if (known == SiteKnowledge.Rumoured)
        {
            float bob = Mathf.Sin(_time * 2f + site.Id) * 2f;
            DrawArc(feet - new Vector2(0, 8), 12f, 0, Mathf.Tau, 20, new Color(1f, 0.9f, 0.6f, 0.45f), 1f);
            DrawString(PixelFont.Bold, feet + new Vector2(-4, -4 + bob), "?", HorizontalAlignment.Left, -1, PixelFont.LargeSize + 4, UiPalette.GoldHi);
            return;
        }

        Site data = _run.World.Sites[site.Id];
        bool emptied = _run.World.IsEmptied(data) || (known == SiteKnowledge.Visited && _run.World.RoomsOf(data) == 0);
        if (!SpatialActive || !_spatialLandmarkBounds.ContainsKey(site.Id))
        {
            Color tint = emptied ? new Color(0.72f, 0.72f, 0.72f) : Colors.White;
            if (site.OldTower && _oldTowerSprite is { } tower)
            {
                Texture2D local = GroundedDecoration(tower);
                DrawDecorationContact(feet, site.Hit.Size.X);
                DrawTexture(local, (feet - new Vector2(tower.GetWidth() * 0.5f, tower.GetHeight())).Round(), tint);
            }
            else
            {
                DrawSitePiece(site.Piece, feet, tint, contactShadow: true);
            }
        }
        if (site.Piece is "shard" or "wonder" && !emptied)
        {
            float pulse = 0.25f + 0.15f * Mathf.Sin(_time * 2.5f + site.Id);
            Vector2 light = feet - new Vector2(0f, site.Hit.Size.Y * 0.6f);
            DrawTextureRect(WorldLight.Glow, new Rect2(light - new Vector2(13f, 13f), new Vector2(26f, 26f)),
                false, new Color(0.6f, 0.85f, 1f, pulse * 0.58f));
        }

        if (!SpatialActive && explorer?.DelveSite == site.Id)
        {
            DrawSitePiece("campfire", feet + new Vector2(site.Hit.Size.X / 2 + 4, 0), Colors.White);
        }

        bool hasPrompt = site == _nearSite && _fieldActionCaption is { Visible: true };
        if (!_postcardFrame && _cardSite != site && _vein?.Altar != site && !hasPrompt && site.Feet.DistanceSquaredTo(_hero) < 90f * 90f)
        {
            string name = ExploreText.SiteName(_run.World, data);
            string language = Loc.Language;
            if (site.Caption is not { } caption || caption.Language != language || caption.Text != name)
            {
                site.Caption?.Line.Dispose();
                site.Caption = caption = ShapeFieldCaption(name, language, PixelFont.Bold, UiTheme.JourneyLandmarkSize);
            }
            Rect2 bounds = FieldTagBounds(caption, feet - new Vector2(0f, site.Hit.Size.Y + 4f));
            StageLandmarkLabel(site, feet, caption, bounds, emptied);
        }
    }

    private void DrawSitePiece(string name, Vector2 feet, Color tint, bool contactShadow = false)
    {
        if (_art is null || !_art.Has(name))
        {
            if (contactShadow)
            {
                DrawDecorationContact(feet, 12f);
            }
            DrawRect(new Rect2(feet.X - 6, feet.Y - 12, 12, 12), tint);
            return;
        }

        TownPiece piece = _art.Get(name);
        Vector2 size = piece.Source.Size;
        Texture2D sheet = name is "campfire" or "shard" or "wonder" ? _art.Sheet : GroundedDecoration(_art.Sheet);
        if (contactShadow)
        {
            DrawDecorationContact(feet, size.X);
        }
        DrawTextureRectRegion(sheet, new Rect2(new Vector2(Mathf.Round(feet.X - size.X / 2), Mathf.Round(feet.Y - piece.Feet)), size), piece.Source, tint);
    }

    // The march already owns _hero at the gate. Keep the sprite, contact and
    // selection ring together on the return path even while the clock is paused.
    private (Vector2 Feet, Vector2 Heading, float Walked, bool Moving) FieldCommanderPose => ReturningOrder
        ? (ReturnFoot, ReturnHeading, ReturnWalked, !UiFx.Still)
        : (_hero, _fieldHeading, _walked, _moving);

    private void DrawPerson(ContentId culture, Vector2 feet, bool faceLeft, float walked, bool moving, bool ring = false, Character? person = null, bool? rear = null)
    {
        // Staged walkers already have depth-tested soles and a compass.
        // Keep the bound traveller's half mark clear of the cord.
        bool staged = SpatialActive && !_sea && person is not null && _stagedFieldActors.Contains(person.Id);
        if (staged && !(ring && HasCaptiveCord(person))) return;
        if (!staged) WorldContactShadow.Draw(this, feet, PersonScale);
        if (ring)
        {
            // In the spatial pass the back of the ring would run across the bound wrists.
            if (ApproachingSeasonBar && !HasCaptiveCord(person)) DrawSeasonStop(feet - Vector2.Down, 7f);
            else DrawArc(feet - Vector2.Down, 7f, 0, HasCaptiveCord(person) ? Mathf.Pi : Mathf.Tau, 16, new Color("#f2c23a"), 1f);
        }

        if (staged) return;

        var (sheet, src) = FieldPersonArt(_run!.World, culture, person, walked, moving, rear);
        if (sheet is null || _sprites is null)
        {
            DrawRect(new Rect2(feet + new Vector2(-4f, -16f) * PersonScale, new Vector2(8f, 16f) * PersonScale), UiPalette.Cream);
            return;
        }

        if (SpatialActive && !_sea && person is not null)
        {
            return;
        }

        Rect2 dest = PersonDestination(feet);
        if (faceLeft)
        {
            src = MirrorFrame.Horizontal(src);
        }

        DrawTextureRectRegion(sheet, dest, src);
    }

    private (ImageTexture? Sheet, Rect2 Source) FieldPersonArt(CampaignWorld world, ContentId culture,
        Character? person, float walked, bool moving, bool? rear = null)
    {
        if (_sprites is null)
        {
            return (null, default);
        }

        bool facingRear = (rear ?? _faceRear) && !_sea;
        if (!_sea && person != null && (person == _stranded?.Person
            || person.Post == CharacterPost.Companion && person.Follows == _run?.HeroId))
        {
            // Match the folk look and palette used by TownView.AddNamedResident.
            var companion = NamedWalkerArt(person, facingRear, walked, moving && !UiFx.Still);
            if (companion.Sheet != null || person == _stranded?.Person) return companion;
        }
        ImageTexture? directional = person is not null
            ? _sprites.ForCampaignCommander(world, culture, person, facingRear) : null;
        ImageTexture? sheet = directional ?? (person is not null ? _sprites.Commanders.Of(world, person) : null)
            ?? _sprites.ForGeneral(culture);
        bool walking = FieldStepCadence.IsWalking(moving, _sea);
        int frame = walking ? UnitSprites.WalkFrame(walked, directional is not null) : 0;
        Rect2 source = _sprites.CommanderFrameRect(frame, sheet, world, person);
        var art = !walking && person is not null
            ? _sprites.Commanders.TravellerIdle(sheet, source, _time, person.Id)
            : (Sheet: sheet, Source: source);
        if (HasCaptiveCord(person))
        {
            art.Sheet = WithCaptiveCord(art.Sheet);
        }
        else if (!_sea && person is not null)
        {
            art.Sheet = _sprites.Commanders.WithStowedTravelSword(world, person, facingRear, directional, art.Sheet);
        }
        return art;
    }

    private float FieldHour => FieldClock(_run!.World).Hour;

    private void DrawNight(Vector2 o)
    {
        // The opening, road and street already share outdoor moonlight
        // and lamps. A second canvas wash made the road darker as soon
        // as the story closed, and old 2D lanterns lit empty ground.
        if (SpatialActive) return;
        ref readonly var clock = ref FieldClock(_run!.World);
        float hour = clock.Hour;
        Color tint = clock.Tint;
        float dark = 1f - (tint.R + tint.G + tint.B) / 3f;
        if (dark > 0.05f)
        {
            float overlay = Mathf.Min(0.55f, dark * 0.90f);
            DrawRect(new Rect2(0, 0, Width, Height), new Color(0.06f, 0.07f, 0.2f, overlay));
        }

        if (Daylight.IsNight(hour))
        {
            foreach ((Vector2 feet, string name) in _townPieces)
            {
                if (DrawFlatTownLights(name, feet + o))
                {
                    continue;
                }

                if (name is "tavern" or "gate" or "office" or "temple")
                {
                    float pulse = 1f + 0.08f * Mathf.Sin(_time * 3f + feet.X);
                    DrawFieldGlow(FieldPoint(feet, o) - new Vector2(0, 10), 23f * pulse, new Color(1f, 0.78f, 0.45f, 0.35f));
                }
            }

            foreach (FieldSite site in _sites)
            {
                if (_run?.Explorer?.DelveSite == site.Id)
                {
                    DrawFieldGlow(FieldPoint(site.Feet, o) + new Vector2(site.Hit.Size.X / 2 + 4, -4), 20f, new Color(1f, 0.6f, 0.3f, 0.4f));
                }
            }
        }
    }

    private void DrawFieldGlow(Vector2 origin, float radius, Color tint) =>
        DrawFieldLight(origin, new Vector2(radius * 2f, radius * 2f), tint);

    private void DrawFieldLight(Vector2 origin, Vector2 size, Color tint)
    {
        var bounds = new Rect2(origin.Round() - size / 2f, size);
        if (bounds.Intersects(new Rect2(0f, 0f, Width, Height)))
        {
            DrawTextureRect(WorldLight.Glow, bounds, false, tint);
        }
    }

    /// <summary>A road off the edge of the country to a neighbouring region.</summary>
    private sealed class Exit
    {
        public Exit(int region, Vector2 point, bool toSea, bool road)
        {
            Region = region;
            Point = point;
            ToSea = toSea;
            Road = road;
        }

        public int Region { get; }

        public Vector2 Point { get; set; }

        public Vector2? Roost { get; set; }

        public TownSpatialView.Landing? Landing { get; set; }

        public bool ToSea { get; }

        public bool Road { get; }

        public FieldCaption? Caption { get; set; }
    }

    /// <summary>A place of the wide world put down in the country.</summary>
    private sealed class FieldSite
    {
        public FieldSite(int id, Vector2 feet, string piece, Rect2 hit, bool cave, bool cascade, bool oldTower, bool saltMirror)
        {
            Id = id;
            Feet = feet;
            Piece = piece;
            Hit = hit;
            Cave = cave;
            Cascade = cascade;
            OldTower = oldTower;
            SaltMirror = saltMirror;
        }

        public int Id { get; }

        public Vector2 Feet { get; }

        public string Piece { get; }
        public bool Cave { get; }
        public bool Cascade { get; }
        public bool OldTower { get; }
        public bool SaltMirror { get; }
        public FieldCaption? Caption { get; set; }

        public Rect2 Hit { get; }

        public bool Shown(CampaignRun run, bool peek = false) => peek || (run.Explorer is { } explorer && explorer.Sites[Id] >= SiteKnowledge.Rumoured);
    }
}

/// <summary>The wide-world sheet painted by tools/explorepaint/paint.py: ruins, shrines, caves and the small things of a road.</summary>
public sealed class SiteSheet
{
    private const string Root = "res://assets/explore/";
    private readonly Dictionary<string, TownPiece> _pieces;

    private SiteSheet(ImageTexture sheet, Dictionary<string, TownPiece> pieces)
    {
        Sheet = sheet;
        _pieces = pieces;
    }

    public ImageTexture Sheet { get; }

    public bool Has(string name) => _pieces.ContainsKey(name);

    public TownPiece Get(string name) => _pieces.TryGetValue(name, out TownPiece piece) ? piece : new TownPiece(name, new Rect2(0, 0, 0, 0), 0, -1);

    /// <summary>Loads the generated sheet (assets/explore/hf, from tools/higgsfield) when it is there, else the painted one.</summary>
    public static SiteSheet? Load(bool trimTransparentPadding = false) =>
        LoadFrom(Root + "hf/", trimTransparentPadding) ?? LoadFrom(Root, trimTransparentPadding);

    private static SiteSheet? LoadFrom(string root, bool trimTransparentPadding)
    {
        string json = Godot.FileAccess.FileExists(root + "sites.json") ? Godot.FileAccess.GetFileAsString(root + "sites.json") : string.Empty;
        string png = root + "sites.png";
        if (string.IsNullOrEmpty(json) || !Godot.FileAccess.FileExists(png))
        {
            if (root == Root)
            {
                GD.PushError("Site art is missing: run tools/explorepaint/paint.py.");
            }

            return null;
        }

        using JsonDocument document = JsonDocument.Parse(json);
        var image = new Image();
        if (image.LoadPngFromBuffer(Godot.FileAccess.GetFileAsBytes(png)) != Error.Ok)
        {
            return null;
        }

        var pieces = new Dictionary<string, TownPiece>(StringComparer.Ordinal);
        foreach (JsonProperty pair in document.RootElement.GetProperty("pieces").EnumerateObject())
        {
            JsonElement p = pair.Value;
            var source = new Rect2(p.GetProperty("x").GetInt32(), p.GetProperty("y").GetInt32(), p.GetProperty("w").GetInt32(), p.GetProperty("h").GetInt32());
            int feet = p.TryGetProperty("feet", out JsonElement f) && f.ValueKind == JsonValueKind.Number ? f.GetInt32() : (int)source.Size.Y;
            int door = p.TryGetProperty("door", out JsonElement d) && d.ValueKind == JsonValueKind.Number ? d.GetInt32() : (int)source.Size.X / 2;
            if (trimTransparentPadding)
            {
                using Image cell = image.GetRegion(new Rect2I((Vector2I)source.Position, (Vector2I)source.Size));
                Rect2I visible = cell.GetUsedRect();
                source = new Rect2(source.Position + (Vector2)visible.Position, (Vector2)visible.Size);
                feet -= visible.Position.Y;
                door -= visible.Position.X;
            }
            pieces[pair.Name] = new TownPiece(pair.Name, source, feet, door);
        }

        return new SiteSheet(ImageTexture.CreateFromImage(image), pieces);
    }
}
