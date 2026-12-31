using System.Globalization;
using Godot;
using Hanul.Sim.Battle;
using Hanul.Sim.Campaign;
using Hanul.Sim.Content;

namespace Hanul.Client.Ui;

/// <summary>How a game started from the title should be set up; the map and the battle read it instead of command-line flags.</summary>
public sealed record GameStart(GameStart.Kind Mode, string Scenario, string? Culture, string Opponent, ulong Seed)
{
    public enum Kind
    {
        Court,
        Hero,
        Skirmish,
    }

    /// <summary>True for a great battle (대군 전투): four corps in two lines a side, some three thousand men each.</summary>
    public ContentId? HeroOrigin { get; init; }
    public int CourtIndex { get; init; } = -1;
    public bool DraftOfficer { get; init; }
    public bool Grand { get; init; }
    public bool Maenaru { get; init; }
    public bool GrandHost { get; init; }

    /// <summary>Sorcerer circles and monsters join the armies of a field battle.</summary>
    public bool Wonders { get; init; } = true;

    public int SiegeDays { get; init; }
    public bool DefendSiege { get; init; }
    public bool RidgePractice { get; init; }
    public Terrain? Terrain { get; init; }
    public BattleWeather? Weather { get; init; }

    /// <summary>Set by the new-game screen, taken (and cleared) by the scene it opens.</summary>
    public static GameStart? Pending { get; set; }

    public static GameStart? Take()
    {
        GameStart? start = Pending;
        Pending = null;
        return start;
    }
}

/// <summary>
/// The new-game card on the title: way of playing (lead a court, live one hero, or a single battle), the board, the
/// side or birthplace, and the seed. Up/down picks a row, left/right changes it, Enter starts, Esc backs out.
/// </summary>
public sealed partial class NewGamePanel : Control
{
    private const float CardWidth = 360;
    private const float CardHeight = 278;
    private const float RowHeight = 26;
    private const int MaximumRows = 7;
    private const int WorldRow = 3;
    private const int BattleTypeRow = 3;
    private const int TerrainRow = 4;
    private const int WeatherRow = 5;
    private const int SiegeDaysRow = 6;

    private enum BattleType { Field, Assault, Defense, RidgePractice, GrandHost }
    private static readonly BattleType[] BattleTypes = Enum.GetValues<BattleType>();

    private static readonly Terrain?[] BattleTerrains = {
        null, Terrain.Plain, Terrain.Forest, Terrain.Hills, Terrain.Mountain,
        Terrain.River, Terrain.Coast, Terrain.Steppe, Terrain.Desert, Terrain.Jungle,
    };
    private static readonly BattleWeather[] BattleWeathers = Enum.GetValues<BattleWeather>();
    private static readonly int[] PreparationDays = { 1, 2, 4, 8 };

    private readonly ContentDatabase _content;
    private readonly List<Scenario> _scenarios;
    private readonly List<Culture> _armies;
    private readonly Dictionary<ContentId, List<FactionSetup>> _factions = new();
    private readonly List<(Label Name, Button Value)> _rows = new();
    private readonly Dictionary<ContentId, Region?[]> _homes = new();
    private readonly Dictionary<ContentId, HashSet<int>> _militaryCourts = new();
    private Control? _landscape;
    private Campaign.JourneyVista? _vista;
    internal Campaign.JourneyVista? HomeView => Visible && _landscape is { Visible: true } ? _vista : null;
    private Label? _town;
    private Panel? _card;
    private Label? _about;
    private Button? _start;
    private Button? _back;
    private HBoxContainer? _hints;
    private WorldSettingCard? _world;
    private static readonly GameStart.Kind[] ModeOrder = { GameStart.Kind.Hero, GameStart.Kind.Court, GameStart.Kind.Skirmish };

    // The hero's road (장수제) is the headline way to play; leading a court and a single battle follow it.
    private GameStart.Kind _mode = GameStart.Kind.Hero;
    private int _scenario;
    private int _side;
    private int _opponent = 1;
    private int _row;
    private BattleType _battleType;
    private int _terrain;
    private int _weather;
    private int _preparation = 2;

    public NewGamePanel(ContentDatabase content)
    {
        _content = content ?? throw new ArgumentNullException(nameof(content));
        // The biggest world comes first: the five continents, then the one continent, then the two-court border war.
        _scenarios = content.Scenarios.Where(s => Demo.AllowsScenario(s.Id.ToString()))
            .OrderBy(s => s.Id == CampaignSetup.DefaultScenario ? 0 : s.Id == CampaignSetup.WorldWarScenario ? 1 : s.Id == CampaignSetup.BorderWarScenario ? 3 : 2)
            .ThenBy(s => s.Id.ToString(), StringComparer.Ordinal).ToList();
        _armies = content.Cultures.Where(c => content.UnitsOf(c.Id).Count > 0).OrderBy(c => c.Id.ToString(), StringComparer.Ordinal).ToList();
        Size = new Vector2(640, 360);
        MouseFilter = MouseFilterEnum.Stop;
        Visible = false;
    }

    /// <summary>Raised with the chosen setup when the player starts; the title changes scene.</summary>
    public event Action<GameStart>? Started;

    public event Action? Closed;

    public override void _Ready()
    {
        AddChild(new ColorRect { Size = Size, Color = new Color(UiPalette.Void, 0.7f), MouseFilter = MouseFilterEnum.Ignore });
        if (Campaign.TownSpatialView.ExplorationEnabled && !TouchDeck.Portrait)
        {
            _landscape = new ColorRect { Size = Size, Color = UiPalette.Void, MouseFilter = MouseFilterEnum.Ignore };
            AddChild(_landscape);
            _vista = Campaign.JourneyVista.Attach(_landscape, setup: true);
            _landscape.AddChild(TitleScene.Shade(new(0, 200), new(308, 160), true, .94f));
            _town = Widgets.Text("", TextStyle.Title, new(12, 260), new(222, 25), UiPalette.GoldHi, HorizontalAlignment.Center);
            _town.ClipText = true;
            _landscape.AddChild(_town);
        }
        _card = Widgets.Panel("panel", new Vector2((640 - CardWidth) / 2f, (360 - CardHeight) / 2f), new Vector2(CardWidth, CardHeight));
        _card.PivotOffset = _card.Size / 2f;
        AddChild(_card);
        _card.AddChild(Widgets.Text(Loc.T("새 판 짜기"), TextStyle.Title, new Vector2(0, 8), new Vector2(CardWidth, 20), UiPalette.GoldHi, HorizontalAlignment.Center));
        for (int i = 0; i < MaximumRows; i++)
        {
            int index = i;
            Label name = Widgets.Text(string.Empty, TextStyle.Muted, new Vector2(18, 40 + i * RowHeight + 5), new Vector2(84, 14));
            Button value = Widgets.Button(string.Empty, new Vector2(104, 40 + i * RowHeight), new Vector2(CardWidth - 122, 22), small: true);
            value.ClipText = true;
            value.Pressed += () =>
            {
                if (index == WorldRow && _mode != GameStart.Kind.Skirmish)
                {
                    OpenWorld();
                }
                else
                {
                    Change(index, value.GetLocalMousePosition().X < 24 ? -1 : 1);
                }
            };
            value.GuiInput += e =>
            {
                if (e is InputEventMouseButton { Pressed: true, ButtonIndex: MouseButton.Right })
                {
                    Change(index, -1);
                }
            };
            value.MouseEntered += () =>
            {
                if (!value.Disabled)
                {
                    Focus(index);
                }
            };
            _card.AddChild(name);
            _card.AddChild(value);
            _rows.Add((name, value));
        }

        _about = Widgets.Text(string.Empty, TextStyle.Small, new Vector2(18, 176), new Vector2(CardWidth - 36, 60));
        _about.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        _card.AddChild(_about);
        _start = Widgets.Button(Loc.T("시작한다"), new Vector2(CardWidth - 136, CardHeight - 36), new Vector2(118, 24), primary: true, icon: "play");
        _start.Pressed += Start;
        _card.AddChild(_start);
        _back = Widgets.Button(Loc.T("돌아가기"), new Vector2(18, CardHeight - 36), new Vector2(90, 24), small: true);
        _back.Pressed += Close;
        _card.AddChild(_back);
        _hints = Widgets.KeyHints(TouchDeck.Enabled
            ? Loc.T("터치:항목 변경|•••:조작판")
            : Loc.T("↑↓:고르기|←→:바꾸기|E:세계 설정|Enter:시작|Esc:돌아가기"));
        AddChild(_hints);
        _world = new WorldSettingCard(_content);
        _world.Closed += Refresh;
        AddChild(_world);
        Refresh();
    }

    /// <summary>Opens the world setting: the age and the stories that play.</summary>
    public void OpenWorld()
    {
        if (_mode == GameStart.Kind.Skirmish || _world is null)
        {
            return;
        }

        Focus(WorldRow);
        GameAudio.Play("bookOpen", -8f, 100);
        _world.Open();
    }

    public void Open()
    {
        Visible = true;
        Refresh();
        if (_card is not null)
        {
            UiFx.PopIn(_card);
        }
    }

    public void OpenSkirmish()
    {
        SetMode(GameStart.Kind.Skirmish);
        Focus(0);
        Open();
    }

    public void Close()
    {
        Visible = false;
        Closed?.Invoke();
    }

    /// <summary>Takes the title's keys while the card is up; returns whether the key was used.</summary>
    public bool HandleKey(InputEventKey key)
    {
        ArgumentNullException.ThrowIfNull(key);
        if (!Visible || !key.Pressed)
        {
            return false;
        }

        if (_world is { Visible: true } world)
        {
            return world.HandleKey(key);
        }

        switch (key.Keycode)
        {
            case Key.E:
                OpenWorld();
                break;
            case Key.Up or Key.W:
                MoveFocus(-1);
                break;
            case Key.Down or Key.S:
                MoveFocus(1);
                break;
            case Key.Left or Key.A:
                Change(_row, -1);
                break;
            case Key.Right or Key.D:
                Change(_row, +1);
                break;
            case Key.Enter or Key.KpEnter or Key.Space:
                Start();
                break;
            case Key.Escape:
                Close();
                break;
            default:
                return true;
        }

        return true;
    }

    private bool RidgePracticeSelected => _mode == GameStart.Kind.Skirmish && _battleType == BattleType.RidgePractice;
    private bool SiegeSelected => _battleType is BattleType.Assault or BattleType.Defense;
    private int RowCount => _mode != GameStart.Kind.Skirmish ? 4 : SiegeSelected ? MaximumRows : SiegeDaysRow;

    private Scenario CurrentScenario => _scenarios[Math.Clamp(_scenario, 0, _scenarios.Count - 1)];

    /// <summary>The courts of a board, from the scenario's setup (built once per board).</summary>
    private List<FactionSetup> FactionsOf(Scenario scenario)
    {
        if (!_factions.TryGetValue(scenario.Id, out List<FactionSetup>? list))
        {
            CampaignSetup setup = scenario.Id == CampaignSetup.BorderWarScenario
                ? CampaignSetup.BorderWar(_content, 1, ContentId.Parse("core:culture/hanmoe"), ContentId.Parse("core:culture/cheonwon"))
                : CampaignSetup.FromScenario(_content, scenario.Id, 1);
            list = setup.Factions.ToList();
            _factions[scenario.Id] = list;
            _militaryCourts[scenario.Id] = setup.Armies.Select(a => a.Faction).ToHashSet();
            // 문화가 같은 영주들도 실제 거점은 다르다. 첫 칸은 직접 만들 때의 첫 고을과 맞춘다.
            Region[] land = setup.Regions.Where(r => !r.IsSea).ToArray();
            var homes = new Region?[list.Count + 1];
            homes[0] = land.OrderBy(r => r.Culture.Value, StringComparer.Ordinal).FirstOrDefault();
            for (int i = 0; i < list.Count; i++)
            {
                FactionSetup faction = list[i];
                homes[i + 1] = land.FirstOrDefault(r => r.Culture == faction.Culture &&
                    (faction.Seat is { } seat ? r.Id == seat : r.Capital))
                    ?? land.FirstOrDefault(r => r.Culture == faction.Culture);
            }
            _homes[scenario.Id] = homes;
        }

        return list;
    }

    private void Change(int row, int step)
    {
        if (_rows[row].Value.Disabled)
        {
            return;
        }

        Focus(row);
        switch (row)
        {
            case 0:
                SetMode(ModeOrder[Wrap(Array.IndexOf(ModeOrder, _mode) + step, ModeOrder.Length)]);
                break;
            case 1 when _mode == GameStart.Kind.Skirmish:
                _side = Wrap(_side + step, _armies.Count);
                break;
            case 1:
                _scenario = Wrap(_scenario + step, _scenarios.Count);
                _side = 0;
                break;
            case 2 when _mode == GameStart.Kind.Skirmish:
                _opponent = Wrap(_opponent + step, _armies.Count);
                break;
            case 2 when _mode == GameStart.Kind.Hero:
                _side = Wrap(_side + step, FactionsOf(CurrentScenario).Count + 1);
                break;
            case 2:
                _side = Wrap(_side + step, FactionsOf(CurrentScenario).Count);
                break;
            case BattleTypeRow when _mode == GameStart.Kind.Skirmish:
                _battleType = BattleTypes[Wrap(Array.IndexOf(BattleTypes, _battleType) + step, BattleTypes.Length)];
                break;
            case TerrainRow:
                _terrain = Wrap(_terrain + step, BattleTerrains.Length);
                break;
            case WeatherRow:
                _weather = Wrap(_weather + step, BattleWeathers.Length);
                break;
            case SiegeDaysRow:
                _preparation = Wrap(_preparation + step, PreparationDays.Length);
                break;
            case WorldRow:
                _world?.StepEra(step);
                break;
        }

        GameAudio.Play("tick_001", -10f, 30);
        Refresh();
    }

    private void SetMode(GameStart.Kind mode)
    {
        if (_mode == mode)
        {
            return;
        }

        _mode = mode;
        _side = mode == GameStart.Kind.Skirmish ? Math.Max(0, _armies.FindIndex(c => c.Id.ToString() == "core:culture/hanmoe")) : 0;
        _opponent = mode == GameStart.Kind.Skirmish ? Math.Max(0, _armies.FindIndex(c => c.Id.ToString() == "core:culture/cheonwon")) : 1;
    }

    // Respect the same explicit replay seed as a direct campaign or battle launch.
    // Otherwise each confirmation still draws a fresh world, including after Back.
    private static ulong FreshSeed()
    {
        const string prefix = "--seed=";
        ulong? requested = null;
        foreach (var arg in OS.GetCmdlineUserArgs())
        {
            if (arg.StartsWith(prefix, StringComparison.Ordinal)
                && ulong.TryParse(arg.AsSpan(prefix.Length), NumberStyles.Integer, CultureInfo.InvariantCulture, out ulong seed))
                requested = seed;
        }
        return requested ?? (ulong)System.Random.Shared.NextInt64(1, long.MaxValue);
    }

    private void Refresh()
    {
        if (_rows.Count < MaximumRows || _about is null)
        {
            return;
        }

        Set(0, Loc.T("하는 방식"), _mode switch
        {
            GameStart.Kind.Court => Loc.T("군주, 한 나라의 궁정을 이끈다"),
            GameStart.Kind.Hero => Loc.T("장수제, 한 사람의 일생 (추천)"),
            _ => Loc.T("소규모 전투, 한 판 싸움"),
        });
        bool preview = _mode == GameStart.Kind.Hero && _landscape != null;
        if (_landscape != null) _landscape.Visible = preview;
        if (_mode == GameStart.Kind.Skirmish)
        {
            if (RidgePracticeSelected)
            {
                Set(1, Loc.T("우리 편"), _content.GetCulture(RidgePractice.OwnCulture).Names.Local(), editable: false);
                Set(2, Loc.T("상대"), _content.GetCulture(RidgePractice.EnemyCulture).Names.Local(), editable: false);
            }
            else
            {
                Set(1, Loc.T("우리 편"), _armies[_side].Names.Local());
                Set(2, Loc.T("상대"), _armies[_opponent].Names.Local());
            }
            Set(BattleTypeRow, Loc.T("전장 유형"), _battleType switch
            {
                BattleType.Assault => Loc.T("공성 공격"),
                BattleType.Defense => Loc.T("공성 방어"),
                BattleType.RidgePractice => Loc.T("고지 사격 훈련"),
                BattleType.GrandHost => Loc.T("만인 전투"),
                _ => Loc.T("야전"),
            });
            Terrain? battlefield = RidgePracticeSelected ? Terrain.Hills : BattleTerrains[_terrain];
            BattleWeather weather = RidgePracticeSelected ? BattleWeather.Clear : BattleWeathers[_weather];
            Set(TerrainRow, Loc.T("지형"), battlefield is Terrain terrain
                ? Campaign.RealmPanel.TerrainName(terrain) : Loc.T("무작위 지형"), editable: !RidgePracticeSelected);
            Set(WeatherRow, Loc.T("날씨"), BattleWeatherFx.NameOf(weather), editable: !RidgePracticeSelected);
            if (SiegeSelected)
            {
                int days = PreparationDays[_preparation];
                SiegeKit kit = SiegeKit.ForDays(days);
                Set(SiegeDaysRow, Loc.T("공성 준비"), Loc.F("{0}일, 충차 {1} / 공성탑 {2} / 사다리 {3}",
                    days, kit.Rams, kit.Towers, kit.Ladders));
            }

            _about.Text = _battleType switch
            {
                BattleType.Assault => Loc.T("충차로 성문을 부수거나 공성탑을 붙여 성벽을 넘는다."),
                BattleType.Defense => Loc.T("궁병으로 공성 장비를 불태우거나 예비대를 출격시킨다."),
                BattleType.RidgePractice => Loc.T("천원 강노병을 위쪽 능선에, 장창진을 아래쪽 길목에 세워 보자. 다시 싸우면 같은 곳에서 다른 배치를 시험할 수 있다."),
                BattleType.GrandHost => Loc.T("양군이 각각 다섯 군단을 세 전열로 나누어 넓은 전장에서 맞붙는다."),
                _ when TouchDeck.Enabled => Loc.T("왼쪽 스틱으로 장군을 움직이고 오른쪽 버튼으로 공격하세요. 지휘를 누르면 부대에 명령할 수 있습니다."),
                _ => Loc.T("두 겨레의 군대가 한 들판에서 맞선다. 장군을 직접 몰고(WASD) 부대에 명령한다(1~9, G, F, H, B)."),
            };
        }
        else
        {
            Scenario scenario = CurrentScenario;
            List<FactionSetup> factions = FactionsOf(scenario);
            Set(1, Loc.T("판"), scenario.Names.Local() + ", " + Loc.F("{0}세력", factions.Count));
            if (_mode == GameStart.Kind.Hero)
            {
                Region? home = _homes[scenario.Id][_side];
                string origin = _side == 0 ? (Loc.IsEnglish ? "Choose with character" : "인물을 만들며 고른다") : factions[_side - 1].Names.Local();
                Set(2, Loc.T("출신"), origin);
                if (_vista != null)
                {
                    _vista.Visit(home);
                    _town!.Text = home?.Names.Local() ?? "";
                }
            }
            else
            {
                FactionSetup court = factions[Math.Clamp(_side, 0, factions.Count - 1)];
                Set(2, Loc.T("세력"), court.Names.Local() + (court.Minor ? ", " + Loc.T("영주령") : string.Empty));
            }

            string board = scenario.Description?.Local() ?? string.Empty;
            _about.Text = _mode == GameStart.Kind.Hero
                ? Loc.T("이름 없는 한 사람으로 시작한다. 달마다 아침, 낮, 저녁 일과를 정하고, 주군을 찾아 섬기며 공적을 쌓아 장수, 영주, 태수, 끝내 군주에 오른다.") + "\n" + board
                : board;
        }

        bool story = _mode != GameStart.Kind.Skirmish && _world is not null;
        for (int i = WorldRow; i < _rows.Count; i++)
        {
            _rows[i].Name.Visible = i < RowCount;
            _rows[i].Value.Visible = i < RowCount;
            _rows[i].Value.TooltipText = string.Empty;
        }

        float height = RowCount == MaximumRows ? CardHeight + RowHeight : CardHeight;
        _card!.Size = new Vector2(CardWidth, height);
        float left = preview ? 256 : (640 - CardWidth) / 2f;
        _card.Position = new Vector2(left, (360 - height) / 2f);
        _card.PivotOffset = _card.Size / 2f;
        _start!.Position = new Vector2(CardWidth - 136, height - 36);
        _back!.Position = new Vector2(18, height - 36);
        _hints!.Position = new Vector2(left + 4, (360 + height) / 2f + 6);
        float aboutY = 48 + RowCount * RowHeight;
        _about.Position = new Vector2(18, aboutY);
        _about.Size = new Vector2(CardWidth - 36, height - 40 - aboutY);
        _about.ClipText = true;
        _about.TextOverrunBehavior = TextServer.OverrunBehavior.TrimEllipsis;
        if (story)
        {
            string era = _world!.Era?.Names.Local() ?? Loc.T("기본");
            Set(WorldRow, Loc.T("세계"), Loc.F("{0}, 이야기 {1}/{2}", era, _world.Playing, _world.ChainCount));
            _rows[WorldRow].Value.TooltipText = Loc.T("누르면 세계 설정: 시대와 펼쳐질 이야기를 고른다");
        }

        _row = Math.Min(_row, RowCount - 1);
        Focus(_row);
    }

    private void Set(int row, string name, string value, bool editable = true)
    {
        _rows[row].Name.Text = name;
        _rows[row].Value.Disabled = !editable;
        _rows[row].Value.Text = editable ? $"◀  {value}  ▶" : value;
    }

    private void MoveFocus(int step)
    {
        int next = _row;
        do
        {
            next = Wrap(next + step, RowCount);
        }
        while (_rows[next].Value.Disabled);

        Focus(next);
    }

    private void Focus(int row)
    {
        _row = row;
        for (int i = 0; i < _rows.Count; i++)
        {
            _rows[i].Value.AddThemeStyleboxOverride("normal", UiKit.Box(i == row ? "button_hover" : "button"));
            _rows[i].Name.AddThemeColorOverride("font_color", i == row ? UiPalette.GoldHi : UiPalette.Muted);
        }
    }

    internal bool PhoneWorld => _world?.Visible == true;
    internal GameStart.Kind PhoneMode => _mode;
    internal int PhoneRows => RowCount;
    internal string PhoneArmy(bool opponent) => RidgePracticeSelected
        ? (opponent ? RidgePractice.EnemyCulture : RidgePractice.OwnCulture).Name
        : _armies[opponent ? _opponent : _side].Id.Name;
    internal string PhoneName(int i) => _rows[i].Name.Text;
    internal string PhoneValue(int i) => _rows[i].Value.Text.Trim('◀', '▶', ' ');
    internal bool PhoneCanChange(int i) => !_rows[i].Value.Disabled;
    internal void PhoneChange(int i, int step) => Change(i, step);
    internal void PhoneSetMode(GameStart.Kind mode)
    {
        SetMode(mode);
        Refresh();
    }

    internal bool PhoneDraftAvailable => _mode == GameStart.Kind.Court &&
        _militaryCourts.TryGetValue(CurrentScenario.Id, out var eligible) && eligible.Contains(_side);

    internal void Start() => StartGame(false);

    internal void StartWithOfficer() => StartGame(PhoneDraftAvailable);

    private void StartGame(bool draft)
    {
        GameStart start;
        if (RidgePracticeSelected)
        {
            start = new GameStart(GameStart.Kind.Skirmish, string.Empty, RidgePractice.OwnCulture.ToString(),
                RidgePractice.EnemyCulture.ToString(), RidgePractice.Seed)
            {
                RidgePractice = true,
                Terrain = Terrain.Hills,
                Weather = BattleWeather.Clear,
                Wonders = false,
            };
        }
        else if (_mode == GameStart.Kind.Skirmish)
        {
            start = new GameStart(_mode, string.Empty, _armies[_side].Id.ToString(), _armies[_opponent].Id.ToString(), FreshSeed())
            {
                Terrain = BattleTerrains[_terrain],
                Weather = BattleWeathers[_weather],
                GrandHost = _battleType == BattleType.GrandHost,
                SiegeDays = SiegeSelected ? PreparationDays[_preparation] : 0,
                DefendSiege = _battleType == BattleType.Defense,
            };
        }
        else
        {
            List<FactionSetup> factions = FactionsOf(CurrentScenario);
            string? culture = _mode == GameStart.Kind.Hero
                ? (_side == 0 ? null : factions[_side - 1].Culture.ToString())
                : factions[Math.Clamp(_side, 0, factions.Count - 1)].Culture.ToString();
            start = new GameStart(_mode, CurrentScenario.Id.ToString(), culture, string.Empty, FreshSeed())
            {
                DraftOfficer = draft,
                CourtIndex = _mode == GameStart.Kind.Court ? _side : -1,
                HeroOrigin = _mode == GameStart.Kind.Hero ? _homes[CurrentScenario.Id][_side]?.Id : null,
            };
        }

        if (_start is not null)
        {
            UiFx.Punch(_start, 0.08f);
        }

        Campaign.CampaignHandoff.Saga = _mode != GameStart.Kind.Skirmish ? _world?.Setting() : null;
        Started?.Invoke(start);
    }

    private static int Wrap(int value, int count) => count <= 0 ? 0 : ((value % count) + count) % count;
}
