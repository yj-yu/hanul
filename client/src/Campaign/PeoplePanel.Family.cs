using Godot;
using Hanul.Client.Ui;
using Hanul.Sim.Campaign;
using Hanul.Sim.Campaign.People;

namespace Hanul.Client.Campaign;

public partial class PeoplePanel
{
    private const int FamilyPage = 5;
    private int _familyLessonTick = -1;

    public void ShowFamily() => Turn(FamilyPage);

    private void BuildFamily(CampaignRun run)
    {
        CampaignWorld world = run.World;
        if (_familyLessonTick != world.Tick)
        {
            _familyLessonTick = -1;
        }

        if (Self(run) is not { IsAlive: true } parent)
        {
            _summary!.Text = Loc.T("가족");
            return;
        }

        House? house = world.HouseOf(parent);
        _summary!.Text = house is null ? parent.Shown() : Loc.F("{0} 가문", house.Shown());
        BuildHousehold(run, parent, house);

        int here = world.LocationOf(parent);
        var children = world.People.Where(child => child.IsAlive && (child.Mother == parent.Id || child.Father == parent.Id))
            .Select(child => (Child: child, Episodes: world.ChildhoodOf(child.Id).ToArray()))
            .OrderByDescending(entry => world.LocationOf(entry.Child) == here
                && entry.Episodes.Any(episode => episode.Stage == world.ChildhoodStageOf(entry.Child)))
            .ThenBy(entry => entry.Child.BirthDay).ThenBy(entry => entry.Child.Id).ToArray();
        if (children.Length == 0)
        {
            _rows!.AddChild(FamilyLabel(Loc.T("함께 지낼 자녀가 생기면 이곳에서 성장 기록을 볼 수 있다."), TextStyle.Small, UiPalette.Muted));
            return;
        }

        _rows!.AddChild(FamilyLabel(Loc.F("자녀 {0}명", children.Length), TextStyle.Body, UiPalette.CreamLo));
        foreach (var (child, episodes) in children)
        {
            BuildChildhoodCard(run, parent, child, episodes);
        }
    }

    private void BuildHousehold(CampaignRun run, Character parent, House? house)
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
        int successor = run.HeroMode ? run.World.NamedSuccessorOf(parent.Id) : house?.Heir ?? -1;
        Metric(Loc.T("후계"), FamilyPerson(successor), UiPalette.Cream);
        Metric(Loc.T("배우자"), FamilyPerson(parent.Spouse), UiPalette.Cream);

        string FamilyPerson(int id) => run.World.CharacterById(id) is { IsAlive: true } person ? person.Shown() : Loc.T("없음");

        void Metric(string label, string value, Color tone)
        {
            var cell = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
            cell.AddThemeConstantOverride("separation", 1);
            cell.AddChild(FamilyLabel(label, TextStyle.Muted, UiPalette.Muted));
            cell.AddChild(FamilyLabel(value, TextStyle.Body, tone));
            metrics.AddChild(cell);
        }
    }

    private void BuildChildhoodCard(CampaignRun run, Character parent, Character child, ChildhoodEpisode[] episodes)
    {
        CampaignWorld world = run.World;
        var entry = FamilyCard(_rows!, "card", 8);
        var heading = new HBoxContainer();
        heading.AddThemeConstantOverride("separation", 7);
        entry.AddChild(heading);

        const int face = 30;
        Control portrait = Widgets.Portrait(FaceArt.ForHud(PortraitArt.ForCharacter(world, child, run.HeroId, 48)),
            face, UiPalette.Jade, Vector2.Zero, maxHeight: face, animate: false);
        portrait.CustomMinimumSize = new Vector2(face + 6, face + 6);
        heading.AddChild(portrait);
        var identity = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        identity.AddThemeConstantOverride("separation", 1);
        heading.AddChild(identity);
        identity.AddChild(FamilyLabel(child.Shown(), TextStyle.Heading, UiPalette.GoldHi));
        int age = child.AgeAt(world.Day, world.DaysPerYear);
        identity.AddChild(FamilyLabel(Loc.F("{0}세, {1}", age, run.RegionName(world.LocationOf(child))), TextStyle.Small, UiPalette.CreamLo));
        if (child.Post == CharacterPost.Child && child.Education >= 0 && child.Education < Character.AbilityCount)
        {
            identity.AddChild(FamilyLabel(Loc.F("교육 분야 {0}", PeopleText.Ability((Ability)child.Education)), TextStyle.Small, UiPalette.Sky));
        }
        Button relation = Widgets.Button(Loc.T("관계도"), Vector2.Zero, new Vector2(58, 19), small: true);
        relation.CustomMinimumSize = new Vector2(58, 19);
        relation.SizeFlagsVertical = SizeFlags.ShrinkBegin;
        relation.Pressed += () => FocusOn(child.Id);
        heading.AddChild(relation);

        if (episodes.Length == 0)
        {
            string noMemory = age < CampaignWorld.FirstChildhoodAge
                ? Loc.F("{0}살부터 함께 겪은 일을 기억한다.", CampaignWorld.FirstChildhoodAge)
                : Loc.T("아직 함께 기억할 일이 없다.");
            entry.AddChild(FamilyLabel(noMemory, TextStyle.Muted, UiPalette.Muted));
            return;
        }

        foreach (ChildhoodEpisode episode in episodes)
        {
            var memory = FamilyCard(entry, "well", 6);
            memory.AddChild(FamilyLabel(ExampleName(episode.Example), TextStyle.Body, UiPalette.Cream));
            string when = run.Clock(episode.Day * CampaignWorld.TicksPerDay);
            memory.AddChild(FamilyLabel($"{run.RegionName(episode.Region)} / {when}", TextStyle.Muted, UiPalette.Muted));
            if (episode.Parent != parent.Id)
            {
                memory.AddChild(FamilyLabel(Loc.F("{0} 곁에서 본 일이다.", run.PersonName(episode.Parent)), TextStyle.Muted, UiPalette.Muted));
            }

            if (episode.Response != ChildhoodResponse.Unresolved)
            {
                string response = ChildhoodChoice(episode.Response);
                memory.AddChild(FamilyLabel(Loc.F("고른 가르침은 ‘{0}’이다.", response), TextStyle.Small, UiPalette.Jade));
                memory.AddChild(FamilyLabel(ChildhoodOutcome(episode.Example, episode.Response), TextStyle.Small, UiPalette.CreamLo));
            }
            else if (world.ChildhoodStageOf(child) == episode.Stage)
            {
                ReadChildhoodChoices(run, parent, episode, memory);
            }
            else
            {
                memory.AddChild(FamilyLabel(Loc.T("이 일을 이야기할 시기가 지났다."), TextStyle.Muted, UiPalette.Muted));
            }
        }
    }

    private void ReadChildhoodChoices(CampaignRun run, Character parent, ChildhoodEpisode episode, VBoxContainer memory)
    {
        const ChildhoodResponse hear = ChildhoodResponse.HearThem;
        const ChildhoodResponse give = ChildhoodResponse.GiveResponsibility;
        string? hearBlock = run.Actor?.Id == parent.Id ? run.World.ChildhoodLessonObstacle(parent, episode, hear) : "state";
        string? giveBlock = run.Actor?.Id == parent.Id ? run.World.ChildhoodLessonObstacle(parent, episode, give) : "state";
        bool pending = _familyLessonTick >= 0;
        if (pending || (hearBlock is not null && hearBlock == giveBlock))
        {
            memory.AddChild(FamilyLabel(pending ? Loc.T("가르침을 요청했다.") : ChildhoodReason(hearBlock), TextStyle.Small, UiPalette.CreamLo));
        }

        var choices = new HBoxContainer();
        choices.AddThemeConstantOverride("separation", 8);
        memory.AddChild(choices);
        AddChildhoodChoice(choices, parent, episode, hear, hearBlock, pending, hearBlock != giveBlock);
        AddChildhoodChoice(choices, parent, episode, give, giveBlock, pending, hearBlock != giveBlock);
    }

    private void AddChildhoodChoice(HBoxContainer row, Character parent, ChildhoodEpisode episode,
        ChildhoodResponse response, string? obstacle, bool pending, bool individualReason)
    {
        var column = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        column.AddThemeConstantOverride("separation", 2);
        row.AddChild(column);
        Button option = Widgets.Button(ChildhoodChoice(response), Vector2.Zero, new Vector2(0, 20), small: true);
        option.CustomMinimumSize = new Vector2(0, 20);
        option.Disabled = obstacle is not null || pending;
        option.TooltipText = obstacle is null ? ChildhoodOutcome(episode.Example, response) : ChildhoodReason(obstacle);
        option.Pressed += () =>
        {
            CampaignRun run = _run!;
            if (_familyLessonTick == run.World.Tick || run.Actor?.Id != parent.Id || run.World.ChildhoodLessonObstacle(parent, episode, response) is not null)
            {
                Rebuild();
                return;
            }

            _familyLessonTick = run.World.Tick;
            run.TeachChildhood(episode.Child, episode.Stage, response);
            if (!run.Time.Running)
            {
                run.StepOnce(wait: false);
            }
            GameAudio.UiConfirm();
            Rebuild();
        };
        column.AddChild(option);

        string cost = response == ChildhoodResponse.HearThem ? Loc.F("{0}시간", CampaignWorld.HearChildHours)
            : Loc.F("은 {0}, {1}시간", CampaignWorld.ResponsibilitySilver, CampaignWorld.ResponsibilityHours);
        column.AddChild(FamilyLabel(cost, TextStyle.Muted, UiPalette.CreamLo));
        column.AddChild(FamilyLabel(ChildhoodOutcome(episode.Example, response), TextStyle.Small, UiPalette.Cream));
        if (!pending && individualReason && obstacle is not null)
        {
            column.AddChild(FamilyLabel(ChildhoodReason(obstacle), TextStyle.Muted, UiPalette.Vermilion));
        }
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

    private static string ChildhoodChoice(ChildhoodResponse response) => response == ChildhoodResponse.HearThem
        ? Loc.T("아이의 말을 듣는다") : Loc.T("역할을 맡긴다");

    private static string ChildhoodReason(string? obstacle) => obstacle == "family_apart"
        ? Loc.T("같은 고을에서 아이를 만나야 한다.") : LifeText.Obstacle(obstacle);

    private static string ChildhoodOutcome(ChildhoodExample example, ChildhoodResponse response) => (example, response) switch
    {
        (ChildhoodExample.Relief, ChildhoodResponse.HearThem) => Loc.T("성년이 되면 지혜와 연민이 자란다."),
        (ChildhoodExample.Smithing, ChildhoodResponse.HearThem) => Loc.T("성년이 되면 지혜와 호기심이 자란다."),
        (ChildhoodExample.WaterJourney, ChildhoodResponse.HearThem) => Loc.T("물길 이야기를 나누면 성년기에 지혜와 용기를 얻는다."),
        (ChildhoodExample.WaterJourney, _) => Loc.T("여행 수첩을 맡기면 성년기에 글공부와 명예가 자라고 가문의 명망도 오른다."),
        (ChildhoodExample.Relief, _) => Loc.T("구호 기록을 맡기면 성년기에 행정과 명예가 자라고 가문의 명망도 오른다."),
        _ => Loc.T("대장간 일을 맡기면 성년기에 대장 기술과 명예가 자라고 가문의 명망도 오른다."),
    };

    internal static string ExampleName(ChildhoodExample example) => example switch
    {
        ChildhoodExample.Relief => Loc.T("구휼을 지켜봄"),
        ChildhoodExample.WaterJourney => Loc.T("물길을 건넌 이야기"),
        _ => Loc.T("대장간 일을 지켜봄"),
    };
}
