using Godot;
using Hanul.Client.Ui;
using Hanul.Sim.Campaign;
using Hanul.Sim.Campaign.People;

namespace Hanul.Client.Campaign;

public partial class PeoplePanel
{
    private const int FamilyPage = 5;

    public void ShowFamily() => Turn(FamilyPage);

    private void BuildFamily(CampaignRun run)
    {
        CampaignWorld world = run.World;
        Character? parent = Self(run);
        if (parent is not { IsAlive: true })
        {
            return;
        }

        _summary!.Text = world.HouseOf(parent) is { } house
            ? Loc.F("{0} 가문 · 명망 {1}", house.Shown(), house.Prestige)
            : Loc.T("가족");
        Character[] children = world.People.Where(child => child.IsAlive && (child.Mother == parent.Id || child.Father == parent.Id))
            .OrderBy(c => c.BirthDay).ThenBy(c => c.Id).ToArray();
        if (children.Length == 0)
        {
            Add(Loc.T("함께 지낼 자녀가 생기면 이곳에서 성장 기록을 볼 수 있다."), UiPalette.Muted, wrap: true);
            return;
        }

        Add(Loc.T("여덟 살부터 함께 겪은 일을 남긴다. 선택한 가르침은 성년이 될 때 성장에 반영된다."), UiPalette.CreamLo, wrap: true);
        foreach (Character child in children)
        {
            var entry = new VBoxContainer();
            entry.AddThemeConstantOverride("separation", 2);
            _rows!.AddChild(entry);
            Add(Loc.F("{0} · {1}세 · {2}", child.Shown(), child.AgeAt(world.Day, world.DaysPerYear), run.RegionName(world.LocationOf(child))),
                UiPalette.GoldHi, wrap: true, entry: entry);
            if (child.Post == CharacterPost.Child && child.Education >= 0 && child.Education < Character.AbilityCount)
            {
                Add(Loc.F("교육 · {0}", PeopleText.Ability((Ability)child.Education)), UiPalette.CreamLo, entry: entry);
            }

            ChildhoodEpisode[] episodes = world.ChildhoodOf(child.Id).ToArray();
            if (episodes.Length == 0)
            {
                Add(Loc.T("아직 함께 기억할 일이 없다."), UiPalette.Muted, entry: entry);
                continue;
            }

            foreach (ChildhoodEpisode episode in episodes)
            {
                string when = run.Clock(episode.Day * CampaignWorld.TicksPerDay);
                Add($"{ExampleName(episode.Example)} ({run.RegionName(episode.Region)}, {when})", UiPalette.Cream, wrap: true, entry: entry);
                if (episode.Parent != parent.Id)
                {
                    Add(Loc.F("{0} 곁에서 본 일이다.", run.PersonName(episode.Parent)), UiPalette.Muted, entry: entry);
                }

                if (episode.Response != ChildhoodResponse.Unresolved)
                {
                    Add(ChildhoodOutcome(episode), UiPalette.Jade, wrap: true, entry: entry);
                }
                else if (world.ChildhoodStageOf(child) == episode.Stage)
                {
                    var choices = new HBoxContainer();
                    entry.AddChild(choices);
                    AddChildhoodButton(choices, parent, episode, ChildhoodResponse.HearThem, Loc.F("아이의 말을 듣는다 · {0}시간", CampaignWorld.HearChildHours));
                    AddChildhoodButton(choices, parent, episode, ChildhoodResponse.GiveResponsibility,
                        Loc.F("역할을 맡긴다 · 은 {0} · {1}시간", CampaignWorld.ResponsibilitySilver, CampaignWorld.ResponsibilityHours));
                }
                else
                {
                    Add(Loc.T("이 일을 이야기할 시기가 지났다."), UiPalette.Muted, entry: entry);
                }
            }
        }
    }

    private void AddChildhoodButton(HBoxContainer row, Character parent, ChildhoodEpisode episode, ChildhoodResponse response, string label)
    {
        string? obstacle = _run!.World.ChildhoodLessonObstacle(parent, episode, response);
        Button option = HotkeyButtons.Make(label);
        option.Disabled = obstacle is not null;
        option.TooltipText = obstacle switch
        {
            null => ChildhoodOutcome(episode with { Response = response }),
            "family_apart" => Loc.T("같은 고을에서 아이를 만나야 한다."),
            _ => LifeText.Obstacle(obstacle),
        };
        option.Pressed += () =>
        {
            _run!.TeachChildhood(episode.Child, episode.Stage, response);
            _run.StepOnce();
            Rebuild();
        };
        row.AddChild(option);
    }

    private static string ChildhoodOutcome(ChildhoodEpisode episode) => (episode.Example, episode.Response) switch
    {
        (ChildhoodExample.Relief, ChildhoodResponse.HearThem) => Loc.T("아이의 말을 들음 · 성년기 지혜와 연민"),
        (ChildhoodExample.Smithing, ChildhoodResponse.HearThem) => Loc.T("아이의 말을 들음 · 성년기 지혜와 호기심"),
        (ChildhoodExample.WaterJourney, ChildhoodResponse.HearThem) => Loc.T("물길 이야기를 나누면 성년기에 지혜와 용기를 얻는다."),
        (ChildhoodExample.WaterJourney, _) => Loc.T("여행 수첩을 맡기면 성년기에 글공부와 명예가 자라고 가문의 명망도 오른다."),
        (ChildhoodExample.Relief, _) => Loc.T("구호 기록을 맡김 · 성년기 행정과 명예, 가문 명망"),
        _ => Loc.T("대장간 일을 맡김 · 성년기 대장 기술과 명예, 가문 명망"),
    };

    internal static string ExampleName(ChildhoodExample example) => example switch
    {
        ChildhoodExample.Relief => Loc.T("구휼을 지켜봄"),
        ChildhoodExample.WaterJourney => Loc.T("물길을 건넌 이야기"),
        _ => Loc.T("대장간 일을 지켜봄"),
    };
}
