using Godot;
using Hanul.Sim.Campaign;

namespace Hanul.Client.Campaign;

public partial class CampaignScene
{
    private DoorCard? _reliefWagonCard;
    private int _reliefWagonPage;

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
                    string terms = Loc.F("{0} {1}개 · 은 {2} · {3} 예정", food, offer.Units, offer.Silver, run.DayText(postingDay));
                    choices.Add(new DoorChoice(run.RegionName(offer.To), null,
                        () => _reliefWagonCard!.Notice(run.SendFrontierReliefWagon(offer)), terms, KeepOpen: true));
                }
                if (pages > 1)
                {
                    choices.Add(new DoorChoice(Loc.F("다른 고을 · {0}/{1}", _reliefWagonPage + 1, pages), null,
                        () => _reliefWagonPage = (_reliefWagonPage + 1) % pages, KeepOpen: true));
                }
            }
        }

        choices.Add(new DoorChoice(Loc.T("닫기"), null, _reliefWagonCard!.Close));
        return (title, body, choices);
    }
}
