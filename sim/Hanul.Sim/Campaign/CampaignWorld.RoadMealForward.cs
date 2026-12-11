using Hanul.Sim.Campaign.People;

namespace Hanul.Sim.Campaign;

/// <summary>A real market purchase for the guest joining the two travellers.</summary>
public readonly record struct RoadMealOffer(int Region, int Payer, int Guest, int Commodity, int Silver);

public sealed partial class CampaignWorld
{
    private const int GuestMealRegard = 4;

    public RoadMealOffer? RoadMealToPayForward(PendingCourtEvent pending)
    {
        if (CharacterById(pending.Subject) is not { } subject || CharacterById(pending.Other) is not { } payer
            || subject.Id == payer.Id || !AtRestForSaga(subject) || !AtRestForSaga(payer)
            || IsBusy(subject) || IsAsleep(subject) || IsBusy(payer) || IsAsleep(payer))
            return null;

        int region = LocationOf(subject);
        if (LocationOf(payer) != region || CityAt(region) is not { Peril: < 2 } city || payer.Silver <= MealPrice
            || MarketFoodAt(region).InCrisis)
            return null;

        int commodity = -1, cost = payer.Silver - MealPrice + 1;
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

        if (commodity < 0)
            return null;

        Character? guest = _people.Where(person => person.Id != subject.Id && person.Id != payer.Id
                && person.Post == CharacterPost.Drifter && person.Silver <= 2 * MealPrice
                && person.Region == region && !IsHero(person.Id) && MayTravel(person) && AtRestForSaga(person)
                && !IsBusy(person) && !IsAsleep(person)
                && !AlreadyFed(person))
            .MinBy(person => (person.Silver, person.Id));
        return guest is not null ? new RoadMealOffer(region, payer.Id, guest.Id, commodity, cost) : null;

        bool AlreadyFed(Character person) =>
            SoulOf(person.Id)?.LastWith(subject.Id, MemoryKind.ReceivedRoadFood) is >= 0 and var day
            && Day - day <= RoadMemoryAccountDays;
    }

    private void PayRoadMealForward(PendingCourtEvent pending, Character subject)
    {
        if (RoadMealToPayForward(pending) is not { } offer)
            return;

        Character payer = _people[offer.Payer], guest = _people[offer.Guest];
        City city = CityAt(offer.Region)!;
        payer.Silver -= offer.Silver;
        city.Coffer += offer.Silver * 100L;
        city.Stock[offer.Commodity] -= 1000;
        _cityDirty = true;
        guest.ChangeRelation(subject.Id, GuestMealRegard);
        guest.ChangeRelation(payer.Id, GuestMealRegard);
        AddStress(guest, -2);
        SoulOf(guest.Id)?.Remember(new Memory(Day, MemoryKind.ReceivedRoadFood, subject.Id, offer.Region, offer.Commodity));
    }
}
