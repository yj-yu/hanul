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
/// forges glow at night and chimneys smoke. Stepping to a venue's door and pressing E goes inside (the tavern opens
/// the inn card first); the town's holder can press B to arrange it (see TownView.Builder.cs). The view sits over the
/// map frame and the map's clock keeps running underneath.
/// </summary>
public partial class TownView : Node2D
{
    public const int Width = 492;
    public const int Height = 234;
    private const float HeaderHeight = 17f;
    private const int Tile = TownGround.Tile;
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
    private CampaignRun? _run;
    private UnitSprites? _sprites;
    private TownSheets? _sheets;
    private static GroundArt? _groundArt;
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
    private Npc? _pendingNpc;
    private bool _pendingGate;
    private Vector2? _pendingKeeper;
    private bool _pendingBoard;
    private float _stuck;
    private DoorCard? _card;
    private Npc? _nearNpc;
    private Label? _footer;
    private ColorRect? _footerBand;
    private Label? _title;
    private Label? _titleFacts;
    private Control? _townHeader;
    private Panel? _townHeaderPlate;
    private Panel? _inn;
    private Label? _innTitle;
    private Label? _innBody;
    private Label? _innNotice;
    private double _noticeLeft;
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

    public bool InnOpen => _inn is { Visible: true } || _card is { Visible: true };

    /// <summary>The card a door opens (office, barracks…); the scene fills it with <see cref="DoorCard.Open"/>.</summary>
    public DoorCard Card => _card!;

    public int Region => _region;

    internal Func<bool>? WorldInputBlocked { get; init; }
    private bool AcceptsWorldInput => WorldInputBlocked?.Invoke() != true;

    internal bool CanAdjustCamera => AcceptsWorldInput && CameraView is not null && !InnOpen && !Building && _card is not { Visible: true };
    internal TownSpatialView? AdjustableCamera => CanAdjustCamera ? CameraView : null;
    internal static Vector2 CameraZoomLimits => new(0.5f, 2f);
    internal float CameraZoom => _zoom;

    internal void ResetViewCamera()
    {
        if (!CanAdjustCamera || CameraView is not { } camera)
        {
            return;
        }
        camera.ResetCamera();
        if (!Inside)
        {
            ZoomTo(1f);
        }
    }

    public override void _Ready()
    {
        ZIndex = 2;
        ClipChildren = ClipChildrenMode.AndDraw;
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
        BuildInnCard();
        _card = new DoorCard();
        AddChild(_card);
        _card.Position = new Vector2(Width / 2f - 160, 4);
        Visible = false;
        TreeExiting += StopTrackingResidents;
        TreeExiting += ReleaseTownSignText;
    }

    /// <summary>Lays the town out for the region and puts the hero at its main gate.</summary>
    public void Enter(CampaignRun run, UnitSprites? sprites, int region)
    {
        _run = run ?? throw new ArgumentNullException(nameof(run));
        _sprites = sprites;
        _region = region;
        _rng = new Random(unchecked((int)(run.World.Seed * 31 + (ulong)region * 7919)));
        ContentId culture = run.World.RegionData(region).Culture;
        _sheets = TownSheets.For(culture.Name) ?? TownSheets.For("cheonwon");
        LoadAmbience();
        _plan = null;
        _inside = null;
        _npcs.Clear();
        Refresh(force: true);
        _hero = StartPoint();
        _faceLeft = false;
        _faceRear = false;
        _heroHeading = Vector2.Down;
        _heroScreenFacing = null;
        _walked = 0;
        _moving = false;
        Active = true;
        Visible = true;
        _inn!.Visible = false;
        _card!.Visible = false;
        ClearWalk();
        CloseBuilder();
        ZoomTo(1f);
        _sparks.Clear();
        _moodDay = run.World.Day;
        (_festival, _festivalEve) = FestivalFor(run.World, _region, _moodDay);
        LayGarlands();
        PeopleIntoStreets();
        TrackResidents(run);
        AddWatch();
        AnimalsIntoStreets();
        SetBuilderFooter(string.Empty);
        GameAudio.Play("open_001", -10f, 150);
    }

    public void Leave()
    {
        StopTrackingResidents();
        EndChat();
        _hoverNpc = null;
        Input.SetDefaultCursorShape(Input.CursorShape.Arrow);
        _inside = null;
        Active = false;
        Visible = false;
        _townActionCaption!.Hide();
        _spatial?.SetActive(false);
        _roomSpatial?.SetActive(false);
        _inn!.Visible = false;
        _card!.Visible = false;
        CloseBuilder();
        Left?.Invoke();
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

        if (_card is { Visible: true } card)
        {
            return card.HandleKey(key);
        }

        if (InnOpen)
        {
            HandleInnKey(key);
            return true;
        }

        if (Building)
        {
            return HandleBuilderKey(key);
        }

        if (!Inside && Chatting && HandleChatKey(key))
        {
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
                ZoomTo(1f);
            }
            return true;
        }

        if (KeyMap.Hotkeys.IsCampaignShiftCommand(key))
        {
            return false;
        }
        if (Inside)
        {
            switch (key.Keycode)
            {
                case Key.Escape:
                    LeaveInterior();
                    return true;
                case Key.E or Key.Enter or Key.KpEnter:
                    InteractInside();
                    return true;
                default:
                    return key.Keycode is Key.W or Key.A or Key.S or Key.D or Key.Up or Key.Down or Key.Left or Key.Right or Key.B;
            }
        }


        if (CanAdjustCamera && key.Pressed && !key.CtrlPressed && !key.AltPressed && !key.MetaPressed
            && key.Keycode is Key.Pageup or Key.Pagedown)
        {
            ZoomTo(_zoom * (key.Keycode == Key.Pageup ? 1.25f : 0.8f));
            return true;
        }

        switch (key.Keycode)
        {
            case Key.Escape:
                Leave();
                return true;
            case Key.E or Key.Enter or Key.KpEnter:
                Interact();
                return true;
            case Key.B:
                OpenBuilder();
                return true;
            default:
                return key.Keycode is Key.W or Key.A or Key.S or Key.D or Key.Up or Key.Down or Key.Left or Key.Right;
        }
    }

    public override void _Input(InputEvent @event)
    {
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

        if (@event is InputEventMouseMotion)
        {
            // A hand over someone you can talk to or a door you can go in, so the town reads as clickable.
            Vector2 localPoint = pointer;
            _hoverNpc = inView && !Inside ? NpcAtView(localPoint) : null;
            bool live = inView && (Inside
                ? RoomExitAtPointer(localPoint, ToWorld(localPoint)) || KeeperAtPointer(localPoint) is not null
                : _hoverNpc is not null || VenueAtView(localPoint) is not null
                    || TideStaffAtPointer(localPoint) || CityWorkAtPointer(localPoint));
            Input.SetDefaultCursorShape(live ? Input.CursorShape.PointingHand : Input.CursorShape.Arrow);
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
            ZoomTo(_zoom * (wheel.ButtonIndex == MouseButton.WheelUp ? 1.25f : 0.8f));
            GetViewport().SetInputAsHandled();
            return;
        }

        if (@event is not InputEventMouseButton { Pressed: true } click || click.ButtonIndex is not (MouseButton.Left or MouseButton.Right))
        {
            return;
        }

        Vector2 local = pointer;
        if (local.X < 0 || local.Y < (HeaderHeight + 1f) / Scale.Y || local.X >= Width || local.Y >= Height - (Building ? 14 : 0))
        {
            return;
        }

        if (click.ButtonIndex == MouseButton.Right)
        {
            // Right-click on a person opens what you can do with them at once, without walking over first.
            if (!Inside && NpcAtView(local) is { Id: >= 0 } near && ResidentStillHere(near))
            {
                GetViewport().SetInputAsHandled();
                Input.SetDefaultCursorShape(Input.CursorShape.Arrow);
                GameAudio.Play("select_001", -12f, 150);
                PersonMet?.Invoke(near.Id);
            }

            return;
        }

        GetViewport().SetInputAsHandled();
        Vector2 at = ToWorld(local);
        if (Inside)
        {
            WalkToRoomClick(local, at);
            return;
        }

        ClearWalk();

        if (VenueAtView(local) is { Door: { } door } placed)
        {
            _pendingDoor = placed;
            WalkTo(TileCentre(door));
            return;
        }

        if (_tideStaff is { } staff && TideStaffAtPointer(local))
        {
            _pendingTideStaff = true;
            WalkTo(staff.Approach);
            return;
        }

        if (SpotAt(at) is { } spotAt)
        {
            _pendingSpot = spotAt;
            WalkTo(SpotPoint(spotAt));
            return;
        }

        if (_board is { } boardAt && new Rect2(boardAt - new Vector2(10, 22), new Vector2(20, 24)).HasPoint(at))
        {
            _pendingBoard = true;
            WalkTo(boardAt + new Vector2(0, 6));
            return;
        }

        if (NpcAtView(local) is { } npc)
        {
            _pendingNpc = npc;
            WalkTo(npc.Position + new Vector2(npc.Position.X < _hero.X ? 10 : -10, 1));
            return;
        }

        if (CityWorkAtPointer(local))
        {
            WalkToCityWork();
            return;
        }

        Vector2I tile = TileOf(at);
        _pendingGate = IsTownExit(tile);
        WalkTo(at);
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
        _walkPath.Clear();
        _pendingDoor = null;
        _pendingNpc = null;
        _pendingGate = false;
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
        TownPlan plan = _plan!;
        Vector2I from = TileOf(_hero);
        Vector2I to = TileOf(goal);
        if (!plan.InBounds(to.X, to.Y) || _blocked[to.Y * plan.Width + to.X])
        {
            to = NearestStreet(to);
            goal = TileCentre(to);
        }

        var came = new int[plan.Tiles.Length];
        Array.Fill(came, -1);
        int start = Index(from);
        int end = to.Y * plan.Width + to.X;
        var queue = new Queue<int>();
        queue.Enqueue(start);
        came[start] = start;
        while (queue.Count > 0)
        {
            int i = queue.Dequeue();
            if (i == end)
            {
                break;
            }

            int x = i % plan.Width;
            int y = i / plan.Width;
            foreach ((int dx, int dy) in Steps)
            {
                int nx = x + dx;
                int ny = y + dy;
                int n = ny * plan.Width + nx;
                if (plan.InBounds(nx, ny) && came[n] < 0 && !_blocked[n])
                {
                    came[n] = i;
                    queue.Enqueue(n);
                }
            }
        }

        if (came[end] < 0)
        {
            ClearWalk();
            return;
        }

        var tiles = new List<Vector2>();
        for (int i = end; i != start; i = came[i])
        {
            tiles.Add(TileCentre(new Vector2I(i % plan.Width, i / plan.Width)));
        }

        tiles.Reverse();
        if (tiles.Count > 0)
        {
            tiles.RemoveAt(tiles.Count - 1);
        }

        _walkPath.AddRange(tiles);
        _walkPath.Add(goal);
    }

    /// <summary>Performs the chosen interaction if the clicked destination is still available.</summary>
    private void Arrive()
    {
        Placed? door = _pendingDoor;
        Npc? npc = _pendingNpc;
        bool gate = _pendingGate;
        Vector2? keeper = _pendingKeeper;
        bool board = _pendingBoard;
        bool tideStaff = _pendingTideStaff;
        TownSpot? spot = _pendingSpot;
        Vector2? cityWorkSite = _pendingCityWorkSite;
        ClearWalk();
        if (Inside)
        {
            if (keeper is { } counter && KeeperInReach(counter))
            {
                _nearKeeperFeet = counter;
                TalkToKeeper();
            }

            return;
        }

        UpdatePrompts();
        if (cityWorkSite is { } site && _cityWorkSite == site && OpenNearbyCityWork())
            return;

        if ((door is not null && _atDoor == door) || (npc is not null && _nearNpc == npc) || (gate && _atGate) || (board && _atBoard) || (spot is not null && _atSpot == spot) || (tideStaff && _atTideStaff))
        {
            Interact();
        }
    }

    /// <summary>The way the clicked walk goes this frame (zero when there is none or a key took over).</summary>
    private Vector2 WalkStep(Vector2 keys)
    {
        if (keys != Vector2.Zero)
        {
            ClearWalk();
            return keys;
        }

        while (_walkPath.Count > 0 && _walkPath[0].DistanceTo(_hero) < 2f)
        {
            _walkPath.RemoveAt(0);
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
            ClearWalk();
        }
    }

    public override void _Process(double delta)
    {
        if (!Active || _run is null || _plan is null)
        {
            return;
        }

        _time += (float)delta;
        if ((_recheck -= delta) <= 0)
        {
            _recheck = 0.3;
            Refresh(force: false);
            RefreshResidents();
        }

        // A blocked movement frame must show idle, even if the last frame was walking.
        // Keep the click route intact so it can resume after the overlay closes.
        _moving = false;
        bool canWalk = !InnOpen && AcceptsWorldInput;
        if (Inside)
        {
            if (canWalk)
            {
                MoveInside((float)delta);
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

            Vector2 want = _hero - new Vector2(Width, Height) / (2f * _zoom);
            _camera = SpatialActive ? want : _camera.Lerp(want, Mathf.Clamp((float)delta * 6f, 0f, 1f));
        }

        if (!Inside)
        {
            ClampCamera();
            MoveNpcs((float)delta);
            MoveAnimals((float)delta);
            UpdateTalk((float)delta);
            UpdateSpots((float)delta);
        }

        if (_noticeLeft > 0 && (_noticeLeft -= delta) <= 0 && _innNotice is not null)
        {
            _innNotice.Text = string.Empty;
        }

        if (InnOpen)
        {
            RefreshInn();
        }

        if (Building)
        {
            UpdateBuilder();
        }
        else if (_flash > 0 && (_flash -= delta) <= 0)
        {
            SetBuilderFooter(string.Empty);
        }

        float hour = Hour;
        _world!.Modulate = Inside ? TownSpatialView.RoomCanvasTint(hour) : TownTint(hour) * _grade;
        var at = new Vector2(Mathf.Round(-_camera.X * _zoom), Mathf.Round(-_camera.Y * _zoom));
        _world.Position = at;
        _world.Scale = new Vector2(_zoom, _zoom);
        _glow!.Position = at;
        _glow.Scale = _world.Scale;
        UpdateSeasonGround(delta);
        UpdateSpatialTown(at, hour, (float)delta);
        if (Inside)
        {
            UpdateRoomActionCaption();
        }
        else
        {
            UpdatePrompts();
        }
        UpdateMood(delta);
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
        string title = _inside?.Name ?? name;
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

    public override void _Draw() => DrawRect(new Rect2(0, 0, Width, Height), new Color("#20202a"));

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

        _plan = plan;
        _signature = signature;
        _defs = world.StructureList;
        NoteGrowth(plan, entering: force);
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

        LayOut();
        RefreshHomeDoor(layoutChanged: true);
        _garlandsFor = null;
        PlaceBoard();
        PlaceSpots();
        _townSpatialDirty = true;
        _groundArt ??= GroundArt.Load();
        Region data = world.RegionData(_region);
        PlaceTideStaff(plan, data);
        string terrain = data.Terrain.ToString().ToLowerInvariant();
        TownStyleDef? style = world.Content.TownStyleOf(data.Culture);
        ulong groundSeed = world.Seed * 31 + (ulong)_region;
        _ground = Autumnal(TownGround.Compose(plan, _sheets, _groundArt, terrain, groundSeed, _occupancy,
            TownGround.HasSoftStreets(style?.Street)), groundSeed);
        UpdateCityWorkYard(plan, reset: true);
        UpdateReliefCargo(plan, layoutChanged: true);
        UpdateFloodPools(plan, layoutChanged: true);

        // Anyone now standing inside a wall or a house steps out to the nearest street.
        if (Active && BlockedAt(_hero))
        {
            _hero = TileCentre(NearestStreet(TileOf(_hero)));
        }

        foreach (Npc npc in _npcs)
        {
            npc.Path.Clear();
            if (BlockedAt(npc.Position))
            {
                npc.Position = TileCentre(NearestStreet(TileOf(npc.Position)));
            }
        }

        if (!force)
        {
            RebindWalkToDoor();
        }
    }

    private void RebindWalkToDoor()
    {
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
            _walkPath.Clear();
            WalkTo(TileCentre(door));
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

    private void LayOut()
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
            if (def.Venue is "office" or "barracks" && Ridge(sprite) is { } ridge)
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

    private Vector2 StartPoint()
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
        for (int step = 0; step < 2 && bestY > 0 && TownPlan.IsStreet(plan[bestX, bestY - 1]); step++)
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
        if (_plan is null || SpatialActive)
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

    private Vector2 WalkDirection()
    {
        Vector2 direction = HeldDirection();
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
        Vector2 keys = WalkDirection();
        Vector2 move = WalkStep(keys);
        _moving = false;
        if (move == Vector2.Zero)
        {
            return;
        }

        float speed = HeroSpeed * (_street[Index(TileOf(_hero))] ? 1f : 0.8f);
        Vector2 travelled = WalkOnTownFloor(move, speed, delta, heldDirection: keys != Vector2.Zero, inside: false);
        float distance = travelled.Length();
        _moving = distance > 0.001f;
        if (_moving)
        {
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
        if (FieldStepCadence.Advance(ref _walked, distance, onLand: true))
        {
            GameAudio.PlayOneOf("footstep0", 4, -28f, 180, 0.06f, first: 0);
        }
    }

    private int Index(Vector2I t) => _plan!.InBounds(t.X, t.Y) ? t.Y * _plan.Width + t.X : 0;

    private Vector2 WalkOnTownFloor(Vector2 move, float speed, float delta, bool heldDirection, bool inside)
    {
        Vector2 before = _hero;
        speed *= _run!.Time.LocalWalkMultiplier;
        float timeLeft = Math.Min(delta, 0.1f);
        float targetLeft = move.Length();
        Vector2 direction = move / targetLeft;

        // At high speeds consume the frame in short collision steps before checking arrival.
        while (timeLeft > 0f && (heldDirection || targetLeft > 0f))
        {
            float stepTime = Math.Min(timeLeft, 4f / speed);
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
            timeLeft -= stepTime;
        }

        CheckStuck(before, delta);
        return _hero - before;
    }

    private bool HeroBlocked(Vector2 feet) =>
        BlockedAt(feet + new Vector2(-3, -2)) || BlockedAt(feet + new Vector2(3, -2))
        || BlockedAt(feet + new Vector2(-3, 0)) || BlockedAt(feet + new Vector2(3, 0));

    /// <summary>Puts the people who stand in the region and a crowd of townsfolk into the streets.</summary>
    private void PeopleIntoStreets()
    {
        _npcs.Clear();
        CampaignWorld world = _run!.World;
        int count = AddRoadAcquaintances(_run);
        count += AddSagaResidents(ResidentSlots - count);
        if (_marketDoor.HasValue)
        {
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

        // Townsfolk nobody can talk to, so the streets are never empty: more of them in a bigger town.
        if (_sprites is { FolkLooks.Count: > 0 } sprites)
        {
            int crowd = 8 + world.TownTier(_region) * 7 + Math.Min(world.RealmOf(_region).Development, 6);
            ContentId culture = world.RegionData(_region).Culture;
            List<Vector2I> homes = HomeDoors();
            for (int i = 0; i < crowd; i++)
            {
                var folk = new Npc(-1, culture, _rng.Next(sprites.FolkLooks.Count)) { Position = SpacedStreetSpawn(near: i < crowd / 2), Wait = (float)_rng.NextDouble() * 3f };
                if (homes.Count > 0)
                {
                    folk.Home = homes[_rng.Next(homes.Count)];
                }

                AssignWork(folk);

                _npcs.Add(folk);
            }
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
    private Vector2 SpacedStreetSpawn(bool near)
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
            if (point.DistanceSquaredTo(_hero) < minimumGapSquared)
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
        Vector2I around = TileOf(_hero);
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

    /// <summary>The street tiles from one tile to another, walking streets only (empty when there is no way).</summary>
    private List<Vector2I> PathTo(Vector2I from, Vector2I to)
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
                if (came[n] < 0 && (_street[n] || n == goal))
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
        bool dark = Daylight.IsNight(Hour);
        foreach (Npc npc in _npcs)
        {
            npc.SaidFor -= delta;
            npc.Moving = false;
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

            if (npc.Wait > 0)
            {
                npc.Wait -= delta;
                continue;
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

            WalkNpcRoute(npc, NpcSpeed * (npc.Id < 0 ? 1f : 0.8f) * delta);
        }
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
                if (npc.Indoors)
                {
                    continue;
                }

                // A named person is worth stepping past a passer-by for.
                float d = npc.Position.DistanceTo(_hero) + (npc.Id < 0 ? 4f : 0f);
                if (d < best)
                {
                    best = d;
                    _nearNpc = npc;
                }
            }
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
        if (InnOpen || Chatting)
        {
            _townActionCaption!.Hide();
        }
        else if (text is not null)
        {
            bool below = workNotice is not null;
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

    private void Interact()
    {
        if (_atDoor is { } door)
        {
            if (door == _homeDoor)
            {
                OpenHomeDoor();
            }
            else
            {
                EnterInterior(door);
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
        else if (_nearNpc is { Id: < 0 } folk)
        {
            StartChat(folk);
        }
        else if (_nearNpc is { } npc && ResidentStillHere(npc))
        {
            GameAudio.Play("select_001", -12f, 150);
            PersonMet?.Invoke(npc.Id);
        }
        else if (_nearNpc is null && NearbyReliefCargo() is null)
        {
            OpenNearbyCityWork();
        }
    }

    // ---------------------------------------------------------------- the inn card

    private void BuildInnCard()
    {
        _inn = Widgets.Panel("panel_title", new Vector2(Width / 2f - 120, 24), new Vector2(240, 170));
        _inn.Visible = false;
        _innTitle = Widgets.Text(string.Empty, TextStyle.Heading, new Vector2(12, 6), new Vector2(216, 14), UiPalette.GoldHi);
        _inn.AddChild(_innTitle);
        _inn.AddChild(Widgets.Panel("well", new Vector2(8, 26), new Vector2(224, 116)));
        _innBody = Widgets.Text(string.Empty, TextStyle.Small, new Vector2(14, 30), new Vector2(212, 110), UiPalette.Cream);
        _innBody.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        _inn.AddChild(_innBody);
        _innNotice = Widgets.Text(string.Empty, TextStyle.Small, new Vector2(12, 146), new Vector2(216, 12), UiPalette.Jade);
        _inn.AddChild(_innNotice);
        _inn.AddChild(Widgets.Text(Loc.T("Enter 주막 안으로, Esc 닫기"), TextStyle.Muted, new Vector2(12, 157), new Vector2(216, 12)));
        AddChild(_inn);
    }

    /// <summary>Opens the inn card wherever the hero stands (screenshot tooling).</summary>
    public void ShowInn() => OpenInn();

    private void OpenInn()
    {
        _inn!.Visible = true;
        RefreshInn();
        GameAudio.Play("bookOpen", -8f, 100);
        UiFx.PopIn(_inn);
    }

    private void RefreshInn()
    {
        if (_run?.Hero is not { } hero)
        {
            return;
        }

        CampaignWorld world = _run.World;
        DailyRecord? daily = world.DailyOf(hero.Id);
        int hunger = daily?.Hunger ?? 0;
        int fatigue = daily?.Fatigue ?? 0;
        int price = world.InnPrice(_region);
        bool lodged = daily is { } d && d.LodgedRegion == _region && d.LodgedUntilDay >= world.Day;
        _innTitle!.Text = Loc.F("{0} 주막, 은 {1}", _run.RegionName(_region), hero.Silver);
        string room = world.HomeOf(hero) == _region ? Loc.T("여기가 집이다, 잠자리는 공짜") : lodged ? Loc.F("방을 잡아 두었다 ({0}일까지)", daily!.LodgedUntilDay + 1) : Loc.F("하룻밤 은 {0}", price);
        _innBody!.Text = Loc.F("허기 {0}, 피로 {1}, {2}시, 길양식 {7}끼\n\n1  끼니를 든다 (은 {3}) — 허기가 가시고 시름이 조금 준다\n2  하룻밤 묵는다 (은 {4}) — 밤 {5}시에 알아서 눕는다\n3  지금 눕는다 — 여덟 시간, 방이 없으면 한데서 잔다\n4  길양식을 챙긴다 (한 끼 은 {8}, 최대 {9}끼) — 길에서 먹고, 밤길에 불을 피운다\n5  이 고을에 집을 산다 (은 {10}) — 돌아올 때마다 잠자리가 공짜다\n\n{6}",
            hunger, fatigue, world.HourOfDay, CampaignWorld.DinnerPrice, price, CampaignWorld.BedHour, room, daily?.Rations ?? 0, CampaignWorld.MealPrice, CampaignWorld.MaxRations, world.HomePrice(_region));
    }

    private void HandleInnKey(InputEventKey key)
    {
        if (_run?.Hero is not { } hero)
        {
            _inn!.Visible = false;
            return;
        }

        CampaignWorld world = _run.World;
        switch (key.Keycode)
        {
            case Key.Escape:
                _inn!.Visible = false;
                GameAudio.Play("bookClose", -10f, 100);
                break;
            case Key.Enter or Key.KpEnter:
                _inn!.Visible = false;
                VenueEntered?.Invoke("tavern");
                break;
            case Key.Key1 or Key.Kp1:
                if (world.DineObstacle(hero) is { } why1)
                {
                    Notice(LifeText.Obstacle(why1 == "silver" ? "silver" : why1));
                }
                else
                {
                    _run.Dine();
                    GameAudio.Play("handleCoins1", -12f, 100);
                    Notice(Loc.T("국밥 한 그릇에 몸이 풀린다"));
                }

                break;
            case Key.Key2 or Key.Kp2:
                if (world.LodgeObstacle(hero, 1) is { } why2)
                {
                    Notice(LifeText.Obstacle(why2));
                }
                else
                {
                    _run.Lodge(1);
                    GameAudio.Play("handleCoins2", -12f, 100);
                    Notice(Loc.T("윗방을 잡았다"));
                }

                break;
            case Key.Key3 or Key.Kp3:
                if (world.DailyObstacle(hero) is { } why3)
                {
                    Notice(LifeText.Obstacle(why3));
                }
                else
                {
                    _run.Sleep(CampaignWorld.NightHours);
                    _inn!.Visible = false;
                    GameAudio.Play("cloth1", -12f, 100);
                }

                break;
            case Key.Key4 or Key.Kp4:
                if (world.PackObstacle(hero) is { } why4)
                {
                    Notice(LifeText.Obstacle(why4));
                }
                else
                {
                    _run.Pack(1);
                    GameAudio.Play("handleCoins1", -12f, 100);
                    Notice(Loc.T("말린 밥과 장을 꾸러미에 넣었다"));
                }

                break;
            case Key.Key5 or Key.Kp5:
                if (world.HomeObstacle(hero) is { } why5)
                {
                    Notice(LifeText.Obstacle(why5));
                }
                else
                {
                    _run.BuyHome();
                    GameAudio.Play("handleCoins2", -12f, 100);
                    Notice(Loc.T("문패를 달았다 — 여기가 집이다"));
                }

                break;
            default:
                break;
        }
    }

    private void Notice(string text)
    {
        _innNotice!.Text = text;
        _noticeLeft = 3;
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
                        trade: n.CostumeTrade, rear: n.FaceRear, workPose: StreetMarketWorkPose(n),
                        paletteSeed: n.Id >= 0 ? n.Id : n.Serial);
                    if (n.Role == NpcRole.Watch)
                    {
                        DrawWatchLantern(canvas, n);
                    }

                    break;
                case 3:
                    DrawCritter(canvas, _critters[index]);
                    break;
                case 4:
                    DrawBoard(canvas);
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
                src = new Rect2(src.Position.X + src.Size.X, src.Position.Y, -src.Size.X, src.Size.Y);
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
            src = new Rect2(src.Position.X + src.Size.X, src.Position.Y, -src.Size.X, src.Size.Y);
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
        bool rear, bool moving, float walked, string? trade = null, int workPose = -1, int? paletteSeed = null)
    {
        if (_sprites is not { } sprites)
        {
            return default;
        }

        if (trade == "watch" && _watchUnit is { } guard && sprites.ForDirectionalUnit(guard, rear) is { } guardSheet)
        {
            int frame = moving ? UnitSprites.WalkFrame(walked, directional: true) : 0;
            return (guardSheet, sprites.FrameRect(frame, guardSheet, paletteSeed ?? 0));
        }

        bool folkLook = look >= 0 && look < sprites.FolkLooks.Count;
        string? role = trade switch
        {
            "smithy" => "smith",
            "market" => "merchant",
            "harbour" when culture.Name == "haein_tidecourt" => "harbourkeeper",
            "temple" => "monk",
            "tavern" => "innkeeper",
            RoomPractice => "trainee",
            _ => folkLook ? sprites.FolkLooks[look].Id : null,
        };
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
        bool ring = false, int look = -1, Character? person = null, string? trade = null, bool? rear = null, int workPose = -1, int? paletteSeed = null)
    {
        var (sheet, src) = PersonArt(culture, person, look, rear ?? (person is not null && _faceRear), moving, walked, trade, workPose, paletteSeed);
        WorldContactShadow.Draw(canvas, feet, PersonScale);
        if (ring)
        {
            canvas.DrawArc(feet - new Vector2(0, 1), 7f * PersonScale, 0, Mathf.Tau, 16, new Color("#f2c23a"), 1f);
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
            src = new Rect2(src.Position.X + src.Size.X, src.Position.Y, -src.Size.X, src.Size.Y);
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

        /// <summary>The person's id, or -1 for a townsperson nobody can talk to.</summary>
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

        /// <summary>Order the walker was made in, which seeds a townsperson's name.</summary>
        public int Serial { get; } = _serials++;

        /// <summary>A townsperson's given name, made the first time anyone asks.</summary>
        public string? Name { get; set; }

        /// <summary>How many times the hero has stopped them to talk.</summary>
        public int Talked { get; set; }

        /// <summary>What the walker is out for: an ordinary townsperson, the night watch, or a festival reveller.</summary>
        public NpcRole Role { get; init; }

        /// <summary>Inside for the night: neither drawn nor walking until dawn.</summary>
        public bool Indoors { get; set; }

        public Vector2I? Work { get; set; }

        public string? Trade { get; set; }

        public string? CostumeTrade => Role == NpcRole.Watch ? "watch" : Trade;

        public bool AtWork { get; set; }

        public Vector2I? PaidMarketDoor { get; set; }

        public int PaidMarketPartner { get; set; } = -1;

        public Vector2I? PaidMarketStand { get; set; }

        public bool PaidMarketShift => PaidMarketDoor.HasValue;

        public float Stint { get; set; }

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
