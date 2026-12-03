using Hanul.Sim.Campaign.People;
using Hanul.Sim.Core;

namespace Hanul.Sim.Campaign;

/// <summary>The refugee, meeting place and home of a verified return route.</summary>
public readonly record struct MarketHomeRoad(int Person, int Refuge, int Home);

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
        int way = WayBetween(refuge, home);
        if (way < 0 || _ways[way].Camp > 0 || WartimeTradeBlocked(refuge, home)
            || TravelObstacle(resident, home) is not null || CityAt(home) is not { Peril: 0 } homeMarket
            || !FoodStatus(homeMarket, 0).HasRoomToFeedReturnees)
        {
            return null;
        }

        return new MarketHomeRoad(resident.Id, refuge, home);
    }

    private void ShowMarketHomeRoad(ShowMarketHomeRoadCommand command)
    {
        MarketHomeRoad offered = command.Offer;
        if (CharacterById(HeroOf(command.PlayerId)) is not { } hero
            || CharacterById(offered.Person) is not { } resident || QuoteMarketHomeRoad(hero, resident) != offered)
        {
            return;
        }

        StartMarketJourney(resident, offered.Home);
        _souls[resident.Id].Remember(new Memory(Day, MemoryKind.ShownMarketHomeRoad, hero.Id, offered.Home, offered.Refuge));
    }
}
