using System.Linq;
using Godot;
using Hanul.Client.Ui;
using Hanul.Shared.Presentation;
using Hanul.Sim.Campaign;
using Hanul.Sim.Campaign.People;
using Hanul.Sim.Content;

namespace Hanul.Client.Campaign;

/// <summary>
/// The town the hero walks into, drawn from the region's town plan: its streets, lanes and square in the culture's
/// paving, its wall with towers and gates, water and bridges, and every structure on its lot turned the way its door
/// looks, in the culture's own building style. The camera follows the hero over a town larger than the frame; the
/// people who stand in the region and the townsfolk walk the streets and go home at dusk; windows, lanterns and
/// forges glow at night and chimneys smoke. Stepping to a venue's door and pressing E goes inside. Talk to the keeper at
/// the counter for meals and lodging. The town's holder can press B to arrange it (see TownView.Builder.cs). The view sits over the
/// map frame and the map's clock keeps running underneath.
/// </summary>
public partial class TownView : Control
{
    public const int Width = 492;
    public const int Height = 234;
    private const float HeaderHeight = 17f;
    private const int Tile = TownGround.Tile;
    private const float StreetZoom = 1.25f;
    private const float HeroSpeed = 52f;
    private const float NpcSpeed = 16f;
    private const float PersonScale = UnitSprites.PersonDisplayScale;
    private const float TownActorAtlasSize = 40f;
    private const float SpriteSize = TownActorAtlasSize * PersonScale;
    private static readonly Vector2 PersonSpriteOffset = new(0f, 3f - TownActorAtlasSize / 2f);
    private static readonly Color Shadow = new(0f, 0f, 0f, 0.28f);

    private readonly List<Placed> _placed = new();

    // Pole feet of the holder's banners on the gatehouse roofs, the way each flies, and the depth they draw at.
    private readonly record struct GateFlag(Vector2 Foot, bool ToLeft, float FeetY, Vector2? Gate, int Lot = -1);
    private readonly List<GateFlag> _gateFlags = new();
    private readonly Dictionary<Texture2D, Image?> _sheetImages = new();
    private readonly List<Npc> _npcs = new();
    private Npc? _hoverNpc;
    private Placed? _pointedDoor;
    private bool _pointedBoard;
    private CampaignRun? _run;
    private UnitSprites? _sprites;
    private TownSheets? _sheets;
    private static GroundArt? GroundAtlas => GroundArt.Campaign;
    private ImageTexture? _ground;
    private TownPlan? _plan;
    private IReadOnlyList<StructureDef> _defs = Array.Empty<StructureDef>();
    private int[] _occupancy = Array.Empty<int>();
    private bool[] _blocked = Array.Empty<bool>();
    private bool[] _street = Array.Empty<bool>();
    private int[] _streetParents = Array.Empty<int>();
    private readonly Queue<int> _streetFrontier = new();
    private ulong _signature;
    private (int Region, TownPlan Plan, int LotCount, int NextLot, Placed? Room, int Tier, bool CanArrange,
        int NewBuildings, FestivalDef? Festival, bool FestivalEve, string Language)? _townHeaderStamp;
    private double _recheck;
    private int _region = -1;
    private Vector2 _hero;
    private Vector2 _camera;
    private float _zoom = 1f;
    private bool _faceLeft;
    private bool _faceRear;
    private Vector2 _heroHeading = Vector2.Down;
    private (bool Left, bool Rear)? _heroScreenFacing;
    private float _walked;
    private bool _moving;
    private Placed? _atDoor;
    private bool _atGate;
    private readonly List<Vector2> _walkPath = new();
    private Placed? _pendingDoor;
    private bool _meetInstructor;
    private Npc? _pendingNpc;
    private bool _pendingGate;
    private Vector2? _pendingKeeper;
    private bool _pendingBoard;
    private float _stuck;
    private DoorCard? _card, _counterCard;
    private Npc? _nearNpc;
    private Label? _footer;
    private ColorRect? _footerBand;
    private Label? _title;
    private Label? _titleFacts;
    private Control? _townHeader;
    private Panel? _townHeaderPlate;
    private float _time;
    private Random _rng = new(1);
    private TownLayer? _world;
    private TownLayer? _glow;
    private TownSpatialView? _spatial;
    private static Texture2D? _glowTexture;

    /// <summary>Raised with the venue when the hero steps through a door; the scene opens the town screen on it.</summary>
    public event Action<string>? VenueEntered;

    /// <summary>Raised when the hero speaks to someone in the street; the scene opens the people page.</summary>
    public event Action<int>? PersonMet;

    /// <summary>Raised when the hero walks out of town.</summary>
    public event Action? Left;

    public bool Active { get; private set; }
    private bool _arrivalPending;

    public bool InnOpen => _card is { Visible: true } || _counterCard is { Visible: true };

    /// <summary>The card a door opens (office, barracks…); the scene fills it with <see cref="DoorCard.Open"/>.</summary>
    public DoorCard Card => _counterCard is { Visible: true } || (Inside && NearKeeper && CameraView != null)
        ? _counterCard! : _card!;

    public int Region => _region;

    internal Func<bool>? WorldInputBlocked { get; init; }
    private bool AcceptsWorldInput => !RestingInTown && WorldInputBlocked?.Invoke() != true;

    internal bool CanAdjustCamera => AcceptsWorldInput && CameraView is not null && !InnOpen && !Building && _card is not { Visible: true };
    internal TownSpatialView? AdjustableCamera => CanAdjustCamera ? CameraView : null;
    internal static Vector2 CameraZoomLimits => new(0.5f, 2f);
    internal float CameraZoom => _beforeSpeechZoom ?? _zoom;

    internal void ResetViewCamera()
    {
        if (!CanAdjustCamera || CameraView is not { } camera)
        {
            return;
        }
        camera.ResetCamera(fromInput: true);
        if (!Inside)
        {
            ZoomTo(_spatialDetails == null ? 1f : StreetZoom);
        }
    }

    public override void _Ready()
    {
        ZIndex = 2;
        // A rectangular scissor keeps street signs inside the same bounds as
        // the road, without a canvas group and a full-size backbuffer copy.
        Size = new Vector2(Width, Height);
        ClipContents = true;
        MouseFilter = MouseFilterEnum.Ignore;
        bool renderSpatially = TownSpatialView.HasDisplay;
        _world = new TownLayer(PaintWorld) { Visible = !renderSpatially };
        AddChild(_world);
        if (renderSpatially)
        {
            _spatialDetails = new TownLayer(PaintSpatialDetails) { Visible = false };
            AddChild(_spatialDetails);
        }
        _glow = new TownLayer(PaintGlow) { Material = new CanvasItemMaterial { BlendMode = CanvasItemMaterial.BlendModeEnum.Add } };
        AddChild(_glow);
        BuildMood();
        BuildTownActionCaption();
        _townHeader = new Control { Name = "TownHeader", MouseFilter = Control.MouseFilterEnum.Ignore };
        AddChild(_townHeader);
        _townHeaderPlate = Widgets.Panel("map_card", new Vector2(3f, 1f), Vector2.Zero);
        _townHeader.AddChild(_townHeaderPlate);
        _title = MakeTownHeaderLabel(TextStyle.Heading, UiPalette.GoldHi);
        _titleFacts = MakeTownHeaderLabel(TextStyle.Small, UiPalette.CreamLo);
        BuildTownGuide();
        _footerBand = new ColorRect { Position = new Vector2(0, Height - 14), Size = new Vector2(Width, 14), Color = new Color(0.05f, 0.04f, 0.08f, 0.82f), MouseFilter = Control.MouseFilterEnum.Ignore, Visible = false };
        AddChild(_footerBand);
        _footer = Widgets.Text(string.Empty, TextStyle.Small, new Vector2(6, 1), new Vector2(Width - 12, 12), UiPalette.CreamLo);
        _footerBand.AddChild(_footer);
        BuildBuilder();
        _card = new DoorCard { AvailableHeight = Height - 6f };
        AddChild(_card);
        _card.Resized += PlaceStreetCard;
        _card.VisibilityChanged += PlaceStreetCard;
        PlaceStreetCard();
        _counterCard = new DoorCard
        {
            Name = "AtCounter", CardWidth = 232, SelectedHintHeight = 26,
            CounterTop = () => CaptionClock?.CaptionBoundsIn(this).End.Y ?? 0f,
        };
        AddChild(_counterCard);
        _counterCard.VisibilityChanged += ResetKeeperSpeech;
        _counterCard.BlockedPick += ClearInnReply;
        Visible = false;
        TreeExiting += StopTrackingResidents;
        TreeExiting += ReleaseTownSignText;
        TreeExiting += CancelGroundPreparation;
    }

    /// <summary>Lays the town out for the region and puts the hero at its main gate.</summary>
    public void Enter(CampaignRun run, UnitSprites? sprites, int region) => OpenStreet(run, sprites, region, null);

    private void OpenStreet(CampaignRun run, UnitSprites? sprites, int region, SavedLocalStep? resume)
    {
        ClearStreetPreview();
        _settled = null;
        DiscardRoomPreview();
        _openingResidents = null;
        CancelFirstStreet(entering: true);
        _doorExitView = null;
        _loadedStreetTurn = _loadedRoomTurn = 0;
        IncomingGate = null;
        _roadGate = null;
        EndTableWalk();
        _run = run ?? throw new ArgumentNullException(nameof(run));
        var requestedHost = run.WalkToHostStop;
        run.WalkToHostStop = null;
        _sprites = sprites;
        _region = region;
        _rng = StreetRandom(run, region);
        ContentId culture = run.World.RegionData(region).Culture;
        _sheets = TownSheets.For(culture.Name) ?? TownSheets.For("cheonwon");
        LoadAmbience();
        _plan = null;
        if (resume == null) _run?.StopMusterWait();
        _inside = null;
        _musterForNews = null;
        _barracksPost = null;
        _musterAtSill = null;
        _doorApproach = _crossingKey = Vector2.Zero;
        ResetStallQueue();
        _shiftWalk = null;
        _innBreak = null;
        _joinLunch = false;
        _searchShift = null;
        _workVisits.Clear();
        _npcs.Clear();
        _purseHits.Clear();
        _flatRiceCarrier = null;
        _hostLanternFrame = null;
        _warmBowls.Clear();
        ClearWorkGear();
        _doorTargets.Clear();
        DismissWatch();
        ResetRoadTalk();
        Refresh(force: true);
        // On a complete approach the first step lands before the lintel.
        // Leave the usual meeting point and non-guided company spacing intact.
        bool arrival = resume == null && run.WalkThroughGate == region;
        _streetMeeting = null;
        // Speakers with an appointment have already arranged a meeting at the gate.
        if (arrival && run.WalkToVenue == null && (LocalTestimony(run) != null
            || LocalVisit(run) != null || PassGuestHere() != null)) arrival = false;
        ClearSquareGuide();
        // A restored street needs the same walkable gate and picking faces,
        // but only an explicit unfinished walk may resume the approach.
        if (arrival || resume is { FromField: true } && resume.Layout == _signature) _roadGate = _landGate;
        ResolveStreetSurvey();
        _hero = arrival ? RoadLanding(inset: _roadGate.HasValue ? -1 : 1) : CompanyArrival(StartPoint());
        var saved = resume == null ? null : SavedStreetLanding(resume);
        _distanceFromLanding = 0f;
        BeginTownCompany(arrival);
        _faceLeft = false;
        _faceRear = false;
        _heroHeading = _roadGate is { } entrance ? entrance.Inward : Vector2.Down;
        _heroScreenFacing = null;
        _walked = 0;
        _moving = false;
        // A field crossing can run after this view's process turn. If the
        // normal frame hasn't drawn us by the end of the tick, show the
        // starting stone without stepping the walk or any of the residents.
        _arrivalPending = true;
        Callable.From(PresentArrival).CallDeferred();
        Active = true;
        run.VisitingMarketTown = region;
        Visible = true;
        _card!.Visible = false;
        _counterCard!.Visible = false;
        ClearWalk();
        CloseBuilder();
        ZoomTo(_spatialDetails == null ? 1f : StreetZoom);
        _sparks.Clear();
        _moodDay = run.World.Day;
        (_festival, _festivalEve) = FestivalFor(run.World, _region, _moodDay);
        LayGarlands();
        int searcher = run.ReturnedSearcher(region);
        var square = resume is { FromField: true, Scene: SavedLocalScene.Street } && saved != null
            ? resume.Square : null;
        int host = (arrival || square != null) && run.WalkToVenue == null && searcher == -1
            ? run.GateHostAt(region) : -1;
        if (!arrival && square?.Host != host) host = -1;
        var returning = run.RecentHost(region);
        if (searcher >= 0 && returning?.Person == searcher) returning = null;
        Vector2? reserved = returning?.Layout == _signature ? TileCentre(new Vector2I(returning.X, returning.Y)) : null;
        PeopleIntoStreets(returning?.Person ?? host, reserved ?? saved?.Feet, searcher);
        // An arrival call would send the caller after the hero and could
        // disqualify that same person from their saved lunch or shift.
        if (resume != null)
            foreach (Npc npc in _npcs) npc.BringingNews = false;
        RestoreInnLunch(run);
        RestoreShiftWalk(run);
        RefreshHearthNeighbour(run);
        if (resume != null && _hearthNeighbour != null) _hearthNeighbour.BringingNews = false;
        TrackResidents(run);
        AddWatch();
        if (resume == null) MeetLantern(run);
        else if (_tavernDoor is { } inn) FindInnTable(run, inn);
        PrepareFishSupper(run, entering: resume == null);
        bool firstShift = searcher != -1 && !run.OnSearchShift(region, searcher);
        if (searcher != -1)
        {
            if (resume == null || !firstShift) BeginSearchShift(run, searcher);
        }
        else if (resume == null || run.World.RallyAt(region) is { } report
            && (run.ArrivedWatches.GetValueOrDefault(region) == report || run.RecentRiceHandoff(region) != null))
            AssembleWatch(run);
        _deliveryFocusUntil = 0f;
        _rejoining = null;
        ResumeMarketStands(reserved ?? saved?.Feet);
        RefreshDelivery(entering: resume == null);
        // On a later visit only the bearer explicitly picked on this street
        // can resume the escort. Appointments still take precedence.
        if (arrival && _searchShift is { Person: var hand } shift && shift.Key == searcher
            && (firstShift || GateField?.GateDestinationWorker == searcher) && run.WalkToVenue == null
            && run.WalkToContactId == null && run.ReturnToPost == null && TryFollowResident(hand))
            arrival = false;
        // A delivery may already be around the bend on a second visit.
        // Keep the choice at the gate, without overriding appointments.
        if (arrival && run.WalkToVenue == null && run.WalkToContactId == null && run.ReturnToPost == null
            && !LocalDelivery && WatchInvitation() != null) arrival = false;
        if (resume == null && run.ReturningWithWatch is { Won: true } watch && watch.Offer.Town == region
            && WatchReport == watch && WalkWithPorters())
        {
            _heardCall = true;
            JoinWatch();
        }
        // Keep appointments, the returning watch and explicit orders ahead of a
        // tip. Only an ordinary walk to the square can become a personal visit.
        bool visiting = arrival && run.WalkToVenue == null && run.ReturnToPost == null
            && run.WalkToContactId is int contact && WalkToContact(contact);
        // Leave a lone, unhurried arrival within speaking distance of the
        // person who stayed behind. Never interrupt an appointed walk.
        if (arrival && host < 0 && run.WalkToVenue == null && run.ReturnToPost == null && run.WalkToContactId == null
            && WatchSpeaker == null && _lanternWalk == null && _fishVisit == null && _hearthNeighbour == null
            && !IsTownExit(TileOf(_hero)) && WaitingByGate != null) arrival = false;
        if (arrival && !visiting)
        {
            if (run.WalkToVenue is not { } venue || !WalkInFromGate(venue, run.WalkToKeeper))
            {
                if (host >= 0 || run.WalkToVenue != null || run.WalkToContactId != null
                    || run.ReturnToPost != null || !WalkBackToLoad()) WalkToPlaza();
                _askAtGate = _walkingToPlaza && run.WalkToVenue == null && run.ReturnToPost == null
                    && run.WalkToContactId is int sought && run.NewsArrival?.News?.Rumor.Other == sought;
            }
            else if (venue == "barracks" && _pendingDoor?.Venue == venue) _barracksWalk = run.ReturnToPost;
            if (_watchCart is { Resting: true } parked && _walkingToPlaza && _pendingDoor == null)
            {
                PassParkedCart(parked);
                LightStreetWalk();
            }
            if (_walkingToStall) _marketReturn = run.ReturnToPost;
            if (_walkingToStall && run.WalkToVenue == "market" && run.ReturnToPost == null
                && _streetWalk is { Length: > 1 } lane && run.TrackedMarketRoad is { } market && market.To == region)
            {
                MeetMarketBuyer(lane, market.From);
            }
        }
        _returnPost = arrival && run.WalkToVenue == null && run.ReturnToPost is { Sortie: not null } post
            && OpenPost(post) ? post : null;
        if (arrival && !visiting && run.WalkToVenue == null) BeginGateWalk(host);
        if (returning != null && !visiting) ResumeHostTrip(returning, reentering: resume == null);
        RestoreBowlRound(returning);
        RestoreSearchWork(run);
        // A completed search shift is already at work on a later visit.
        // Resume only after the original stop, occupant and dishes passed
        // their checks. Otherwise the outdoor wait expires into a random walk.
        if (_hostTrip is { Walker: var returningWorker } && run.FinishedSearchHand(region, returningWorker.Id)
            && WorkStop(returningWorker) is { } workplace)
            BeginWorkVisit(workplace, returningWorker, resumed: true);
        AnimalsIntoStreets();
        RestoreWorkingHands(resume, saved?.Room);
        if (resume != null && saved is { } landing) RestoreLocalFeet(resume, landing.Feet, landing.Room);
        if (square != null && square.Host == host && saved is { } start && _hero == start.Feet)
            ResumeSquareWalk(square);
        OfferSavedMeeting();
        if (resume is { Scene: SavedLocalScene.Street, FromField: true } && saved is { } restored
            && _hero == restored.Feet && returning is { Venue: null, FirstBowl: null, SecondBowl: null })
            RecogniseSquareHost();
        // A lantern is a request for this particular stop, not permission to
        // summon its resident. Keep the gate walk if their plans have changed.
        if (arrival && !visiting && requestedHost is { Person: >= 0 } && requestedHost == returning
            && run.WalkToVenue == null && run.WalkToContactId == null && run.ReturnToPost == null)
            VisitRestoredHost(requestedHost);
        SetBuilderFooter(string.Empty);
        if (resume == null) GameAudio.Play("open_001", -10f, 150);
    }

    internal void PresentArrival()
    {
        if (!_arrivalPending || !Active || _plan is null) return;
        _arrivalPending = false;
        SettleForNight();
        if (!Inside)
        {
            // The arrival frame precedes UpdateFoodStall. Read this town's
            // real baskets before showing the street, without advancing it.
            RefreshStallStock();
            if (_walkPath.Count > 0) FaceHero(_walkPath[0] - _hero);
            UpdateTownCompany();
            if (!Building && _spatialDetails != null)
                _camera = StreetFocus(0f) - new Vector2(Width, Height) / (2f * _zoom);
        }
        PresentTownFrame(0);
    }

    public void Leave() => LeaveStreet(escape: false);

    private void LeaveStreet(bool escape)
    {
        EndStreetOutside();
        CancelFirstStreet();
        // A visit may have gone straight indoors before the first outdoor
        // frame could finish the geometry handed over by Enter.
        _spatial?.CancelStreetBuild();
        RecordShiftWalk();
        _shiftWalk = null;
        EndTableWalk();
        ResetHallCargo();
        _returnPost = null;
        _arrivalPending = false;
        ReleaseHost();
        _hostTrip = null;
        ResetBowlLine();
        _afterMeeting = null;
        ClearWalk();
        DismissWatch();
        ResetRoadTalk();
        EndFishSupper();
        StopTrackingResidents();
        _lanternWalk = null;
        EndChat();
        _hoverNpc = null;
        Input.SetDefaultCursorShape(Input.CursorShape.Arrow);
        _run?.StopMusterWait();
        _doorExitView = null;
        LeavingGate = StreetDeparture(escape);
        _inside = null;
        _musterForNews = null;
        _barracksPost = null;
        _musterAtSill = null;
        _roomPartner = null;
        ForgetRoomHands();
        Active = false;
        if (_run?.VisitingMarketTown == _region) _run.VisitingMarketTown = null;
        Visible = false;
        _townActionCaption!.Hide();
        _spatial?.SetActive(false);
        DiscardRoomPreview();
        _roomSpatial?.SetActive(false);
        _card!.Visible = false;
        _counterCard!.Visible = false;
        CloseBuilder();
        try { Left?.Invoke(); }
        finally
        {
            LeavingGate = null;
            _streetSurvey = null;
        }
    }

    private void SetBuilderFooter(string text)
    {
        _footer!.Text = text;
        _footerBand!.Visible = text.Length > 0;
    }

    private bool MayArrange() => _run is not null && _run.World.MayArrange(_run.PlayerId, _region);

    /// <summary>Keys while the town is shown; returns true when the key was the town's.</summary>
    public bool HandleKey(InputEventKey key)
    {
        ArgumentNullException.ThrowIfNull(key);
        if (!Active || _run is null)
        {
            return false;
        }

        // Leave time controls, system menus and saving available during sleep.
        if (RestingInTown)
            return key.Keycode is Key.Enter or Key.KpEnter or Key.E or Key.W or Key.A or Key.S or Key.D
                or Key.Up or Key.Down or Key.Left or Key.Right or Key.B;

        // Holding the talk key must not also buy something or confirm a lesson.
        if (Inside && NearKeeper && InnOpen && key.Echo && key.Keycode is not (Key.Up or Key.Down or Key.W or Key.S))
            return true;

        if (_counterCard is { Visible: true } counter)
        {
            return counter.HandleKey(key);
        }
        if (_card is { Visible: true } card)
        {
            return card.HandleKey(key);
        }

        if (Building)
        {
            return HandleBuilderKey(key);
        }

        if (_gateCrossing is { Escort: not null })
        {
            if (key.Keycode == Key.B) return true;
            if (key.Keycode is Key.E or Key.Enter or Key.KpEnter or Key.Escape)
            {
                if (!key.Echo) ClearWalk();
                return true;
            }
        }
        if (HandleDoorPauseKey(key)) return true;
        if (Inside && _walkingToBench != null && key.Keycode == Key.Escape)
        {
            if (!key.Echo) ClearWalk();
            return true;
        }

        // A conversation beside the route must not turn a stop into a
        // second order, a greeting, or an immediate exit to the street.
        if ((WalkingHomeToRest || NeighbourTarget != null) && key.Keycode is Key.E or Key.Enter or Key.KpEnter or Key.Escape)
        {
            if (!key.Echo) ClearWalk();
            return true;
        }
        if (!Inside && (HouseTrackKey(key) || StreetPartnerKey(key) || StallKey(key) || RoadTalkKey(key))) return true;
        if (!Inside && Chatting && HandleChatKey(key))
        {
            return true;
        }

        if (!Inside && !Chatting && TableInput(key)) return true;

        if (!Inside && key.Keycode == Key.E && key.ShiftPressed && BesideLantern)
        {
            FollowLantern();
            return true;
        }

        if (!Inside && !Chatting && key is { Keycode: Key.E, ShiftPressed: true } && FishAction() != null)
        {
            if (!key.Echo) VisitFishSupper();
            return true;
        }

        if (key is { Keycode: Key.E, ShiftPressed: true } && BesideOurCart)
        {
            if (!key.Echo) VisitLoad();
            return true;
        }

        if (HandleTownGuideKey(key))
        {
            return true;
        }

        if (CameraView is { } camera && (camera.HandleOrbitKey(key) || (Inside && camera.HandleFieldZoomKey(key))))
        {
            if (!Inside && key.Keycode == Key.Home)
            {
                ZoomTo(_spatialDetails == null ? 1f : StreetZoom);
            }
            return true;
        }

        if (KeyMap.Hotkeys.IsCampaignShiftCommand(key))
        {
            return false;
        }
        if (key.Keycode == Key.Escape && SortieArmy != null)
        {
            if (!key.Echo) SortieMap?.Invoke();
            return true;
        }
        if (Inside)
        {
            if (HandleShiftKey(key)) return true;
            switch (key.Keycode)
            {
                case Key.Escape:
                    if (!key.Echo) LeaveInterior();
                    return true;
                case Key.E or Key.Enter or Key.KpEnter:
                    if (key.Echo) return true;
                    if (_outboundRoad?.Sortie != null) PauseVenueWalk();
                    else if (_outboundRoad is { Guided: true }) ClearWalk();
                    else if (_pausedSortie is { Sortie: not null } paused)
                    {
                        if (key.Keycode == Key.E) WalkToRoomKeeper();
                        else BeginDeparture(paused);
                    }
                    else if (!BenchAction(key.Keycode != Key.E)) InteractInside();
                    return true;
                default:
                    if (!InnOpen && AcceptsWorldInput)
                        _moveTap.Remember(key, GetViewport().GuiGetFocusOwner() is not HSlider);
                    return key.Keycode is Key.W or Key.A or Key.S or Key.D or Key.Up or Key.Down or Key.Left or Key.Right or Key.B;
            }
        }


        if (CanAdjustCamera && key.Pressed && !key.CtrlPressed && !key.AltPressed && !key.MetaPressed
            && key.Keycode is Key.Pageup or Key.Pagedown)
        {
            ZoomTo(CameraZoom * (key.Keycode == Key.Pageup ? 1.25f : 0.8f));
            return true;
        }

        switch (key.Keycode)
        {
            case Key.Escape:
                if (key.Echo) return true;
                if (_gateCrossing != null)
                {
                    ClearWalk();
                    return true;
                }
                LeaveStreet(escape: true);
                return true;
            case Key.E or Key.Enter or Key.KpEnter:
                if (!key.Echo) ActivateStreetAction(enter: key.Keycode != Key.E);
                return true;
            case Key.B:
                if (key.Echo || OnSquareRoad) return true;
                if (CanJoinTrader && (key.CtrlPressed || !CanJoinSquareGuide)
                    && !key.ShiftPressed && !key.AltPressed && !key.MetaPressed)
                {
                    JoinSquareGuide(trader: true);
                    return true;
                }
                if (CanJoinSquareGuide && !key.CtrlPressed && !key.AltPressed && !key.MetaPressed && !key.ShiftPressed)
                {
                    JoinSquareGuide();
                    return true;
                }
                if (key.Pressed && !key.CtrlPressed && !key.AltPressed && !key.MetaPressed && !key.ShiftPressed
                    && _streetSurvey is { } gate && GateRallyKeyReady(gate))
                {
                    TakeGateRally(gate);
                    return true;
                }
                OpenBuilder();
                return true;
            default:
                if (_waitingOutside != null && key.Pressed && !key.Echo && AcceptsWorldInput)
                {
                    Key physical = key.PhysicalKeycode == Key.None ? key.Keycode : key.PhysicalKeycode;
                    if (physical is Key.W or Key.A or Key.S or Key.D
                        || physical is Key.Left or Key.Right or Key.Up or Key.Down && GetViewport().GuiGetFocusOwner() is not HSlider)
                        StopWaitingOutside(offerAgain: true);
                }
                if (!Chatting && AcceptsWorldInput)
                    _moveTap.Remember(key, GetViewport().GuiGetFocusOwner() is not HSlider);
                return key.Keycode is Key.W or Key.A or Key.S or Key.D or Key.Up or Key.Down or Key.Left or Key.Right;
        }
    }

    private CampaignMovementInput.Tap _moveTap;

    public override void _Input(InputEvent @event)
    {
        _moveTap.Observe(@event);
        ObserveTownPointer(@event);
        if (AcceptsWorldInput && Active && Building && @event is InputEventMouse mouse)
        {
            HandleBuilderMouse(mouse);
            return;
        }

        if (!CanAdjustCamera || CameraView is not { } camera)
        {
            _spatial?.EndCameraDrag();
            _roomSpatial?.EndCameraDrag();
            return;
        }
        if (@event is InputEventMouseButton { ButtonIndex: MouseButton.Middle } button)
        {
            Vector2 point = GetGlobalTransformWithCanvas().AffineInverse() * button.Position;
            bool overMap = new Rect2(0, 13, Width, Height - 13).HasPoint(point);
            if (camera.HandleCameraPointer(button, overMap, fieldZoom: false))
            {
                GetViewport().SetInputAsHandled();
            }
        }
        else if (camera.OrbitDragging && camera.HandleCameraPointer(@event, inView: false, fieldZoom: false))
        {
            GetViewport().SetInputAsHandled();
        }
    }

    /// <summary>A click walks the hero there along the streets; a click on a building, the gate or a person also goes in or greets.</summary>
    public override void _UnhandledInput(InputEvent @event)
    {
        if (!AcceptsWorldInput || !Active || _run is null || _plan is null || Building || InnOpen || @event is not InputEventMouse mouse)
        {
            return;
        }

        Vector2 pointer = GetGlobalTransformWithCanvas().AffineInverse() * mouse.Position;
        bool inView = new Rect2(0, 13, Width, Height - 13).HasPoint(pointer);

        // The previous scene's remaining events cannot pick a street
        // until it has a projection. Keyboard cancellation still works.
        if (_arrivalPending)
        {
            if (inView && mouse is InputEventMouseButton { Pressed: true }) GetViewport().SetInputAsHandled();
            return;
        }

        if (@event is InputEventMouseMotion)
        {
            PreviewTownPointer(pointer, inView);
            return;
        }

        if (Inside && CameraView is { } room && room.HandleCameraPointer(@event, inView, fieldZoom: true))
        {
            GetViewport().SetInputAsHandled();
            return;
        }

        // The wheel draws back to see the whole town and its fields, or leans in close.
        if (@event is InputEventMouseButton { Pressed: true, ButtonIndex: MouseButton.WheelUp or MouseButton.WheelDown } wheel && inView && !Inside && _card is not { Visible: true })
        {
            ZoomTo(CameraZoom * (wheel.ButtonIndex == MouseButton.WheelUp ? 1.25f : 0.8f));
            GetViewport().SetInputAsHandled();
            return;
        }

        if (@event is not InputEventMouseButton { Pressed: true } click || click.ButtonIndex is not (MouseButton.Left or MouseButton.Right))
        {
            return;
        }

        Vector2 local = pointer;
        if (local.X < 0 || InTownHeader(local) || local.X >= Width || local.Y >= Height - (Building ? 14 : 0))
        {
            return;
        }

        if (click.ButtonIndex == MouseButton.Left && !Chatting && PointedGateRack(local) is { } rack
            && !StreetCaptionAt(local) && !PointerOverSpeech(local) && !WatchBearerAt(local) && !TradeChoiceAt(local))
        {
            GetViewport().SetInputAsHandled();
            if (CanTakeGateRally(rack.Survey)) StartGateCrossing(rack, replaceSuggestion: true);
            return;
        }

        // Only visible cart surfaces can interrupt the suggested arrival.
        // Consume a stale hit before the generic click-to-walk clears a job.
        if (click.ButtonIndex == MouseButton.Left && !Chatting && _streetSurvey is { } gate
            && GateCartAt(local) && TownActionBounds()?.HasPoint(local) != true
            && !PointerOverSpeech(local) && SignedDoorAt(local) == null
            && !WatchBearerAt(local) && !TradeChoiceAt(local))
        {
            GetViewport().SetInputAsHandled();
            TakeGateRally(gate);
            return;
        }

        if (HandleDoorPauseClick(local, click.ButtonIndex))
        {
            GetViewport().SetInputAsHandled();
            return;
        }
        if ((WalkingHomeToRest || NeighbourTarget != null) && click.ButtonIndex == MouseButton.Left)
        {
            bool stop = TownActionBounds()?.HasPoint(local) == true;
            ClearWalk();
            if (stop)
            {
                GetViewport().SetInputAsHandled();
                return;
            }
        }
        if (click.ButtonIndex == MouseButton.Left && TradeChoiceAt(local))
        {
            GetViewport().SetInputAsHandled();
            JoinSquareGuide(trader: true);
            return;
        }

        if (click.ButtonIndex == MouseButton.Left && WatchBearerAt(local))
        {
            GetViewport().SetInputAsHandled();
            JoinSquareGuide();
            return;
        }

        if (click.ButtonIndex == MouseButton.Left && AtSpeech(local))
        {
            GetViewport().SetInputAsHandled();
            Input.SetDefaultCursorShape(Input.CursorShape.Arrow);
            AdvanceChat();
            return;
        }

        if (click.ButtonIndex == MouseButton.Left && HaltCaptionAt(local))
        {
            GetViewport().SetInputAsHandled();
            if (_pausedContact is int person && !OnLocalAction(local)) ResumeContact(person);
            else if (_pausedContact != null) InteractOnStreet();
            else if (_pausedSortie is not { } paused) StopGateWalk();
            else if (!OnLocalAction(local)) BeginDeparture(paused);
            else if (Inside) WalkToRoomKeeper();
            else if (OfferingOfficer) ReturnToOfficer();
            else InteractOnStreet();
            return;
        }

        if (click.ButtonIndex == MouseButton.Left && KeeperWalkCaptionAt(local))
        {
            GetViewport().SetInputAsHandled();
            if (Inside) ClearWalk();
            else ConfirmDoorWalk(keeper: _townActionLayout is { Post: true } && !OnLocalAction(local));
            return;
        }

        if (click.ButtonIndex == MouseButton.Left && StreetActionAt(local))
        {
            GetViewport().SetInputAsHandled();
            ActivateStreetAction(enter: (InvitedEntrance != null || FollowingToInn) && !OnLocalAction(local));
            return;
        }

        if (click.ButtonIndex == MouseButton.Left && TablePointer(local, click: true))
        {
            GetViewport().SetInputAsHandled();
            return;
        }

        // A workmate has the same identity indoors and out. Don't let a
        // nearby worker intercept the counter caption or the way back out.
        if (Inside && _roomPartner is { } coworker && OverKeeper(local, coworker.Feet)
            && !KeeperOfferAtPointer(local) && !RoomExitAtPointer(local, ToWorld(local)))
        {
            ClearWalk();
            GetViewport().SetInputAsHandled();
            Input.SetDefaultCursorShape(Input.CursorShape.Arrow);
            PersonMet?.Invoke(coworker.Person.Id);
            return;
        }

        if (!Inside && !Chatting && click.ButtonIndex == MouseButton.Left
            && _hostTrip is { } trip && FollowHostGear(trip, local))
        {
            GetViewport().SetInputAsHandled();
            return;
        }
        if (!Chatting && click.ButtonIndex == MouseButton.Left && (WalkToDoorTool(local) || FollowBowlAt(local) || FollowWorkGearAt(local)))
        {
            GetViewport().SetInputAsHandled();
            return;
        }
        if (TryJoinErrand(local, click.ButtonIndex == MouseButton.Right || click.ShiftPressed))
        {
            GetViewport().SetInputAsHandled();
            return;
        }

        if (click.ButtonIndex == MouseButton.Right)
        {
            // Right-click on a person opens what you can do with them at once, without walking over first.
            if (!Inside && NpcAtView(local) is { Id: >= 0 } near && ResidentStillHere(near))
            {
                if (WalkingHomeToRest || WalkingToContact || StreetPartner != null) ClearWalk();
                GetViewport().SetInputAsHandled();
                Input.SetDefaultCursorShape(Input.CursorShape.Arrow);
                if (_chatNpc is { Id: >= 0 })
                    EndChat();
                if (_lastVisitor != near) _lastVisitor = null;
                GameAudio.Play("select_001", -12f, 150);
                GreetHost(near);
                PersonMet?.Invoke(near.Id);
            }

            return;
        }

        GetViewport().SetInputAsHandled();
        Vector2 at = ToWorld(local);
        if (Inside)
        {
            if (ShiftCompanion != null && TownActionBounds()?.HasPoint(local) == true) { ClearWalk(); return; }
            if (AtHallOrder(local))
            {
                if (_pausedSortie is { } paused) BeginDeparture(paused);
                else if (_outboundRoad?.Sortie != null) PauseVenueWalk();
                else WalkToRoomKeeper();
            }
            else if (CanVisitLoad(local) && !KeeperOfferAtPointer(local) && !RoomExitAtPointer(local, at)) VisitLoad();
            else if (RoomHandAt(local) is { } hand) CallRoomHand(hand);
            else WalkToRoomClick(local, at);
            return;
        }

        // A door sign is painted over the paving. A route mark behind it
        // must not send the company marching instead of visiting the door.
        if (SignedDoorAt(local) is { } sign)
        {
            if (AtFoodStall && sign == _stallHall) WalkIntoMarketHall(allowRoad: false);
            else if ((sign != _pendingDoor || !ConfirmDoorWalk(toggle: false)) && !TryEnterTogether(sign))
                // This is a door, even if the person who tied the knot leaves before we arrive.
                WalkToGuidedDoor(sign, useFoodStall: KnownWorkerAt(sign) == null);
            return;
        }
        if (SpatialActive && _board is { } notice && BoardAtView(local))
        {
            WalkToBoard(notice);
            return;
        }
        if (AtFoodStall && !HitsStall(local) && (HitsLocalCartAtStall(local) || LocalDelivery && HitsWatchSite(local)
            && WatchSpeaker is { } speaker && _hero.DistanceTo(speaker.Position) <= ChatReach) && WatchInvitation() is { } localWatch)
        {
            ClearWalk();
            HearRoadTalk(localWatch);
            return;
        }
        if (AtFoodStall && !HitsStall(local) && HitsWatchSite(local))
        {
            WalkIntoMarketHall(allowRoad: false);
            return;
        }
        if (SpatialActive && WatchTraceAvailable && HitsWatchCart(local)) { FollowWatchTrace(); return; }
        if (ResumeSortie(local) || ClickRoadTalk(local) || MeetGateHost(local)) return;
        if (ClickStandard(local)) return;
        // Doorways and the counter can project across a walker. Visible
        // ink in front wins. A near miss still belongs to the scenery.
        Npc? direct = NpcAtView(local, direct: true, out int picked);
        if (direct != null && picked >= 0 && picked == _offeredMeasureSlot && AtFoodStall && _atMeasure
            && _shownStallCompanion?.Person == direct)
        {
            FollowStallCompanion();
            return;
        }
        if (_cartPorter is { Indoors: false } carrier && (direct == carrier || CartLift > 0f && CameraView?.HitsCarriedSack(local) == true))
        {
            WalkIntoMarketHall(allowRoad: false);
            return;
        }
        if (direct == null && ClickStall(local)) return;
        if (CanVisitLoad(local)) { VisitLoad(); return; }
        if (ResumeAtMark(local) || AskGatePost(local)) return;
        int house = direct == null ? HouseTrackAt(local) : -1;
        if (house >= 0) { WalkHouseTrack(house); return; }
        if (direct == null && WatchTraceAt(local)) { FollowWatchTrace(); return; }
        var selectedDoor = direct == null ? VenueAtView(local) : null;
        if ((!SpatialActive && OnSill(local) || (NearGuidedDoor && selectedDoor == _pendingDoor && NpcAtView(local) == null))
            && ConfirmDoorWalk(toggle: false)) return;
        var destination = StreetDestination;
        var sortie = StreetSortie;
        if (ClickTable(local) || (PointsToLantern(local) && FollowLantern())) return;

        if (FishAtPointer(local))
        {
            ClearWalk();
            VisitFishSupper();
            return;
        }

        if (selectedDoor != null && TryEnterTogether(selectedDoor)) return;
        if (SpatialActive && selectedDoor != null)
        {
            // Match the signed route while letting a market roof lead
            // straight inside, past the open stall.
            WalkToGuidedDoor(selectedDoor, useFoodStall: false);
            return;
        }
        // A restored welcome is an ordinary resident. Only shorten the
        // approach after the counter, signs and doors have had their turn.
        var savedHost = _waitingWelcome;
        ClearWalk();
        if (selectedDoor is { Door: { } door } placed)
        {
            _pendingDoor = placed;
            WalkTo(TileCentre(door));
            return;
        }

        if (direct == null && _tideStaff is { } staff && TideStaffAtPointer(local))
        {
            _pendingTideStaff = true;
            WalkTo(staff.Approach);
            return;
        }

        if (direct == null && SpotAt(at) is { } spotAt)
        {
            _pendingSpot = spotAt;
            WalkTo(SpotPoint(spotAt));
            return;
        }

        if (!SpatialActive && direct == null && _board is { } boardAt && BoardAtView(local))
        {
            WalkToBoard(boardAt);
            return;
        }

        if ((direct ?? NpcAtView(local)) is { } npc)
        {
            if (click.ShiftPressed && TryFollowResident(npc)) return;
            if (destination.Door == null && sortie == null && WalkToLunchTogether(npc)) return;
            if (npc == savedHost && !click.ShiftPressed && destination.Door == null && sortie == null
                && CanGiveLocalLead(npc) && WithinMeetingGap(npc))
            {
                // ClearWalk dismissed the lantern, but this click met its bearer.
                _waitingWelcome = npc;
                InteractOnStreet(npc);
                _lastVisitor = npc;
                return;
            }
            ApproachResident(npc);
            (_detour, _detourKeeper) = destination;
            _pausedSortie = sortie;
            return;
        }

        if (CityWorkAtPointer(local))
        {
            WalkToCityWork();
            return;
        }

        if (PickRoadBeyondGate(local) is { } road && StartGateCrossing(road)) return;

        Vector2I tile = TileOf(at);
        // A gate in the middle of a local road is also a place to stand.
        // Aim for the open lane, not the post. E or the field prompt still
        // leaves town. A destination past the arch needs no confirmation.
        bool passage = IsGatePassage(tile);
        _pendingGate = !passage && IsTownExit(tile);
        WalkTo(passage ? TileCentre(tile) : at);
    }

    /// <summary>The named person under a point of the town, the nearest one when several stand close.</summary>
    private Npc? NpcAt(Vector2 at)
    {
        Npc? best = null;
        float bestDistance = 13f;
        foreach (Npc npc in _npcs)
        {
            // Sprites stand on their feet, so the body sits a little above the position.
            float distance = npc.Position.DistanceTo(at + new Vector2(0, 7));
            if (!npc.Indoors && distance < bestDistance)
            {
                best = npc;
                bestDistance = distance;
            }
        }

        return best;
    }

    private void ClearWalk()
    {
        _waitingWelcome = null;
        _servingInView = null;
        StopWaitingOutside(offerAgain: false);
        _pausedDoor = null;
        _streetNeighbour = null;
        _streetSquare = SquareStop.None;
        _homeWalk = null;
        ClearStreetPreview();
        // Starting another line with the same walker cancels a route, not the meeting.
        if (_lastVisitor != _chatNpc) _lastVisitor = null;
        _walkingToBench = null;
        _guestInvitation = null;
        _tableEntry = null;
        _seatOnArrival = false;
        _houseWalk = _houseVisit = -1;
        _errandWalk = null;
        _restPartner = null;
        _joinLunch = false;
        _doorWorker = null;
        _steppingIn = false;
        _exitCrossing = default;
        _walkingWithGuard = false;
        _joinedWatch = false;
        _atMeasure = false;
        ForgetDetour();
        ClearStreetWalk();
        ResetFirstWalk();
        _marketReturn = null;
        _carryingToHall = false;
        _walkingToStall = _serving = _offerShown = false;
        _newsDoor = null;
        _barracksWalk = null;
        _newsSpeaker = null;
        _contactCaption = null;
        _pausedContact = null;
        _dinnerContact = null;
        _askAtGate = false;
        _outboundRoad = _pausedSortie = null;
        _approachingLead = null;
        _walkingToPlaza = false;
        _returningToLoad = null;
        _followingFish = false;
        _walkPath.Clear();
        _pendingDoor = null;
        _meetInstructor = false;
        _meetOnArrival = false;
        _pendingNpc = null;
        _pendingGate = false;
        _gateCrossing = null;
        _pendingKeeper = null;
        _pendingBoard = false;
        _pendingTideStaff = false;
        _pendingSpot = null;
        _pendingCityWorkSite = null;
        _stuck = 0;
    }

    /// <summary>Lays a walk to the point over open tiles, so the hero goes round houses rather than into them.</summary>
    private void WalkTo(Vector2 goal)
    {
        if (!TraceWalk(goal, _walkPath)) ClearWalk();
    }

    private bool TraceWalk(Vector2 goal, List<Vector2> steps)
    {
        TownPlan plan = _plan!;
        Vector2I from = TileOf(_hero);
        Vector2I to = TileOf(goal);
        if (!plan.InBounds(to.X, to.Y) || _blocked[to.Y * plan.Width + to.X])
        {
            to = NearestStreet(to);
            goal = TileCentre(to);
        }

        var route = PathTo(from, to, streetsOnly: false);
        if (route.Count == 0 && from != to) return false;

        for (int i = 0; i + 1 < route.Count; i++)
            steps.Add(TileCentre(route[i]));
        steps.Add(goal);
        return true;
    }

    /// <summary>Performs the chosen interaction if the clicked destination is still available.</summary>
    private void Arrive()
    {
        if (_homeWalk is { } home) { ArriveHome(home); return; }
        if (!CheckContactWalk()) return;
        int house = _houseWalk;
        if (house >= 0 && _doorBowls[house] is { } bowl)
            FaceHero((OnPorch(house)?.Position ?? bowl) - _hero);
        var back = _marketReturn;
        bool stall = _walkingToStall;
        bool receiving = _joinedWatch && _rice != null;
        var outbound = _outboundRoad is { Guided: true } trip && !CanContinue(trip)
            ? null : _outboundRoad;
        LocalLead? meeting = _approachingLead;
        Placed? door = _firstWalkCaption is null ? _pendingDoor : null;
        var worker = _doorWorker;
        var post = door?.Venue == "barracks" ? _barracksWalk : null;
        int? lead = door is { Venue: "barracks" } && door == _newsDoor ? _newsSpeaker : null;
        bool meetInstructor = _meetInstructor || (_meetOnArrival && door != null);
        if (_returningToLoad is { Indoors: false } porter && _npcs.Contains(porter))
            FaceHero(porter.Position - _hero);
        Npc? npc = _pendingNpc;
        bool visitingSupper = _dinnerContact != null;
        bool gate = _pendingGate;
        var crossing = _gateCrossing;
        var bench = _walkingToBench;
        var sitWith = _seatOnArrival ? GuestAtSill : null;
        Vector2? keeper = _pendingKeeper;
        bool board = _pendingBoard;
        bool tideStaff = _pendingTideStaff;
        TownSpot? spot = _pendingSpot;
        Vector2? cityWorkSite = _pendingCityWorkSite;
        if (_followingFish && _fishVisit is { } visit) FaceHero(visit.Centre - _hero);
        RememberWelcome();
        var arrivalView = _servingInView;
        if (npc != null && HasDetour) PauseVenueWalk();
        else ClearWalk();
        _servingInView = arrivalView;
        if (Inside)
        {
            if (bench != null) SitAcross(bench);
            else if (keeper is { } counter && KeeperInReach(counter))
            {
                _nearKeeperFeet = counter;
                TalkToKeeper();
            }

            return;
        }

        _houseVisit = house;
        UpdatePrompts();
        if (crossing is { } walk) { FinishGateCrossing(walk); return; }
        if (stall) { _marketReturn = back; FaceFoodStall(receiving); return; }
        if (outbound != null) { ReachOutboundGate(outbound); return; }
        if (meeting != null) { HearRoadTalk(meeting); return; }
        if (cityWorkSite is { } site && _cityWorkSite == site && OpenNearbyCityWork())
            return;

        // Do not let a nearer passer-by or a door intercept a deliberate
        // click. Keep the gate host's longer invitation range intact.
        if (npc is { Indoors: false } && _npcs.Contains(npc)
            && (_nearNpc == npc || npc.Position.DistanceSquaredTo(_hero) < 14 * 14 || WithinMeetingGap(npc)))
        {
            // Leave the handoff in view. The guest is still close enough
            // for E, but opening dialogue here would freeze the entire queue.
            if (visitingSupper) FaceHero(npc.Position - _hero);
            else InteractOnStreet(npc);
            _lastVisitor = npc;
            return;
        }

        // A notice can share a tile with the neighbour's doorstep. Honour
        // the board the player touched while still in reading distance.
        if (board && _board is { } notice && _hero.DistanceTo(notice) < 14f)
        {
            FaceHero(notice - _hero);
            ReadBoard();
            return;
        }
        if ((door is not null && _atDoor == door) || (gate && _atGate) || (spot is not null && _atSpot == spot) || (tideStaff && _atTideStaff))
        {
            if (worker != null && !AtPost(worker, door)) return;
            Interact(meetInstructor);
            if (sitWith != null && _inside == door && TableGuest == sitWith && _steppingIn)
                WalkToBench(sitWith);
            if (worker != null && _inside == door) WelcomeRoomHand(worker);
            if (_inside == door && (lead.HasValue || post != null))
            {
                _musterForNews = lead;
                _barracksPost = post;
            }
        }
    }

    /// <summary>The way the clicked walk goes this frame (zero when there is none or a key took over).</summary>
    private Vector2 WalkStep(Vector2 keys)
    {
        if (keys != Vector2.Zero)
        {
            if (WalkingHomeToRest) ClearWalk();
            else if (!Inside && (_walkingToPlaza || _pendingNpc != null && HasDetour)) PauseVenueWalk();
            else if (Inside || !HasDetour) ClearWalk();
            else ClearStreetWalk();
            return keys;
        }

        if (_homeWalk is { } home && (_homeDoor != home.Door || _run?.HeroId != home.Terms.Hero || _region != home.Terms.Region))
        {
            HomeWalkBlocked();
            return Vector2.Zero;
        }
        FinishHouseWalk();
        while (_walkPath.Count > 0 && _walkPath[0].DistanceTo(_hero) < 2f)
        {
            // A square escort has a fixed meeting stone. Walk the last
            // fraction too, so resuming mid-street cannot shift the stop.
            if (_walkPath.Count == 1 && !Inside && _walkingToPlaza && _firstWalkCaption != null
                && _gateHost != null && _hostPath != null && _returningToLoad == null
                && _pendingDoor == null && _pendingNpc == null && _gateCrossing == null
                && _streetWalk is { Length: > 0 } lane && _walkPath[0] == lane[^1]
                && !_hero.IsEqualApprox(_walkPath[0]) && !HeroBlocked(_walkPath[0])) break;
            // Stop eight to ten pixels from the quilt, even at walking pace.
            if (WalkingHomeToRest && InsideHome && _walkPath.Count == 1
                && _walkPath[0].DistanceSquaredTo(_hero) > 1f) break;
            // A follower shares the resident's bends. Keep an intermediate
            // stone until the feet have reached it, even on a fast display.
            if (!Inside && FollowingResident && _walkPath.Count > 1
                && !_hero.IsEqualApprox(_walkPath[0])) break;
            _walkPath.RemoveAt(0);
            FinishHouseWalk();
            if (_walkPath.Count == 0)
            {
                Arrive();
                return Vector2.Zero;
            }
        }

        return _walkPath.Count > 0 ? _walkPath[0] - _hero : Vector2.Zero;
    }

    /// <summary>A wall in the way: give up on the click after a moment instead of walking on the spot.</summary>
    private void CheckStuck(Vector2 before, float delta)
    {
        if (_walkPath.Count == 0)
        {
            return;
        }

        _stuck = _hero.DistanceTo(before) < 0.05f ? _stuck + delta : 0;
        if (_stuck > 0.6f)
        {
            if (_pendingNpc != null && HasDetour) PauseVenueWalk();
            else ClearWalk();
        }
    }

    public override void _Process(double delta)
    {
        if (!Active || _run is null || _plan is null)
        {
            return;
        }
        if (_run.HeroInCustody)
        {
            Leave();
            return;
        }

        _time += (float)delta;
        SettleForNight();
        if (WalkingHomeToRest && _run.AwaitingBattle != null) ClearWalk();
        if ((_recheck -= delta) <= 0)
        {
            _recheck = 0.3;
            Refresh(force: false);
            RefreshResidents();
            RefreshDelivery();
            RefreshHearthNeighbour(_run);
            if (InsideHome) GatherHousehold();
        }

        // A blocked movement frame must show idle, even if the last frame was walking.
        // Keep the click route intact so it can resume after the overlay closes.
        _moving = false;
        bool canWalk = !InnOpen && AcceptsWorldInput;
        if (canWalk && !Building && !Chatting)
        {
            TickHallCargo((float)delta);
            StepWorkVisit((float)delta);
            StepInnBreak((float)delta);
            StepDinnerBreak((float)delta);
            StepBowlLine((float)delta);
            UpdateHousePaths();
        }
        if (_pausedSortie is { } trip && !CanContinue(trip)) ClearWalk();
        if (_returnPost is { } post && !CanContinue(post)) _returnPost = null;
        if (Inside)
        {
            MoveShiftPartner((float)delta);
            if (canWalk) MoveInside((float)delta);
            if (Inside)
            {
                StepHallEscort((float)delta);
                if (canWalk)
                {
                    StepStreetOutside((float)delta);
                    StepTableWalk((float)delta);
                }
                // A relief that already left the hall can finish lighting
                // both baskets while we are back inside. Never step twice
                // on a frame that crosses the threshold.
                if (_patrols[0] is { Relief: true } || _patrols[1] is { Relief: true })
                    StepGatePatrol((float)delta);
            }
        }
        else if (Building)
        {
            PanCamera((float)delta);
        }
        else if (canWalk)
        {
            MoveHero((float)delta);
            if (!Active)
            {
                return;
            }

            // Arriving at a door can already have placed us on the room floor.
            if (!Inside)
            {
                Vector2 want = StreetFocus((float)delta) - new Vector2(Width, Height) / (2f * _zoom);
                _camera = _spatialDetails != null ? want : _camera.Lerp(want, Mathf.Clamp((float)delta * 6f, 0f, 1f));
            }
        }

        if (!Inside)
        {
            ClampCamera();
            PrepareFishSupper(_run, entering: false);
            UpdateFoodStall((float)delta);
            MoveNpcs((float)delta);
            WalkLantern((float)delta);
            UpdateTownCompany();
            StepGatePatrol((float)delta);
            MoveAnimals((float)delta);
            UpdateTalk((float)delta);
            UpdateSpots((float)delta);
            CheckWaitingOutside();
        }

        if (Building)
        {
            UpdateBuilder();
        }
        else if (_flash > 0 && (_flash -= delta) <= 0)
        {
            SetBuilderFooter(string.Empty);
        }

        RecordShiftWalk();
        _arrivalPending = false;
        PresentTownFrame(delta);
    }

    private void PresentTownFrame(double delta)
    {
        float hour = Hour;
        _world!.Modulate = Inside ? TownSpatialView.RoomCanvasTint(hour) : TownTint(hour) * _grade;
        var at = new Vector2(Mathf.Round(-_camera.X * _zoom), Mathf.Round(-_camera.Y * _zoom));
        _world.Position = at;
        _world.Scale = new Vector2(_zoom, _zoom);
        _glow!.Position = at;
        _glow.Scale = _world.Scale;
        UpdateSeasonGround(delta);
        if (Inside)
        {
            RefreshRoomHands();
            UpdateHandFocus();
        }
        UpdateSquareGuide((float)delta);
        UpdateSquareGuards();
        UpdateSpatialTown(at, hour, (float)delta);
        if (_settled.HasValue) ShowTownRest();
        else if (Inside && WalkingHomeToRest) ShowWalkHome();
        else if (NeighbourTarget is { } destination) ShowNeighbourWalk(destination);
        else if (Inside && SquareWalk != SquareStop.None && _walkPath.Count != 0) ShowSquareWalk();
        else if (Inside)
        {
            if (!_pausedDoor.HasValue) UpdateRoomActionCaption();
        }
        else
        {
            UpdatePrompts();
            if (delta > 0) UpdateRoadTalk((float)delta);
            KeepStreetActionClear();
        }
        ShowPausedDoor();
        if (delta > 0) UpdateMood(delta);
        UpdateTownHeader();
        if (_world.Visible)
        {
            _world.QueueRedraw();
        }
        _glow.QueueRedraw();
    }

    private float Hour => _run!.World.Tick % CampaignWorld.TicksPerDay / (float)CampaignWorld.TicksPerHour;

    private Label MakeTownHeaderLabel(TextStyle style, Color color)
    {
        Label label = Widgets.Text(string.Empty, style, new Vector2(9f, 1f), color: color);
        label.VerticalAlignment = VerticalAlignment.Center;
        label.TextureFilter = TextureFilterEnum.Linear;
        label.AddThemeColorOverride("font_shadow_color", Colors.Transparent);
        label.ClipText = true;
        label.TextOverrunBehavior = TextServer.OverrunBehavior.TrimEllipsis;
        label.MouseFilter = Control.MouseFilterEnum.Pass;
        _townHeader!.AddChild(label);
        return label;
    }

    private void UpdateTownHeader()
    {
        CampaignWorld world = _run!.World;
        TownPlan plan = _plan!;
        int townTier = world.TownTier(_region);
        bool canArrange = MayArrange();
        // A plan may be edited in place. The lot count and next unique ID cover removals and replacements.
        var stamp = (_region, plan, plan.Lots.Count, plan.NextLot, _inside, townTier, canArrange,
            _fresh.Count, _festival, _festivalEve, Loc.Language);
        if (_townHeaderStamp is { } previous && previous == stamp)
        {
            return;
        }
        _townHeaderStamp = stamp;

        string tier = townTier switch
        {
            0 => Loc.T("마을"),
            1 => Loc.T("고을"),
            2 => Loc.T("성시"),
            _ => Loc.T("큰 도성"),
        };
        string name = _run.RegionName(_region);
        string title = InsideHome ? Loc.T("내 집") : _inside?.Name ?? name;
        var facts = new List<string>(5);
        if (Inside)
        {
            facts.Add(name);
        }
        else
        {
            facts.Add(tier);
            facts.Add(Loc.F("집 {0}채", CountHomes()));
        }
        if (MayArrange())
        {
            facts.Add(Loc.T("내 고을"));
        }
        if (!Inside && GrowthNotice() is { Length: > 0 } growth)
        {
            facts.Add(growth);
        }
        if (!Inside && FestivalNotice() is { Length: > 0 } mood)
        {
            facts.Add(mood);
        }

        string details = string.Join("    ", facts);
        if (_title!.Text != title || _titleFacts!.Text != details)
        {
            _title.Text = title;
            _titleFacts!.Text = details;
            FitTownHeader();
        }
    }

    private void FitTownHeader()
    {
        _townHeader!.Scale = Vector2.One / Scale;
        float dockX = _townGuideButton is { Visible: true } guide ? guide.Position.X : Mathf.Floor(_headerRight * Scale.X);
        const float padding = 6f;
        float right = dockX - padding;
        float available = Mathf.Max(0f, right - _title!.Position.X - padding);
        float head = TextWidth(_title!);
        float width = Mathf.Min(head, available * 0.55f);
        _title.SetDeferred(Control.PropertyName.Size, new Vector2(width, HeaderHeight));
        _title.TooltipText = head > width ? _title.Text : string.Empty;
        float left = _title.Position.X + width + 8f;
        float factsTextWidth = TextWidth(_titleFacts!);
        float factsWidth = Mathf.Clamp(right - left - padding, 0f, factsTextWidth);
        _titleFacts!.Position = new Vector2(left, _title.Position.Y);
        _titleFacts.SetDeferred(Control.PropertyName.Size, new Vector2(factsWidth, HeaderHeight));
        _titleFacts.TooltipText = factsTextWidth > factsWidth ? _titleFacts.Text : string.Empty;
        _townHeaderPlate!.Size = new Vector2(left + factsWidth + padding - _townHeaderPlate.Position.X, HeaderHeight);

        static float TextWidth(Label label) =>
            Mathf.Ceil(label.GetThemeFont("font").GetStringSize(label.Text, fontSize: label.GetThemeFontSize("font_size")).X) + 1f;
    }

    private int CountHomes()
    {
        int homes = 0;
        foreach (TownLot lot in _plan!.Lots)
        {
            if (_defs[lot.Structure].Shape is StructureShape.House or StructureShape.Townhouse or StructureShape.Mansion)
            {
                homes++;
            }
        }

        return homes;
    }

    private Vector2 ToLocal(Vector2 world) => GetGlobalTransform().AffineInverse() * world;

    public override void _Draw()
    {
        if (_spatialDetails == null) DrawRect(new Rect2(0, 0, Width, Height), new Color("#20202a"));
    }

    // ---------------------------------------------------------------- the plan

    /// <summary>Reads the plan again and lays the town out anew when it changed (the holder or the realm built).</summary>
    private void Refresh(bool force)
    {
        CampaignWorld world = _run!.World;
        TownPlan plan = world.TownPlanOf(_region);
        ulong signature = Signature(plan);
        if (!force && ReferenceEquals(plan, _plan) && signature == _signature)
        {
            RefreshHomeDoor();
            if (_spatial is { HasTownCrests: true } view)
            {
                view.SetTownCrestHeraldry(TownHeraldry());
            }
            UpdateCityWorkYard(plan, reset: false);
            UpdateReliefCargo(plan, layoutChanged: false);
            UpdateFloodPools(plan, layoutChanged: false);
            return;
        }

        DismissWatch();
        ReleaseHost();
        _hostTrip = null;
        ResetBowlLine();
        _afterMeeting = null;
        DiscardRoomPreview();
        EndStreetOutside();
        _plan = plan;
        _signature = signature;
        _defs = world.StructureList;
        NoteGrowth(plan, entering: force);
        LayoutStreets(plan);
        _garlandsFor = null;
        PlaceBoard();
        PlaceSpots();
        _townSpatialDirty = true;
        Region data = world.RegionData(_region);
        PlaceTideStaff(plan, data);
        string terrain = data.Terrain.ToString().ToLowerInvariant();
        TownStyleDef? style = world.Content.TownStyleOf(data.Culture);
        ulong groundSeed = world.Seed * 31 + (ulong)_region;
        RefreshGround(plan, terrain, groundSeed, TownGround.HasSoftStreets(style?.Street));
        UpdateCityWorkYard(plan, reset: true);
        UpdateReliefCargo(plan, layoutChanged: true);
        UpdateFloodPools(plan, layoutChanged: true);
        PlaceFoodStall();
        LayInnerPosts();
        ResetGatePatrol();
        // Keep sunlight on the same side of the approach even when a saved
        // walk resumes inside town. Re-evaluate the crossing on a new plan.
        _landGate = LandGate();
        if (_roadGate.HasValue)
        {
            _roadGate = _landGate;
            ResolveStreetSurvey();
        }

        // Anyone now standing inside a wall or a house steps out to the nearest street.
        if (Active && !Inside && BlockedAt(_hero))
        {
            _hero = TileCentre(NearestStreet(TileOf(_hero)));
        }

        foreach (Npc npc in _npcs)
        {
            npc.Path.Clear();
            npc.AfterWorkStop = null;
            if (BlockedAt(npc.Position))
            {
                npc.Position = TileCentre(NearestStreet(TileOf(npc.Position)));
            }
        }

        if (!force)
        {
            // A new building can change the walk to work. Keep the current
            // feet and find a way round it without restaging the gate.
            if (_searchShift is { Working: false, Person: var hand } && hand.AfterWorkRoute == hand.Path
                && _run is { } run && run.OnSearchShift(_region, _searchShift.Key))
                BeginSearchShift(run, _searchShift.Key, rebuilding: true);
            RebindWalkToDoor();
        }
    }

    private void RebindWalkToDoor()
    {
        ForgetDetour();
        if (_exitCrossing.Neighbour != null && NeighbourTarget == null
            || _streetNeighbour is { } nextDoor && !CanEnterNeighbour(nextDoor))
        {
            ClearWalk();
            return;
        }
        if (_homeWalk is { } home)
        {
            // Only replan a street leg for the same house. An occupied room
            // belongs to the previous layout and must not pass on an order.
            if (!Inside && home.Door.Lot is { } old && _homeDoor is { Lot: { } current } next
                && old.Id == current.Id && old.Structure == current.Structure)
                WalkHomeOnStreet(home with { Door = next });
            else HomeWalkBlocked();
            return;
        }
        if (_pendingDoor is not { Lot: { } lot } previous || _walkPath.Count == 0)
        {
            return;
        }

        // The layout is rebuilt when the town grows. The lot still identifies the selected door.
        Placed? replacement = _townDoors.Find(placed => placed.Lot is { } candidate
            && candidate.Id == lot.Id && candidate.Structure == lot.Structure && placed.Venue == previous.Venue);
        if (replacement is not { Door: { } door })
        {
            ClearWalk();
            return;
        }

        _pendingDoor = replacement;
        if (door != previous.Door || _walkPath.Exists(BlockedAt))
        {
            _meetOnArrival = false;
            _walkPath.Clear();
            if (_walkingToPlaza)
            {
                if (PlanDoorWalk(replacement)) LightStreetWalk();
                else ClearWalk();
            }
            else WalkTo(TileCentre(door));
        }
    }

    private static ulong Signature(TownPlan plan)
    {
        ulong h = 1469598103934665603UL;
        unchecked
        {
            foreach (TownTile tile in plan.Tiles)
            {
                h = (h ^ (byte)tile) * 1099511628211UL;
            }

            foreach (TownLot lot in plan.Lots)
            {
                h = (h ^ (ulong)(lot.Id * 7919 + lot.X * 131 + lot.Y * 17 + (int)lot.Facing)) * 1099511628211UL;
            }
        }

        return h;
    }

    private void LayoutStreets(TownPlan plan, bool rosterOnly = false)
    {
        LayoutStreetTiles(plan);
        LayOut(rosterOnly);
        RefreshHomeDoor(layoutChanged: true);
    }

    private void LayoutStreetTiles(TownPlan plan)
    {
        _occupancy = plan.Occupancy(_defs);
        _blocked = new bool[plan.Tiles.Length];
        _street = new bool[plan.Tiles.Length];
        for (int i = 0; i < plan.Tiles.Length; i++)
        {
            TownTile tile = plan.Tiles[i];
            _street[i] = TownPlan.IsStreet(tile);
            _blocked[i] = tile is TownTile.Wall or TownTile.Tower or TownTile.Water;
            if (_occupancy[i] != 0 && plan.LotById(_occupancy[i] - 1) is { } lot && _defs[lot.Structure].Shape is not StructureShape.Field)
            {
                _blocked[i] = true;
            }
        }

    }

    private void LayOut(bool rosterOnly)
    {
        _placed.Clear();
        _gateFlags.Clear();
        if (_sheets is null || _plan is null)
        {
            return;
        }

        TownPlan plan = _plan;
        foreach (TownLot lot in plan.Lots)
        {
            StructureDef def = _defs[lot.Structure];
            TownSprite? sprite = _sheets.Structure(def.Id.Name, lot.Facing, lot.Id);
            if (sprite is null)
            {
                continue;
            }

            (int w, int h) = TownPlan.Footprint(def.Width, def.Depth, lot.Facing);
            float x = lot.X * Tile + (w * Tile - sprite.Width) / 2f;
            bool flat = def.Shape is StructureShape.Field or StructureShape.Pond or StructureShape.Garden or StructureShape.Yard;

            // Flat things lie under whatever stands on their far edge.
            float feet = flat ? lot.Y * Tile + 4 : (lot.Y + h) * Tile;
            _placed.Add(new Placed(sprite, new Vector2(Mathf.Round(x), (lot.Y + h) * Tile - sprite.Feet), feet)
            {
                Lot = lot,
                Venue = def.Venue,
                Flat = flat,
                SpatialProp = def.Shape switch
                {
                    StructureShape.Field => _ambience?.Fields.FirstOrDefault() ?? "ok_wheat",
                    StructureShape.Pond => "sq_pond",
                    StructureShape.Well => "sq_roofed_well",
                    StructureShape.Statue => "sq_statue_rider",
                    StructureShape.Yard => "sq_yard",
                    _ => null,
                },
                Door = def.Decor ? null : TownPlan.DoorTile(lot.X, lot.Y, w, h, lot.Facing),
                Name = def.Venue is { } venue ? LifeText.Venue(venue) : null,
            });
            if (!rosterOnly && def.Venue is "office" or "barracks" && Ridge(sprite) is { } ridge)
            {
                // The seat of the holder flies their banner from the ridge, over the street side.
                Vector2 top = new Vector2(Mathf.Round(x), (lot.Y + h) * Tile - sprite.Feet) + ridge;
                _gateFlags.Add(new GateFlag(top, def.Venue == "barracks", feet + 0.6f, null, lot.Id));
            }
        }

        LayWall(plan);
        Furnish(plan);
        _placed.Sort((a, b) => a.FeetY.CompareTo(b.FeetY));
    }

    /// <summary>The highest opaque point near the middle of a structure's picture (its roof ridge), within the picture.</summary>
    private Vector2? Ridge(TownSprite sprite)
    {
        if (!_sheetImages.TryGetValue(sprite.Sheet, out Image? image))
        {
            image = sprite.Sheet.GetImage();
            _sheetImages[sprite.Sheet] = image;
        }

        if (image is null)
        {
            return null;
        }

        var src = (Rect2I)sprite.Source;
        int from = src.Size.X / 3;
        int to = src.Size.X - src.Size.X / 3;
        for (int y = 0; y < src.Size.Y; y++)
        {
            for (int dx = 0; dx <= (to - from) / 2; dx++)
            {
                foreach (int lx in new[] { src.Size.X / 2 - dx, src.Size.X / 2 + dx })
                {
                    if (lx < 0 || lx >= src.Size.X)
                    {
                        continue;
                    }

                    if (image.GetPixel(src.Position.X + lx, src.Position.Y + y).A > 0.5f)
                    {
                        int shown = sprite.Mirrored ? src.Size.X - 1 - lx : lx;
                        return new Vector2(shown + 0.5f, y + 2);
                    }
                }
            }
        }

        return null;
    }

    /// <summary>The holder's heraldic banner on a pole over a gate, stirring in the breeze.</summary>
    private void DrawGateFlag(Node2D canvas, Vector2 foot, bool toLeft)
    {
        if (TownHeraldry() is not { } cloth)
        {
            return;
        }

        const int pole = 20;
        Heraldry.DrawPole(canvas, foot, pole);
        Heraldry.DrawFlying(canvas, cloth, foot + new Vector2(toLeft ? -1 : 1, -pole + 1), _time + foot.X * 0.05f, 1.2f, toLeft);
    }

    private ImageTexture? TownHeraldry()
    {
        CampaignWorld world = _run!.World;
        int owner = world.Regions[_region].Owner;
        if (owner < 0 || owner >= world.Factions.Count)
        {
            return null;
        }

        ContentId culture = world.Factions[owner].Culture;
        var field = new Color(_run.Content.GetCulture(culture).Palette.Base);
        // A governor of a house that rules no realm flies their own arms, the realm's colour at the hoist.
        return world.GovernorOf(_region) is { } governor && Heraldry.Shared.HouseArms(world, governor.Id) is { } arms
            ? Heraldry.Shared.Woven(arms.Charge, culture, arms.Field, 10, 13, field)
            : Heraldry.Shared.Banner(world, owner, culture, field, 10, 13);
    }

    /// <summary>The wall: walkway and face on every wall tile, towers at the bends, gatehouses over the gates.</summary>
    private void LayWall(TownPlan plan)
    {
        TownSprite? wall = _sheets!.Piece("wall");
        TownSprite? tower = _sheets.Piece("tower");
        TownSprite? gate = _sheets.Piece("gate_h");
        var gatesDone = new HashSet<int>();
        for (int y = 0; y < plan.Height; y++)
        {
            for (int x = 0; x < plan.Width; x++)
            {
                TownTile tile = plan[x, y];
                float feet = (y + 1) * Tile;
                if (tile == TownTile.Wall && wall is not null)
                {
                    _placed.Add(new Placed(wall, new Vector2(x * Tile, feet - wall.Feet), feet - 0.5f) { Fortification = true });
                }
                else if (tile == TownTile.Tower && tower is not null)
                {
                    _placed.Add(new Placed(tower, new Vector2(x * Tile + (Tile - tower.Width) / 2f, feet - tower.Feet), feet) { Fortification = true });
                }
                else if (tile == TownTile.Gate && gate is not null && !gatesDone.Contains(y * plan.Width + x))
                {
                    // Across a wall running east-west the gatehouse spans the gate; in a north-south wall towers flank it.
                    bool across = (x > 0 && plan[x - 1, y] is TownTile.Wall or TownTile.Tower) || (x < plan.Width - 1 && plan[x + 1, y] is TownTile.Wall or TownTile.Tower);
                    if (across)
                    {
                        int run = 0;
                        while (x + run < plan.Width && plan[x + run, y] == TownTile.Gate)
                        {
                            gatesDone.Add(y * plan.Width + x + run);
                            run++;
                        }

                        float mid = (x + run / 2f) * Tile;
                        var at = new Vector2(Mathf.Round(mid - gate.Width / 2f), feet - gate.Feet);
                        _placed.Add(new Placed(gate, at, feet + 0.5f) { Fortification = true });
                        // The holder's banners at both ends of the gatehouse roof, flying outward.
                        var gateCentre = new Vector2(mid, feet - Tile / 2f);
                        _gateFlags.Add(new GateFlag(at + new Vector2(3, 7), true, feet + 0.6f, gateCentre));
                        _gateFlags.Add(new GateFlag(at + new Vector2(gate.Width - 4, 7), false, feet + 0.6f, null));
                    }
                    else if (tower is not null)
                    {
                        foreach (int dy in new[] { -1, 1 })
                        {
                            int ny = y + dy;
                            if (ny >= 0 && ny < plan.Height && plan[x, ny] == TownTile.Wall)
                            {
                                float tf = (ny + 1) * Tile;
                                _placed.Add(new Placed(tower, new Vector2(x * Tile + (Tile - tower.Width) / 2f, tf - tower.Feet), tf + 0.25f) { Fortification = true });
                            }
                        }
                    }
                }
            }
        }
    }

    /// <summary>Street furniture: lamps along the roads and round the square, goods outside doors, a bench or two.</summary>
    private void Furnish(TownPlan plan)
    {
        ulong seed = _run!.World.Seed * 977 + (ulong)_region;
        TownSprite? lamp = _sheets!.Piece("prop_lamp");
        string[] goods = { "prop_barrel", "prop_crate", "prop_sacks", "prop_pot" };
        for (int y = 1; y < plan.Height - 1; y++)
        {
            for (int x = 1; x < plan.Width - 1; x++)
            {
                TownTile tile = plan[x, y];
                if (tile is not (TownTile.Road or TownTile.Plaza) || _occupancy[y * plan.Width + x] != 0)
                {
                    continue;
                }

                // Only at the street's far edge, so the middle stays clear to walk.
                TownTile above = plan[x, y - 1];
                bool edge = !TownPlan.IsStreet(above) && above is not (TownTile.Water or TownTile.Wall or TownTile.Tower);
                uint roll = TownGround.Hash(x, y, seed) % 100;
                if (lamp is not null && edge && roll < (tile == TownTile.Plaza ? 18u : 9u))
                {
                    _placed.Add(new Placed(lamp, new Vector2(x * Tile + 4, y * Tile + 4 - lamp.Feet), y * Tile + 4) { Lamp = true, SpatialProp = "prop_lamp" });
                }
                else if (edge && roll < 15 && _sheets.Piece(goods[roll % goods.Length]) is { } thing)
                {
                    _placed.Add(new Placed(thing, new Vector2(x * Tile + 3, y * Tile + 5 - thing.Feet), y * Tile + 5) { SpatialProp = goods[roll % goods.Length] });
                }
                else if (tile == TownTile.Plaza && roll is >= 15 and < 19 && _sheets.Piece(roll % 2 == 0 ? "prop_bench" : "prop_cart") is { } seat)
                {
                    _placed.Add(new Placed(seat, new Vector2(x * Tile + 1, y * Tile + 10 - seat.Feet), y * Tile + 10) { SpatialProp = roll % 2 == 0 ? "prop_bench" : "prop_cart" });
                }
            }
        }

        Dress(plan, seed);
        FurnishCulture(plan, seed);
        foreach (Placed placed in _placed.ToList())
        {
            if (placed.Venue is "market" or "harbour" && placed.Door is { } door && _sheets.Piece(placed.Venue == "market" ? "prop_cart" : "prop_crate") is { } extra)
            {
                _placed.Add(new Placed(extra, new Vector2(door.X * Tile + 9, door.Y * Tile + 8 - extra.Feet), door.Y * Tile + 8) { SpatialProp = placed.Venue == "market" ? "prop_cart" : "prop_crate" });
            }
        }
    }

    private Vector2 StartPoint(int inset = 2)
    {
        TownPlan plan = _plan!;
        int bestX = -1;
        int bestY = -1;
        int bestScore = int.MinValue;
        for (int y = 0; y < plan.Height; y++)
        {
            for (int x = 0; x < plan.Width; x++)
            {
                TownTile tile = plan[x, y];
                if (tile is not (TownTile.Gate or TownTile.Road))
                {
                    continue;
                }

                int score = y * 4 - Math.Abs(x - plan.CenterX) + (tile == TownTile.Gate ? 400 : 0);
                if (score > bestScore)
                {
                    bestScore = score;
                    bestX = x;
                    bestY = y;
                }
            }
        }

        if (bestX < 0)
        {
            return TileCentre(new Vector2I(plan.CenterX, plan.CenterY));
        }

        // A step inside the gate, toward the square.
        for (int step = 0; step < inset && bestY > 0 && TownPlan.IsStreet(plan[bestX, bestY - 1]); step++)
        {
            bestY--;
        }

        return TileCentre(new Vector2I(bestX, bestY));
    }

    private static Vector2 TileCentre(Vector2I tile) => new(tile.X * Tile + Tile / 2f, tile.Y * Tile + Tile / 2f + 4);

    private static Vector2 TileCentre((int X, int Y) tile) => TileCentre(new Vector2I(tile.X, tile.Y));

    private static Vector2I TileOf(Vector2 at) => new((int)MathF.Floor(at.X / Tile), (int)MathF.Floor(at.Y / Tile));

    private bool BlockedAt(Vector2 feet)
    {
        Vector2I t = TileOf(feet);
        return _plan!.InBounds(t.X, t.Y) && _blocked[t.Y * _plan.Width + t.X];
    }

    private Vector2I NearestStreet(Vector2I from)
    {
        TownPlan plan = _plan!;
        Vector2I best = new(plan.CenterX, plan.CenterY);
        int bestD = int.MaxValue;
        for (int i = 0; i < plan.Tiles.Length; i++)
        {
            if (!_street[i])
            {
                continue;
            }

            int x = i % plan.Width;
            int y = i / plan.Width;
            int d = Math.Abs(x - from.X) + Math.Abs(y - from.Y);
            if (d < bestD)
            {
                bestD = d;
                best = new Vector2I(x, y);
            }
        }

        return best;
    }

    /// <summary>Centers the street on the hero or fits the room within the playable viewport.</summary>
    public void ZoomTo(float zoom)
    {
        _spatial?.EndRoomReturn();
        _focusBlend = 0;
        _manualFocus = Active && !Inside && (AtFoodStall || Chatting || ApproachingDoor || _gateHost != null
            || _hostTrip is { Walker: var neighbour } && WithinMeetingGap(neighbour)
            || !_arrivalPending && (_returningToLoad != null || DeliveryFocus() != null || StreetPartner != null || WatchCompanion != null));
        _streetLook = Vector2.Zero;
        _beforeSpeechZoom = null;
        _zoom = Mathf.Clamp(zoom, CameraZoomLimits.X, CameraZoomLimits.Y);
        if (Inside)
        {
            // Include the cutaway edges and keep the entire room between the title and footer.
            var room = new Rect2(-4, 0, RoomWidth + 8, RoomHeight + 4);
            const int margin = 6;
            var viewport = new Rect2(margin, 13 + margin, Width - 2 * margin, Height - 27 - 2 * margin);
            _zoom = Mathf.Min(_zoom, Mathf.Min(viewport.Size.X / room.Size.X, viewport.Size.Y / room.Size.Y));
            _camera = room.GetCenter() - viewport.GetCenter() / _zoom;
            return;
        }

        _camera = _hero - new Vector2(Width, Height) / (2f * _zoom);
        ClampCamera();
    }

    private void ClampCamera()
    {
        if (_plan is null || _spatialDetails != null)
        {
            return;
        }

        float viewW = Width / _zoom;
        float viewH = Height / _zoom;
        float top = -13 / _zoom;
        float maxX = _plan.Width * Tile - viewW;
        float maxY = _plan.Height * Tile - viewH + 14 / _zoom;
        _camera.X = maxX <= 0 ? maxX / 2f : Mathf.Clamp(_camera.X, 0, maxX);
        _camera.Y = maxY <= top ? (maxY + top) / 2f : Mathf.Clamp(_camera.Y, top, maxY);
    }

    private Vector2 ToView(Vector2 world) => CameraView?.GroundToView(world) ?? (world - _camera) * _zoom;

    private Vector2 ToWorld(Vector2 view) => CameraView?.TownPointer(view) ?? view / _zoom + _camera;

    // ---------------------------------------------------------------- movement

    private Vector2 HeldDirection() => AcceptsWorldInput
        ? CampaignMovementInput.ReadDirection(arrows: GetViewport().GuiGetFocusOwner() is not HSlider) : Vector2.Zero;

    private Vector2 WalkDirection(ref float delta)
    {
        Vector2 direction = _moveTap.Take(HeldDirection(), ref delta);
        var crossing = ThroughDoor(direction);
        if (crossing != Vector2.Zero) return crossing;
        if (direction != Vector2.Zero && CameraView is { } camera)
        {
            Vector2 centre = camera.GroundToView(_hero);
            direction = camera.ViewToGround(centre + direction) - camera.ViewToGround(centre);
        }
        return direction.Normalized();
    }

    private static (bool Left, bool Rear) FacingAlong(Vector2 direction, bool left, bool rear)
    {
        return ProjectedSpriteFacing.Resolve(direction.X, direction.Y, left, rear);
    }

    private static (bool Left, bool Rear) ProjectedFacing(Vector2 direction, bool initialLeft,
        ref (bool Left, bool Rear)? facing)
    {
        // Hold the last sprite row and mirror around the projected axes.
        (bool left, bool rear) = facing ?? (initialLeft, false);
        var next = FacingAlong(direction, left, rear);
        facing = next;
        return next;
    }

    private void FaceHero(Vector2 direction)
    {
        if (direction.LengthSquared() > 0.000001f)
        {
            _heroHeading = direction.Normalized();
            (_faceLeft, _faceRear) = FacingAlong(_heroHeading, _faceLeft, _faceRear);
        }
    }

    private void MoveHero(float delta)
    {
        Vector2 keys = WalkDirection(ref delta);
        // Pushing towards a selected door on its final tile confirms the
        // crossing. Any other heading still takes over on this frame.
        if (keys != Vector2.Zero && !WalkingHomeToRest && FinishingDoorApproach(keys)) keys = Vector2.Zero;
        _moving = false;
        float pace = keys == Vector2.Zero && _errandWalk is { } errand ? ErrandPace(errand) : HeroSpeed;
        if (pace <= 0f) return;
        Vector2 move = WalkStep(keys);
        if (move == Vector2.Zero)
        {
            ShowDetour();
            return;
        }

        float speed = pace * (_street[Index(TileOf(_hero))] ? 1f : 0.8f);
        if (_checkingShelf && _pendingDoor == _stallHall && _cartPorter is { Indoors: false })
            speed = Math.Min(speed, HeroSpeed * .89f);
        else if (_outboundRoad?.Sortie != null) speed = SortiePace(speed);
        else if (_walkingToPlaza && !_run!.Time.Running)
        {
            // Keep the march brisk on long streets. Take the last few steps
            // at walking pace so the player can still turn aside at the door.
            if (ApproachingDoor || _returningToLoad != null)
                speed *= Mathf.Lerp(.76f, 1.28f, Mathf.SmoothStep(18f, 85f, StreetDistanceLeft()));
            else speed *= 1.28f;
        }
        if (_joinedWatch) speed = WatchPace(speed);
        if (_followingFish && _fishVisit is { Carrying: true } walk)
        {
            float gap = _hero.DistanceTo(walk.Cook!.Position);
            if (gap < 13f) return;
            speed = Math.Min(speed, 41f);
        }
        Vector2 travelled = WalkOnTownFloor(move, speed, delta, keys != Vector2.Zero, false, out float previousLegs);
        float distance = travelled.Length();
        distance += previousLegs;
        _moving = distance > 0.001f;
        if (_moving)
        {
            _lastVisitor = null;
            FaceHero(travelled);
            AdvanceTownStride(distance);
        }

        // Off the edge of the plan: out of town.
        if (_hero.X < 1 || _hero.Y < 1 || _hero.X > _plan!.Width * Tile - 1 || _hero.Y > _plan.Height * Tile - 1)
        {
            Leave();
        }
    }

    // Streets and rooms share the field's distance-driven gait and quiet contact policy.
    private void AdvanceTownStride(float distance)
    {
        _distanceFromLanding += distance;
        if (FieldStepCadence.Advance(ref _walked, distance, onLand: true))
        {
            GameAudio.PlayOneOf("footstep0", 4, -28f, 180, 0.06f, first: 0);
        }
    }

    private int Index(Vector2I t) => _plan!.InBounds(t.X, t.Y) ? t.Y * _plan.Width + t.X : 0;

    private bool FollowingResident => _errandWalk is { Following: true, StoppedAt: null };

    private static float ResidentWalkTime(float delta) => Math.Min(delta, 1f / 6f);

    private Vector2 WalkOnTownFloor(Vector2 move, float speed, float delta, bool heldDirection, bool inside)
        => WalkOnTownFloor(move, speed, delta, heldDirection, inside, out _);

    private Vector2 WalkOnTownFloor(Vector2 move, float speed, float delta, bool heldDirection, bool inside,
        out float previousLegs)
    {
        previousLegs = 0f;
        Vector2 before = _hero;
        Vector2 legStart = _hero;
        bool follow = !inside && !heldDirection && FollowingResident;
        speed *= _run!.Time.LocalWalkMultiplier;
        float timeLeft = follow ? ResidentWalkTime(delta) : Math.Min(delta, 0.1f);
        float targetLeft = move.Length();
        Vector2 direction = move / targetLeft;

        // At high speeds consume the frame in short collision steps before checking arrival.
        while (timeLeft > 0f && (heldDirection || targetLeft > 0f))
        {
            float stepTime = Math.Min(timeLeft, 4f / speed);
            if (follow) stepTime = Math.Min(stepTime, 1f / 30f);
            float distance = TownWalkDistance.Step(speed, stepTime, targetLeft, heldDirection);
            Vector2 step = direction * distance;
            Vector2 previous = _hero;
            Vector2 next = _hero + new Vector2(step.X, 0f);
            if (inside ? !RoomBlocked(next) : !HeroBlocked(next))
            {
                _hero = next;
            }

            next = _hero + new Vector2(0f, step.Y);
            if (inside ? !RoomBlocked(next) : !HeroBlocked(next))
            {
                _hero = next;
            }

            if (_hero == previous)
            {
                break;
            }

            targetLeft = TownWalkDistance.RemainingAfterStep(targetLeft, distance, heldDirection);
            timeLeft -= targetLeft == 0f ? distance / speed : stepTime;

            // Only consume intermediate stones, never the final interaction.
            // A blocked axis may have left us short of the intended corner.
            if (targetLeft > 0f || timeLeft <= 0f || _walkPath.Count < 2
                || !_hero.IsEqualApprox(_walkPath[0])) continue;
            if (!follow && (inside || heldDirection || !ContinueStraight(legStart, direction))) break;
            _walkPath.RemoveAt(0);
            previousLegs += legStart.DistanceTo(_hero);
            legStart = _hero;
            move = _walkPath[0] - _hero;
            targetLeft = move.Length();
            direction = move.Normalized();
        }

        CheckStuck(before, delta);
        return _hero - legStart;
    }

    // At walking pace a tile can end partway through a frame. Spend the
    // remainder only along the same street. Keep the next frame for turns,
    // changes of footing and interactions that choose their own last step.
    private bool ContinueStraight(Vector2 start, Vector2 direction)
    {
        if (_houseWalk >= 0 || _walkingWithGuard || _joinedWatch || _followingFish
            || _checkingShelf || _outboundRoad?.Sortie != null || _errandWalk != null) return false;
        Vector2 next = _walkPath[1] - _hero;
        return direction.Dot(next) > 0f && Mathf.IsZeroApprox(direction.Cross(next))
            && _street[Index(TileOf(start))] == _street[Index(TileOf(_hero))];
    }

    private bool HeroBlocked(Vector2 feet) =>
        BlockedAt(feet + new Vector2(-3, -2)) || BlockedAt(feet + new Vector2(3, -2))
        || BlockedAt(feet + new Vector2(-3, 0)) || BlockedAt(feet + new Vector2(3, 0));

    /// <summary>Puts the people who stand in the region and a crowd of townsfolk into the streets.</summary>
    private void PeopleIntoStreets(int host, Vector2? reserved, int searcher)
    {
        ResetStallQueue();
        _shiftWalk = null;
        _innBreak = null;
        _joinLunch = false;
        _npcs.Clear();
        _barks.Clear();
        CampaignWorld world = _run!.World;
        _grainCrew = _marketDoor.HasValue ? _run.MarketGrain(_region) : null;
        int count = PlaceStreetPair(_run, entering: true);
        PlaceStreetCompanions();
        if (searcher >= 0 && !_npcs.Exists(n => n.Id == searcher)
            && world.CharacterById(searcher) is { } hand && CanShowResident(hand))
        {
            AddNamedResident(hand);
            count++;
        }
        count += AddRoadAcquaintances(_run);
        if (count < ResidentSlots && PassGuestHere() is { } visitor && !_npcs.Exists(n => n.Id == visitor.Person.Id))
        {
            AddNamedResident(visitor.Person);
            count++;
        }
        if (count < ResidentSlots && AddHomecomingResident(_run, volunteer: true))
            count++;
        count += AddSagaResidents(ResidentSlots - count);
        if (count < ResidentSlots && AddHomecomingResident(_run, volunteer: false))
            count++;
        if (count < ResidentSlots && AddKitchenGuest(_run))
            count++;
        if (_marketDoor.HasValue)
        {
            if (count < ResidentSlots && _run.HeroMode && _run.Hero is { } hero
                && DeliveryAtCart(world, hero) is { } last
                && world.CharacterById(last.Partner) is { } partner && CanShowResident(partner)
                && !_npcs.Exists(n => n.Id == partner.Id))
            {
                AddNamedResident(partner);
                count++;
            }
            count += PlaceGrainCrew(world, ResidentSlots - count);
            foreach (Character person in world.People)
            {
                if (count >= ResidentSlots)
                {
                    break;
                }
                if (person.Region == _region && CanShowResident(person) && !_npcs.Exists(npc => npc.Id == person.Id)
                    && (world.IsWorkingMarketShift(person) || RecentMarketAidWitness(person.Id).HasValue))
                {
                    AddNamedResident(person);
                    count++;
                }
            }
        }
        // Keep room for the local meeting the party, after all scheduled work and visits.
        if (host >= 0 && count < ResidentSlots && !_npcs.Exists(n => n.Id == host)
            && world.CharacterById(host) is { } greeter && CanShowResident(greeter))
        {
            AddNamedResident(greeter);
            count++;
        }
        count += PlaceStranded(_run, entering: true);
        if (count < ResidentSlots && InviteMarketHand(world)) count++;
        foreach (Character person in world.People)
        {
            if (count >= ResidentSlots)
            {
                break;
            }

            if (!CanShowResident(person) || _npcs.Exists(npc => npc.Id == person.Id))
            {
                continue;
            }

            AddNamedResident(person);
            count++;
        }

        // Keep resident identities separate from the varying number of
        // visitors. The usual nine local slots still come before the crowd.
        if (_sprites is { FolkLooks.Count: > 0 } sprites)
        {
            int crowd = LocalCrowd(world.TownTier(_region), world.RealmOf(_region).Development);
            ContentId culture = world.RegionData(_region).Culture;
            List<Vector2I> homes = HomeDoors();
            var remembered = ReturningHouseholds(crowd, homes, sprites.FolkLooks.Count);
            for (int i = 0; i < crowd; i++)
            {
                // Always consume the original draws, including work and home.
                // Restoring a neighbour must not move everyone after them.
                int look = _rng.Next(sprites.FolkLooks.Count);
                var bearer = remembered?[i];
                var folk = new Npc(-1, culture, bearer?.Look ?? look)
                {
                    Householder = true,
                    Serial = bearer?.Serial ?? ResidentSlots + i,
                    Position = SpacedStreetSpawn(near: i < crowd / 2, reserved),
                    Wait = (float)_rng.NextDouble() * 3f,
                };
                if (homes.Count > 0)
                {
                    folk.Home = homes[_rng.Next(homes.Count)];
                }

                AssignWork(folk);
                if (IsGatePassage(TileOf(folk.Position))) folk.Wait = 0f;
                if (bearer != null) RestoreHousehold(folk, bearer);
                _npcs.Add(folk);
            }
            SettleLegacyHomes(homes);
        }
    }

    private List<Vector2I> HomeDoors()
    {
        var doors = new List<Vector2I>();
        foreach (Placed placed in _placed)
        {
            if (placed.Lot is { } lot && placed.Door is { } door && _defs[lot.Structure].Shape is StructureShape.House or StructureShape.Townhouse or StructureShape.Mansion && _plan!.InBounds(door.X, door.Y))
            {
                doors.Add(new Vector2I(door.X, door.Y));
            }
        }

        return doors;
    }

    /// <summary>Keep the entrance crowd readable without changing how homes, trades or routes are picked.</summary>
    private Vector2 SpacedStreetSpawn(bool near, Vector2? reserved = null)
    {
        Vector2 at = RandomStreetPoint(near);
        if (OpenAt(at))
        {
            return at;
        }

        Vector2I centre = TileOf(at);
        TownPlan plan = _plan!;
        for (int radius = 1; radius <= 2; radius++)
        {
            foreach ((int dx, int dy) in Steps)
            {
                Vector2I tile = centre + new Vector2I(dx * radius, dy * radius);
                if (!plan.InBounds(tile.X, tile.Y) || !_street[Index(tile)])
                {
                    continue;
                }

                Vector2 candidate = TileCentre(tile);
                if (OpenAt(candidate))
                {
                    return candidate;
                }
            }
        }

        return at;

        bool OpenAt(Vector2 point)
        {
            const float minimumGapSquared = Tile * Tile;
            // Seed the crowd around the remembered visitor's place.
            if (reserved?.DistanceSquaredTo(point) < minimumGapSquared
                || point.DistanceSquaredTo(_hero) < minimumGapSquared
                || _streetMeeting is { } pair && point.DistanceSquaredTo(TileCentre(pair.Lane)) < 36f * 36f)
            {
                return false;
            }

            foreach (Npc other in _npcs)
            {
                if (!other.Indoors && other.Position.DistanceSquaredTo(point) < minimumGapSquared)
                {
                    return false;
                }
            }

            return true;
        }
    }

    private Vector2 RandomStreetPoint(bool near = false)
    {
        TownPlan plan = _plan!;
        Vector2I around = TileOf(Inside ? _streetHero : _hero);
        for (int tries = 0; tries < 200; tries++)
        {
            int x = near ? around.X + _rng.Next(-14, 15) : _rng.Next(plan.Width);
            int y = near ? around.Y + _rng.Next(-8, 9) : _rng.Next(plan.Height);
            if (plan.InBounds(x, y) && _street[y * plan.Width + x])
            {
                return TileCentre(new Vector2I(x, y)) + new Vector2(_rng.Next(-5, 6), _rng.Next(-4, 3));
            }
        }

        return TileCentre(new Vector2I(plan.CenterX, plan.CenterY));
    }

    /// <summary>Path between tiles, by street unless open yards are allowed. Empty when there is no way.</summary>
    private List<Vector2I> PathTo(Vector2I from, Vector2I to, bool streetsOnly = true, int avoid = -1, bool local = false)
    {
        TownPlan plan = _plan!;
        var path = new List<Vector2I>();
        if (from == to || !plan.InBounds(from.X, from.Y) || !plan.InBounds(to.X, to.Y))
        {
            return path;
        }

        int start = from.Y * plan.Width + from.X;
        int goal = to.Y * plan.Width + to.X;
        if (_streetParents.Length != plan.Tiles.Length)
        {
            _streetParents = new int[plan.Tiles.Length];
        }

        int[] came = _streetParents;
        Array.Fill(came, -1);
        Queue<int> queue = _streetFrontier;
        queue.Clear();
        queue.Enqueue(start);
        came[start] = start;
        while (queue.Count > 0)
        {
            int i = queue.Dequeue();
            if (i == goal)
            {
                break;
            }

            int x = i % plan.Width;
            int y = i / plan.Width;
            foreach ((int dx, int dy) in Steps)
            {
                int nx = x + dx;
                int ny = y + dy;
                if (!plan.InBounds(nx, ny))
                {
                    continue;
                }

                int n = ny * plan.Width + nx;
                if (n != avoid && came[n] < 0 && (streetsOnly ? _street[n] || n == goal : !_blocked[n])
                    && (!local || IsLocalStep(new Vector2I(nx, ny))))
                {
                    came[n] = i;
                    queue.Enqueue(n);
                }
            }
        }

        if (came[goal] < 0)
        {
            return path;
        }

        for (int i = goal; i != start; i = came[i])
        {
            path.Add(new Vector2I(i % plan.Width, i / plan.Width));
        }

        path.Reverse();
        return path;
    }

    private static readonly (int, int)[] Steps = { (1, 0), (-1, 0), (0, 1), (0, -1) };

    private void MoveNpcs(float delta)
    {
        UpdateWatch(delta);
        CheckGateHost();
        _streetCompanions.Clear();
        bool dark = Daylight.IsNight(Hour);
        foreach (Npc npc in _npcs)
        {
            npc.SaidFor -= delta;
            npc.Moving = false;
            if (npc.InWorkshop || npc.Dining || StepCartPorter(npc, delta)) continue;
            if (npc == _pendingNpc && CanWaitForVisitor(npc))
            {
                npc.FaceAlong(_hero - npc.Position);
                continue;
            }
            if (npc == _gateHost) { LeadGateWalk(npc, delta); continue; }
            if (WalkWithWatch(npc) || WalkToMeasure(npc, delta)) continue;
            if (WalkToTable(npc, delta)) continue;
            if (_streetMeeting is not null && WalkToMeeting(npc, delta))
                continue;
            if (npc == _hearthNeighbour && (_streetMeeting?.Pair.Account != null || WaitingForIntroduction(npc)))
                continue;
            if (WalkFishSupper(npc, delta)) continue;
            if (StepDelivery(npc, delta) || MeetAtStall(npc, delta) || StepOrdinaryFolk(npc, delta, dark)) continue;
            if (StepSearchShift(npc, delta) || WalkToGate(npc, delta)) continue;
            if (JoinsStreetWalk(npc))
            {
                _streetCompanions.Add(npc);
                continue;
            }
            if (KeepAtWork(npc, delta))
            {
                continue;
            }

            bool night = OffDuty(npc, dark);

            // The watch comes out at dusk somewhere in the streets and goes off at dawn.
            if (npc.Role == NpcRole.Watch)
            {
                if (night)
                {
                    npc.Indoors = true;
                    continue;
                }

                if (npc.Indoors)
                {
                    npc.Indoors = false;
                    npc.Position = RandomStreetPoint();
                    npc.Path.Clear();
                }
            }

            // Townsfolk go home at dusk and come back out at dawn; the people with names keep their own hours.
            if (npc.Id < 0 && npc.Home is { } home)
            {
                if (night && npc.Indoors)
                {
                    continue;
                }

                if (night && !npc.Homeward)
                {
                    npc.Homeward = true;
                    npc.Wait = (float)_rng.NextDouble() * 4f;
                    npc.Path = PathTo(TileOf(npc.Position), home);
                }
                else if (!night && npc.Indoors)
                {
                    npc.Indoors = false;
                    npc.Homeward = false;
                    npc.Position = TileCentre(home);
                    npc.Wait = (float)_rng.NextDouble() * 6f;
                    npc.Path.Clear();
                }
                else if (!night && npc.Homeward)
                {
                    npc.Homeward = false;
                    npc.Path.Clear();
                }
            }

            if (_approachingLead?.Speaker == npc && !npc.Homeward && !npc.Indoors)
            {
                npc.FaceAlong(_hero - npc.Position);
                continue;
            }
            if (npc.Wait > 0)
            {
                npc.Wait -= delta;
                continue;
            }

            npc.NewsAtHand = false;
            if (npc.OnNewsRoute && npc.Position.DistanceSquaredTo(_hero) < 83f * 83f)
                CallFromPass(npc);
            // Let the visitor stop within E range, but never follow a moving player.
            if (npc.OnNewsRoute && (npc.Path.Count == 0 || npc.Position.DistanceSquaredTo(_hero) < 12f * 12f))
            {
                npc.OnNewsRoute = false;
                if (npc.Talked == 0 && npc.Position.DistanceSquaredTo(_hero) < 12f * 12f)
                {
                    npc.Path.Clear();
                    npc.FaceAlong(_hero - npc.Position);
                    npc.Wait = 4f;
                    npc.NewsAtHand = true;
                    continue;
                }
            }

            if (npc.Path.Count == 0)
            {
                if (npc.PaidMarketShift)
                {
                    FaceMarketWork(npc);
                    continue;
                }

                if (npc.Homeward)
                {
                    npc.Indoors = true;
                    continue;
                }

                if (npc.BringingNews && !Inside && !Building && !InnOpen && AcceptsWorldInput && BringWatchNews(npc))
                    continue;

                // Keep the measure by the door until the day or the
                // resident's duties change. CheckHostTrip owns that release.
                if (CarriesTablewareOrRice(npc)) continue;

                if (StartStint(npc))
                {
                    continue;
                }

                Vector2I from = TileOf(npc.Position);
                Vector2I to = NextGoal(npc);
                npc.Path = PathTo(from, to);
                npc.Wait = npc.Role == NpcRole.Watch ? 0.5f + (float)_rng.NextDouble() : 1f + (float)_rng.NextDouble() * 4f;
                npc.Jitter = new Vector2(_rng.Next(-5, 6), _rng.Next(-4, 3));
                // An unreachable destination waits for another trip, just like a pause on arrival.
                continue;
            }

            float pace = npc.OnNewsRoute ? 1.8f : npc.Id < 0 ? 1f : 0.8f;
            if (npc == _hostTrip?.Walker && (!AcceptsWorldInput || _chatNpc == npc)) continue;
            WalkNpcRoute(npc, NpcSpeed * pace * delta);
            if (npc == _hostTrip?.Walker && npc.Path.Count == 0) RestAfterWalk(npc);
        }
        WalkStreetCompanions(delta);
    }

    private static void WalkNpcRoute(Npc npc, float distance)
    {
        var budget = new WaypointTravelBudget(distance);
        while (npc.Path.Count > 0 && budget.Remaining > 0f)
        {
            Vector2 target = TileCentre(npc.Path[0]) + npc.Jitter;
            Vector2 toward = target - npc.Position;
            float remaining = toward.Length();
            float travel = budget.Take(remaining, out bool reached);
            if (travel > 0f)
            {
                Vector2 step = reached ? toward : toward * (travel / remaining);
                npc.FaceAlong(step);
                npc.Position = reached ? target : npc.Position + step;
                npc.Walked += travel;
                npc.Moving = true;
            }

            if (!reached)
            {
                break;
            }
            npc.Path.RemoveAt(0);
        }
    }

    // ---------------------------------------------------------------- doors and people

    private Placed? FindNearbyDoor(Vector2 feet)
    {
        Placed? nearest = null;
        float best = 11f;
        foreach (Placed placed in _townDoors)
        {
            float distance = TileCentre(placed.Door!.Value).DistanceTo(feet);
            if (distance < best)
            {
                best = distance;
                nearest = placed;
            }
        }
        return nearest;
    }

    private void UpdatePrompts()
    {
        _atDoor = null;
        _atBoard = false;
        _atTideStaff = false;
        _atSpot = null;
        _atGate = false;
        _nearNpc = null;
        if (Building)
        {
            _townActionCaption!.Hide();
            return;
        }

        Vector2I here = TileOf(_hero);
        _atDoor = FindNearbyDoor(_hero);
        if (_musterAtSill is { } last && _atDoor != last.Door) _musterAtSill = null;

        _atBoard = _atDoor is null && _board is { } board && board.DistanceTo(_hero) < 14f;
        _atGate = _atDoor is null && !_atBoard && IsTownExit(here);

        if (_atDoor is null && !_atBoard)
        {
            _atSpot = SpotNear();
        }

        _atTideStaff = _atDoor is null && !_atGate && !_atBoard && _atSpot is null
            && _tideStaff is { } staff && staff.Approach.DistanceSquaredTo(_hero) < 13f * 13f;
        if (_atDoor is null && !_atGate && !_atBoard && _atSpot is null && !_atTideStaff)
        {
            float best = 14f;
            foreach (Npc npc in _npcs)
            {
                if (npc.Indoors || npc == _cartPorter)
                {
                    continue;
                }

                // A named person is worth stepping past a passer-by for.
                float d = npc.Position.DistanceTo(_hero) + (npc.Id < 0 && npc != _hearthNeighbour ? 4f : 0f);
                if (npc.Talked == 0 && (d < 14f && WaitingToSpeak(npc)
                    || npc == _gateHost && d < 22f && OpenHostLane(_hero, npc.Position)))
                {
                    _nearNpc = npc;
                    break;
                }
                if (d < best)
                {
                    best = d;
                    _nearNpc = npc;
                }
            }
        }

        if (_pausedDoor.HasValue) return;
        if (_waitingOutside is { } wait)
        {
            string visitor = _run!.PersonName(wait.Contact);
            ShowTownAction(Loc.IsEnglish ? $"E Stop waiting for {visitor}" : $"E {visitor} 기다리기 중단",
                ToView(_hero) + Vector2.Down * 9f, below: true);
            return;
        }
        if (_streetSquare != SquareStop.None && _walkPath.Count != 0)
        {
            ShowSquareWalk();
            return;
        }
        string? text = _atDoor is { } at
            ? "E " + (at == _homeDoor ? Loc.T("내 집") : LifeText.Venue(at.Venue!))
            : _atBoard
                ? Loc.T("E 방(榜) 보기 (소문, 수배, 알림)")
            : _atSpot is { } spotHere
                ? SpotPrompt(spotHere)
            : _atTideStaff
                ? Loc.T("E 물때표 읽기")
            : _atGate
                ? "E " + Loc.T("들판")
                : null;
        string? workNotice = null;
        if (text is null && _nearNpc is null)
        {
            text = NearbyReliefCargo();
            if (text is null)
            {
                workNotice = NearbyCityWork();
                text = workNotice;
            }
        }
        // E can resume a deliberately chosen conversation from the same spot.
        // Doors, nearby work and people already within normal reach have priority.
        if (_lastVisitor is { } met)
        {
            if (!WithinMeetingGap(met) || !_npcs.Contains(met) || (met.Id >= 0 && !ResidentStillHere(met)))
                _lastVisitor = null;
            else if (text is null && _nearNpc is null)
                _nearNpc = met;
        }
        // The guest may stop on the far side of the inn step. Use normal
        // speaking range only across open paving, after closer actions.
        if (text is null && _nearNpc == null && _hostTrip is { Walker: var guest } && TavernWith(guest) != null)
            _nearNpc = guest;
        if (text is null && VisitedSill != null && _houseWalk < 0
            && OnPorch(_houseVisit) is { } neighbour && neighbour.Position.DistanceTo(_hero) < ChatReach
            && OpenHostLane(_hero, neighbour.Position))
            _nearNpc = neighbour;
        if (text is null && _nearNpc == null) _nearNpc = WaitingByGate;
        if (text is null && _personalLoad && (_nearNpc == null || _nearNpc.Id < 0 && !WaitingToSpeak(_nearNpc))
            && (_unloader ?? NearbyDeliveryPartner()) is { Talked: 0 } porter
            && (WithinMeetingGap(porter) || _showingCart && BesideOurCart
                && _hero.DistanceTo(porter.Position) <= ChatReach && OpenHostLane(_hero, porter.Position)))
            _nearNpc = porter;
        if (text is null && _nearNpc is null && !AtFoodStall) _nearNpc = _waitingWelcome;
        if (WalkingHomeToRest)
        {
            ShowWalkHome();
            return;
        }
        if (_gateCrossing is { Escort: not null } && _walkPath.Count > 0 && CanOpenTownGuide)
        {
            ShowTownAction(Loc.IsEnglish ? "E Stop    Guard the cart" : "E 멈춤    수레 호위",
                ToView(_hero) + Vector2.Down * 10f, below: true);
            return;
        }
        if (ShowFirstWalk() || ShowMissionWalk()) return;
        if (CrossingWithBasket)
        {
            ShowTownAction(Loc.IsEnglish ? "E Stop" : "E 멈춤", ToView(_hero) + Vector2.Down * 10f, below: true);
            return;
        }
        if (WorkTrail is { } onDuty)
        {
            string nameAtWork = FolkName(onDuty);
            string venue = LifeText.Venue(onDuty.Trade!);
            ShowTownAction(Loc.IsEnglish ? $"E Stop    {nameAtWork} → {venue}" : $"E 멈춤    {nameAtWork} → {venue}",
                ToView(_hero) + Vector2.Down * 10f, below: true);
            return;
        }
        if (StreetPartner is { } walker)
        {
            if (FollowingToInn)
            {
                ShowTableEntry(walker);
                return;
            }
            if (_errandWalk == null && WorkDoorWith(walker) != null)
            {
                _nearNpc = walker;
                UpdateNpcActionCaption();
                return;
            }
            string walkerName = walker.Id >= 0 ? _run!.PersonName(walker.Id) : FolkName(walker);
            string call = Loc.IsEnglish ? $"E Call {walkerName}" : $"E {walkerName} 부르기";
            ShowTownAction(WalkingAfterWork(walker) ? $"{call} → {AfterWorkPlace(walker)}" : call,
                ToView(_hero) + Vector2.Down * 10f, below: true);
            return;
        }
        if (LunchDoor != null)
        {
            ShowTownAction(Loc.IsEnglish ? "E Enter the inn" : "E 주막 들어가기",
                ToView(_hero) + Vector2.Down * 10f, below: true);
            return;
        }
        if (_contactCaption is { } caption && CanOpenTownGuide)
        {
            ShowTownAction(caption, ToView(_hero) + Vector2.Down * 9f, below: true);
            return;
        }
        if (_carryingToHall && _walkingToPlaza && _walkPath.Count > 0 && CanOpenTownGuide)
        {
            ShowTownAction(Loc.IsEnglish ? "E Stop  Carry sacks inside" : "E 멈춤  안으로 짐 나르기",
                ToView(_hero) + Vector2.Down * 10f, below: true);
            return;
        }
        if (NearGuidedDoor && !_meetInstructor)
        {
            if (GuestAtSill is { } diner) ShowTableEntry(diner);
            else ShowKeeperWalk(_pendingDoor?.Venue, _meetOnArrival);
            return;
        }
        if (_joinedWatch && CarryGrain && _walkingToPlaza && _walkPath.Count > 0 && !InnOpen)
        {
            ShowTownAction(Loc.IsEnglish ? "E Stop    Bring grain to market" : "E 멈춤    장터로 쌀 나르기",
                ToView(_hero) + Vector2.Down * 10f, below: true);
            return;
        }
        if (_walkingToPlaza && _walkPath.Count > 0 && CanOpenTownGuide &&
            (_walkingToStall ? _stallHall : _pendingDoor) is { } target && TownDoorName(target) is { } name)
        {
            ShowTownAction(Loc.IsEnglish ? $"E Stop    {name}" : $"E 멈춤    {name}",
                ToView(_hero) + Vector2.Down * 10f, below: true);
            return;
        }
        if (InnOpen || Chatting || _walkingToPlaza || _followingFish || _lanternWalk?.Table?.Stage == TableStage.Story
            || (_walkingWithGuard && _atDoor?.Venue != "tavern"))
        {
            _townActionCaption!.Hide();
        }
        else if (AtFoodStall) ShowFoodOffer();
        else if (TableHint(text) is { } supper)
        {
            ShowTownAction(supper, ToView(_hero) + Vector2.Down * 9f, true);
        }
        else if (BesideLantern)
        {
            string help = "Shift+E  " + Loc.T("등불 따라 주막까지");
            if (text is not null) help = text + "    " + help;
            ShowTownAction(help, ToView(_hero) + Vector2.Down * 7f, true);
        }
        else if (FishAction() is { } action)
        {
            ShowTownAction(text == null ? action : text + "    " + action, ToView(_hero) + Vector2.Down * 9f, true);
        }
        else if (BesideOurCart)
        {
            if (text == null && _nearNpc is { } nearby)
            {
                if (_npcActionStamp != (nearby, _run!.World.Tick, Loc.Language, nearby.PaidMarketShift))
                    UpdateNpcActionCaption();
                text = "E " + _npcActionText;
            }
            string actionKey = Loc.IsEnglish ? "Shift+E  Check sacks" : "Shift+E  짐 보러 가기";
            ShowTownAction(text == null ? actionKey : text + "    " + actionKey, ToView(_hero) + Vector2.Down * 9f, true);
        }
        else if (workNotice == null && (AtRestWithPost ||
            ((_pausedSortie != null || _pausedContact != null) && !_moving && CanOpenTownGuide && _pendingNpc == null)))
        {
            if (text == null && _nearNpc is { } npc)
            {
                if (_npcActionStamp != (npc, _run!.World.Tick, Loc.Language, npc.PaidMarketShift))
                    UpdateNpcActionCaption();
                text = "E " + _npcActionText;
            }
            if (_pausedContact is int person)
            {
                string contactName = _run!.PersonName(person);
                string contactAction = _run.WorkMeeting(_region) is { } meeting && meeting.Contact == person
                    && meeting.MeetingTick > _run.World.Tick ? WaitForName(contactName, meeting.MeetingTick)[2..]
                    : Loc.IsEnglish ? $"Meet {contactName}" : $"{contactName} 만나러 가기";
                ShowRoadChoice(text, contactAction);
            }
            else if (_pausedSortie != null) ShowHaltedCompany(_pausedSortie, text);
            else ShowPostActions(text);
        }
        else if (ShowShiftWalk(text)) return;
        else if (text is not null)
        {
            if (ShowSharedDoor(text)) return;
            bool below = workNotice is not null || _lanternWalk is { Stage: WalkStage.Home or WalkStage.Leading };
            ShowTownAction(text, ToView(_hero) + new Vector2(0f, below ? 4f : -(SpriteSize + 2f)), below);
        }
        else
        {
            UpdateNpcActionCaption();
        }
    }

    private bool IsTownExit(Vector2I at)
    {
        if (_plan is not { } plan || !plan.InBounds(at.X, at.Y))
        {
            return false;
        }
        TownTile tile = plan[at.X, at.Y];
        return tile == TownTile.Gate || (TownPlan.IsStreet(tile) && (at.X >= plan.Width - 2
            || (!plan.Walled && (at.X <= 1 || at.Y <= 1 || at.Y >= plan.Height - 2))));
    }

    private void Interact(bool meetInstructor = false)
    {
        if (_atDoor is { } door)
        {
            if (door == _homeDoor)
            {
                OpenHomeDoor(door);
            }
            else
            {
                EnterInterior(door, meetInstructor);
            }
        }
        else if (_atBoard)
        {
            ReadBoard();
        }
        else if (_atSpot is { } spot)
        {
            SearchSpot(spot);
        }
        else if (_atTideStaff)
        {
            ReadTideStaff();
        }
        else if (_atGate)
        {
            GameAudio.Play("creak1", -12f, 150);
            VenueEntered?.Invoke("wilds");
        }
        else if (_nearNpc is { } resident)
        {
            SpeakToResident(resident);
        }
        else if (NearbyReliefCargo() is null)
        {
            OpenNearbyCityWork();
        }
    }

    private void SpeakToResident(Npc npc)
    {
        if (_lastVisitor != npc) _lastVisitor = null;
        if (WalkToLunchTogether(npc)) return;
        if (npc.Id < 0)
        {
            if (_rice is { Served: true } measure && measure.Neighbour == npc) measure.Greeted = true;
            if (npc != _hearthNeighbour)
            {
                StartChat(npc, PorchGreeting(npc) ?? SearchShiftGreeting(npc) ?? AfterWorkGreeting(npc));
                InviteToLunch(npc);
            }
            else if (HearthNeighbourGreeting() is { } line)
                StartChat(npc, line);
        }
        else if (ResidentStillHere(npc))
        {
            GreetHost(npc);
            var welcome = PassGreeting(npc) ?? FirstHomecomingGreeting(npc) ?? SearchShiftGreeting(npc);
            if (welcome == null && BeginWorkGreeting(npc)) return;
            if ((welcome ?? DeliveryGreeting(npc)) is { } greeting)
            {
                StartChat(npc, greeting);
                return;
            }
            if (_chatNpc is { Id: >= 0 })
                EndChat();
            GameAudio.Play("select_001", -12f, 150);
            PersonMet?.Invoke(npc.Id);
        }
    }

    // ---------------------------------------------------------------- drawing

    private void PaintWorld(Node2D canvas)
    {
        if (!Active || _run is null || _plan is null || _sheets is null)
        {
            return;
        }

        if (Inside)
        {
            PaintInterior(canvas);
            PaintFixtures(canvas, (float)GetProcessDeltaTime());
            return;
        }

        if (_ground is not null)
        {
            canvas.DrawTexture(_ground, Vector2.Zero);
        }

        var view = new Rect2(_camera - new Vector2(48, 48), new Vector2(Width / _zoom + 96, Height / _zoom + 140));
        PaintWater(canvas, view);
        PaintTideStaff(canvas, view);
        PaintSeasonGround(canvas, view);
        if (Building)
        {
            PaintBuilderUnder(canvas);
        }

        var order = new List<(float Y, int Kind, int Index)>();
        for (int i = 0; i < _placed.Count; i++)
        {
            Placed p = _placed[i];
            if (view.Intersects(new Rect2(p.Position, new Vector2(p.Sprite.Width, p.Sprite.Height))))
            {
                order.Add((p.FeetY, 0, i));
            }
        }

        PaintCastShadows(canvas, order);
        _purseHits.Clear();
        _flatRiceCarrier = null;
        _hostLanternFrame = null;
        _warmBowls.Clear();
        ClearWorkGear();
        DrawFlatWatchTrail(canvas);
        DrawFlatHouseTracks(canvas);
        DrawFlatStreetWalk(canvas);
        if (!Building)
            for (int i = 0; i < _doorBowls.Length; ++i)
                if (_doorBowls[i] is { } feet && view.HasPoint(feet)) order.Add((feet.Y, 12, i));
        OrderDoorTools(order, view);
        OrderFishSupper(order);
        if (!Building) OrderGrainLoad(order, view);
        ClearTraderHit();
        if (!Building) OrderTownCompany(order);
        if (!Building) OrderSquareGuards(order);
        if (!Building && _secondTrader is { } trader) order.Add((trader.Feet.Y, 17, 0));
        if (!Building && _vanguard is { } scout) order.Add((scout.Feet.Y, 11, 0));
        if (_stall is { } booth) order.Add((booth.Y, 9, 0));
        if (!Building && _watchCart is { } convoy)
        {
            order.Add((convoy.Feet.Y, 14, 0));
            order.Add((convoy.Guard.Position.Y, 15, 0));
        }
        if (!Building && _lanternWalk is { } returning) order.Add((returning.Bearer.Position.Y, 6, 0));
        for (int i = 0; i < _npcs.Count; i++)
        {
            Npc npc = _npcs[i];
            if (!npc.Indoors && view.HasPoint(npc.Position))
            {
                order.Add((npc.Position.Y, 1, i));
            }
        }

        for (int i = 0; i < _critters.Count; i++)
        {
            Critter c = _critters[i];
            if (view.HasPoint(c.Position) && !(c.Kind == Beast.Chicken && Daylight.IsNight(Hour)))
            {
                order.Add((c.Position.Y, 3, i));
            }
        }

        Character? hero = _run.Hero;
        if (hero is not null && !Building)
        {
            order.Add((_hero.Y + 0.1f, 2, 0));
        }

        if (_board is { } boardAt && view.HasPoint(boardAt))
        {
            order.Add((boardAt.Y, 4, 0));
        }

        for (int i = 0; i < _gateFlags.Count; i++)
        {
            if (view.HasPoint(_gateFlags[i].Foot))
            {
                order.Add((_gateFlags[i].FeetY, 5, i));
            }
        }

        order.Sort((a, b) => a.Y != b.Y ? a.Y.CompareTo(b.Y) : a.Kind.CompareTo(b.Kind));
        foreach ((float _, int kind, int index) in order)
        {
            switch (kind)
            {
                case 0:
                    DrawPlaced(canvas, _placed[index]);
                    break;
                case 1:
                    Npc n = _npcs[index];
                    if (n == _hoverNpc)
                    {
                        canvas.DrawArc(n.Position - new Vector2(0, 1), 8f * PersonScale, 0, Mathf.Tau, 16, new Color(UiPalette.Cream, 0.85f), 1f);
                    }

                    DrawPerson(canvas, n.Culture, n.Position, n.FaceLeft, n.Walked, n.Moving,
                        look: n.Look, person: n.Id >= 0 && n.Look < 0 ? _run!.World.CharacterById(n.Id) : null,
                        trade: StreetCostume(n), rear: n.FaceRear, workPose: StreetMarketWorkPose(n),
                        paletteSeed: n.Id >= 0 ? n.Id : n.Serial);
                    if (HasWatchLoad(n)) DrawFlatLoad(canvas, n);
                    else if (!Building && (HoldingHostLight(n) || CarriesRoadBundle(n))) DrawFlatHostGear(canvas, n);
                    else if (!Building && CarriesTablewareOrRice(n))
                        StageRiceCarrier(null, canvas, n, n.FaceLeft, n.FaceRear, Colors.White);
                    else if (!Building && HasWarmBowl(n))
                        StageWarmBowl(null, canvas, n, n.FaceLeft, n.FaceRear, Colors.White);
                    else if (!Building && ShowsWorkGear(n))
                        StageWorkGear(null, canvas, n, n.FaceLeft, n.FaceRear, Colors.White);
                    else if (StreetReceipt(n) is { } pay)
                    {
                        CompanyPurse.Draw(canvas, _hero, n.Position, pay, PayElapsed(n));
                        _purseHits.Add((n, n.Position, CompanyPurse.Hand(_hero, n.Position, pay, PayElapsed(n)) - n.Position));
                    }
                    else if (n.Role == NpcRole.Watch || n.CarriesNewsLight)
                    {
                        DrawWatchLantern(canvas, n);
                    }
                    if (_rice is { } share && WatchSpeaker is { } lead
                        && n == (lead.Position.Y >= share.Neighbour.Position.Y ? lead : share.Neighbour))
                        ShowRiceTransfer(null, canvas);

                    break;
                case 13:
                    PaintDoorTool(canvas, index);
                    break;
                case 12:
                    if (_doorBowls[index] is { } position)
                    {
                        var pottery = DoorBowlArt(index);
                        canvas.DrawTexture(pottery, position - new Vector2(pottery.GetWidth() / 2, pottery.GetHeight()));
                    }
                    break;
                case 17:
                    DrawSquareTrader(null, canvas, Colors.White);
                    break;
                case 18:
                    PaintGrainLoad(canvas, index);
                    break;
                case 16:
                    DrawFlatSquareGuard(canvas, index);
                    break;
                case 11:
                    DrawVanguard(null, canvas, Colors.White);
                    break;
                case 10:
                    DrawTownSoldier(index, null, canvas, Colors.White);
                    break;
                case 9:
                    DrawFlatStall(canvas);
                    DrawMarketPack(null, canvas, Colors.White);
                    DrawShiftSign(null, canvas);
                    break;
                case 7:
                case 8:
                    PaintFishSupper(canvas, kind, index);
                    break;
                case 3:
                    DrawCritter(canvas, _critters[index]);
                    break;
                case 4:
                    DrawBoard(canvas);
                    break;
                case 14:
                    var wagon = TownSpatialView.RallyCartTexture(1, _watchCart!.Aboard);
                    canvas.DrawTextureRect(wagon, FlatCartBounds(_watchCart, wagon), false);
                    break;
                case 15:
                    var guard = _watchCart!.Guard;
                    DrawPerson(canvas, guard.Culture, guard.Position, guard.FaceLeft, guard.Walked, guard.Moving,
                        trade: "watch", rear: guard.FaceRear, unit: _watchCart.Unit);
                    if (_watchCart.Carrying) DrawFlatLoad(canvas, guard);
                    break;
                case 6:
                    Npc bearer = _lanternWalk!.Bearer;
                    DrawPerson(canvas, bearer.Culture, bearer.Position, bearer.FaceLeft, bearer.Walked, bearer.Moving,
                        trade: "watch", rear: bearer.FaceRear, unit: _lanternWalk.Report.GuardReturn!.Value.Unit);
                    break;
                case 5:
                    var flag = _gateFlags[index];
                    DrawGateFlag(canvas, flag.Foot, flag.ToLeft);
                    break;
                default:
                    DrawPerson(canvas, hero!.Culture, _hero, _faceLeft, _walked, _moving, ring: true, person: hero);
                    break;
            }
        }

        PaintGarlands(canvas, view);
        PaintSmoke(canvas, view);
        PaintSigns(canvas, view, TownActionBounds());
        PaintScheduleTalk(canvas);
        if (_walkPath.Count > 0 && !InnOpen)
        {
            float pulse = 3f + Mathf.Sin(_time * 6f) * 1.5f;
            canvas.DrawArc(_walkPath[^1], pulse, 0, Mathf.Tau, 12, new Color(UiPalette.GoldHi, 0.8f), 1f);
        }

        if (hero is not null && !Building && _run.World.IsAsleep(hero))
        {
            float bob = Mathf.Sin(_time * 2f) * 2f;
            canvas.DrawString(PixelFont.Small, new Vector2(_hero.X + 8, _hero.Y - SpriteSize - 2 + bob), "Zz", HorizontalAlignment.Left, -1, PixelFont.SmallSize, UiPalette.Sky);
        }

        if (Building)
        {
            PaintBuilderOver(canvas);
        }
    }

    /// <summary>
    /// Long sun shadows under every standing building, wall and tree, laid on the ground before anything stands up: the
    /// sprite's own silhouette squashed onto the ground and sheared away from the sun, long and westward in the morning,
    /// short at noon, long and eastward towards dusk, gone at night. Drawn first so a shadow never falls over a roof.
    /// </summary>
    private void PaintCastShadows(Node2D canvas, List<(float Y, int Kind, int Index)> order)
    {
        float hour = Hour;
        if (hour < 5.5f || hour > 19.5f)
        {
            return;
        }

        // Fade in after dawn and out before dusk; the sun swings from east to west and climbs to noon.
        float light = Math.Clamp(Math.Min(hour - 5.5f, 19.5f - hour) / 1.5f, 0f, 1f);
        float swing = Math.Clamp((hour - 12.5f) / 6.5f, -1f, 1f);
        float shear = -1.1f * swing;
        float length = 0.36f + 0.44f * MathF.Abs(swing);
        var shade = new Color(0.05f, 0.04f, 0.12f, 0.27f * light);
        foreach ((float _, int kind, int index) in order)
        {
            Placed placed = _placed[index];
            if (kind != 0 || placed.Flat)
            {
                continue;
            }

            TownSprite sprite = placed.Sprite;
            float feet = placed.Position.Y + sprite.Feet;
            Rect2 src = sprite.Source;
            if (sprite.Mirrored)
            {
                src = MirrorFrame.Horizontal(src);
            }

            // p' = (x + shear * (y - feet), feet + length * (y - feet)): the foot row stays put, the top falls away.
            canvas.DrawSetTransformMatrix(new Transform2D(new Vector2(1, 0), new Vector2(shear, length), new Vector2(-shear * feet, feet - length * feet)));
            canvas.DrawTextureRectRegion(sprite.Sheet, new Rect2(placed.Position, sprite.Source.Size), src, shade);
        }

        canvas.DrawSetTransformMatrix(Transform2D.Identity);
    }

    private void DrawPlaced(Node2D canvas, Placed placed)
    {
        TownSprite sprite = placed.Sprite;
        if (placed.Lot is not null && !placed.Flat)
        {
            canvas.DrawRect(new Rect2(placed.Position.X + 3, placed.Position.Y + sprite.Feet - 2, sprite.Width - 4, 4), Shadow);
        }

        Color tint = Colors.White;
        if (Building && placed.Lot is { } lot && (lot.Id == _heldLot || lot.Id == _hoverLot))
        {
            tint = lot.Id == _heldLot ? new Color(1f, 1f, 1f, 0.35f) : new Color(1.25f, 1.2f, 0.9f);
        }

        Rect2 src = sprite.Source;
        if (sprite.Mirrored)
        {
            src = MirrorFrame.Horizontal(src);
        }

        canvas.DrawTextureRectRegion(sprite.Sheet, new Rect2(placed.Position, sprite.Source.Size), src, tint);
        PaintSnowCap(canvas, placed);
        if (placed == _atDoor && placed.Door is { } door)
        {
            float pulse = 0.4f + 0.25f * Mathf.Sin(_time * 5f);
            canvas.DrawRect(new Rect2(door.X * Tile + 2, door.Y * Tile + 2, Tile - 4, Tile - 4), new Color(1f, 0.85f, 0.4f, pulse), false, 1f);
        }
    }

    private (ImageTexture? Sheet, Rect2 Source) PersonArt(ContentId culture, Character? person, int look,
        bool rear, bool moving, float walked, string? trade = null, int workPose = -1, int? paletteSeed = null, ContentId? unit = null)
    {
        if (_sprites is not { } sprites)
        {
            return default;
        }

        if (trade == "watch" && (unit ?? _watchUnit) is { } guard && sprites.ForDirectionalUnit(guard, rear) is { } guardSheet)
        {
            int frame = moving ? UnitSprites.WalkFrame(walked, directional: true) : 0;
            return (guardSheet, sprites.FrameRect(frame, guardSheet, paletteSeed ?? 0));
        }

        bool folkLook = look >= 0 && look < sprites.FolkLooks.Count;
        string? role = CivilianRole(culture, trade, folkLook ? sprites.FolkLooks[look].Id : null);
        if (role is not null)
        {
            bool female = person?.Sex == Sex.Female || (folkLook && sprites.FolkLooks[look].Sex == "female");
            if (sprites.ForDirectionalFolk(culture, role, rear, female) is not { } folkMotion)
            {
                return default;
            }
            int frame = moving ? UnitSprites.WalkFrame(walked, directional: true) : workPose >= 0 ? 9 + workPose : 0;
            return (folkMotion, sprites.CivilianFrameRect(frame, folkMotion, culture, paletteSeed ?? person?.Id ?? look));
        }

        ImageTexture? direction = person is not null && _run is not null
            ? sprites.ForCampaignCommander(_run.World, culture, person, rear) : null;
        ImageTexture? sheet = direction ?? (person is not null && _run is not null ? sprites.Commanders.Of(_run.World, person) : null)
            ?? sprites.ForGeneral(culture);
        int pose = moving ? UnitSprites.WalkFrame(walked, direction is not null) : 0;
        Rect2 source = _run is { } run ? sprites.CommanderFrameRect(pose, sheet, run.World, person) : sprites.FrameRect(pose);
        return !moving && person is not null ? sprites.Commanders.TravellerIdle(sheet, source, _time, person.Id) : (sheet, source);
    }

    private void DrawPerson(Node2D canvas, ContentId culture, Vector2 feet, bool faceLeft, float walked, bool moving,
        bool ring = false, int look = -1, Character? person = null, string? trade = null, bool? rear = null, int workPose = -1, int? paletteSeed = null, ContentId? unit = null)
    {
        var (sheet, src) = PersonArt(culture, person, look, rear ?? (person is not null && _faceRear), moving, walked, trade, workPose, paletteSeed, unit);
        WorldContactShadow.Draw(canvas, feet, PersonScale);
        if (ring)
        {
            canvas.DrawArc(feet - new Vector2(0, 1), 7f * PersonScale, 0, Mathf.Tau, 16, new Color("#f2c23a"), 1f);
            if (person == _run?.Hero) StageTownSatchel(null, canvas, faceLeft);
        }

        if (sheet is null || _sprites is null)
        {
            canvas.DrawRect(new Rect2(feet + new Vector2(-4f, -16f) * PersonScale,
                new Vector2(8f, 16f) * PersonScale), UiPalette.Cream);
            return;
        }

        Vector2 size = Vector2.One * SpriteSize;
        var dest = new Rect2((feet + PersonSpriteOffset * PersonScale - size * 0.5f).Round(), size);
        if (faceLeft)
        {
            src = MirrorFrame.Horizontal(src);
        }

        canvas.DrawTextureRectRegion(sheet, dest, src);
    }

    /// <summary>Glints that wander over open water.</summary>
    private void PaintWater(Node2D canvas, Rect2 view)
    {
        TownPlan plan = _plan!;
        int x0 = Math.Max(0, (int)(view.Position.X / Tile));
        int y0 = Math.Max(0, (int)(view.Position.Y / Tile));
        int x1 = Math.Min(plan.Width - 1, (int)(view.End.X / Tile));
        int y1 = Math.Min(plan.Height - 1, (int)(view.End.Y / Tile));
        int beat = (int)(_time * 2.5f);
        var glint = new Color(0.9f, 0.97f, 1f, 0.75f);
        bool harbour = _sheets!.Culture == "haein_tidecourt";
        bool still = UiFx.Still || GameOptions.LowGraphics;
        for (int y = y0; y <= y1; y++)
        {
            for (int x = x0; x <= x1; x++)
            {
                if (plan[x, y] != TownTile.Water)
                {
                    continue;
                }

                if (harbour)
                {
                    PaintHarbourGlint(canvas, x, y, still);
                    continue;
                }

                uint h = TownGround.Hash(x, y, (ulong)beat);
                if (h % 5 == 0)
                {
                    float px = x * Tile + h / 7 % 13 + 1;
                    float py = y * Tile + h / 97 % 13 + 1;
                    canvas.DrawRect(new Rect2(px, py, 3, 1), glint);
                }
            }
        }
    }

    private void PaintHarbourGlint(Node2D canvas, int x, int y, bool still)
    {
        uint h = TownGround.Hash(x, y, 3601);
        if (h % 4 != 0)
        {
            return;
        }

        float phase = still ? 0.54f : (_time * 0.36f + h % 997 / 997f) % 1f;
        float swell = MathF.Sin(phase * Mathf.Pi);
        var colour = new Color(0.68f, 0.83f, 0.76f, 0.31f * swell * swell);
        float px = x * Tile + 1 + h / 7 % 6 + Mathf.Floor(phase * 4f);
        float py = y * Tile + 1 + h / 97 % 14;
        canvas.DrawRect(new Rect2(px, py, 2 + h / 57 % 4, 1), colour);
    }

    /// <summary>Puffs rising from chimneys and forges, drifting with the wind.</summary>
    private void PaintSmoke(Node2D canvas, Rect2 view)
    {
        foreach (Placed placed in _placed)
        {
            if (placed.Sprite.Smoke.Count == 0 || !view.HasPoint(placed.Position))
            {
                continue;
            }

            foreach (Vector2 top in placed.Sprite.Smoke)
            {
                Vector2 from = placed.Position + top;
                for (int k = 0; k < 4; k++)
                {
                    float t = (_time * 0.35f + k * 0.25f + from.X * 0.013f) % 1f;
                    var at = new Vector2(from.X + t * 9f + Mathf.Sin(t * 6f + k) * 1.5f, from.Y - t * 18f);
                    canvas.DrawCircle(at, 1.5f + t * 3f, new Color(0.86f, 0.86f, 0.9f, 0.5f * (1f - t)));
                }
            }
        }
    }

    /// <summary>The names of the venues hung over their doors.</summary>
    private void PaintSigns(Node2D canvas, Rect2 view, Rect2? actionCaption)
    {
        _doorTargets.Clear();
        Rid item = canvas.GetCanvasItem();
        foreach (Placed placed in _townDoors)
        {
            if (TownDoorName(placed) is not { } name || placed.Door is not { } door || !view.HasPoint(placed.Position))
            {
                continue;
            }

            var caption = TownSignText(name);
            float width = caption.Width + 8f;
            Vector2 anchor = PlacedVisualPoint(placed, new Vector2(door.X * Tile + Tile / 2f, placed.Position.Y - 4));
            Vector2 at = (anchor - new Vector2(width / 2f, 0f)).Round();
            var size = new Vector2(width, 11f);
            if (actionCaption is { } action && action.Intersects(new Rect2(at * canvas.Scale + canvas.Position, size * canvas.Scale)))
            {
                continue;
            }
            _doorTargets.Add((new Rect2(at * canvas.Scale + canvas.Position, size * canvas.Scale), placed));
            canvas.DrawRect(new Rect2(at, new Vector2(width, 11)), new Color(0.08f, 0.06f, 0.1f, 0.72f));
            canvas.DrawRect(new Rect2(at, new Vector2(width, 11)), new Color(0.95f, 0.78f, 0.35f, 0.6f), false, 1f);
            caption.Line.Draw(item, at + new Vector2(4f, 9f - caption.Ascent), UiPalette.Cream);
        }
    }

    /// <summary>Evening and night: warm light pooling round windows, lanterns, forges and street lamps, flickering a little.</summary>
    private void PaintGlow(Node2D canvas)
    {
        if (!Active || _run is null || _plan is null)
        {
            return;
        }

        if (Inside)
        {
            PaintInteriorGlow(canvas);
            return;
        }

        float hour = Hour;
        float strength = Daylight.IsNight(hour) ? 1f : hour < 7f ? (7f - hour) / 1.5f : hour > 18f ? (hour - 18f) / 1.5f : 0f;
        strength = Mathf.Clamp(strength, 0f, 1f);
        if (strength <= 0)
        {
            return;
        }

        _glowTexture ??= MakeGlow();
        var view = SpatialActive ? _spatial!.VisibleGround(84f)
            : new Rect2(_camera - new Vector2(40, 40), new Vector2(Width / _zoom + 80, Height / _zoom + 120));
        foreach (Placed placed in _placed)
        {
            if (!view.HasPoint(BillboardFeet(placed)) || (SpatialActive && IsSpatialMesh(placed)))
            {
                continue;
            }

            foreach (Vector3 light in placed.Sprite.Lights)
            {
                Vector2 at = PlacedVisualPoint(placed, placed.Position + new Vector2(light.X, light.Y));
                float flicker = 1f + 0.08f * Mathf.Sin(_time * (3f + light.Z) + at.X * 0.7f);
                float radius = (6f + light.Z * 5f) * flicker;
                var color = new Color(_light, 0.32f * strength * Math.Min(1.6f, 0.6f + light.Z * 0.25f));
                canvas.DrawTextureRect(_glowTexture, new Rect2(at - new Vector2(radius, radius), new Vector2(radius * 2, radius * 2)), false, color);
            }

            if (placed.Sprite.Lights.Count == 0)
            {
                PaintWindows(canvas, placed, hour, strength);
            }

            if (placed.Lamp)
            {
                Vector2 at = PlacedVisualPoint(placed, placed.Position + new Vector2(3, 4));
                float r = 18f * (1f + 0.06f * Mathf.Sin(_time * 4f + at.Y));
                canvas.DrawTextureRect(_glowTexture, new Rect2(at - new Vector2(r, r), new Vector2(r * 2, r * 2)), false, new Color(_light, 0.4f * strength));
            }
        }

        PaintGarlandGlow(canvas, view, strength);
        PaintSparks(canvas, glow: true);
        PaintSparks(canvas, glow: false);

        // The hero carries a little light of their own.
        canvas.DrawTextureRect(_glowTexture, new Rect2(VisualPoint(_hero) - new Vector2(22, 30), new Vector2(44, 44)), false, new Color(0.9f, 0.75f, 0.5f, 0.12f * strength));
    }

    private static Texture2D MakeGlow() => WorldLight.Glow;

    /// <summary>A picture put down in the town: a structure on its lot, a stretch of wall, a lamp or a crate.</summary>
    private sealed class Placed
    {
        public Placed(TownSprite sprite, Vector2 position, float feetY)
        {
            Sprite = sprite;
            Position = position;
            FeetY = feetY;
        }

        public TownSprite Sprite { get; }

        public Vector2 Position { get; }

        public float FeetY { get; }

        public TownLot? Lot { get; init; }

        public string? Venue { get; init; }

        public string? Name { get; init; }

        public (int X, int Y)? Door { get; init; }

        public bool Flat { get; init; }
        public bool Fortification { get; init; }
        public string? SpatialProp { get; init; }
        public bool SpatialTree { get; init; }

        public bool Lamp { get; init; }
    }

    private sealed class Npc
    {
        public Npc(int id, ContentId culture, int look)
        {
            Id = id;
            Culture = culture;
            Look = look;
        }

        /// <summary>The person's id, or -1 for a local walker.</summary>
        public int Id { get; }

        /// <summary>Row in the culture's folk sheet, or -1 to walk in the general's sheet.</summary>
        public int Look { get; }

        public ContentId Culture { get; }

        public Vector2 Position { get; set; }

        public StreetArt? FrontStreetArt;
        public StreetArt? RearStreetArt;

        public float Wait { get; set; }

        public Vector2 Heading { get; private set; } = Vector2.Down;

        public bool FaceLeft { get; private set; }

        public bool FaceRear { get; private set; }

        private (bool Left, bool Rear)? _screenFacing;

        public (bool Left, bool Rear) ProjectFacing(Vector2 direction) =>
            ProjectedFacing(direction, FaceLeft, ref _screenFacing);

        public float Walked { get; set; }
        public bool Moving { get; set; }

        public void FaceAlong(Vector2 direction)
        {
            if (direction.LengthSquared() > 0.000001f)
            {
                Heading = direction.Normalized();
                (FaceLeft, FaceRear) = FacingAlong(Heading, FaceLeft, FaceRear);
            }
        }

        /// <summary>The street tiles still to walk.</summary>
        public List<Vector2I> Path { get; set; } = new();

        /// <summary>Where on a tile this walker keeps to, so a crowd does not walk in single file.</summary>
        public Vector2 Jitter { get; set; }

        /// <summary>The doorstep of the house a townsperson goes in at for the night.</summary>
        public Vector2I? Home { get; set; }

        public bool Homeward { get; set; }

        /// <summary>Town-local name and palette seed for residents. Visitors use creation order.</summary>
        public int Serial { get; init; } = _serials++;
        public bool Householder { get; init; }

        /// <summary>A townsperson's given name, made the first time anyone asks.</summary>
        public string? Name { get; set; }

        /// <summary>How many times the hero has stopped them to talk.</summary>
        public int Talked { get; set; }

        public CompanionPay? Pay { get; set; }
        public float? PaySince { get; set; }

        public bool BringingNews { get; set; }
        public bool OnNewsRoute { get; set; }
        public bool NewsAtHand { get; set; }
        public bool CarriesNewsLight => Talked == 0 && (OnNewsRoute || NewsAtHand);

        /// <summary>What the walker is out for: an ordinary townsperson, the night watch, or a festival reveller.</summary>
        public NpcRole Role { get; init; }

        /// <summary>Inside for the night: neither drawn nor walking until dawn.</summary>
        private bool _indoors;
        public bool Dining { get; set; }
        public bool InWorkshop { get; set; }
        public bool Indoors { get => _indoors || Dining || InWorkshop; set => _indoors = value; }

        public BasketTrip? Trip { get; set; }
        public int LastShopDay { get; set; } = -1;

        public Vector2I? Work { get; set; }

        public string? Trade { get; set; }

        public string? CostumeTrade => Role == NpcRole.Watch ? "watch" : Trade;

        public bool AtWork { get; set; }

        public Vector2I? PaidMarketDoor { get; set; }

        public int PaidMarketPartner { get; set; } = -1;

        public Vector2I? PaidMarketStand { get; set; }

        public bool PaidMarketShift => PaidMarketDoor.HasValue;

        public float Stint { get; set; }
        public float StintLength { get; set; }
        public bool LeavingWork { get; set; }
        public List<Vector2I>? AfterWorkRoute { get; set; }
        public Vector2I? AfterWorkStop { get; set; }
        public string? AfterWorkVenue { get; set; }
        public int WorkPost { get; set; }
        public bool WorkRouteChecked { get; set; }
        public int OpeningDay { get; set; } = -1;

        public string? Said { get; set; }

        public float SaidFor { get; set; }
    }
}

/// <summary>A layer of the town view that its owner paints (the town itself, or the night glow added over it).</summary>
public sealed partial class TownLayer : Node2D
{
    private readonly Action<Node2D> _paint;

    public TownLayer(Action<Node2D> paint)
    {
        _paint = paint;
    }

    public override void _Draw() => _paint(this);
}
