using Hanul.Sim.Campaign;
using Hanul.Sim.Campaign.People;

namespace Hanul.Client.Campaign;

public partial class CampaignScene
{
    private Func<(string, string, IReadOnlyList<DoorChoice>)> MarketCounterCard()
    {
        var counter = _townView!.OpenMarketCounter();
        return () => MarketCounterChoices(counter());
    }

    private (string, string, IReadOnlyList<DoorChoice>) MarketCounterChoices((DoorChoice Goods, DoorChoice Ration) counter)
    {
        CampaignRun run = _run!;
        CampaignWorld world = run.World;
        Character hero = run.Hero!;
        int region = _townView!.Region;
        int rations = world.DailyOf(hero.Id)?.Rations ?? 0;
        int carried = world.WayfarerOf(hero.Id)?.Carried ?? 0;
        bool en = Loc.IsEnglish;
        string body = en
            ? $"{hero.Silver} silver · Meals {rations}/{CampaignWorld.MaxRations} · Bag {carried}/{Wayfarer.SatchelSize}"
            : $"은 {hero.Silver} · 양식 {rations}/{CampaignWorld.MaxRations} · 망태 {carried}/{Wayfarer.SatchelSize}";
        MarketFoodStatus food = world.MarketFoodAt(region);
        if (food.Demand > 0 && (food.InCrisis || food.BlockedRoads > 0))
        {
            body += en ? $"\nFood {food.Coverage}% · Routes blocked {food.BlockedRoads}"
                : $"\n식량 {food.Coverage}% · 막힌 교역로 {food.BlockedRoads}곳";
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
            counter.Goods,
            counter.Ration,
            new DoorChoice(en ? "Browse all provisions" : "식량 시세와 수량 보기", null, OpenLocalFoodMarket),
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
        return ($"{run.RegionName(region)} {Loc.T("장터")}", body, choices);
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
}
