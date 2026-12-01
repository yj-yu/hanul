using System.Globalization;
using Hanul.Sim.Campaign;

namespace Hanul.Client.Campaign;

public partial class ManorView
{
    public event Action<int>? ConsignmentCityRequested;

    private void AddConsignmentCityAction(CampaignWorld world, Manor manor)
    {
        if (_page == Page.Stores && ConsignmentCityRequested is not null
            && world.ConsignmentOf(manor) is { Status: ConsignmentStatus.Sold } order)
        {
            Action(Loc.T("목적지 공사 보기"), true, () => ConsignmentCityRequested?.Invoke(order.Destination));
        }
    }

    private static string ConsignmentWork(CampaignWorld world, int region, int ware)
    {
        int commodity = world.TownCommodityOf(ware);
        if (world.CurrentCityWorkNeed(region, commodity) is not { } work)
        {
            return Loc.T("지금 이 자재를 쓰는 첫 공사는 없습니다.");
        }

        string name = work.Kind == CityWorkKind.District
            ? world.DistrictList[work.Definition].Names.Local()
            : world.WorkshopList[work.Definition].Names.Local();
        if (work.Kind == CityWorkKind.Level)
        {
            name = Loc.F("{0} {1}단 증축", name, work.WorkshopLevel);
        }

        return Loc.F("첫 공사 · {0} · 남은 작업 {1}일분\n기준 하루 필요 {2} · 현재 부족 {3}",
            name, Quantity(work.DaysRemaining), Quantity(work.RequiredPerDay), Quantity(work.Shortage));

        static string Quantity(long milli) => (milli / 1000m).ToString("0.###", CultureInfo.CurrentCulture);
    }
}
