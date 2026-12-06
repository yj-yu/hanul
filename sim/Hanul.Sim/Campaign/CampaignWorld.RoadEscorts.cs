using Hanul.Sim.Campaign.People;

namespace Hanul.Sim.Campaign;

/// <summary>A currently accepted caravan job, with the actual destination and separate settlement time.</summary>
public readonly record struct RoadEscort(int Passer, int Destination, int Arrive, int Settle, int Pay, bool AtDestination)
{
    public bool Relief { get; init; }
}

/// <summary>A place in a relief convoy that has just set out, with the cost of the shared road leg.</summary>
public readonly record struct ReliefEscortDeparture(int Wagon, int From, int To, int WagonArrival, RoadDepartureQuote Road);

public sealed partial class CampaignWorld
{
    // Market settlement can precede the rider reaching the town in the same tick.
    private readonly List<(int Hero, int From, int To)> _settledReliefAtGate = new();

    public ReliefEscortDeparture? QuoteReliefEscortDeparture(Character hero, int wagon)
    {
        if (_reliefWagonKind < 0 || !IsHero(hero.Id) || hero.Army >= 0 || hero.Follows >= 0 || DailyObstacle(hero) is not null
            || PasserById(wagon) is not { Escort: < 0 } passer || passer.Kind != _reliefWagonKind || !OnTheRoad(passer)
            || (passer.Done & (1 << (int)PasserAct.Escort)) != 0
            || LocationOf(hero) != passer.From || CityAt(passer.From) is not { Peril: < 2 }
            || CityAt(passer.To) is not { Peril: < 2 } || TravelObstacle(hero, passer.To) is not null
            || Tick - passer.Start > Math.Min(TicksPerHour, (passer.Arrive - passer.Start) / 10))
            return null;

        int personalTicks = RideTicksAt(hero, passer.From, passer.To, Tick, cliffPath: false, out var marking);
        int convoyTicks = Math.Max(personalTicks, passer.Arrive - Tick);
        return new ReliefEscortDeparture(wagon, passer.From, passer.To, passer.Arrive,
            RoadDepartureCosts(hero, passer.To, convoyTicks, marking));
    }

    private void AttachRoadEscort(Character hero, Passer passer)
    {
        passer.Escort = hero.Id;
        hero.ArriveTick = Math.Max(hero.ArriveTick, passer.Arrive);
        if (passer.Kind == _reliefWagonKind)
            passer.Arrive = hero.ArriveTick;
    }

    private void DelayReliefEscort(Character hero)
    {
        if (_reliefWagonKind < 0 || !IsHero(hero.Id))
            return;

        foreach (Passer passer in _passers)
        {
            if (passer.Kind == _reliefWagonKind && passer.Escort == hero.Id && TravelsWith(hero, passer))
                passer.Arrive = Math.Max(passer.Arrive, hero.ArriveTick);
        }
    }

    private void ReleaseReliefEscort(Character hero, bool defeated = false)
    {
        if (_reliefWagonKind < 0 || !IsHero(hero.Id))
            return;

        foreach (Passer passer in _passers)
        {
            if (passer.Kind != _reliefWagonKind || passer.Escort != hero.Id || !TravelsWith(hero, passer))
                continue;

            passer.Escort = -1;
            if (!defeated)
                passer.Done &= ~(1 << (int)PasserAct.Escort);
            _events.Add(new CampaignEvent(Tick, CampaignEventKind.ReliefEscortLost, passer.To, -1, -1, -1,
                hero.Id, Value: passer.Id));
        }
    }

    public IEnumerable<RoadEscort> ActiveRoadEscorts(Character hero)
    {
        ArgumentNullException.ThrowIfNull(hero);
        if (!hero.IsAlive || !IsHero(hero.Id))
        {
            yield break;
        }

        foreach (Passer passer in _passers)
        {
            if (passer.Escort != hero.Id)
            {
                continue;
            }

            bool atDestination = WaitingForEscortedPasser(hero, passer);
            if (atDestination || TravelsWith(hero, passer))
            {
                int settlement = RoadPostingTick(passer);
                yield return new RoadEscort(passer.Id, passer.To, passer.Arrive, settlement, ForecastEscortPay(passer), atDestination)
                {
                    Relief = passer.Kind == _reliefWagonKind,
                };
            }
        }
    }

    /// <summary>Promised silver after the current gate toll, assuming the caravan makes it safely.</summary>
    public int ForecastEscortPay(Passer passer)
    {
        ArgumentNullException.ThrowIfNull(passer);
        if (passer.Kind == _reliefWagonKind)
        {
            return passer.Silver;
        }

        Way way = _ways[passer.Way];
        int toll = HasActiveToll(way) ? TollFee(way, _passerDefs[passer.Kind].Role == "caravan") : 0;
        return EscortPay(Math.Max(0, passer.Silver - toll));
    }

    private static int EscortPay(int purse) => Math.Max(5, purse / 2);

    private static bool WaitingForEscortedPasser(Character hero, Passer passer) =>
        hero.TravelTo < 0 && hero.Region == passer.To;

    private bool FinishedGuardingRoad(Character hero, Passer passer)
    {
        if (!WaitingForEscortedPasser(hero, passer) || !_roadMemory.TryGetValue(hero.Id, out List<RoadLeg>? legs))
        {
            return false;
        }

        // Reaching the gate before the day ends does not undo protection earned on the road.
        foreach (RoadLeg leg in legs)
        {
            if (leg.From == passer.From && leg.To == passer.To && leg.Departure <= passer.Arrive && leg.Arrival >= passer.Arrive)
            {
                return true;
            }
        }
        return false;
    }
}
