using Godot;
using Hanul.Sim.Campaign;
using Hanul.Sim.Campaign.People;

namespace Hanul.Client.Campaign;

public partial class CampaignScene
{
    private DoorCard? _reliefWagonCard;
    private int _reliefWagonPage;
    private int _reliefWagonTo = -1;

    private void OpenFrontierReliefWagons()
    {
        if (_run?.Hero is null || _run.AwaitingBattle is not null || _hudLayer is null)
        {
            return;
        }

        if (_reliefWagonCard is null)
        {
            _reliefWagonCard = new DoorCard
            {
                Name = "FrontierReliefWagonCard",
                Position = new Vector2((ViewWidth - 320f) / 2, 50),
                ZIndex = 9,
            };
            _hudLayer.AddChild(_reliefWagonCard);
        }

        _reliefWagonPage = 0;
        _reliefWagonTo = -1;
        _explorePanel?.DismissArrival();
        _reliefWagonCard.Open(FrontierReliefWagonChoices);
    }

    private (string, string, IReadOnlyList<DoorChoice>) FrontierReliefWagonChoices()
    {
        CampaignRun run = _run!;
        var world = run.World;
        var choices = new List<DoorChoice>();
        string title = Loc.T("구호 수레 보내기");
        string body = Loc.T("이 장터에서는 지금 보낼 수 있는 구호 수레가 없다.");
        if (run.Hero is { } hero && world.LocationOf(hero) is >= 0 and var source)
        {
            if (_reliefWagonTo >= 0 && world.QuoteFrontierReliefWagon(hero, _reliefWagonTo) is { } selected)
            {
                return FrontierReliefAmounts(run, hero, selected, title);
            }

            _reliefWagonTo = -1;
            string? status = FrontierReliefStatus(run, source);
            FrontierReliefWagonQuote[] offers = world.LinksOf(source)
                .Select(to => world.QuoteFrontierReliefWagon(hero, to))
                .OfType<FrontierReliefWagonQuote>().ToArray();
            if (offers.Length > 0)
            {
                body = Loc.T("이 장터의 여유 식량으로 접경 고을을 돕는다. 교역은 닫혀 있어도 구호 수레는 갈 수 있다.");
                const int pageSize = DoorCard.MaxChoices - 2;
                int pages = (offers.Length + pageSize - 1) / pageSize;
                _reliefWagonPage = Math.Min(_reliefWagonPage, pages - 1);
                foreach (FrontierReliefWagonQuote offer in offers.Skip(_reliefWagonPage * pageSize).Take(pageSize))
                {
                    string food = world.CommodityList[offer.Commodity].Names.Local();
                    int postingDay = CampaignWorld.RoadPostingTick(world.Tick + offer.TravelTicks) / CampaignWorld.TicksPerDay;
                    string terms = Loc.F("{0} {1}짐, 은 {2}, {3} 예정", food, offer.Units, offer.Silver, run.DayText(postingDay));
                    string destination = Loc.F("{0}, 식량 재고 {1}%", run.RegionName(offer.To), world.MarketFoodAt(offer.To).Coverage);
                    choices.Add(new DoorChoice(destination, null,
                        () => _reliefWagonTo = offer.To, terms, KeepOpen: true));
                }
                if (pages > 1)
                {
                    choices.Add(new DoorChoice(Loc.F("다른 고을, {0}/{1}", _reliefWagonPage + 1, pages), null,
                        () => _reliefWagonPage = (_reliefWagonPage + 1) % pages, KeepOpen: true));
                }
            }
            body = status ?? body;
        }

        choices.Add(new DoorChoice(Loc.T("닫기"), null, _reliefWagonCard!.Close));
        return (title, body, choices);
    }

    private (string, string, IReadOnlyList<DoorChoice>) FrontierReliefAmounts(
        CampaignRun run, Character hero, FrontierReliefWagonQuote full, string title)
    {
        CampaignWorld world = run.World;
        string food = world.CommodityList[full.Commodity].Names.Local();
        var choices = new List<DoorChoice> { Send(full) };
        if (full.Units > 1 && world.QuoteFrontierReliefWagon(hero, full.To, full.Units / 2) is { } half)
        {
            choices.Add(Send(half));
        }

        choices.Add(new DoorChoice(Loc.T("이전"), null, () => _reliefWagonTo = -1, KeepOpen: true));
        choices.Add(new DoorChoice(Loc.T("닫기"), null, _reliefWagonCard!.Close));
        string destination = Loc.F("{0}, 식량 재고 {1}%", run.RegionName(full.To), world.MarketFoodAt(full.To).Coverage);
        return (title, destination, choices);

        DoorChoice Send(FrontierReliefWagonQuote quote) =>
            new(Loc.F("{0} {1}짐 보내기", food, quote.Units), null, () =>
            {
                _reliefWagonTo = -1;
                _reliefWagonCard!.Notice(run.SendFrontierReliefWagon(quote));
            }, Loc.F("은 {0}, 예상 식량 재고 {1}%", quote.Silver, world.FrontierReliefCoverage(quote)), KeepOpen: true);
    }

    private static string? FrontierReliefStatus(CampaignRun run, int source)
    {
        CampaignWorld world = run.World;
        if (run.FrontierReliefWagonFrom(source) is { } wagon)
        {
            int posting = CampaignWorld.RoadPostingTick(wagon) / CampaignWorld.TicksPerDay;
            return Loc.F("{0}행 구호 수레가 이동 중이다. {1} 입고 예정",
                run.RegionName(wagon.To), run.DayText(posting));
        }
        if (run.RecentFrontierReliefFrom(source) is not { ReliefCargo: { } relief } posted)
        {
            return null;
        }

        string town = run.RegionName(posted.Region);
        if (posted.Amount <= 0)
        {
            return posted.Amount < 0 ? Loc.F("{0}행 구호 수레가 도적에 털렸다.", town)
                : Loc.F("{0} 입고가 막혀 구호 수레가 돌아왔다.", town);
        }

        string food = world.CommodityList[relief.Commodity].Names.Local();
        string delivery = Loc.F("{0}에 {1} {2}짐을 전했다. 현재 식량 재고 {3}%",
            town, food, posted.Amount, world.MarketFoodAt(posted.Region).Coverage);
        return world.CityAt(posted.Region) is { } market
            ? delivery + System.Environment.NewLine + Loc.F("현지 시세, {0} 1짐에 {1}푼", food, world.PriceOf(market, relief.Commodity))
            : delivery;
    }
}
