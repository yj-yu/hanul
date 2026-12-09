using Godot;
using Hanul.Client.Ui;
using Hanul.Shared.Time;
using Hanul.Sim.Campaign;
using Hanul.Sim.Campaign.People;

namespace Hanul.Client.Campaign;

public partial class FieldView
{
    private Button? _roadCampButton;
    private Button? _reportedRoadRetreatButton;

    private void UpdateReportedRoadRetreatButton(Character hero)
    {
        if (!CanUseRoadControls || _resuming || _run!.World.QuoteReportedRoadRetreat(hero) is not { } offer)
        {
            _reportedRoadRetreatButton?.Hide();
            return;
        }

        if (_reportedRoadRetreatButton is null)
        {
            _reportedRoadRetreatButton = Widgets.Button("", Vector2.Zero, new Vector2(0, 16), small: true);
            _reportedRoadRetreatButton.Name = "TurnBackOnRoadReport";
            _reportedRoadRetreatButton.Pressed += TurnBackOnRoadReport;
            RoadActionRow().AddChild(_reportedRoadRetreatButton);
        }
        _reportedRoadRetreatButton.Text = Loc.F("제보를 듣고 돌아가기 ({0})", TimeText.JourneyDuration(offer.ReturnTicks));
        _reportedRoadRetreatButton.TooltipText = Loc.F("산적 제보를 참고해 출발지인 {0}까지 돌아갑니다.", _run.RegionName(hero.Region));
        _reportedRoadRetreatButton.Show();
    }

    private void TurnBackOnRoadReport()
    {
        if (!CanUseRoadControls || _resuming || _run?.Hero is not { } hero
            || _run.World.QuoteReportedRoadRetreat(hero) is not { } offer)
            return;

        CancelFieldWalk();
        _moving = false;
        _run.TurnBackOnRoadReport(offer);
    }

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
                Name = "RoadCampCard", CardWidth = width, BodyMaxHeight = 80f, SelectedHintHeight = 56f,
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
        if (quote.RegularCamp.HasValue && world.ForecastRoadCampSupplies(hero, hero.TravelTo) is { } supplies)
            body += "\n" + run.RoadCampSupplyLine(supplies);
        var deadline = run.RoadCampDeadline(hero);
        string DeadlineHint(int legArrival)
        {
            if (deadline is not { } journey)
                return string.Empty;

            string town = run.RegionName(journey.Lead.Region);
            if (world.ForecastPinnedRoad(hero, journey.Stops, journey.Leg, world.Tick, legArrival) is not { } forecast)
                return "\n" + Loc.F("{0}까지 가는 길이 도중에 닫힐 전망이다.", town);

            long margin = world.RoadDeadlineMargin(journey.Lead, forecast.Ticks)!.Value;
            string outlook = margin switch
            {
                <= 0 => Loc.F("{0}에선 기한을 넘길 전망이다.", town),
                < CampaignWorld.TicksPerHour => Loc.F("{0}에서 기한까지 한 시간도 남지 않을 전망이다.", town),
                _ => Loc.F("{0}에서 기한까지 약 {1} 남을 전망이다.", town,
                    TimeText.JourneyDuration(margin / CampaignWorld.TicksPerHour * CampaignWorld.TicksPerHour)),
            };
            return "\n" + outlook;
        }

        body += DeadlineHint(arrival);
        var choices = new List<DoorChoice>(3);
        if (quote.ShortCamp is { } camp)
        {
            string rest = Loc.F("{0} 기상, 피로 {1}. 다시 출발하면 약 {2} 도착.",
                run.Clock(camp.Wake), camp.FatigueAfter, run.Clock(camp.Arrive));
            rest += DeadlineHint(camp.Arrive);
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
                () => run.ChooseRoadCamp(quote, RoadCampChoice.RidePastBedtime, bedtime.Bedtime), road + DeadlineHint(hero.ArriveTick)));
        }
        else if (quote.DeferredBedtime is int deferred)
        {
            int restoredArrival = (int)Math.Min(int.MaxValue, (long)hero.ArriveTick + (quote.RestoredCamp?.RestTicks ?? 0));
            string restored = DeadlineHint(restoredArrival).TrimStart('\n');
            choices.Add(new DoorChoice(Loc.T("원래 야영 계획으로 돌아간다"), null,
                () => run.ChooseRoadCamp(quote, RoadCampChoice.RestoreBedtime, deferred), restored));
        }

        choices.Add(new DoorChoice(Loc.T("계획을 그대로 둔다"), null, () => { }));
        return (title, body, choices);
    }
}
