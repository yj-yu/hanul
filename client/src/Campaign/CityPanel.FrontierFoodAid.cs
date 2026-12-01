using Hanul.Sim.Campaign;

namespace Hanul.Client.Campaign;

public partial class CityPanel
{
    private (CampaignWorld World, int Tick, int Hero, int Region, int Commodity)? _foodAidKey;
    private FrontierFoodAidQuote? _foodAid;

    private void SetFrontierFoodAid(CampaignWorld world, int commodity)
    {
        if (commodity < 0 || _run!.Hero is not { } hero)
        {
            _foodAid = null;
            _foodAidKey = null;
            return;
        }

        var key = (world, world.Tick, hero.Id, _region, commodity);
        if (_foodAidKey != key)
        {
            _foodAidKey = key;
            _foodAid = world.FrontierFoodAidOf(hero, _region, commodity);
        }
    }

    private void DonateFrontierFood()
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

        _run.DonateFrontierFood(offer);
        if (!_run.Time.Running)
        {
            _run.StepOnce();
        }

        Refresh();
    }

    private static string FrontierFoodAidLine(FrontierFoodAidQuote offer) =>
        Loc.F("전란 중 식량을 보탠다 · 소지 {0} · 이 시장에 {1} 보태기 · 재고 {2} / 수요 {3} · 보상 없음",
            offer.Carried, offer.Units, CityText.Units(offer.Stock), CityText.Units(offer.Demand));
}
