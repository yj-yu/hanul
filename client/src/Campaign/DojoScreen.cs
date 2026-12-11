using Godot;
using Hanul.Client.Ui;
using Hanul.Sim.Campaign;
using Hanul.Sim.Campaign.People;
using Hanul.Sim.Content;

namespace Hanul.Client.Campaign;

/// <summary>The local schools, their teachers, and the real decision to enrol or challenge.</summary>
internal sealed partial class DojoScreen : Panel
{
    private const int Width = 518;
    private const int Height = 284;
    private CampaignRun? _run;
    private int[] _halls = Array.Empty<int>();
    private int _selected;
    private int _region = -1;
    private int _commandAt = -1;
    private Ability? _requestedAbility;
    private ContentId? _requestedSchool;
    private string? _requestedTechnique;
    private DisplayState? _display;
    private string? _courseResult;
    private CampaignEvent? _completedCourse;
    internal event Action<string>? TechniqueReviewRequested;
    private VBoxContainer _rows = null!;
    private VBoxContainer _detail = null!;
    private Label _context = null!;
    private Label _training = null!;
    private Button _enrol = null!;
    private Button _challenge = null!;

    private readonly record struct DisplayState(int Hero, int Region, int Owner, int Day, int Silver,
        (int Valour, int Wisdom, int Command, int Governance, int Charm) Abilities,
        CharacterPost Post, int Course, bool Riding, bool Pending, bool Waiting);

    public override void _Ready()
    {
        Position = new Vector2((640 - Width) * 0.5f, (360 - Height) * 0.5f);
        Size = new Vector2(Width, Height);
        Widgets.Skin(this, "panel_title");
        Hide();
        AddChild(Widgets.Text(Loc.T("도장"), TextStyle.Heading, new Vector2(12, 8), color: UiPalette.GoldHi));
        _context = Widgets.Text(string.Empty, TextStyle.Small, new Vector2(12, 30), new Vector2(309, 13), UiPalette.Sky);
        _context.ClipText = true;
        AddChild(_context);
        _rows = ScrollColumn(new Vector2(10, 49), new Vector2(154, 182));
        Panel detailWell = Widgets.Panel("well", new Vector2(170, 48), new Vector2(337, 185));
        AddChild(detailWell);
        _detail = ScrollColumn(new Vector2(181, 57), new Vector2(313, 167));
        _training = Widgets.Text(string.Empty, TextStyle.Small,
            new Vector2(12, 242), new Vector2(214, 31), UiPalette.Jade);
        _training.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        AddChild(_training);
        _enrol = Widgets.Button(Loc.T("수련하기"), new Vector2(235, 240), new Vector2(127, 27), primary: true, icon: "sprout", small: true);
        _enrol.Pressed += PrimaryAction;
        AddChild(_enrol);
        _challenge = HotkeyButtons.Make(Loc.T("도장 깨기"), "star", "C");
        _challenge.Position = new Vector2(369, 240);
        _challenge.Size = new Vector2(137, 27);
        _challenge.Pressed += () => Confirm(challenge: true);
        AddChild(_challenge);
        AddRoadSchoolControls();
        PanelChrome.MakeDraggable(this, "dojo-training");
        AddChild(PanelChrome.CloseButton(Width, "Esc", Close));
    }

    private VBoxContainer ScrollColumn(Vector2 at, Vector2 size)
    {
        var scroll = new ScrollContainer
        {
            Position = at,
            Size = size,
            HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled,
        };
        AddChild(scroll);
        var column = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        column.AddThemeConstantOverride("separation", 5);
        scroll.AddChild(column);
        return column;
    }

    internal void Open(CampaignRun run, Ability? preferred = null, ContentId? school = null, string? technique = null)
    {
        DetachRun();
        _run = run;
        run.EventSeen += OnCourseEvent;
        _region = -1;
        _selected = 0;
        _commandAt = -1;
        _requestedAbility = preferred;
        _requestedSchool = school;
        _requestedTechnique = technique;
        _findingSchools = false;
        _display = null;
        _courseResult = null;
        _completedCourse = null;
        Show();
        Refresh();
    }

    internal void Close()
    {
        Hide();
        DetachRun();
    }

    public override void _ExitTree() => DetachRun();

    private void DetachRun()
    {
        if (_run is { } run)
        {
            run.EventSeen -= OnCourseEvent;
            run.StopTrainingWait();
            _run = null;
        }
    }

    internal void Refresh()
    {
        if (!Visible)
        {
            return;
        }
        if (_run?.Hero is not { IsAlive: true } hero)
        {
            Close();
            return;
        }
        CampaignWorld world = _run.World;
        int region = world.LocationOf(hero);
        if (region < 0 || region >= world.RegionCount)
        {
            Close();
            return;
        }
        DojoCourse? course = world.CourseOf(hero.Id);
        var shown = new DisplayState(hero.Id, region, world.Regions[region].Owner, world.Day, hero.Silver,
            (hero.Valour, hero.Wisdom, hero.Command, hero.Governance, hero.Charm),
            hero.Post, course?.DueDay ?? -1, hero.TravelTo >= 0, _commandAt == world.Tick, _run.WaitingForTraining);
        if (_display == shown)
        {
            return;
        }
        IReadOnlyList<int> halls = world.DojosAt(region);
        if (_region != region || !_halls.SequenceEqual(halls))
        {
            _halls = halls.ToArray();
            _selected = course is null ? PreferredHall(world, hero) : Array.IndexOf(_halls, world.DojoIndexOf(course.Dojo));
            _selected = Math.Max(0, _selected);
            _region = region;
        }
        _display = shown;
        _context.Text = Loc.F("{0}, {1}", _run.RegionName(region), _run.PersonName(hero.Id));
        _training.Text = course is not null && world.DojoIndexOf(course.Dojo) is int hall && hall >= 0
            ? Loc.F("수련 중, {0}, {1}일 남음", world.DojoDefs[hall].Names.Local(), Math.Max(0, course.DueDay - world.Day))
            : _courseResult ?? string.Empty;
        DrawHalls();
        DrawSelection();
    }

    private int PreferredHall(CampaignWorld world, Character hero)
    {
        if (_requestedSchool is { } school)
        {
            _requestedSchool = null;
            int index = Array.IndexOf(_halls, world.DojoIndexOf(school));
            if (index >= 0)
                return index;
        }
        if (_requestedAbility is not { } ability)
        {
            return 0;
        }
        _requestedAbility = null;
        int dojo = _halls.Where(hall => CampaignWorld.DojoAbility(world.DojoDefs[hall]) == ability)
            .OrderByDescending(hall => CampaignWorld.DojoGain(hero, world.DojoDefs[hall]))
            .ThenByDescending(hall => world.DojoDefs[hall].Cap)
            .FirstOrDefault(-1);
        return Array.IndexOf(_halls, dojo);
    }

    private void OnCourseEvent(CampaignEvent entry)
    {
        if (_run is not { Hero: { } hero } run || entry.CharacterA != hero.Id)
        {
            return;
        }
        if (entry.Kind == CampaignEventKind.TrainingBegun)
        {
            _courseResult = null;
            _completedCourse = null;
        }
        else if (entry.Kind == CampaignEventKind.TrainingCompleted && (uint)entry.Value < (uint)run.World.DojoDefs.Count)
        {
            string gains = run.DojoCourseGains(entry);
            _completedCourse = entry;
            _courseResult = gains.Length > 0 ? Loc.F("수련 완료, {0}", gains) : Loc.T("수련을 마쳤다");
        }
        else if (entry.Kind == CampaignEventKind.TrainingAbandoned)
        {
            _courseResult = Loc.T("수련이 중단되었다");
        }
        else
        {
            return;
        }
        _display = null;
    }

    private void DrawHalls()
    {
        Clear(_rows);
        for (int index = 0; index < _halls.Length; index++)
        {
            int slot = index;
            DojoDef hall = _run!.World.DojoDefs[_halls[index]];
            Button option = Widgets.Button(hall.Names.Local(), Vector2.Zero, Vector2.Zero,
                primary: index == _selected && !_findingSchools, small: true);
            option.CustomMinimumSize = new Vector2(0, 24);
            option.Alignment = HorizontalAlignment.Left;
            option.ClipText = true;
            option.TooltipText = hall.Names.Local();
            option.Pressed += () => Select(slot);
            _rows.AddChild(option);
        }
    }

    private void Select(int position)
    {
        if (_halls.Length == 0)
        {
            return;
        }
        int next = Math.Clamp(position, 0, _halls.Length - 1);
        if (next == _selected && !_findingSchools)
        {
            return;
        }
        _findingSchools = false;
        _selected = next;
        DrawHalls();
        DrawSelection();
        if (_rows.GetChild(_selected) is Control row && _rows.GetParent() is ScrollContainer scroll)
        {
            scroll.CallDeferred(ScrollContainer.MethodName.EnsureControlVisible, row);
        }
    }

    private void DrawSelection()
    {
        SetRoadSchoolControls();
        if (_findingSchools)
        {
            DrawRoadSchools();
            return;
        }
        Clear(_detail);
        _enrol.Disabled = _challenge.Disabled = true;
        _enrol.Text = Loc.T("수련하기");
        _enrol.TooltipText = _challenge.TooltipText = string.Empty;
        if (_run?.Hero is not { } hero || _halls.Length == 0)
        {
            AddLine(_detail, Loc.T("이 고을에는 도장이 없다"), TextStyle.Body, UiPalette.Muted);
            return;
        }
        CampaignWorld world = _run.World;
        int dojo = _halls[_selected];
        DojoDef hall = world.DojoDefs[dojo];
        Ability ability = CampaignWorld.DojoAbility(hall);
        string name = PeopleText.Ability(ability);
        int score = hero.Get(ability);
        int gain = CampaignWorld.DojoGain(hero, hall);
        int fee = CampaignWorld.DojoFee(hero, hall);
        int days = CampaignWorld.DojoDays(hero, hall);

        AddLine(_detail, hall.Names.Local(), TextStyle.Heading, UiPalette.GoldHi);
        AddLine(_detail, Loc.F("사범, {0}", hall.Master.Local()), TextStyle.Body, UiPalette.Sky);
        if (_completedCourse is { } completed && completed.Value == dojo
            && (completed.TechniqueAdvance?.Current ?? completed.TechniqueLearned) is { } skill)
        {
            string title = GeneralSkillText.GrowthHeadline(completed, skill);
            string change = GeneralSkillText.GrowthDetails(completed, skill);
            AddLine(_detail, change.Length > 0 ? $"{title}\n{change}" : title,
                TextStyle.Body, UiPalette.Jade);
            Button view = HotkeyButtons.Make(Loc.T("전투 기술 보기"));
            view.SizeFlagsHorizontal = SizeFlags.ShrinkBegin;
            view.Visible = _run.AwaitingBattle is null && _run.AutoResolvingBattle is null
                && _run.StationaryTownOf(hero) == _region;
            view.Pressed += () => TechniqueReviewRequested?.Invoke(skill.Id);
            _detail.AddChild(view);
        }
        var measures = new HBoxContainer();
        measures.AddThemeConstantOverride("separation", 5);
        _detail.AddChild(measures);
        Metric(measures, name,
            gain > 0 ? Loc.F("{0} → {1}", score, score + gain) : score.ToString(), gain > 0 ? UiPalette.Jade : UiPalette.Cream);
        Metric(measures, Loc.T("수련비"), Loc.F("은 {0}", fee), UiPalette.Cream);
        Metric(measures, Loc.T("기간"), Loc.F("{0}일", days), UiPalette.Cream);
        if (CurriculumText(world, hero, hall) is { } curriculum)
            AddLine(_detail, curriculum, TextStyle.Body, UiPalette.Jade);
        AddLine(_detail, hall.Text.Local(), TextStyle.Body, UiPalette.Cream);

        string? blocked = world.DojoObstacle(hero, dojo);
        string? challenge = world.HallChallengeObstacle(hero, dojo);
        if (challenge is null && ability == Ability.Valour && world.AspirationGoals(hero).Any(
                progress => progress.Goal.Measure == AspirationMeasure.Duels && !progress.Met))
        {
            string oath = _run.AspirationName(world.AspirationOf(hero.Id));
            AddLine(_detail, Loc.F("이 사범을 이기면 {0} 숙원에 승리 한 번이 더해진다.", oath), TextStyle.Small, UiPalette.Jade);
        }

        AddLine(_detail, Loc.T("고을을 떠나면 수련이 끊긴다"), TextStyle.Small, UiPalette.Muted);
        bool alreadyOrdered = _commandAt == world.Tick;
        _enrol.Disabled = blocked is not null || alreadyOrdered;
        _challenge.Disabled = challenge is not null || alreadyOrdered;
        if (blocked is not null)
        {
            string reason = TrainingObstacle(blocked, Math.Max(0, fee - hero.Silver));
            _enrol.TooltipText = reason;
            AddLine(_detail, reason, TextStyle.Small, UiPalette.GoldHi);
        }
        _challenge.TooltipText = ChallengeText(challenge);
        if (world.CourseOf(hero.Id) is { } course)
        {
            _enrol.Text = _run.WaitingForTraining ? Loc.T("대기 취소") : Loc.T("수련 끝까지 대기");
            _enrol.Disabled = hero.TravelTo >= 0 || world.LocationOf(hero) != course.Region;
            _enrol.TooltipText = string.Empty;
        }
        if (world.HallChallengeOf(hero.Id, hall.Id) is { } last)
        {
            AddLine(_detail, Loc.F("지난 겨루기, {0}", Loc.T(last.Won ? "승리" : "패배")),
                TextStyle.Small, last.Won ? UiPalette.Jade : UiPalette.GoldHi);
        }
    }

    private string? CurriculumText(CampaignWorld world, Character hero, DojoDef hall)
    {
        if (world.DojoPracticeOf(hero, hall) is not { } practice)
            return null;

        SkillDef skill = world.SkillList[practice.Skill];
        string line = Loc.F("{0} 수련 +{1}", skill.Names.Local(), practice.Points);
        if (world.GeneralTrainingForPractice(hero, skill.Id, _requestedTechnique) is { NextPracticeLevel: > 0 } training)
        {
            var preview = new TechniquePracticePreview(training.Practice, training.NextPractice, practice.Points, practice.Points);
            line += $"\n{training.Signature.Names.Local()} {GeneralSkillText.PracticeResult(training, preview)}";
        }
        return line;
    }

    private void PrimaryAction()
    {
        if (_run?.Hero is not { } hero)
        {
            return;
        }
        if (_run.WaitingForTraining)
        {
            _run.StopTrainingWait();
        }
        else if (_run.World.CourseOf(hero.Id) is not null)
        {
            _run.WaitForTraining();
        }
        else
        {
            Confirm(challenge: false);
        }
        Refresh();
    }

    private static void Metric(HBoxContainer parent, string name, string value, Color color)
    {
        var card = new PanelContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        card.AddThemeStyleboxOverride("panel", UiKit.Box("well", 4));
        var text = new VBoxContainer();
        text.AddThemeConstantOverride("separation", 1);
        parent.AddChild(card);
        card.AddChild(text);
        AddLine(text, name, TextStyle.Small, UiPalette.Muted);
        AddLine(text, value, TextStyle.Body, color);
    }

    private static void AddLine(VBoxContainer parent, string text, TextStyle style, Color color)
    {
        Label line = Widgets.Text(text, style, Vector2.Zero, color: color);
        line.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        parent.AddChild(line);
    }

    private static void Clear(VBoxContainer column)
    {
        foreach (Node child in column.GetChildren())
        {
            column.RemoveChild(child);
            child.QueueFree();
        }
    }

    private void Confirm(bool challenge)
    {
        if (_run?.Hero is not { } hero || _halls.Length == 0 || _commandAt == _run.World.Tick)
        {
            return;
        }
        CampaignWorld world = _run.World;
        int dojo = _halls[_selected];
        if (world.LocationOf(hero) != _region ||
            (challenge ? world.HallChallengeObstacle(hero, dojo) : world.DojoObstacle(hero, dojo)) is not null)
        {
            Refresh();
            return;
        }

        _commandAt = world.Tick;
        if (challenge)
        {
            _run.ChallengeHall(dojo);
        }
        else
        {
            _run.TrainAtDojo(dojo);
        }
        if (!_run.Time.Running)
        {
            _run.StepOnce();
        }
        _display = null;
        Refresh();
    }

    internal bool HandleKey(InputEventKey key)
    {
        if (HandleRoadSchoolKey(key))
        {
            return true;
        }
        if (_findingSchools)
        {
            return false;
        }
        switch (key.Keycode)
        {
            case Key.Escape:
                Close();
                return true;
            case Key.E when !key.ShiftPressed && !key.CtrlPressed && !key.AltPressed:
                return true;
            case Key.Up:
                Select(_selected - 1);
                return true;
            case Key.Down:
                Select(_selected + 1);
                return true;
            case Key.Enter or Key.KpEnter:
                if (!_enrol.Disabled)
                {
                    PrimaryAction();
                }
                return true;
            case Key.C when !key.CtrlPressed && !key.ShiftPressed && !key.AltPressed:
                if (!_challenge.Disabled)
                {
                    Confirm(challenge: true);
                }
                return true;
            default:
                return false;
        }
    }

    private static string TrainingObstacle(string reason, int missing) => reason switch
    {
        "busy" => Loc.T("이미 수련 중이다"),
        "taught" => Loc.T("이 사범에게서는 더 배울 것이 없다"),
        "silver" => Loc.F("수련비 은 {0}이 모자란다", missing),
        "travel" => Loc.T("고을에 도착한 뒤 도장을 이용할 수 있다"),
        _ => Loc.T("지금은 수련할 수 없다"),
    };

    private static string ChallengeText(string? reason) => reason switch
    {
        null => Loc.F("사범과 겨뤄 이기면 간판과 명성, 은을 얻는다. 지면 {0}일 뒤 다시 도전할 수 있다.", CampaignWorld.HallRematchDays),
        "busy" => Loc.T("수련 중에는 사범에게 겨루기를 청할 수 없다"),
        "weak" => Loc.F("사범이 상대해 주지 않는다 (그 능력 {0} 이상)", CampaignWorld.HallChallengeMinimum),
        "taken" => Loc.T("이 도장의 간판은 이미 가져왔다"),
        "soon" => Loc.F("진 도장에는 {0}일이 지나야 다시 청할 수 있다", CampaignWorld.HallRematchDays),
        "travel" => Loc.T("고을에 도착한 뒤 도장을 이용할 수 있다"),
        _ => Loc.T("지금은 겨룰 수 없다"),
    };
}
