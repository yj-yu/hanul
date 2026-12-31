using System.Globalization;
using System.Text;
using Godot;
using Hanul.Client.Story;
using Hanul.Client.KeyMap;
using Hanul.Client.Ui;
using Hanul.Shared.Presentation;
using Hanul.Shared.Time;
using Hanul.Sim.Campaign;
using Hanul.Sim.Campaign.People;
using Hanul.Sim.Content;
using Hanul.Sim.Hashing;
using Hanul.Sim.Numerics;

namespace Hanul.Client.Campaign;

/// <summary>
/// The campaign map: the scenario's regions and roads, the armies on them, the player's orders (click an army,
/// right-click a region) and the chronicle. The map can be zoomed and panned, and is drawn inside its frame only.
/// When one of the player's armies meets the enemy the map stops and offers the field; the battle scene brings
/// the result back through <see cref="CampaignHandoff"/>.
/// </summary>
public partial class CampaignScene : Node2D
{
    /// <summary>The world's hash shows on the chronicle only with --debug-hud; players see the war, not the plumbing.</summary>
    private static readonly bool DebugHud = OS.GetCmdlineUserArgs().Contains("--debug-hud");

    private const int ViewWidth = 640;
    private const int ViewHeight = 360;
    private const float ArmyPickRadius = 14f;
    private const float ArmyBannerScale = 0.3f;
    private const float MinZoom = 1f;
    private const float BaseMaxZoom = 4f;
    private const float ZoomStep = 2f;
    private const float SeasonWash = 0.12f;
    private const float PanPerSecond = 160f;
    private const float LabelZoom = 1.6f;
    private const float RegionPickRadius = 16f;
    private static readonly Rect2 MapArea = new(30, 46, 456, 198);
    private static readonly Rect2 MapFrame = MapArea.Grow(18);
    // A capital at maximum zoom can still show its staff or upper eave
    // with the centre outside the clip. Match the atlas culling margin.
    private static readonly Rect2 RegionDrawBounds = MapFrame.Grow(57);
    private static readonly Color Backdrop = new("#13101d");
    private static readonly Color MapFill = new("#dccb9f");
    private static readonly Color Ink = new("#2b2117");
    private static readonly Color Track = new("#9a856a");
    private static readonly Color RoadEdge = new("#6b4f2a");
    private static readonly Color RoadFill = new("#e8cf96");
    private static readonly Color Neutral = new("#8a857c");
    private static readonly Color OutlawColor = new("#3a1f1f");
    private static readonly Color BandColor = new("#8c6b3f");
    private static readonly Color HeroColor = new("#f2c23a");
    private static readonly Color Selection = new("#fff6dc");
    private static readonly Color BattleColor = new("#c8321e");
    private static readonly Color PathColor = new("#4a3a2a");
    private static readonly Color Sea = new("#1a3862");
    private readonly MapRegionLabels _regionLabels = new(MapFrame);

    private readonly Dictionary<int, Color> _factionColor = new();

    /// <summary>Minor lords' seats, drawn like capitals.</summary>
    private readonly HashSet<int> _seats = new();
    private readonly Dictionary<int, Vector2> _armyPixels = new();
    private readonly Dictionary<int, Vector2> _armyGuideFeet = new();
    private readonly ArmyMarkerLayout _stationaryArmyLayout = new();
    private (CampaignWorld World, int Tick, int Count, Vector2[] Regions, Vector2 Camera, float Zoom)? _armyPlacementStamp;
    private readonly Dictionary<(int From, int To), int> _stackAt = new();
    private readonly List<(Army Army, float Y)> _armyDrawOrder = new();
    private Vector2[] _regionPixels = Array.Empty<Vector2>();
    private Vector2[] _projectedRegions = Array.Empty<Vector2>();
    private readonly List<int> _regionsInView = new();
    private (Vector2[] Regions, Vector2 Camera, float Zoom) _regionProjection;
    private (Vector2 Point, int Region)? _lastRegionPick;
    private CampaignRun? _run;
    private (CampaignRun Run, PendingBattle Battle)? _encounterBriefSource;
    private bool _encounterCardOnLeft;
    private int? _confirmAutoBattle;
    private WarSpirit? _openingSpirit;
    private CampaignPledgeBrief? _pledgeBrief;
    private bool _openFirstPledge;
    private CampaignSiegeBrief? _siegeBrief;
    private CampaignFieldSurvey? _fieldSurvey;
    private IReadOnlyList<GeneralSkill> _encounterSkills = Array.Empty<GeneralSkill>();
    private bool _encounterTechniqueOption;
    private ContentDatabase? _content;
    private UnitSprites? _sprites;
    private ArmyTokens? _tokens;
    private ShipArt? _ships;
    private MapLayer? _map;
    private Control? _clip;
    private readonly MapWeather _weather = new() { Art = FxArt.Load("weather") };
    private CampaignMapArt? _art;
    private MapLife? _life;
    private MapMarks? _marks;
    private WayMarks? _wayMarks;
    private SiteSheet? _landmarkMapArt;
    private bool _landmarkMapArtLoaded;
    private WeatherFronts? _fronts;
    private bool _stormOverride;
    private bool _marksSample;
    private int _marksTick = -1;
    private int _oathPick = -1;
    private float _seasonSpring = -1f;
    private string? _seasonOverride;
    private float _hourOverride = -1f;
    private float _seasonAutumn = -1f;
    private float _seasonWinter = -1f;
    private Sprite2D? _picture;
    private Sprite2D? _territory;
    private Vector2 _fitOrigin;
    private Vector2 _fitMin;
    private float _fitScale = 1f;
    private string _scenarioName = Loc.T("국경 전쟁");
    private int _selectedArmy = -1;
    private int _pickingMarchArmy = -1;
    private int _followedArmy = -1;
    private bool _savedByHand;
    private int _hoverRegion = -1;
    private float _zoom = 1f;
    private Vector2 _camera = MapArea.GetCenter();
    private bool _dragging;
    private CampaignHud? _hudView;
    private CanvasLayer? _hudLayer;
    private (int Faction, int Person)? _hudPortrait;
    private CourtPanel? _court;
    private string? _openCourt;
    private RealmPanel? _realm;
    private ManorView? _manorView;
    internal GameMenu? PhoneMenu => _menu;
    private GameMenu? _menu;
    private int _lastAutosaveDay;


    /// <summary>Days of campaign time between autosaves.</summary>
    private TownPanel? _town;
    private HeroScreen? _heroScreen;
    private bool _monthPending;
    private bool _openHeroScreen;
    private bool _heroPlan;
    private EncounterDialog? _encounterCard;
    private ProloguePlayer? _prologue;
    private CodexPanel? _codex;
    private SagaCard? _sagaCard;
    private CompanionStoryCard? _storyCard;
    private LegendPanel? _legendPanel;
    private LoreToast? _loreToast;
    private int _prologueFrom = -1;
    private string? _openCodex;
    private bool _showSaga;
    private string? _openStoryCard;
    private bool _openLegends;
    private int _openTown = -1;
    private TownView? _townView;
    private TimeBar? _timeBar;
    private FieldView? _fieldView;
    private ExplorePanel? _explorePanel;
    private PeoplePanel? _peoplePanel;
    private int _openPeople = -1;
    private Explorer? _arrivalExplorer;
    private long _arrivalRevision;
    private bool _enterTown;
    private int _walkRegion = -1;
    private string? _walkCulture;
    private float _townZoom = 1f;
    private bool _walkSquare;
    private string? _walkInside;
    private bool _townBuild;
    private bool _townTalk;
    private bool _townSpot;
    private static readonly ContentId Cloudtower = ContentId.Parse("core:region/cloudtower");
    private static readonly ContentId Lanternterrace = ContentId.Parse("core:region/lanternterrace");
    private bool _cloudtowerWalk;
    private bool _enterFields;
    private bool _fieldsPeek;
    private bool _fieldsCard;
    private string? _fieldsWay;
    private int _fieldsRoad;
    private bool _mapWays;
    private int _openJournal = -1;
    private bool _openInn;
    private string? _openDoor;
    private int _openRealm = -1;
    private string? _openDock;
    private string? _openManor;

    /// <summary>Screenshot tooling: no event window over a screen opened from the command line.</summary>
    private bool _quietEvents;
    private string? _screenshotPath;
    private int _screenshotFrame = 4;
    private int _frames;

    private CampaignWorld World => _run!.World;

    private readonly OpeningWalkCode.QuietWindow _idleCode = new();

    public override void _ExitTree()
    {
        _idleCode.Stop();
        _regionLabels.Release();
    }

    public override void _Ready()
    {
        GameAudio.Attach(this);
        ulong seed = (ulong)Time.GetTicksMsec();
        bool autoplay = false;
        string left = "core:culture/hanmoe";
        string right = "core:culture/cheonwon";
        string scenario = "border";
        string? culture = null;
        string? look = null;
        float zoom = 1f;
        int fastForward = 0;
        int speed = 8;
        bool speedGiven = false;
        string? clockStop = null;
        bool fight = false;
        bool maenaru = false;
        int select = -1;
        bool hero = false;
        string? heroCulture = null;
        int heroBand = 0;
        bool heroServe = false;
        bool heroOutlaw = false;
        int heroCompanions = 0;
        bool heroSworn = false;
        bool heroRetire = false;
        bool heroDisciple = false;
        bool heroDrill = false;
        bool heroQuests = false;
        bool heroTravel = false;
        string? saveTo = null;
        string? loadFrom = null;
        string? menuPage = null;
        foreach (string arg in OS.GetCmdlineUserArgs())
        {
            // godot --path client -- --campaign [--scenario=border|world|ID] [--culture=ID] --seed=2
            //   [--left=ID --right=ID] [--autoplay] [--fast-forward=TICKS] [--fight] [--select=ARMY] [--speed=N]
            //   [--zoom=N] [--look=REGION] [--map-screenshot=PATH] [--screenshot-frame=N] [--hero[=CULTURE]] [--hero-band=N] [--hero-serve] [--hero-outlaw]
            // --hero plays one drifter instead of a court: raise a band (B), take contracts (K), swear to a lord (J);
            // --hero-band=N raises N men before the first tick, for screenshots and headless checks.
            // --fight stops the fast-forward at the player's first battle and takes the field; with the battle
            // scene's --auto-return the result comes back here, which is how the whole loop is checked headless.
            if (arg == "--autoplay")
            {
                autoplay = true;
            }
            else if (arg == "--maenaru")
            {
                maenaru = true;
                seed = 7;
            }
            else if (arg == "--fight")
            {
                fight = true;
            }
            else if (arg == "--cloudtower-walk")
            {
                _cloudtowerWalk = true;
            }
            else if (arg == "--hero")
            {
                hero = true;
            }
            else if (arg.StartsWith("--hero=", StringComparison.Ordinal))
            {
                hero = true;
                heroCulture = arg["--hero=".Length..];
            }
            else if (arg.StartsWith("--hero-band=", StringComparison.Ordinal))
            {
                hero = true;
                heroBand = int.Parse(arg["--hero-band=".Length..], CultureInfo.InvariantCulture);
            }
            else if (arg == "--hero-serve")
            {
                // The hero swears to the court whose land they stand in before the first tick, for screenshots of service.
                hero = true;
                heroServe = true;
            }
            else if (arg == "--hero-outlaw")
            {
                // The hero takes to the hills with whatever band they have and starts raiding, for screenshots of the outlaw life.
                hero = true;
                heroOutlaw = true;
            }
            else if (arg.StartsWith("--hero-companions=", StringComparison.Ordinal))
            {
                // Up to N drifters standing where the hero stands are made willing and asked along, for screenshots of the company.
                hero = true;
                heroCompanions = int.Parse(arg["--hero-companions=".Length..], CultureInfo.InvariantCulture);
            }
            else if (arg == "--hero-drill")
            {
                // The hero drills the band raised with --hero-band once before the first tick, for screenshots of veterans.
                hero = true;
                heroDrill = true;
            }
            else if (arg == "--hero-disciple")
            {
                // The hero takes the first companion gathered as a disciple and teaches for a day, for screenshots of the school.
                hero = true;
                heroDisciple = true;
            }
            else if (arg == "--hero-retire")
            {
                // The hero names the first companion gathered their successor and steps back, for screenshots of the second generation.
                hero = true;
                heroRetire = true;
            }
            else if (arg == "--hero-sworn")
            {
                // The hero swears kinship with the first companion gathered, for screenshots of the road page.
                hero = true;
                heroSworn = true;
            }
            else if (arg == "--hero-quests")
            {
                // The court of the land the hero stands in posts one quest of each kind, for screenshots of the board.
                hero = true;
                heroQuests = true;
            }
            else if (arg == "--hero-travel")
            {
                // The hero takes the first quest of the board they can and rides toward it, for screenshots of the road.
                hero = true;
                heroQuests = true;
                heroTravel = true;
            }
            else if (arg.StartsWith("--select=", StringComparison.Ordinal))
            {
                select = int.Parse(arg["--select=".Length..], CultureInfo.InvariantCulture);
            }
            else if (arg.StartsWith("--scenario=", StringComparison.Ordinal))
            {
                scenario = arg["--scenario=".Length..];
            }
            else if (arg.StartsWith("--culture=", StringComparison.Ordinal))
            {
                culture = arg["--culture=".Length..];
            }
            else if (arg.StartsWith("--left=", StringComparison.Ordinal))
            {
                left = arg["--left=".Length..];
            }
            else if (arg.StartsWith("--right=", StringComparison.Ordinal))
            {
                right = arg["--right=".Length..];
            }
            else if (arg.StartsWith("--seed=", StringComparison.Ordinal))
            {
                seed = ulong.Parse(arg["--seed=".Length..], CultureInfo.InvariantCulture);
            }
            else if (arg.StartsWith("--fast-forward=", StringComparison.Ordinal))
            {
                fastForward = int.Parse(arg["--fast-forward=".Length..], CultureInfo.InvariantCulture);
            }
            else if (arg.StartsWith("--speed=", StringComparison.Ordinal))
            {
                speed = int.Parse(arg["--speed=".Length..], CultureInfo.InvariantCulture);
                speedGiven = true;
            }
            else if (arg.StartsWith("--clock-stop=", StringComparison.Ordinal))
            {
                // Screenshot tooling: show the time bar stopped by itself for a reason (war, family, offer, season ...).
                clockStop = arg["--clock-stop=".Length..];
            }
            else if (arg.StartsWith("--zoom=", StringComparison.Ordinal))
            {
                zoom = float.Parse(arg["--zoom=".Length..], CultureInfo.InvariantCulture);
            }
            else if (arg.StartsWith("--map-season=", StringComparison.Ordinal))
            {
                // Screenshot tooling: paint the terrain in this season whatever the calendar says.
                _seasonOverride = arg["--map-season=".Length..];
            }
            else if (arg.StartsWith("--map-hour=", StringComparison.Ordinal))
            {
                _hourOverride = float.Parse(arg["--map-hour=".Length..], CultureInfo.InvariantCulture);
            }
            else if (arg == "--map-storm")
            {
                // Screenshot tooling: a full-grown weather front over the middle of the map.
                _stormOverride = true;
            }
            else if (arg == "--map-marks")
            {
                // Screenshot tooling: a few months of war already written on the land.
                _marksSample = true;
            }
            else if (arg.StartsWith("--look=", StringComparison.Ordinal))
            {
                look = arg["--look=".Length..];
            }
            else if (arg.StartsWith("--court=", StringComparison.Ordinal))
            {
                _openCourt = arg["--court=".Length..];
            }
            else if (arg.StartsWith("--prologue=", StringComparison.Ordinal))
            {
                // Screenshot tooling: play the opening from one of its panels even on a resumed or autoplayed map.
                _prologueFrom = int.Parse(arg["--prologue=".Length..], CultureInfo.InvariantCulture);
            }
            else if (arg.StartsWith("--codex=", StringComparison.Ordinal))
            {
                // Screenshot tooling: open the codex on a lore id, a category name or "chronicle".
                _openCodex = arg["--codex=".Length..];
            }
            else if (arg == "--legends")
            {
                // Screenshot tooling: open the spreading legends panel on the first frame.
                _openLegends = true;
            }
            else if (arg.StartsWith("--story-card=", StringComparison.Ordinal))
            {
                // Screenshot tooling: open a companion story's card (a story id) on the first frame of a hero's war.
                _openStoryCard = arg["--story-card=".Length..];
            }
            else if (arg == "--saga-card" || arg == "--saga-card=last")
            {
                // Screenshot tooling: let the saga card open even while the AI plays; "last" opens only on the latest beat.
                _showSaga = true;
                _sagaLast = arg.EndsWith("last", StringComparison.Ordinal);
            }
            else if (arg.StartsWith("--town=", StringComparison.Ordinal))
            {
                _openTown = int.Parse(arg["--town=".Length..], CultureInfo.InvariantCulture);
            }
            else if (arg.StartsWith("--act", StringComparison.Ordinal))
            {
                ParseActFlag(arg);
            }
            else if (arg.StartsWith("--town-season=", StringComparison.Ordinal))
            {
                // Screenshot tooling: dress the walkable town in a season (winter, summer...) whatever the calendar says.
                TownView.SeasonOverride = arg["--town-season=".Length..];
            }
            else if (arg.StartsWith("--walk=", StringComparison.Ordinal))
            {
                // Screenshot tooling: walk into a region's town (REGION[:square|:venue]); --town-build opens the holder's hand.
                string[] parts = arg["--walk=".Length..].Split(':');
                // REGION is an index, region key, or a culture key for the first town of that culture.
                if (int.TryParse(parts[0], NumberStyles.Integer, CultureInfo.InvariantCulture, out int walkAt))
                {
                    _walkRegion = walkAt;
                }
                else
                {
                    _walkCulture = parts[0];
                }

                _walkSquare = parts.Length > 1 && parts[1] == "square";
                _walkInside = parts.Length > 1 && parts[1] != "square" ? parts[1] : null;
                _enterTown = true;
            }
            else if (arg.StartsWith("--town-zoom=", StringComparison.Ordinal))
            {
                _townZoom = float.Parse(arg["--town-zoom=".Length..], CultureInfo.InvariantCulture);
            }
            else if (arg == "--town-build")
            {
                _townBuild = true;
            }
            else if (arg == "--town-talk")
            {
                _townTalk = true;
            }
            else if (arg == "--town-spot")
            {
                _townSpot = true;
            }
            else if (arg == "--hero-screen")
            {
                // Screenshot tooling: open the hero's screen after the fast-forward, as at the start of a month.
                _openHeroScreen = true;
            }
            else if (arg == "--hero-plan")
            {
                // The hero takes the recommended plan of days before the fast-forward, for screenshots of a month's ledger.
                _heroPlan = true;
            }
            else if (arg == "--walk")
            {
                // Screenshot tooling: walk into the town where the hero stands after the fast-forward.
                _enterTown = true;
            }
            else if (arg.StartsWith("--fields-road", StringComparison.Ordinal) || arg.StartsWith("--fields-bandits", StringComparison.Ordinal) || arg.StartsWith("--fields-camp", StringComparison.Ordinal))
            {
                // Screenshot tooling: set out along a wild way and stop beside a traveller (-road), before a bandit camp
                // with its card open (-bandits), or just in sight of the camp (-camp).
                _enterFields = true;
                _fieldsWay = arg.Contains('=') ? arg[(arg.IndexOf('=') + 1)..] : string.Empty;
                _fieldsRoad = arg.StartsWith("--fields-road", StringComparison.Ordinal) ? 1 : arg.StartsWith("--fields-bandits", StringComparison.Ordinal) ? 2 : 3;
            }
            else if (arg == "--map-ways")
            {
                // Screenshot tooling: lay a highway, a toll gate and a bandit camp with a bounty on the ways round the hero.
                _mapWays = true;
            }
            else if (arg.StartsWith("--fields-way", StringComparison.Ordinal))
            {
                // Screenshot tooling: walk out into the fields and set out along a wild way (=KIND picks the way's kind).
                _enterFields = true;
                _fieldsWay = arg.Contains('=') ? arg[(arg.IndexOf('=') + 1)..] : string.Empty;
                _fieldsCard = arg.StartsWith("--fields-way-card", StringComparison.Ordinal);
            }
            else if (arg is "--fields" or "--fields-peek" or "--fields-card")
            {
                // Screenshot tooling: walk out into the fields where the hero stands; -peek draws every place there,
                // -card also opens the first place's card.
                _enterFields = true;
                _fieldsPeek = arg != "--fields";
                _fieldsCard = arg == "--fields-card";
            }
            else if (arg.StartsWith("--people=", StringComparison.Ordinal))
            {
                _openPeople = int.Parse(arg["--people=".Length..], CultureInfo.InvariantCulture);
            }
            else if (arg.StartsWith("--journal=", StringComparison.Ordinal))
            {
                _openJournal = int.Parse(arg["--journal=".Length..], CultureInfo.InvariantCulture);
            }
            else if (arg.StartsWith("--door=", StringComparison.Ordinal))
            {
                // Screenshot tooling: walk into town and open a door's card (office, barracks).
                _enterTown = true;
                _openDoor = arg["--door=".Length..];
            }
            else if (arg == "--inn")
            {
                _enterTown = true;
                _openInn = true;
            }
            else if (arg.StartsWith("--manor=", StringComparison.Ordinal))
            {
                // Screenshot tooling: open the manor screen as page[:estate to select or place[@x,y]].
                _openManor = arg["--manor=".Length..];
            }
            else if (arg.StartsWith("--city=", StringComparison.Ordinal))
            {
                _openCity = int.Parse(arg["--city=".Length..], CultureInfo.InvariantCulture);
            }
            else if (arg.StartsWith("--march-preview=", StringComparison.Ordinal))
            {
                _forcedPreview = int.Parse(arg["--march-preview=".Length..], CultureInfo.InvariantCulture);
            }
            else if (arg.StartsWith("--ping=", StringComparison.Ordinal))
            {
                // Screenshot tooling: look at a region as a click on a chronicle line does.
                _pingOnStart = int.Parse(arg["--ping=".Length..], CultureInfo.InvariantCulture);
            }
            else if (arg == "--chronicle")
            {
                _openChronicle = true;
            }
            else if (arg == "--next-up")
            {
                _openNextUp = true;
            }
            else if (arg.StartsWith("--dock=", StringComparison.Ordinal))
            {
                _openDock = arg["--dock=".Length..];
            }
            else if (arg.StartsWith("--goals=", StringComparison.Ordinal))
            {
                _openGoals = int.Parse(arg["--goals=".Length..], CultureInfo.InvariantCulture);
            }
            else if (arg.StartsWith("--books=", StringComparison.Ordinal))
            {
                _openBooks = int.Parse(arg["--books=".Length..], CultureInfo.InvariantCulture);
            }
            else if (arg.StartsWith("--ways=", StringComparison.Ordinal))
            {
                _openCulture = int.Parse(arg["--ways=".Length..], CultureInfo.InvariantCulture);
            }
            else if (arg.StartsWith("--faith=", StringComparison.Ordinal))
            {
                _openFaith = int.Parse(arg["--faith=".Length..], CultureInfo.InvariantCulture);
            }
            else if (arg.StartsWith("--treasury=", StringComparison.Ordinal))
            {
                _openTreasury = int.Parse(arg["--treasury=".Length..], CultureInfo.InvariantCulture);
            }
            else if (arg.StartsWith("--stratagems=", StringComparison.Ordinal))
            {
                _openStratagems = int.Parse(arg["--stratagems=".Length..], CultureInfo.InvariantCulture);
            }
            else if (arg.StartsWith("--fire-event=", StringComparison.Ordinal))
            {
                _fireEvent = arg["--fire-event=".Length..];
            }
            else if (arg.StartsWith("--council=", StringComparison.Ordinal))
            {
                _openCouncil = int.Parse(arg["--council=".Length..], CultureInfo.InvariantCulture);
            }
            else if (arg.StartsWith("--realm=", StringComparison.Ordinal))
            {
                _openRealm = int.Parse(arg["--realm=".Length..], CultureInfo.InvariantCulture);
            }
            else if (arg.StartsWith("--save=", StringComparison.Ordinal))
            {
                // Headless check of saving: after the fast-forward the war is written into this slot.
                saveTo = arg["--save=".Length..];
            }
            else if (arg.StartsWith("--load=", StringComparison.Ordinal))
            {
                loadFrom = arg["--load=".Length..];
            }
            else if (arg.StartsWith("--era=", StringComparison.Ordinal))
            {
                // The age the war opens in, by name (strife_3, strife_24, strife_40).
                CampaignHandoff.Saga = new SagaSetting(ContentId.Parse("core:era/" + arg["--era=".Length..]), Array.Empty<ContentId>(), Array.Empty<ContentId>());
            }
            else if (arg.StartsWith("--menu=", StringComparison.Ordinal))
            {
                // Screenshot tooling: open the Esc menu on a page (main, save, load).
                menuPage = arg["--menu=".Length..];
            }
            else if (arg.StartsWith("--map-screenshot=", StringComparison.Ordinal))
            {
                _screenshotPath = arg["--map-screenshot=".Length..];
                UiFx.Still = true;
            }
            else if (arg.StartsWith("--screenshot-frame=", StringComparison.Ordinal))
            {
                _screenshotFrame = int.Parse(arg["--screenshot-frame=".Length..], CultureInfo.InvariantCulture);
            }
        }

        int selectedCourt = -1;
        if (CampaignHandoff.Run is null && GameStart.Take() is { Mode: not GameStart.Kind.Skirmish } start)
        {
            // Started from the title's new-game card rather than from flags.
            scenario = start.Scenario;
            maenaru = start.Maenaru;
            seed = start.Seed;
            hero = start.Mode == GameStart.Kind.Hero;
            heroCulture = hero ? start.Culture : null;
            culture = hero ? null : start.Culture;
            selectedCourt = start.CourtIndex;
        }

        _content = ContentPaths.StartScene(CampaignHandoff.Run?.Content);
        if (loadFrom is not null && CampaignHandoff.Run is null)
        {
            // No map has been built yet. Resume right here, without sending an
            // empty campaign scene to the renderer and starting it all over again.
            if (RestoreSlot(_content, loadFrom) is { } problem)
            {
                GD.PushError($"--load={loadFrom}: {problem}");
            }
            else
            {
                GD.Print($"loaded {loadFrom} {DescribeSnapshot(CampaignHandoff.Run!.World)}");
                GetTree().Paused = false;
            }
        }

        NameRoman.Use(_content);
        _sprites = UnitSprites.Load();
        _tokens = new ArmyTokens(_sprites);
        _ships = ShipArt.Load();
        bool fresh = CampaignHandoff.Run is null;
        using var preparedMap = CampaignHandoff.PreparedMap;
        CampaignHandoff.PreparedMap = null;
        if (CampaignHandoff.Run is { } resumed)
        {
            _run = resumed;
            _resumePersonalField = CanReopenPersonalField;
            _scenarioName = CampaignHandoff.ScenarioName ?? _scenarioName;
        }
        else
        {
            // The hero setup screen hands over the scenario, the seed and the person it made or picked.
            if (CampaignHandoff.Scenario is { } handedScenario)
            {
                scenario = handedScenario;
            }

            if (CampaignHandoff.Seed is { } handedSeed)
            {
                seed = handedSeed;
            }

            int heroPick = CampaignHandoff.HeroPick;
            HeroSetup? madeHero = CampaignHandoff.HeroSetup;
            HeroSetup? officer = null;
            if (CampaignHandoff.DraftCourt >= 0 && madeHero != null)
            {
                officer = madeHero;
                madeHero = null;
                heroPick = -1;
                hero = false;
                culture = officer.Culture.ToString();
                selectedCourt = CampaignHandoff.DraftCourt;
            }
            hero |= heroPick >= 0 || madeHero is not null;
            CampaignHandoff.ClearHeroChoice();
            if (_cloudtowerWalk)
            {
                scenario = CampaignSetup.DefaultScenario.ToString();
                hero = true;
                heroPick = -1;
                _enterFields = true;
                madeHero = new HeroSetup
                {
                    GivenName = "이슬",
                    FamilyName = "서",
                    Culture = ContentId.Parse("core:culture/misttower"),
                    Origin = Cloudtower,
                    Abilities = new[] { 42, 48, 38, 40, 48 },
                };
            }

            if (maenaru)
            {
                scenario = "border";
                left = "core:culture/hanmoe";
                right = "core:culture/cheonwon";
                hero = true;
                autoplay = false;
            }
            ContentId scenarioId = CampaignSetup.ScenarioId(scenario);
            CampaignSetup setup = scenarioId == CampaignSetup.BorderWarScenario
                ? CampaignSetup.BorderWar(_content, seed, ContentId.Parse(left), ContentId.Parse(right))
                : CampaignSetup.FromScenario(_content, scenarioId, seed);
            int leadArmy = -1;
            if (maenaru)
            {
                setup = setup.AtMaenaru();
                leadArmy = Enumerable.Range(0, setup.Armies.Count).First(i => setup.Armies[i].Faction == 0
                    && setup.Armies[i].Region == ContentId.Parse("core:region/maenaru"));
                _openFirstPledge = true;
            }
            if (madeHero is not null)
            {
                setup = setup.WithHero(madeHero);
            }

            if (CampaignHandoff.Saga is { } saga)
            {
                setup = setup.WithSaga(saga.Era, saga.Off, saga.On);
                CampaignHandoff.Saga = null;
            }

            setup = setup.WithLegacy(Story.AgeBook.ForNewWorld());

            // Several courts can share a culture. Keep the particular seat that the player tapped.
            int playerFaction = (uint)selectedCourt < (uint)setup.Factions.Count ? selectedCourt :
                culture is null ? 0 : Math.Max(0, CampaignSetup.FactionOf(setup, ContentId.Parse(culture)));
            if (officer != null)
            {
                int column = Enumerable.Range(0, setup.Armies.Count).First(i => setup.Armies[i].Faction == playerFaction);
                setup = setup.WithCommander(column, officer);
            }
            _scenarioName = _content.GetScenario(scenarioId).Names.Local();
            _run = new CampaignRun(_content, setup, playerFaction, autoplay, hero, heroCulture is null ? null : ContentId.Parse(heroCulture), heroPick, leadArmy) { FightOwnBattles = !autoplay || fight, ScenarioKey = scenarioId.ToString(), LeftCulture = left, RightCulture = right };
            if (maenaru)
            {
                _run.PrologueShown = true;
                fastForward = 2;
            }
            _run.AnswersSaga = _showSaga;
            CampaignHandoff.Run = _run;
            CampaignHandoff.ScenarioName = _scenarioName;
            _run.Time.SetLevel(speedGiven ? ClockLevelOf(speed) : GameOptions.ClockLevel);
            if ((speedGiven && speed <= 0) || (!speedGiven && !autoplay && _screenshotPath is null && fastForward == 0))
            {
                // A new war opens standing still, as in the grand strategy games: look around, then Space lets time run.
                _run.Time.Pause();
            }
        }

        _run.AutoPause = GameOptions.AutoPause;

        var lordsOfCulture = new Dictionary<ContentId, int>();
        for (int f = 0; f < World.Factions.Count; f++)
        {
            Faction faction = World.Factions[f];
            Color colour = new Color(_content.GetCulture(faction.Culture).Palette.Base);
            if (faction.Minor)
            {
                // A minor lord wears its culture's colour turned a little round the wheel and lightened, so its
                // land reads as kin to the big court around it but plainly its own.
                int k = lordsOfCulture.GetValueOrDefault(faction.Culture);
                lordsOfCulture[faction.Culture] = k + 1;
                colour.ToHsv(out float h, out float sat, out float v);
                float turn = (k % 2 == 0 ? 0.08f : -0.08f) * (1 + k / 2);
                colour = Color.FromHsv(((h + turn) % 1f + 1f) % 1f, Math.Clamp(sat * 0.8f + 0.1f, 0f, 1f), Math.Clamp(v * 0.85f + 0.2f, 0f, 1f));
                _seats.Add(faction.Seat);
            }

            _factionColor[f] = colour;
        }

        ReloadPaint.TryGetValue(_run, out Underlay? prior);
        if (prior != null)
        {
            ReloadPaint.Remove(_run);
            if (!TownSpatialView.ExplorationEnabled || prior.Shape.Light != GameOptions.LowGraphics)
                prior = null;
        }
        _art = CampaignMapArt.Find(World, out var pixels, prior?.Art,
            fresh && preparedMap?.Matches(_run) == true ? preparedMap : null);
        using (pixels)
        {
            LayOutRegions();
            if (pixels != null && _art != null && TownSpatialView.ExplorationEnabled)
                _relief = SampleRelief(_art, pixels.Heights, pixels.Ids);
            else if (prior != null && _art != null && ReferenceEquals(_art.Picture, prior.Art.Picture)
                && prior.Shape.Origin == FitOf(_art.OriginUnits))
                _relief = prior.Shape;
        }
        IReadOnlyDictionary<(int, int), Vector2>? bends = _art?.RoadBends(World, FitOf);
        _life = new MapLife(World, bends) { Ships = _ships };
        _marks = new MapMarks(World, bends);
        _wayMarks = new WayMarks(World, bends, _regionPixels);
        if (_marksSample)
        {
            _marks.Sample();
        }
        _marksTick = World.Tick;
        BuildMapLayer();
        BuildTownView();
        BuildFieldView();
        PostFx.Attach(this, vignette: 0.30f, bloom: 0.3f, tilt: 0.45f);
        BuildHud();
        if (!TouchDeck.Portrait) BuildFirstSteps(OS.GetCmdlineUserArgs().Contains("--first-steps"));
        BuildMenu();
        if (SaveSlots.RecoveredNote is { } recovered)
        {
            SaveSlots.RecoveredNote = null;
            _menu?.Toast(recovered, bad: true);
        }
        _lastAutosaveDay = World.Day;
        if (_prologueFrom >= 0 || (fresh && !_run.Autoplay && _screenshotPath is null && !_run.PrologueShown && !_enterTown && !_cloudtowerWalk))
        {
            StartPrologue(Math.Max(0, _prologueFrom));
        }

        if (menuPage is not null && _menu is not null)
        {
            _menu.PauseTree = _screenshotPath is null;
            _menu.Caption = $"{_scenarioName}, {_run.Clock(World.Tick)}";
            if (menuPage == "options")
            {
                _menu.OpenOptions();
            }
            else if (menuPage == "keys")
            {
                _menu.OpenKeys();
            }
            else
            {
                _menu.Open(toLoad: menuPage == "load", toSave: menuPage == "save");
            }
        }
        if (!fresh)
        {
            if (_run.AwaitingBattle is null && _run.PendingArmyManeuver() is { } pending
                && World.ArmyById(pending.Army) is { } ordered && _run.Commands(ordered))
            {
                _selectedArmy = ordered.Id;
            }
            OpenStartupWalkViews();
            return;
        }

        _selectedArmy = select;
        if (heroBand > 0 && _run.HeroMode)
        {
            RaiseBand(heroBand);
            if (heroDrill)
            {
                _run.StepOnce();
                _run.Drill();
                _run.StepOnce();
            }
        }

        if (heroServe && _run.HeroMode)
        {
            _run.StepOnce();
            EnterService();
        }

        if (heroOutlaw && _run.HeroMode)
        {
            _run.StepOnce();
            TurnOutlaw();
            _run.StepOnce();
            if (_run.Hero is { Post: CharacterPost.Chief, Army: >= 0 } chief)
            {
                _run.Raid(chief.Army);
            }
        }

        if (heroCompanions > 0 && _run.HeroMode)
        {
            GatherCompany(heroCompanions);
        }

        if (heroSworn && _run.HeroMode)
        {
            SwearWithFirstCompanion();
        }

        if (heroDisciple && _run.HeroMode)
        {
            TeachFirstCompanion();
        }

        if (heroRetire && _run.HeroMode)
        {
            RetireToFirstCompanion();
        }

        if (heroQuests && _run.HeroMode)
        {
            PostQuestsHere();
        }

        if (heroTravel && _run.HeroMode)
        {
            SetOutOnAQuest();
        }

        if (_heroPlan && _run.HeroMode && _heroScreen is not null)
        {
            _run.StepOnce();
            _heroScreen.Open(_run, newMonth: false);
            _heroScreen.HandleKey(new InputEventKey { Keycode = Key.R, Pressed = true });
            _heroScreen.Close();
        }

        for (int i = 0; i < fastForward && _run.StepOnce(); i++)
        {
        }

        if (clockStop is not null && Enum.TryParse(clockStop, ignoreCase: true, out AutoPauseKind stopKind))
        {
            _run.Time.StopFor(stopKind);
        }

        if (_run.HeroMode && _run.MonthTurns && !_run.Autoplay && !_run.Delegates(CampaignDelegation.Routine) && (_openHeroScreen || (_screenshotPath is null && fastForward == 0 && !_enterTown && !_enterFields)))
        {
            // The hero's road opens on the hero's screen: who they are, the plan of the month, and the doors from here.
            _monthPending = true;
        }

        if (saveTo is not null)
        {
            string? error = SaveInto(saveTo);
            GD.Print(error is null ? $"saved {saveTo} {DescribeSnapshot(World)}" : $"save {saveTo} failed: {error}");
        }

        OpenStartupWalkViews();

        if (_pingOnStart >= 0)
        {
            LookAtRegion(_pingOnStart);
        }

        if (_openPeople >= 0)
        {
            OpenPeople();
            _peoplePanel?.HandleKey(new InputEventKey { Keycode = Key.Key1 + _openPeople, Pressed = true });
        }

        if (_openJournal >= 0 && _run.HeroMode)
        {
            OpenJournal();
            _explorePanel?.HandleKey(new InputEventKey { Keycode = Key.Key1 + _openJournal, Pressed = true });
        }

        _zoom = Math.Clamp(zoom, MinZoom, MaxZoom);
        if (look == "monster" && World.Monsters.Count > 0)
        {
            // Screenshot tooling: the first beast settled on the map, with no event window over it.
            _camera = _regionPixels[World.Monsters[0].Region];
            _quietEvents = true;
        }
        else if (look is not null && look != "monster" && World.TryGetRegionIndex(ContentId.Parse(look), out int lookAt))
        {
            _camera = _regionPixels[lookAt];
        }
        else if (_run.HeroMode && _run.Hero is { } played)
        {
            // The hero's story opens where they stand.
            int at = World.LocationOf(played);
            if (at >= 0)
            {
                _camera = _regionPixels[at];
            }

            if (played.Army >= 0)
            {
                _selectedArmy = played.Army;
            }
        }

        ClampCamera();
        if (fight && _run.AwaitingBattle is { } waiting)
        {
            Autosave();
            CampaignHandoff.Open(_run, waiting);
            _screenshotPath = null;
            GetTree().CallDeferred(SceneTree.MethodName.ChangeSceneToFile, Main.BattleScenePath);
        }
    }

    private void AnnounceTechniqueGrowth(CampaignRun run, IReadOnlyList<CampaignEvent> fresh)
    {
        CampaignEvent? latest = fresh.LastOrDefault(entry => entry.CharacterA == run.HeroId
            && entry.Kind is CampaignEventKind.GeneralTechniqueLearned or CampaignEventKind.GeneralTechniqueAdvanced);
        if (latest is null || (latest.TechniqueAdvance?.Current ?? latest.TechniqueLearned) is not { } current)
            return;

        string title = GeneralSkillText.GrowthHeadline(latest, current);
        string details = GeneralSkillText.GrowthDetails(latest, current);
        string notice = details.Length > 0 ? $"{title}, {details}" : title;
        if (_town is { Visible: true } town && _heroScreen is not { Visible: true })
            town.ShowTechniqueProgress(notice, current.Id);
        else
            _menu?.Toast(notice);

        GameAudio.Play("confirmation_001", -8f, 300);
    }

    public override void _Process(double delta)
    {
        if (_run is null)
        {
            return;
        }

        HoldClock();
        if (!_atlasActive && WalkingField && _relief != null) _idleCode.RequestMap();
        if (_idleCode.Pending)
            _idleCode.Update(delta, _run.Time.PlayerPaused && !_run.Autoplay && _screenshotPath == null
                && (_run.Time.Holds is ClockHold.None or ClockHold.Story)
                && !_run.FightingElsewhere && _run.AwaitingBattle == null && _run.AutoResolvingBattle == null
                && !SceneFade.Busy && !CampaignHandoff.Active && !_dragging && !Input.IsAnythingPressed());
        int beforeUpdate = World.Tick;
        if (_run.WaitingForPorter != null && !CampaignOverlayOpen && _run.AwaitingBattle == null)
            _townView?.CheckHeldDirectionBeforeWait();
        _run.Update(delta);
        if (_run.MarketLandingSince(beforeUpdate) is >= 0 and var landing
            && _selectedArmy < 0 && MapWalkOrigin() == landing)
            EnterMapFields(-1);

        ShowTime((float)delta);
        if (GameOptions.AutosaveDays > 0 && World.Day - _lastAutosaveDay >= GameOptions.AutosaveDays)
        {
            Autosave();
        }

        if (Demo.Active && !_run.Autoplay && World.Day >= Demo.CampaignDays && _menu is { IsOpen: false } demoEnd)
        {
            // The demo's war ends here with a thank-you card.
            demoEnd.Caption = $"{_scenarioName}, {_run.Clock(World.Tick)}";
            demoEnd.PauseTree = _screenshotPath is null;
            demoEnd.OpenDemoEnd();
            return;
        }

        IReadOnlyList<CampaignEvent> fresh = _run.TakeFreshEvents();
        FollowHandoverOnMap(_run, fresh);
        WatchFinishedAnnals(fresh, delta);
        PlayCampaignSounds(fresh);
        AnnounceTechniqueGrowth(_run, fresh);
        if (fresh.LastOrDefault(e => e.Kind == CampaignEventKind.BanditRoadCargoNewsHeard && e.CharacterA == _run.HeroId) is { } cargoNews)
            _menu?.Toast(_run.BanditRoadCargoNewsLine(cargoNews.Region, cargoNews.Value, cargoNews.Amount));
        PresentPlayerBattleReview(_run);
        PresentWitnessLetter(_run, fresh);
        AnnounceLore(fresh);
        NoteAchievements(fresh);
        if (_run.TakeMarketDeliveryNotice() is { } receipt && _city?.ShowsDeliveryAt(receipt.Region) != true)
            _menu?.Toast(_run.MarketDeliveryReceiptLine(receipt.Commodity, receipt.Units), bad: receipt.Units <= 0);
        if (_run.HeroMode && _run.MonthTurns && !_run.Autoplay && !_run.Delegates(CampaignDelegation.Routine) && fresh.Any(e => e.Kind == CampaignEventKind.MonthBegan && e.CharacterA == _run.HeroId))
        {
            _monthPending = true;
        }

        if (_monthPending && _heroScreen is { Visible: false } && _run.AwaitingBattle is null
            && _run.ReadySeasonalRoadDestination is null
            && _encounterCard is not { Visible: true } && _supplyLineCard is not { IsOpen: true }
            && _battlefieldRiteCard is not { IsOpen: true } && _memorialVisitCard is not { IsOpen: true }
            && _townView is not { Active: true, InnOpen: true } && _fieldView is not { Active: true } && _menu is not { IsOpen: true })
        {
            _monthPending = false;
            OpenHeroScreen(newMonth: World.AgendaOf(_run.HeroId)?.Last is not null);
        }

        _heroScreen?.Refresh();
        if (_marks is not null)
        {
            _marks.Note(fresh);
            _marks.Update(Math.Clamp(World.Tick - _marksTick, 0, CampaignWorld.TicksPerDay));
            _marksTick = World.Tick;
        }
        UpdatePrompt();
        UpdateExplorationFocus();
        bool exploring = ExploringLocally;
        if (_clip is not null)
        {
            _clip.Visible = !PhoneCovered && !exploring && !_openingWalk && _prologue is not { Playing: true };
        }

        if (!exploring && !_openingWalk)
        {
            PanWithKeys((float)delta);
            UpdateArmyFollow();
            PlaceArmies();
            UpdateMapArt();
            float hour = MapHour;
            _weather.Update(delta, World.CurrentSeason?.Id, hour, MapFrame);
            _life?.Update(delta, new Rect2(FitFromScreen(MapArea.Position), MapArea.Size / _zoom));
            if (_clip is not null)
            {
                _clip.Modulate = Daylight.MapTint(hour);
            }
            _map?.QueueRedraw();
        }

        else if (exploring)
        {
            _followedArmy = -1;
        }

        // The emulated pointer rests at the centre on phones. A stale hover would draw
        // a second (often reverse) route immediately after the march was confirmed.
        if (!TouchDeck.Portrait || PhoneHero) _hoverRegion = RegionAt(GetLocalMousePosition());
        else if (_selectedArmy >= 0) _hoverRegion = -1;
        if (_selectedArmy >= 0 && World.ArmyById(_selectedArmy) is not { IsAlive: true })
        {
            _selectedArmy = -1;
        }

        if ((_pickingWaypointArmy >= 0 && _pickingWaypointArmy != _selectedArmy)
            || (_marchWaypoint is not null && (WaypointArmy() is not { } ordered || WaypointFor(ordered) < 0)))
        {
            CancelMarchWaypoint();
        }

        if (_pickingMarchArmy >= 0 && (_pickingMarchArmy != _selectedArmy || exploring
            || CampaignOverlayOpen || _run.AwaitingBattle is not null || !CommandApplies("map.march_target")))
        {
            CancelMarchTarget();
        }

        UpdateHud(exploring);
        if (_run.AwaitingBattle is not null)
        {
            _campProvisionCard?.Close();
            _reliefWagonCard?.Close();
            _reinforcementCard?.Close();
            _delegationCard?.Close();
            _campGamesCard?.Close();
            _supplyLineCard?.Close();
            _battlefieldRiteCard?.Close();
            _memorialVisitCard?.Close();
        }
        if (_openCourt is not null && _court is not null && (_run.ViewFaction >= 0 || _run.HeroMode))
        {
            // Screenshot tooling: open the court on a page without a keypress.
            Color accent = _factionColor.TryGetValue(_run.ViewFaction, out Color c) ? c : Colors.White;
            _court.Open(_run, accent);
            _court.Show(_openCourt);
            _openCourt = null;
        }

        if (_court is not null)
        {
            _court.ArmyId = _selectedArmy;
            _court.Refresh();
        }

        if (_openDock is not null && _hudView is not null && Enum.TryParse(_openDock, true, out MenuGroup openGroup))
        {
            // Screenshot tooling: open one of the dock's menus (talk, work, war, realm, travel, life, system).
            _hudView.ShowMenu(openGroup);
            _openDock = null;
        }

        if (_openRealm >= 0 && _realm is not null && _run.ViewFaction >= 0)
        {
            // Screenshot tooling: open the realm screen on a page (0 lands .. 5 victory) without a keypress.
            _realm.Open(_run);
            _realm.ShowPage(_openRealm);
            _openRealm = -1;
        }

        if (_openManor is not null && _manorView is not null)
        {
            OpenManorForScreenshot(_openManor);
            _openManor = null;
            _quietEvents = true;
        }

        _realm?.Refresh();
        OpenCouncilForScreenshot();
        EventsForScreenshot();
        _council?.Refresh();
        OpenFaithForScreenshot();
        _faith?.Refresh();
        OpenCultureForScreenshot();
        _culture?.Refresh();
        OpenGoalsForScreenshot();
        _goals?.Refresh();
        _dojos?.Refresh();
        OpenBooksForScreenshot();
        OpenCityForScreenshot();
        _city?.Refresh();
        if (_openTown >= 0 && _town is not null && _run.HeroMode)
        {
            // Screenshot tooling: open the town screen on a page (0 deeds .. 4 skills) without a keypress.
            _town.Open(_run, _openTown);
            _openTown = -1;
        }

        OpenActionMenuForScreenshot();
        // Finish the open prompt before showing another. A pending saga goes first when both are new.
        bool reviewingDeparture = _hudView!.DeploymentOpen || _trainingDeparture is { IsOpen: true } || _supplyLineCard is { IsOpen: true }
            || _battlefieldRiteCard is { IsOpen: true } || _memorialVisitCard is { IsOpen: true };
        if (!reviewingDeparture && _encounterCard is not { Visible: true } && _eventWindow is not { Visible: true })
        {
            WatchSaga();
        }

        ShowArrival();

        if (!reviewingDeparture && !StoryShowing() && _eventWindow is not { Visible: true })
        {
            _encounterCard?.Watch(_run);
        }

        if (!reviewingDeparture)
            WatchEventWindow();
        _town?.Refresh();
        QueueRedraw();

        if (_screenshotPath is not null && ++_frames > _screenshotFrame)
        {
            Error saved = GetViewport().GetTexture().GetImage().SavePng(_screenshotPath);
            GD.Print($"screenshot {_screenshotPath} {saved} tick={World.Tick} hash={_run.LastHash:x16}");
            GetTree().Quit();
        }
    }

    // While an overlay owns the controls, the world can still advance under the existing clock rules.
    private bool ExploringLocally => _townView is { Active: true } || _fieldView is { Active: true, Visible: true };

    private bool CampaignOverlayOpen => _menu is { IsOpen: true } || CampaignPanelOpen;

    // A pause-menu save can remember the walk behind the menu. It cannot
    // replay a choice that belongs to another panel or an encounter.
    private bool CampaignPanelOpen => _run?.AutoResolvingBattle is not null || _commandBar is { IsOpen: true }
        || _retirementDialog is { Visible: true } || _trainingDeparture is { IsOpen: true }
        || _actionMenu is { IsOpen: true } || _hudView is { HelpOpen: true } || _hudView?.ChronicleBook is { IsOpen: true }
        || _hudView?.NextUp is { IsOpen: true } || _hudView is { DeploymentOpen: true }
        || StoryShowing() || _legendPanel is { Visible: true } || _encounterCard is { Visible: true }
        || _eventWindow is { Visible: true } || _heroScreen is { Visible: true } || _town is { Visible: true }
        || _court is { Visible: true } || _manorView is { Visible: true } || _council is { Visible: true }
        || _culture is { Visible: true } || _books is { Visible: true } || _goals is { Visible: true }
        || _dojos is { Visible: true } || _faith is { Visible: true } || _realm is { Visible: true }
        || _city is { Visible: true } || _treasury is { Visible: true } || _stratagems is { Visible: true }
        || _explorePanel is { BookOpen: true } || _peoplePanel is { BookOpen: true }
        || _campProvisionCard is { IsOpen: true } || _reliefWagonCard is { IsOpen: true }
        || _reinforcementCard is { IsOpen: true } || _delegationCard is { IsOpen: true } || _campGamesCard is { IsOpen: true }
        || _supplyLineCard is { IsOpen: true } || _battlefieldRiteCard is { IsOpen: true } || _memorialVisitCard is { IsOpen: true };

    public override void _UnhandledInput(InputEvent @event)
    {
        if (_run is null)
        {
            return;
        }

        // A menu key can pause the scene tree before the next idle check.
        if (_prepareAtlasField && @event is InputEventMouseMotion or InputEventMouseButton or InputEventKey)
            _atlasResume = Time.GetTicksMsec() + 150;
        if (_idleCode.Pending && (@event is InputEventKey { Pressed: true } or InputEventMouseButton { Pressed: true }))
            _idleCode.Stop();

        if (@event is InputEventKey { Pressed: true } deploymentKey
            && _hudView?.HandleDeployment(deploymentKey) == true)
        {
            GetViewport().SetInputAsHandled();
            return;
        }

        if (_run.AutoResolvingBattle is not null)
        {
            GetViewport().SetInputAsHandled();
            return;
        }

        if (@event is InputEventMouse)
        {
            if (CampaignOverlayOpen)
            {
                _dragging = false;
                GetViewport().SetInputAsHandled();
                return;
            }

            if (_townView is { Active: true } || _fieldView is { Active: true, Visible: true })
            {
                return;
            }
        }

        if (@event is InputEventMouseMotion motion && _dragging)
        {
            _followedArmy = -1;
            _camera -= motion.Relative / _zoom;
            ClampCamera();
            return;
        }

        if (@event is InputEventMouseButton mouse)
        {
            Vector2 at = GetGlobalTransformWithCanvas().AffineInverse() * mouse.Position;
            if (mouse.ButtonIndex == MouseButton.Middle)
            {
                _dragging = mouse.Pressed;
                return;
            }

            if (!mouse.Pressed)
            {
                return;
            }

            if (mouse.ButtonIndex == MouseButton.WheelUp)
            {
                _followedArmy = -1;
                ZoomAround(at, _zoom * ZoomStep);
            }
            else if (mouse.ButtonIndex == MouseButton.WheelDown)
            {
                _followedArmy = -1;
                ZoomAround(at, _zoom / ZoomStep);
            }
            else if (_pickingMarchArmy >= 0 && mouse.ButtonIndex is MouseButton.Left or MouseButton.Right)
            {
                if (mouse.ButtonIndex == MouseButton.Right)
                {
                    CancelMarchTarget();
                }
                else if (MapFrame.HasPoint(at) && PickMarchTarget(RegionAt(at)))
                {
                    CancelMarchTarget();
                }
            }
            else if (mouse.ButtonIndex == MouseButton.Left)
            {
                if (ChooseMarchWaypoint(RegionAt(at)))
                {
                    return;
                }
                CancelMarchWaypoint();
                _selectedArmy = ArmyAt(at);
                if (TouchDeck.Portrait && !PhoneHero) _hoverRegion = _selectedArmy >= 0 ? -1 : RegionAt(at);
                if (_selectedArmy >= 0)
                {
                    GameAudio.PlayOneOf("drawKnife", 3, -8f, 120, 0.08f);
                }
            }
            else if (mouse.ButtonIndex == MouseButton.Right && _selectedArmy >= 0 && _run.AwaitingBattle is null)
            {
                int region = RegionAt(at);
                if (ChooseMarchWaypoint(region, mouse.ShiftPressed) || OrderMarchThroughWaypoint(region))
                {
                    return;
                }
                int quarry = ArmyAt(at, hostile: true);
                if (quarry >= 0)
                {
                    _run.Pursue(_selectedArmy, quarry);
                    GameAudio.Play("metalClick", -6f, 120);
                }
                else if (region >= 0)
                {
                    OrderMapMarch(_selectedArmy, region);
                }
            }
            else if (mouse.ButtonIndex == MouseButton.Right && _selectedArmy < 0 && _run.AwaitingBattle is null && _run.HeroMode && _run.Hero is { } rider && World.MayTravel(rider))
            {
                // A hero with no band rides on their own: a neighbouring region at a time.
                int region = RegionAt(at);
                if (region >= 0)
                {
                    if (mouse.ShiftPressed)
                    {
                        if (_peoplePanel?.OpenRoadDestination(_run, region, continuationOnly: true) != true)
                        {
                            _run.Note(Loc.T("정차 중에 지도의 첫 경로를 고정하고 알려진 다음 목적지를 고른다."));
                        }
                        return;
                    }

                    switch (World.TravelObstacle(rider, region))
                    {
                        case null:
                            CampaignRun run = _run;
                            run.RequestTravel(region, afterSubmit: () =>
                            {
                                run.Note(region == rider.Region
                                    ? Loc.T("발길을 돌린다")
                                    : Loc.F("{0}으로 길을 잡는다, {1}시간", run.RegionName(region),
                                        Math.Max(1, World.TravelTicks(rider.Region, region) / CampaignWorld.TicksPerHour)));
                                GameAudio.UiConfirm();
                            });
                            break;
                        case "seasonal_crossing":
                            if (_peoplePanel?.OpenRoadDestination(_run, region) != true)
                            {
                                _run.Note(SeasonalCrossingNotice(World, rider.Region, region));
                            }
                            break;
                        case "far":
                            if (rider.TravelTo >= 0)
                            {
                                _run.Note(Loc.T("이번 구간을 마친 뒤 먼 목적지를 다시 고른다"));
                            }
                            else if (_peoplePanel?.OpenRoadDestination(_run, region) != true)
                            {
                                _run.Note(Loc.T("지도에 알려진 길로 목적지에 닿을 수 없다"));
                            }
                            break;
                        case "here":
                            _run.Note(Loc.T("이미 여기 서 있다"));
                            break;
                        default:
                            break;
                    }
                }
            }

            return;
        }

        if (_retirementDialog is { Visible: true } && @event is InputEventKey retirementKey)
        {
            if (retirementKey is { Pressed: true, Echo: false, Keycode: Key.Escape })
            {
                CloseRetirementReview();
            }
            GetViewport().SetInputAsHandled();
            return;
        }

        if (_trainingDeparture is { IsOpen: true } review && @event is InputEventKey departureKey)
        {
            if (departureKey is { Pressed: true, Echo: false })
                review.HandleKey(departureKey);
            GetViewport().SetInputAsHandled();
            return;
        }

        if (@event is InputEventKey { Pressed: true } taskKey && _hudView?.NextUp?.HandleKey(taskKey) == true)
        {
            GetViewport().SetInputAsHandled();
            return;
        }

        if (@event is not InputEventKey { Pressed: true, Echo: false } key)
        {
            return;
        }

        if (key.Keycode == Key.Escape && _hudView?.ChronicleBook?.ClearFocusedSearch() == true)
        {
            GetViewport().SetInputAsHandled();
            return;
        }

        if (key.Keycode == Key.Escape && _hudView is not null && (CloseExplorationCameraPanel()
            || _hudView.CloseHelp() || _hudView.CloseMenu() || (_hudView.ChronicleBook?.Close() ?? false) || (_hudView.NextUp?.Close() ?? false)))
        {
            GetViewport().SetInputAsHandled();
            return;
        }

        if ((_campProvisionCard is { IsOpen: true } provisions && provisions.HandleKey(key))
            || (_reliefWagonCard is { IsOpen: true } relief && relief.HandleKey(key))
            || (_reinforcementCard is { IsOpen: true } reinforcement && reinforcement.HandleKey(key))
            || (_delegationCard is { IsOpen: true } delegation && delegation.HandleKey(key))
            || (_campGamesCard is { IsOpen: true } campGames && campGames.HandleKey(key)))
        {
            GetViewport().SetInputAsHandled();
            return;
        }

        if (ChronicleKey(key))
        {
            GetViewport().SetInputAsHandled();
            return;
        }

        if (_menu is { IsOpen: true } menu && menu.HandleKey(key))
        {
            GetViewport().SetInputAsHandled();
            return;
        }

        if (_prologue is { Playing: true } prologue && prologue.HandleKey(key))
        {
            GetViewport().SetInputAsHandled();
            return;
        }

        if (_commandBar is { IsOpen: true } commandBar && commandBar.HandleKey(key))
        {
            GetViewport().SetInputAsHandled();
            return;
        }

        if (_actionMenu is { IsOpen: true } actionMenu && actionMenu.HandleKey(key))
        {
            GetViewport().SetInputAsHandled();
            return;
        }

        if (_sagaCard is { Visible: true } sagaCard && sagaCard.HandleKey(key))
        {
            return;
        }

        if (_storyCard is { Visible: true } storyCard && storyCard.HandleKey(key))
        {
            return;
        }

        if (_legendPanel is { Visible: true } legendPanel && legendPanel.HandleKey(key))
        {
            return;
        }

        if (_codex is { Visible: true } codex && codex.HandleKey(key))
        {
            return;
        }

        if (_encounterCard is { Visible: true } card && card.HandleKey(key))
        {
            return;
        }

        if (_eventWindow is { Visible: true } eventWindow && eventWindow.HandleKey(key))
        {
            return;
        }

        if ((_supplyLineCard is { IsOpen: true } supply && supply.HandleKey(key))
            || (_battlefieldRiteCard is { IsOpen: true } memorial && memorial.HandleKey(key))
            || (_memorialVisitCard is { IsOpen: true } visit && visit.HandleKey(key)))
        {
            GetViewport().SetInputAsHandled();
            return;
        }

        if (_treasury is { Visible: true } treasury && treasury.HandleKey(key))
        {
            return;
        }

        if (_stratagems is { Visible: true } stratagems && stratagems.HandleKey(key))
        {
            return;
        }

        if (_heroScreen is { Visible: true } screen && screen.HandleKey(key))
        {
            return;
        }

        if (_town is { Visible: true } town && town.HandleKey(key))
        {
            return;
        }

        if (_court is { Visible: true } court && court.HandleKey(key, _selectedArmy, _hoverRegion))
        {
            return;
        }

        if (_manorView is { Visible: true } manorView && manorView.HandleKey(key))
        {
            return;
        }

        if (_council is { Visible: true } council && council.HandleKey(key))
        {
            return;
        }

        if (_culture is { Visible: true } culture && culture.HandleKey(key))
        {
            return;
        }

        if (_books is { Visible: true } books && books.HandleKey(key))
        {
            return;
        }

        if (_goals is { Visible: true } goals && goals.HandleKey(key))
        {
            return;
        }

        if (_dojos is { Visible: true } dojos && dojos.HandleKey(key))
        {
            return;
        }

        if (_faith is { Visible: true } faith && faith.HandleKey(key))
        {
            return;
        }

        if (_realm is { Visible: true } realm && realm.HandleKey(key, _hoverRegion))
        {
            return;
        }

        if (_city is { Visible: true } city && city.HandleKey(key))
        {
            return;
        }

        if (_explorePanel is { BookOpen: true } journal && journal.HandleKey(key))
        {
            return;
        }

        if (_peoplePanel is { BookOpen: true } people && people.HandleKey(key))
        {
            return;
        }

        if (_hudView is { HelpOpen: true } hud && Hotkeys.Match(key, HotkeyScope.Map) == "map.help")
        {
            hud.CloseHelp();
            GetViewport().SetInputAsHandled();
            return;
        }

        bool overlayOpen = CampaignOverlayOpen;
        if (!overlayOpen && _witnessLetter is { Visible: true } letter && key.Keycode == Key.Escape)
        {
            letter.Hide();
            GetViewport().SetInputAsHandled();
            return;
        }
        if (!overlayOpen && CanFocusExploration && Hotkeys.Match(key, HotkeyScope.Map) == "map.help")
        {
            ToggleExplorationControls();
            GetViewport().SetInputAsHandled();
            return;
        }

        if (!overlayOpen && CanFocusExploration && Hotkeys.Match(key, HotkeyScope.HeroMap) == "hero.focus_view")
        {
            ToggleExplorationFocus();
            GetViewport().SetInputAsHandled();
            return;
        }

        if (!overlayOpen && _run.AwaitingBattle is null && _townView is { Active: true } walk && walk.HandleKey(key))
        {
            return;
        }

        if (!overlayOpen && _run.AwaitingBattle is null && _fieldView is { Active: true } fields && fields.HandleKey(key))
        {
            return;
        }

        if (_run.AwaitingBattle is not null)
        {
            GetViewport().SetInputAsHandled();
            if (CampaignHandoff.Active || overlayOpen)
            {
                return;
            }
            string? call = Hotkeys.Match(key, HotkeyScope.BattleCall);
            if (call == "call.fight" && !_confirmAutoBattle.HasValue)
            {
                OpenWaitingBattle();
            }
            else if (call == "call.defend" && !_confirmAutoBattle.HasValue && _openingSpirit is not null)
            {
                OpenWaitingBattle(defensiveOpening: true);
            }
            else if (call == "call.auto")
            {
                ChooseAutoBattle();
            }
            else if (call == "call.pledge" && !_confirmAutoBattle.HasValue)
            {
                _hudView!.OpenPledge();
            }
            else if (call == "call.technique")
            {
                OpenTechniqueDeployment();
            }
            else if (call == "call.menu")
            {
                if (_confirmAutoBattle.HasValue)
                {
                    _confirmAutoBattle = null;
                    UpdatePrompt();
                }
                else
                {
                    OpenMenu();
                }
            }

            return;
        }

        string? command = Hotkeys.Match(key, HotkeyScope.Map, _run.HeroMode ? HotkeyScope.HeroMap : HotkeyScope.ArmyMap);
        // Keep the fork shortcut when glancing at the map. Never pass it through to
        // recruitment if the tide or the clock closed the fork on this frame.
        if (!overlayOpen && !WalkingField && key is { Keycode: Key.B, CtrlPressed: false,
            AltPressed: false, ShiftPressed: false, MetaPressed: false } && command is (null or "hero.recruit")
            && _run is { HeroMode: true, Autoplay: false, AutoResolvingBattle: null, Hero: { } walker }
            && World.IsTidalCrossing(walker))
        {
            GetViewport().SetInputAsHandled();
            if (!key.Echo) _run.TakeTideStones();
            return;
        }
        if (overlayOpen && command is ("map.help" or "map.home" or "map.zoom_in" or "map.zoom_out" or "map.follow" or "map.next_army" or "map.march_target"))
        {
            GetViewport().SetInputAsHandled();
            return;
        }

        if (command == null && !overlayOpen && !ExploringLocally && !_openingWalk)
            _moveTap.Remember(key, GetViewport().GuiGetFocusOwner() is not HSlider);
        DispatchMapCommand(command, key.ShiftPressed);
    }

    private void ChooseMapCommand(string id)
    {
        if (_run is { AwaitingBattle: null } && !CampaignOverlayOpen && CommandApplies(id))
        {
            DispatchMapCommand(id, shift: false);
        }
    }

    private void DispatchMapCommand(string? command, bool shift)
    {
        if (_run is null)
        {
            return;
        }
        switch (command)
        {
            case "hero.focus_view":
                ToggleExplorationFocus();
                break;
            case "hero.town_guide":
                _townView?.OpenTownGuide();
                break;
            case "map.pause":
                _run.Time.Toggle();
                break;
            case "map.speed1":
                _run.Time.SetLevel(1);
                break;
            case "map.speed2":
                _run.Time.SetLevel(2);
                break;
            case "map.speed3":
                _run.Time.SetLevel(3);
                break;
            case "map.speed4":
                _run.Time.SetLevel(4);
                break;

            case "map.next_army":
                SelectNextArmy();
                break;
            case "hero.town":
                EnterTown();
                break;
            case "hero.sheet":
                OpenHeroScreen(newMonth: false);
                break;
            case "hero.recruit":
                RaiseBand(shift ? 30 : 10);
                break;
            case "hero.camp_provisions":
                OpenCampProvisions();
                break;
            case "hero.relief_wagon":
                OpenFrontierReliefWagons();
                break;
            case "hero.contract":
                ToggleContract();
                break;
            case "hero.serve":
                EnterService();
                break;
            case "hero.leave":
                if (_run.Hero is { Faction: >= 0, Post: not CharacterPost.Prisoner } leaving)
                {
                    _run.Note(Loc.F("{0} {1} 떠나 길 위로 나선다", PeopleText.Subject(leaving.Shown()), PeopleText.Object(_run.FactionName(leaving.Faction))));
                    _run.LeaveService();
                }
                else
                {
                    _run.Note(Loc.T("떠날 궁정이 없다"));
                }

                break;
            case "hero.fields":
                if (CanReopenPersonalField) ReopenPersonalField();
                else WalkFromAtlas(PointedWalkDestination());
                break;
            case "hero.journal":
                OpenJournal();
                break;
            case "hero.books":
                OpenBooks();
                break;
            case "hero.market" when CommandApplies("hero.market"):
                OpenTownRecords();
                break;
            case "map.codex":
                ToggleCodex();
                break;
            case "hero.food_market":
                OpenLocalFoodMarket();
                break;
            case "map.manor":
                OpenManor(found: false);
                break;
            case "map.found_manor":
                OpenManor(found: true);
                break;
            case "map.city":
                OpenCity(_run!.CityRegion(_hoverRegion));
                break;
            case "map.council":
                OpenCouncil();
                break;
            case "map.delegation":
                OpenDelegation();
                break;
            case "map.faith":
                OpenFaith();
                break;
            case "map.culture":
                OpenCulture();
                break;
            case "map.goals":
                OpenGoals();
                break;
            case "map.treasury":
                OpenTreasury();
                break;
            case "map.stratagems":
                OpenStratagems();
                break;
            case "map.realm":
                if (_realm is not null && _run.ViewFaction >= 0)
                {
                    _council?.Close();
                    _faith?.Close();
                    _culture?.Close();
                    _court?.Close();
                    _manorView?.Close();
                    _city?.Close();
                    _realm.Open(_run, affairs: World.PendingAffairs.Any(a => a.Faction == _run.ViewFaction));
                    GameAudio.Play("bookOpen", -8f, 100);
                }

                break;
            case "hero.outlaw":
                TurnOutlaw();
                break;
            case "hero.outlaw_hint":
                _run.Note(Loc.T("Shift+O 로 산으로 들어가 도적 두목이 된다, 모든 궁정이 이를 기억한다"));
                break;
            case "map.people":
                OpenPeople();
                break;
            case "hero.oath":
                ShowOath(next: true);
                break;
            case "hero.oath_swear":
                SwearPickedOath();
                break;
            case "map.act":
                OpenActionMenu();
                if (!TouchDeck.Portrait) _actionMenu?.FocusAsk();
                break;
            case "map.command":
                OpenCommandBar();
                break;
            case "hero.hunt":
                HuntOrShowMonsters();
                break;
            case "map.court":
                if (_court is not null && (_run.ViewFaction >= 0 || _run.HeroMode))
                {
                    Color accent = _factionColor.TryGetValue(_run.ViewFaction, out Color c) ? c : Colors.White;
                    _manorView?.Close();
                    _court.Open(_run, accent);
                    GameAudio.Play("bookOpen", -8f, 100);
                }

                break;
            case "map.march_target":
                if (!CancelMarchTarget() && !CampaignOverlayOpen && _run.AwaitingBattle is null && CommandApplies("map.march_target"))
                {
                    CancelMarchWaypoint();
                    _pickingMarchArmy = _selectedArmy;
                }
                break;
            case "map.march_waypoint":
                CancelMarchTarget();
                BeginMarchWaypoint();
                break;
            case "map.halt":
                CancelMarchWaypoint();
                if (_selectedArmy >= 0)
                {
                    _run.Halt(_selectedArmy);
                }

                break;
            case "map.raid":
                if (_selectedArmy >= 0)
                {
                    if (World.ArmyById(_selectedArmy) is { Raiding: true })
                    {
                        _run.Halt(_selectedArmy);
                    }
                    else
                    {
                        _run.Raid(_selectedArmy);
                    }
                }

                break;
            case "map.circle":
                HireWonders(beasts: false);
                break;
            case "map.beasts":
                HireWonders(beasts: true);
                break;
            case "map.merge":
                if (_selectedArmy >= 0)
                {
                    int host = StrongestCompanionOf(_selectedArmy);
                    if (host >= 0)
                    {
                        _run.Merge(_selectedArmy, host);
                        _selectedArmy = host;
                    }
                }

                break;
            case "map.follow":
                ToggleArmyFollow();
                break;
            case "map.chronicle":
                ToggleChronicle();
                break;
            case "map.next_up":
                _hudView?.NextUp?.Toggle();
                break;
            case "map.help":
                if (CanFocusExploration)
                {
                    ToggleExplorationControls();
                }
                else
                {
                    _hudView?.ToggleHelp();
                }
                break;
            case "map.home":
                _followedArmy = -1;
                _zoom = 1f;
                _camera = MapArea.GetCenter();
                ClampCamera();
                break;
            case "map.zoom_in":
                ZoomAround(MapButtonPivot(), _zoom * ZoomStep);
                break;
            case "map.zoom_out":
                ZoomAround(MapButtonPivot(), _zoom / ZoomStep);
                break;
            case "map.menu":
                if (!CancelMarchTarget() && !CancelMarchWaypoint())
                {
                    OpenMenu();
                }
                break;
            case "map.save":
                QuickSave();
                break;
            case "map.load":
                _menu?.OpenQuickLoad();
                break;
            default:
                break;
        }
    }

    private void FollowHandoverOnMap(CampaignRun run, IReadOnlyList<CampaignEvent> fresh)
    {
        if (run.Autoplay || run.Hero is not { IsAlive: true } hero
            || !fresh.Any(e => e.Kind == CampaignEventKind.StoryInherited && e.CharacterA == hero.Id))
        {
            return;
        }

        if (_townView is { Active: true } town)
        {
            town.Leave();
        }
        if (_fieldView is { Active: true } field)
        {
            field.Leave();
        }

        CloseRetirementReview();
        _heroScreen?.Close();
        _town?.Close();
        _court?.Close();
        _actionMenu?.Close();
        _commandBar?.Close();
        _peoplePanel?.Close();
        _peoplePanel?.ResetActorView();
        _explorePanel?.Close();
        _monthPending = false;
        _roadComparison = null;
        CancelMarchWaypoint();
        _selectedArmy = run.World.ArmyLedBy(hero.Id)?.Id ?? -1;
        _followedArmy = -1;
        LookAtRegion(run.World.LocationOf(hero));
        _menu?.Toast(Loc.F("이제 {0}의 이야기를 이어간다.", hero.Shown()));
    }

    /// <summary>Stops the clock and shows the hero's screen; closing it leaves the map paused, Space lets time run again.</summary>
    private void OpenHeroScreen(bool newMonth)
    {
        if (_heroScreen is null || _run is null || !_run.HeroMode || _run.Hero is null)
        {
            return;
        }

        // The sheet holds the clock while it is up (see HoldClock).
        _court?.Close();
        _realm?.Close();
        _town?.Close();
        _heroScreen.Open(_run, newMonth);
        _run.Time.Hold(ClockHold.HeroScreen);
    }

    /// <summary>The Esc menu: save and load slots, back to the title, quit.</summary>
    private void BuildMenu()
    {
        _menu = new GameMenu
        {
            SaveTo = slot => _run is null || _screenshotPath is not null ? Loc.T("지금은 저장할 수 없다") : SaveInto(slot),
            LoadFrom = LoadSlot,
            RecordAge = RecordAge,
        };
        AddChild(_menu);
    }

    /// <summary>Writes this game into the annals (천추사); the line says which age it became, or why it could not.</summary>
    private string RecordAge()
    {
        if (_run is null || _run.Autoplay || _screenshotPath is not null)
        {
            return Loc.T("지금은 기록할 수 없다");
        }

        string? error = Story.AgeBook.Record(_run);
        return error is null
            ? Loc.F("천추사에 {0}로 기록했다.", Story.AgeText.AgeName(Story.AgeBook.NumberOf(_run)))
            : Loc.F("천추사를 저장하지 못했다 ({0})", error);
    }

    private void OpenMenu()
    {
        if (_menu is null || _run is null)
        {
            return;
        }

        _menu.Caption = $"{_scenarioName}, {_run.Clock(World.Tick)}";
        _menu.Open();
    }

    private void QuickSave()
    {
        if (_menu is null)
        {
            return;
        }

        string? error = SaveInto(SaveSlots.Quick);
        _menu.Toast(error is null ? Loc.T("빠르게 저장했다, F9로 불러오기") : Loc.F("저장하지 못했다: {0}", error), bad: error is not null);
    }

    /// <summary>Saves quietly every few campaign days and before every battle the player fights, into the autosave slot.</summary>
    private void Autosave()
    {
        if (_run is null || _run.Autoplay || _screenshotPath is not null)
        {
            return;
        }

        _lastAutosaveDay = World.Day;
        string? error = SaveInto(SaveSlots.Auto);
        if (error is not null)
        {
            GD.PushWarning($"Autosave failed: {error}");
        }
    }

    private string? SaveInto(string slot)
    {
        if (_run is null)
        {
            return Loc.T("진행 중인 유세가 없다");
        }

        string who = _run.HeroMode ? _run.Hero?.Shown() ?? Loc.T("떠돌이") : _run.FactionName(_run.PlayerFaction);
        try
        {
            byte[] data = _run.Save(_scenarioName, $"{who}, {_run.Clock(World.Tick)}", string.Empty, CaptureLocalStep());
            string? problem = SaveSlots.Write(slot, data);
            if (problem is null && slot != SaveSlots.Auto)
            {
                _savedByHand = true;
                FirstSteps? guide = _run.HeroMode ? _heroGuide : _realmGuide;
                if (GodotObject.IsInstanceValid(guide))
                    guide!.RecordProgress();
            }
            return problem;
        }
        catch (Exception ex) when (ex is IOException or InvalidDataException or InvalidOperationException)
        {
            return ex.Message;
        }
    }

    private static string DescribeSnapshot(CampaignWorld world)
    {
        var hasher = new StateHasher();
        hasher.Add(world.Tick);
        world.WriteHash(hasher);
        return $"tick={world.Tick} hash={hasher.Finish():x16}";
    }

    // One deferred scene change only. The weak key cannot keep a failed
    // handoff alive. Discard the old survey before lending its read-only
    // samples and create fresh materials for this world in Find.
    private sealed record Underlay(CampaignMapArt Art, Relief Shape);
    private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<CampaignRun, Underlay> ReloadPaint = new();

    /// <summary>Opens a saved war in place of this one; returns why not when the file cannot be used.</summary>
    private string? LoadSlot(string slot)
    {
        if (_content is null)
        {
            return Loc.T("콘텐츠가 없다");
        }

        string? problem = LoadInto(_content, slot, GetTree());
        if (problem == null && CampaignHandoff.Run is { } next && ReferenceEquals(_content, next.Content))
        {
            if (_art != null && (_relief ?? _openedRelief) is { } shape)
                ReloadPaint.Add(next, new Underlay(_art, shape with { Survey = null }));
            _townView?.OfferPaving(next);
        }
        return problem;
    }

    /// <summary>Restores a slot into the hand-off and opens the map on it; the title screen uses this too.</summary>
    public static string? LoadInto(ContentDatabase content, string slot, SceneTree tree)
    {
        ArgumentNullException.ThrowIfNull(tree);
        if (RestoreSlot(content, slot) is { } problem) return problem;
        tree.Paused = false;
        tree.CallDeferred(SceneTree.MethodName.ChangeSceneToFile, Main.CampaignScenePath);
        return null;
    }

    private static string? RestoreSlot(ContentDatabase content, string slot)
    {
        byte[]? data = SaveSlots.Read(slot);
        string? problem = data is null ? Loc.T("빈 칸이다") : TryRestore(content, slot, data);
        if (problem is not null)
        {
            // A damaged save falls back to the one it replaced, which the slot keeps beside it.
            if (SaveSlots.ReadBackup(slot) is not { } backup || TryRestore(content, slot, backup) is not null)
            {
                return problem;
            }

            SaveSlots.MarkRecovered(slot);
        }
        return null;
    }

    /// <summary>Puts a save into the hand-off; returns why it could not, or null.</summary>
    private static string? TryRestore(ContentDatabase content, string slot, byte[] data)
    {
        try
        {
            CampaignRun run = CampaignRun.Load(content, data);
            CampaignSaveHeader header = CampaignSaveFile.ReadHeader(data);
            string title = content.TryGetScenario(ContentId.Parse(header.Scenario), out Scenario? scenario) && scenario is not null ? scenario.Names.Local() : header.Title;
            CampaignHandoff.Abandon();
            CampaignHandoff.Run = run;
            CampaignHandoff.ScenarioName = title;
            return null;
        }
        catch (Exception ex) when (ex is InvalidDataException or EndOfStreamException or IOException or ArgumentException or IndexOutOfRangeException
            or KeyNotFoundException or FormatException or OverflowException or InvalidOperationException)
        {
            // A cut-off or damaged file throws whatever the reader hit first; all of them mean the same to the player.
            GD.PushWarning($"Could not load {slot}: {ex}");
            return Loc.T("이 판의 규칙과 맞지 않는 기록이다");
        }
    }

    public override void _Draw()
    {
        if (_run is null)
        {
            return;
        }

        if (_explorationFocused)
        {
            DrawExplorationBorder();
            return;
        }
        DrawRect(new Rect2(0, 0, ViewWidth, ViewHeight), Backdrop);
        UiKit.Box("panel").Draw(GetCanvasItem(), MapFrame.Grow(3));
        // Continue the same daylight beyond the chart's last ocean texel.
        DrawRect(MapFrame, _art is not null ? Sea * (_clip?.Modulate ?? Colors.White)
            : World.CurrentSeason?.Tint is { } tint ? new Color(tint) : MapFill);
        DrawRect(MapFrame.Grow(1), UiPalette.Void, filled: false, width: 1);
    }

    /// <summary>Everything inside the frame, drawn by the clipped map layer in screen coordinates.</summary>
    private void PaintMap(CanvasItem canvas)
    {
        if (_run is null)
        {
            return;
        }

        ProjectRegions();
        if (_art is null)
        {
            DrawLinks(canvas);
        }
        else if (World.CurrentSeason?.Tint is { } tint)
        {
            var wash = new Color(tint);
            wash.A = _art.Terrain is null ? SeasonWash : SeasonWash * 0.35f;
            canvas.DrawRect(MapFrame, wash);
        }

        DrawSeasonalCrossings(canvas);
        bool night = Daylight.IsNight(MapHour);
        float unit = _fitScale * _zoom;
        Rect2 view = MapFrame;
        // The final 24 px cull uses rounded screen coordinates, so give its map-space test one extra pixel.
        Rect2 wayView = view.Grow(25f);
        var mapView = new Rect2(FitFromScreen(wayView.Position), wayView.Size / _zoom);
        _wayMarks?.Draw(canvas, Screen, view, mapView, unit,
            f => _factionColor.TryGetValue(f, out Color c) ? c : Colors.White, MapKnowsRegion);
        DrawSelectedPath(canvas);
        DrawPinnedRoad(canvas);
        DrawHeroTrip(canvas);
        DrawMarchPreview(canvas);
        DrawBanditReport(canvas);
        DrawPing(canvas);
        _marks?.DrawGround(canvas, Screen, _regionPixels, _projectedRegions, view, unit);
        _marks?.DrawTowns(canvas, _projectedRegions, view, unit);
        DrawRegions(canvas, night);
        _marks?.DrawFires(canvas, _projectedRegions, view, unit);
        DrawDiscoveries(canvas);
        _life?.DrawGround(canvas, Screen, _regionPixels, _projectedRegions, view, unit, night);
        DrawBattles(canvas);
        DrawHardships(canvas);
        DrawMonsters(canvas);
        DrawArmies(canvas);
        DrawHero(canvas);
        DrawJourneyTerrain(canvas);
        DrawLegends(canvas);
        _regionLabels.Draw(canvas, pins: true);
        _life?.DrawSky(canvas, Screen, view, unit, night);
        _weather.Draw(canvas);
        DrawPlannedRoadShelter(canvas);
    }

    private void BuildMapLayer()
    {
        // A Control with ClipContents keeps the zoomed map inside its frame; the layer inside it draws in scene
        // coordinates by cancelling the control's offset.
        var clip = new Control
        {
            Position = MapFrame.Position,
            Size = MapFrame.Size,
            ClipContents = true,
            MouseFilter = Control.MouseFilterEnum.Ignore,
        };
        AddChild(clip);
        if (_art is not null)
        {
            _picture = new Sprite2D { Texture = _art.Picture, Centered = false, TextureFilter = TextureFilterEnum.Nearest, Material = _art.Terrain };
            _territory = new Sprite2D { Texture = _art.Ids, Centered = false, TextureFilter = TextureFilterEnum.Nearest, Material = _art.Overlay };
            AttachFlatTowns(_picture, _art);
            clip.AddChild(_picture);
            clip.AddChild(_territory);
            UpdateMapArt();
        }

        _map = new MapLayer(this) { Position = -MapFrame.Position };
        clip.AddChild(_map);
        _clip = clip;
    }

    private void BuildTownView()
    {
        _townView = new TownView { Position = MapFrame.Position, WorldInputBlocked = () => CampaignOverlayOpen };
        AddChild(_townView);
        _townView.VenueEntered += venue =>
        {
            if (_town is null || _run is null)
            {
                return;
            }

            if (venue == "missions")
            {
                OpenTownMissionBoard();
                return;
            }

            if (venue == "city_works")
            {
                OpenCity(_townView.Region, showConstruction: true);
                return;
            }

            if (OpenDoorCard(venue))
            {
                return;
            }

            _court?.Close();
            _realm?.Close();
            _city?.Close();
            _encounterCard?.Recall(_run);
            GameAudio.Play("bookOpen", -8f, 100);
            OpenActionMenu(venue: venue);
        };
        _townView.PersonMet += person =>
        {
            _court?.Close();
            _realm?.Close();
            _city?.Close();
            OpenActionMenu(person);
        };
        _townView.Left += () =>
        {
            _run?.Note(Loc.T("마을을 나섰다"));
            _fieldView?.Resume();
        };
    }

    private void BuildFieldView()
    {
        _fieldView = new FieldView
        {
            Position = MapFrame.Position,
            WorldInputBlocked = () => CampaignOverlayOpen,
        };
        AddChild(_fieldView);
        _fieldView.TownEntered += () =>
        {
            var crossing = _fieldView.OutgoingGate;
            _fieldView.Suspend();
            EnterTown();
            if (_townView is not { Active: true })
            {
                _fieldView.Resume();
            }
            else _townView.IncomingGate = crossing;
        };
        _fieldView.Left += () =>
        {
            if (!CanReopenPersonalField) _run?.Note(Loc.T("들판을 떠나 지도로 돌아왔다"));
        };
        _fieldView.JournalWanted += OpenJournal;
        _fieldView.OpenFieldRoadPlan = region => _run is { } run && _peoplePanel?.OpenSeasonalFieldRoad(run, region) == true;
        _fieldView.RoadDetourPinned = () =>
        {
            if (_run is { } run)
                _peoplePanel?.AttachRoadPlan(run);
        };
        _explorePanel = new ExplorePanel();
        var layer = new CanvasLayer { Layer = 6 };
        AddChild(layer);
        layer.AddChild(_explorePanel);
        _explorePanel.JournalMapRequested += OpenRoadMap;
        _explorePanel.PlanJournalRoute = region => _run is { } run && _peoplePanel?.OpenRoadDestination(run, region) == true;
        _explorePanel.PlanJournalDirections = note => _run is { } run && _peoplePanel?.OpenJournalDirections(run, note) == true;
        _explorePanel.PlanJournalGuideTrail = OpenJournalGuideTrail;
        _explorePanel.JournalMarketRequested += OpenReportedMarket;
        _explorePanel.JournalReliefRequested += OpenReportedReliefWagon;
        _explorePanel.JournalStoryRequested += OpenChronicleBeat;
        _explorePanel.JournalPilgrimLetterRequested += letter => OpenCourtOn("missions", letter.Faction, letter.Id);
        _explorePanel.BanditReportRequested += ShowBanditReport;
        _peoplePanel = new PeoplePanel();
        layer.AddChild(_peoplePanel);
        _peoplePanel.AttachRoadPlan(_run!);
        _peoplePanel.RoadMapRequested += OpenRoadMap;
        _peoplePanel.RoadPreviewRequested += OpenRoadPreview;
        _peoplePanel.RoadDepartureRequested += DepartPlannedRoad;
        _peoplePanel.BanditHuntDepartureRequested += DepartForBanditHunt;
        _peoplePanel.SeasonalRoadWaitStarted += () => _heroScreen?.Close();
        _peoplePanel.RoadFieldsRequested += () => EnterFields();
        _peoplePanel.MemorialVisitRequested += OpenMemorialVisit;
        _peoplePanel.RoadBoardRequested += (faction, mission) => OpenCourtOn("missions", faction, mission);
        _peoplePanel.HouseTieTalkRequested += person => OpenActionMenu(person, offeredVerb: "discuss_house_tie");
    }

    private void DepartPlannedRoad(int region, bool cliffPath, Action? onDeparture = null) =>
        DepartRoad(region, cliffPath, onDeparture);

    private void DepartRoad(int region, bool cliffPath, Action? onDeparture, BanditHuntOffer? banditHunt = null)
    {
        if (_run is not { Hero: { TravelTo: < 0 } hero } run || run.World.QuoteRoadDeparture(hero, region, cliffPath) is null)
        {
            return;
        }

        run.RequestTravel(region, cliffPath, () =>
        {
            onDeparture?.Invoke();
            OpenRoadMap(region);
            if (!run.Time.Running)
                run.StepOnce(wait: false);
        }, banditHunt: banditHunt);
    }

    private void OpenRoadMap(int region)
    {
        if (region < 0 || region >= _regionPixels.Length) return;

        _roadComparison = null;
        if (_fieldView is { Active: true })
        {
            _fieldView.Leave();
        }

        if (_townView is { Active: true })
        {
            _townView.Leave();
        }

        LookAtRegion(region);
    }

    /// <summary>The book of people and talk: rumours here, recent conversations, who is about, and the web of relations.</summary>
    private void OpenPeople()
    {
        if (_peoplePanel is null || _run is null)
        {
            return;
        }

        _explorePanel?.Close();
        _peoplePanel.Open(_run);
    }

    private void OpenStartupWalkViews()
    {
        if (_run is not { HeroMode: true } run)
        {
            return;
        }

        if (_walkCulture is { } townKey && _walkRegion < 0)
        {
            int cultureMatch = -1;
            for (int r = 0; r < World.Regions.Count; r++)
            {
                Region data = World.RegionData(r);
                if (data.IsSea)
                {
                    continue;
                }
                if (data.Id.Name.Equals(townKey, StringComparison.OrdinalIgnoreCase))
                {
                    _walkRegion = r;
                    break;
                }
                if (cultureMatch < 0 && data.Culture.Name == townKey)
                {
                    cultureMatch = r;
                }
            }
            _walkRegion = _walkRegion >= 0 ? _walkRegion : cultureMatch;
        }

        if (_enterTown && _walkRegion >= 0 && _townView is not null)
        {
            _townView.Enter(run, _sprites, _walkRegion);
            _townView.ShowForScreenshot(_walkSquare, _townBuild, _walkInside);
            if (_townZoom != 1f)
            {
                _townView.ZoomTo(_townZoom);
            }

            if (_townTalk)
            {
                _townView.TalkForScreenshot();
            }

            if (_townSpot)
            {
                _townView.SpotForScreenshot();
            }
        }
        else if (_enterTown)
        {
            EnterTown();
            if (_openInn)
            {
                _townView?.ShowInn();
            }

            if (_openDoor is not null)
            {
                OpenDoorCard(_openDoor);
            }
        }

        if (_mapWays && run.Hero is { } shown)
        {
            ShowWaysForScreenshot(shown.Region);
        }

        if (_enterFields && _fieldView is not null)
        {
            _fieldView.Peek = _fieldsPeek;
            EnterFields(_cloudtowerWalk ? Lanternterrace : null);
            if (_fieldsWay is not null)
            {
                _fieldView.SetOutForScreenshot(_fieldsWay, _fieldsCard, _fieldsRoad);
            }
            else if (_fieldsCard)
            {
                _fieldView.OpenFirstCard();
            }
        }
    }

    /// <summary>The hero walks out into the open country of the region they stand in.</summary>
    private void EnterFields(ContentId? entrance = null, int destination = -1)
    {
        if (_fieldView is null || _run?.Hero is not { IsAlive: true } hero)
        {
            return;
        }

        int at = World.LocationOf(hero);
        if (at < 0 && World.WayOfTraveller(hero) < 0)
        {
            return;
        }

        _court?.Close();
        _realm?.Close();
        _city?.Close();
        _town?.Close();
        if (_townView is { Active: true })
        {
            _townView.Leave();
        }

        _fieldView.Enter(_run, _sprites, entrance, destination);
        if (at >= 0)
        {
            _run.Note(Loc.F("{0}의 들판으로 나섰다", _run.RegionName(at)));
        }
    }

    private void OpenJournal()
    {
        if (_explorePanel is null || _run is null || !_run.HeroMode)
        {
            return;
        }

        _explorePanel.Open(_run);
        GameAudio.Play("bookOpen", -8f, 100);
    }

    /// <summary>The arrival card: the first time the hero sets foot in a region, its landscape, table and ways.</summary>
    private void ShowArrival()
    {
        _explorePanel?.UpdateArrivalContext(_run);
        if (_run?.Explorer is not { } explorer || _explorePanel is null)
        {
            _arrivalExplorer = null;
            return;
        }

        if (!ReferenceEquals(_arrivalExplorer, explorer))
        {
            _arrivalExplorer = explorer;
            _arrivalRevision = explorer.JournalRevision;
            return;
        }

        if (StoryShowing() || _eventWindow is { Visible: true } || _run.AwaitingBattle is not null || _trainingDeparture is { IsOpen: true }
            || _campProvisionCard is { IsOpen: true } || _reliefWagonCard is { IsOpen: true }
            || _reinforcementCard is { IsOpen: true } || _delegationCard is { IsOpen: true } || _campGamesCard is { IsOpen: true } || _battlefieldRiteCard is { IsOpen: true }
            || _memorialVisitCard is { IsOpen: true })
        {
            return;
        }

        int first = explorer.FirstUnreadJournalIndex(_arrivalRevision);
        _arrivalRevision = explorer.JournalRevision;
        if (_fieldView is { Active: true, InteractionOpen: true } || _actionMenu is { IsOpen: true })
        {
            // Leave the discovered region in the journal without covering an open interaction.
            _explorePanel.DismissArrival();
            return;
        }

        if (first >= explorer.Journal.Count || _run.Hero is not { IsAlive: true } hero)
        {
            return;
        }

        bool walkingView = _fieldView is { Active: true, Visible: true } || _townView is { Active: true, Visible: true };
        int region = _run.World.LocationOf(hero);
        for (int i = explorer.Journal.Count - 1; i >= first; i--)
        {
            JournalEntry entry = explorer.Journal[i];
            if (entry.Region == region && entry.Kind is JournalKind.Region or JournalKind.Landfall)
            {
                _explorePanel.ShowArrival(_run, entry, compact: walkingView);
                break;
            }
        }
    }

    /// <summary>The hero walks into the town of the region they stand in.</summary>
    private void EnterTown()
    {
        if (_townView is null || _run?.Hero is not { IsAlive: true } hero)
        {
            return;
        }

        int at = World.LocationOf(hero);
        if (at < 0 || World.IsSea(at))
        {
            _run.Note(Loc.T("들어갈 마을이 없다, 고을에 서 있어야 한다"));
            return;
        }

        if (_run.HeroInCustody)
        {
            if (!WalkingField) EnterFields();
            return;
        }

        if (hero.TravelTo >= 0)
        {
            _run.Note(Loc.T("길 위에서는 마을에 들를 수 없다"));
            return;
        }

        _court?.Close();
        _realm?.Close();
        _city?.Close();
        _town?.Close();
        _townView.Enter(_run, _sprites, at);
        if (_townView.Active) _fieldView?.ForgetMapWaypost();
        _run.Note(Loc.F("{0} 마을로 들어섰다", _run.RegionName(at)));
    }

    /// <summary>Fits every region into the map area at zoom 1; the camera and zoom move that picture.</summary>
    private void LayOutRegions()
    {
        int n = World.RegionCount;
        _regionPixels = new Vector2[n];
        float minX = float.MaxValue;
        float minY = float.MaxValue;
        float maxX = float.MinValue;
        float maxY = float.MinValue;
        for (int r = 0; r < n; r++)
        {
            MapPoint p = World.RegionData(r).Position;
            minX = Math.Min(minX, p.X);
            minY = Math.Min(minY, p.Y);
            maxX = Math.Max(maxX, p.X);
            maxY = Math.Max(maxY, p.Y);
        }

        float scale = _art?.Scale ?? SnapScale(Math.Min(MapArea.Size.X / Math.Max(1, maxX - minX), MapArea.Size.Y / Math.Max(1, maxY - minY)));
        var span = new Vector2((maxX - minX) * scale, (maxY - minY) * scale);
        Vector2 origin = MapArea.Position + (MapArea.Size - span) / 2;
        _fitOrigin = origin;
        _fitMin = new Vector2(minX, minY);
        _fitScale = scale;
        for (int r = 0; r < n; r++)
        {
            MapPoint p = World.RegionData(r).Position;
            _regionPixels[r] = (origin + new Vector2((p.X - minX) * scale, (p.Y - minY) * scale)).Round();
        }
    }

    /// <summary>Rounds a fit to the scales the map painter uses, so its texels stay whole at zoom 1, 2 and 4.</summary>
    private static float SnapScale(float raw)
    {
        foreach (float step in new[] { 4f, 3f, 2f, 1.5f, 1f, 0.75f, 2f / 3f, 0.5f, 1f / 3f, 0.25f, 1f / 6f, 1f / 8f, 1f / 12f })
        {
            if (step <= raw + 1e-6f)
            {
                return step;
            }
        }

        return 1f / 16f;
    }

    private (Vector2 Origin, float Scale) MapArtPlacement(CampaignMapArt art) =>
        (Screen(_fitOrigin + (art.OriginUnits - _fitMin) * _fitScale), _fitScale * _zoom / art.PixelsPerUnit);

    /// <summary>Moves the painted map and its territory overlay under the camera and recolours the owners.</summary>
    private void UpdateMapArt()
    {
        if (_art is null || _picture is null || _territory is null)
        {
            return;
        }

        var (origin, factor) = MapArtPlacement(_art);
        Vector2 topLeft = origin - MapFrame.Position;
        var scale = new Vector2(factor, factor);
        _picture.Position = topLeft;
        _picture.Scale = scale;
        // whole texels on screen stay crisp; a world shrunk below a pixel a texel is averaged, not aliased
        _picture.TextureFilter = factor >= 1f ? TextureFilterEnum.Nearest : TextureFilterEnum.LinearWithMipmaps;
        _territory.Position = topLeft;
        _territory.Scale = scale;
        _flatTowns?.Refresh(topLeft, factor);
        UpdateTerrainLife();
        _art.SetOwners(r =>
        {
            int owner = World.Regions[r].Owner;
            return owner >= 0 && _factionColor.TryGetValue(owner, out Color colour) ? colour : null;
        });
        Explorer? explorer = _run?.Explorer;
        _art.SetFog(r => explorer is null || r < 0 || r >= explorer.Regions.Length ? 0f : explorer.Regions[r] switch
        {
            RegionKnowledge.Visited => 0f,
            RegionKnowledge.Known => 0.4f,
            _ => 0.9f,
        });
    }

    /// <summary>
    /// Eases the terrain shader's season weights towards the current season (so a change of season sweeps in over a
    /// few seconds), dims cloud shadows at night and shows the clouds' tops only while a whole world is in view.
    /// </summary>
    private void UpdateTerrainLife()
    {
        if (_art?.Terrain is null)
        {
            return;
        }

        string season = _seasonOverride ?? World.CurrentSeason?.Id.ToString() ?? string.Empty;
        float ease = _seasonSpring < 0f ? 1f : Math.Clamp((float)GetProcessDeltaTime() * 0.8f, 0f, 1f);
        _seasonSpring = Mathf.Lerp(_seasonSpring, season.EndsWith("spring", StringComparison.Ordinal) ? 1f : 0f, ease);
        _seasonAutumn = Mathf.Lerp(_seasonAutumn, season.EndsWith("autumn", StringComparison.Ordinal) ? 1f : 0f, ease);
        _seasonWinter = Mathf.Lerp(_seasonWinter, season.EndsWith("winter", StringComparison.Ordinal) ? 1f : 0f, ease);
        float hour = MapHour;
        float daylight = Mathf.Clamp(Mathf.Min(hour - 5f, 20f - hour) / 2f, 0f, 1f);
        float unit = _fitScale * _zoom;
        float tops = Mathf.Clamp((0.45f - unit) / 0.3f, 0f, 1f) * 0.7f;
        _art.SetTerrainState((float)(Time.GetTicksMsec() / 1000.0), _seasonSpring, _seasonAutumn, _seasonWinter, daylight, tops, _fitScale * _zoom / _art.PixelsPerUnit);
        _art.SetSun(hour, daylight);
        if (_fronts is null)
        {
            _fronts = new WeatherFronts(new Vector2(_art.Size.X, _art.Size.Y) / _art.PixelsPerUnit);
            if (_stormOverride)
            {
                _fronts.Force(new Vector2(_art.Size.X, _art.Size.Y) / _art.PixelsPerUnit * 0.5f);
            }
        }

        _fronts.Update((float)GetProcessDeltaTime(), new Vector2(0.9f, 0.35f), _seasonSpring, _seasonAutumn, _seasonWinter);
        _art.SetStorms(_fronts.Packed, _seasonWinter > 0.5f);
    }

    /// <summary>A map-unit point in fitted coordinates (zoom 1, before the camera).</summary>
    private Vector2 FitOf(Vector2 units) => _fitOrigin + (units - _fitMin) * _fitScale;

    /// <summary>The hour the map is lit for: the world's clock, unless a screenshot fixed it.</summary>
    private float MapHour => _hourOverride >= 0f ? _hourOverride : World.Tick % CampaignWorld.TicksPerDay / (float)CampaignWorld.TicksPerHour;

    /// <summary>Screen position of a point of the fitted picture under the current camera and zoom.</summary>
    private Vector2 Screen(Vector2 fit) => (MapArea.GetCenter() + (fit - _camera) * _zoom).Round();

    private Vector2 FitFromScreen(Vector2 screen) => (screen - MapArea.GetCenter()) / _zoom + _camera;

    /// <summary>
    /// The 60-region continent zooms to 4x; a wider world fitted smaller zooms further, by powers of two, until a map
    /// unit is as large on screen as on that continent at its closest.
    /// </summary>
    private float MaxZoom
    {
        get
        {
            const float closest = 2f / 3f * BaseMaxZoom;
            float zoom = BaseMaxZoom;
            while (_fitScale > 0 && _fitScale * zoom * ZoomStep <= closest * 1.5f)
            {
                zoom *= ZoomStep;
            }

            return zoom;
        }
    }

    private Vector2 MapButtonPivot()
    {
        Vector2 middle = MapArea.GetCenter();
        // A long exit may put the starting gate above the middle of
        // the screen. Zooming in twice must not push the hero off the top.
        // Keep the middle for distant places and the pointer for the wheel.
        if (_selectedArmy >= 0 || _followedArmy >= 0 || _run?.Hero is not { Army: < 0 }) return middle;
        int from = MapWalkOrigin();
        if (from < 0) return middle;
        Vector2 gate = middle + (_regionPixels[from] - _camera) * _zoom;
        return MapFrame.Grow(-32).HasPoint(gate) ? gate : middle;
    }

    private void ZoomAround(Vector2 screen, float zoom)
    {
        zoom = Math.Clamp(zoom, MinZoom, MaxZoom);
        Vector2 fixedPoint = FitFromScreen(screen);
        _zoom = zoom;
        _camera = fixedPoint - (screen - MapArea.GetCenter()) / _zoom;
        ClampCamera();
    }

    /// <summary>Keeps the view inside the frame: at zoom 1 the whole picture shows, zoomed in it cannot leave the map.</summary>
    private void ClampCamera()
    {
        Vector2 half = MapArea.Size / (2 * _zoom);
        if (_phoneSpan > 0 && TouchDeck.Portrait)
            half.X = Math.Min(half.X, Math.Max(12, _phoneSpan / 2 - 24) / _zoom);
        float minX = MapFrame.Position.X + half.X;
        float maxX = MapFrame.End.X - half.X;
        float minY = MapFrame.Position.Y + half.Y;
        float maxY = MapFrame.End.Y - half.Y;
        _camera = new Vector2(
            minX <= maxX ? Math.Clamp(_camera.X, minX, maxX) : MapArea.GetCenter().X,
            minY <= maxY ? Math.Clamp(_camera.Y, minY, maxY) : MapArea.GetCenter().Y);
    }

    private void PanWithKeys(float delta)
    {
        if (CampaignOverlayOpen || _run!.AwaitingBattle is not null)
        {
            _dragging = false;
            return;
        }

        Vector2 pan = _moveTap.Take(CampaignMovementInput.ReadDirection(), ref delta);

        if (pan != Vector2.Zero)
        {
            _followedArmy = -1;
            _camera += pan * (PanPerSecond * delta / _zoom);
            ClampCamera();
        }
    }

    private void ToggleArmyFollow()
    {
        if (_followedArmy >= 0 && _followedArmy == _selectedArmy)
        {
            _followedArmy = -1;
        }
        else if (CommandApplies("map.follow"))
        {
            _followedArmy = _selectedArmy;
            UpdateArmyFollow();
        }
    }

    private void UpdateArmyFollow()
    {
        if (_followedArmy < 0)
        {
            return;
        }

        if (_followedArmy != _selectedArmy || World.ArmyById(_followedArmy) is not { IsAlive: true } army || !_run!.Commands(army))
        {
            _followedArmy = -1;
            return;
        }

        if (CampaignOverlayOpen || _run.AwaitingBattle is not null)
        {
            return;
        }

        if ((uint)army.Node < (uint)_regionPixels.Length)
        {
            _camera = _regionPixels[army.Node];
        }
        else if ((uint)army.EdgeFrom < (uint)_regionPixels.Length && (uint)army.EdgeTo < (uint)_regionPixels.Length)
        {
            _camera = MapTravelPoint(army.EdgeFrom, army.EdgeTo, ArmyLinkProgress(army));
        }
        ClampCamera();
    }

    private bool ShowArmyBanners => _fitScale * _zoom >= ArmyBannerScale;
    private bool ShowArmyFigures => _fitScale * _zoom >= 0.62f
        || (ShowArmyBanners && _zoom >= BaseMaxZoom && (_selectedArmy >= 0 || _followedArmy >= 0 || _gateWatch != null));

    // At county scale the crest alone identifies a garrison. Keep a
    // force count for active fighting, the player's armies and marchers.
    private bool ShowStrength(Army army) => ShowArmyFigures || army.Node < 0
        || army.State == ArmyState.InBattle || _run!.Commands(army);

    private Rect2 ArmyDrawArea => MapFrame.Grow(ShowArmyFigures ? 52f : ShowArmyBanners ? 19f : 6f);

    private void PlaceArmies()
    {
        CampaignWorld world = World;
        IReadOnlyList<Army> armies = world.Armies;
        var stamp = (world, world.Tick, armies.Count, _regionPixels, _camera, _zoom);
        if (_armyPlacementStamp == stamp)
        {
            return;
        }

        _armyPlacementStamp = stamp;
        _armyPixels.Clear();
        _armyGuideFeet.Clear();
        _stackAt.Clear();
        _armyDrawOrder.Clear();
        bool banners = ShowArmyBanners;
        bool figures = ShowArmyFigures;
        float spacingX = figures ? 42 : banners ? 27 : 9;
        float spacingY = figures ? 46 : banners ? 28 : 7;
        if (banners)
        {
            _stationaryArmyLayout.Reset(new Vector2(spacingX, spacingY + 4f));
        }

        for (int i = 0; i < armies.Count; i++)
        {
            Army army = armies[i];
            if (!army.IsAlive)
            {
                continue;
            }

            Vector2 at;
            (int From, int To) stackKey;
            if (army.Node >= 0)
            {
                at = Screen(_regionPixels[army.Node]);
                stackKey = (army.Node, -1);
            }
            else
            {
                at = Screen(MapTravelPoint(army.EdgeFrom, army.EdgeTo, ArmyLinkProgress(army)));
                stackKey = (Math.Min(army.EdgeFrom, army.EdgeTo), Math.Max(army.EdgeFrom, army.EdgeTo));
            }

            _stackAt.TryGetValue(stackKey, out int stacked);
            _stackAt[stackKey] = stacked + 1;
            int column = (stacked % 3) switch { 0 => 0, 1 => 1, _ => -1 };
            int row = stacked / 3;
            // Leave room for both the commander's standard and the strength plaque.
            var offset = new Vector2(column * spacingX - 6, -13 - row * spacingY);
            Vector2 feet = (at + offset).Round();
            if (banners && army.Node >= 0 && !world.IsSea(army.Node))
            {
                // Work in zoomed map coordinates so panning never changes which army gets a slot.
                Vector2 preferred = _regionPixels[army.Node] * _zoom + offset;
                Vector2 adjustment = _stationaryArmyLayout.Place(preferred) - preferred;
                if (adjustment != Vector2.Zero)
                {
                    feet += adjustment.Round();
                    _armyGuideFeet[army.Id] = at;
                }
            }
            _armyPixels[army.Id] = feet;
            _armyDrawOrder.Add((army, feet.Y));
        }

        // Draw the southern figures last when two banners share part of the same ground.
        _armyDrawOrder.Sort(static (left, right) =>
        {
            int depth = left.Y.CompareTo(right.Y);
            return depth == 0 ? left.Army.Id.CompareTo(right.Army.Id) : depth;
        });
    }

    private void ProjectRegions()
    {
        var stamp = (_regionPixels, _camera, _zoom);
        if (_regionProjection == stamp)
        {
            return;
        }

        _regionProjection = stamp;
        _lastRegionPick = null;
        if (_projectedRegions.Length != _regionPixels.Length)
        {
            _projectedRegions = new Vector2[_regionPixels.Length];
        }

        _regionsInView.Clear();
        for (int r = 0; r < _regionPixels.Length; r++)
        {
            Vector2 point = Screen(_regionPixels[r]);
            _projectedRegions[r] = point;
            if (RegionDrawBounds.HasPoint(point) && (!_atlasActive && _flatTowns == null || MapKnowsRegion(r)))
            {
                _regionsInView.Add(r);
            }
        }
    }

    private int RegionAt(Vector2 point)
    {
        if (!MapFrame.HasPoint(point))
        {
            return -1;
        }

        ProjectRegions();
        if (_lastRegionPick is { } last && last.Point == point)
        {
            return last.Region;
        }

        // The drawing bounds cover the map frame plus the entire pick radius.
        // Keep region order and the exact distance comparison for ties and edge picks.
        int best = -1;
        float bestDistance = RegionPickRadius;
        foreach (int r in _regionsInView)
        {
            Vector2 candidate = _projectedRegions[r];
            if (MathF.Abs(candidate.X - point.X) >= bestDistance || MathF.Abs(candidate.Y - point.Y) >= bestDistance)
            {
                continue;
            }

            float distance = candidate.DistanceTo(point);
            if (distance < bestDistance)
            {
                bestDistance = distance;
                best = r;
            }
        }

        // Keep direct hits on the centre (including sea pins). Beyond the
        // six-pixel core, prefer visible cloth and opaque architecture over
        // the usual proximity assist. An empty corner is not a second road.
        if (_atlasActive && _fitScale * _zoom >= .3f && bestDistance > 6f)
        {
            int roof = -1;
            for (int i = _regionsInView.Count - 1; i >= 0; i--)
            {
                int r = _regionsInView[i];
                Vector2 centre = _projectedRegions[r];
                if (Mathf.Abs(centre.X - point.X) > 57 || Mathf.Abs(centre.Y - point.Y) > 57) continue;
                if (OnTownFlag(r, centre, point))
                {
                    roof = r;
                    break;
                }
                if ((roof < 0 || r == best) && SettlementBounds(r, centre).Grow(5).HasPoint(point)
                    && _map?.OnBuilding(r, point) == true) roof = r;
            }
            if (roof >= 0) best = roof;
        }
        if (_flatTowns != null && bestDistance > 6f)
            best = PickFlatTown(point, best);
        _lastRegionPick = (point, best);
        return best;
    }

    /// <summary>The player's strongest other field army resting in the same region as <paramref name="armyId"/>, or -1.</summary>
    /// <summary>Brings the selected army's sorcery circle or beasts up to strength, or says what stands in the way.</summary>
    private void HireWonders(bool beasts)
    {
        if (_run is null || _selectedArmy < 0 || World.ArmyById(_selectedArmy) is not { } army || !_run.Commands(army))
        {
            return;
        }

        string what = beasts ? Loc.T("괴수") : Loc.T("술사");
        WonderObstacle? obstacle = World.WonderObstacleOf(army, beasts);
        if (obstacle is null)
        {
            int price = World.WonderPrice(army, beasts);
            _run.HireWonders(army.Id, beasts);
            _run.Note(beasts
                ? Loc.F("괴수 길들이는 이들이 {0}의 명성을 좇아 왔다, 은 {1}", _run.PersonName(army.General), price)
                : Loc.F("술사들이 군주의 부름에 응했다, 은 {0}, 신앙심 {1}", price, CampaignWorld.CirclePiety));
            GameAudio.Play("bookOpen", -8f, 100);
            return;
        }

        _run.Note(obstacle switch
        {
            WonderObstacle.NotAtHome => Loc.F("{0} 우리 땅에 멈춰 선 군대에만 들인다", PeopleText.Subject(what)),
            WonderObstacle.AlreadyFull => Loc.F("{0} 이미 다 갖췄다", PeopleText.Subject(what)),
            WonderObstacle.Silver => Loc.F("은이 모자란다 ({0} 필요)", World.WonderPrice(army, beasts)),
            WonderObstacle.Piety => Loc.F("군주의 신앙심이 모자란다 ({0} 필요)", CampaignWorld.CirclePiety),
            WonderObstacle.Fame => Loc.F("장수의 명성이 모자란다 ({0} 필요), 괴수는 이름난 장수만 따른다", CampaignWorld.BeastFame),
            _ => Loc.F("이 군대는 {0} 들일 수 없다", PeopleText.Object(what)),
        });
    }

    private int StrongestCompanionOf(int armyId)
    {
        Army? army = World.ArmyById(armyId);
        if (army is null || army.Node < 0)
        {
            return -1;
        }

        int best = -1;
        int bestStrength = 0;
        foreach (Army other in World.Armies)
        {
            if (other.Id == armyId || !other.IsAlive || other.Militia || other.Faction != army.Faction || other.Node != army.Node
                || other.State == ArmyState.InBattle || other.Strength <= bestStrength)
            {
                continue;
            }

            best = other.Id;
            bestStrength = other.Strength;
        }

        return best;
    }

    /// <summary>The army under the cursor: one of the player's, or with <paramref name="hostile"/> an enemy army to chase.</summary>
    private int ArmyAt(Vector2 point, bool hostile = false)
    {
        if (!MapFrame.HasPoint(point))
        {
            return -1;
        }

        ResolveMarchMarkers();
        if (_selectedArmy < 0 && _run is { Autoplay: false, Hero: { Army: < 0 } }
            && MapWalkOrigin() is var home && home >= 0
            && AtTraveller(StandingFeet(_projectedRegions[home]), point))
            return -1;
        int best = -1;
        float bestDistance = ArmyPickRadius;
        Rect2 visible = ArmyDrawArea;
        bool figures = ShowArmyFigures;
        float pickHeight = figures ? 22f : ShowArmyBanners ? 12f : 0f;
        // Frontmost painted tokens win when their shapes overlap. Keep the old proximity for missed shapes.
        for (int index = _armyDrawOrder.Count - 1; index >= 0; index--)
        {
            Army army = _armyDrawOrder[index].Army;
            Vector2 at = _armyPixels[army.Id];
            if (!visible.HasPoint(at)) continue;
            if (Mathf.Abs(point.X - at.X) > 36 && _tokens?.Column?.Army != army) continue;
            bool eligible = _run!.Commands(army) != hostile && (hostile || !army.Militia);
            if (ArmyTokenHit(point, army, at)) return eligible ? army.Id : -1;
            if (!eligible || (!MapFrame.HasPoint(at) && !FormationBounds(army, at).Intersects(MapFrame))) continue;

            float top = at.Y - pickHeight;
            var nearest = new Vector2(at.X, Mathf.Clamp(point.Y, top, at.Y));
            float distance = nearest.DistanceTo(point);
            if (distance < bestDistance)
            {
                bestDistance = distance;
                best = army.Id;
            }
        }

        // Keep the generous miss radius on empty ground. A real gate or
        // sign beside a banner should still receive its own order.
        if (best >= 0 && (_regionLabels.RoadAt(point, _camera, _zoom) != null || AtSettlement(point)
            || _flatTowns?.TownAt(point) >= 0))
            return -1;
        return best;
    }

    // A 12 x 12 charge with a one-pixel woven outline.
    private static Rect2 ArmyBadge(Vector2 at) => new(at.X - 6, at.Y - 11, 14, 14);

    private bool ArmyTokenHit(Vector2 point, Army army, Vector2 at)
    {
        if (!ShowArmyBanners) return new Rect2(at.X - 2, at.Y - 2, 5, 5).HasPoint(point);
        if (point.Y >= at.Y + 3 && point.Y < at.Y + 14 && ShowStrength(army)
            && ArmyPlaque(at, army.Strength, out _).Grow(1).HasPoint(point)) return true;
        return ShowArmyFigures
            ? _tokens?.Covers(point, at, army, ArmyHeading(army).X < 0, ArmyAfloat(army)) == true
            : ArmyBadge(at).Grow(1).HasPoint(point);
    }

    private bool CancelMarchTarget()
    {
        PhoneHint = "";
        bool wasPicking = _pickingMarchArmy >= 0;
        _pickingMarchArmy = -1;
        return wasPicking;
    }

    private void SelectNextArmy()
    {
        CancelMarchTarget();
        IReadOnlyList<Army> armies = World.Armies;
        int start = 0;
        for (int i = 0; i < armies.Count; i++)
        {
            if (armies[i].Id == _selectedArmy)
            {
                start = i + 1;
                break;
            }
        }

        for (int step = 0; step < armies.Count; step++)
        {
            Army army = armies[(start + step) % armies.Count];
            if (army.IsAlive && _run!.Commands(army))
            {
                _selectedArmy = army.Id;
                if (_armyPixels.TryGetValue(army.Id, out Vector2 at) && !MapArea.HasPoint(at))
                {
                    _camera = FitFromScreen(at);
                    ClampCamera();
                }

                return;
            }
        }
    }

    private void DrawLinks(CanvasItem canvas)
    {
        for (int r = 0; r < World.RegionCount; r++)
        {
            IReadOnlyList<int> links = World.LinksOf(r);
            for (int k = 0; k < links.Count; k++)
            {
                int other = links[k];
                if (other < r)
                {
                    continue;
                }

                Vector2 a = _projectedRegions[r];
                Vector2 b = _projectedRegions[other];
                if (World.IsRoad(r, other))
                {
                    canvas.DrawLine(a, b, RoadEdge, 5);
                    canvas.DrawLine(a, b, RoadFill, 2);
                }
                else
                {
                    canvas.DrawLine(a, b, Track, 2);
                }
            }
        }
    }

    private void DrawSeasonalCrossings(CanvasItem canvas)
    {
        foreach (var (from, to) in World.SeasonalCrossingEdges)
        {
            if (!MapKnowsRegion(from) || !MapKnowsRegion(to))
            {
                continue;
            }

            bool dry = World.CanCompleteSeasonalCrossing(from, to, World.Tick, 1);
            Color color = dry ? UiPalette.Jade : new Color(UiPalette.Muted, 0.55f);
            canvas.DrawDashedLine(_projectedRegions[from], _projectedRegions[to], color, 2f, 5f);
        }
    }

    internal static string SeasonalCrossingNotice(CampaignWorld world, int from, int to)
    {
        bool iceRoad = world.IsIceRoad(from, to);
        if (world.SeasonalCrossingDaysUntilOpen(from, to) is int days && days > 0)
        {
            return iceRoad ? Loc.F("얼음길은 {0}일 뒤에 열린다.", days) : Loc.F("여울은 {0}일 뒤에 열린다.", days);
        }

        return iceRoad ? Loc.T("얼음길이 닫히기 전에 건너기 어렵다.") : Loc.T("물이 차오르기 전에 건너기 어렵다.");
    }

    private void DrawSelectedPath(CanvasItem canvas)
    {
        Army? army = _selectedArmy >= 0 ? World.ArmyById(_selectedArmy) : null;
        if (army is null || !army.IsAlive || DrawPendingArmyRoute(canvas, army))
            return;

        DrawMarchPath(canvas, army, army.Path, new Color(UiPalette.Gold, 0.90f), proposed: false);
    }

    private void DrawRegions(CanvasItem canvas, bool night)
    {
        // On-screen pixels per map unit: the 60-region continent shows every name from 1.6x (about one pixel a unit)
        // and the capitals from zoom 1; a wider world fitted smaller waits until its towns are as far apart.
        float unit = _fitScale * _zoom;
        bool labels = unit >= LabelZoom * (2f / 3f) - 1e-3f || World.RegionCount <= 16;
        bool capitalLabels = unit >= 0.3f;
        bool banners = unit >= 0.3f;
        Army? selected = _selectedArmy >= 0 ? World.ArmyById(_selectedArmy) : null;
        SavedArmyManeuver? pending = selected is null ? null : _run?.PendingArmyManeuver(selected.Id);
        int destination = pending switch
        {
            { Kind: SavedArmyManeuverKind.March } order => order.Target,
            null when selected is { Path.Count: > 0 } => selected.Path[^1],
            _ => -1,
        };
        int encounterRegion = (_run?.AutoResolvingBattle ?? _run?.AwaitingBattle)?.Region ?? -1;
        int highlightedRegion = encounterRegion >= 0 ? encounterRegion : _hoverRegion;
        bool placeLabels = _regionLabels.Begin(_regionPixels, _camera, _zoom, highlightedRegion, destination,
            _settlementObstacles);
        foreach (int r in _regionsInView)
        {
            Region data = World.RegionData(r);
            RegionState state = World.Regions[r];
            Vector2 p = _projectedRegions[r];
            bool seat = data.Capital || _seats.Contains(r);
            float radius = seat ? 11 : 8;
            if (_art is null)
            {
                Color owner = state.Owner >= 0 && _factionColor.TryGetValue(state.Owner, out Color c) ? c : Neutral;
                canvas.DrawCircle(p, radius + 2, Ink);
                canvas.DrawCircle(p, radius, owner);
                canvas.DrawCircle(p, radius - 3, TerrainColor(data.Terrain));
            }
            else if (banners && !data.IsSea && state.Owner >= 0 && _factionColor.TryGetValue(state.Owner, out Color banner))
            {
                if (night)
                {
                    DrawLamps(canvas, p, seat, r);
                }

                DrawBanner(canvas, r, p, banner, seat, state.Owner);
            }

            if (state.CapturingFaction >= 0 && _factionColor.TryGetValue(state.CapturingFaction, out Color capturing))
            {
                float t = Math.Clamp(state.CaptureTicks / (float)World.CaptureTicksRequired(r), 0f, 1f);
                canvas.DrawArc(p, radius + 5, -Mathf.Pi / 2, -Mathf.Pi / 2 + Mathf.Tau * t, 32, capturing, 2);
            }

            if (r == highlightedRegion)
            {
                canvas.DrawArc(p, radius + 5, 0, Mathf.Tau, 32, Selection, r == encounterRegion ? 2 : 1);
            }

            if (_art is null)
            {
                string mark = data.Capital ? "★" : _seats.Contains(r) ? "☆" : data.City.Walls.ToString(CultureInfo.InvariantCulture);
                canvas.DrawString(PixelFont.Small, new Vector2(p.X - 10, p.Y + 4), mark, HorizontalAlignment.Center, 20, PixelFont.SmallSize, Ink);
            }

            if (placeLabels && _selectedArmy < 0 && _gateWalker?.Region == r)
                _regionLabels.AddHome(SettlementBounds(r, p), data.Names.Local());
            else if (placeLabels && (labels || (seat && capitalLabels) || r == highlightedRegion || r == destination))
            {
                MapRegionLabels.Rank rank = r == highlightedRegion ? MapRegionLabels.Rank.Hover
                    : r == destination ? MapRegionLabels.Rank.Destination
                    : seat ? MapRegionLabels.Rank.Capital : MapRegionLabels.Rank.Town;
                // A close-up can extend below the original pin. Offset
                // the name to the eaves without enlarging the click radius.
                Rect2 walls = SettlementBounds(r, p);
                float clearance = walls.HasArea() ? Mathf.Max(radius, Mathf.Ceil(walls.End.Y - p.Y)) : radius;
                _regionLabels.Add(p, clearance, data.Names.Local(), rank);
            }
        }

        if (placeLabels)
        {
            _regionLabels.Place();
        }

        _regionLabels.Draw(canvas, pins: false);
    }

    /// <summary>A troop ship under an army at sea: a dark hull rocking on the swell with a wake behind.</summary>
    private static void DrawArmyShip(CanvasItem canvas, Vector2 at, int seed)
    {
        float bob = MathF.Sin((float)Time.GetTicksMsec() / 380f + seed) > 0.2f ? -1f : 0f;
        var wake = new Color(0.86f, 0.94f, 0.96f, 0.7f);
        for (int w = 1; w <= 4; w++)
        {
            canvas.DrawRect(new Rect2(at.X - 10 - w * 3, at.Y + 3 + (w % 2), 2, 1), new Color(wake, wake.A * (1f - w / 5f)));
        }

        canvas.DrawRect(new Rect2(at.X - 10, at.Y + bob, 20, 3), new Color("#5a3a22"));
        canvas.DrawRect(new Rect2(at.X - 11, at.Y - 1 + bob, 3, 2), new Color("#5a3a22"));
        canvas.DrawRect(new Rect2(at.X + 8, at.Y - 2 + bob, 3, 3), new Color("#5a3a22"));
        canvas.DrawRect(new Rect2(at.X - 9, at.Y + bob, 18, 1), new Color("#8a5c38"));
        canvas.DrawRect(new Rect2(at.X - 10, at.Y + 3 + bob, 20, 1), Ink);
    }

    /// <summary>A white wake streaming back from a ship's stern.</summary>
    private static void DrawWake(CanvasItem canvas, Vector2 waterline, bool facingLeft)
    {
        float back = facingLeft ? 1f : -1f;
        float time = Time.GetTicksMsec() / 1000f;
        var foam = new Color(0.88f, 0.95f, 0.97f);
        for (int w = 0; w < 6; w++)
        {
            float age = (time * 0.8f + w / 6f) % 1f;
            float x = waterline.X + back * (22 + age * 14);
            float alpha = 0.75f * (1f - age);
            canvas.DrawRect(new Rect2(MathF.Round(x), waterline.Y - 1 + (w % 2) * 2, 2 + (w % 2), 1), new Color(foam, alpha));
        }
    }

    /// <summary>Dust kicked up behind a marching army, a few puffs that fade as they fall back.</summary>
    private static void DrawMarchDust(CanvasItem canvas, Vector2 at, int seed)
    {
        float time = Time.GetTicksMsec() / 1000f;
        for (int k = 0; k < 3; k++)
        {
            float age = (time * 1.2f + k / 3f + seed * 0.21f) % 1f;
            var c = new Color(0.78f, 0.70f, 0.56f, 0.5f * (1f - age));
            float size = 1f + MathF.Floor(age * 2.5f);
            canvas.DrawRect(new Rect2(MathF.Round(at.X - 6 - age * 6 + k * 4), MathF.Round(at.Y + 3 - age * 3), size, size), c);
        }
    }

    /// <summary>Lamplight in a town after dark: a warm halo and a few bright points, more of them in a capital.</summary>
    private static void DrawLamps(CanvasItem canvas, Vector2 city, bool capital, int seed)
    {
        float flicker = 0.85f + 0.15f * MathF.Sin((float)Time.GetTicksMsec() / 140f + seed);
        var warm = new Color(1f, 0.82f, 0.45f);
        canvas.DrawCircle(city, capital ? 9f : 6f, new Color(warm, 0.10f * flicker));
        canvas.DrawCircle(city, capital ? 5f : 3.5f, new Color(warm, 0.22f * flicker));
        int lamps = capital ? 4 : 2;
        for (int i = 0; i < lamps; i++)
        {
            float a = seed * 1.7f + i * (Mathf.Tau / lamps);
            Vector2 at = city + new Vector2(MathF.Cos(a) * 3f, MathF.Sin(a) * 2f);
            canvas.DrawRect(new Rect2(MathF.Round(at.X), MathF.Round(at.Y), 1, 1), new Color(warm, flicker));
        }
    }

    /// <summary>A small flag beside a city in its owner's colour, so who holds it reads at any zoom.</summary>
    private void DrawBanner(CanvasItem canvas, int region, Vector2 city, Color colour, bool capital, int owner)
    {
        var flag = SettlementFlag(region, city, capital);
        Heraldry.DrawPole(canvas, flag.Foot, flag.Pole);
        ContentId culture = owner >= 0 && owner < World.Factions.Count ? World.Factions[owner].Culture : default;
        ImageTexture cloth = Heraldry.Shared.Banner(World, owner, culture, colour, flag.Width, flag.Height);
        flag.DrawCloth(canvas, cloth, StandardOffset, capital, owner, city.X);
    }

    private readonly Dictionary<int, (string Text, float Width)> _strengthLabels = new();

    private Rect2 ArmyPlaque(Vector2 at, int strength, out string label)
    {
        if (!_strengthLabels.TryGetValue(strength, out var value))
        {
            string text = strength.ToString(CultureInfo.InvariantCulture);
            float width = PixelFont.Bold.GetStringSize(text, HorizontalAlignment.Left, -1, PixelFont.SmallSize).X;
            if (_strengthLabels.Count >= 512) _strengthLabels.Clear();
            _strengthLabels[strength] = value = (text, Mathf.Ceil(width) + 6);
        }
        label = value.Text;
        return new Rect2(Mathf.Round(at.X - value.Width / 2), at.Y + 4, value.Width, 9);
    }

    /// <summary>The army's strength on a dark plaque under its feet, edged in its colour.</summary>
    private void DrawPlaque(CanvasItem canvas, Vector2 at, Army army, Color colour)
    {
        var box = ArmyPlaque(at, army.Strength, out string label);
        canvas.DrawRect(box.Grow(1), army.Id == _selectedArmy ? Selection : Ink);
        canvas.DrawRect(box, new Color(0.11f, 0.09f, 0.12f, 0.92f));
        canvas.DrawRect(new Rect2(box.Position, new Vector2(box.Size.X, 1)), colour);
        canvas.DrawString(PixelFont.Bold, new Vector2(box.Position.X, box.Position.Y + 8), label, HorizontalAlignment.Center, box.Size.X, PixelFont.SmallSize, new Color("#fff3d6"));
    }

    /// <summary>A flat ring on the ground around an army's feet.</summary>
    private static void DrawFootRing(CanvasItem canvas, Vector2 at, float radius, Color colour)
    {
        canvas.DrawSetTransform(at + new Vector2(0, 2), 0f, new Vector2(1f, 0.45f));
        canvas.DrawArc(Vector2.Zero, radius, 0, Mathf.Tau, 28, colour, 1.6f);
        canvas.DrawSetTransform(Vector2.Zero, 0f, Vector2.One);
    }

    private static readonly Color HardshipColor = new("#e0a040");

    private static readonly Color BoonColor = new("#9fd36a");

    /// <summary>Hard times over the regions they strike: a small pennant of their names under the town, stacked when several.</summary>
    private void DrawHardships(CanvasItem canvas)
    {
        if (_fitScale * _zoom < 0.4f)
        {
            return;
        }

        var shown = new Dictionary<int, int>();
        foreach (Hardship hard in World.Hardships)
        {
            shown.TryGetValue(hard.Region, out int stacked);
            shown[hard.Region] = stacked + 1;
            Vector2 p = _projectedRegions[hard.Region] + new Vector2(0, 22 + stacked * 10);
            HardshipDef def = World.HardshipList[hard.Def];
            Color tint = def.Boon ? BoonColor : HardshipColor;
            canvas.DrawCircle(p + new Vector2(-24, -3), 2.5f, tint);
            canvas.DrawString(PixelFont.Small, p + new Vector2(-20, 0), def.Names.Local(), HorizontalAlignment.Left, -1, PixelFont.SmallSize, tint);
        }
    }

    private void DrawBattles(CanvasItem canvas)
    {
        foreach (PendingBattle battle in World.PendingBattles)
        {
            Vector2 p = _projectedRegions[battle.Region] + new Vector2(0, -26);
            canvas.DrawLine(p + new Vector2(-6, -6), p + new Vector2(6, 6), BattleColor, 2);
            canvas.DrawLine(p + new Vector2(6, -6), p + new Vector2(-6, 6), BattleColor, 2);
            canvas.DrawString(PixelFont.Small, new Vector2(p.X - 20, p.Y - 9), Loc.T("전투"), HorizontalAlignment.Center, 40, PixelFont.SmallSize, BattleColor);
        }
    }

    /// <summary>The hero's own map: the places they found or heard of, and the marks they left.</summary>
    private void DrawDiscoveries(CanvasItem canvas)
    {
        if (_run?.Explorer is not { } explorer || _fitScale * _zoom < 0.45f)
        {
            return;
        }

        float spread = _fitScale * 0.35f;
        float zoomed = _fitScale * _zoom;
        Vector2 pointer = GetLocalMousePosition();
        float closest = 14f * 14f;
        string? focusName = null;
        Vector2 focusPoint = default;
        bool showLandmarks = zoomed >= 0.68f;
        foreach (Site site in World.Sites)
        {
            SiteKnowledge known = explorer.Sites[site.Id];
            if (known < SiteKnowledge.Rumoured || site.Region >= _regionPixels.Length)
            {
                continue;
            }

            Vector2 p = Screen(_regionPixels[site.Region] + new Vector2(site.OffsetX, site.OffsetY) * spread);
            if (!MapFrame.HasPoint(p))
            {
                continue;
            }

            if (known == SiteKnowledge.Rumoured)
            {
                canvas.DrawString(PixelFont.Bold, p + new Vector2(-3, 4), "?", HorizontalAlignment.Left, -1, PixelFont.LargeSize, new Color(1f, 0.92f, 0.6f, 0.85f));
                continue;
            }

            Color colour = SiteColour(World.KindOf(site).Category);
            bool spent = World.IsEmptied(site) || (known == SiteKnowledge.Visited && World.RoomsOf(site) == 0);
            if (spent)
            {
                colour = colour.Lerp(new Color(0.55f, 0.55f, 0.55f), 0.6f);
            }

            var landmark = World.LandmarkOf(site);
            if (showLandmarks && landmark is not null)
            {
                Vector2 pin = p - new Vector2(0, 10);
                float distance = pointer.DistanceSquaredTo(pin);
                if (MapFrame.HasPoint(pointer) && distance < closest)
                {
                    closest = distance;
                    focusName = landmark.Names.Local();
                    focusPoint = pin;
                }
                if (DrawLandmarkPin(canvas, site, p, colour, spent))
                {
                    continue;
                }
            }

            float r = landmark is null ? 2.5f : 3.5f;
            var diamond = new[] { p + new Vector2(0, -r - 1), p + new Vector2(r + 1, 0), p + new Vector2(0, r + 1), p + new Vector2(-r - 1, 0) };
            canvas.DrawColoredPolygon(diamond, Ink);
            var inner = new[] { p + new Vector2(0, -r), p + new Vector2(r, 0), p + new Vector2(0, r), p + new Vector2(-r, 0) };
            canvas.DrawColoredPolygon(inner, colour);
        }

        foreach (MapNote note in explorer.Notes)
        {
            if (note.Region >= _regionPixels.Length)
            {
                continue;
            }

            Vector2 p = _projectedRegions[note.Region] + new Vector2(10, -18);
            Color pennant = note.Mark switch
            {
                MapMark.Danger => UiPalette.Vermilion,
                MapMark.Treasure => UiPalette.Gold,
                MapMark.Home => UiPalette.Jade,
                MapMark.Question => UiPalette.Sky,
                MapMark.Flag => UiPalette.Plum,
                _ => UiPalette.GoldHi,
            };
            canvas.DrawLine(p, p + new Vector2(0, 12), Ink, 1f);
            canvas.DrawColoredPolygon(new[] { p, p + new Vector2(7, 2.5f), p + new Vector2(0, 5) }, pennant);
            if (zoomed >= 1.2f && note.Note.Length > 0)
            {
                canvas.DrawString(PixelFont.Small, p + new Vector2(9, 6), note.Note, HorizontalAlignment.Left, -1, PixelFont.SmallSize, pennant);
            }
        }

        if (focusName is not null)
        {
            DrawLandmarkName(canvas, focusPoint, focusName);
        }
    }

    private bool DrawLandmarkPin(CanvasItem canvas, Site site, Vector2 point, Color colour, bool spent)
    {
        if (!_landmarkMapArtLoaded)
        {
            _landmarkMapArtLoaded = true;
            _landmarkMapArt = SiteSheet.Load(trimTransparentPadding: true);
        }
        if (_landmarkMapArt is not { } art)
        {
            return false;
        }

        Rect2 source = art.Get(FieldView.SitePieceName(World, site)).Source;
        if (!source.HasArea())
        {
            return false;
        }

        Vector2 centre = (point - new Vector2(0, 10)).Round();
        Rect2 pin = new(centre - new Vector2(10, 9), new Vector2(20, 18));
        canvas.DrawLine(centre, point + new Vector2(0, 1), Ink, 3);
        canvas.DrawLine(centre, point, colour, 1);
        canvas.DrawRect(pin, new Color(0.05f, 0.06f, 0.08f, 0.94f));
        canvas.DrawRect(pin, colour.Darkened(0.22f), filled: false);
        float scale = Mathf.Min(16f / source.Size.X, 14f / source.Size.Y);
        Vector2 size = (source.Size * scale).Round();
        canvas.DrawTextureRectRegion(art.Sheet, new Rect2((centre - size * 0.5f).Round(), size), source,
            spent ? new Color(0.66f, 0.66f, 0.66f) : Colors.White);
        return true;
    }

    private static void DrawLandmarkName(CanvasItem canvas, Vector2 point, string name)
    {
        int size = PixelFont.SmallSize;
        float width = Mathf.Ceil(PixelFont.Small.GetStringSize(name, fontSize: size).X) + 16;
        float left = Mathf.Clamp(point.X - width * 0.5f, MapFrame.Position.X + 4, MapFrame.End.X - width - 4);
        float top = point.Y - 32;
        if (top < MapFrame.Position.Y + 4)
        {
            top = point.Y + 14;
        }
        Rect2 plate = new(left, top, width, 20);
        canvas.DrawRect(plate, new Color(0.05f, 0.06f, 0.08f, 0.96f));
        canvas.DrawRect(plate, UiPalette.Gold.Darkened(0.34f), filled: false);
        canvas.DrawString(PixelFont.Small, plate.Position + new Vector2(8, 14), name,
            HorizontalAlignment.Left, -1, size, UiPalette.GoldHi);
    }

    private static Color SiteColour(SiteCategory category) => category switch
    {
        SiteCategory.Ruin => new Color("#c9b89a"),
        SiteCategory.Shrine => new Color("#e2574c"),
        SiteCategory.Cave => new Color("#8a7a6a"),
        SiteCategory.Lair => new Color("#7a2f2f"),
        SiteCategory.Village => new Color("#d8b25a"),
        SiteCategory.Wonder => new Color("#c27bd6"),
        SiteCategory.Shard => new Color("#96d6ff"),
        SiteCategory.Tomb => new Color("#6f8f5a"),
        SiteCategory.Spring => new Color("#5aa6d8"),
        _ => new Color("#f0c45a"),
    };

    private void DrawHero(CanvasItem canvas)
    {
        Character? hero = _run?.Hero;
        if (hero is null || !_run!.HeroMode || !hero.IsAlive || hero.Army >= 0)
        {
            return;
        }

        int at = World.LocationOf(hero);
        if (at < 0 || at >= _regionPixels.Length)
        {
            return;
        }

        Vector2 fit = _regionPixels[at];
        bool riding = hero.TravelTo >= 0 && hero.TravelTo < _regionPixels.Length;
        float progress = riding ? HeroLinkProgress(hero, at) : 0f;
        if (riding)
        {
            fit = MapTravelPoint(at, hero.TravelTo, progress);
        }

        Vector2 p = riding ? Screen(fit) : StandingFeet(Screen(fit));
        if (!ShowArmyBanners)
        {
            DrawDistantTraveller(canvas, hero, at, p, riding, progress);
            return;
        }

        GateWalker? standing = !riding && _gateWalker?.Region == at ? _gateWalker : null;
        if (standing is { } onFoot) DrawTravellerGround(canvas, onFoot);
        bool roadHero = standing.HasValue || DrawRoadHeroRing(canvas, p, riding);
        // A journey can stay active while the hero explores, sleeps or sails. Preserve route position and heading.
        bool walking = MapWalkDistance.ShouldWalk(riding, World.IsSea(at), riding && World.IsSea(hero.TravelTo),
            riding && (World.IsHalted(hero) || World.WaitingForTide(hero)),
            riding && (World.RoadRestUntil(hero).HasValue || World.SeaRestUntil(hero).HasValue));
        Vector2 heading = riding ? _regionPixels[hero.TravelTo] - _regionPixels[at] : Vector2.Zero;
        if (standing is { } pedestrian && _swallowFrom == at && (uint)_swallowTo < (uint)_regionPixels.Length
            && _swallowInk is { Visible: true })
        {
            // Look towards the chosen road, or back to the gate on a return.
            // Looking at a different road never moves the hero's click target.
            heading = _restingPost is { Returning: true } ? pedestrian.Sill - p : _regionPixels[_swallowTo] - fit;
        }
        ImageTexture? directional = _sprites?.ForCampaignCommander(World, hero.Culture, hero, heading.Y < 0);
        ImageTexture? sheet = directional ?? _sprites?.Commanders.Of(World, hero) ?? _sprites?.ForGeneral(hero.Culture);
        if (sheet is not null && _sprites is not null)
        {
            // Follow the drawn road at base-map scale, including its bend, rather than its endpoint chord.
            float walked = 0f;
            if (walking)
            {
                Vector2 start = _regionPixels[at];
                Vector2 end = _regionPixels[hero.TravelTo];
                walked = _wayMarks?.BendOf(at, hero.TravelTo) is { } bend
                    ? MapWalkDistance.AlongCurve(new(start.X, start.Y), new(bend.X, bend.Y), new(end.X, end.Y), progress)
                    : MapWalkDistance.AtProgress(start.DistanceTo(end), 1f, progress);
            }
            int frame = walking ? UnitSprites.WalkFrame(walked, directional is not null) : 0;
            Rect2 source = _sprites.CommanderFrameRect(frame, sheet, World, hero);
            // Keep the click area, shadow and route on the same projected
            // point. Only the painted figure has an asymmetric cell margin.
            bool left = heading.X < 0;
            float scale = standing is { Small: true } ? 10f / _sprites.FrameSize : UnitSprites.PersonDisplayScale;
            Vector2 anchor = p + Vector2.Right * _sprites.Commanders.MapTravellerOffset(sheet, source, scale, left);
            if (standing.HasValue)
                DrawStandingTraveller(canvas, sheet, source, anchor, scale, left);
            else
                ArmyTokens.DrawFigure(canvas, sheet, source, anchor, _sprites.FrameSize, left);
        }
        else
        {
            canvas.DrawRect(new Rect2(p.X - 3, p.Y - 9, 6, 9), HeroColor);
        }

        if (roadHero) return;
        canvas.DrawArc(p + new Vector2(0, 2), 8, 0, Mathf.Tau, 20, HeroColor, 1);
        canvas.DrawString(PixelFont.Small, new Vector2(p.X - 20, p.Y - 12), riding ? Loc.T("길 위") : Loc.T("나"), HorizontalAlignment.Center, 40, PixelFont.SmallSize, Ink);
    }

    private bool ArmyAfloat(Army army) => army.Node >= 0 ? World.IsSea(army.Node) : World.IsSea(army.EdgeFrom) || World.IsSea(army.EdgeTo);

    private Vector2 ArmyHeading(Army army) => army.Node < 0 && army.EdgeFrom >= 0 && army.EdgeTo >= 0
        ? _regionPixels[army.EdgeTo] - _regionPixels[army.EdgeFrom] : Vector2.Zero;

    private void DrawArmies(CanvasItem canvas)
    {
        bool banners = ShowArmyBanners;
        bool figures = ShowArmyFigures;
        Rect2 visible = ArmyDrawArea;
        foreach ((int army, Vector2 origin) in _armyGuideFeet)
        {
            Vector2 foot = _armyPixels[army];
            if (visible.HasPoint(foot))
            {
                bool selected = army == _selectedArmy;
                canvas.DrawLine(origin, foot, selected ? new Color(Selection, 0.78f) : new Color(Ink, 0.46f), 1f);
                canvas.DrawCircle(origin, selected ? 2f : 1f, selected ? Selection : Ink);
            }
        }

        foreach ((Army army, _) in _armyDrawOrder)
        {
            if (!army.IsAlive || !_armyPixels.TryGetValue(army.Id, out Vector2 at) || !visible.HasPoint(at))
            {
                continue;
            }

            Color color = army.Outlaw ? OutlawColor
                : army.Free ? (_run!.Commands(army) ? HeroColor : BandColor)
                : _factionColor.TryGetValue(army.Faction, out Color c) ? c : Neutral;
            if (!banners)
            {
                DrawDistantArmy(canvas, army, at, color);
                continue;
            }

            if (!figures)
            {
                // Heraldry keeps a regional front legible before the player zooms to meet its commanders.
                ImageTexture badge = Heraldry.Shared.ArmyBanner(World, army, color, 12, 12);
                Rect2 bounds = ArmyBadge(at);
                canvas.DrawRect(bounds.Grow(1f), army.Id == _selectedArmy ? Selection : Ink);
                canvas.DrawTexture(badge, bounds.Position);
                if (ShowStrength(army)) DrawPlaque(canvas, at, army, color);
                if (army.State == ArmyState.InBattle)
                {
                    DrawFootRing(canvas, at, 7, BattleColor);
                }

                continue;
            }

            bool marching = army.Node < 0;
            bool afloat = ArmyAfloat(army);
            bool facingLeftAfloat = army.EdgeTo >= 0 && army.EdgeFrom >= 0 && _regionPixels[army.EdgeTo].X < _regionPixels[army.EdgeFrom].X;
            if (afloat && _ships is not null)
            {
                // The army's war ship in its culture's build, the sail dyed in its colours; the general stands on deck.
                float seconds = Time.GetTicksMsec() / 1000f + army.Id * 0.37f;
                float bob = MathF.Sin(seconds * 2.6f) > 0.2f ? -1f : 0f;
                DrawWake(canvas, at + new Vector2(0, 7), facingLeftAfloat);
                _ships.Draw(canvas, "ship", _ships.FamilyOf(army.Culture), at + new Vector2(0, 8 + bob), color.Lerp(Colors.White, 0.12f), facingLeftAfloat, seconds);
            }
            else if (afloat)
            {
                DrawArmyShip(canvas, at, army.Id);
            }
            else if (marching)
            {
                DrawMarchDust(canvas, at, army.Id);
            }

            Vector2 heading = ArmyHeading(army);
            bool facing = heading.X < 0;
            bool rear = !afloat && heading.Y < 0;
            float walked = MapWalkDistance.AtProgress((float)army.Progress.ToDouble(), _fitScale);
            if (_tokens is not null)
            {
                // The army's own company behind its standard, led by the general's own chibi.
                _tokens.Draw(canvas, World, army, at, color, marching, facing, afloat, rear, walked);
            }
            else if (!army.Militia && _sprites is { } sprites && sprites.ForDirectionalGeneral(army.Culture, rear) is { } sheet)
            {
                // on the road the general walks; at sea they stand on deck
                int frame = marching && !afloat ? UnitSprites.WalkFrame(walked, directional: true, phaseOffset: army.Id & 3) : 0;
                float lift = afloat ? 3 : 0;
                ArmyTokens.DrawFigure(canvas, sheet, sprites.FrameRect(frame), at - new Vector2(0f, lift), sprites.FrameSize, facing);
            }
            else if (army.Militia)
            {
                // A levy has no general: a plain banner in the faction's colour.
                canvas.DrawRect(new Rect2(at.X - 1, at.Y - 11, 2, 12), Ink);
                canvas.DrawRect(new Rect2(at.X + 1, at.Y - 11, 7, 5), color);
            }
            else
            {
                canvas.DrawRect(new Rect2(at.X - 4, at.Y - 10, 8, 10), color);
            }

            DrawPlaque(canvas, at, army, color);
            if (army.Id == _selectedArmy)
            {
                DrawFootRing(canvas, at, 12, Selection);
            }

            if (army.State == ArmyState.InBattle)
            {
                DrawFootRing(canvas, at, 9, BattleColor);
            }
        }
    }

    /// <summary>The first-war guide, for a court war the player runs by hand and has not finished the guide for yet.</summary>
    private void BuildFirstSteps(bool force)
    {
        if (_run is null || _hudLayer is null || _run.Autoplay)
        {
            return;
        }

        if (_run.HeroMode)
        {
            BuildHeroFirstSteps(force);
            return;
        }

        if (!force && FirstSteps.Seen())
        {
            return;
        }

        CampaignRun run = _run;
        int player = run.PlayerFaction;
        (int Level, bool Paused) startSpeed = (run.Time.Level, run.Time.PlayerPaused);
        bool speedTouched = false;
        int ownedAtStart = Owned(player);
        var guide = new FirstSteps { Replay = force };
        guide.Add("select_army", Loc.T("내 부대를 좌클릭해 고른다"), () => _selectedArmy >= 0);
        guide.Add("march", Loc.T("고른 채로 이웃 지역을 우클릭하면 행군한다"), () => World.Armies.Any(a => a.Faction == player && a.IsAlive && !a.Militia && (a.Path.Count > 0 || a.Node < 0)));
        guide.Add("clock", Loc.T("Space로 시간을 흘리거나 멈추고, 1~4로 빠르기를 바꾼다"), () => speedTouched |= (run.Time.Level, run.Time.PlayerPaused) != startSpeed);
        guide.Add("court", Loc.T("C로 궁정을 열어 신하와 내정을 살핀다"), () => _court is { Visible: true });
        guide.Add("capture", Loc.T("적의 땅에 부대를 머물게 해 성을 빼앗는다"), () => Owned(player) > ownedAtStart);
        guide.Add("save", Loc.T("F5로 빠르게 저장한다 (Esc 메뉴에서도)"), () => _savedByHand);
        _hudLayer.AddChild(guide);
        _realmGuide = guide;
    }

    /// <summary>The hero's road guide: the first hour of a single life, from looking at yourself to finding work and saving.</summary>
    private void BuildHeroFirstSteps(bool force)
    {
        if (_run is not { Hero: { } start } run || _hudLayer is null || (!force && FirstSteps.Seen("hero")))
        {
            return;
        }

        int heroId = start.Id;
        int startRegion = start.Region;
        int startFaction = start.Faction;
        CharacterPost startPost = start.Post;
        Character? Me() => World.CharacterById(heroId);
        var guide = new FirstSteps { Key = "hero", Replay = force };
        guide.Add("hero_sheet", Loc.T("Q로 내 장수의 능력과 소지품을 살핀다"), () => _heroScreen is { Visible: true });
        guide.Add("travel", Loc.T("이웃 고을을 우클릭해 길을 떠난다"), () => Me() is { } me && (me.TravelTo >= 0 || me.Region != startRegion));
        guide.Add("town", Loc.T("고을에 닿으면 Enter로 들어가 거리를 걷는다"), () => _townView is { Active: true });
        guide.Add("interactions", Loc.T("/를 눌러 할 수 있는 일을 찾아본다"), () => _actionMenu is { Visible: true });
        guide.Add("service", Loc.T("J로 영주를 섬기거나 K로 의뢰를 맡는다"), () => Me() is { } me && (me.Faction != startFaction || me.Post != startPost
            || World.Armies.Any(a => a.IsAlive && a.Employer >= 0 && a.General == heroId)));
        guide.Add("save", Loc.T("F5로 빠르게 저장한다 (Esc 메뉴에서도)"), () => _savedByHand);
        _hudLayer.AddChild(guide);
        _heroGuide = guide;
    }

    private int Owned(int faction)
    {
        int owned = 0;
        for (int r = 0; r < World.RegionCount; r++)
        {
            if (World.Regions[r].Owner == faction)
            {
                owned++;
            }
        }

        return owned;
    }

    /// <summary>Opens the manor screen on the manor the player looks after here, or founds one with Shift.</summary>
    private void OpenManor(bool found)
    {
        if (_run is null || _manorView is null)
        {
            return;
        }

        if (found)
        {
            int region = _run.FoundingRegion(_hoverRegion);
            string? why = World.FoundObstacle(_run.PlayerId, region);
            if (why is not null)
            {
                _run.Note(ManorText.Obstacle(why));
                return;
            }

            _run.FoundManor(region);
            _run.Note(Loc.F("{0}에 장원을 세운다 (은 {1})", _run.RegionName(region), (_run.HeroMode ? CampaignWorld.HoldingPrice : CampaignWorld.CrownManorPrice)));
            GameAudio.Play("handleCoins1", -8f, 100);
            return;
        }

        if (_manorView.Visible)
        {
            _manorView.Close();
            return;
        }

        Manor? manor = _run.ManorToShow(_hoverRegion);
        if (manor is null)
        {
            _run.Note(_run.HeroMode
                ? Loc.F("내 장원이 없다, 고을에서 Shift+P 로 땅을 사 장원을 세운다 (은 {0})", CampaignWorld.HoldingPrice)
                : Loc.T("장원이 없는 고을이다, 내 고을 위에서 Shift+P 로 왕실 장원을 세운다"));
            return;
        }

        _court?.Close();
        _realm?.Close();
        _city?.Close();
        _manorView.Open(_run, _sprites, manor);
    }

    private void OpenManorForScreenshot(string spec)
    {
        // page[:estate[@x,y]]  e.g. "0", "1", "0:grain_farm@6,12" (placing), "3:barracks" (selected)
        string[] parts = spec.Split(':', 2);
        int page = int.Parse(parts[0], CultureInfo.InvariantCulture);
        Manor? manor = _run!.ManorToShow(_hoverRegion);
        if (manor is null || _manorView is null)
        {
            return;
        }

        _manorView.Open(_run, _sprites, manor);
        _manorView.ShowPage(page);
        if (parts.Length > 1)
        {
            string[] at = parts[1].Split('@', 2);
            if (at.Length > 1)
            {
                string[] xy = at[1].Split(',');
                _manorView.PreviewPlacing(at[0], new Vector2I(int.Parse(xy[0], CultureInfo.InvariantCulture), int.Parse(xy[1], CultureInfo.InvariantCulture)));
            }
            else
            {
                _manorView.SelectEstate(at[0]);
            }
        }
    }

    private void BuildHud()
    {
        var layer = new CanvasLayer();
        AddChild(layer);
        _hudLayer = layer;
        _hudView = new CampaignHud();
        _run!.TrainingDepartureRequested = OpenTrainingDeparture;
        _hudView.SupplyPressed += OpenSupplyLine;
        _hudView.WithdrawArmyOrdersPressed += army =>
        {
            if (!CampaignOverlayOpen && !ExploringLocally && _run?.WithdrawArmyOrders(army) == true)
                _run.Note(Loc.T("대기 중인 부대 명령을 취소했습니다."));
        };
        layer.AddChild(_hudView);
        _timeBar = new TimeBar { Position = new Vector2(640 - TimeBar.BarWidth - 4, 47) };
        layer.AddChild(_timeBar);
        _fieldView!.CaptionClock = _timeBar;
        _townView!.CaptionClock = _timeBar;
        _timeBar.LevelPicked += level =>
        {
            if (_run is null)
            {
                return;
            }

            if (level == 0)
            {
                _run.Time.Toggle();
            }
            else
            {
                _run.Time.SetLevel(level);
            }
        };
        HotkeyScope[] dock = _run!.HeroMode
            ? new[] { HotkeyScope.HeroMap, HotkeyScope.Map }
            : new[] { HotkeyScope.ArmyMap, HotkeyScope.Map };
        string help = _run.HeroMode
            ? Loc.T("V 들판으로 나가 걷는다(장소를 찾고 탐색, 이정표로 이웃 고을, F 뒤지기, G 길잡이), U 여행 일지(일지, 업적, 명소, 지도 사기, 표시), Enter 마을로 들어가 걷는다(WASD, 문 앞 E: 주막에서 끼니, 방, 잠, 장터, 대장간, 사당, 서당, 연무장, 관아, 나루, 뒷골목의 일; 허기와 피로는 시간이 갈수록 쌓이고 은이 있으면 밤에 알아서 묵는다), T 저잣거리(주막, 장터, 대장간, 뒷골목의 일, 사람 대하기, 노름, 사업, 솜씨; 만남이 생기면 1~6으로 답), B 사람 모으기(10명, Shift 30), K 의뢰 맺기/끊기, J 입조(두목은 사면금), L 퇴조, Shift+O 산으로 들어가 도적 두목이 된다, 우클릭 행군/추격(부대), 홀몸이면 이웃 고을로 이동, H 정지, R 약탈, C 궁정/곁의 사람(E 길벗 삼기, X 보내기, S 의형제 맺기, N 뒤를 맡기기, W 청혼, Shift+W 은 100 선물, 1~4 길 위의 사건에 답, Tab 그 땅의 임무판: 심부름, 호위, 천거), Space 시간 멈춤과 재개, 1~4 속도(4 빨리감기), F5 빠른 저장, F9 불러오기, Esc 메뉴\n\n")
                + Loc.T("도적떼를 흩어 현상금을, 의뢰로 급료를, 전장에서 몸값을 번다, 조정의 임무로 공적을 쌓으면 격이 오르고 봉토를 받는다, 두목은 노획의 절반을 챙기고 이름이 오를수록 현상금도 오른다, 적과 마주치면 Enter 직접 지휘, A 자동 전투")
            : Loc.T("좌클릭 부대, 우클릭 지역 행군 / 적군 추격, H 정지, R 약탈, M 합류, Tab 다음 부대, F 따라가기, C 궁정, Space 시간 멈춤과 재개, 1~4 속도(4 빨리감기), F5 빠른 저장, F9 불러오기, Esc 메뉴\n\n")
                + Loc.T("휠 확대, 가운데 드래그/방향키 이동, Home 전체 보기, 적과 마주치면 Enter 직접 지휘, A 자동 전투");
        _hudView.Build(dock, help, ChooseMapCommand);
        BuildExplorationFocus();
        _run.CommandAvailable = CommandApplies;
        _run.InFields = () => WalkingField;
        _hudView.CommandsApply(CommandApplies);
        HookChronicle(layer);
        bool WithHero(Func<Character, bool> check) => _run.Hero is { IsAlive: true } hero && check(hero);
        bool InTown(Func<Character, bool> check) => !WalkingField
            && WithHero(hero => _run.StationaryTownOf(hero) >= 0 && check(hero));
        int Pick(IReadOnlyList<int> choices, int index) => choices.Count == 0 ? -1 : choices[Math.Clamp(index, 0, choices.Count - 1)];
        int ArmyInView() => _selectedArmy >= 0 ? _selectedArmy : _run.Hero is { } hero ? World.ArmyLedBy(hero.Id)?.Id ?? -1 : -1;
        _hudView.RegisterAction(Loc.T("우선 충원"), "men", Loc.T("다음 정규 충원에서 먼저 채울 병과를 고른다"), OpenReinforcementPriority, MenuGroup.War,
                available: () => World.CanPrioritizeReinforcements(ArmyInView(), _run.PlayerId));
        if (_run.HeroMode)
        {
            _hudView.RegisterAction(Loc.T("풍경 담기"), "map", Loc.T("지금 보는 풍경을 여행 일지의 엽서에 보관한다"), CapturePostcard, MenuGroup.Travel,
                available: () => !_capturingPostcard && (_fieldView is { Active: true, Visible: true, InteractionOpen: false }
                    || _townView is { Active: true, Visible: true, InnOpen: false }));
            // Life verbs without keys of their own: they sit under the dock's 생활 and 교류 menus.
            _hudView.RegisterAction(Loc.T("패 놀이"), "lantern", Loc.T("그날 주막에 앉은 노름꾼과 판돈을 걸고 논다"), PlayOrShowCards,
                available: () => InTown(h => World.CardObstacle(h) is null));
            _hudView.RegisterAction(Loc.T("패 작전"), "lantern", Loc.T("패 놀이 작전을 바꾼다: 과감하게, 차분하게, 꾀 있게"), CycleCardTactic,
                available: () => InTown(h => World.CardObstacle(h) is null || World.CardPieceObstacle(h) is null));
            _hudView.RegisterAction(Loc.T("조각 걸고 패 놀이"), "map", Loc.T("은 대신 보물 지도 조각을 걸고 패를 논다 (이기면 노름꾼의 조각을 얻고, 지면 가장 덜 모은 지도의 조각 하나를 잃는다)"), PlayCardsForPiece, MenuGroup.Life,
                available: () => InTown(h => World.CardPieceObstacle(h) is null));
            _hudView.RegisterAction(Loc.T("동료의 사연"), "heart", Loc.T("털어놓은 동료의 사연을 돕는다"), () => AnswerOrShowStory(help: true), MenuGroup.Talk,
                available: () => WithHero(h => World.OpenStoryOf(h.Id) is not null && World.StoryObstacle(h) is null));
            _hudView.RegisterAction(Loc.T("사연 외면"), "heart", Loc.T("털어놓은 동료의 사연을 외면한다"), () => AnswerOrShowStory(help: false), MenuGroup.Talk,
                available: () => WithHero(h => World.OpenStoryOf(h.Id) is not null));
            _hudView.RegisterAction(Loc.T("수배 방"), "scroll", Loc.T("궁정들이 성문에 내건 도적 괴수 수배 방을 본다"), ShowWanted, MenuGroup.War,
                available: () => World.OpenWanted().Count > 0);
            _hudView.RegisterAction(Loc.T("점괘"), "star", Loc.T("고을 점쟁이에게 은을 내고 점괘를 듣는다 (며칠 동안 패 놀이, 말 경주, 동료의 사연에 운이 붙거나 꺾임)"), AskOrShowFortune, MenuGroup.Life,
                available: () => InTown(h => World.FortuneObstacle(h) is null || World.OmenOf(h.Id) is not null));
            _hudView.RegisterAction(Loc.T("사냥 소식"), "bell", Loc.T("궁정들이 다음에 여는 사냥과 사냥감을 본다 (그날 도읍에 있으면 함께 말을 탄다)"), ShowHunts, MenuGroup.Talk);
            _hudView.RegisterAction(Loc.T("도장"), "scroll", Loc.T("사범의 가르침을 비교하고 수련에 들거나 겨루기를 청한다"), OpenDojos, MenuGroup.Life, available: () => InTown(_ => true));
            _hudView.RegisterAction(Loc.T("궁정 시회"), "book", Loc.F("이 도읍 궁정의 다음 시회({0}일마다)와 내건 시제를 보고 읊을 시제를 바꾼다", CampaignWorld.PoetryEvery), ShowPoetry, MenuGroup.Talk,
                available: () => InTown(h => World.CourtSeatedAt(World.LocationOf(h)) >= 0));
            _hudView.RegisterAction(Loc.T("시 읊기"), "scroll", Loc.T("시회 날 고른 시제로 시를 읊는다 (지력과 매력, 장원이면 명성과 은; 출정 시는 이끄는 군사의 사기를 돋운다)"), ComposePoemNow, MenuGroup.Talk,
                available: () => InTown(h => World.PoemObstacle(h, Pick(World.PoemsSetBy(World.CourtSeatedAt(World.LocationOf(h))), _poemPick)) is null));
            _hudView.RegisterAction(Loc.T("진중 놀이"), "morale", Loc.T("쉬는 군사의 놀이를 고르고 사기와 피로에 미칠 효과를 본다"), ShowCampGames, MenuGroup.War,
                available: () => WithHero(h => World.ArmyLedBy(h.Id) is { } army && World.CampGamesFor(army).Any(g => World.CampGameObstacle(h, g) is null)));
            _hudView.RegisterAction(Loc.T("의병 부르기"), "men", Loc.F("은혜를 입은 고을에서 의병을 부른다 (궁정이 싸우는 중, 은혜 {0} 이상, 자원병과 사기가 오르고 은혜는 절반이 된다)", CampaignWorld.VolunteerGratitude), CallVolunteersNow, MenuGroup.War,
                available: () => InTown(h => World.VolunteerObstacle(h) is null));
            _hudView.RegisterAction(Loc.T("선행"), "heart", Loc.F("이 고을에서 베풀 수 있는 선행과 고을의 은혜를 보고 고를 선행을 바꾼다 (한 고을에 {0}일에 한 번)", CampaignWorld.KindnessEvery), ShowKindnesses, MenuGroup.Life,
                available: () => InTown(h => World.KindnessesAt(World.LocationOf(h)).Count > 0));
            _hudView.RegisterAction(Loc.T("베풀기"), "sprout", Loc.T("고른 선행을 베풀어 고을의 은혜를 쌓는다 (은혜가 쌓인 고을은 전쟁 때 의병을 보낸다)"), DoKindnessNow, MenuGroup.Life,
                available: () => InTown(h => World.KindnessObstacle(h, Pick(World.KindnessesAt(World.LocationOf(h)), _kindnessPick)) is null));
            _hudView.RegisterAction(Loc.T("전리품 나누기"), "silver", Loc.T("풍습마다 장수와 병사의 몫, 사기와 피로에 주는 영향을 살펴봅니다."), ShowSpoils, MenuGroup.War,
                available: () => WithHero(h => World.ArmyLedBy(h.Id) is { } army && _run.CanShareArmySpoils(army)));
            _hudView.RegisterAction(Loc.T("싸움터 위령비"), "pagoda", Loc.T("이곳의 전몰자를 기릴 위령제를 살펴봅니다."), OpenBattlefieldMemorial, MenuGroup.War,
                available: () => WithHero(h => h.TravelTo < 0 && World.HauntOf(World.LocationOf(h)) is not null));
            _hudView.RegisterAction(Loc.T("격문"), "scroll", Loc.F("싸움 중인 궁정의 장수가 읽을 수 있는 격문과 사기, 자원병 효과를 보고 읽을 격문을 바꾼다 ({0}일에 한 번)", CampaignWorld.ProclaimEvery), ShowProclamations, MenuGroup.War,
                available: () => WithHero(h => World.ArmyLedBy(h.Id) is { } army && World.ProclamationsFor(army).Count > 0));
            _hudView.RegisterAction(Loc.T("격문 읽기"), "bell", Loc.T("고른 격문을 군사 앞에서 읽고 고을에 외치게 한다 (행군 중에도, 사기가 오르고 우리 고을이면 자원병이 모인다)"), ProclaimNow, MenuGroup.War,
                available: () => WithHero(h => World.ArmyLedBy(h.Id) is { } army && World.ProclaimObstacle(h, Pick(World.ProclamationsFor(army), _proclamationPick)) is null));
            _hudView.RegisterAction(Loc.T("투계판"), "lantern", Loc.F("내 싸움닭과 이 고을 투계판의 장날({0}일마다), 파는 닭을 본다", CampaignWorld.CockpitEvery), ShowCockpit, MenuGroup.Life,
                available: () => InTown(h => World.FowlsAt(World.LocationOf(h)).Count > 0));
            _hudView.RegisterAction(Loc.T("싸움닭 사기"), "silver", Loc.F("이 고을에서 파는 싸움닭 가운데 살 수 있는 가장 좋은 닭을 산다 (많아야 {0}마리)", CampaignWorld.MaxRoosters), BuyRoosterHere, MenuGroup.Life,
                available: () => InTown(h => World.BuyRoosterObstacle(h, -1) is null));
            _hudView.RegisterAction(Loc.T("닭 먹이기"), "sprout", Loc.F("싸움닭들에게 모이를 먹여 힘을 기른다 (한 마리에 은 {0}, {1}일에 한 번)", CampaignWorld.RoosterFeedCost, CampaignWorld.RoosterFeedEvery), FeedRoostersNow, MenuGroup.Life,
                available: () => WithHero(h => World.RoostersOf(h.Id).Any(b => World.FeedRoosterObstacle(h, b.Id) is null)));
            _hudView.RegisterAction(Loc.T("닭 짝짓기"), "sprout", Loc.F("{0}번 넘게 이긴 싸움닭 두 마리를 짝지어 병아리를 깐다 (더 센 혈통을 잇고, 이긴 닭의 대가 쌓일수록 한계 힘이 오른다)", CampaignWorld.BreedWins - 1), BreedRoostersNow, MenuGroup.Life,
                available: () => WithHero(h => World.RoostersOf(h.Id).Any(a => World.RoostersOf(h.Id).Any(b => b.Id > a.Id && World.BreedRoostersObstacle(h, a.Id, b.Id) is null))));
            _hudView.RegisterAction(Loc.T("투계 내기"), "star", Loc.T("장날에 가장 센 싸움닭을 판의 우두머리 닭과 붙이고 은 20을 건다 (지면 닭이 다치거나 죽는다)"), FightRoosterHere, MenuGroup.Life,
                available: () => InTown(h => World.RoostersOf(h.Id).Any(b => World.FightRoosterObstacle(h, b.Id, 20) is null)));
            _hudView.RegisterAction(Loc.T("씨름판"), "men", Loc.F("이 고을 씨름판의 장사와 다음 장날({0}일마다)을 본다", CampaignWorld.CockpitEvery), ShowWrestlingRing, MenuGroup.Life,
                available: () => InTown(h => World.ChampionOf(World.LocationOf(h)) >= 0));
            _hudView.RegisterAction(Loc.T("씨름 하기"), "sword", Loc.T("장날 씨름판에서 고을 장사와 세 판 겨룬다 (무력, 이기면 황소와 명성, 이끄는 군의 사기가 오른다)"), WrestleHere, MenuGroup.Life,
                available: () => InTown(h => World.WrestleObstacle(h) is null));
            _hudView.RegisterAction(Loc.T("경주 내기"), "lantern", Loc.T("도읍의 다음 말 경주에 나설 말과 배당을 보고, 누를 때마다 걸 말을 바꾼다"), ShowRaceBet, MenuGroup.Life,
                available: () => InTown(h => World.SeatCourtOf(h) >= 0 || World.RaceBetOf(h.Id) is not null));
            _hudView.RegisterAction(Loc.T("내기 걸기"), "silver", Loc.T("고른 말에 은 20을 건다"), PlaceRaceBet, MenuGroup.Life,
                available: () => InTown(h => World.RaceBetObstacle(h, _raceBetRunner, RaceBetStake) is null));
            _hudView.RegisterAction(Loc.T("마구간"), "map", Loc.T("내 말들과 타는 말, 다음 경주를 본다"), ShowStable, MenuGroup.Travel);
            _hudView.RegisterAction(Loc.T("말 사기"), "silver", Loc.T("이 고을 말 시장에서 살 수 있는 가장 좋은 말을 산다 (수말이 없으면 수말, 있으면 암말)"), BuyHorseHere, MenuGroup.Travel,
                available: () => InTown(h => World.BestBreedFor(h) is >= 0 and var breed && World.HorseBuyObstacle(h, breed) is null));
            _hudView.RegisterAction(Loc.T("말 짝짓기"), "sprout", Loc.T("가장 좋은 수말과 암말을 짝지어 망아지를 기다린다"), BreedHorsesNow, MenuGroup.Travel,
                available: () => WithHero(h => World.BreedObstacle(h) is null));
            _hudView.RegisterAction(Loc.T("보물 지도"), "map", Loc.T("모은 보물 지도 조각과, 다 모은 지도가 가리키는 자리를 본다 (도적 떼를 흩으면 조각을 얻는다)"), ShowTreasureMaps, MenuGroup.Travel,
                available: () => WithHero(h => World.MapsOf(h.Id).Count > 0));
            _hudView.RegisterAction(Loc.T("지도 조각 사기"), "silver", Loc.F("고을 장돌뱅이에게서 이 땅의 보물 지도 조각을 산다 (은 {0}, {1}일에 한 번)", CampaignWorld.MapPieceFee, CampaignWorld.MapPieceEvery), BuyMapPiece, MenuGroup.Travel,
                available: () => InTown(h => World.MapPieceObstacle(h) is null));
            _hudView.RegisterAction(Loc.T("보물 파기"), "sprout", Loc.T("다 모은 지도가 가리키는 자리에 서 있으면 보물을 캐낸다"), DigTreasureHere, MenuGroup.Travel,
                available: () => WithHero(h => World.MapsOf(h.Id).Any(m => World.TreasureIndexOf(m.Treasure) is >= 0 and var i && World.DigObstacle(h, i) is null)));
        }

        _hudView.RegisterAction(Loc.T("군량과 휴식"), "food", Loc.T("군량과 피로를 확인하고 부대를 쉬게 한다"), OpenSupplyLine, MenuGroup.War,
                available: () => World.ArmyById(ArmyInView()) is { } army && _run.CanReadArmySupplyLine(army));
        _hudView.RegisterAction(Loc.T("퍼지는 전설"), "scroll", Loc.T("내 전설이 얼마나 퍼졌는지, 땅에 널리 도는 전설을 보고, 은을 내 새 전설을 짓게 한다"), ToggleLegends, _run.HeroMode ? MenuGroup.Talk : MenuGroup.Realm);

        _hudView.FightPressed += () => OpenWaitingBattle();
        _hudView.DefensiveFightPressed += () => OpenWaitingBattle(defensiveOpening: true);
        _hudView.AutoPressed += ChooseAutoBattle;
        _hudView.TechniquePressed += OpenTechniqueDeployment;
        _hudView.PledgeChosen += kind =>
        {
            if (_run is not { AwaitingBattle: { } battle, AutoResolvingBattle: null } run)
                return;

            run.ChoosePledge(battle, kind);
            _confirmAutoBattle = null;
            int armyId = CampaignHandoff.PlayerArmyIsB(run, battle) ? battle.ArmyB : battle.ArmyA;
            UpdateWaitingPledge(run, battle, run.World.ArmyById(armyId));
            UpdatePrompt();
        };
        _hudView.CancelAutoPressed += () =>
        {
            _confirmAutoBattle = null;
            UpdatePrompt();
        };
        _court = new CourtPanel();
        _court.MissionRoadRequested += (run, mission) =>
        {
            if (run == _run && _peoplePanel?.OpenMissionRoad(run, mission) == true)
                _court.Close();
        };
        layer.AddChild(_court);
        _realm = new RealmPanel();
        layer.AddChild(_realm);
        CreateCouncil(layer);
        CreateFaith(layer);
        CreateCulture(layer);
        CreateGoals(layer);
        CreateDojos(layer);
        CreateBooks(layer);
        _city = new CityPanel();
        layer.AddChild(_city);
        _manorView = new ManorView();
        _manorView.ConsignmentCityRequested += OpenConsignmentCity;
        layer.AddChild(_manorView);
        _town = new TownPanel();
        _town.TrainingRoadRequested += (region, activity, purpose, technique) => _run is { } run
            && _peoplePanel?.OpenRoadDestination(run, region, reason: purpose, trainingActivity: activity, trainingTechnique: technique) == true;
        _town.TrainingDojoRequested += (school, technique) => OpenDojos(preferred: null, school: school, technique: technique);
        layer.AddChild(_town);
        if (_run.HeroMode)
        {
            _heroScreen = new HeroScreen
            {
                CanUseMapShortcut = id => _run is { AwaitingBattle: null } && CommandApplies(id),
            };
            _heroScreen.MapShortcutChosen += ChooseMapCommand;
            _heroScreen.TechniqueChosen += () => OpenTownRecords(technique: true);
            layer.AddChild(_heroScreen);
            _heroScreen.MonthSent += () =>
            {
                // The month goes by quickly; a battle, a scene of the town life or the next month stops it again.
                _run.Time.SetLevel(Math.Max(_run.Time.Level, 3));
                _run.Note(Loc.F("{0}의 일과를 시작한다", _run.MonthName(World.Tick)));
                EnterHubTown();
            };
        }
        _encounterCard = new EncounterDialog();
        layer.AddChild(_encounterCard);
        BuildActionMenu(layer);
        BuildCommandBar(layer);
        BuildStory(layer);
        BuildEventWindow(layer);
    }

    private void OpenTownRecords(bool technique = false)
    {
        if (_town is null || _run is not { } run || !CommandApplies("hero.market"))
            return;
        Action? resumePlan = null;
        if (technique)
        {
            if (_heroScreen is not { Visible: true } sheet || run.AwaitingBattle is not null
                || run.Hero is not { } hero || run.World.GeneralTrainingOf(hero) is null)
                return;

            bool newMonth = sheet.NewMonth;
            run.Time.Pause();
            sheet.Close();
            resumePlan = () =>
            {
                if (_run == run && run.Hero == hero && run.AwaitingBattle is null && !CampaignOverlayOpen)
                    OpenHeroScreen(newMonth);
            };
        }

        _court?.Close();
        _realm?.Close();
        _city?.Close();
        if (resumePlan is not null)
            _town.OpenGeneralTechnique(run, resumePlan);
        else
            _town.Open(run);
        _encounterCard?.Recall(run);
        GameAudio.Play("bookOpen", -8f, 100);
    }

    private (bool Exploring, bool Street) _commandPlace;

    private void UpdateHud(bool exploring)
    {
        // A shortcut can take us through a gate with a flyout still open.
        // Never leave the new place's actions under the old pointer.
        var place = (exploring, _townView is { Active: true });
        if (_commandPlace != place)
        {
            _commandPlace = place;
            _hudView?.CloseMenu();
        }
        CampaignRun run = _run!;
        Character? face = run.HeroMode ? run.Hero : World.RulerOf(run.PlayerFaction);
        int faction = run.ViewFaction;
        var portrait = (faction, face?.Id ?? -1);
        if (_hudPortrait != portrait && (run.HeroMode ? face is not null : faction >= 0 && faction < World.Factions.Count))
        {
            _hudPortrait = portrait;
            ContentId culture = run.HeroMode ? face!.Culture : World.Factions[faction].Culture;
            Color accent = _factionColor.TryGetValue(faction, out Color c) ? c : HeroColor;
            _hudView!.Portrait(PortraitArt.ForCharacter(World, face, run.HeroId, 64) ?? PortraitArt.General(culture, 64), accent);
        }

        string standing = run.HeroMode ? HeroStanding(run) : RealmStanding(run);
        if (TouchDeck.Portrait) PhoneStatus = standing;
        _hudView!.Tally("purse", Purse(run));
        _hudView.Chip("standing", run.HeroMode ? "star" : "crown", standing);
        _hudView.Chip("realm", "lantern", run.RealmChip(), "chip");
        _hudView.Chip("zoom", "map", _zoom > 1.01f ? Loc.F("확대 {0:0.0}×", _zoom) : string.Empty);
        _hudView.Chip("winner", "crown", run.LineEnded ? Loc.T("이야기가 끝났다 — 뒤를 이을 사람이 없다") : run.Winner >= 0 ? Loc.F("{0} 천하통일", run.FactionName(run.Winner)) : World.Victor >= 0 ? $"{run.FactionName(World.Victor)} {CampaignRun.VictoryName(World.VictoryKind)}" : string.Empty, "chip_gold");

        bool showMapCommands = !exploring && !CampaignOverlayOpen && run.AwaitingBattle is null;
        _hudView.PresentMapCommands(showMapCommands, showMapCommands && CommandApplies("map.next_army"),
            showMapCommands && CommandApplies("map.march_target"), _pickingMarchArmy >= 0);
        if (!exploring)
        {
            UpdateMapInfo(run);
        }

        UpdateNextUp();
        UpdateSailingJourney();
        UpdateMarchCard();
        _hudView.Chronicle(run.Chronicle, run.DayOf, DebugHud ? $"hash {(uint)(run.LastHash >> 32):x8}" : string.Empty);
    }

    private string RealmStanding(CampaignRun run)
    {
        int owned = 0;
        for (int r = 0; r < World.RegionCount; r++)
        {
            if (World.Regions[r].Owner == run.PlayerFaction)
            {
                owned++;
            }
        }

        return Loc.F("{0}, 영토 {1}/{2}", run.FactionName(run.PlayerFaction), owned, World.LandRegions.Count);
    }

    private void UpdateMapInfo(CampaignRun run)
    {
        var info = new StringBuilder();
        var stats = new List<(string Icon, string Value)>();
        string title;
        string subtitle;
        Army? army = _selectedArmy >= 0 ? World.ArmyById(_selectedArmy) : null;
        Character? traveller = army is null && run.Hero is { IsAlive: true, Army: < 0, TravelTo: >= 0 } hero ? hero : null;
        bool localActions = false;
        int regionSubject = -1;
        if (traveller is not null)
        {
            string? shore = TimeText.ShoreStatus(World, traveller);
            bool afloat = shore is null && World.IsAfloat(traveller);
            title = shore ?? (afloat ? Loc.T("항해 중") : Loc.T("길 위"));
            subtitle = $"{run.RegionName(World.LocationOf(traveller))} → {run.RegionName(traveller.TravelTo)}";
            info.Append(afloat ? TimeText.Sailing(World, traveller) : Loc.F("{0}시간 남음", World.TravelHoursLeft(traveller)));
            if (shore != null && !run.Autoplay && run.AutoResolvingBattle == null && World.CanTakeTideStones(traveller))
                info.Append(Loc.IsEnglish ? "\nB  Take the high path" : "\nB  돌길로 걷기");
        }
        else if (army is not null)
        {
            string where = army.Node >= 0
                ? run.RegionName(army.Node)
                : $"{run.RegionName(army.EdgeFrom)} → {run.RegionName(army.EdgeTo)}";
            title = run.ArmyLabel(army.Id);
            subtitle = $"{StateName(army.State)}, {where}";
            stats.Add(("men", $"{army.Strength}/{army.FullStrength}"));
            stats.Add(("food", Loc.F("{0}일", army.Food.FloorToInt())));
            stats.Add(("morale", Loc.F("사기 {0}", army.Morale.FloorToInt())));
            stats.Add(("fatigue", Loc.F("피로 {0}", army.Fatigue.FloorToInt())));
            if (army.Faction >= 0 && army.Node >= 0 && World.Regions[army.Node].CapturingFaction == army.Faction
                && World.WallsOf(army.Node) >= CampaignBattles.TownSiegeWalls)
            {
                var kit = CampaignBattles.KitFor(World, army.Node, army.Id);
                info.Append(Loc.F("충차 {0}, 공성탑 {1}, 사다리 {2}", kit.Rams, kit.Towers, kit.Ladders)).Append('\n');
            }

            info.Append(SpiritLine(World.SpiritOf(army, -1, army.Node))).Append('\n');
            if (army.Pursuing >= 0)
            {
                info.Append(Loc.T("추격: ")).Append(run.ArmyName(army.Pursuing)).Append('\n');
            }

            if (army.Raiding)
            {
                info.Append(Loc.T("약탈 중")).Append('\n');
            }

            if (army.Plundered > 0)
            {
                info.Append(Loc.F("장터에서 털어 온 은 {0}", army.Plundered)).Append('\n');
            }

            if (army.Faction >= 0 && !army.Outlaw && army.Node >= 0 && army.State == ArmyState.Idle && World.Regions[army.Node].Owner != army.Faction && World.SupplyDepotOf(army) is { } depot)
            {
                info.Append(Loc.F("보급선: {0} 장터에서 군량을 사 나른다", run.RegionName(depot.Region))).Append('\n');
            }

            info.Append(Loc.F("전투 {0}승 {1}패", army.Victories, army.Battles - army.Victories)).Append('\n');
            foreach (ArmySquad squad in army.Squads)
            {
                info.Append(_content!.GetUnit(squad.Unit).Names.Local()).Append("  ").Append(squad.Count);
                if (squad.Veterans > 0)
                {
                    info.Append(Loc.F(" (노련병 {0})", squad.Veterans));
                }

                if (squad.Mercenary)
                {
                    info.Append(Loc.T(" (용병)"));
                }

                info.Append('\n');
            }
        }
        else
        {
            int here = run.Hero is { IsAlive: true, TravelTo: < 0 } resident ? World.LocationOf(resident) : -1;
            int region = _hoverRegion >= 0 && MapKnowsRegion(_hoverRegion) ? _hoverRegion : here;
            if (region < 0 && !run.HeroMode)
            {
                region = World.CapitalOf(run.ViewFaction);
            }

            if (region >= 0)
            {
                regionSubject = region;
                (title, subtitle) = MapRegionInfo(run, region, region == here, stats, info);
                localActions = region == here && !World.IsSea(region) && run.AwaitingBattle is null;
            }
            else
            {
                title = Loc.T("지도");
                subtitle = string.Empty;
            }
        }

        string? follow = army is { IsAlive: true } && run.AwaitingBattle is null && run.Commands(army)
            ? (army.Id == _followedArmy ? Loc.T("따라가기 해제") : Loc.T("부대 따라가기"))
            : null;
        var subject = (Army: army?.Id ?? -1, Traveller: traveller?.Id ?? -1, Region: regionSubject);
        bool supply = army is not null && run.AwaitingBattle is null && run.AutoResolvingBattle is null && run.CanReadArmySupplyLine(army);
        bool withdraw = army is not null && !CampaignOverlayOpen && !ExploringLocally && run.CanWithdrawArmyOrders(army);
        string body = info.ToString().TrimEnd();
        if (TouchDeck.Portrait) RememberPhoneRegion(title, subtitle, stats, body);
        _hudView!.Info(title, subtitle, stats, body, subject, localActions, follow, supply, withdraw, run.HeroInCustody);
    }

    private (string Name, string Subtitle) MapRegionInfo(CampaignRun run, int region, bool resident,
        List<(string Icon, string Value)> stats, StringBuilder info)
    {
        string name = run.RegionName(region);
        if (World.IsSea(region))
        {
            return (name, Loc.T("바다"));
        }

        Region data = World.RegionData(region);
        RegionState state = World.Regions[region];
        string location = resident ? Loc.T("머무는 고을") : TerrainName(data.Terrain);
        stats.Add(("food", $"{state.Food}/{data.Food}"));
        stats.Add(("men", Loc.F("징집 {0}", state.Recruits)));
        stats.Add(("castle", Loc.F("성벽 {0}", World.WallsOf(region))));
        if (World.IsSeat(region))
        {
            stats.Add(("crown", Loc.T("수도")));
        }

        if (state.CapturingFaction >= 0)
        {
            info.Append(Loc.F("{0} 점령 중 {1}%", run.FactionName(state.CapturingFaction),
                state.CaptureTicks * 100 / World.CaptureTicksRequired(region)));
        }

        string market = MapMarketBrief(run, region);
        if (market.Length > 0)
        {
            if (info.Length > 0)
            {
                info.AppendLine();
            }
            info.Append(market);
        }

        return (name, resident ? location : $"{location}, {run.FactionName(state.Owner)}");
    }

    /// <summary>
    /// The painted resource chip at the head of the top bar: the hero's silver, renown and needs, or the realm's
    /// treasury, daily balance, order, authority and the ruling house's prestige.
    /// </summary>
    private List<(string Icon, string Value, string Tip)> Purse(CampaignRun run)
    {
        var items = new List<(string Icon, string Value, string Tip)>();
        if (run.HeroMode)
        {
            if (run.Hero is not { } hero)
            {
                return items;
            }

            items.Add(("silver", hero.Silver.ToString(CultureInfo.InvariantCulture), Loc.T("은, 품삯, 장사, 의뢰로 벌고 밥값, 숙박, 장비에 쓴다")));
            items.Add(("renown", hero.Fame.ToString(CultureInfo.InvariantCulture), Terms.Annotate(Loc.T("명망"), "명망")));
            if (World.DailyOf(hero.Id) is { } daily && World.FeelsNeeds(hero))
            {
                items.Add(("food", daily.Hunger.ToString(CultureInfo.InvariantCulture), Loc.T("허기, 높을수록 배가 고프다. 주막이나 길양식으로 채운다")));
                items.Add(("rest", daily.Fatigue.ToString(CultureInfo.InvariantCulture), Loc.T("피로, 높을수록 지친다. 잠을 자면 풀린다")));
                if (daily.Rations > 0)
                {
                    items.Add(("rations", daily.Rations.ToString(CultureInfo.InvariantCulture), Loc.T("길양식, 들에서 먹을 수 있는 끼니")));
                }
            }

            return items;
        }

        int f = run.ViewFaction;
        if (f < 0 || f >= World.Factions.Count || World.RegionsHeld(f) == 0)
        {
            return items;
        }

        Faction faction = World.Factions[f];
        FactionRealm realm = World.RealmOfFaction(f);
        int balance = realm.LastIncome - realm.LastUpkeep - realm.LastWages;
        items.Add(("silver", faction.Silver.ToString(CultureInfo.InvariantCulture), TreasuryTip(faction.Silver, balance)));
        items.Add(("tax", (balance >= 0 ? "+" : string.Empty) + balance.ToString(CultureInfo.InvariantCulture), BalanceTip(f, realm)));
        items.Add(("order", World.AverageOrder(f).ToString(CultureInfo.InvariantCulture), OrderTip(f)));
        items.Add(("authority", World.StateOf(f).Authority.ToString(CultureInfo.InvariantCulture), AuthorityTip(f)));
        if (World.CharacterById(faction.Ruler) is { } ruler && World.HouseOf(ruler) is { } house)
        {
            items.Add(("prestige", house.Prestige.ToString(CultureInfo.InvariantCulture), PrestigeTip(house)));
        }

        return items;
    }

    /// <summary>The hero's line on the HUD: name and what they are doing with their life right now.</summary>
    private string HeroStanding(CampaignRun run)
    {
        Character? hero = run.Hero;
        if (hero is null)
        {
            return Loc.T("영웅 없음");
        }

        var text = new StringBuilder();
        text.Append(hero.Shown()).Append(", ");
        int at = World.LocationOf(hero);
        string where = at >= 0 ? run.RegionName(at) : Loc.T("길 위");
        switch (hero.Post)
        {
            case CharacterPost.Drifter:
                if (TimeText.ShoreStatus(World, hero) is { } crossing)
                    text.Append(crossing).Append(", ").Append(where);
                else if (hero.TravelTo < 0 && at >= 0 && World.IsSea(at))
                    text.Append(World.SeaRestUntil(hero) is not null ? Loc.T("선상 휴식 중") : Loc.T("정박 중"))
                        .Append(", ").Append(where);
                else
                    text.Append(World.IsAfloat(hero) ? Loc.F("항해 중, {0}", where) : Loc.F("유랑 중, {0}", where));
                if (hero.TravelTo >= 0)
                {
                    text.Append(" → ").Append(run.RegionName(hero.TravelTo)).Append(" (").Append(World.TravelHoursLeft(hero)).Append(Loc.T("시간)"));
                }

                break;
            case CharacterPost.Captain:
                Army? band = World.ArmyById(hero.Army);
                text.Append(Loc.F("부대장 {0}명 (급료 {1}/일)", band?.Strength ?? 0, band is null ? 0 : CampaignWorld.WagesOf(band)));
                if (band is { Employer: >= 0 })
                {
                    text.Append(", ").Append(Loc.F("{0} 의뢰 {1}일 남음", run.FactionName(band.Employer), Math.Max(0, band.ContractUntil - World.Day)));
                }

                break;
            case CharacterPost.Chief:
                Army? gang = World.ArmyById(hero.Army);
                text.Append(Loc.T("도적 두목 ")).Append(gang?.Strength ?? 0).Append(Loc.T("명, 노획 ")).Append(gang?.Loot ?? 0)
                    .Append(Loc.T(", 현상금 ")).Append(gang is null ? 0 : World.BountyOf(gang)).Append(Loc.T(", 사면금 ")).Append(CampaignWorld.PardonFee(hero));
                break;
            case CharacterPost.Prisoner:
                text.Append(Loc.F("{0}의 포로", run.FactionName(hero.HeldBy)));
                break;
            default:
                text.Append(run.FactionName(hero.Faction)).Append(' ').Append(PeopleText.Post(hero.Post));
                break;
        }

        if (World.DailyOf(hero.Id) is { } daily && World.FeelsNeeds(hero))
        {
            text.Append(World.IsAsleep(hero) ? Loc.T(", 잠듦") : string.Empty);
        }

        // The needs freeze on the march, so the strength the hero rode out with is shown wherever they are, army or not.
        if (World.ConditionPercent(hero) < 100)
        {
            text.Append(Loc.F(", 싸울 힘 {0}%", World.ConditionPercent(hero)));
        }

        if (hero.Spouse >= 0)
        {
            text.Append(Loc.T(", 배우자 ")).Append(run.PersonName(hero.Spouse));
        }

        if (hero.Children > 0)
        {
            text.Append(Loc.T(", 자녀 ")).Append(hero.Children);
        }

        int company = World.CompanionCount(hero.Id);
        if (company > 0)
        {
            text.Append(Loc.T(", 길벗 ")).Append(company).Append('/').Append(CampaignWorld.CompanionSlots(hero));
        }

        if (run.HeroPendingEvent() is not null)
        {
            text.Append(Loc.T(", ⚑ 사건 (C)"));
        }

        if (hero.Faction >= 0 && hero.Post is not (CharacterPost.Ruler or CharacterPost.Prisoner))
        {
            text.Append(", ").Append(run.RankTitle(hero)).Append(Loc.T(", 공적 ")).Append(hero.Merit);
            if (hero.Rank < Character.MaxRank)
            {
                text.Append('/').Append(Character.RankMerit[hero.Rank + 1]);
            }
        }

        if (hero.Fief >= 0)
        {
            text.Append(Loc.T(", 봉토 ")).Append(run.RegionName(hero.Fief));
        }

        Mission? errand = World.MissionOf(hero.Id);
        if (errand is not null)
        {
            text.Append(Loc.T(", 임무 ")).Append(PeopleText.MissionName(errand.Kind)).Append(' ').Append(run.MissionTarget(errand)).Append(" (D-").Append(Math.Max(0, errand.DueDay - World.Day)).Append(')');
        }

        return text.ToString();
    }

    /// <summary>B: the hero gathers up to <paramref name="wanted"/> of the cheapest foot the land offers, as far as the purse and the recruits allow.</summary>
    private void RaiseBand(int wanted)
    {
        CampaignRun run = _run!;
        Character? hero = run.Hero;
        if (hero is null)
        {
            return;
        }

        int at = World.LocationOf(hero);
        if (at < 0 || hero.Post is not (CharacterPost.Drifter or CharacterPost.Captain))
        {
            run.Note(Loc.T("길 위의 떠돌이나 쉬고 있는 부대장만 사람을 모을 수 있다"));
            return;
        }

        UnitType? unit = CheapestFoot(World.RecruitsOf(at));
        if (unit is null)
        {
            run.Note(Loc.T("이 땅에는 따라나설 병종이 없다"));
            return;
        }

        int price = CampaignWorld.RecruitPrice(unit);
        int count = Math.Min(wanted, Math.Min(World.Regions[at].Recruits, hero.Silver / price));
        if (count <= 0)
        {
            run.Note(World.Regions[at].Recruits <= 0 ? Loc.F("{0}에는 모을 사람이 없다", run.RegionName(at)) : Loc.F("은이 모자란다 (한 사람에 은 {0})", price));
            return;
        }

        string? obstacle = World.RaiseObstacle(hero, unit.Id, count);
        if (obstacle is not null)
        {
            run.Note(obstacle switch
            {
                "hostile" => Loc.T("이 땅의 주인과 싸우는 중이라 아무도 따라나서지 않는다"),
                "recruits" => Loc.T("모을 사람이 모자란다"),
                "silver" => Loc.T("은이 모자란다"),
                "unit" => Loc.T("이 땅의 사람들은 그 병종으로 서지 않는다"),
                _ => Loc.T("지금은 사람을 모을 수 없다"),
            });
            return;
        }

        run.RaiseBand(unit.Id, count);
    }

    /// <summary>K: the hero's band takes the local court's contract, or walks out of the one it holds.</summary>
    private void ToggleContract()
    {
        CampaignRun run = _run!;
        Character? hero = run.Hero;
        if (hero is null || hero.Post != CharacterPost.Captain)
        {
            run.Note(Loc.T("의뢰는 부대를 이끄는 부대장만 받을 수 있다 (B로 사람을 모으자)"));
            return;
        }

        Army? band = World.ArmyById(hero.Army);
        if (band is { Employer: >= 0 })
        {
            run.Note(Loc.F("{0}의 의뢰를 접는다", run.FactionName(band.Employer)));
            run.Contract(-1);
            return;
        }

        int at = World.LocationOf(hero);
        int owner = at >= 0 ? World.Regions[at].Owner : -1;
        if (owner < 0)
        {
            run.Note(Loc.T("의뢰를 맡길 궁정이 없는 땅이다"));
            return;
        }

        string name = run.FactionName(owner);
        string? obstacle = World.ContractObstacle(owner, hero);
        if (obstacle is not null)
        {
            run.Note(obstacle switch
            {
                "band" => Loc.T("부대가 한 곳에 쉬고 있을 때만 의뢰를 맺는다"),
                "bound" => Loc.T("이미 의뢰를 맡고 있다"),
                "place" => Loc.F("{0}의 땅이나 군대 곁에서만 의뢰를 맺을 수 있다", name),
                "peace" => Loc.F("{0} 지금 싸우는 상대가 없다", PeopleText.Topic(name)),
                "small" => Loc.T("부대가 열 명은 되어야 의뢰를 준다"),
                _ => Loc.F("{0}의 금고가 비어 급료를 줄 수 없다", name),
            });
            return;
        }

        run.Contract(owner);
    }

    /// <summary>J: the hero swears to the court whose land they stand in; a chief buys its pardon first.</summary>
    private void EnterService()
    {
        CampaignRun run = _run!;
        Character? hero = run.Hero;
        if (hero is null)
        {
            return;
        }

        if (hero.Post is not (CharacterPost.Drifter or CharacterPost.Captain or CharacterPost.Chief))
        {
            run.Note(Loc.T("이미 궁정에 몸을 담고 있다 (L로 떠날 수 있다)"));
            return;
        }

        int at = World.LocationOf(hero);
        int owner = at >= 0 ? World.Regions[at].Owner : -1;
        if (owner < 0)
        {
            run.Note(Loc.T("섬길 궁정이 없는 땅이다"));
            return;
        }

        string name = run.FactionName(owner);
        string? obstacle = World.ServiceObstacle(hero, owner);
        if (obstacle is not null)
        {
            run.Note(obstacle switch
            {
                "ruler" => Loc.F("{0}에는 맹세를 받을 군주가 없다", name),
                "battle" => Loc.T("싸움이 끝난 뒤에 하자"),
                "silver" => Loc.F("사면금으로 은 {0}이 필요하다 (지금 {1})", CampaignWorld.PardonFee(hero), hero.Silver),
                "place" => Loc.F("{0}의 땅이나 군대 곁에서만 맹세할 수 있다", name),
                _ => Loc.T("지금은 입조할 수 없다"),
            });
            return;
        }

        if (hero.Post == CharacterPost.Chief)
        {
            run.Note(Loc.F("은 {0}을 내고 {1}의 사면을 받는다, 패거리는 {2}의 군대가 된다", CampaignWorld.PardonFee(hero), name, name));
        }

        run.EnterService(owner);
    }

    /// <summary>--hero-quests: the court that owns the land the hero stands in posts one quest of each kind it can, for screenshots of the board.</summary>
    private void PostQuestsHere()
    {
        Character? hero = _run!.Hero;
        int at = hero is null ? -1 : World.LocationOf(hero);
        int board = at >= 0 ? World.Regions[at].Owner : -1;
        if (board < 0)
        {
            return;
        }

        var posted = new HashSet<QuestKind>();
        foreach (QuestDef def in World.QuestDefs)
        {
            if (posted.Add(def.Kind))
            {
                World.PostQuest(board, def);
            }
        }
    }

    /// <summary>--hero-travel: the hero takes the first open quest of the board they may and rides a region toward it.</summary>
    private void SetOutOnAQuest()
    {
        CampaignRun run = _run!;
        Character? hero = run.Hero;
        int at = hero is null ? -1 : World.LocationOf(hero);
        if (hero is null || at < 0 || !World.MayTravel(hero))
        {
            return;
        }

        int goal = -1;
        foreach (Mission mission in World.Missions)
        {
            if (mission.Public && mission.State == MissionState.Open && mission.Faction == World.Regions[at].Owner && World.TakeObstacle(hero, mission) is null)
            {
                run.TakeMission(hero.Id, mission.Id);
                run.StepOnce();
                goal = mission.Kind == MissionKind.Introduce ? World.CapitalOf(mission.Faction) : mission.Region;
                break;
            }
        }

        // The first region on the shortest road toward the goal, or simply the first neighbour.
        int next = World.LinksOf(at).Count > 0 ? World.LinksOf(at)[0] : -1;
        if (goal >= 0 && goal != at)
        {
            var previous = new Dictionary<int, int> { [at] = at };
            var queue = new Queue<int>();
            queue.Enqueue(at);
            while (queue.Count > 0 && !previous.ContainsKey(goal))
            {
                int here = queue.Dequeue();
                foreach (int link in World.LinksOf(here))
                {
                    if (previous.TryAdd(link, here))
                    {
                        queue.Enqueue(link);
                    }
                }
            }

            if (previous.ContainsKey(goal))
            {
                int step = goal;
                while (previous[step] != at)
                {
                    step = previous[step];
                }

                next = step;
            }
        }

        if (next >= 0 && World.TravelObstacle(hero, next) is null)
        {
            run.Travel(next);
            run.StepOnce();
        }
    }

    /// <summary>--hero-companions=N: drifters are brought to the hero, made willing and asked along, one a tick, for screenshots of the company.</summary>
    private void GatherCompany(int wanted)
    {
        CampaignRun run = _run!;
        Character? hero = run.Hero;
        if (hero is null)
        {
            return;
        }

        hero.Fame = Math.Max(hero.Fame, 90);
        hero.Silver += 100 * wanted;
        int at = World.LocationOf(hero);
        var willing = new List<Character>();
        foreach (Character person in World.People)
        {
            if (willing.Count < wanted && person.IsAlive && person.Id != hero.Id && person.Post == CharacterPost.Drifter && person.Spouse < 0 && !World.IsHero(person.Id)
                && person.IsAdultAt(World.Day, World.DaysPerYear))
            {
                willing.Add(person);
            }
        }

        foreach (Character person in willing)
        {
            person.Region = at;
            person.ChangeRelation(hero.Id, 80);
            run.HireCompanion(person.Id);
            run.StepOnce();
        }
    }

    /// <summary>--hero-sworn: regard is deepened both ways and the hero swears kinship with their first companion.</summary>
    private void SwearWithFirstCompanion()
    {
        CampaignRun run = _run!;
        Character? hero = run.Hero;
        if (hero is null)
        {
            return;
        }

        foreach (Character person in World.People)
        {
            if (person.IsAlive && person.Post == CharacterPost.Companion && person.Follows == hero.Id)
            {
                hero.ChangeRelation(person.Id, CampaignWorld.SwornRelation);
                person.ChangeRelation(hero.Id, CampaignWorld.SwornRelation);
                run.SwearKinship(person.Id);
                run.StepOnce();
                return;
            }
        }
    }

    /// <summary>--hero-disciple: the first companion is taken as a disciple and taught for a day.</summary>
    private void TeachFirstCompanion()
    {
        CampaignRun run = _run!;
        Character? hero = run.Hero;
        if (hero is null)
        {
            return;
        }

        foreach (Character person in World.People)
        {
            if (person.IsAlive && person.Post == CharacterPost.Companion && person.Follows == hero.Id)
            {
                run.TakeDisciple(person.Id);
                run.StepOnce();
                run.Teach();
                run.StepOnce();
                return;
            }
        }
    }

    /// <summary>--hero-retire: the first companion is named successor and the hero steps back, so the heir carries the story on.</summary>
    private void RetireToFirstCompanion()
    {
        CampaignRun run = _run!;
        Character? hero = run.Hero;
        if (hero is null)
        {
            return;
        }

        foreach (Character person in World.People)
        {
            if (person.IsAlive && person.Post == CharacterPost.Companion && person.Follows == hero.Id)
            {
                run.NameSuccessor(person.Id);
                run.StepOnce();
                run.Retire();
                run.StepOnce();
                return;
            }
        }
    }

    /// <summary>Y: the hero's standing oath and its days, or (with none) the next oath to consider and whether it can be sworn.</summary>
    private void ShowOath(bool next)
    {
        CampaignRun run = _run!;
        Character? hero = run.Hero;
        List<OathDef> oaths = World.Content.Oaths.ToList();
        if (hero is null || oaths.Count == 0)
        {
            return;
        }

        if (World.OathOf(hero.Id) is { } sworn && World.Content.TryGetOath(sworn.Oath, out OathDef? standing))
        {
            string where = standing!.Kind switch
            {
                OathKind.Pilgrimage => Loc.F(", 순례지 {0}", run.RegionName(sworn.Target)),
                OathKind.ReliefDelivery when World.MissionById(sworn.Target) is { } relief =>
                    Loc.F(", {0}까지 구호, 보수 은 {1}을 기부", run.RegionName(relief.Region), relief.RewardSilver),
                _ => string.Empty,
            };
            run.Note(Loc.F("서약 중: {0}, 남은 날 {1}{2}", standing.Names.Local(), Math.Max(0, sworn.Until - World.Day), where));
            return;
        }

        if (next)
        {
            _oathPick = (_oathPick + 1) % oaths.Count;
        }

        OathDef def = oaths[Math.Max(0, _oathPick) % oaths.Count];
        string? obstacle = World.OathObstacle(hero, def);
        string state = obstacle switch
        {
            null => Loc.T("Shift+Y 로 맹세한다"),
            "nemesis" => Loc.T("숙적이 있어야 맹세할 수 있다"),
            "relief" => Loc.T("진행 중인 유상 구호 의뢰가 필요하다"),
            _ => Loc.T("지금은 맹세할 수 없다"),
        };
        int days = def.Days;
        if (def.Kind == OathKind.ReliefDelivery && obstacle is null && World.MissionOf(hero.Id) is { } mission)
        {
            days = Math.Min(days, mission.DueDay - World.Day);
            state += Loc.F(", 보수 은 {0}을 기부해 식량을 최대 {1} 더 보탠다", mission.RewardSilver, def.ReliefGiftFood);
        }

        run.Note(Loc.F("{0} ({1}일): {2}, {3}", def.Names.Local(), days, def.Description?.Local() ?? string.Empty, state));
    }

    /// <summary>Counts the player's own fresh events toward their achievements and announces any just unlocked.</summary>
    private void NoteAchievements(IReadOnlyList<CampaignEvent> fresh)
    {
        CampaignRun run = _run!;
        if (run.Autoplay || _screenshotPath is not null || fresh.Count == 0)
        {
            return;
        }

        foreach (AchievementDef def in Achievements.Observe(World.Content, fresh, run.HeroId, run.ViewFaction))
        {
            run.Note(Loc.F("★ 업적 달성: {0}", def.Names.Local()));
            _menu?.Toast(Loc.F("★ 업적 달성: {0}", def.Names.Local()));
            GameAudio.Play("bookOpen", -4f, 100);
        }
    }

    /// <summary>X: the hero hunts the beast where they stand, or hears where beasts are at large.</summary>
    private CardTactic _cardTactic = CardTactic.Steady;

    private void CycleCardTactic()
    {
        _cardTactic = (CardTactic)(((int)_cardTactic + 1) % 3);
        _run!.Note(Loc.F("패 놀이 작전: {0}", TacticName(_cardTactic)));
    }

    private static string TacticName(CardTactic tactic) => tactic switch
    {
        CardTactic.Bold => Loc.T("과감하게 (센 패부터)"),
        CardTactic.Sly => Loc.T("꾀 있게 (첫 판을 버리고 끝에 몰아서)"),
        _ => Loc.T("차분하게 (가운데 패부터, 끝에 가장 센 패)"),
    };

    private static string HabitName(CardTactic habit) => habit switch
    {
        CardTactic.Bold => Loc.T("센 패부터 내는 버릇"),
        CardTactic.Sly => Loc.T("첫 판을 버리는 버릇"),
        _ => Loc.T("차분히 두는 버릇"),
    };

    /// <summary>The bar's 패 놀이 plays the day's card player at the tavern with the chosen tactic (패 작전 changes it); elsewhere it says why not.</summary>
    /// <summary>The bar's 조각 걸고 패 놀이 plays the day's player for a staked treasure-map piece, or says why not.</summary>
    private void PlayCardsForPiece()
    {
        CampaignRun run = _run!;
        if (run.Hero is not { } hero)
        {
            return;
        }

        switch (World.CardPieceObstacle(hero))
        {
            case "place":
                run.Note(Loc.T("여기에는 패를 잡을 주막이 없다"));
                return;
            case "played":
                run.Note(Loc.T("오늘은 이미 패를 잡았다. 내일 다시 오자"));
                return;
            case "nopiece":
                run.Note(Loc.T("걸 만한 보물 지도 조각이 없다 (다 모은 지도는 걸 수 없다)"));
                return;
            case null:
                break;
            default:
                return;
        }

        CardRivalDef def = World.CardRivalDefs[World.RivalAt(World.LocationOf(hero), World.Day)];
        run.Note(Loc.F("{0}와(과) 지도 조각을 걸고 {1} 패를 놓는다. 내 솜씨 {2}", def.Names.Local(), TacticName(_cardTactic), World.CardEdgeOf(hero)));
        run.PlayCards(_cardTactic, stakePiece: true);
        GameAudio.PlayOneOf("handleCoins", 2, -6f, 100);
    }

    private void PlayOrShowCards()
    {
        CampaignRun run = _run!;
        Character? hero = run.Hero;
        if (hero is null)
        {
            return;
        }

        int rival = World.RivalAt(World.LocationOf(hero), World.Day);
        switch (World.CardObstacle(hero))
        {
            case "place":
                run.Note(Loc.T("여기에는 패를 잡을 주막이 없다"));
                return;
            case "played":
                run.Note(Loc.T("오늘은 이미 패를 잡았다. 내일 다시 오자"));
                return;
            case "silver":
                run.Note(Loc.F("{0}와(과) 놀려면 판돈 은 {1}이(가) 필요하다", World.CardRivalDefs[rival].Names.Local(), World.CardRivalDefs[rival].Stake));
                return;
            case null:
                break;
            default:
                return;
        }

        CardRivalDef def = World.CardRivalDefs[rival];
        run.Note(Loc.F("{0} ({1}, 솜씨 {2}, 판돈 은 {3})와(과) {4} 패를 놓는다. 내 솜씨 {5}", def.Names.Local(), HabitName(def.Habit), def.Skill, def.Stake, TacticName(_cardTactic), World.CardEdgeOf(hero)));
        run.PlayCards(_cardTactic);
        GameAudio.PlayOneOf("handleCoins", 2, -6f, 100);
    }

    /// <summary>The bar's 동료의 사연 helps with the story a companion told (사연 외면 turns away); with no story waiting, says how the company's trust stands.</summary>
    /// <summary>The bar's 점괘 hears a fortune from the town's teller, or tells the one holding and why no reading now.</summary>
    private void AskOrShowFortune()
    {
        CampaignRun run = _run!;
        if (run.Hero is not { } hero)
        {
            return;
        }

        string? why = World.FortuneObstacle(hero);
        if (why is null)
        {
            int index = World.FortuneFor(hero.Id, World.LocationOf(hero), World.Day);
            OmenDef omen = World.OmenDefs[index];
            run.Note(Loc.F("점괘 '{0}': {1}", omen.Names.Local(), omen.Text.Local()));
            run.Note(Loc.F("{0}일 동안, 패 {1:+0;-0;0}, 경주 {2:+0;-0;0}, 사연 {3:+0;-0;0} (은 {4})", omen.Days, omen.CardEdge, omen.Race, omen.Story, CampaignWorld.FortuneFee));
            run.AskFortune();
            return;
        }

        if (World.OmenOf(hero.Id) is { } holding)
        {
            run.Note(Loc.F("지금 점괘 '{0}': {1}일 남음", holding.Names.Local(), World.OmenDaysLeft(hero.Id)));
        }

        run.Note(why switch
        {
            "place" => Loc.T("이 고을에는 점쟁이가 없다"),
            "soon" => Loc.F("점괘는 {0}일에 한 번만 들을 수 있다", CampaignWorld.FortuneEvery),
            "silver" => Loc.F("점값 은 {0}이 모자란다", CampaignWorld.FortuneFee),
            _ => Loc.T("지금은 점괘를 들을 수 없다"),
        });
    }

    /// <summary>The bar's 사냥 소식 lists the next hunts of the courts, soonest first, with their quarry and how hard it is.</summary>
    private void ShowHunts()
    {
        CampaignRun run = _run!;
        var next = new List<(int Day, int Court)>();
        for (int f = 0; f < World.Factions.Count; f++)
        {
            if (World.RulerOf(f) is not null && World.CapitalOf(f) >= 0 && World.NextHuntDay(f, World.Day) is var day and >= 0)
            {
                next.Add((day, f));
            }
        }

        if (next.Count == 0 || World.QuarryDefs.Count == 0)
        {
            run.Note(Loc.T("곧 열리는 사냥이 없다"));
            return;
        }

        next.Sort((a, b) => a.Day != b.Day ? a.Day.CompareTo(b.Day) : a.Court.CompareTo(b.Court));
        foreach ((int day, int court) in next.Take(4))
        {
            int kind = World.QuarryFor(court, day);
            if (kind < 0)
            {
                continue;
            }

            QuarryDef quarry = World.QuarryDefs[kind];
            run.Note(Loc.F("{0}일 뒤 {1}의 {2}: {3} 사냥 (어려움 {4}, 은 {5})", day - World.Day, run.FactionName(court), run.RegionName(World.CapitalOf(court)), quarry.Names.Local(), quarry.Difficulty, quarry.Silver));
        }

        if (run.Hero is { } hero)
        {
            run.Note(Loc.F("내 사냥 솜씨(무력): {0}, 그날의 운 0~{1}", World.EffectiveAbility(hero, Ability.Valour), CampaignWorld.RideOutLuck));
        }
    }

    /// <summary>The bar's 보물 지도 lists the hero's maps, their pieces and, for a whole map, where the treasure lies.</summary>
    private void ShowTreasureMaps()
    {
        CampaignRun run = _run!;
        if (run.Hero is not { } hero)
        {
            return;
        }

        IReadOnlyList<TreasureMap> maps = World.MapsOf(hero.Id);
        if (maps.Count == 0)
        {
            run.Note(Loc.T("가진 보물 지도 조각이 없다"));
            return;
        }

        foreach (TreasureMap map in maps)
        {
            int index = World.TreasureIndexOf(map.Treasure);
            if (index < 0)
            {
                continue;
            }

            TreasureDef def = World.TreasureDefs[index];
            run.Note(World.IsWhole(map)
                ? Loc.F("'{0}' 지도 완성: {1}에 묻혀 있다. {2}", def.Names.Local(), run.RegionName(map.Spot), def.Text.Local())
                : Loc.F("'{0}' 지도 조각 {1}/{2}", def.Names.Local(), map.Pieces, def.Pieces));
        }
    }

    /// <summary>The bar's 지도 조각 사기 buys a piece from the town's peddler, or says why not.</summary>
    private void BuyMapPiece()
    {
        CampaignRun run = _run!;
        if (run.Hero is not { } hero)
        {
            return;
        }

        string? why = World.MapPieceObstacle(hero);
        if (why is null)
        {
            run.BuyMapPiece();
            return;
        }

        run.Note(why switch
        {
            "place" => Loc.T("이 고을에는 지도 장수가 없다"),
            "soon" => Loc.F("지도 조각은 {0}일에 한 번만 살 수 있다", CampaignWorld.MapPieceEvery),
            "full" => Loc.F("이 땅의 지도는 다 모았거나 지도를 이미 {0}장 맞추는 중이다", CampaignWorld.MaxTreasureMaps),
            "silver" => Loc.F("지도 조각 값 은 {0}이 모자란다", CampaignWorld.MapPieceFee),
            _ => Loc.T("지금은 지도 조각을 살 수 없다"),
        });
    }

    /// <summary>The bar's 보물 파기 digs for the first whole map whose spot is where the hero stands.</summary>
    private void DigTreasureHere()
    {
        CampaignRun run = _run!;
        if (run.Hero is not { } hero)
        {
            return;
        }

        foreach (TreasureMap map in World.MapsOf(hero.Id))
        {
            int index = World.TreasureIndexOf(map.Treasure);
            if (index >= 0 && World.DigObstacle(hero, index) is null)
            {
                run.DigTreasure(index);
                return;
            }
        }

        run.Note(Loc.T("여기에는 다 모은 지도가 가리키는 보물이 없다"));
    }

    private int _poemPick = -1;

    /// <summary>The bar's 궁정 시회 shows the court's next gathering and its themes, marks the picked one and moves the pick on.</summary>
    private void ShowPoetry()
    {
        CampaignRun run = _run!;
        if (run.Hero is not { } hero)
        {
            return;
        }

        int court = World.CourtSeatedAt(World.LocationOf(hero));
        if (court < 0)
        {
            run.Note(Loc.T("시회는 궁정이 있는 도읍에서만 열린다"));
            return;
        }

        int wait = World.DaysToPoetry(court, World.Day);
        run.Note(wait == 0 ? Loc.T("오늘 궁정에서 시회가 열린다") : Loc.F("다음 시회까지 {0}일", wait));
        IReadOnlyList<int> themes = World.PoemsSetBy(court);
        if (themes.Count == 0)
        {
            return;
        }

        _poemPick = (_poemPick + 1) % themes.Count;
        for (int i = 0; i < themes.Count; i++)
        {
            PoemDef def = World.PoemDefs[themes[i]];
            string mark = i == _poemPick ? "▶ " : "  ";
            string used = World.PoemOf(hero.Id, def.Id) is { } done ? (done.Won ? Loc.T(", 장원") : Loc.T(", 읊음")) : string.Empty;
            run.Note(Loc.F("{0}{1}, {2}, 어려움 {3}{4}", mark, def.Names.Local(), MoodName(def.Mood), def.Difficulty, used));
        }
    }

    private static string MoodName(string mood) => mood switch
    {
        "war" => Loc.T("출정"),
        "court" => Loc.T("궁정"),
        "nature" => Loc.T("자연"),
        _ => Loc.T("연정"),
    };

    /// <summary>The bar's 시 읊기 recites on the picked theme, or says why not.</summary>
    private void ComposePoemNow()
    {
        CampaignRun run = _run!;
        if (run.Hero is not { } hero)
        {
            return;
        }

        int court = World.CourtSeatedAt(World.LocationOf(hero));
        IReadOnlyList<int> themes = World.PoemsSetBy(court);
        int poem = themes.Count == 0 ? -1 : themes[Math.Clamp(_poemPick, 0, themes.Count - 1)];
        string? why = World.PoemObstacle(hero, poem);
        if (why is null)
        {
            run.Note(World.PoemDefs[poem].Text.Local());
            run.ComposePoem(poem);
            return;
        }

        run.Note(why switch
        {
            "place" => Loc.T("시회는 궁정이 있는 도읍에서만 열린다"),
            "closed" => Loc.F("오늘은 시회가 없다 (다음 시회까지 {0}일)", World.DaysToPoetry(court, World.Day)),
            "done" => Loc.T("오늘은 이미 시를 읊었다"),
            "used" => Loc.T("이 시제로는 이미 시를 읊었다"),
            "theme" => Loc.T("이 궁정이 내건 시제가 아니다"),
            _ => Loc.T("지금은 시를 읊을 수 없다"),
        });
    }

    private int _kindnessPick = -1;

    /// <summary>The bar's 선행 lists the good turns of this town and its gratitude, marking the picked one and moving the pick on.</summary>
    private void ShowKindnesses()
    {
        CampaignRun run = _run!;
        if (run.Hero is not { } hero)
        {
            return;
        }

        int region = World.LocationOf(hero);
        IReadOnlyList<int> turns = World.KindnessesAt(region);
        if (turns.Count == 0)
        {
            run.Note(Loc.T("이곳에서는 베풀 선행이 없다"));
            return;
        }

        run.Note(Loc.F("이 고을의 은혜 {0}/{1}, 의병 {2}부터, 야전 약도 {3}부터", World.GratitudeOf(hero.Id, region),
            CampaignWorld.MaxGratitude, CampaignWorld.VolunteerGratitude, CampaignBattles.LocalSurveyGratitude));
        _kindnessPick = (_kindnessPick + 1) % turns.Count;
        for (int i = 0; i < turns.Count; i++)
        {
            KindnessDef def = World.KindnessDefs[turns[i]];
            string mark = i == _kindnessPick ? "▶ " : "  ";
            run.Note(Loc.F("{0}{1}, 은 {2}, 은혜 +{3}", mark, def.Names.Local(), def.Cost, def.Gratitude));
        }
    }

    /// <summary>The bar's 베풀기 does the picked good turn, or says why not.</summary>
    private void DoKindnessNow()
    {
        CampaignRun run = _run!;
        if (run.Hero is not { } hero)
        {
            return;
        }

        IReadOnlyList<int> turns = World.KindnessesAt(World.LocationOf(hero));
        int turn = turns.Count > 0 ? turns[Math.Clamp(_kindnessPick, 0, turns.Count - 1)] : -1;
        string? why = World.KindnessObstacle(hero, turn);
        if (why is null)
        {
            run.DoKindness(turn);
            return;
        }

        run.Note(why switch
        {
            "place" or "kindness" => Loc.T("이곳에서는 베풀 선행이 없다"),
            "soon" => Loc.F("한 고을에서는 {0}일에 한 번만 베풀 수 있다", CampaignWorld.KindnessEvery),
            "silver" => Loc.T("베풀 은이 모자란다"),
            _ => Loc.T("지금은 베풀 수 없다"),
        });
    }

    /// <summary>The bar's 의병 부르기 calls the grateful town's people to the hero's army, or says why not.</summary>
    private void CallVolunteersNow()
    {
        CampaignRun run = _run!;
        if (run.Hero is not { } hero)
        {
            return;
        }

        string? why = World.VolunteerObstacle(hero);
        if (why is null)
        {
            run.CallVolunteers();
            return;
        }

        run.Note(why switch
        {
            "army" => Loc.T("이끄는 군사가 없다"),
            "battle" => Loc.T("싸우는 중에는 의병을 부를 수 없다"),
            "peace" => Loc.T("궁정이 싸우고 있지 않아 의병을 부를 까닭이 없다"),
            "grateful" => Loc.F("이 고을의 은혜가 모자란다 ({0} 이상이어야 한다)", CampaignWorld.VolunteerGratitude),
            _ => Loc.T("지금은 의병을 부를 수 없다"),
        });
    }

    private int _proclamationPick = -1;

    /// <summary>The bar's 격문 lists the proclamations the hero's army may hear, marks the picked one and moves the pick on.</summary>
    private void ShowProclamations()
    {
        CampaignRun run = _run!;
        if (run.Hero is not { } hero)
        {
            return;
        }

        if (World.ArmyLedBy(hero.Id) is not { } army)
        {
            run.Note(Loc.T("이끄는 군사가 없다"));
            return;
        }

        IReadOnlyList<int> texts = World.ProclamationsFor(army);
        if (texts.Count == 0)
        {
            run.Note(Loc.T("이 군사에게 읽을 격문이 없다"));
            return;
        }

        _proclamationPick = (_proclamationPick + 1) % texts.Count;
        run.Note(Loc.F("군사 사기 {0}", army.Morale.FloorToInt()));
        for (int i = 0; i < texts.Count; i++)
        {
            ProclamationDef def = World.ProclamationDefs[texts[i]];
            string mark = i == _proclamationPick ? "▶ " : "  ";
            run.Note(Loc.F("{0}{1}, 사기 +{2}, 자원병 {3}, 은 {4}", mark, def.Names.Local(), World.ProclamationLift(hero, texts[i]), def.Recruits, def.Cost));
            if (i == _proclamationPick)
            {
                run.Note("  \u201c" + def.Text.Local() + "\u201d");
            }
        }
    }

    /// <summary>The bar's 격문 읽기 reads the picked proclamation, or says why not.</summary>
    private void ProclaimNow()
    {
        CampaignRun run = _run!;
        if (run.Hero is not { } hero)
        {
            return;
        }

        int text = -1;
        if (World.ArmyLedBy(hero.Id) is { } army)
        {
            IReadOnlyList<int> texts = World.ProclamationsFor(army);
            if (texts.Count > 0)
            {
                text = texts[Math.Clamp(_proclamationPick, 0, texts.Count - 1)];
            }
        }

        string? why = World.ProclaimObstacle(hero, text);
        if (why is null)
        {
            run.Proclaim(text);
            return;
        }

        run.Note(why switch
        {
            "army" => Loc.T("이끄는 군사가 없다"),
            "battle" => Loc.T("싸우는 중에는 격문을 읽을 수 없다"),
            "peace" => Loc.T("궁정이 싸우고 있지 않아 격문을 읽을 까닭이 없다"),
            "text" => Loc.T("이 군사에게 읽을 격문이 없다"),
            "soon" => Loc.F("격문은 {0}일에 한 번만 읽을 수 있다", CampaignWorld.ProclaimEvery),
            "silver" => Loc.T("격문을 쓰고 외칠 사람에게 줄 은이 모자란다"),
            _ => Loc.T("지금은 격문을 읽을 수 없다"),
        });
    }

    /// <summary>The bar's 투계판 shows the hero's birds, the town's next market day and the lines sold there.</summary>
    private void ShowCockpit()
    {
        CampaignRun run = _run!;
        if (run.Hero is not { } hero)
        {
            return;
        }

        int region = World.LocationOf(hero);
        IReadOnlyList<int> lines = World.FowlsAt(region);
        if (lines.Count == 0)
        {
            run.Note(Loc.T("이 고을에는 투계판이 없다"));
        }
        else
        {
            int wait = World.DaysToCockpit(region, World.Day);
            run.Note(wait == 0
                ? Loc.F("오늘이 장날이다: 투계판이 열렸다 (우두머리 닭 {0} 안팎)", CampaignWorld.ChampionBase + (CampaignWorld.ChampionLuck / 2))
                : Loc.F("다음 장날까지 {0}일", wait));
            foreach (int line in lines)
            {
                FowlDef def = World.FowlDefs[line];
                run.Note(Loc.F("  {0}, 힘 {1}→{2}, 은 {3}", def.Names.Local(), def.Power, def.Power + def.Growth, def.Price));
            }
        }

        IReadOnlyList<Rooster> birds = World.RoostersOf(hero.Id);
        if (birds.Count == 0)
        {
            run.Note(Loc.T("기르는 싸움닭이 없다"));
        }

        foreach (Rooster bird in birds)
        {
            run.Note(Loc.F("내 닭, {0}, 힘 {1}/{2}, {3}승 {4}패", World.FowlDefs[bird.Fowl].Names.Local(), bird.Power, bird.Cap, bird.Wins, bird.Losses));
        }
    }

    /// <summary>The bar's 씨름판 shows the town's wrestling champion, the next market day and the hero's record.</summary>
    private void ShowWrestlingRing()
    {
        CampaignRun run = _run!;
        if (run.Hero is not { } hero)
        {
            return;
        }

        int region = World.LocationOf(hero);
        int champion = World.ChampionOf(region);
        if (champion < 0)
        {
            run.Note(Loc.T("이 고을에는 씨름판이 없다"));
            return;
        }

        WrestlerDef def = World.WrestlerDefs[champion];
        int wait = World.DaysToCockpit(region, World.Day);
        run.Note(wait == 0 ? Loc.T("오늘이 장날이다: 씨름판이 열렸다") : Loc.F("다음 장날까지 {0}일", wait));
        run.Note(Loc.F("장사 {0}, 힘 {1}, 상 황소 (은 {2}), 내 무력 {3}", def.Names.Local(), def.Strength, def.Prize, World.EffectiveAbility(hero, Ability.Valour)));
        run.Note("\u201c" + def.Text.Local() + "\u201d");
        if (World.WrestlingOf(hero.Id) is { } record)
        {
            run.Note(record.Grand ? Loc.F("천하장사, {0}번 이겼다", record.Wins) : Loc.F("씨름판에서 {0}번 이겼다 ({1}번이면 천하장사)", record.Wins, CampaignWorld.GrandChampionWins));
        }
    }

    /// <summary>The bar's 씨름 하기 wrestles the town champion on market day, or says why not.</summary>
    private void WrestleHere()
    {
        CampaignRun run = _run!;
        if (run.Hero is not { } hero)
        {
            return;
        }

        string? why = World.WrestleObstacle(hero);
        if (why is null)
        {
            run.Wrestle();
            return;
        }

        run.Note(why switch
        {
            "place" => Loc.T("이 고을에는 씨름판이 없다"),
            "closed" => Loc.F("씨름판은 장날에만 열린다 (다음 장날까지 {0}일)", World.DaysToCockpit(World.LocationOf(hero), World.Day)),
            "done" => Loc.T("오늘은 이미 씨름판에 올랐다"),
            _ => Loc.T("지금은 씨름을 할 수 없다"),
        });
    }

    /// <summary>The bar's 싸움닭 사기 buys the best bird the hero can afford here, or says why not.</summary>
    private void BuyRoosterHere()
    {
        CampaignRun run = _run!;
        if (run.Hero is not { } hero)
        {
            return;
        }

        string? why = World.BuyRoosterObstacle(hero, -1);
        if (why is null)
        {
            run.BuyRooster();
            return;
        }

        run.Note(why switch
        {
            "place" => Loc.T("이 고을에는 투계판이 없다"),
            "full" => Loc.F("싸움닭은 {0}마리까지만 기를 수 있다", CampaignWorld.MaxRoosters),
            "silver" => Loc.T("싸움닭 살 은이 모자란다"),
            _ => Loc.T("지금은 싸움닭을 살 수 없다"),
        });
    }

    /// <summary>The bar's 닭 먹이기 feeds every bird that can be fed today.</summary>
    private void FeedRoostersNow()
    {
        CampaignRun run = _run!;
        if (run.Hero is not { } hero)
        {
            return;
        }

        int fed = 0;
        foreach (Rooster bird in World.RoostersOf(hero.Id))
        {
            if (World.FeedRoosterObstacle(hero, bird.Id) is null)
            {
                run.FeedRooster(bird.Id);
                fed++;
            }
        }

        run.Note(fed > 0 ? Loc.F("싸움닭 {0}마리에게 모이를 먹였다", fed) : Loc.T("지금 먹일 수 있는 싸움닭이 없다 (이미 먹였거나 다 자랐거나 은이 모자람)"));
    }

    /// <summary>The bar's 닭 짝짓기 pairs the two strongest birds that may breed, or says why not.</summary>
    private void BreedRoostersNow()
    {
        CampaignRun run = _run!;
        if (run.Hero is not { } hero)
        {
            return;
        }

        IReadOnlyList<Rooster> birds = World.RoostersOf(hero.Id).OrderByDescending(b => b.Cap).ThenBy(b => b.Id).ToList();
        for (int i = 0; i < birds.Count; i++)
        {
            for (int j = i + 1; j < birds.Count; j++)
            {
                if (World.BreedRoostersObstacle(hero, birds[i].Id, birds[j].Id) is null)
                {
                    run.BreedRoosters(birds[i].Id, birds[j].Id);
                    return;
                }
            }
        }

        string? why = birds.Count < 2 ? "none" : World.BreedRoostersObstacle(hero, birds[0].Id, birds[1].Id);
        run.Note(why switch
        {
            "none" => Loc.T("짝지을 싸움닭이 두 마리 있어야 한다"),
            "green" => Loc.F("두 마리 다 투계판에서 {0}번 넘게 이겨야 짝지을 수 있다", CampaignWorld.BreedWins - 1),
            "rest" => Loc.F("한 번 짝지은 닭은 {0}일을 쉬어야 한다", CampaignWorld.BreedEvery),
            "full" => Loc.F("병아리를 들일 자리가 없다 (싸움닭은 {0}마리까지)", CampaignWorld.MaxRoosters),
            _ => Loc.T("지금은 닭을 짝지을 수 없다"),
        });
    }

    /// <summary>The bar's 투계 내기 sets the strongest bird against the pit's champion, or says why not.</summary>
    private void FightRoosterHere()
    {
        CampaignRun run = _run!;
        if (run.Hero is not { } hero)
        {
            return;
        }

        const int stake = 20;
        Rooster? best = null;
        foreach (Rooster bird in World.RoostersOf(hero.Id))
        {
            if (World.FightRoosterObstacle(hero, bird.Id, stake) is null && (best is null || bird.Power > best.Power))
            {
                best = bird;
            }
        }

        if (best is not null)
        {
            run.FightRooster(best.Id, stake);
            return;
        }

        Rooster? any = World.RoostersOf(hero.Id).FirstOrDefault();
        string? why = any is null ? "none" : World.FightRoosterObstacle(hero, any.Id, stake);
        run.Note(why switch
        {
            "none" => Loc.T("기르는 싸움닭이 없다"),
            "place" => Loc.T("이 고을에는 투계판이 없다"),
            "closed" => Loc.F("투계판은 장날에만 열린다 (다음 장날까지 {0}일)", World.DaysToCockpit(World.LocationOf(hero), World.Day)),
            "fought" => Loc.T("오늘은 이미 싸웠다"),
            "silver" => Loc.F("판돈 은 {0}이 모자란다", stake),
            _ => Loc.T("지금은 닭을 붙일 수 없다"),
        });
    }

    private const int RaceBetStake = 20;
    private int _raceBetRunner;

    /// <summary>The bar's 경주 내기 shows the field of the next race at the seat where the hero stands and moves the pick to the next runner.</summary>
    private void ShowRaceBet()
    {
        CampaignRun run = _run!;
        if (run.Hero is not { } hero)
        {
            return;
        }

        if (World.RaceBetOf(hero.Id) is { } standing)
        {
            run.Note(Loc.F("이미 {0}의 {1}일 경주 {2}번 말에 은 {3}을 걸었다", run.FactionName(standing.Court), standing.Day - World.Day, standing.Runner + 1, standing.Stake));
            return;
        }

        int court = World.SeatCourtOf(hero);
        if (court < 0)
        {
            run.Note(Loc.T("말 경주 내기는 궁정의 도읍에서만 걸 수 있다"));
            return;
        }

        int day = World.NextRaceDay(court, World.Day);
        var field = World.RaceFieldOf(court, day);
        if (field.Count == 0)
        {
            run.Note(Loc.T("이 도읍에는 경주에 나설 말이 없다"));
            return;
        }

        _raceBetRunner = (_raceBetRunner + 1) % field.Count;
        run.Note(Loc.F("{0}의 다음 말 경주: {1}일 뒤", run.FactionName(court), day - World.Day));
        for (int i = 0; i < field.Count; i++)
        {
            string line = World.BreedDefs[field[i].Breed].Names.Local();
            int odds = World.RaceOdds(court, day, i);
            run.Note(Loc.F("{0}{1}번 {2}, 빠르기 {3}, 지구력 {4}, 배당 {5}.{6:00}배", i == _raceBetRunner ? "▶ " : string.Empty, i + 1, line, field[i].Speed, field[i].Stamina, odds / 100, odds % 100));
        }
    }

    private void PlaceRaceBet()
    {
        CampaignRun run = _run!;
        if (run.Hero is not { } hero)
        {
            return;
        }

        string? why = World.RaceBetObstacle(hero, _raceBetRunner, RaceBetStake);
        run.Note(why switch
        {
            null => Loc.F("{0}번 말에 은 {1}을 걸었다", _raceBetRunner + 1, RaceBetStake),
            "place" => Loc.T("말 경주 내기는 궁정의 도읍에서만 걸 수 있다"),
            "placed" => Loc.T("이미 건 내기가 있다. 경주가 끝나면 다시 걸 수 있다"),
            "silver" => Loc.F("내기 돈 은 {0}이 모자란다", RaceBetStake),
            _ => Loc.T("지금은 내기를 걸 수 없다"),
        });
        if (why is null)
        {
            run.BetOnRace(_raceBetRunner, RaceBetStake);
        }
    }

    /// <summary>The bar's 마구간 lists the hero's horses, the one they ride and the next race at a court seat.</summary>
    private void ShowStable()
    {
        CampaignRun run = _run!;
        if (run.Hero is not { } hero)
        {
            return;
        }

        List<Horse> stable = World.StableOf(hero.Id);
        if (stable.Count == 0)
        {
            List<int> sold = World.BreedsSoldAt(World.LocationOf(hero));
            run.Note(sold.Count == 0
                ? Loc.T("마구간이 비었다. 이 고을에는 말 시장이 없다")
                : Loc.F("마구간이 비었다. 이 고을 말 시장: {0}", string.Join(", ", sold.Select(i => Loc.F("{0} (은 {1})", World.BreedDefs[i].Names.Local(), World.BreedDefs[i].Price)))));
            return;
        }

        Horse? mount = World.MountOf(hero.Id);
        foreach (Horse horse in stable)
        {
            int breed = World.BreedIndexOf(horse.Breed);
            string line = breed >= 0 ? World.BreedDefs[breed].Names.Local() : Loc.T("알 수 없는");
            string state = !World.IsGrown(horse, World.Day)
                ? Loc.F("망아지, {0}일 뒤 다 자람", CampaignWorld.HorseGrowDays - (World.Day - horse.BornDay))
                : horse.FoalDue >= 0 ? Loc.F("새끼 뱀, {0}일 뒤", horse.FoalDue - World.Day)
                : horse == mount ? Loc.T("타는 말") : Loc.T("쉬는 중");
            run.Note(Loc.F("{0} {1}, 빠르기 {2}, 지구력 {3}, {4}대, {5}", line, horse.Mare ? Loc.T("암말") : Loc.T("수말"), horse.Speed, horse.Stamina, horse.Generation, state));
        }

        for (int day = World.Day; day < World.Day + CampaignWorld.RaceEvery; day++)
        {
            for (int f = 0; f < World.Factions.Count; f++)
            {
                if (World.IsRaceDay(f, day) && World.CapitalOf(f) >= 0)
                {
                    run.Note(Loc.F("다음 말 경주: {0}일 뒤 {1}의 {2}", day - World.Day, run.FactionName(f), run.RegionName(World.CapitalOf(f))));
                    return;
                }
            }
        }
    }

    private void BuyHorseHere()
    {
        CampaignRun run = _run!;
        if (run.Hero is not { } hero)
        {
            return;
        }

        bool mare = World.StableOf(hero.Id).Any(h => !h.Mare);
        int breed = World.BestBreedFor(hero);
        string? why = breed < 0 ? (World.BreedsSoldAt(World.LocationOf(hero)).Count == 0 ? "place" : "silver") : World.HorseBuyObstacle(hero, breed);
        if (why is not null)
        {
            run.Note(why switch
            {
                "place" => Loc.T("이 고을에는 말 시장이 없다"),
                "full" => Loc.F("마구간이 가득 찼다 (말 {0}마리)", CampaignWorld.MaxHorses),
                "silver" => Loc.T("살 수 있는 말이 없다: 은이 모자란다"),
                _ => Loc.T("지금은 말을 살 수 없다"),
            });
            return;
        }

        run.Note(Loc.F("{0} {1} 산다 (은 {2})", World.BreedDefs[breed].Names.Local(), mare ? Loc.T("암말을") : Loc.T("수말을"), World.BreedDefs[breed].Price));
        run.BuyHorse(mare);
    }

    private void BreedHorsesNow()
    {
        CampaignRun run = _run!;
        if (run.Hero is not { } hero)
        {
            return;
        }

        string? why = World.BreedObstacle(hero);
        run.Note(why switch
        {
            null => Loc.F("수말과 암말을 짝지었다. {0}일 뒤 망아지가 태어난다 (은 {1})", CampaignWorld.FoalDays, CampaignWorld.BreedFee),
            "pair" => Loc.T("다 자란 수말과 새끼 배지 않은 암말이 한 마리씩 있어야 한다"),
            "full" => Loc.F("망아지가 들어설 자리가 없다 (말 {0}마리까지)", CampaignWorld.MaxHorses),
            "silver" => Loc.F("짝짓기 값 은 {0}이 모자란다", CampaignWorld.BreedFee),
            _ => Loc.T("지금은 말을 짝지을 수 없다"),
        });
        if (why is null)
        {
            run.BreedHorses();
        }
    }

    /// <summary>The bar's 수배 방 lists the open wanted notices, richest first: who, where their band is, which court pays and how much.</summary>
    private void ShowWanted()
    {
        CampaignRun run = _run!;
        List<WantedPoster> open = World.OpenWanted();
        if (open.Count == 0)
        {
            run.Note(Loc.T("지금 내걸린 수배 방은 없다"));
            return;
        }

        open.Sort((a, b) => b.Reward != a.Reward ? b.Reward.CompareTo(a.Reward) : a.Id.CompareTo(b.Id));
        run.Note(Loc.F("내걸린 수배 방 {0}장", open.Count));
        for (int i = 0; i < Math.Min(4, open.Count); i++)
        {
            WantedPoster poster = open[i];
            string who = World.CharacterById(poster.Target)?.Shown() ?? Loc.T("도적 괴수");
            Army? band = World.BandOfChief(poster.Target);
            string where = band is null ? Loc.T("알 수 없는 곳") : run.RegionName(World.RegionOf(band));
            int left = Math.Max(0, poster.Days - (World.Day - poster.PostedDay));
            int index = World.WantedIndexOf(poster.Notice);
            string words = index >= 0 ? World.WantedDefs[index].Text.Local().Replace("{name}", who, StringComparison.Ordinal) : who;
            run.Note(Loc.F("{0}, {1}, {2}에 은 {3}, {4}일 남음", words, where, run.FactionName(poster.Court), poster.Reward, left));
        }
    }

    private void AnswerOrShowStory(bool help)
    {
        CampaignRun run = _run!;
        Character? hero = run.Hero;
        if (hero is null)
        {
            return;
        }

        if (World.OpenStoryOf(hero.Id) is not { } story)
        {
            var company = new List<Character>();
            World.CompanionsOf(hero.Id, company);
            int ready = company.Count(c => c.Loyalty >= CampaignWorld.StoryTrust && World.NextStoryFor(c, hero.Id) >= 0);
            run.Note(company.Count == 0
                ? Loc.T("함께하는 동료가 없다")
                : Loc.F("지금 털어놓은 사연은 없다. 마음을 연 동료 {0}명이 언젠가 사연을 꺼낼 것이다", ready));
            return;
        }

        StoryDef def = World.StoryDefOf(story);
        string who = World.CharacterById(story.Person)?.Shown() ?? Loc.T("동료");
        if (!help)
        {
            run.Note(Loc.F("{0}의 사연을 외면한다", who));
            run.AnswerStory(false);
            return;
        }

        if (World.StoryObstacle(hero) == "silver")
        {
            run.Note(Loc.F("{0}의 사연 '{1}'을(를) 도우려면 은 {2}이(가) 든다. 사연 외면으로 돌아설 수 있다", who, def.Names.Local(), def.Cost));
            return;
        }

        run.Note(Loc.F("{0}의 사연 '{1}'을(를) 돕는다 (목표 {2}, 오늘의 점수 {3})", who, def.Names.Local(), def.Difficulty, World.StoryScore(hero, World.CharacterById(story.Person)!, def, World.Day)));
        run.AnswerStory(true);
        GameAudio.Play("bookOpen", -8f, 100);
    }

    private void HuntOrShowMonsters()
    {
        CampaignRun run = _run!;
        Character? hero = run.Hero;
        if (hero is null)
        {
            return;
        }

        if (World.HuntObstacle(hero) is null && World.MonsterIn(World.LocationOf(hero)) is { } beast)
        {
            run.Note(Loc.F("{0} 사냥에 나선다 (괴수의 힘 {1}, 내 힘 {2} + 운)", World.DefOf(beast).Names.Local(), World.MightOf(beast), World.HuntMightOf(hero)));
            run.HuntMonster();
            GameAudio.Play("metalClick", -6f, 120);
            return;
        }

        if (World.Monsters.Count == 0)
        {
            run.Note(Loc.T("지금은 날뛰는 괴수 소문이 없다"));
            return;
        }

        var rumours = new List<string>();
        foreach (Monster monster in World.Monsters)
        {
            rumours.Add(Loc.F("{0}({1}, 현상금 은 {2})", World.DefOf(monster).Names.Local(), run.RegionName(monster.Region), World.DefOf(monster).Bounty));
        }

        run.Note(Loc.F("괴수 소문: {0}, 그 땅에 서서 X로 사냥한다", string.Join(", ", rumours)));
    }

    /// <summary>Shift+Y: the hero swears the oath Y last showed.</summary>
    private void SwearPickedOath()
    {
        CampaignRun run = _run!;
        Character? hero = run.Hero;
        List<OathDef> oaths = World.Content.Oaths.ToList();
        if (hero is null || oaths.Count == 0)
        {
            return;
        }

        OathDef def = oaths[Math.Max(0, _oathPick) % oaths.Count];
        if (World.OathObstacle(hero, def) is null)
        {
            run.SwearOath(def.Id);
            run.Note(Loc.F("{0} 맹세했다", PeopleText.Object(def.Names.Local())));
            GameAudio.PlayInterface("click", 3, -8f);
        }
        else
        {
            ShowOath(next: false);
        }
    }

    /// <summary>Shift+O: the hero takes to the hills, gathering outlaws where they stand or turning their band outlaw.</summary>
    private void TurnOutlaw()
    {
        CampaignRun run = _run!;
        Character? hero = run.Hero;
        if (hero is null)
        {
            return;
        }

        string? obstacle = World.OutlawObstacle(hero);
        if (obstacle is not null)
        {
            run.Note(obstacle switch
            {
                "post" => hero.Post == CharacterPost.Chief ? Loc.T("이미 산에 들어 있다 (J로 사면금을 내고 귀순한다)") : Loc.T("길 위의 떠돌이나 부대장만 산으로 들어갈 수 있다 (L로 궁정을 떠난다)"),
                "age" => Loc.T("아직 어리다"),
                "place" => Loc.T("어디에도 서 있지 않다"),
                "guarded" => Loc.T("군대가 지키는 땅에서는 패거리를 모을 수 없다"),
                "unit" => Loc.T("이 땅에는 따라나설 사람이 없다"),
                "band" => Loc.T("부대가 한 곳에 쉬고 있을 때만 산으로 들어간다"),
                _ => Loc.T("지금은 산으로 들어갈 수 없다"),
            });
            return;
        }

        run.Note(Loc.F("{0} 산으로 들어간다, 모든 궁정이 이를 기억한다 (사면금은 은 {1}부터)", PeopleText.Subject(hero.Shown()), CampaignWorld.PardonFee(hero)));
        run.TurnOutlaw();
    }

    private static UnitType? CheapestFoot(IReadOnlyList<UnitType> units)
    {
        UnitType? best = null;
        for (int i = 0; i < units.Count; i++)
        {
            UnitType unit = units[i];
            if (unit.Role is UnitRole.Infantry or UnitRole.Spear && (best is null || unit.Stats.Cost < best.Stats.Cost))
            {
                best = unit;
            }
        }

        return best;
    }

    /// <summary>Sounds for what the chronicle just wrote: a page turn for any line, and a voice for the player's own court.</summary>
    private void PlayCampaignSounds(IReadOnlyList<CampaignEvent> events)
    {
        if (events.Count == 0)
        {
            return;
        }

        int player = _run!.PlayerFaction;
        GameAudio.PlayOneOf("bookFlip", 3, -14f, 900, 0.1f);
        foreach (CampaignEvent e in events)
        {
            bool mine = e.Faction == player;
            switch (e.Kind)
            {
                case CampaignEventKind.BattleOpened:
                    GameAudio.Play("jingles_HIT03", -6f, 500);
                    break;
                case CampaignEventKind.RegionCaptured:
                    GameAudio.Play(mine ? "confirmation_002" : "drop_002", -6f, 300);
                    break;
                case CampaignEventKind.ArmyDestroyed:
                    GameAudio.Play("chop", -6f, 300, 0.1f);
                    break;
                case CampaignEventKind.OutlawsScattered when e.CharacterA == _run.HeroId:
                case CampaignEventKind.FieldRansom when e.CharacterB == _run.HeroId:
                case CampaignEventKind.ContractSigned when e.CharacterA == _run.HeroId:
                    GameAudio.PlayOneOf("handleCoins", 2, -4f, 300);
                    break;
                case CampaignEventKind.OutlawsGathered:
                    GameAudio.Play("drop_002", -10f, 300);
                    break;
                case CampaignEventKind.CharacterRecruited when mine:
                    GameAudio.PlayOneOf("handleCoins", 2, -4f, 300);
                    break;
                case CampaignEventKind.CharacterRefused when mine:
                case CampaignEventKind.MarriageRefused when mine:
                case CampaignEventKind.HouseTieEchoed when mine && e.HouseEcho?.Kind == HouseEcho.MarriageRefused:
                    GameAudio.Play("error_004", -10f, 300);
                    break;
                case CampaignEventKind.Marriage when mine:
                case CampaignEventKind.Birth when mine:
                case CampaignEventKind.ComingOfAge when mine:
                    GameAudio.Play("confirmation_001", -8f, 300);
                    break;
                case CampaignEventKind.CharacterAppointed when mine:
                    GameAudio.Play("metalClick", -8f, 300);
                    break;
                case CampaignEventKind.CharacterCaptured:
                    GameAudio.Play("metalLatch", -6f, 300);
                    break;
                case CampaignEventKind.CharacterDied when mine:
                case CampaignEventKind.CharacterFell when mine:
                case CampaignEventKind.CharacterExecuted when mine:
                    GameAudio.Play("drop_001", -6f, 300);
                    break;
                case CampaignEventKind.CharacterLeft when mine:
                    GameAudio.Play("back_001", -8f, 300);
                    break;
                case CampaignEventKind.RulerSucceeded:
                    GameAudio.Play("bong_001", -6f, 300);
                    break;
                default:
                    break;
            }
        }
    }

    private void OpenWaitingBattle(bool defensiveOpening = false)
    {
        if (SceneFade.Busy || CampaignHandoff.Active || _run is not { AutoResolvingBattle: null, AwaitingBattle: { } battle } run)
        {
            return;
        }
        Autosave();
        CampaignHandoff.Open(run, battle, defensiveOpening, run.TechniqueFor(battle));
        SceneFade.Go(GetTree(), Main.BattleScenePath);
    }

    private void ChooseAutoBattle()
    {
        if (CampaignHandoff.Active || CampaignOverlayOpen || _run is not { AwaitingBattle: { } battle } run)
        {
            return;
        }

        if (_confirmAutoBattle == battle.Id)
        {
            _confirmAutoBattle = null;
            Autosave();
            run.AutoResolve(battle, run.TechniqueFor(battle));
        }
        else
        {
            _confirmAutoBattle = battle.Id;
        }
        UpdatePrompt();
    }

    private void UpdatePrompt()
    {
        CampaignRun run = _run!;
        PendingBattle? waiting = run.AutoResolvingBattle ?? run.AwaitingBattle;
        if (waiting is null)
        {
            _encounterBriefSource = null;
            _pledgeBrief = null;
            _confirmAutoBattle = null;
            _siegeBrief = null;
            _fieldSurvey = null;
            _openingSpirit = null;
            _encounterSkills = Array.Empty<GeneralSkill>();
            _encounterTechniqueOption = false;
            _hudView!.Prompt(null);
            return;
        }

        bool ownIsB = CampaignHandoff.PlayerArmyIsB(run, waiting);
        int ownArmyId = ownIsB ? waiting.ArmyB : waiting.ArmyA;
        if (_encounterBriefSource != (run, waiting))
        {
            _encounterBriefSource = (run, waiting);
            _confirmAutoBattle = null;
            _hudView?.CloseMenu();
            _siegeBrief = null;
            _fieldSurvey = null;
            _openingSpirit = null;
            Army? own = run.World.ArmyById(ownArmyId);
            FocusWaitingBattle(waiting, own);
            UpdateWaitingBattleSkills(run, waiting, own);
            UpdateWaitingPledge(run, waiting, own);
            if (CampaignBattles.AssaultOf(run.World, waiting) is { } assault)
            {
                bool attacking = assault.Attacker == ownArmyId;
                var setup = CampaignBattles.Setup(run.World, waiting, CampaignBattles.SeedFor(run.World.Seed, waiting),
                    armyBOnLeft: assault.Attacker == waiting.ArmyB);
                if (setup.Field is { } field)
                {
                    _siegeBrief = new CampaignSiegeBrief(attacking, field, setup.Weather, assault.Works, setup.GateHp ?? 0, setup.Kit, assault.CrewLimit);
                }
            }
            else if (own is not null)
            {
                if (run.Hero is { } hero && own.General == hero.Id
                    && CampaignBattles.LocalSurveyOf(run.World, waiting, hero.Id) is { } field)
                {
                    string? surveyor = run.World.PledgeSurveyor(hero.Id, waiting.Region)?.Shown();
                    _fieldSurvey = new CampaignFieldSurvey(field, run.World.GratitudeOf(hero.Id, waiting.Region), surveyor);
                }
            }
        }

        string location = run.RegionName(waiting.Region);
        string ours = Loc.F("아군  {0}", run.ArmyName(ownArmyId));
        string enemy = Loc.F("적군  {0}", run.ArmyName(ownIsB ? waiting.ArmyA : waiting.ArmyB));
        if (TouchDeck.Portrait) PhoneClash = (location, ours, enemy);
        _hudView!.Prompt($"{location}\n{ours}\n{enemy}", _siegeBrief, _openingSpirit, _fieldSurvey, _encounterSkills,
            _encounterTechniqueOption, confirmAuto: _confirmAutoBattle == waiting.Id,
            resolvingAuto: run.AutoResolvingBattle is not null, cardOnLeft: ExploringLocally ? null : _encounterCardOnLeft,
            pledge: _pledgeBrief);
        if (_openFirstPledge)
        {
            _openFirstPledge = false;
            _hudView.OpenPledge();
        }
    }

    private void UpdateWaitingPledge(CampaignRun run, PendingBattle battle, Army? own)
    {
        _pledgeBrief = null;
        if (own is null)
            return;

        PledgeChoice? selected = run.PledgeFor(battle);
        if (CampaignBattles.AssaultOf(run.World, battle) is null)
            _openingSpirit = CampaignBattles.SpiritIn(run.World, battle, own, selected);
        if (run.World.PledgeFor(battle, new PledgeChoice(own.Id, BattlePledge.Homecoming)) is not { } home)
            return;

        PledgeOffer? victory = run.World.PledgeFor(battle, new PledgeChoice(own.Id, BattlePledge.Victory));
        int room = CampaignWorld.MaxSpirit - CampaignBattles.SpiritIn(run.World, battle, own).Total;
        string name = home.Witness >= 0 ? run.PersonName(home.Witness) : "";
        string voice = SoulText.PledgeAppeal(run, home, !victory.HasValue);
        _pledgeBrief = new CampaignPledgeBrief(name, voice, home with { Spirit = Math.Min(home.Spirit, room) },
            victory is { } win ? win with { Spirit = Math.Min(win.Spirit, room) } : null,
            selected?.Kind ?? BattlePledge.None, run.World.HasRecentHomecoming(home.Commander, battle.Region));
    }

    private void FocusWaitingBattle(PendingBattle battle, Army? own)
    {
        CancelMarchWaypoint();
        _selectedArmy = own?.Id ?? -1;
        LookAtRegion(battle.Region);
        Vector2 battlefield = _regionPixels[battle.Region];
        _encounterCardOnLeft = battlefield.X >= MapArea.GetCenter().X;
        float cardEdge = CampaignHud.EncounterMapEdge(_encounterCardOnLeft);
        float mapEdge = _encounterCardOnLeft ? MapFrame.End.X : MapFrame.Position.X;
        float mapCentre = (cardEdge + mapEdge) * 0.5f;
        _camera = battlefield + new Vector2((MapArea.GetCenter().X - mapCentre) / _zoom, 0);
        ClampCamera();
    }

    private void UpdateWaitingBattleSkills(CampaignRun run, PendingBattle battle, Army? army)
    {
        _encounterSkills = army is null ? Array.Empty<GeneralSkill>()
            : CampaignBattles.DeploymentStats(run.World, battle, army, run.TechniqueFor(battle)).Skills;
        _encounterTechniqueOption = army is { IsAlive: true }
            && run.World.CharacterById(army.General) is { IsAlive: true } commander
            && run.World.LearnedTechniquesOf(commander).Any();
    }

    private static Color TerrainColor(Terrain terrain) => terrain switch
    {
        Terrain.Plain => new Color("#d9cd92"),
        Terrain.River => new Color("#8fb3c4"),
        Terrain.Coast => new Color("#9cc3cf"),
        Terrain.Forest => new Color("#6f8f5a"),
        Terrain.Hills => new Color("#b8a06c"),
        Terrain.Mountain => new Color("#a09890"),
        Terrain.Steppe => new Color("#d8c98a"),
        Terrain.Desert => new Color("#e3cc8e"),
        Terrain.Jungle => new Color("#4f7f4a"),
        _ => new Color("#cccccc"),
    };

    internal static string TerrainName(Terrain terrain) => terrain switch
    {
        Terrain.Plain => Loc.T("평야"),
        Terrain.River => Loc.T("강가"),
        Terrain.Coast => Loc.T("바닷가"),
        Terrain.Forest => Loc.T("숲"),
        Terrain.Hills => Loc.T("구릉"),
        Terrain.Mountain => Loc.T("산악"),
        Terrain.Steppe => Loc.T("초원"),
        Terrain.Desert => Loc.T("사막"),
        Terrain.Jungle => Loc.T("밀림"),
        _ => terrain.ToString(),
    };

    /// <summary>The morale an army would bring to a battle here and where it comes from, e.g. "출전 기세 +5 (행군 +2, 명성 +2, 본토 +1)".</summary>
    internal static string SpiritLine(WarSpirit spirit)
    {
        var parts = new List<string>();
        void Part(int value, string name)
        {
            if (value != 0)
            {
                parts.Add($"{name} {value:+0;-0}");
            }
        }

        Part(spirit.March, Loc.T("행군"));
        Part(spirit.Leader, Loc.T("명성"));
        Part(spirit.Faith, Loc.T("성전"));
        Part(spirit.Relic, Loc.T("유물"));
        Part(spirit.Home, Loc.T("본토"));
        Part(spirit.Nerve, Loc.T("담력"));
        Part(spirit.Grudge, Loc.T("숙적"));
        Part(spirit.Wiles, Loc.T("계책"));
        Part(spirit.Pledge, Loc.T("군령장"));
        string line = Loc.F("출전 기세 {0:+0;-0;0}", spirit.Total);
        return parts.Count == 0 ? line : $"{line} ({string.Join(", ", parts)})";
    }

    private static string StateName(ArmyState state) => state switch
    {
        ArmyState.Idle => Loc.T("주둔"),
        ArmyState.Marching => Loc.T("행군"),
        ArmyState.InBattle => Loc.T("교전"),
        _ => Loc.T("전멸"),
    };

    /// <summary>The node that draws the map inside the clipping frame; the scene paints into it.</summary>
    private sealed partial class MapLayer : Node2D
    {
        private readonly CampaignScene _scene;

        public MapLayer(CampaignScene scene)
        {
            _scene = scene;
        }

        public override void _Draw()
        {
            // Showing the clip from a key event can flush a redraw before
            // the first atlas frame. Its roofs and label anchors are not
            // ready yet. The map pass queues their redraw with the camera.
            if (_scene._relief != null) return;
            _scene.PaintMap(this);
        }
    }

    private void ShowWaysForScreenshot(int home)
    {
        int k = 0;
        foreach (int w in World.WaysOf(home))
        {
            if (w < 0)
            {
                continue;
            }

            Way way = World.Ways[w];
            int owner = World.Regions[home].Owner;
            switch (k++ % 3)
            {
                case 0:
                    way.Paved = true;
                    if (owner >= 0)
                    {
                        way.Toll = 2;
                        way.TollBy = owner;
                    }

                    break;
                case 1:
                    way.Camp = 7;
                    way.Reward = 40;
                    way.RewardBy = owner;
                    break;
                default:
                    way.OldRoad = true;
                    break;
            }
        }
    }
}
