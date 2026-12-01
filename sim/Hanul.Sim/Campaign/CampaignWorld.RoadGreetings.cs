using Hanul.Sim.Campaign.People;
using Hanul.Sim.Core;

namespace Hanul.Sim.Campaign;

public sealed record GreetRoadTravelerCommand : SimCommand
{
    public required int Traveler { get; init; }
}

public sealed partial class CampaignWorld
{
    private const int RoadRecognitionDays = 24;

    /// <summary>Only two lone travelers on the same land leg can exchange a greeting.</summary>
    public bool CanGreetRoadTraveler(Character hero, Character traveler)
    {
        if (hero.Id == traveler.Id || !IsHero(hero.Id) || !MayTravel(hero) || !MayTravel(traveler)
            || hero.TravelTo < 0 || traveler.TravelTo < 0 || hero.ArriveTick <= Tick || traveler.ArriveTick <= Tick
            || IsBusy(hero) || IsAsleep(hero) || IsBusy(traveler) || IsAsleep(traveler)
            || WayfarerOf(hero.Id) is { Held: true })
        {
            return false;
        }

        int way = WayOfTraveller(hero);
        return way >= 0 && !IsSea(hero.Region) && !IsSea(hero.TravelTo) && way == WayOfTraveller(traveler);
    }

    /// <summary>The other person still remembers meeting this hero on the road.</summary>
    public bool RemembersRoadGreeting(int person, int hero) =>
        SoulOf(person)?.LastWith(hero, MemoryKind.RoadGreeting) is int day && day >= 0 && Day - day is >= 0 and < RoadRecognitionDays;

    private void GreetRoadTraveler(GreetRoadTravelerCommand command)
    {
        if (CharacterById(HeroOf(command.PlayerId)) is not { } hero
            || CharacterById(command.Traveler) is not { } traveler || !CanGreetRoadTraveler(hero, traveler)
            || RemembersRoadGreeting(traveler.Id, hero.Id)
            || SoulOf(hero.Id) is not { } heroSoul || SoulOf(traveler.Id) is not { } travelerSoul)
        {
            return;
        }

        heroSoul.Remember(new Memory(Day, MemoryKind.RoadGreeting, traveler.Id, traveler.Region, traveler.TravelTo));
        travelerSoul.Remember(new Memory(Day, MemoryKind.RoadGreeting, hero.Id, hero.Region, hero.TravelTo));
    }
}
