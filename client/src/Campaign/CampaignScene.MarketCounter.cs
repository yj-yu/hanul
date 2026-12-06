using Hanul.Sim.Campaign;
using Hanul.Sim.Campaign.People;

namespace Hanul.Client.Campaign;

public partial class CampaignScene
{
    private (string, string, IReadOnlyList<DoorChoice>) MarketCounterCard()
    {
        CampaignRun run = _run!;
        CampaignWorld world = run.World;
        Character hero = run.Hero!;
        int region = _townView!.Region;
        int rations = world.DailyOf(hero.Id)?.Rations ?? 0;
        string? blocked = world.PackObstacle(hero);
        string body = Loc.F("{0}, 은 {1}, 여행 식량 {2}/{3}",
            run.RegionName(region), hero.Silver, rations, CampaignWorld.MaxRations);
        MarketFoodStatus food = world.MarketFoodAt(region);
        if (food.Demand > 0 && (food.InCrisis || food.BlockedRoads > 0))
        {
            body += "\n" + Loc.F("식량 재고 {0}%, 전쟁으로 막힌 교역로 {1}곳", food.Coverage, food.BlockedRoads);
        }
        if (run.RecentFrontierReliefAt(region) is { ReliefCargo: { } cargo } delivered)
        {
            body += "\n" + Loc.F("{0}에서 구호 도착, {1} {2}짐",
                run.RegionName(cargo.Origin), world.CommodityList[cargo.Commodity].Names.Local(), delivered.Amount);
        }
        else if (run.FrontierReliefWagonTo(region) is { } incoming)
        {
            int day = CampaignWorld.RoadPostingTick(incoming) / CampaignWorld.TicksPerDay;
            body += "\n" + Loc.F("{0}의 구호 수레, {1} 입고 예정", run.RegionName(incoming.From), run.DayText(day));
        }

        List<DoorChoice> choices = new()
        {
            new DoorChoice(Loc.T("장터 식량"), null, OpenLocalFoodMarket),
            new DoorChoice(Loc.F("여행 식량 한 끼 구입, 은 {0}", CampaignWorld.MealPrice),
                blocked is null ? null : LifeText.Obstacle(blocked), BuyMarketRation, KeepOpen: true),
            new DoorChoice(Loc.T("장터 소식 보기"), null, () => _town?.OpenMarketNews(run)),
            new DoorChoice(Loc.T("장터 일거리 보기"), null, () => OpenVenueScreen("market")),
            new DoorChoice(Loc.T("다른 행동 찾기"), null, () => OpenActionMenu(venue: "market")),
        };
        if (world.LinksOf(region).Any(to => world.QuoteFrontierReliefWagon(hero, to) is not null))
        {
            choices.Add(new DoorChoice(Loc.T("구호 수레 보내기"), null, OpenFrontierReliefWagons));
        }
        else if (run.RecentFrontierReliefFrom(region) is not null || run.FrontierReliefWagonFrom(region) is not null)
        {
            choices.Add(new DoorChoice(Loc.T("구호 수레 확인하기"), null, OpenFrontierReliefWagons));
        }
        choices.Add(new DoorChoice(Loc.T("물러난다"), null, () => { }));
        return (Loc.T("장터"), body, choices);
    }

    private void OpenLocalFoodMarket()
    {
        if (_run is not { Hero: { IsAlive: true, TravelTo: < 0 } hero } run || World.IsJailed(hero))
        {
            return;
        }

        bool opened = false;
        OpenCityPanel(run.World.LocationOf(hero), ref opened);
        if (opened)
        {
            _city!.ShowMarket(foodOnly: true);
        }
    }

    private void BuyMarketRation()
    {
        if (_run is not { Hero: { } hero } run || run.World.PackObstacle(hero) is not null)
        {
            return;
        }

        run.Pack(1);
        if (!run.Time.Running)
        {
            run.StepOnce();
        }
    }
}
