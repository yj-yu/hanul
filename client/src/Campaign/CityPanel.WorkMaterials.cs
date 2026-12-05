using Hanul.Sim.Campaign;

namespace Hanul.Client.Campaign;

public partial class CityPanel
{
    private static int WorkMarketCommodity(CampaignWorld world, City city, CityProject project,
        IReadOnlyList<QueuedCityMaterialNeed> queuedNeeds)
    {
        if (city.Projects.FirstOrDefault() == project)
        {
            int commodity = project.Lacking;
            return world.CurrentCityWorkNeed(city.Region, commodity) is { Shortage: > 0 } ? commodity : -1;
        }

        foreach (QueuedCityMaterialNeed need in queuedNeeds)
        {
            if (need.Shortage > 0)
                return need.Commodity;
        }
        return -1;
    }

    private static string QueuedWorkMaterialDetail(CampaignWorld world, IReadOnlyList<QueuedCityMaterialNeed> needs)
    {
        if (needs.Count == 0)
            return string.Empty;

        return Loc.T("현재 재고와 앞 공사의 예상 사용량으로 계산한 첫날 자재입니다.") + "\n"
            + string.Join("\n", needs.Select(need => QueuedWorkMaterialLine(world, need))) + "\n";
    }

    private static string QueuedWorkMaterialLine(CampaignWorld world, QueuedCityMaterialNeed need) =>
        Loc.F("{0} 첫날 {1} 필요, 재고 {2}, 앞 공사 {3} 사용 예상, 부족 {4}",
            world.CommodityList[need.Commodity].Names.Local(), CityText.MaterialQuantity(need.RequiredPerDay),
            CityText.MaterialQuantity(need.OnHand), CityText.MaterialQuantity(need.EarlierWork), CityText.MaterialQuantity(need.Shortage));
}
