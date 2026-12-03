using Hanul.Client.Ui;
using Hanul.Sim.Campaign;

namespace Hanul.Client.Campaign;

public partial class CityPanel
{
    private (CampaignWorld World, int Tick, int Hero, int Region, int Commodity)? _foodTradeKey;
    private FrontierFoodAidQuote? _foodAid;
    private MarketFoodPurchase? _foodPurchase;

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
        if (_foodAid is not { } offer || _run?.Hero is not { } hero)
        {
            return;
        }

        if (_run.World.FrontierFoodAidOf(hero, _region, offer.Commodity) != offer)
        {
            Notice(Loc.T("식량을 보태는 조건이 바뀌었다."));
            Refresh();
            return;
        }

        _run.DonateFrontierFood(offer, single ? 1 : offer.Units);
        if (!_run.Time.Running)
        {
            _run.StepOnce();
        }

        Refresh();
    }

    private void BuyMarketFood(bool fill)
    {
        if (_foodPurchase is not { } offer || _run is null)
        {
            return;
        }

        string result = _run.BuyMarketFood(offer, fill ? offer.Units : 1);
        _foodTradeKey = null;
        Refresh();
        Notice(result);
    }

    private string MarketFoodActions() => _foodPurchase switch
    {
        { Units: > 1 } => Loc.T("B 1개 구입") + PanelChrome.ActionSeparator + Loc.T("Shift+B 가능한 만큼 구입") + PanelChrome.ActionSeparator,
        not null => Loc.T("B 1개 구입") + PanelChrome.ActionSeparator,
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
