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
            _reportedRoadRetreatButton.Pressed += OpenReportedRoadReview;
            RoadActionRow().AddChild(_reportedRoadRetreatButton);
        }
        _reportedRoadRetreatButton.Text = Loc.T("산적 제보와 우회로");
        _reportedRoadRetreatButton.TooltipText = Loc.F("{0}까지 돌아가는 데 약 {1}이 걸립니다.",
            _run.RegionName(hero.Region), TimeText.JourneyDuration(offer.ReturnTicks));
        _reportedRoadRetreatButton.Show();
    }

    internal Action? RoadDetourPinned { get; set; }

    private void OpenReportedRoadReview()
    {
        if (!CanUseRoadControls || _resuming || _run?.Hero is not { } hero
            || _run.World.QuoteReportedRoadRetreat(hero) is not { } offer)
            return;

        CampaignRun.ReportedRoadReview review = _run.ReviewReportedRoad(hero, offer);
        OpenRoadDecision(() => ReportedRoadCard(offer, review));
    }

    private (string, string, IReadOnlyList<DoorChoice>) ReportedRoadCard(ReportedRoadRetreat offered,
        CampaignRun.ReportedRoadReview review)
    {
        CampaignRun run = _run!;
        string title = Loc.T("산적 제보와 우회로");
        if (run.Hero is not { } hero || run.World.QuoteReportedRoadRetreat(hero) != offered)
            return (title, Loc.T("지금은 제보를 따라 되돌아갈 수 없다."),
                [new DoorChoice(Loc.T("닫기"), null, () => { })]);

        string home = run.RegionName(hero.Region);
        string town = run.RegionName(review.Destination);
        string body = Loc.F("이 길에 산적 제보가 있다. 되돌아가면 {0}에 {1}쯤 도착한다.",
            home, ArrivalClock(run, run.World.Tick + offered.ReturnTicks));
        var choices = new List<DoorChoice>(3)
        {
            new(WithDeadline(Loc.T("현재 경로 유지"), review.Onward), null, () => { }, ArrivalText(review.Onward)),
        };
        if (review.Detour is { } detour)
        {
            string hint = ArrivalText(review.AfterRetreat) + "\n" + Loc.F("{0} 경유, 통행세 은 {1}",
                run.RegionName(detour.Regions[0]), detour.GateToll);
            if (detour.ReportedLegs > 0)
                hint += "\n" + Loc.F("우회로에도 산적 제보가 {0}구간 있다.", detour.ReportedLegs);
            string label = WithDeadline(Loc.T("되돌아가 우회로를 저장한다"), review.AfterRetreat);
            if (review.Onward is { } onward && review.AfterRetreat is { DeadlineMargin: null } after && after.Tick != onward.Tick)
            {
                int difference = after.Tick - onward.Tick;
                string change = difference < 0 ? Loc.F("약 {0} 빠름", TimeText.JourneyDuration(-difference))
                    : Loc.F("약 {0} 늦음", TimeText.JourneyDuration(difference));
                label = Loc.F("{0} ({1})", label, change);
            }
            choices.Add(new DoorChoice(label, null, () => TurnBack(detour), hint));
        }
        else
        {
            body += "\n" + Loc.T("알려진 길에는 이 구간을 피하는 우회로가 없다.");
        }
        choices.Add(new DoorChoice(Loc.F("{0}까지만 돌아간다", home), null, () => TurnBack(null)));
        return (title, body, choices);

        void TurnBack(RoadItinerary? route)
        {
            if (run.TurnBackOnRoadReport(offered, route) && route.HasValue)
                RoadDetourPinned?.Invoke();
        }

        static string WithDeadline(string choice, RoadCampArrival? estimate) =>
            estimate?.DeadlineMargin is long margin
                ? Loc.F("{0} ({1})", choice, margin > 0 ? Loc.T("기한에 맞음") : Loc.T("기한을 넘김"))
                : choice;

        string ArrivalText(RoadCampArrival? estimate)
        {
            if (estimate is not { } arrival)
                return Loc.F("{0}까지의 도착 시각을 계산할 수 없다.", town);
            string result = Loc.F("{0} 예상 도착 {1}", town, ArrivalClock(run, arrival.Tick));
            if (arrival.DeadlineMargin is long margin)
                result += "   " + (margin > 0 ? Loc.T("기한에 맞음") : Loc.T("기한을 넘김"));
            if (arrival.SeasonalWait is { } wait)
                result += "\n" + Loc.F("{0}에서 {1}까지 길이 열리기를 기다린다.", run.RegionName(wait.From), ArrivalClock(run, wait.Departure));
            return result;
        }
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

        OpenRoadDecision(() => RoadCampCard(offer));
    }

    private void OpenRoadDecision(Func<(string, string, IReadOnlyList<DoorChoice>)> card)
    {
        if (_roadCampCard is null)
        {
            const float width = 340f;
            _roadCampCard = new DoorCard
            {
                Name = "RoadCampCard", CardWidth = width, BodyMaxHeight = 80f, SelectedHintHeight = 56f,
                Position = new Vector2((Width - width) * 0.5f, 42f), ZIndex = 5,
            };
            AddChild(_roadCampCard);
        }
        CancelFieldWalk();
        _moving = false;
        _run!.Time.Hold(ClockHold.Encounter);
        _roadCampCard.Open(card);
    }

    private static string ArrivalClock(CampaignRun run, int tick) => run.CalendarDateWithYear(tick, run.Clock(tick));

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
        var journey = run.PinnedCampJourney(hero);
        string town = run.RegionName(journey is { } pinned ? pinned.Stops[^1] : hero.TravelTo);
        RoadCampArrival? baseline = Estimate(arrival);
        string body = Loc.F("{0}, 현재 피로 {1}", plan, world.DailyOf(hero.Id)!.Fatigue) + "\n" + ArrivalText(baseline);
        if (quote.RegularCamp.HasValue && world.ForecastRoadCampSupplies(hero, hero.TravelTo) is { } supplies)
            body += "\n" + run.RoadCampSupplyLine(supplies);
        RoadCampArrival? Estimate(int legArrival) => journey is { } current
            ? world.ForecastRoadCampArrival(hero, current.Stops, current.Leg, legArrival, current.Deadline)
            : new RoadCampArrival(legArrival);

        string ArrivalText(RoadCampArrival? outcome)
        {
            if (outcome is not { } found)
                return Loc.F("{0}까지의 도착 시각을 계산할 수 없다.", town);

            var lines = new List<string>(3)
            {
                Loc.F("{0} 예상 도착 {1}", town, ArrivalClock(run, found.Tick)),
            };
            if (found.SeasonalWait is { } wait)
                lines.Add(Loc.F("{0}에서 {1}까지 길이 열리기를 기다린다.", run.RegionName(wait.From), ArrivalClock(run, wait.Departure)));
            if (found.DeadlineMargin is long margin && margin > 0)
                lines.Add(margin switch
                {
                    < CampaignWorld.TicksPerHour => Loc.F("{0}에서 기한까지 한 시간도 남지 않을 전망이다.", town),
                    _ => Loc.F("{0}에서 기한까지 약 {1} 남을 전망이다.", town,
                        TimeText.JourneyDuration(margin / CampaignWorld.TicksPerHour * CampaignWorld.TicksPerHour)),
                });
            return string.Join('\n', lines);
        }

        string ChoiceLabel(string choice, RoadCampArrival? outcome)
        {
            string timing;
            if (outcome is not { } found)
            {
                timing = Loc.T("예상 도착 미정");
            }
            else if (found.DeadlineMargin is long margin)
            {
                timing = margin <= 0 ? Loc.T("기한을 넘김") : Loc.T("기한에 맞음");
            }
            else if (baseline is { } planned && found.Tick != planned.Tick)
            {
                int difference = found.Tick - planned.Tick;
                timing = difference < 0 ? Loc.F("약 {0} 빠름", TimeText.JourneyDuration(-difference))
                    : Loc.F("약 {0} 늦음", TimeText.JourneyDuration(difference));
            }
            else
            {
                return choice;
            }
            return Loc.F("{0} ({1})", choice, timing);
        }
        var choices = new List<DoorChoice>(3);
        if (quote.ShortCamp is { } camp)
        {
            RoadCampArrival? campArrival = Estimate(camp.Arrive);
            string rest = Loc.F("{0}에 일어나면 피로 {1}.", ArrivalClock(run, camp.Wake), camp.FatigueAfter)
                + "\n" + ArrivalText(campArrival);
            if (camp.Rough)
                rest += "\n" + Loc.T("길양식이 없으면 피로가 더디게 풀리고, 혼자 잘 때는 도둑을 조심해야 한다.");
            choices.Add(new DoorChoice(ChoiceLabel(Loc.T("지금 짧게 야영한다"), campArrival), null,
                () => run.ChooseRoadCamp(quote, RoadCampChoice.RestNow), rest));
        }

        if (quote.FatigueIfPressingOn is int fatigue && quote.RegularCamp is { } bedtime)
        {
            RoadCampArrival? rideArrival = Estimate(hero.ArriveTick);
            string road = Loc.F("이 구간이 끝날 때 피로 {0} 예상. 잠을 미루면 시름 +{1}.",
                fatigue, CampaignWorld.RoadPressOnStress) + "\n" + ArrivalText(rideArrival);
            choices.Add(new DoorChoice(ChoiceLabel(Loc.T("야영을 미루고 계속 간다"), rideArrival), null,
                () => run.ChooseRoadCamp(quote, RoadCampChoice.RidePastBedtime, bedtime.Bedtime), road));
        }
        else if (quote.DeferredBedtime is int deferred)
        {
            int restoredArrival = (int)Math.Min(int.MaxValue, (long)hero.ArriveTick + (quote.RestoredCamp?.RestTicks ?? 0));
            RoadCampArrival? restored = Estimate(restoredArrival);
            choices.Add(new DoorChoice(ChoiceLabel(Loc.T("원래 야영 계획으로 돌아간다"), restored), null,
                () => run.ChooseRoadCamp(quote, RoadCampChoice.RestoreBedtime, deferred), ArrivalText(restored)));
        }

        choices.Add(new DoorChoice(ChoiceLabel(Loc.T("계획을 그대로 둔다"), baseline), null, () => { }));
        return (title, body, choices);
    }
}
