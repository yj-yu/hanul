using Hanul.Sim.Campaign.People;
using Hanul.Sim.Core;

namespace Hanul.Sim.Campaign;

public enum MarketWelcomeChoice
{
    Provisions,
    GoodWord,
    RoadWarning,
}

public readonly record struct MarketWelcome(int Host, int Region, int ReturnDay, MarketWelcomeChoice Choice, int Amount,
    int Way = -1, int WarningDay = -1);

public sealed record AcceptMarketWelcomeCommand : SimCommand
{
    public required MarketWelcome Offer { get; init; }
}

public sealed partial class CampaignWorld
{
    private const int MarketWelcomeDays = 30;
    private const int MarketWelcomeRations = 2;
    private const int MarketWelcomeGratitude = 4;

    public Memory? RecentGuidedHomecoming(int resident, int guide, int region)
    {
        if (SoulOf(resident) is not { } soul)
            return null;

        for (int i = soul.Memories.Count - 1; i >= 0; i--)
        {
            Memory memory = soul.Memories[i];
            if (Day - memory.Day > MarketWelcomeDays || memory.Kind == MemoryKind.DisplacedByMarketHunger)
                break;
            if (memory.Kind == MemoryKind.ReturnedAfterMarketRecovery)
                return memory.Other == guide && memory.Region == region ? memory : null;
        }
        return null;
    }

    public MarketWelcome? QuoteMarketWelcome(Character hero, Character host, MarketWelcomeChoice choice)
    {
        int region = hero.Region;
        if (!IsHero(hero.Id) || !FeelsNeeds(hero) || DailyObstacle(hero) is not null || hero.Follows >= 0
            || host.Id == hero.Id || IsHero(host.Id) || host.Region != region || host.TravelTo >= 0
            || !MayTravel(host) || IsBusy(host) || IsAsleep(host) || CityAt(region) is not { Peril: 0 } town
            || RecentGuidedHomecoming(host.Id, hero.Id, region) is not { } homecoming
            || SoulOf(host.Id) is not { } soul || soul.Memories.Any(memory => memory.Kind == MemoryKind.MarketWelcomeSettled
                && memory.Other == hero.Id && memory.Region == region && memory.Value == homecoming.Day))
        {
            return null;
        }

        if (choice == MarketWelcomeChoice.RoadWarning)
        {
            int way = homecoming.Value - 1;
            return (uint)way < (uint)_ways.Count && MarketDetourDay(soul, homecoming, way) is int observed
                && ExplorerOf(hero.Id) is { } explorer && !HasBanditNewsAtLeastAsRecent(explorer, way, observed)
                ? new MarketWelcome(host.Id, region, homecoming.Day, choice, 0, way, observed) : null;
        }

        int amount = choice switch
        {
            MarketWelcomeChoice.Provisions when FoodStatus(town, 0).HasRoomToFeedReturnees =>
                Math.Min(MarketWelcomeRations, Math.Min(MaxRations - (DailyOf(hero.Id)?.Rations ?? 0), (host.Silver / MealPrice) - 1)),
            MarketWelcomeChoice.GoodWord => Math.Min(MarketWelcomeGratitude, MaxGratitude - GratitudeOf(hero.Id, region)),
            _ => 0,
        };
        return amount > 0 ? new MarketWelcome(host.Id, region, homecoming.Day, choice, amount) : null;
    }

    private int? MarketDetourDay(Soul soul, Memory homecoming, int way)
    {
        for (int i = soul.Memories.Count - 1; i >= 0; i--)
        {
            Memory memory = soul.Memories[i];
            if (memory.Day > homecoming.Day)
                continue;
            if (Day - memory.Day > RoadReportRecentDays || memory.Kind == MemoryKind.DisplacedByMarketHunger)
                break;
            if (memory.Kind == MemoryKind.MarketHomeDetour && memory.Other == homecoming.Other
                && memory.Region == homecoming.Region && memory.Value == way)
                return memory.Day;
        }
        return null;
    }

    private void AcceptMarketWelcome(AcceptMarketWelcomeCommand command)
    {
        MarketWelcome offer = command.Offer;
        if (CharacterById(HeroOf(command.PlayerId)) is not { } hero || CharacterById(offer.Host) is not { } host
            || QuoteMarketWelcome(hero, host, offer.Choice) != offer)
        {
            return;
        }

        if (offer.Choice == MarketWelcomeChoice.Provisions)
        {
            host.Silver -= offer.Amount * MealPrice;
            Daily(hero).Rations += offer.Amount;
        }
        else if (offer.Choice == MarketWelcomeChoice.GoodWord)
        {
            int gratitude = GratitudeOf(hero.Id, offer.Region) + offer.Amount;
            SetGratitude(new Gratitude(hero.Id, offer.Region, gratitude, Day));
        }

        else
        {
            Explorer explorer = ExplorerOf(hero.Id)!;
            Way way = _ways[offer.Way];
            See(explorer, way.A, RegionKnowledge.Known);
            See(explorer, way.B, RegionKnowledge.Known);
            AddJournal(explorer, JournalKind.BanditRoadWarningRelayed, offer.Region, site: offer.WarningDay, value: offer.Way);
        }

        SoulOf(host.Id)!.Remember(new Memory(Day, MemoryKind.MarketWelcomeSettled, hero.Id, offer.Region, offer.ReturnDay));
        _events.Add(new CampaignEvent(Tick, CampaignEventKind.MarketWelcomeAccepted, offer.Region, -1, -1, -1,
            hero.Id, host.Id, Value: (int)offer.Choice, Amount: offer.Choice == MarketWelcomeChoice.RoadWarning ? offer.Way : offer.Amount));
    }
}
