using Hanul.Sim.Campaign.People;

namespace Hanul.Sim.Campaign;

/// <summary>A meal for the guest joining the two travellers, bought at market or shared from a satchel.</summary>
public readonly record struct RoadMealOffer(int Region, int Payer, int Guest, int Commodity, int Silver);

public sealed partial class CampaignWorld
{
    private const int GuestMealRegard = 4;

    public RoadMealOffer? RoadMealToPayForward(PendingCourtEvent pending, bool fromSatchel = false)
    {
        if (CharacterById(pending.Subject) is not { } subject || CharacterById(pending.Other) is not { } companion
            || subject.Id == companion.Id || !AtRestForSaga(subject) || !AtRestForSaga(companion)
            || IsBusy(subject) || IsAsleep(subject) || IsBusy(companion) || IsAsleep(companion))
            return null;

        int region = LocationOf(subject);
        if (LocationOf(companion) != region || CityAt(region) is not { Peril: < 2 } city)
            return null;

        int commodity, cost;
        if (fromSatchel)
        {
            commodity = WayfarerOf(subject.Id) is { } cargo ? LargestEdibleStack(cargo) : -1;
            cost = 0;
        }
        else
        {
            (commodity, cost) = MarketRoadMeal(city, companion.Silver);
        }

        if (commodity < 0)
            return null;

        Character? guest = _people.Where(person => person.Id != subject.Id && person.Id != companion.Id
                && person.Post == CharacterPost.Drifter && person.Silver <= 2 * MealPrice
                && person.Region == region && !IsHero(person.Id) && MayTravel(person) && AtRestForSaga(person)
                && !IsBusy(person) && !IsAsleep(person)
                && !AlreadyFed(person))
            .MinBy(person => (person.Silver, person.Id));
        return guest is not null
            ? new RoadMealOffer(region, fromSatchel ? subject.Id : companion.Id, guest.Id, commodity, cost)
            : null;

        bool AlreadyFed(Character person) =>
            SoulOf(person.Id)?.LastWith(subject.Id, MemoryKind.ReceivedRoadFood) is >= 0 and var day
            && Day - day <= RoadMemoryAccountDays;
    }

    private (int Commodity, int Cost) MarketRoadMeal(City city, int purse)
    {
        if (purse <= MealPrice || MarketFoodAt(city.Region).InCrisis)
            return (-1, 0);

        int commodity = -1, cost = purse - MealPrice + 1;
        for (int i = 0; i < city.Stock.Length; i++)
        {
            if (!TrailFood(i) || city.Stock[i] - city.Desired[i] < 1000)
                continue;
            int price = (int)((PriceOf(city, i) + 99L) / 100);
            if (price >= cost)
                continue;
            commodity = i;
            cost = price;
        }

        return (commodity, cost);
    }

    private void PayRoadMealForward(PendingCourtEvent pending, Character subject, bool fromSatchel = false)
    {
        if (RoadMealToPayForward(pending, fromSatchel) is not { } offer)
            return;

        if (fromSatchel)
        {
            WayfarerOf(subject.Id)!.Satchel[offer.Commodity]--;
        }
        else
        {
            City city = CityAt(offer.Region)!;
            _people[offer.Payer].Silver -= offer.Silver;
            city.Coffer += offer.Silver * 100L;
            city.Stock[offer.Commodity] -= 1000;
            _cityDirty = true;
        }

        Character guest = _people[offer.Guest];
        guest.ChangeRelation(subject.Id, GuestMealRegard);
        guest.ChangeRelation(pending.Other, GuestMealRegard);
        AddStress(guest, -2);
        SoulOf(guest.Id)?.Remember(new Memory(Day, MemoryKind.ReceivedRoadFood, subject.Id, offer.Region, offer.Commodity));
    }
}
