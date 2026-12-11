using System.Threading.Tasks;
using Godot;
using Hanul.Client.Ui;
using Hanul.Sim.Campaign;
using Hanul.Sim.Campaign.People;

namespace Hanul.Client.Campaign;

public partial class PeoplePanel
{
    private const int FamilyPage = 5;
    private int _familyLessonTick = -1;
    private int _familyLessonChild = -1;
    private int _familyHistoryChild = -1;
    private int _familySuccessorTick = -1;
    private bool _rememberedChildrenOpen;
    private bool _houseTiesOpen;
    private Control? _firstRememberedHeading;
    private Control? _firstExpandedMemory;

    private readonly record struct FamilyLesson(ChildhoodEpisode Episode, string? HearBlock, string? ResponsibilityBlock)
    {
        public bool Available => HearBlock is null || ResponsibilityBlock is null;
    }

    public void ShowFamily() => Turn(FamilyPage);

    public event Action<int>? HouseTieTalkRequested;

    internal void ShowFamily(int person)
    {
        _filter!.Text = string.Empty;
        Turn(FamilyPage);
        if (_rows!.GetNodeOrNull<Control>($"FamilyChild{person}") is { } card)
        {
            Control entry = card.GetChild<Control>(0);
            _ = RevealFamilyRow(entry.GetNodeOrNull<Control>("CurrentChildhoodLesson") ?? entry.GetChild<Control>(0));
        }
        else if (_rows.GetNodeOrNull<Control>($"SiblingReunion{person}") is { } reunion)
        {
            _ = RevealFamilyRow(reunion);
        }
    }

    private void BuildFamily(CampaignRun run)
    {
        CampaignWorld world = run.World;
        _firstRememberedHeading = null;
        _firstExpandedMemory = null;
        if (_familyLessonTick != world.Tick)
        {
            _familyLessonTick = -1;
        }
        if (_familySuccessorTick != world.Tick)
        {
            _familySuccessorTick = -1;
        }

        if (Self(run) is not { IsAlive: true } parent)
        {
            _summary!.Text = Loc.T("가족");
            return;
        }

        House? house = world.HouseOf(parent);
        _summary!.Text = house is null ? parent.Shown() : Loc.F("{0} 가문", house.Shown());
        HeroSuccession? succession = run.HeroMode ? world.SuccessionOf(parent) : null;
        int successor = run.HeroMode ? succession?.Person ?? -1 : house?.Heir ?? -1;
        BuildHousehold(run, parent, house, successor, succession);
        BuildTruceVisits(run);
        BuildHouseTies(run, parent);
        if (run.Hero?.Id == parent.Id)
            BuildSiblingReunions(run, parent);

        var lessons = world.ChildhoodLessonsFor(parent.Id).ToDictionary(episode => episode.Child, episode =>
            run.Actor?.Id == parent.Id
                ? new FamilyLesson(episode,
                    FamilyLessonObstacle(run, parent, episode, ChildhoodResponse.HearThem),
                    FamilyLessonObstacle(run, parent, episode, ChildhoodResponse.GiveResponsibility))
                : new FamilyLesson(episode, "state", "state"));
        Character[] family = world.People.Where(child => child.Mother == parent.Id || child.Father == parent.Id).ToArray();
        var children = family.Where(child => child.IsAlive)
            .Select(child => (Child: child, Lesson: lessons.TryGetValue(child.Id, out FamilyLesson lesson) ? (FamilyLesson?)lesson : null))
            .OrderByDescending(entry => entry.Lesson?.Available == true)
            .ThenByDescending(entry => entry.Lesson.HasValue)
            .ThenBy(entry => entry.Lesson.HasValue ? world.ChildhoodStageEndDay(entry.Child) : int.MaxValue)
            .ThenBy(entry => entry.Child.BirthDay).ThenBy(entry => entry.Child.Id).ToArray();
        if (family.Length == 0)
        {
            _rows!.AddChild(FamilyLabel(Loc.T("함께 지낼 자녀가 생기면 이곳에서 성장 기록을 볼 수 있다."), TextStyle.Small, UiPalette.Muted));
            return;
        }

        if (children.Length > 0)
        {
            string childCount = children.Length == 1 ? Loc.T("자녀 1명") : Loc.F("자녀 {0}명", children.Length);
            _rows!.AddChild(FamilyLabel(childCount, TextStyle.Body, UiPalette.CreamLo));
            int available = lessons.Values.Count(lesson => lesson.Available);
            if (available > 0 && _familyLessonTick < 0)
            {
                _rows.AddChild(FamilyLabel(Loc.F("지금 가르칠 수 있는 자녀 {0}명", available), TextStyle.Small, UiPalette.Jade));
            }

            foreach (var (child, lesson) in children)
            {
                BuildChildhoodCard(run, parent, child, lesson, child.Id == successor, succession?.Source);
            }
        }

        BuildRememberedChildren(run, parent, family);
    }

    private void BuildSiblingReunions(CampaignRun run, Character hero)
    {
        CampaignWorld world = run.World;
        var relatives = world.People.Where(person => person.IsAlive
            && (run.PendingSiblingReunion(person) is not null
                || world.SharedSiblingLesson(hero, person) is { Reunion: not SiblingReunionChoice.None })).ToArray();
        if (relatives.Length == 0)
            return;

        _rows!.AddChild(FamilyLabel(Loc.T("형제자매와의 재회"), TextStyle.Heading, UiPalette.GoldHi));
        foreach (Character relative in relatives)
        {
            var heading = new HBoxContainer { Name = $"SiblingReunion{relative.Id}" };
            heading.AddThemeConstantOverride("separation", 8);
            Button name = NameButton(relative.Id);
            name.CustomMinimumSize = new Vector2(150, 0);
            heading.AddChild(name);
            _rows.AddChild(heading);
            if (run.PendingSiblingReunion(relative) is not null)
            {
                Control place = FamilyPlace(run, relative, FamilyWhere(run, relative), TextStyle.Small, reunion: true);
                if (place is Label)
                    place.SizeFlagsHorizontal = SizeFlags.ExpandFill;
                heading.AddChild(place);
                int town = run.StationaryTownOf(relative);
                int here = run.StationaryTownOf(hero);
                if (town >= 0 && town == here && !world.CanRevisitSiblingLesson(hero, relative))
                    Add("    " + Loc.T("같은 고을에 있다. 둘 다 시간을 낼 수 있을 때 이야기할 수 있다."), UiPalette.Muted, wrap: true);
                else if (place is not Button && town >= 0 && here >= 0 && town != here && world.MayTravel(hero))
                    AddSiblingDirections(run, hero, relative, town);
            }
            AddSiblingReunion(world, hero, relative);
        }
    }

    private void AddSiblingDirections(CampaignRun run, Character hero, Character relative, int town)
    {
        if (run.AwaitingBattle is not null || run.AutoResolvingBattle is not null
            || run.World.SiblingRoadDirections(hero, relative, town).Count == 0)
        {
            Add("    " + Loc.T("지금 지도로 확인할 수 있는 길이 없다."), UiPalette.Muted, wrap: true);
            return;
        }

        Button ask = HotkeyButtons.Make(Loc.F("길을 물어본다, {0}시간", CampaignWorld.AskSiblingRoadHours), "map");
        ask.Name = $"AskSiblingRoad{relative.Id}";
        ask.SizeFlagsHorizontal = SizeFlags.ShrinkBegin;
        ask.TooltipText = Loc.T("고을 사람에게 가까운 육로를 물어 지도에 표시한다.");
        ask.Pressed += () =>
        {
            if (_run != run || _page != FamilyPage || run.Hero != hero || run.AwaitingBattle is not null
                || run.AutoResolvingBattle is not null || run.StationaryTownOf(relative) != town
                || run.World.SiblingRoadDirections(hero, relative, town).Count == 0)
            {
                Rebuild();
                return;
            }

            run.AskSiblingRoad(relative.Id, town);
            run.StepOnce();
            Rebuild();
        };
        _rows!.AddChild(ask);
    }

    private void BuildTruceVisits(CampaignRun run)
    {
        IReadOnlyList<CampaignRun.TruceVisit> visits = run.TruceVisits();
        if (visits.Count == 0)
            return;

        _rows!.AddChild(FamilyLabel(Loc.T("만료가 다가오는 가문 휴전"), TextStyle.Heading, UiPalette.GoldHi));
        foreach (CampaignRun.TruceVisit visit in visits)
        {
            string name = run.PersonName(visit.Person);
            string deadline = Loc.F("{0}에 휴전 종료", run.DayOf(visit.Ends * CampaignWorld.TicksPerDay));
            var entry = new VBoxContainer();
            entry.Name = $"HouseTruceVisit{visit.Person}";
            _rows.AddChild(entry);
            entry.AddChild(FamilyLabel(Loc.F("{0}, {1}", name, deadline), TextStyle.Body, UiPalette.Cream));

            string label = Loc.T("휴전 이야기를 꺼내기");
            if (visit.Trail is { } trail)
            {
                string town = run.RegionName(visit.Region);
                entry.AddChild(FamilyLabel(run.PersonTrailText(trail), TextStyle.Small, UiPalette.CreamLo));
                entry.AddChild(FamilyLabel(Loc.F("예상 이동 {0}, 그곳에 아직 있는지는 알 수 없다.",
                    TimeText.Duration(visit.TravelTicks)), TextStyle.Small, UiPalette.CreamLo));
                label = Loc.F("{0}까지 가는 길 보기", town);
            }

            Button button = HotkeyButtons.Make(label, visit.Trail is null ? "scroll" : "map");
            button.Name = $"SeekHouseTruce{visit.Person}";
            button.SizeFlagsHorizontal = SizeFlags.ShrinkBegin;
            button.Pressed += () =>
            {
                if (_run != run || !BookOpen || _page != FamilyPage)
                    return;
                if (!run.TruceVisits(refresh: true).Any(current => current.Person == visit.Person && current.Region == visit.Region
                    && current.Ends == visit.Ends && current.Trail == visit.Trail))
                {
                    Rebuild();
                    return;
                }

                if (visit.Trail is null)
                {
                    Close();
                    HouseTieTalkRequested?.Invoke(visit.Person);
                }
                else if (!OpenRoadDestination(run, visit.Region, reason: Loc.F("{0}의 행방을 찾아 휴전 논의, {1}", name, deadline)))
                {
                    Rebuild();
                }
            };
            entry.AddChild(button);
        }
    }

    private void BuildRememberedChildren(CampaignRun run, Character parent, IReadOnlyList<Character> family)
    {
        Character[] children = family.Where(child => !child.IsAlive)
            .OrderByDescending(child => child.DeathDay).ThenBy(child => child.Id).ToArray();
        if (children.Length == 0)
        {
            return;
        }

        Button toggle = Widgets.Button(_rememberedChildrenOpen ? Loc.T("먼저 떠난 자녀 접기")
            : Loc.F("먼저 떠난 자녀 {0}명", children.Length), Vector2.Zero, Vector2.Zero, small: true, padding: 4);
        toggle.SizeFlagsHorizontal = SizeFlags.ShrinkBegin;
        toggle.Pressed += () =>
        {
            _rememberedChildrenOpen = !_rememberedChildrenOpen;
            Rebuild();
            _ = RevealFamilyRow(_firstRememberedHeading);
        };
        _rows!.AddChild(toggle);
        if (_rememberedChildrenOpen)
        {
            foreach (Character child in children)
            {
                BuildChildhoodCard(run, parent, child, lesson: null, successor: false, successionSource: null);
            }
        }
    }

    private async Task RevealFamilyRow(Control? row)
    {
        if (row is null)
        {
            return;
        }

        // Wait for the rebuilt cards and scrollbar to settle before bringing the revealed record into view.
        SceneTree tree = GetTree();
        await ToSignal(tree, SceneTree.SignalName.ProcessFrame);
        await ToSignal(tree, SceneTree.SignalName.ProcessFrame);
        if (IsInstanceValid(this) && IsInstanceValid(row) && row.IsInsideTree() && BookOpen && _page == FamilyPage)
        {
            _scroll?.EnsureControlVisible(row);
        }
    }

    internal static string ChildhoodTimeLeft(CampaignRun run, Character child)
    {
        int end = run.World.ChildhoodStageEndDay(child);
        int days = end - run.World.Day;
        return days > 1 ? Loc.F("{0}일 남음", days)
            : Loc.F("{0} 남음", TimeText.Duration(Math.Max(0L, (long)end * CampaignWorld.TicksPerDay - run.World.Tick)));
    }

    internal static string? FamilyLessonObstacle(CampaignRun run, Character parent, ChildhoodEpisode episode, ChildhoodResponse response) =>
        run.World.ChildhoodLessonObstacle(parent, episode, response)
        ?? (run.InFields?.Invoke() == true ? "family_field" : null);

    private void BuildHousehold(CampaignRun run, Character parent, House? house, int successor, HeroSuccession? succession)
    {
        VBoxContainer card = FamilyCard(_rows!, "card", 8);
        var metrics = new HBoxContainer();
        metrics.AddThemeConstantOverride("separation", 10);
        card.AddChild(metrics);

        if (house is not null)
        {
            Metric(Loc.T("명망"), $"{house.Prestige}  {PeopleText.RankName(house.Rank)}", UiPalette.GoldHi);
            Metric(Loc.T("가문의 위업"), $"{house.Renown}", UiPalette.Cream);
            Metric(Loc.T("세대"), $"{house.Generations}", UiPalette.Cream);
        }
        Member(run.HeroMode ? Loc.T("계승 예정자") : Loc.T("가문 후계"), successor,
            succession is { } heir ? SuccessionReason(heir.Source) : null);
        Member(Loc.T("배우자"), parent.Spouse);

        void Member(string label, int id, string? reason = null)
        {
            if (run.World.CharacterById(id) is not { IsAlive: true } person)
            {
                Metric(label, Loc.T("없음"), UiPalette.Cream);
                return;
            }

            var cell = MetricCell(label);
            Button link = NameButton(id);
            link.CustomMinimumSize = new Vector2(76, 18);
            link.Alignment = HorizontalAlignment.Left;
            string place = FamilyWhere(run, person);
            link.TooltipText = place;
            cell.AddChild(link);
            cell.AddChild(FamilyPlace(run, person, place, TextStyle.Muted));
            if (reason is not null)
            {
                cell.AddChild(FamilyLabel(reason, TextStyle.Muted, UiPalette.CreamLo));
            }
        }

        void Metric(string label, string value, Color tone)
        {
            MetricCell(label).AddChild(FamilyLabel(value, TextStyle.Body, tone));
        }

        VBoxContainer MetricCell(string label)
        {
            var cell = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
            cell.AddThemeConstantOverride("separation", 1);
            cell.AddChild(FamilyLabel(label, TextStyle.Muted, UiPalette.Muted));
            metrics.AddChild(cell);
            return cell;
        }
    }

    private static string SuccessionReason(SuccessionSource source) => source switch
    {
        SuccessionSource.Named => Loc.T("직접 지명했다"),
        SuccessionSource.HouseSeat => Loc.T("가문에서 정한 후계"),
        SuccessionSource.Child => Loc.T("성년 자녀 중 맏이"),
        SuccessionSource.Spouse => Loc.T("배우자가 뒤를 잇는다"),
        SuccessionSource.Disciple => Loc.T("가장 먼저 들인 제자"),
        SuccessionSource.Sibling => Loc.T("성년 형제자매 중 맏이"),
        _ => Loc.T("의형제가 뒤를 잇는다"),
    };

    private static string FamilyWhere(CampaignRun run, Character person)
    {
        CampaignWorld world = run.World;
        int here = world.LocationOf(person);
        string place = run.RegionName(here);
        if (person.HeldBy >= 0 || world.IsJailed(person))
        {
            return Loc.F("{0}에 억류 중", place);
        }

        int destination = person.TravelTo;
        if (destination < 0 && (world.ArmyById(person.Army) ?? world.OfficerArmyOf(person)) is { IsAlive: true, Node: < 0 } army)
        {
            destination = army.EdgeTo;
        }
        return destination >= 0 ? Loc.F("이동 중, 목적지 {0}", run.RegionName(destination)) : place;
    }

    private void BuildChildhoodCard(CampaignRun run, Character parent, Character child, FamilyLesson? lesson,
        bool successor, SuccessionSource? successionSource)
    {
        CampaignWorld world = run.World;
        var entry = FamilyCard(_rows!, "card", 8);
        entry.GetParent().Name = $"FamilyChild{child.Id}";
        var heading = new HBoxContainer();
        heading.AddThemeConstantOverride("separation", 7);
        entry.AddChild(heading);
        if (!child.IsAlive)
        {
            _firstRememberedHeading ??= heading;
        }

        const int face = 30;
        Control portrait = Widgets.Portrait(FaceArt.ForHud(PortraitArt.ForCharacter(world, child, run.HeroId, 48)),
            face, UiPalette.Jade, Vector2.Zero, maxHeight: face, animate: false);
        portrait.CustomMinimumSize = new Vector2(face + 6, face + 6);
        heading.AddChild(portrait);
        var identity = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        identity.AddThemeConstantOverride("separation", 1);
        heading.AddChild(identity);
        string name = !successor ? child.Shown()
            : successionSource is null or SuccessionSource.Named or SuccessionSource.HouseSeat
                ? Loc.F("{0}, 후계", child.Shown())
                : Loc.F("{0}, 계승 예정", child.Shown());
        identity.AddChild(FamilyLabel(name, TextStyle.Heading, UiPalette.GoldHi));
        int age = child.AgeAt(child.IsAlive ? world.Day : child.DeathDay, world.DaysPerYear);
        string life = child.IsAlive ? Loc.F("{0}세, {1}", age, FamilyWhere(run, child))
            : Loc.F("{0}, {1}세에 세상을 떠났다.", run.DayText(child.DeathDay), age);
        identity.AddChild(FamilyPlace(run, child, life, TextStyle.Small));
        if (child.IsAlive && child.Post == CharacterPost.Child && child.Education >= 0 && child.Education < Character.AbilityCount)
        {
            identity.AddChild(FamilyLabel(Loc.F("교육 분야 {0}", PeopleText.Ability((Ability)child.Education)), TextStyle.Small, UiPalette.Sky));
        }
        else if (child.IsAlive && child.Post != CharacterPost.Child)
        {
            identity.AddChild(FamilyLabel(PeopleText.Post(child.Post), TextStyle.Small, UiPalette.CreamLo));
        }
        Button relation = Widgets.Button(Loc.T("관계도"), Vector2.Zero, new Vector2(58, 19), small: true);
        relation.CustomMinimumSize = new Vector2(58, 19);
        relation.SizeFlagsVertical = SizeFlags.ShrinkBegin;
        relation.Pressed += () => FocusOn(child.Id);
        if (child.IsAlive && run.HeroMode && _familySuccessorTick < 0 && world.SuccessorObstacle(parent, child) is null)
        {
            Button designate = Widgets.Button(Loc.T("후계로 지명"), Vector2.Zero, new Vector2(0, 19), small: true);
            designate.SizeFlagsVertical = SizeFlags.ShrinkBegin;
            designate.Pressed += () =>
            {
                if (_familySuccessorTick == world.Tick || run.HeroId != parent.Id || world.SuccessorObstacle(parent, child) is not null)
                {
                    Rebuild();
                    return;
                }

                _familySuccessorTick = world.Tick;
                run.NameSuccessor(child.Id);
                if (!run.Time.Running)
                {
                    run.StepOnce(wait: false);
                }
                Rebuild();
            };
            heading.AddChild(designate);
        }
        heading.AddChild(relation);

        ChildhoodEpisode[] history = world.ChildhoodOf(child.Id)
            .Where(episode => episode != lesson?.Episode)
            .OrderByDescending(episode => episode.Day).ThenByDescending(episode => episode.Stage).ToArray();
        if (lesson is { } current)
        {
            var memory = BuildChildhoodMemory(run, parent, entry, current.Episode);
            memory.GetParent().Name = "CurrentChildhoodLesson";
            int days = world.ChildhoodStageEndDay(child) - world.Day;
            if (days > 0)
            {
                int deadline = world.ChildhoodStageEndDay(child) * CampaignWorld.TicksPerDay;
                string until = run.CalendarDateWithYear(deadline, run.DayOf(deadline));
                string timing = Loc.F("{0} 전까지 이야기할 수 있다.", until) + " " + ChildhoodTimeLeft(run, child);
                memory.AddChild(FamilyLabel(timing,
                    TextStyle.Small, days <= 7 ? UiPalette.GoldHi : UiPalette.CreamLo));
            }
            if (world.PriorChildhoodLesson(current.Episode) is { } previous)
            {
                string teacher = PeopleText.Subject(run.PersonName(previous.Teacher));
                string earlier = previous.Response == ChildhoodResponse.HearThem
                    ? Loc.F("지난 성장기에는 {0} 아이의 이야기를 들어 주었다.", teacher)
                    : Loc.F("지난 성장기에는 {0} 아이에게 일을 맡겨 보았다.", teacher);
                memory.AddChild(FamilyLabel(earlier, TextStyle.Small, UiPalette.CreamLo));
            }
            ReadChildhoodChoices(run, parent, child, current, memory);
        }

        if (history.Length == 0 && lesson is null)
        {
            string noMemory = !child.IsAlive ? Loc.T("남은 성장 기록이 없다.")
                : age < CampaignWorld.FirstChildhoodAge ? Loc.F("{0}살부터 함께 겪은 일을 기억한다.", CampaignWorld.FirstChildhoodAge)
                : Loc.T("아직 함께 기억할 일이 없다.");
            entry.AddChild(FamilyLabel(noMemory, TextStyle.Muted, UiPalette.Muted));
            return;
        }

        if (history.Length == 0)
        {
            return;
        }

        bool expanded = _familyHistoryChild == child.Id;
        Button historyButton = Widgets.Button(expanded ? Loc.T("성장 기록 접기") : Loc.F("성장 기록 {0}건 보기", history.Length),
            Vector2.Zero, new Vector2(0, 22), small: true);
        historyButton.CustomMinimumSize = new Vector2(0, 22);
        historyButton.SizeFlagsHorizontal = SizeFlags.ShrinkBegin;
        historyButton.Pressed += () =>
        {
            _familyHistoryChild = expanded ? -1 : child.Id;
            Rebuild();
            _ = RevealFamilyRow(_firstExpandedMemory);
        };
        entry.AddChild(historyButton);

        if (expanded)
        {
            foreach (ChildhoodEpisode episode in history)
            {
                var memory = BuildChildhoodMemory(run, parent, entry, episode);
                _firstExpandedMemory ??= memory;
                if (episode.Response != ChildhoodResponse.Unresolved)
                {
                    string lessonText = episode.Teacher != child.Father && episode.Teacher != child.Mother
                        ? Loc.F("{0}에게서 ‘{1}’ 가르침을 받았다.", run.PersonName(episode.Teacher), ChildhoodChoice(episode.Response, episode.Example))
                        : Loc.F("고른 가르침은 ‘{0}’이다.", ChildhoodChoice(episode.Response, episode.Example));
                    memory.AddChild(FamilyLabel(lessonText, TextStyle.Small, UiPalette.Jade));
                    if (child.IsAlive)
                    {
                        memory.AddChild(FamilyLabel(ChildhoodOutcome(episode.Example, episode.Response), TextStyle.Small, UiPalette.CreamLo));
                    }
                }
                else
                {
                    string missed = child.IsAlive ? Loc.T("이 일을 이야기할 시기가 지났다.") : Loc.T("이 이야기는 나누지 못했다.");
                    memory.AddChild(FamilyLabel(missed, TextStyle.Muted, UiPalette.Muted));
                }
            }
        }
        else if (lesson is null)
        {
            entry.AddChild(FamilyLabel(Loc.F("최근 기억 ‘{0}’", ExampleName(history[0].Example)), TextStyle.Muted, UiPalette.Muted));
        }
    }

    private static VBoxContainer BuildChildhoodMemory(CampaignRun run, Character parent, Container entry, ChildhoodEpisode episode)
    {
        var memory = FamilyCard(entry, "well", 6);
        memory.AddChild(FamilyLabel(ExampleName(episode.Example), TextStyle.Body, UiPalette.Cream));
        if (episode.Example == ChildhoodExample.HouseholdLedger)
            memory.AddChild(FamilyLabel(Loc.T("쌀값을 적고 나니 남는 은이 얼마 없었다. 아이가 장부를 들여다보며 어디서부터 아끼면 좋겠느냐고 물었다."),
                TextStyle.Small, UiPalette.CreamLo));
        if (episode.Example == ChildhoodExample.HousePeace)
            memory.AddChild(FamilyLabel(Loc.T("부모가 혼인에 앞서 두 가문이 어떻게 화해했는지 서로 다르게 이야기했다. 아이가 두 사람에게 어느 이야기가 맞느냐고 물었다."),
                TextStyle.Small, UiPalette.CreamLo));
        string when = run.Clock(episode.Day * CampaignWorld.TicksPerDay);
        memory.AddChild(FamilyLabel($"{run.RegionName(episode.Region)} / {when}", TextStyle.Muted, UiPalette.Muted));
        if (episode.Witness != parent.Id)
        {
            memory.AddChild(FamilyLabel(Loc.F("{0} 곁에서 본 일이다.", run.PersonName(episode.Witness)), TextStyle.Muted, UiPalette.Muted));
        }
        return memory;
    }

    private void ReadChildhoodChoices(CampaignRun run, Character parent, Character child, FamilyLesson lesson, VBoxContainer memory)
    {
        if (!lesson.Available)
        {
            string reason = lesson.HearBlock switch
            {
                "family_apart" when child.TravelTo >= 0 => Loc.T("아이가 이동 중이다. 도착하면 만날 수 있다."),
                "family_apart" when child.HeldBy >= 0 || run.World.IsJailed(child) => Loc.T("아이가 억류되어 지금 만날 수 없다."),
                _ => ChildhoodReason(lesson.HearBlock),
            };
            memory.AddChild(FamilyLabel(reason, TextStyle.Small, UiPalette.CreamLo));
            if (lesson.HearBlock == "family_apart" && child.HeldBy < 0 && !run.World.IsJailed(child)
                && run.FamilyJourneyTicks(run.StationaryTownOf(child)) is int travel)
            {
                bool inTime = run.BeforeChildhoodDeadline(child, travel);
                string arrival = Loc.F("지금 여정을 시작하면 약 {0} 뒤 도착", TimeText.Duration(travel));
                memory.AddChild(FamilyLabel(arrival, TextStyle.Small, UiPalette.CreamLo));
                if (!inTime)
                    memory.AddChild(FamilyLabel(Loc.T("이야기를 나눌 수 있는 시기가 지난 뒤 도착할 것으로 보인다."),
                        TextStyle.Small, UiPalette.Vermilion));
            }
            else if (lesson.HearBlock == "busy" && run.World.LifeOf(parent.Id)?.BusyUntil is int until && until > run.World.Tick)
            {
                memory.AddChild(FamilyLabel(Loc.F("하던 일이 끝나기까지 약 {0} 남았다.", TimeText.Duration(until - run.World.Tick)),
                    TextStyle.Small, UiPalette.CreamLo));
            }
            return;
        }
        if (_familyLessonTick >= 0)
        {
            if (lesson.Episode.Child == _familyLessonChild)
            {
                memory.AddChild(FamilyLabel(Loc.T("가르침을 요청했다."), TextStyle.Small, UiPalette.CreamLo));
            }
            return;
        }

        var choices = new HBoxContainer();
        choices.AddThemeConstantOverride("separation", 8);
        memory.AddChild(choices);
        if (lesson.HearBlock is null)
        {
            AddChildhoodChoice(choices, parent, lesson.Episode, ChildhoodResponse.HearThem);
        }
        if (lesson.ResponsibilityBlock is null)
        {
            AddChildhoodChoice(choices, parent, lesson.Episode, ChildhoodResponse.GiveResponsibility);
        }
        else if (lesson.ResponsibilityBlock == "silver")
        {
            memory.AddChild(FamilyLabel(Loc.F("역할을 맡기려면 은 {0}이 필요하다.", CampaignWorld.ResponsibilitySilver),
                TextStyle.Muted, UiPalette.Muted));
        }

        foreach (SiblingChildhoodLesson sibling in run.World.SiblingChildhoodLessons(parent, lesson.Episode))
        {
            string name = run.PersonName(sibling.Teacher);
            Button option = HotkeyButtons.Make(Loc.F("{0}에게 가르침을 맡긴다", name), "book");
            option.SizeFlagsHorizontal = SizeFlags.ShrinkBegin;
            option.TooltipText = ChildhoodOutcome(lesson.Episode.Example, sibling.Response);
            option.Pressed += () => SubmitFamilyLesson(parent, lesson.Episode, sibling.Response, sibling);
            memory.AddChild(option);
            int hours = run.World.ChildhoodLessonHours(lesson.Episode, sibling.Teacher, sibling.Response);
            string terms = sibling.Response == ChildhoodResponse.HearThem
                ? Loc.F("{0} 이야기를 들어준다. {1}시간", PeopleText.Subject(name), hours)
                : Loc.F("{0} 일을 맡겨 본다. 은 {1}과 {2}시간을 들인다.", PeopleText.Subject(name),
                    CampaignWorld.ResponsibilitySilver, hours);
            memory.AddChild(FamilyLabel(terms, TextStyle.Small, UiPalette.CreamLo));
        }
    }

    private Control FamilyPlace(CampaignRun run, Character person, string caption, TextStyle style, bool reunion = false)
    {
        if (!TryFamilyVisit(run, person, out _))
        {
            return FamilyLabel(caption, style, UiPalette.CreamLo);
        }

        Button visit = Widgets.Button(caption, Vector2.Zero, Vector2.Zero, icon: "map", small: true, padding: 4);
        visit.Name = $"VisitFamilyPerson{person.Id}";
        visit.ClipText = true;
        visit.Alignment = HorizontalAlignment.Left;
        visit.TooltipText = Loc.F("{0} 만나러 가는 길", PeopleText.Object(person.Shown()));
        visit.Pressed += () =>
        {
            if (_run == run && _page == FamilyPage && (!reunion || run.PendingSiblingReunion(person) is not null)
                && TryFamilyVisit(run, person, out int current))
            {
                string? reason = run.PendingSiblingReunion(person)?.Reunion switch
                {
                    SiblingReunionChoice.RememberOnRoad when reunion => Loc.T("형제자매와 어릴 적 배운 일을 이어가는 길"),
                    _ when reunion => Loc.T("형제자매에게 어린 시절의 이야기를 꺼내는 길"),
                    _ => null,
                };
                OpenRoadDestination(run, current, reason: reason, visitPerson: person.Id);
            }
            else
            {
                Rebuild();
            }
        };
        return visit;
    }

    private bool TryFamilyVisit(CampaignRun run, Character person, out int destination)
    {
        destination = run.StationaryTownOf(person);
        return destination >= 0 && run.Hero is { IsAlive: true, TravelTo: < 0 } hero
            && run.World.LocationOf(hero) != destination && CanOpenRoadDestination(run, destination);
    }

    private void AddChildhoodChoice(HBoxContainer row, Character parent, ChildhoodEpisode episode, ChildhoodResponse response)
    {
        var column = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        column.AddThemeConstantOverride("separation", 2);
        row.AddChild(column);
        var action = new HBoxContainer();
        action.AddThemeConstantOverride("separation", 6);
        column.AddChild(action);
        Button option = Widgets.Button(ChildhoodChoice(response, episode.Example), Vector2.Zero, new Vector2(104, 20), small: true);
        option.CustomMinimumSize = new Vector2(104, 20);
        option.TooltipText = ChildhoodOutcome(episode.Example, response);
        option.Pressed += () => SubmitFamilyLesson(parent, episode, response);
        action.AddChild(option);

        int hours = _run!.World.ChildhoodLessonHours(episode, parent.Id, response);
        string cost = response == ChildhoodResponse.HearThem ? Loc.F("{0}시간", hours)
            : Loc.F("은 {0}, {1}시간", CampaignWorld.ResponsibilitySilver, hours);
        Label duration = FamilyLabel(cost, TextStyle.Muted, UiPalette.CreamLo);
        duration.AutowrapMode = TextServer.AutowrapMode.Off;
        duration.VerticalAlignment = VerticalAlignment.Center;
        action.AddChild(duration);
        column.AddChild(FamilyLabel(ChildhoodOutcome(episode.Example, response), TextStyle.Small, UiPalette.Cream));
        int usual = response == ChildhoodResponse.HearThem ? CampaignWorld.HearChildHours : CampaignWorld.ResponsibilityHours;
        if (hours < usual)
            column.AddChild(FamilyLabel(Loc.T("지난 가르침을 바탕으로 한 시간 일찍 마친다."), TextStyle.Small, UiPalette.Jade));
    }

    private void SubmitFamilyLesson(Character parent, ChildhoodEpisode episode, ChildhoodResponse response,
        SiblingChildhoodLesson? sibling = null)
    {
        CampaignRun run = _run!;
        bool available = sibling is { } other
            ? FamilyLessonObstacle(run, parent, episode, ChildhoodResponse.HearThem) is null
                && run.World.SiblingChildhoodLessons(parent, episode).Contains(other)
            : FamilyLessonObstacle(run, parent, episode, response) is null;
        if (_familyLessonTick == run.World.Tick || run.Actor?.Id != parent.Id || !available)
        {
            Rebuild();
            return;
        }

        _familyLessonTick = run.World.Tick;
        _familyLessonChild = episode.Child;
        run.TeachChildhood(episode, response, sibling);
        if (!run.Time.Running)
            run.StepOnce(wait: false);
        GameAudio.UiConfirm();
        Rebuild();
    }

    private static VBoxContainer FamilyCard(Container parent, string skin, int padding)
    {
        var panel = new PanelContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill, MouseFilter = MouseFilterEnum.Pass };
        panel.AddThemeStyleboxOverride("panel", UiKit.Box(skin, padding));
        var body = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill, MouseFilter = MouseFilterEnum.Pass };
        body.AddThemeConstantOverride("separation", 3);
        panel.AddChild(body);
        parent.AddChild(panel);
        return body;
    }

    private static Label FamilyLabel(string text, TextStyle style, Color color)
    {
        Label label = Widgets.Text(text, style, Vector2.Zero, color: color);
        label.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        return label;
    }

    private static string ChildhoodChoice(ChildhoodResponse response, ChildhoodExample example) => (example, response) switch
    {
        (ChildhoodExample.HousePeace, ChildhoodResponse.HearThem) => Loc.T("아이의 생각을 듣는다"),
        (ChildhoodExample.HousePeace, _) => Loc.T("두 이야기를 적게 한다"),
        (_, ChildhoodResponse.HearThem) => Loc.T("아이의 말을 듣는다"),
        _ => Loc.T("역할을 맡긴다"),
    };

    private static string ChildhoodReason(string? obstacle) => obstacle switch
    {
        "family_apart" => Loc.T("같은 고을에서 아이를 만나야 한다."),
        "family_field" => Loc.T("마을에 들어가 아이와 이야기를 나눌 수 있다."),
        _ => LifeText.Obstacle(obstacle),
    };

    private static string ChildhoodOutcome(ChildhoodExample example, ChildhoodResponse response) => (example, response) switch
    {
        (ChildhoodExample.Relief, ChildhoodResponse.HearThem) => Loc.T("성년이 되면 지혜와 연민이 자란다."),
        (ChildhoodExample.Smithing, ChildhoodResponse.HearThem) => Loc.T("성년이 되면 지혜와 호기심이 자란다."),
        (ChildhoodExample.WaterJourney, ChildhoodResponse.HearThem) => Loc.T("물길 이야기를 나누면 성년기에 지혜와 용기를 얻는다."),
        (ChildhoodExample.WaterJourney, _) => Loc.T("여행 수첩을 맡기면 성년기에 글공부와 명예가 자라고 가문의 명망도 오른다."),
        (ChildhoodExample.Relief, _) => Loc.T("구호 기록을 맡기면 성년기에 행정과 명예가 자라고 가문의 명망도 오른다."),
        (ChildhoodExample.HouseholdLedger, ChildhoodResponse.HearThem) => Loc.T("살림 걱정을 나누면 성년기에 지혜와 절제가 자란다."),
        (ChildhoodExample.HouseholdLedger, _) => Loc.T("장부와 심부름을 맡기면 성년기에 거래 기술과 명예가 자라고 가문의 명망도 오른다."),
        (ChildhoodExample.HousePeace, ChildhoodResponse.HearThem) => Loc.T("지혜와 연민이 자란다. 훗날 두 집안의 화해를 돕거나, 상속 때 다른 집안의 지지를 얻는 데 힘이 된다."),
        (ChildhoodExample.HousePeace, _) => Loc.T("글공부와 명예가 자라고 가문 명망도 오른다. 적어 둔 약속은 훗날 휴전을 청하거나 신앙을 지킬 때 도움이 된다."),
        _ => Loc.T("대장간 일을 맡기면 성년기에 대장 기술과 명예가 자라고 가문의 명망도 오른다."),
    };

    internal static string ExampleName(ChildhoodExample example) => example switch
    {
        ChildhoodExample.Relief => Loc.T("구휼을 지켜봄"),
        ChildhoodExample.WaterJourney => Loc.T("물길을 건넌 이야기"),
        ChildhoodExample.HouseholdLedger => Loc.T("가계 장부를 펼친 날"),
        ChildhoodExample.HousePeace => Loc.T("같은 화해, 두 가지 기억"),
        _ => Loc.T("대장간 일을 지켜봄"),
    };
}
