using Hanul.Sim.Campaign.People;
using Hanul.Sim.Core;

namespace Hanul.Sim.Campaign;

/// <summary>The refugee, meeting place and home of a verified return route.</summary>
public readonly record struct MarketHomeRoad(int Person, int Refuge, int Home, int Via = -1)
{
    public int FirstStop => Via >= 0 ? Via : Home;
}

public sealed record ShowMarketHomeRoadCommand : SimCommand
{
    public required MarketHomeRoad Offer { get; init; }
}

public sealed partial class CampaignWorld
{
    public MarketHomeRoad? QuoteMarketHomeRoad(Character hero, Character resident)
    {
        if (hero.Id == resident.Id || !IsHero(hero.Id) || DailyObstacle(hero) is not null
            || CityAt(hero.Region) is not { Peril: < 2 } || resident.Region != hero.Region
            || resident.TravelTo >= 0 || resident.Post != CharacterPost.Drifter || !HasOwnWill(resident)
            || !MayTravel(resident) || IsBusy(resident) || IsAsleep(resident) || MissionOf(resident.Id) is not null
            || SoulOf(resident.Id) is not { } soul || InnStaysOrReturns(soul) || MarketExileOf(soul) is not { Region: var home })
        {
            return null;
        }

        int refuge = hero.Region;
        if (CityAt(home) is not { } homeMarket || !CanWelcome(home, FoodStatus(homeMarket, 0))
            || MarketHomeHop(refuge, home) is not (>= 0 and var next) || TravelObstacle(resident, next) is not null)
        {
            return null;
        }

        return new MarketHomeRoad(resident.Id, refuge, home, next == home ? -1 : next);
    }

    private void ShowMarketHomeRoad(ShowMarketHomeRoadCommand command)
    {
        MarketHomeRoad offered = command.Offer;
        if (CharacterById(HeroOf(command.PlayerId)) is not { } hero
            || CharacterById(offered.Person) is not { } resident || QuoteMarketHomeRoad(hero, resident) != offered)
        {
            return;
        }

        StartMarketJourney(resident, offered.FirstStop);
        Soul soul = _souls[resident.Id];
        soul.Remember(new Memory(Day, MemoryKind.ShownMarketHomeRoad, hero.Id, offered.Home, offered.Refuge));
        if (offered.Via >= 0 && WayBetween(offered.Refuge, offered.Home) is >= 0 and var direct && _ways[direct].Camp > 0)
            soul.Remember(new Memory(Day, MemoryKind.MarketHomeDetour, hero.Id, offered.Home, direct));
    }
}
