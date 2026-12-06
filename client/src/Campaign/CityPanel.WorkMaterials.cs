using Hanul.Sim.Campaign;

namespace Hanul.Client.Campaign;

public partial class CityPanel
{
    private static int NextWorkMarketCommodity(IReadOnlyList<CityWorkStockNeed> needs, int bottleneck, int current = -1)
    {
        if (needs.Count == 0)
            return -1;

        var shortages = needs.Where(need => need.Shortage > 0).Select(need => need.Commodity).ToList();
        if (shortages.Count == 0)
            return -1;

        if (shortages.Remove(bottleneck))
        {
            shortages.Insert(0, bottleneck);
        }

        int next = shortages[(shortages.IndexOf(current) + 1) % shortages.Count];
        return next == current ? -1 : next;
    }

    private bool AdvanceWorkMaterial(CampaignWorld world)
    {
        if (_page != Page.Market || _workMarketLink is not { } link || world.CityAt(_region) is not { } city)
            return false;

        int current = Picked(out int row) ? row : -1;
        int bottleneck = city.Projects.FirstOrDefault() == link.Project ? link.Project.Lacking : -1;
        int next = NextWorkMarketCommodity(world.CityWorkStockNeeds(city, link.Project), bottleneck, current);
        if (next < 0)
            return false;

        CloseQuickMenu();
        if (!_rows.Contains(next))
            _filter!.Text = string.Empty;
        Refresh(focusCommodity: next);
        return true;
    }

    private static string QueuedWorkMaterialDetail(CampaignWorld world, IReadOnlyList<CityWorkStockNeed> needs)
    {
        if (needs.Count == 0)
            return string.Empty;

        return Loc.T("현재 재고와 앞 공사의 예상 사용량으로 계산한 첫날 자재입니다.") + "\n"
            + string.Join("\n", needs.Select(need => QueuedWorkMaterialLine(world, need))) + "\n";
    }

    private static string QueuedWorkMaterialLine(CampaignWorld world, CityWorkStockNeed need) =>
        Loc.F("{0} 첫날 {1} 필요, 재고 {2}, 앞 공사 {3} 사용 예상, 부족 {4}",
            world.CommodityList[need.Commodity].Names.Local(), CityText.MaterialQuantity(need.RequiredPerDay),
            CityText.MaterialQuantity(need.OnHand), CityText.MaterialQuantity(need.EarlierWork), CityText.MaterialQuantity(need.Shortage));
}
