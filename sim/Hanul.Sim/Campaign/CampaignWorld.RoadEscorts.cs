using Hanul.Sim.Campaign.People;

namespace Hanul.Sim.Campaign;

/// <summary>A currently accepted caravan job, with the actual destination and separate settlement time.</summary>
public readonly record struct RoadEscort(int Passer, int Destination, int Arrive, int Settle, int Pay, bool AtDestination);

public sealed partial class CampaignWorld
{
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
                yield return new RoadEscort(passer.Id, passer.To, passer.Arrive, settlement, ForecastEscortPay(passer), atDestination);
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
