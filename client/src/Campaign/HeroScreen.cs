using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using Hanul.Client.KeyMap;
using Hanul.Client.Ui;
using Hanul.Sim.Campaign;
using Hanul.Sim.Campaign.People;
using Hanul.Sim.Content;

namespace Hanul.Client.Campaign;

/// <summary>
/// The hero's screen (장수 화면), the main screen of the hero's road: who the hero is and where they stand on the
/// ladder from drifter to ruler, the plan of their days for the month (morning, afternoon, evening), the ledger of the
/// month that ended, the people that matter to them, what is due, and the doors open from here. The map stops on it at
/// the start of every month; Space sends the month on its way. Pure presentation: changes become commands through
/// <see cref="CampaignRun"/>, and navigation uses the map's own command availability.
/// </summary>
public sealed partial class HeroScreen : Panel
{
    private const float W = 624;
    private const float H = 344;
    private const float LeftX = 10;
    private const float MidX = 214;
    private const float MidW = 210;
    private const float RightX = 432;
    private const float RightW = 184;
    private const int PickRows = 17;
    private const float PickRow = 12;

    private static readonly string[] TrainIds = { "core:activity/drill_arms", "core:activity/study", "core:activity/study_formations", "core:activity/clerk_work", "core:activity/tea_ceremony" };

    private static readonly string[] WorkIds =
    {
        "core:activity/clerk_work", "core:activity/copy_scrolls", "core:activity/tutor", "core:activity/guard_duty", "core:activity/tavern_chores",
        "core:activity/haul_sacks", "core:activity/peddle", "core:activity/soup_stall", "core:activity/dock_work", "core:activity/hunt",
        "core:activity/woodcut", "core:activity/busk",
    };

    private static readonly string[] MapShortcuts =
    {
        "hero.town", "hero.market", "hero.fields", "map.court", "hero.journal", "hero.serve", "hero.recruit", "map.realm",
    };

    private static readonly string[] VenueOrder = { "office", "school", "yard", "market", "smithy", "tavern", "temple", "harbour", "wilds", "alley" };

    private readonly AgendaSlot[] _slots = { AgendaSlot.Free, AgendaSlot.Free, AgendaSlot.Free };
    private readonly List<AgendaSlot> _choices = new();
    private readonly List<(Label Time, Panel Box, Label Choice, Label Detail)> _slotRows = new();
    private readonly List<Label> _abilityLabels = new();
    private readonly List<ColorRect> _abilityFills = new();
    private readonly List<ColorRect> _needFills = new();
    private readonly List<Label> _needLabels = new();
    private readonly List<Label> _rungs = new();
    private readonly List<Label> _pickLabels = new();
    private CampaignRun? _run;
    private Control? _portrait;
    private Label? _name;
    private Label? _title;
    private Label? _about;
    private Label? _date;
    private Label? _purse;
    private Label? _state;
    private Label? _monthHead;
    private Label? _report;
    private Label? _techniqueSummary;
    private Button? _techniqueDetail;
    private Label? _nextStep;
    private Label? _ties;
    private Label? _due;
    private Label? _guide;
    private Label? _banner;
    private Panel? _picker;
    private Label? _pickHead;
    private Panel? _pickHighlight;
    private readonly List<(string Id, Button Button)> _shortcutButtons = new();
    private int _row;
    private int _picking = -1;
    private int _pickIndex;
    private int _pickScroll;
    private int _lastTick = -1;
    private int _heroShown = -1;

    /// <summary>Raised when the player sends the month on its way (Space or the gold button).</summary>
    public event Action? MonthSent;

    /// <summary>Raised when the screen closes, by any way.</summary>
    public event Action? Closed;

    internal Func<string, bool>? CanUseMapShortcut { get; init; }
    internal event Action<string>? MapShortcutChosen;
    internal event Action? TechniqueChosen;

    /// <summary>Whether the screen was opened by a new month (it then shows the banner and the ledger first).</summary>
    public bool NewMonth { get; private set; }

    public override void _Ready()
    {
        Position = new Vector2((640 - W) / 2f, (360 - H) / 2f);
        Size = new Vector2(W, H);
        MouseFilter = MouseFilterEnum.Stop;
        Widgets.Skin(this, "panel_title");
        Visible = false;

        // Three columns on wells: the person, the month, the road.
        AddChild(Widgets.Panel("well", new Vector2(6, 24), new Vector2(MidX - 12, H - 56), 0.75f));
        AddChild(Widgets.Panel("well", new Vector2(MidX - 4, 24), new Vector2(MidW + 8, H - 56), 0.75f));
        AddChild(Widgets.Panel("well", new Vector2(RightX - 4, 24), new Vector2(RightW + 8, H - 56), 0.75f));

        _date = Widgets.Text(string.Empty, TextStyle.Small, new Vector2(W - 330, 7), new Vector2(287, 12), UiPalette.CreamLo, HorizontalAlignment.Right);
        _date.TextOverrunBehavior = TextServer.OverrunBehavior.TrimEllipsis;
        AddChild(_date);
        _banner = Widgets.Text(string.Empty, TextStyle.Heading, new Vector2(10, 5), new Vector2(300, 14), UiPalette.GoldHi);
        AddChild(_banner);

        BuildPerson();
        BuildMonth();
        BuildRoad();

        _guide = Widgets.Text(string.Empty, TextStyle.Small, new Vector2(10, H - 60), new Vector2(W - 20, 12), UiPalette.Jade);
        _guide.ClipText = true;
        AddChild(_guide);
        BuildActions();
        PanelChrome.MakeDraggable(this, "hero");
        Button close = PanelChrome.CloseButton(W, "Q / Esc", () =>
        {
            Close();
            GameAudio.Play("bookClose", -8f, 100);
        });
        AddChild(close);

    }

    public void Open(CampaignRun run, bool newMonth)
    {
        _run = run ?? throw new ArgumentNullException(nameof(run));
        NewMonth = newMonth;
        _picking = -1;
        _lastTick = -1;
        Array.Fill(_slots, AgendaSlot.Free);
        if (run.PlannedAgenda is { } planned)
        {
            Array.Copy(planned, _slots, Math.Min(planned.Length, _slots.Length));
        }
        else if (run.Hero is { } hero && run.World.AgendaOf(hero.Id) is { } agenda)
        {
            Array.Copy(agenda.Slots, _slots, _slots.Length);
        }

        Visible = true;
        UiFx.PopIn(this);
        GameAudio.Play(newMonth ? "bookFlip1" : "bookOpen", -8f, 100);
        Refresh();
    }

    public void Close()
    {
        if (!Visible)
        {
            return;
        }

        Visible = false;
        _picking = -1;
        Closed?.Invoke();
    }

    /// <summary>Takes the keys while the screen is up; returns false for a map command, after closing so the map can answer it.</summary>
    public bool HandleKey(InputEventKey key)
    {
        ArgumentNullException.ThrowIfNull(key);
        if (!Visible || !key.Pressed || _run is null)
        {
            return false;
        }

        if (_picking >= 0)
        {
            switch (key.Keycode)
            {
                case Key.Up or Key.W:
                    MovePick(-1);
                    return true;
                case Key.Down or Key.S:
                    MovePick(+1);
                    return true;
                case Key.Pageup:
                    MovePick(-PickRows);
                    return true;
                case Key.Pagedown:
                    MovePick(+PickRows);
                    return true;
                case Key.Enter or Key.KpEnter or Key.Space or Key.E:
                    Choose(_picking, _choices[Math.Clamp(_pickIndex, 0, _choices.Count - 1)]);
                    _picking = -1;
                    Refresh();
                    return true;
                case Key.Escape or Key.Backspace or Key.Q:
                    _picking = -1;
                    Refresh();
                    return true;
                default:
                    return true;
            }
        }

        switch (key.Keycode)
        {
            case Key.Up or Key.W:
                _row = (_row + _slots.Length - 1) % _slots.Length;
                Refresh();
                return true;
            case Key.Down or Key.S:
                _row = (_row + 1) % _slots.Length;
                Refresh();
                return true;
            case Key.Left or Key.A:
                Cycle(_row, -1);
                return true;
            case Key.Right or Key.D:
                Cycle(_row, +1);
                return true;
            case Key.Enter or Key.KpEnter or Key.E:
                OpenPicker(_row);
                return true;
            case Key.R:
                Recommend();
                return true;
            case Key.Space:
                SendMonth();
                return true;
            case Key.Escape or Key.Q:
                Close();
                GameAudio.Play("bookClose", -8f, 100);
                return true;
            case Key.Key1 or Key.Key2 or Key.Key3:
                _row = (int)key.Keycode - (int)Key.Key1;
                OpenPicker(_row);
                return true;
            default:
                if (Hotkeys.Match(key, HotkeyScope.Map, HotkeyScope.HeroMap) is { } command
                    && CanUseMapShortcut?.Invoke(command) == true)
                {
                    // The map receives the original event, including any modifiers.
                    Close();
                    return false;
                }

                return true;
        }
    }

    /// <summary>Re-reads the world when its clock moved (or when asked), and keeps the picker's rows in step.</summary>
    public void Refresh()
    {
        if (!Visible || _run?.Hero is not { } hero)
        {
            return;
        }

        CampaignWorld world = _run.World;
        BuildChoices(world, hero);
        if (_heroShown != hero.Id)
        {
            _heroShown = hero.Id;
            ReplacePortrait(hero);
        }

        bool ticked = world.Tick != _lastTick;
        _lastTick = world.Tick;
        FillPerson(world, hero);
        FillMonth(world, hero);
        if (ticked || _ties!.Text.Length == 0)
        {
            FillRoad(world, hero);
        }

        foreach (var (id, button) in _shortcutButtons)
        {
            button.Visible = CanUseMapShortcut?.Invoke(id) == true;
        }

        FillPicker(world, hero);
    }

    // ---------------------------------------------------------------- building

    private void BuildPerson()
    {
        _name = Widgets.Text(string.Empty, TextStyle.Heading, new Vector2(LeftX + 66, 28), new Vector2(124, 14), UiPalette.Cream);
        _name.ClipText = true;
        AddChild(_name);
        _title = Widgets.Text(string.Empty, TextStyle.Small, new Vector2(LeftX + 66, 43), new Vector2(124, 12), UiPalette.Gold);
        _title.ClipText = true;
        AddChild(_title);
        _about = Widgets.Text(string.Empty, TextStyle.Small, new Vector2(LeftX + 66, 56), new Vector2(124, 26), UiPalette.CreamLo);
        _about.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        _about.ClipText = true;
        AddChild(_about);

        float y = 92;
        AddChild(Widgets.Text(Loc.T("능력"), TextStyle.Muted, new Vector2(LeftX, y), new Vector2(80, 12)));
        for (int a = 0; a < Character.AbilityCount; a++)
        {
            float row = y + 14 + a * 13;
            Label label = Widgets.Text(string.Empty, TextStyle.Small, new Vector2(LeftX, row), new Vector2(64, 12));
            AddChild(label);
            _abilityLabels.Add(label);
            (Panel track, ColorRect fill) = Widgets.Bar(new Vector2(LeftX + 66, row + 3), new Vector2(118, 7), AbilityColour(a));
            AddChild(track);
            _abilityFills.Add(fill);
        }

        y = 172;
        _purse = Widgets.Text(string.Empty, TextStyle.Small, new Vector2(LeftX, y), new Vector2(190, 38));
        _purse.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        AddChild(_purse);
        string[] needs = { Loc.T("허기"), Loc.T("피로"), Loc.T("시름") };
        Color[] colours = { UiPalette.Gold, UiPalette.Sky, UiPalette.Plum };
        for (int n = 0; n < needs.Length; n++)
        {
            float row = 214 + n * 12;
            Label label = Widgets.Text(needs[n], TextStyle.Small, new Vector2(LeftX, row), new Vector2(64, 12), UiPalette.Muted);
            AddChild(label);
            _needLabels.Add(label);
            (Panel track, ColorRect fill) = Widgets.Bar(new Vector2(LeftX + 66, row + 3), new Vector2(118, 6), colours[n]);
            AddChild(track);
            _needFills.Add(fill);
        }

        _state = Widgets.Text(string.Empty, TextStyle.Small, new Vector2(LeftX, 254), new Vector2(190, 40), UiPalette.CreamLo);
        _state.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        _state.ClipText = true;
        AddChild(_state);
    }

    private void BuildMonth()
    {
        _monthHead = Widgets.Text(string.Empty, TextStyle.Heading, new Vector2(MidX, 27), new Vector2(MidW, 14), UiPalette.GoldHi);
        _monthHead.ClipText = true;
        AddChild(_monthHead);
        string[] parts = { Loc.T("아침"), Loc.T("낮"), Loc.T("저녁") };
        for (int i = 0; i < _slots.Length; i++)
        {
            int index = i;
            float y = 44 + i * 40;
            Label time = Widgets.Text($"{i + 1}, {parts[i]} {CampaignWorld.AgendaHours[i]:00}{Loc.T("시")}", TextStyle.Small, new Vector2(MidX, y), new Vector2(MidW, 11), UiPalette.Muted);
            AddChild(time);
            Panel box = Widgets.Panel("card", new Vector2(MidX, y + 11), new Vector2(MidW, 15));
            box.MouseFilter = MouseFilterEnum.Stop;
            box.MouseDefaultCursorShape = CursorShape.PointingHand;
            box.GuiInput += e =>
            {
                if (e is InputEventMouseButton { Pressed: true } click)
                {
                    _row = index;
                    if (click.ButtonIndex == MouseButton.Left)
                    {
                        OpenPicker(index);
                    }
                    else if (click.ButtonIndex == MouseButton.Right)
                    {
                        Cycle(index, +1);
                    }
                }
            };
            AddChild(box);
            Label choice = Widgets.Text(string.Empty, TextStyle.Small, new Vector2(6, 1), new Vector2(MidW - 12, 12), UiPalette.Cream);
            choice.ClipText = true;
            box.AddChild(choice);
            Label detail = Widgets.Text(string.Empty, TextStyle.Small, new Vector2(MidX + 2, y + 27), new Vector2(MidW - 4, 12), UiPalette.CreamLo);
            detail.ClipText = true;
            AddChild(detail);
            _slotRows.Add((time, box, choice, detail));
        }

        AddChild(new ColorRect { Position = new Vector2(MidX, 166), Size = new Vector2(MidW, 1), Color = new Color(UiPalette.Line, 0.7f), MouseFilter = MouseFilterEnum.Ignore });
        _techniqueSummary = Widgets.Text(string.Empty, TextStyle.Small, new Vector2(MidX, 173), new Vector2(MidW, 15), UiPalette.Cream);
        _techniqueSummary.TextOverrunBehavior = TextServer.OverrunBehavior.TrimEllipsis;
        _techniqueSummary.MouseFilter = MouseFilterEnum.Pass;
        _techniqueSummary.Hide();
        AddChild(_techniqueSummary);
        _techniqueDetail = Widgets.Button(string.Empty, new Vector2(MidX, 170), new Vector2(MidW, 18), icon: "scroll", small: true);
        _techniqueDetail.ClipText = true;
        _techniqueDetail.Hide();
        _techniqueDetail.Pressed += () =>
        {
            if (_picking < 0 && CanUseMapShortcut?.Invoke("hero.market") == true)
                TechniqueChosen?.Invoke();
        };
        AddChild(_techniqueDetail);
        _report = Widgets.Text(string.Empty, TextStyle.Small, new Vector2(MidX, 170), new Vector2(MidW, 118));
        _report.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        _report.ClipText = true;
        AddChild(_report);

        // The picker lies over the month column while a part of the day is being chosen.
        _picker = Widgets.Panel("panel", new Vector2(MidX - 4, 24), new Vector2(MidW + 8, H - 56));
        _picker.Visible = false;
        AddChild(_picker);
        _pickHead = Widgets.Text(string.Empty, TextStyle.Heading, new Vector2(6, 3), new Vector2(MidW - 4, 14), UiPalette.GoldHi);
        _picker.AddChild(_pickHead);
        _pickHighlight = Widgets.Panel("card_selected", Vector2.Zero, new Vector2(MidW + 2, PickRow + 1));
        _picker.AddChild(_pickHighlight);
        for (int i = 0; i < PickRows; i++)
        {
            int row = i;
            Label label = Widgets.Text(string.Empty, TextStyle.Small, new Vector2(6, 20 + i * PickRow), new Vector2(MidW - 4, PickRow));
            label.ClipText = true;
            label.MouseFilter = MouseFilterEnum.Stop;
            label.MouseDefaultCursorShape = CursorShape.PointingHand;
            label.MouseEntered += () =>
            {
                _pickIndex = _pickScroll + row;
                Refresh();
            };
            label.GuiInput += e =>
            {
                if (e is InputEventMouseButton { Pressed: true, ButtonIndex: MouseButton.Left } && _picking >= 0 && _pickScroll + row < _choices.Count)
                {
                    Choose(_picking, _choices[_pickScroll + row]);
                    _picking = -1;
                    Refresh();
                }
                else if (e is InputEventMouseButton { Pressed: true, ButtonIndex: MouseButton.WheelUp })
                {
                    MovePick(-3);
                }
                else if (e is InputEventMouseButton { Pressed: true, ButtonIndex: MouseButton.WheelDown })
                {
                    MovePick(+3);
                }
            };
            _picker.AddChild(label);
            _pickLabels.Add(label);
        }

        Label hint = Widgets.Text(Loc.T("↑↓ 고르기, Enter 정하기, Esc 그만두기"), TextStyle.Small, new Vector2(6, H - 72), new Vector2(MidW, 12), UiPalette.Muted);
        _picker.AddChild(hint);
    }

    private void BuildRoad()
    {
        AddChild(Widgets.Text(Loc.T("신분의 사다리"), TextStyle.Heading, new Vector2(RightX, 27), new Vector2(RightW, 14), UiPalette.GoldHi));
        foreach (HeroStanding standing in Enum.GetValues<HeroStanding>())
        {
            Label rung = Widgets.Text(string.Empty, TextStyle.Small, new Vector2(RightX + 2, 43 + _rungs.Count * 11), new Vector2(RightW - 4, 11));
            rung.ClipText = true;
            AddChild(rung);
            _rungs.Add(rung);
        }

        _nextStep = Widgets.Text(string.Empty, TextStyle.Small, new Vector2(RightX, 134), new Vector2(RightW, 36), UiPalette.Jade);
        _nextStep.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        _nextStep.ClipText = true;
        AddChild(_nextStep);
        AddChild(Widgets.Text(Loc.T("인연"), TextStyle.Heading, new Vector2(RightX, 172), new Vector2(RightW, 14), UiPalette.GoldHi));
        _ties = Widgets.Text(string.Empty, TextStyle.Small, new Vector2(RightX, 187), new Vector2(RightW, 66));
        _ties.ClipText = true;
        AddChild(_ties);
        AddChild(Widgets.Text(Loc.T("일정"), TextStyle.Heading, new Vector2(RightX, 252), new Vector2(RightW, 14), UiPalette.GoldHi));
        _due = Widgets.Text(string.Empty, TextStyle.Small, new Vector2(RightX, 267), new Vector2(RightW, 36));
        _due.ClipText = true;
        AddChild(_due);
    }

    private void ReplacePortrait(Character hero)
    {
        _portrait?.QueueFree();
        Color trim = _run!.World.ServiceOf(hero) is var court && court >= 0
            ? new Color(_run.Content.GetCulture(_run.World.Factions[court].Culture).Palette.Base)
            : UiPalette.GoldLo;
        Texture2D? face = FaceArt.ForHud(PortraitArt.ForCharacter(_run.World, hero, _run.HeroId, 64)) ?? PortraitArt.General(hero.Culture, 64);
        _portrait = Widgets.Portrait(face, 52, trim, new Vector2(LeftX, 28));
        AddChild(_portrait);
        Heraldry.Shared.Badge(_portrait, _run.World, _run.Content, hero, new Vector2(52, 52), small: true);
    }

    // ---------------------------------------------------------------- filling

    private void FillPerson(CampaignWorld world, Character hero)
    {
        _banner!.Text = NewMonth ? Loc.F("{0}, 새 달이 밝았다", _run!.MonthName(world.Tick)) : Loc.T("내 장수");
        _date!.Text = $"{_run!.Clock(world.Tick)}, {_run.RegionName(world.LocationOf(hero))}";
        _name!.Text = hero.Shown();
        _title!.Text = StandingTitle(world, hero) + LineageLine(world, hero);
        int age = hero.AgeAt(world.Day, world.DaysPerYear);
        string house = hero.House >= 0 && hero.House < world.Houses.Count ? Loc.F("{0} 가문", world.Houses[hero.House].Name) : string.Empty;
        _about!.Text = $"{Loc.F("{0}세", age)}, {PeopleText.Sex(hero.Sex)}, {_run.Content.GetCulture(hero.Culture).Names.Local()}\n{PeopleText.Traits(hero)}  {house}";
        for (int a = 0; a < Character.AbilityCount; a++)
        {
            int value = world.EffectiveAbility(hero, (Ability)a);
            int aptitude = world.EffectiveAptitude(hero, (Ability)a);
            _abilityLabels[a].Text = $"{PeopleText.Ability((Ability)a)} {value}";
            _abilityLabels[a].TooltipText = Loc.F("자질 {0}/10", aptitude);
            _abilityFills[a].Size = new Vector2(Math.Max(1, 116f * value / Character.MaxAbility), _abilityFills[a].Size.Y);
        }

        string rank = hero.Faction >= 0 ? _run.RankTitle(hero) : Loc.T("관직 없음");
        int nextMerit = hero.Rank < Character.MaxRank ? Character.RankMerit[hero.Rank + 1] : hero.Merit;
        _purse!.Text = Loc.F("은 {0}, 명성 {1}, 공적 {2}/{3}", hero.Silver, hero.Fame, hero.Merit, nextMerit) + "\n"
            + Loc.F("{0}, 싸움 {1}번에 {2}번 이김", rank, hero.Battles, hero.Victories) + BandLine(world, hero);
        DailyRecord? daily = world.DailyOf(hero.Id);
        int[] needs = { daily?.Hunger ?? 0, daily?.Fatigue ?? 0, hero.Stress };
        for (int n = 0; n < needs.Length; n++)
        {
            int value = Math.Clamp(needs[n], 0, 100);
            _needFills[n].Size = new Vector2(Math.Max(1, 116f * value / 100f), _needFills[n].Size.Y);
            _needLabels[n].AddThemeColorOverride("font_color", value >= 70 ? UiPalette.Vermilion : UiPalette.Muted);
        }

        _state!.Text = StateLine(world, hero);
    }

    /// <summary>Which generation of the played line the hero is, and who founded it, from the second generation on.</summary>
    private string LineageLine(CampaignWorld world, Character hero)
    {
        List<LineageEntry> line = world.LineOf(hero.Id);
        return line.Count < 2 ? string.Empty : ", " + Loc.F("{0}대, 시조 {1}", line[^1].Generation, _run!.PersonName(line[0].Hero));
    }

    /// <summary>The band the hero captains: its men, how many are veterans, and whether a day of drill is open.</summary>
    private static string BandLine(CampaignWorld world, Character hero)
    {
        Army? band = hero.Army >= 0 ? world.ArmyById(hero.Army) : null;
        if (band is null || !band.IsAlive || band.General != hero.Id)
        {
            return string.Empty;
        }

        int men = 0;
        int veterans = 0;
        foreach (ArmySquad squad in band.Squads)
        {
            men += squad.Count;
            veterans += squad.Veterans;
        }

        string drill = world.DrillObstacle(hero) is null ? Loc.T(", 오늘 조련할 수 있다 (/ 전쟁)") : string.Empty;
        return "\n" + Loc.F("무리 {0}명, 노련병 {1}명", men, veterans) + drill;
    }

    private void FillMonth(CampaignWorld world, Character hero)
    {
        int left = world.MonthStart(world.Day) + world.MonthDays - world.Day;
        _monthHead!.Text = Loc.F("{0} 일과, {1}일 남음", _run!.MonthName(world.Tick), left);
        for (int i = 0; i < _slots.Length; i++)
        {
            (Label time, Panel box, Label choice, Label detail) = _slotRows[i];
            Widgets.Skin(box, i == _row ? "card_selected" : "card");
            choice.Text = (i == _row ? "▸ " : string.Empty) + SlotName(world, _slots[i]);
            string? why = world.AgendaObstacle(hero, _slots[i]);
            detail.Text = SlotDetail(world, hero, _slots[i]) + (why is null || why == "busy" ? string.Empty : "  ⚠ " + ObstacleText(why));
            detail.AddThemeColorOverride("font_color", why is null or "busy" ? UiPalette.CreamLo : UiPalette.Vermilion);
        }

        HeroAgenda? agenda = world.AgendaOf(hero.Id);
        var lines = new List<string>();
        if (_run.RecentHandover(hero) is { } handover)
        {
            lines.Add(Loc.F("{0}에게서 이야기를 이어받았다.", _run.PersonName(handover.Previous)));
            if (world.MissionOf(hero.Id) is { } mission)
            {
                lines.Add(Loc.F("맡은 일은 {0}, 목적지는 {1}이다.",
                    PeopleText.MissionName(mission.Kind), _run.RegionName(mission.Region)));
            }
            lines.Add(string.Empty);
        }

        PresentTechnique(world.GeneralTrainingOf(hero));

        if (agenda?.Last is { } last)
        {
            lines.Add(Loc.F("지난 달 결산, 일과 {0}번 했고 {1}번 걸렀다", last.Done, last.Skipped));
            var moved = new List<string>();
            AddDelta(moved, Loc.T("은전"), last.Silver);
            AddDelta(moved, Loc.T("명성"), last.Fame);
            AddDelta(moved, Loc.T("공적"), last.Merit);
            AddDelta(moved, Loc.T("시름"), last.Stress);
            AddDelta(moved, Loc.T("솜씨"), last.Skills);
            for (int a = 0; a < last.Abilities.Count; a++)
            {
                AddDelta(moved, PeopleText.Ability((Ability)a), last.Abilities[a]);
            }

            if (last.Victories > 0)
            {
                moved.Add(Loc.F("승리 {0}", last.Victories));
            }

            lines.Add(moved.Count > 0 ? string.Join(", ", moved) : Loc.T("달라진 것이 없다"));
            if (last.Met.Count > 0)
            {
                lines.Add(Loc.F("만난 사람: {0}", string.Join(", ", last.Met.Take(4).Select(_run.PersonName))));
            }
        }
        else
        {
            lines.Add(Loc.T("첫 달이다. 일과를 정하면 날마다 저절로 한다."));
            lines.Add(Loc.T("아침에는 몸과 머리를 닦고, 낮에는 벌고, 저녁에는 사람을 만나 보자."));
        }

        if (agenda is not null)
        {
            lines.Add(string.Empty);
            string skip = CampaignWorld.SkipCode(agenda.LastSkip) is { } code ? Loc.F(", 마지막으로 거른 까닭: {0}", ObstacleText(code)) : string.Empty;
            lines.Add(Loc.F("이번 달 {0}번 했고 {1}번 걸렀다{2}", agenda.Done, agenda.Skipped, skip));
            if (agenda.MetThisMonth.Count > 0)
            {
                lines.Add(Loc.F("이번 달 만난 사람: {0}", string.Join(", ", agenda.MetThisMonth.Take(4).Select(_run.PersonName))));
            }
        }

        _report!.Text = string.Join("\n", lines);
    }

    private void PresentTechnique(GeneralTraining? training)
    {
        bool openInTown = training is not null && CanUseMapShortcut?.Invoke("hero.market") == true;
        _techniqueDetail!.Visible = openInTown;
        _techniqueSummary!.Visible = training is not null && !openInTown;
        float offset = training is null ? 0f : 22f;
        _report!.Position = new Vector2(MidX, 170f + offset);
        _report.Size = new Vector2(MidW, 118f - offset);
        if (training is not { } technique)
            return;

        var skill = technique.Signature;
        string progress = technique.Learned ? GeneralSkillText.MasteryProgress(technique) : GeneralSkillText.PracticeProgress(technique);
        string text = Loc.F("{0}, {1}", skill.Names.Local(), progress);
        string effect = GeneralSkillText.Effect(skill);
        _techniqueDetail.Text = text;
        _techniqueDetail.TooltipText = $"{text}\n{effect}";
        _techniqueSummary.Text = text;
        _techniqueSummary.TooltipText = _techniqueDetail.TooltipText;
    }

    private void FillRoad(CampaignWorld world, Character hero)
    {
        HeroStanding now = world.StandingOf(hero);
        HeroStanding[] all = Enum.GetValues<HeroStanding>();
        for (int i = 0; i < all.Length; i++)
        {
            HeroStanding rung = all[i];
            bool here = rung == now;
            _rungs[i].Text = (here ? "▶ " : "   ") + StandingName(rung);
            _rungs[i].AddThemeColorOverride("font_color", here ? UiPalette.GoldHi : Climbed(now, rung) ? UiPalette.CreamLo : UiPalette.Muted);
        }

        _nextStep!.Text = NextStep(world, hero, now);
        _ties!.Text = Ties(world, hero);
        _due!.Text = Dues(world, hero);
        _guide!.Text = world.AgendaOf(hero.Id)?.Last is null
            ? Loc.T("R로 추천 일과를 받아 보고 Space로 달을 시작한다.")
            : Loc.T("1~3 일과 바꾸기, R 추천 일과, Space 달 시작, Q/Esc 돌아가기");
    }

    private void BuildActions()
    {
        HFlowContainer actions = PanelChrome.ActionBar(W, H, 0);
        AddChild(actions);
        foreach (string id in MapShortcuts)
        {
            HotkeyDef def = HotkeyTable.Find(id)!;
            // Enter belongs to the agenda picker while this screen is open.
            string? caption = id == "hero.town" ? null : Hotkeys.Caption(id);
            Button button = HotkeyButtons.Make(Loc.T(def.Label), keyCaption: caption);
            button.Pressed += () =>
            {
                if (CanUseMapShortcut?.Invoke(id) == true)
                {
                    Close();
                    MapShortcutChosen?.Invoke(id);
                }
            };
            _shortcutButtons.Add((id, button));
            actions.AddChild(button);
        }

        Button plan = HotkeyButtons.Make(Loc.T("추천 일과"), keyCaption: "R");
        plan.Pressed += Recommend;
        actions.AddChild(plan);
        Button back = HotkeyButtons.Make(Loc.T("돌아가기"), keyCaption: "Q");
        back.Pressed += Close;
        actions.AddChild(back);
        Button send = Widgets.Button(Loc.T("이 달을 보낸다") + "  Space", Vector2.Zero, Vector2.Zero, primary: true, small: true);
        send.CustomMinimumSize = new Vector2(0, 17);
        send.Pressed += SendMonth;
        actions.AddChild(send);
    }

    private void FillPicker(CampaignWorld world, Character hero)
    {
        if (_picker is null)
        {
            return;
        }

        _picker.Visible = _picking >= 0;
        if (_picking < 0)
        {
            return;
        }

        string[] parts = { Loc.T("아침"), Loc.T("낮"), Loc.T("저녁") };
        _pickHead!.Text = Loc.F("{0}에 할 일", parts[_picking]);
        _pickIndex = Math.Clamp(_pickIndex, 0, Math.Max(0, _choices.Count - 1));
        if (_pickIndex < _pickScroll)
        {
            _pickScroll = _pickIndex;
        }
        else if (_pickIndex >= _pickScroll + PickRows)
        {
            _pickScroll = _pickIndex - PickRows + 1;
        }

        for (int i = 0; i < PickRows; i++)
        {
            int index = _pickScroll + i;
            Label label = _pickLabels[i];
            if (index >= _choices.Count)
            {
                label.Text = string.Empty;
                continue;
            }

            AgendaSlot choice = _choices[index];
            string? why = world.AgendaObstacle(hero, choice);
            bool open = why is null or "busy" or "weary";
            label.Text = SlotName(world, choice) + "  " + SlotTag(world, hero, choice);
            label.AddThemeColorOverride("font_color", index == _pickIndex ? UiPalette.GoldHi : open ? UiPalette.Cream : UiPalette.Muted);
        }

        _pickHighlight!.Position = new Vector2(2, 19 + (_pickIndex - _pickScroll) * PickRow);
        if (_pickIndex < _choices.Count)
        {
            AgendaSlot hovered = _choices[_pickIndex];
            string? why = world.AgendaObstacle(hero, hovered);
            _report!.Text = string.Empty;
            _pickHead.TooltipText = SlotDetail(world, hero, hovered) + (why is null ? string.Empty : ", " + ObstacleText(why));
            _pickLabels[Math.Clamp(_pickIndex - _pickScroll, 0, PickRows - 1)].TooltipText = _pickHead.TooltipText;
        }
    }

    // ---------------------------------------------------------------- choosing

    private void BuildChoices(CampaignWorld world, Character hero)
    {
        if (_choices.Count > 0)
        {
            return;
        }

        _choices.Add(AgendaSlot.Free);
        _choices.Add(new AgendaSlot(AgendaKind.Serve));
        _choices.Add(new AgendaSlot(AgendaKind.Visit));
        _choices.Add(new AgendaSlot(AgendaKind.Rest));
        foreach (ActivityDef def in world.ActivityList
            .Where(d => !d.Story && !(d.Cost > 0 && d.Success.Any(e => e.Kind == LifeEffectKind.Item)))
            .OrderBy(d => Array.IndexOf(VenueOrder, d.Venue) is var v && v >= 0 ? v : VenueOrder.Length)
            .ThenBy(d => d.Crime ? 1 : 0))
        {
            _choices.Add(new AgendaSlot(AgendaKind.Activity, def.Id));
        }
    }

    private void OpenPicker(int slot)
    {
        _picking = slot;
        _pickIndex = Math.Max(0, _choices.IndexOf(_slots[slot]));
        _pickScroll = Math.Max(0, _pickIndex - PickRows / 2);
        GameAudio.Play("bookFlip1", -12f, 60);
        Refresh();
    }

    private void MovePick(int step)
    {
        _pickIndex = Math.Clamp(_pickIndex + step, 0, Math.Max(0, _choices.Count - 1));
        Refresh();
    }

    private void Cycle(int slot, int step)
    {
        if (_choices.Count == 0)
        {
            return;
        }

        int at = Math.Max(0, _choices.IndexOf(_slots[slot]));
        Choose(slot, _choices[(at + step + _choices.Count) % _choices.Count]);
        Refresh();
    }

    private void Choose(int slot, AgendaSlot choice)
    {
        _slots[slot] = choice;
        _run?.SetAgenda(_slots);
        GameAudio.Play("metalClick", -10f, 80);
    }

    /// <summary>A plan that fits where the hero stands on the ladder: train the best gift, earn or serve, and meet people.</summary>
    private void Recommend()
    {
        if (_run?.Hero is not { } hero)
        {
            return;
        }

        CampaignWorld world = _run.World;
        bool sworn = hero.Faction >= 0 && hero.Post != CharacterPost.Ruler;
        AgendaSlot train = SignaturePractice(world, hero)
            ?? BestOf(world, hero, TrainIds.Skip(Math.Min((int)hero.BestAbility(), TrainIds.Length - 1)).Take(1).Concat(TrainIds))
            ?? new AgendaSlot(AgendaKind.Rest);
        AgendaSlot work = BestOf(world, hero, WorkIds, maxHours: 8) ?? new AgendaSlot(AgendaKind.Rest);
        _slots[0] = sworn ? new AgendaSlot(AgendaKind.Serve) : train;
        _slots[1] = sworn ? train : work;
        _slots[2] = world.AgendaObstacle(hero, new AgendaSlot(AgendaKind.Visit)) is null ? new AgendaSlot(AgendaKind.Visit) : new AgendaSlot(AgendaKind.Rest);
        _run.SetAgenda(_slots);
        _run.Note(Loc.T("추천 일과를 받았다"));
        GameAudio.Play("bookFlip1", -10f, 60);
        Refresh();
    }

    private static AgendaSlot? SignaturePractice(CampaignWorld world, Character hero)
    {
        if (hero.Army >= 0 || world.GeneralTrainingOf(hero) is not { NextPracticeLevel: > 0 } training)
        {
            return null;
        }

        ActivityDef? lesson = world.ActivityList
            .Where(def => !def.Story && !def.Crime && def.Hours <= 8
                && hero.Silver >= def.Cost + def.Requires.MinSilver
                && def.PracticeGain(training.PracticeSkill.Id).Max > 0
                && world.ActivityOffered(hero, def))
            .OrderBy(def => def.Cost)
            .ThenByDescending(def => def.PracticeGain(training.PracticeSkill.Id).Min)
            .ThenBy(def => def.Hours)
            .FirstOrDefault();
        return lesson is null ? null : new AgendaSlot(AgendaKind.Activity, lesson.Id);
    }

    /// <summary>The first activity of the list the hero can do here, best chance first among those open.</summary>
    private static AgendaSlot? BestOf(CampaignWorld world, Character hero, IEnumerable<string> ids, int maxHours = 8)
    {
        AgendaSlot? best = null;
        int bestChance = -1;
        int order = 0;
        foreach (string raw in ids)
        {
            var id = ContentId.Parse(raw);
            if (!world.ActivityList.Any(d => d.Id == id))
            {
                continue;
            }

            ActivityDef def = world.ActivityList.First(d => d.Id == id);
            if (def.Hours > maxHours || hero.Silver < def.Cost + def.Requires.MinSilver || !world.ActivityOffered(hero, def))
            {
                continue;
            }

            // The first id asked for wins a tie: it is the hero's own best gift.
            int chance = (def.Check is null ? 100 : world.CheckChance(hero, def.Check)) - order++;
            if (chance > bestChance)
            {
                bestChance = chance;
                best = new AgendaSlot(AgendaKind.Activity, id);
            }
        }

        return best;
    }

    private void SendMonth()
    {
        _picking = -1;
        Close();
        MonthSent?.Invoke();
    }

    // ---------------------------------------------------------------- words

    private string SlotName(CampaignWorld world, AgendaSlot slot) => slot.Kind switch
    {
        AgendaKind.None => Loc.T("자유 (손수 한다)"),
        AgendaKind.Serve => Loc.T("출사, 관아에 나가 일한다"),
        AgendaKind.Visit => Loc.T("교유, 사람을 찾아간다"),
        AgendaKind.Rest => Loc.T("휴양, 쉬며 몸을 돌본다"),
        _ => slot.Activity is { } id && world.ActivityList.FirstOrDefault(d => d.Id == id) is { } def
            ? $"{def.Names.Local()}, {LifeText.Venue(def.Venue)}"
            : "?",
    };

    /// <summary>A short tag for the picker: the hours and the chance, or what stands in the way.</summary>
    private string SlotTag(CampaignWorld world, Character hero, AgendaSlot slot)
    {
        string? why = world.AgendaObstacle(hero, slot);
        if (why is not (null or "busy" or "weary"))
        {
            return ", " + ObstacleText(why);
        }

        return slot.Kind switch
        {
            AgendaKind.Activity when slot.Activity is { } id && world.ActivityList.FirstOrDefault(d => d.Id == id) is { } def =>
                Loc.F("{0}시간", def.Hours) + (def.Check is null ? string.Empty : $", {world.CheckChance(hero, def.Check)}%") + (def.Cost > 0 ? Loc.F(", 은 {0}", def.Cost) : string.Empty),
            AgendaKind.Serve => Loc.F("{0}시간", CampaignWorld.ServeHours),
            AgendaKind.Visit => Loc.F("{0}시간", CampaignWorld.VisitHours),
            AgendaKind.Rest => Loc.F("{0}시간", CampaignWorld.RestHours),
            _ => string.Empty,
        };
    }

    private string SlotDetail(CampaignWorld world, Character hero, AgendaSlot slot)
    {
        switch (slot.Kind)
        {
            case AgendaKind.Activity when slot.Activity is { } id && world.ActivityList.FirstOrDefault(d => d.Id == id) is { } def:
                string chance = def.Check is null ? string.Empty : $", {world.CheckChance(hero, def.Check)}%";
                string gains = world.GeneralTrainingOf(hero) is { NextPracticeLevel: > 0 } training
                    && def.PracticeGain(training.PracticeSkill.Id).Max > 0
                    ? LifeText.TrainingGains(world, def, training.PracticeSkill)
                    : LifeText.Effects(world, def.Success);
                return $"{Loc.F("{0}시간", def.Hours)}{chance}, {gains}";
            case AgendaKind.Serve:
                return Loc.F("공적 +1~2, 녹봉 은 {0}, 주군과 가까워진다", 1 + hero.Rank);
            case AgendaKind.Visit:
                return Loc.F("이 고을 사람 {0}명, 매력으로 사이 +1~4", world.CallablePeople(hero).Count);
            case AgendaKind.Rest:
                return Loc.T("피로 -15, 시름 -3");
            default:
                return Loc.T("이 때는 비워 두고 손수 움직인다");
        }
    }

    public static string ObstacleText(string code) => code switch
    {
        "army" => Loc.T("군사를 이끄는 중"),
        "weary" => Loc.T("너무 지쳤다"),
        "court" => Loc.T("섬기는 궁정이 없다"),
        "post" => Loc.T("군주는 출사하지 않는다"),
        "place" => Loc.T("섬기는 궁정의 땅이 아니다"),
        "nobody" => Loc.T("찾아갈 사람이 없다"),
        "late" => Loc.T("잠자리에 들 시각이다"),
        "other" => Loc.T("할 수 없다"),
        _ => LifeText.Obstacle(code),
    };

    private static void AddDelta(List<string> into, string name, int delta)
    {
        if (delta != 0)
        {
            into.Add($"{name} {LifeText.Signed(delta)}");
        }
    }

    public static string StandingName(HeroStanding standing) => standing switch
    {
        HeroStanding.Drifter => Loc.T("재야, 떠돌이"),
        HeroStanding.Chief => Loc.T("산채 두령"),
        HeroStanding.Captain => Loc.T("용병대장"),
        HeroStanding.Retainer => Loc.T("사관, 갓 섬긴 이"),
        HeroStanding.Officer => Loc.T("장수"),
        HeroStanding.Lord => Loc.T("영주, 봉토를 받은 이"),
        HeroStanding.Governor => Loc.T("태수"),
        _ => Loc.T("군주"),
    };

    private static bool Climbed(HeroStanding now, HeroStanding rung) =>
        rung < now && !(rung is HeroStanding.Chief or HeroStanding.Captain && now >= HeroStanding.Retainer);

    private string StandingTitle(CampaignWorld world, Character hero)
    {
        string standing = StandingName(world.StandingOf(hero));
        int court = world.ServiceOf(hero);
        return court >= 0 ? $"{_run!.FactionName(court)}, {standing}" : standing;
    }

    private string NextStep(CampaignWorld world, Character hero, HeroStanding now)
    {
        int fiefMerit = Character.RankMerit[Character.FiefRank];
        return now switch
        {
            HeroStanding.Drifter => Loc.T("고을 주인을 섬겨 사관이 되거나, 사람을 모아 용병대장이 될 수 있다."),
            HeroStanding.Chief => Loc.T("사면을 받고 궁정에 들어가면 그곳의 장수가 된다."),
            HeroStanding.Captain => Loc.T("의뢰를 맡아 급료와 명성을 얻거나, 궁정을 섬겨 장수가 될 수 있다."),
            HeroStanding.Retainer => Loc.F("다음: 출사와 임무로 공적 {0}/{1}을 채우면 장수로 오른다", hero.Merit, Character.RankMerit[2]),
            HeroStanding.Officer => Loc.F("다음: 공적 {0}/{1}이면 봉토를 받을 만하다, 싸움과 임무가 지름길", hero.Merit, fiefMerit),
            HeroStanding.Lord => Loc.T("다음: 주군의 신임을 얻어 고을을 맡거나, 명분을 쌓아 왕좌를 노린다 (C 궁정 → 음모)"),
            HeroStanding.Governor => Loc.T("다음: 왕좌는 이어받거나 명분 전쟁으로 빼앗는다"),
            _ => Loc.T("N 나라를 다스린다, 천하를 하나로"),
        };
    }

    private string Ties(CampaignWorld world, Character hero)
    {
        var lines = new List<(int Weight, string Line)>();
        var seen = new HashSet<int>();
        void Tie(int id, string role, int weight)
        {
            if (id < 0 || !seen.Add(id) || world.CharacterById(id) is not { IsAlive: true } other)
            {
                return;
            }

            int warmth = hero.RelationWith(id);
            lines.Add((weight, $"{role} {other.Shown()} {Warmth(warmth)}"));
        }

        if (world.ServiceOf(hero) is var court && court >= 0 && world.RulerOf(court) is { } ruler && ruler.Id != hero.Id)
        {
            Tie(ruler.Id, Loc.T("주군"), 1000);
        }

        if (world.SuccessionOf(hero) is { } heir)
        {
            Tie(heir.Person, heir.Source switch
            {
                SuccessionSource.Named => Loc.T("뒤를 이을 이(지명)"),
                SuccessionSource.HouseSeat => Loc.T("뒤를 이을 이(가문 지명)"),
                _ => Loc.T("뒤를 이을 이(관습)"),
            }, 950);
        }

        Tie(hero.Spouse, Loc.T("배우자"), 900);
        foreach (int sworn in hero.Sworn)
        {
            Tie(sworn, Loc.T("의형제"), 800);
        }

        var companions = new List<Character>();
        world.CompanionsOf(hero.Id, companions);
        foreach (Character companion in companions)
        {
            Tie(companion.Id, Loc.T("길벗"), 700);
        }

        foreach (int disciple in world.DisciplesOf(hero.Id))
        {
            Tie(disciple, Loc.T("제자"), 750);
        }

        if (world.MasterOf(hero.Id) is { } master)
        {
            Tie(master, Loc.T("스승"), 760);
        }

        Tie(hero.Nemesis, Loc.T("숙적"), 600);
        foreach (Relation relation in hero.Relations.OrderByDescending(r => Math.Abs(r.Value)).ThenBy(r => r.Other).Take(8))
        {
            Tie(relation.Other, relation.Value >= 0 ? Loc.T("아는 이") : Loc.T("껄끄러운 이"), Math.Abs(relation.Value));
        }

        return lines.Count == 0
            ? Loc.T("아직 아는 사람이 없다. 저녁 일과에 교유를 넣어 보자.")
            : string.Join("\n", lines.OrderByDescending(l => l.Weight).Take(5).Select(l => l.Line));
    }

    private static string Warmth(int value) => value switch
    {
        >= 60 => $"♥{value}",
        >= 20 => $"+{value}",
        > -20 => value.ToString(System.Globalization.CultureInfo.InvariantCulture),
        _ => $"✕{value}",
    };

    private string Dues(CampaignWorld world, Character hero)
    {
        var lines = new List<string>();
        if (hero.TravelTo >= 0)
        {
            int hours = Math.Max(1, (hero.ArriveTick - world.Tick) / CampaignWorld.TicksPerHour);
            lines.Add(Loc.F("{0}까지 가는 길, {1}시간", _run!.RegionName(hero.TravelTo), hours));
        }

        foreach (Mission mission in world.Missions)
        {
            if (mission.Assignee == hero.Id && mission.State == MissionState.Taken)
            {
                lines.Add(Loc.F("{0}, {1}일 남음", PeopleText.MissionName(mission.Kind), Math.Max(0, mission.DueDay - world.Day)));
            }
        }

        if (world.ArmyById(hero.Army) is { IsAlive: true, Employer: >= 0 } band && band.General == hero.Id)
        {
            lines.Add(Loc.F("{0}의 의뢰, {1}일 남음", _run!.FactionName(band.Employer), Math.Max(0, band.ContractUntil - world.Day)));
        }

        if (world.OathOf(hero.Id) is { } oath)
        {
            string name = _run!.Content.Oaths.FirstOrDefault(o => o.Id == oath.Oath)?.Names.Local() ?? Loc.T("서약");
            lines.Add(Loc.F("서약 {0}, {1}일 남음", name, Math.Max(0, oath.Until - world.Day)));
        }

        if (world.DailyOf(hero.Id) is { } daily && daily.LodgedUntilDay > world.Day)
        {
            lines.Add(Loc.F("묵을 방 {0}밤 남음", daily.LodgedUntilDay - world.Day));
        }

        return lines.Count == 0 ? Loc.T("매인 일이 없다") : string.Join("\n", lines.Take(3));
    }

    private string StateLine(CampaignWorld world, Character hero)
    {
        int where = world.LocationOf(hero);
        int owner = where >= 0 ? world.Regions[where].Owner : -1;
        string place = Loc.F("{0}, {1}의 땅", _run!.RegionName(where), _run.FactionName(owner));
        string doing = world.IsAsleep(hero) ? Loc.T("잠든 중")
            : hero.TravelTo >= 0 ? Loc.T("길 위")
            : hero.Army >= 0 && world.ArmyById(hero.Army) is { IsAlive: true } army ? Loc.F("군사 {0}명을 이끈다", army.Strength)
            : world.IsBusy(hero) ? Loc.F("일하는 중, {0}시간", Math.Max(1, world.BusyHoursLeft(hero) ))
            : Loc.T("한가하다");
        return $"{place}\n{doing}";
    }

    private static Color AbilityColour(int ability) => ability switch
    {
        0 => UiPalette.Vermilion,
        1 => UiPalette.Sky,
        2 => UiPalette.Gold,
        3 => UiPalette.Jade,
        _ => UiPalette.Plum,
    };
}
