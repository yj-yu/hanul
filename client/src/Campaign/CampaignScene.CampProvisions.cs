using Godot;
using Hanul.Sim.Campaign;

namespace Hanul.Client.Campaign;

public partial class CampaignScene
{
    private DoorCard? _campProvisionCard;
    private int _campProvisionSource = -1;
    private CampProvisionOrder? _campProvisionHiddenReceipt;
    private int _campProvisionPage;
    private bool _campProvisionSubmitted;

    private void OpenCampProvisions()
    {
        if (_run?.Hero is null || _run.AwaitingBattle is not null || _hudLayer is null)
        {
            return;
        }

        if (_campProvisionCard is null)
        {
            _campProvisionCard = new DoorCard
            {
                Name = "CampProvisionCard",
                Position = new Vector2((ViewWidth - 320f) / 2, 50),
                ZIndex = 9,
            };
            _hudLayer.AddChild(_campProvisionCard);
        }

        _campProvisionHiddenReceipt = null;
        _campProvisionSource = -1;
        _campProvisionPage = 0;
        _campProvisionSubmitted = false;
        _explorePanel?.DismissArrival();
        _campProvisionCard.Open(CampProvisionChoices);
    }

    private (string, string, IReadOnlyList<DoorChoice>) CampProvisionChoices()
    {
        CampaignRun run = _run!;
        var world = run.World;
        string title = Loc.T("주민 보급대");
        List<DoorChoice> choices = new();
        if (run.Hero is not { } hero)
        {
            return (title, CampProvisionReason(CampProvisionBlock.Army), choices);
        }

        CampProvisionOrder? order = world.CampProvisionsOf(hero.Id);
        if (order is not null && (order.Status == CampProvisionStatus.Preparing || !ReferenceEquals(order, _campProvisionHiddenReceipt)))
        {
            if (_campProvisionSubmitted && order.Status == CampProvisionStatus.Preparing)
            {
                _campProvisionSubmitted = false;
                _campProvisionCard!.Notice(string.Empty);
            }
            CampProvisionQuote delivered = order.Quote;
            string body = order.Status switch
            {
                CampProvisionStatus.Preparing => Loc.F("{0} 주민이 수레를 준비 중이다\n{1} · 은 {2}까지\n도착 예정 {3}",
                    run.RegionName(delivered.Source), CampProvisionGrain(delivered), delivered.MaxSilver, run.Clock(delivered.DueTick)),
                CampProvisionStatus.Delivered => Loc.F("{0} 보급 도착 · {1} 받음 · 은 {2} 지급\n부대 군량과 장터 장부에 반영됐다",
                    run.RegionName(delivered.Source), CampProvisionGrain(delivered), order.PaidSilver),
                _ => Loc.F("{0} 보급 취소 · 결제 없음\n{1}", run.RegionName(delivered.Source), CampProvisionReason(order.Block)),
            };
            if (order.Status != CampProvisionStatus.Preparing)
            {
                choices.Add(new DoorChoice(Loc.T("다른 보급 알아보기"), null, () => _campProvisionHiddenReceipt = order, KeepOpen: true));
            }

            choices.Add(new DoorChoice(Loc.T("닫기"), null, _campProvisionCard!.Close));
            return (title, body, choices);
        }

        Army? army = world.ArmyLedBy(hero.Id);
        if (army is not { State: ArmyState.Idle, Node: >= 0 })
        {
            choices.Add(new DoorChoice(Loc.T("닫기"), null, _campProvisionCard!.Close));
            return (title, CampProvisionReason(army is null ? CampProvisionBlock.Army : CampProvisionBlock.Camp), choices);
        }

        if (_campProvisionSource >= 0)
        {
            var (quote, block) = world.QuoteCampProvisions(hero, army.Id, _campProvisionSource);
            string body = quote is null ? CampProvisionReason(block)
                : Loc.F("{0} · {1}\n예상 은 {2} · 도착 예정 {3}", run.RegionName(quote.Source), CampProvisionGrain(quote), quote.MaxSilver, run.Clock(quote.DueTick));
            if (quote is not null)
            {
                choices.Add(new DoorChoice(Loc.T("이 조건으로 주문"), block == CampProvisionBlock.None ? null : CampProvisionReason(block),
                    () => RequestCampProvision(run, quote), KeepOpen: true));
            }

            choices.Add(new DoorChoice(Loc.T("공급처 목록"), null, () => _campProvisionSource = -1, KeepOpen: true));
            choices.Add(new DoorChoice(Loc.T("닫기"), null, _campProvisionCard!.Close));
            return (title, body, choices);
        }

        var sources = world.LinksOf(army.Node)
            .Where(region => world.CityAt(region) is not null)
            .Select(region => (Region: region, Offer: world.QuoteCampProvisions(hero, army.Id, region)))
            .OrderBy(candidate => candidate.Offer.Block != CampProvisionBlock.None)
            .ThenBy(candidate => candidate.Region)
            .ToArray();
        const int pageSize = DoorCard.MaxChoices - 2;
        int lastPage = Math.Max(0, (sources.Length - 1) / pageSize);
        _campProvisionPage = Math.Min(_campProvisionPage, lastPage);
        foreach (var source in sources.Skip(_campProvisionPage * pageSize).Take(pageSize))
        {
            string? blocked = source.Offer.Quote is not null ? null : CampProvisionReason(source.Offer.Block);
            choices.Add(new DoorChoice(run.RegionName(source.Region), blocked, () => _campProvisionSource = source.Region,
                Hint: source.Offer.Quote is { } quote ? CampProvisionGrain(quote) : null, KeepOpen: true));
        }

        if (lastPage > 0)
        {
            choices.Add(new DoorChoice(Loc.F("공급처 더 보기 ({0}/{1})", _campProvisionPage + 1, lastPage + 1), null,
                () => _campProvisionPage = (_campProvisionPage + 1) % (lastPage + 1), KeepOpen: true));
        }

        choices.Add(new DoorChoice(Loc.T("닫기"), null, _campProvisionCard!.Close));
        string intro = sources.Length > 0
            ? Loc.F("우방 고을의 은혜 {0}부터 주문할 수 있다\n개인 은으로 내고 시장의 생계분은 남긴다", CampaignWorld.CampProvisionGratitude)
            : CampProvisionReason(CampProvisionBlock.Town);
        return (title, intro, choices);
    }

    private void RequestCampProvision(CampaignRun run, CampProvisionQuote quote)
    {
        run.RequestCampProvisions(quote);
        _campProvisionSubmitted = true;
        _campProvisionCard!.Notice(Loc.T("시간이 흐르면 주문을 접수한다"));
    }

    private string CampProvisionGrain(CampProvisionQuote quote) =>
        Loc.F("{0} {1:0.###}단위", World.CommodityList[quote.Commodity].Names.Local(), quote.Grain / 1000m);

    private static string CampProvisionReason(CampProvisionBlock block) => block switch
    {
        CampProvisionBlock.Army => Loc.T("직접 지휘하는 정규군이 없다"),
        CampProvisionBlock.Camp => Loc.T("해당 야영지에 부대가 쉬고 있어야 한다"),
        CampProvisionBlock.Peace => Loc.T("조정이 교전 중일 때만 청할 수 있다"),
        CampProvisionBlock.Town => Loc.T("인접한 공급 시장이 없다"),
        CampProvisionBlock.Ownership => Loc.T("주문한 뒤 공급 고을의 주인이 바뀌었다"),
        CampProvisionBlock.Alliance => Loc.T("현재 우방이 소유한 고을만 공급할 수 있다"),
        CampProvisionBlock.Gratitude => Loc.T("이 고을에 쌓은 은혜가 모자라다"),
        CampProvisionBlock.Danger => Loc.T("위협받는 고을은 수레를 내보낼 수 없다"),
        CampProvisionBlock.Full => Loc.T("부대가 이만큼의 군량을 더 실을 수 없다"),
        CampProvisionBlock.Stock => Loc.T("주민 생계분을 빼면 필요한 곡식이 모자라다"),
        CampProvisionBlock.Silver => Loc.T("장수 개인의 은이 모자라다"),
        CampProvisionBlock.Price => Loc.T("도착할 때 곡식 값이 정한 한도를 넘었다"),
        CampProvisionBlock.Pending => Loc.T("이미 준비 중인 보급이 있다"),
        _ => string.Empty,
    };
}
