using Hanul.Sim.Campaign.People;
using Hanul.Sim.Content;
using Hanul.Sim.Core;

namespace Hanul.Sim.Campaign;

public readonly record struct FrontierFoodAidQuote(int Region, int Owner, int Commodity, int Carried, int Units, long Stock, long Demand);

public sealed record DonateFrontierFoodCommand : SimCommand
{
    public required FrontierFoodAidQuote Offer { get; init; }
    public int? Quantity { get; init; }
}

public sealed partial class CampaignWorld
{
    /// <summary>Whole carried food units this local market can take during a local war threat or an acute shortage.</summary>
    public FrontierFoodAidQuote? FrontierFoodAidOf(Character hero, int region, int commodity)
    {
        if (!IsHero(hero.Id) || hero.Region != region || hero.Army >= 0 || hero.Follows >= 0 || IsAsleep(hero)
            || (uint)commodity >= (uint)_commodityDefs.Length || _commodityDefs[commodity].Kind is not (CommodityKind.Staple or CommodityKind.Food)
            || WayfarerOf(hero.Id) is not { } wayfarer || wayfarer.Satchel[commodity] <= 0
            || CityAt(region) is not { } city || LifeStateObstacle(hero) is not null)
        {
            return null;
        }

        long need = CityStewardship.UrgentStapleNeed(city, commodity);
        int carried = wayfarer.Satchel[commodity];
        int units = (int)Math.Min(carried, need / 1000);
        int owner = _regions[region].Owner;
        int service = ServiceOf(hero);
        if (units <= 0 || owner < 0 || (service >= 0 && AtWar(service, owner)) || (!WarIn(region) && !MarketFoodAt(region).InCrisis))
        {
            return null;
        }

        return new FrontierFoodAidQuote(region, owner, commodity, carried, units, city.Stock[commodity], city.Desired[commodity]);
    }

    private void DonateFrontierFood(DonateFrontierFoodCommand command)
    {
        FrontierFoodAidQuote offer = command.Offer;
        int quantity = command.Quantity ?? offer.Units;
        if (quantity <= 0 || quantity > offer.Units || CharacterById(HeroOf(command.PlayerId)) is not { } hero
            || FrontierFoodAidOf(hero, offer.Region, offer.Commodity) != offer)
        {
            return;
        }

        City city = CityAt(offer.Region)!;
        bool couldFeedReturnees = FoodStatus(city, blocked: 0).HasRoomToFeedReturnees;
        WayfarerOf(hero.Id)!.Satchel[offer.Commodity] -= quantity;
        city.Stock[offer.Commodity] += quantity * 1000L;
        _cityDirty = true;
        MarketFoodStatus supply = FoodStatus(city, blocked: 0);
        int witness = !couldFeedReturnees && supply.HasRoomToFeedReturnees ? RememberMarketRelief(city, hero, supply.Coverage) : -1;
        _events.Add(new CampaignEvent(Tick, CampaignEventKind.MarketFoodDonated, offer.Region, -1, -1, offer.Owner,
            hero.Id, witness, People: supply.Coverage, Value: offer.Commodity, Amount: quantity));
    }

    private int RememberMarketRelief(City city, Character donor, int coverage)
    {
        Character? witness = FindMarketReliefWitness(city, donor.Id);
        SoulOf(witness?.Id ?? -1)?.Remember(new Memory(Day, MemoryKind.WitnessedMarketRelief, donor.Id, city.Region, coverage));
        return witness?.Id ?? -1;
    }

    private Character? FindMarketReliefWitness(City city, int benefactor, int escort = -1)
    {
        foreach (Character person in _people)
        {
            if (person.Region == city.Region && person.TravelTo < 0 && person.Id != benefactor && person.Id != escort
                && !IsHero(person.Id) && MayTravel(person) && !IsAsleep(person) && SoulOf(person.Id) is not null)
            {
                return person;
            }
        }

        return null;
    }

    private void RecognizeReliefArrival(City city, Passer passer, int escort, int coverage)
    {
        int sponsor = passer.ReliefSponsor;
        if (sponsor < 0 && escort < 0)
        {
            return;
        }

        int witness = FindMarketReliefWitness(city, sponsor, escort)?.Id ?? -1;
        Soul? soul = witness >= 0 ? SoulOf(witness) : null;
        if (sponsor >= 0)
        {
            soul?.Remember(new Memory(Day, MemoryKind.WitnessedSponsoredRelief, sponsor, city.Region, coverage));
            if (CharacterById(sponsor) is { IsAlive: true })
            {
                int favor = 0;
                if (sponsor != escort)
                {
                    int before = GratitudeOf(sponsor, city.Region);
                    favor = Math.Min(MaxGratitude - before, Math.Min(3, passer.Units));
                    if (favor > 0)
                    {
                        SetGratitude(new Gratitude(sponsor, city.Region, before + favor, Day));
                    }
                }

                _events.Add(new CampaignEvent(Tick, CampaignEventKind.SponsoredReliefRecognized, city.Region,
                    -1, -1, -1, sponsor, witness, Amount: favor));
            }
        }

        if (escort >= 0 && escort != sponsor)
        {
            soul?.Remember(new Memory(Day, MemoryKind.WitnessedEscortedRelief, escort, city.Region, coverage));
        }
    }

    public Memory? RecentMarketReliefWitness(int person, int region, int? benefactor = null)
    {
        const int WagonRecognitionDays = 30;
        if (SoulOf(person) is not { } soul)
        {
            return null;
        }

        for (int i = soul.Memories.Count - 1; i >= 0; i--)
        {
            Memory memory = soul.Memories[i];
            int age = Day - memory.Day;
            if (age > WagonRecognitionDays)
            {
                break;
            }

            if (memory.Region == region && (!benefactor.HasValue || benefactor.Value == memory.Other)
                && (memory.Kind is MemoryKind.WitnessedSponsoredRelief or MemoryKind.WitnessedEscortedRelief
                    || (memory.Kind == MemoryKind.WitnessedMarketRelief && age <= RoadReportRecentDays)))
            {
                return memory;
            }
        }

        return null;
    }
}
