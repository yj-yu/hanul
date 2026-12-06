using Hanul.Sim.Campaign;
using Hanul.Sim.Campaign.People;

namespace Hanul.Client.Campaign;

public sealed partial class CampaignRun
{
    private ActionExecution RunMarketWelcome(MarketWelcome offer)
    {
        if (Hero is not { } hero || World.CharacterById(offer.Host) is not { } host
            || World.QuoteMarketWelcome(hero, host, offer.Choice) != offer)
        {
            return new(Loc.T("지금은 귀향 인사를 나눌 수 없다."), Blocked: true);
        }

        _simulation.Submit(new AcceptMarketWelcomeCommand { Tick = World.Tick, PlayerId = HeroPlayer, Sequence = _sequence++, Offer = offer });
        if (Time.Running || !StepOnce(wait: false))
        {
            return new(Loc.T("귀향 인사를 받기로 했다."), CloseMenu: true);
        }

        CampaignEvent? receipt = World.Events.FirstOrDefault(e => e.Kind == CampaignEventKind.MarketWelcomeAccepted
            && e.CharacterA == hero.Id && e.CharacterB == host.Id && e.Value == (int)offer.Choice);
        return receipt is not null
            ? new(MarketWelcomeLine(receipt), AlreadyNoted: true, CloseMenu: true)
            : new(Loc.T("지금은 귀향 인사를 나눌 수 없다."), Blocked: true);
    }

    private string MarketWelcomeLine(CampaignEvent receipt) => (MarketWelcomeChoice)receipt.Value switch
    {
        MarketWelcomeChoice.Provisions => Loc.F("귀향을 도왔던 {0}에게서 길양식 {1}끼를 받았다.", PersonName(receipt.CharacterB), receipt.Amount),
        MarketWelcomeChoice.RoadWarning => Loc.F("{0} 귀향길에 피했던 산적 소굴을 알려 주었다. 길 기록에 {1} 구간을 적었다.",
            PeopleText.Subject(PersonName(receipt.CharacterB)), WayName(receipt.Amount)),
        _ => Loc.F("{0} 귀향을 도와준 일을 마을에 알렸다. 마을 은혜 +{1}", PeopleText.Subject(PersonName(receipt.CharacterB)), receipt.Amount),
    };

    private ActionExecution RunMarketHomeRoad(MarketHomeRoad? chosen)
    {
        if (chosen is not { } road || Hero is not { } hero || World.CharacterById(road.Person) is not { } resident
            || World.QuoteMarketHomeRoad(hero, resident) != road)
        {
            return new(Loc.T("더는 그 길로 돌아갈 수 없다."), Blocked: true);
        }

        int toldOn = World.Day;
        _simulation.Submit(new ShowMarketHomeRoadCommand
        {
            Tick = World.Tick, PlayerId = HeroPlayer, Sequence = _sequence++, Offer = road,
        });
        if (Time.Running || !StepOnce(wait: false))
        {
            return new(Loc.T("귀향길 소식을 전하기로 했다."));
        }

        bool started = World.SoulOf(road.Person)?.LastWith(hero.Id, MemoryKind.ShownMarketHomeRoad) == toldOn;
        if (!started)
        {
            return new(Loc.T("더는 그 길로 돌아갈 수 없다."), Blocked: true);
        }

        return road.Via >= 0
            ? new(Loc.F("{0} 먼저 {1}에 들른 뒤 {2}에 돌아가기로 했다.",
                PeopleText.Subject(PersonName(road.Person)), RegionName(road.Via), RegionName(road.Home)))
            : new(Loc.F("{0}, {1}(으)로 돌아가는 길에 올랐다.", PersonName(road.Person), RegionName(road.Home)));
    }
}
