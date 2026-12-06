using Godot;
using Hanul.Client.Ui;
using Hanul.Sim.Campaign.People;
using Hanul.Sim.Campaign;

namespace Hanul.Client.Campaign;

public partial class CityPanel
{
    private (CampaignWorld World, int Tick, int Hero, int Region, int Commodity)? _foodTradeKey;
    private FrontierFoodAidQuote? _foodAid;
    private MarketFoodPurchase? _foodPurchase;
    private ColorRect? _purchaseDim;
    private DoorCard? _purchaseCard;
    private int _purchaseCommodity;
    private int _purchaseQuantity;
    private (int Tick, int Region, int Hero, int Commodity, int Quantity)? _foodOrder;

    private void BuildFoodPurchase()
    {
        _purchaseDim = new ColorRect
        {
            Size = Size, Color = new Color(UiPalette.Void, 0.65f),
            MouseFilter = MouseFilterEnum.Stop, Visible = false, ZIndex = 2,
        };
        AddChild(_purchaseDim);
        _purchaseCard = new DoorCard { Name = "MarketPurchase", Position = new Vector2((PanelWidth - 320f) / 2, 53) };
        _purchaseDim.AddChild(_purchaseCard);
        _purchaseCard.Closed += _purchaseDim.Hide;
    }

    private void SetMarketFoodTrade(CampaignWorld world, int commodity)
    {
        if (commodity < 0 || _run!.Hero is not { } hero)
        {
            _foodAid = null;
            _foodPurchase = null;
            _foodTradeKey = null;
            return;
        }

        var key = (world, world.Tick, hero.Id, _region, commodity);
        if (_foodTradeKey != key)
        {
            _foodTradeKey = key;
            _foodAid = world.FrontierFoodAidOf(hero, _region, commodity);
            _foodPurchase = world.MarketFoodPurchaseOf(hero, _region, commodity);
        }
    }

    private void DonateFrontierFood(bool single)
    {
        if (_foodAid is not { } offer || _run is null)
        {
            return;
        }

        string result = _run.DonateFrontierFood(offer, single ? 1 : offer.Units);
        _foodTradeKey = null;
        Refresh();
        Notice(result);
    }

    private void OpenMarketPurchase(bool fill)
    {
        if (_foodPurchase is not { } offer || _run is null || _foodOrder is not null)
        {
            return;
        }

        _filter?.ReleaseFocus();
        _purchaseCommodity = offer.Commodity;
        _purchaseQuantity = fill ? offer.Units : 1;
        _purchaseDim!.Show();
        _purchaseCard!.Open(PurchaseChoices);
    }

    private (string, string, IReadOnlyList<DoorChoice>) PurchaseChoices()
    {
        CampaignRun run = _run!;
        CampaignWorld world = run.World;
        string name = world.CommodityList[_purchaseCommodity].Names.Local();
        if (_foodOrder is not null)
        {
            return (name, Loc.T("장터에 구입을 요청했다."), new[] { new DoorChoice(Loc.T("닫기"), null, () => { }) });
        }
        if (run.Hero is not { } hero || world.MarketFoodPurchaseOf(hero, _region, _purchaseCommodity) is not { } offer)
        {
            return (name, Loc.T("지금은 이 물건을 살 수 없다."), new[] { new DoorChoice(Loc.T("닫기"), null, () => { }) });
        }

        int quantity = Math.Min(_purchaseQuantity, offer.Units);
        int carried = world.WayfarerOf(hero.Id)?.Carried ?? 0;
        string body = Loc.F("수량 {0}/{1}, 합계 은 {2}\n소지금 은 {3}, 망태 {4}/{5}",
            quantity, offer.Units, offer.Cost(quantity), hero.Silver, carried, Wayfarer.SatchelSize);
        List<DoorChoice> choices = new()
        {
            new DoorChoice(Loc.F("{0}개 구입", quantity), null, () => SubmitMarketPurchase(offer, quantity), KeepOpen: true),
        };
        if (offer.Units > 1)
        {
            choices.Add(new DoorChoice(Loc.T("1개 늘리기"), quantity == offer.Units ? Loc.T("살 수 있는 최대 수량이다.") : null,
                () => _purchaseQuantity = quantity + 1, KeepOpen: true));
            choices.Add(new DoorChoice(Loc.T("1개 줄이기"), quantity == 1 ? Loc.T("최소 수량은 1개다.") : null,
                () => _purchaseQuantity = quantity - 1, KeepOpen: true));
            choices.Add(new DoorChoice(Loc.F("최대 {0}개 담기", offer.Units), quantity == offer.Units ? Loc.T("살 수 있는 최대 수량이다.") : null,
                () => _purchaseQuantity = offer.Units, KeepOpen: true));
        }
        choices.Add(new DoorChoice(Loc.T("취소"), null, () => { }));
        return (name, body, choices);
    }

    private void SubmitMarketPurchase(MarketFoodPurchase offer, int quantity)
    {
        if (_foodOrder is not null || _run is not { Hero: { } hero } run)
        {
            return;
        }
        if (!run.OrderMarketFood(offer, quantity))
        {
            _purchaseCard!.Notice(Loc.T("장터의 거래 조건이 바뀌었다."));
            return;
        }

        _foodOrder = (run.World.Tick, offer.Region, hero.Id, offer.Commodity, quantity);
        if (!run.Time.Running)
        {
            run.StepOnce(wait: false);
        }
    }

    private void ObserveFoodOrder(CampaignEvent e)
    {
        if (_foodOrder is not { } order || e.Kind != CampaignEventKind.MarketFoodBought
            || e.Tick < order.Tick || e.Region != order.Region || e.CharacterA != order.Hero
            || e.Value != order.Commodity || e.Amount != order.Quantity)
        {
            return;
        }

        _foodOrder = null;
        _purchaseCard?.Close();
        _foodTradeKey = null;
        Notice(_run!.MarketFoodBoughtLine(e));
    }

    private string MarketFoodActions() => _foodPurchase switch
    {
        { Units: > 1 } => Loc.T("Enter 구입 수량 고르기") + PanelChrome.ActionSeparator + Loc.T("Shift+B 최대 수량 보기") + PanelChrome.ActionSeparator,
        not null => Loc.T("Enter 구입 수량 고르기") + PanelChrome.ActionSeparator,
        _ => FrontierFoodAidActions(),
    };

    private string FrontierFoodAidActions() => _foodAid switch
    {
        { Units: > 1 } => Loc.T("Shift+D 1개 보태기") + PanelChrome.ActionSeparator + Loc.T("D 가능한 만큼 보태기") + PanelChrome.ActionSeparator,
        not null => Loc.T("D 식량 보태기") + PanelChrome.ActionSeparator,
        _ => string.Empty,
    };

    private static string FrontierFoodAidLine(FrontierFoodAidQuote offer) =>
        Loc.F("식량 구호, 소지 {0}, 최대 {1} 보태기, 재고 {2} / 수요 {3}, 보상 없음",
            offer.Carried, offer.Units, CityText.Units(offer.Stock), CityText.Units(offer.Demand));

    private static string MarketFoodPurchaseLine(MarketFoodPurchase offer) => offer.Units > 1
        ? Loc.F("장터 여유분, 1개 은 {0}, {1}개 은 {2}", offer.Cost(1), offer.Units, offer.Cost(offer.Units))
        : Loc.F("장터 여유분, 1개 은 {0}", offer.Cost(1));
}
