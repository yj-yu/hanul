using Hanul.Sim.Campaign;
using Hanul.Sim.Campaign.People;

namespace Hanul.Client.Campaign;

public sealed partial class CampaignRun
{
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
