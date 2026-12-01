using Hanul.Sim.Campaign.People;

namespace Hanul.Sim.Campaign;

/// <summary>A greeting applies to the traveller's present leg rather than a future journey by the same person.</summary>
public readonly record struct RoadGreeting(int Person, int Way, int Destination, int Arrival);

public sealed partial class CampaignWorld
{
    private const int RoadGreetingRange = 55;
    private const int RoadGreetingRestDays = 3;
    private const int RoadRecognitionDays = 24;

    /// <summary>The traveler still remembers meeting this hero on the road.</summary>
    public bool RemembersRoadGreeting(int person, int hero) =>
        SoulOf(person)?.LastWith(hero, MemoryKind.MetOnRoad) is int day
        && day >= 0 && Day - day is >= 0 and < RoadRecognitionDays;

    /// <summary>Whether two independent riders are close enough along their common land journey to greet.</summary>
    public RoadGreeting? QuoteRoadGreeting(Character hero, Character other)
    {
        if (!IsHero(hero.Id) || hero.Id == other.Id || !MayTravel(hero) || !MayTravel(other) ||
            IsBusy(hero) || IsBusy(other) ||
            WayfarerOf(hero.Id) is { Held: true } || WayfarerOf(other.Id) is { Held: true })
        {
            return null;
        }

        int way = WayOfTraveller(hero);
        if (way < 0 || WayOfTraveller(other) != way || WildOf(_ways[way]).Sea ||
            hero.ArriveTick <= Tick || other.ArriveTick <= Tick ||
            SoulOf(hero.Id)?.LastWith(other.Id, MemoryKind.MetOnRoad) >= Day - RoadGreetingRestDays + 1)
        {
            return null;
        }

        int myProgress = RoadGreetingProgress(hero);
        int theirProgress = RoadGreetingProgress(other);
        if (hero.Region != other.Region)
        {
            theirProgress = 1000 - theirProgress;
        }

        return Math.Abs(myProgress - theirProgress) <= RoadGreetingRange
            ? new RoadGreeting(other.Id, way, other.TravelTo, other.ArriveTick)
            : null;
    }

    private int RoadGreetingProgress(Character person)
    {
        if (RecordedRoadProgress(person) is int progress)
        {
            return progress;
        }

        int from = person.Region;
        int to = person.TravelTo;
        int duration = IsHero(person.Id) ? RideTicks(person, from, to) : TravelTicks(from, to);
        long remaining = (long)person.ArriveTick - Tick;
        return (int)Math.Clamp(1000L - remaining * 1000L / Math.Max(1, duration), 0L, 1000L);
    }

    private void GreetRoadRider(GreetRoadRiderCommand command)
    {
        if (CharacterById(HeroOf(command.PlayerId)) is not { } hero ||
            CharacterById(command.Greeting.Person) is not { } traveller ||
            QuoteRoadGreeting(hero, traveller) != command.Greeting)
        {
            return;
        }

        RoadGreeting greeting = command.Greeting;
        EnsureSouls();
        hero.ChangeRelation(traveller.Id, 1);
        traveller.ChangeRelation(hero.Id, 1);
        SoulOf(hero.Id)?.Remember(new Memory(Day, MemoryKind.MetOnRoad, traveller.Id, hero.Region, greeting.Way));
        SoulOf(traveller.Id)?.Remember(new Memory(Day, MemoryKind.MetOnRoad, hero.Id, traveller.Region, greeting.Way));
        AddJournal(ExplorerFor(hero), JournalKind.NamedRoadGreeting, greeting.Destination, traveller.Id, greeting.Way);
        _events.Add(new CampaignEvent(Tick, CampaignEventKind.NamedRoadGreeting, greeting.Destination, -1, -1, -1,
            hero.Id, traveller.Id, Value: greeting.Way));
    }
}
