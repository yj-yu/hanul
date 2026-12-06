using Hanul.Sim.Campaign.People;
using Hanul.Sim.Content;

namespace Hanul.Sim.Campaign;

/// <summary>Edible stock against the town's current wants, including connections closed by war.</summary>
public readonly record struct MarketFoodStatus(long Stock, long Demand, int BlockedRoads)
{
    public int Coverage => Demand > 0 ? (int)(Stock * 100 / Demand) : 100;
    public bool InCrisis => Demand > 0 && Coverage <= (BlockedRoads > 0 ? 60 : 25);
    public bool HasRoomToFeedReturnees => Demand > 0 && Coverage >= 75;
}

public sealed partial class CampaignWorld
{
    private const int MarketExileDays = 90;

    // Scratch values rebuilt after trade. The only lasting migration state is the person's journey and memories.
    private MarketFoodStatus[]? _marketFoodScratch;
    private int[]? _marketBlockadeScratch;
    private bool[]? _marketDepartureScratch;
    private bool[]? _marketReturnScratch;

    public MarketFoodStatus MarketFoodAt(int region)
    {
        if (CityAt(region) is not { } city)
        {
            return default;
        }

        int blocked = 0;
        foreach (TradeRoute route in _routes)
        {
            if (!route.BySea && (route.A == region || route.B == region) && WartimeTradeBlocked(route.A, route.B))
            {
                blocked++;
            }
        }

        return FoodStatus(city, blocked);
    }

    private MarketFoodStatus FoodStatus(City city, int blocked)
    {
        long stock = 0;
        long demand = 0;
        for (int i = 0; i < _commodityDefs.Length; i++)
        {
            if (_commodityDefs[i].Kind is CommodityKind.Staple or CommodityKind.Food)
            {
                demand += city.Desired[i];
                stock += Math.Min(city.Stock[i], city.Desired[i]);
            }
        }

        return new MarketFoodStatus(stock, demand, blocked);
    }

    private void MarketMigrationDaily()
    {
        var food = _marketFoodScratch ??= new MarketFoodStatus[_cities.Length];
        var blocked = _marketBlockadeScratch ??= new int[_cities.Length];
        var departed = _marketDepartureScratch ??= new bool[_cities.Length];
        var returning = _marketReturnScratch ??= new bool[_cities.Length];
        Array.Clear(blocked);
        Array.Clear(departed);
        Array.Clear(returning);
        foreach (TradeRoute route in _routes)
        {
            if (!route.BySea && WartimeTradeBlocked(route.A, route.B))
            {
                blocked[route.A]++;
                blocked[route.B]++;
            }
        }

        for (int i = 0; i < _cities.Length; i++)
        {
            food[i] = _cities[i] is { } city ? FoodStatus(city, blocked[i]) : default;
        }

        foreach (Character person in _people)
        {
            int here = person.Region;
            if ((uint)here >= (uint)food.Length || _cities[here] is null || person.TravelTo >= 0
                || person.Post != CharacterPost.Drifter || !HasOwnWill(person) || !MayTravel(person)
                || SoulOf(person.Id) is not { } soul)
            {
                continue;
            }

            Memory? activeExile = MarketExileOf(soul);
            if ((activeExile is null && (departed[here] || !food[here].InCrisis)) || IsBusy(person)
                || IsAsleep(person) || MissionOf(person.Id) is not null || InnStaysOrReturns(soul))
            {
                continue;
            }

            if (activeExile is { } exile)
            {
                int home = exile.Region;
                if (here == home)
                {
                    NoteMarketHomecoming(person, home);
                }
                else if (!returning[home] && CanWelcome(home, food[home])
                    && MarketHomeHop(here, home, food) is >= 0 and var next)
                {
                    StartMarketJourney(person, next);
                    returning[home] = true;
                    continue;
                }
                // Keep one home while the resident is living in refuge.
                if (here != home)
                {
                    continue;
                }
            }

            if (departed[here] || !food[here].InCrisis)
            {
                continue;
            }

            int refuge = -1;
            foreach (int neighbour in LinksOf(here))
            {
                if (CanWelcome(neighbour, food[neighbour]) && RefugePassageOpen(here, neighbour)
                    && (refuge < 0 || food[neighbour].Coverage > food[refuge].Coverage))
                {
                    refuge = neighbour;
                }
            }

            if (refuge >= 0)
            {
                var memory = new Memory(Day, MemoryKind.DisplacedByMarketHunger, -1, here, refuge);
                soul.Remember(memory);
                StartMarketJourney(person, refuge);
                TellTown(MarketMovementNews(person.Id, memory));
                departed[here] = true;
            }
        }
    }

    private Memory? MarketExileOf(Soul soul)
    {
        for (int i = soul.Memories.Count - 1; i >= 0; i--)
        {
            Memory memory = soul.Memories[i];
            if (Day - memory.Day > MarketExileDays || memory.Kind == MemoryKind.ReturnedAfterMarketRecovery)
            {
                break;
            }

            if (memory.Kind == MemoryKind.DisplacedByMarketHunger && (uint)memory.Region < (uint)_cities.Length)
            {
                return memory;
            }
        }

        return null;
    }

    private bool CanWelcome(int region, MarketFoodStatus food) =>
        _cities[region] is { Peril: 0 } && food.HasRoomToFeedReturnees;

    private int MarketHomeHop(int here, int home, MarketFoodStatus[]? food = null)
    {
        if (here == home)
        {
            return -1;
        }
        if (MarketHomeEdgeOpen(here, home, Tick))
        {
            return home;
        }

        foreach (int next in LinksOf(here))
        {
            if (next == home || _cities[next] is not { Peril: < 2 } stop || !MarketHomeEdgeOpen(here, next, Tick))
            {
                continue;
            }

            int arrival = Tick + TravelTicks(here, next);
            if (!(food?[next] ?? MarketFoodAt(stop.Region)).InCrisis && MarketHomeEdgeOpen(next, home, arrival))
            {
                return next;
            }
        }

        return -1;
    }

    private bool MarketHomeEdgeOpen(int from, int to, int departure) =>
        Adjacent(from, to) && RefugePassageOpen(from, to)
        && (SeasonalCrossingSeason(from, to) is null
            || CanCompleteSeasonalCrossing(from, to, departure, TravelTicksAt(from, to, departure)));

    private bool RefugePassageOpen(int from, int to)
    {
        int way = WayBetween(from, to);
        return (way < 0 || _ways[way].Camp == 0) && !WartimeTradeBlocked(from, to);
    }

    private void StartMarketJourney(Character person, int next)
    {
        person.TravelTo = next;
        person.ArriveTick = Tick + TravelTicks(person.Region, next);
    }

    private bool HoldMarketReturn(Character person, int from, int home)
    {
        if (person.Post != CharacterPost.Drifter || IsHero(person.Id) || SoulOf(person.Id) is not { } soul
            || MarketExileOf(soul) is not { } exile || exile.Region != home || InnStaysOrReturns(soul)
            || CityAt(home) is not { } market)
        {
            return false;
        }

        bool roadOpen = RefugePassageOpen(from, home);
        if (roadOpen && CanWelcome(home, FoodStatus(market, 0)))
        {
            return false;
        }

        person.TravelTo = -1;
        person.ArriveTick = -1;
        int guide = MarketHomeAdvice(soul, exile)?.Other ?? -1;
        if (guide >= 0)
        {
            _events.Add(new CampaignEvent(Tick, CampaignEventKind.MarketHomewardDelayed, from, -1, -1, -1,
                guide, person.Id, Value: home, Amount: roadOpen ? 0 : 1));
        }
        return true;
    }

    private void NoteMarketHomecoming(Character person, int region, int from = -1)
    {
        if (SoulOf(person.Id) is { } soul && MarketExileOf(soul) is { } exile && region == exile.Region
            && CanWelcome(region, FoodStatus(_cities[region]!, 0)))
        {
            Memory? advice = MarketHomeAdvice(soul, exile);
            int guide = advice?.Other ?? -1;
            if (guide >= 0)
            {
                person.ChangeRelation(guide, 3);
                _events.Add(new CampaignEvent(Tick, CampaignEventKind.MarketHomewardArrived, region, -1, -1, -1,
                    guide, person.Id));
            }
            int warning = 0;
            if (advice is { Value: var refuge } shown && from >= 0 && from != refuge
                && WayBetween(refuge, region) is >= 0 and var direct && _ways[direct].Camp > 0
                && soul.Memories.Any(memory => memory.Kind == MemoryKind.MarketHomeDetour
                    && memory.Day == shown.Day && memory.Other == guide && memory.Region == region && memory.Value == direct))
            {
                // Zero also represents homecomings from saves made before detour warnings existed.
                warning = direct + 1;
            }
            var memory = new Memory(Day, MemoryKind.ReturnedAfterMarketRecovery, guide, region, warning);
            soul.Remember(memory);
            TellTown(MarketMovementNews(person.Id, memory));
        }
    }

    private Memory? MarketHomeAdvice(Soul soul, Memory exile)
    {
        for (int index = soul.Memories.Count - 1; index >= 0; index--)
        {
            Memory memory = soul.Memories[index];
            if (memory == exile)
            {
                break;
            }
            if (memory.Kind == MemoryKind.ShownMarketHomeRoad && memory.Region == exile.Region
                && CharacterById(memory.Other) is { IsAlive: true })
            {
                return memory;
            }
        }
        return null;
    }

    private static LifeNote MarketMovementNews(int person, Memory memory) =>
        new(memory.Day * TicksPerDay, person, LifeNoteKind.MarketMovement, -1,
            memory.Kind == MemoryKind.ReturnedAfterMarketRecovery, Region: memory.Region,
            Detail: memory.Kind == MemoryKind.DisplacedByMarketHunger ? memory.Value : 0);

    // The rest of the town notices are momentary. Rebuild market movements from the resident's saved memories.
    private void RestoreMarketMovementNews()
    {
        foreach (List<LifeNote> news in _townNews.Values)
        {
            news.RemoveAll(note => note.Kind == LifeNoteKind.MarketMovement);
        }

        var movements = new List<LifeNote>();
        foreach (Soul soul in _souls)
        {
            foreach (Memory memory in soul.Memories)
            {
                if (memory.Kind is MemoryKind.DisplacedByMarketHunger or MemoryKind.ReturnedAfterMarketRecovery &&
                    memory.Day >= 0 && memory.Day <= Day && (uint)memory.Region < (uint)_cities.Length && _cities[memory.Region] is not null)
                {
                    movements.Add(MarketMovementNews(soul.Person, memory));
                }
            }
        }

        foreach (LifeNote news in movements.OrderBy(note => note.Tick).ThenBy(note => note.Person))
        {
            TellTown(news);
        }
    }
}
