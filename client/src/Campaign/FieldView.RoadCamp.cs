using Godot;
using Hanul.Client.Ui;
using Hanul.Shared.Time;
using Hanul.Sim.Campaign;
using Hanul.Sim.Campaign.People;

namespace Hanul.Client.Campaign;

public partial class FieldView
{
    private Button? _roadCampButton;
    private DoorCard? _roadCampCard;

    internal bool RoadCampOpen => _roadCampCard is { IsOpen: true };

    private void HideRoadCamp()
    {
        _roadCampCard?.Close();
        _roadCampButton?.Hide();
    }

    private void UpdateRoadCampButton(Character hero)
    {
        bool available = CanUseRoadControls && !_resuming && _run!.World.QuoteRoadCampChoices(hero).HasValue;
        if (_roadCampButton is null && available)
        {
            _roadCampButton = Widgets.Button(Loc.T("야영 계획"), Vector2.Zero, new Vector2(0, 16), small: true);
            _roadCampButton.Name = "RoadCampButton";
            _roadCampButton.Pressed += OpenRoadCamp;
            RoadActionRow().AddChild(_roadCampButton);
        }
        if (_roadCampButton is { } button)
            button.Visible = available;
    }

    private void OpenRoadCamp()
    {
        if (!CanUseRoadControls || _run?.Hero is not { } hero || _run.World.QuoteRoadCampChoices(hero) is not { } offer)
            return;

        if (_roadCampCard is null)
        {
            const float width = 340f;
            _roadCampCard = new DoorCard
            {
                Name = "RoadCampCard", CardWidth = width, SelectedHintHeight = 42f,
                Position = new Vector2((Width - width) * 0.5f, 48f), ZIndex = 5,
            };
            AddChild(_roadCampCard);
        }
        CancelFieldWalk();
        _moving = false;
        _run.Time.Hold(ClockHold.Encounter);
        _roadCampCard.Open(() => RoadCampCard(offer));
    }

    private (string, string, IReadOnlyList<DoorChoice>) RoadCampCard(RoadCampChoices openedFor)
    {
        CampaignRun run = _run!;
        CampaignWorld world = run.World;
        string title = Loc.T("야영 계획");
        if (run.Hero is not { } hero || world.QuoteRoadCampChoices(hero) is not { } quote
            || quote.Way != openedFor.Way || quote.Departure != openedFor.Departure)
            return (title, Loc.T("지금은 야영 계획을 바꿀 수 없다."), [new DoorChoice(Loc.T("닫기"), null, () => { })]);

        string plan = quote.RegularCamp is { } regular
            ? Loc.F("{0} 야영 예정", run.Clock(regular.Bedtime))
            : quote.DeferredBedtime.HasValue ? Loc.T("이번 밤에는 야영을 미루기로 했다.") : Loc.T("현재 예정된 야영 없음");
        int arrival = (int)Math.Min(int.MaxValue, (long)hero.ArriveTick + (quote.RegularCamp?.RestTicks ?? 0));
        string body = Loc.F("{0}\n예상 도착 {1}, 현재 피로 {2}", plan, run.Clock(arrival), world.DailyOf(hero.Id)!.Fatigue);
        var choices = new List<DoorChoice>(3);
        if (quote.ShortCamp is { } camp)
        {
            string rest = Loc.F("{0} 기상, 피로 {1}. 다시 출발하면 약 {2} 도착.",
                run.Clock(camp.Wake), camp.FatigueAfter, run.Clock(camp.Arrive));
            if (camp.Rough)
                rest += "\n" + Loc.T("길양식이 없으면 피로가 더디게 풀리고, 혼자 잘 때는 도둑을 조심해야 한다.");
            choices.Add(new DoorChoice(Loc.T("지금 짧게 야영한다"), null,
                () => run.ChooseRoadCamp(quote, RoadCampChoice.RestNow), rest));
        }

        if (quote.FatigueIfPressingOn is int fatigue && quote.RegularCamp is { } bedtime)
        {
            string road = Loc.F("약 {0} 도착, 피로 {1} 예상. 잠을 미루면 시름 +{2}.",
                run.Clock(hero.ArriveTick), fatigue, CampaignWorld.RoadPressOnStress);
            choices.Add(new DoorChoice(Loc.T("야영을 미루고 계속 간다"), null,
                () => run.ChooseRoadCamp(quote, RoadCampChoice.RidePastBedtime, bedtime.Bedtime), road));
        }
        else if (quote.DeferredBedtime is int deferred)
        {
            choices.Add(new DoorChoice(Loc.T("원래 야영 계획으로 돌아간다"), null,
                () => run.ChooseRoadCamp(quote, RoadCampChoice.RestoreBedtime, deferred)));
        }

        choices.Add(new DoorChoice(Loc.T("계획을 그대로 둔다"), null, () => { }));
        return (title, body, choices);
    }
}
