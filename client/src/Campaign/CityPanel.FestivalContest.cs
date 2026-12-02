using Godot;
using Hanul.Client.Ui;
using Hanul.Sim.Campaign;
using Hanul.Sim.Campaign.People;

namespace Hanul.Client.Campaign;

public partial class CityPanel
{
    private const int ContestOverviewRows = 9;
    private Panel? _contestCard;
    private Label? _contestTitle;
    private Label? _contestFunding;
    private Label? _contestArrival;
    private (CampaignWorld World, int Court, int Day)? _contestCalendarKey;
    private (int Festival, int Day) _contestCalendar;
    private (CampaignWorld World, FestivalContestPlan Plan, FestivalArrivalEstimate? Arrival, bool English)? _contestPainted;

    private int PageVisibleRows => _contestCard is { Visible: true } ? ContestOverviewRows : VisibleRows;

    private void BuildFestivalContest()
    {
        _contestCard = Widgets.Panel("well", new Vector2(10, HeaderHeight + ContestOverviewRows * RowHeight + 5),
            new Vector2(PanelWidth - 20, 52));
        _contestCard.MouseFilter = MouseFilterEnum.Ignore;
        _contestTitle = ContestLabel(5, TextStyle.Heading, UiPalette.GoldHi);
        _contestFunding = ContestLabel(21, TextStyle.Small, UiPalette.Cream);
        _contestArrival = ContestLabel(35, TextStyle.Small, UiPalette.Sky);
        _contestCard.Hide();
        AddChild(_contestCard);
    }

    private Label ContestLabel(int y, TextStyle style, Color color)
    {
        Label label = Widgets.Text(string.Empty, style, new Vector2(8, y), new Vector2(PanelWidth - 36, 14), color);
        label.ClipText = true;
        _contestCard!.AddChild(label);
        return label;
    }

    private void SetFestivalContest(CampaignWorld world, int court)
    {
        if (court < 0)
        {
            _contestCard!.Hide();
            return;
        }

        var calendarKey = (world, court, world.Day);
        if (_contestCalendarKey != calendarKey)
        {
            _contestCalendarKey = calendarKey;
            _contestCalendar = world.NextFestivalContest(court, world.Day);
        }

        if (world.FestivalContestOf(court, _contestCalendar.Festival, _contestCalendar.Day) is not { } plan
            || (_run!.Explorer is { } explorer && plan.Seat >= 0 && explorer.Regions[plan.Seat] == RegionKnowledge.Unknown))
        {
            _contestCard!.Hide();
            return;
        }

        FestivalArrivalEstimate? arrival = _run.Hero is { } hero ? world.FestivalArrivalOf(hero, plan) : null;
        var painted = (world, plan, arrival, Loc.IsEnglish);
        _contestCard!.Show();
        if (_contestPainted == painted)
        {
            return;
        }

        _contestPainted = painted;
        var def = world.FestivalDefs[plan.Festival];
        string venue = plan.Seat >= 0 ? _run.RegionName(plan.Seat) : Loc.T("개최지 없음");
        _contestTitle!.Text = Loc.F("다음 겨루기 · {0} · {1} · {2}", def.Names.Local(), _run.DayText(plan.Day), venue);
        string funds = plan.Host switch
        {
            FestivalHostStatus.NoSeat => Loc.T("조정에 도읍이 없다"),
            FestivalHostStatus.NoRuler => Loc.T("조정에 군주가 없다"),
            FestivalHostStatus.ShortOfSilver => Loc.F("현재 조정의 은 부족 · 필요 {0}은", plan.RequiredSilver),
            _ => Loc.F("현재 조정이 {0}은을 마련할 수 있음", plan.RequiredSilver),
        };
        _contestFunding!.Text = Loc.F("{0} 겨루기 · 상금 {1}은 · {2}", PeopleText.Ability(plan.Discipline), def.Purse, funds);
        _contestArrival!.Text = arrival is { } travel ? FestivalArrivalLine(travel) : Loc.T("겨루기는 그날 끝에 도읍에 있는 참가 자격자 중에서 판정한다.");
    }

    private string FestivalArrivalLine(FestivalArrivalEstimate travel) => travel.Status switch
    {
        FestivalArrivalStatus.AtSeat => Loc.T("도읍에 있다 · 겨루기는 그날 끝에 머무는 참가 자격자 중에서 판정한다."),
        FestivalArrivalStatus.BeforeCutoff => Loc.F("도착 예상 {0} · 당일 마감 전 · 도중 사정에 따라 달라진다", _run!.Clock(travel.ArrivalTick)),
        FestivalArrivalStatus.MissesCutoff => Loc.F("도착 예상 {0} · 당일 마감에 늦음", _run!.Clock(travel.ArrivalTick)),
        FestivalArrivalStatus.NotEligible => Loc.T("현재 신분이나 적대 관계 때문에 참가할 수 없다."),
        _ => Loc.T("직행 도착 시각을 계산할 수 없다 · 겨루기는 그날 끝에 판정한다."),
    };
}
