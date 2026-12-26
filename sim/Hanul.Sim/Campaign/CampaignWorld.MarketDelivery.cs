using Hanul.Sim.Campaign.People;

namespace Hanul.Sim.Campaign;

/// <summary>A shared shift in one market. Day is the start day and Until is the first tick off work.</summary>
public readonly record struct MarketDelivery(int Partner, int Region, int Day, int Until, bool Working);

public sealed partial class CampaignWorld
{
    /// <summary>Either worker can identify the crew on duty and the sacks left for one day after the shift.</summary>
    public MarketDelivery? RecentMarketDelivery(Character hero, int region) =>
        VerifiedMarketDelivery(hero, region, Tick - TicksPerDay);

    /// <summary>A returning worker's last shared delivery. This is evidence for the visit only.
    /// Sales and daylight fox guides still require the one-day RecentMarketDelivery.</summary>
    public MarketDelivery? ReturningMarketDelivery(Character hero, int region)
    {
        ArgumentNullException.ThrowIfNull(hero);
        if (!IsHero(hero.Id) || hero.Follows >= 0 || !AtMarket(hero)
            || RecentRoadLegs(hero.Id) is not { Count: >= 2 } legs || legs[0].To != region
            || VerifiedMarketDelivery(hero, region, Tick - MarketShiftRestDays * TicksPerDay) is not { Working: false } load
            || Day - load.Day >= MarketShiftRestDays)
        {
            return null;
        }

        // The goods stay put if the other hand has left. The caller must
        // check their current location and duties before showing the worker.
        // Completed legs are newest first. The journey may include other towns.
        // A cancelled departure or an arrival before clocking out cannot qualify.
        for (int i = 1; i < legs.Count; i++)
        {
            RoadLeg leg = legs[i];
            if (leg.Departure < load.Until) break;
            if (leg.From == region && leg.Arrival <= legs[0].Departure) return load;
        }
        return null;

        bool AtMarket(Character worker) => worker.TravelTo < 0 && worker.Army < 0 && worker.HeldBy < 0
            && worker.Post != CharacterPost.Prisoner && !IsJailed(worker) && LocationOf(worker) == region;
    }

    private MarketDelivery? VerifiedMarketDelivery(Character hero, int region, int expiredThrough)
    {
        ArgumentNullException.ThrowIfNull(hero);
        if (CharacterById(hero.Id) != hero || !hero.IsAlive || CityAt(region) is null
            || LifeOf(hero.Id) is not { } mine
            || LastMarketShift(mine, MarketShiftRegionKey) is not { } site || site.Other != region
            || site.Day <= expiredThrough
            || LastMarketShift(mine, MarketShiftPartnerKey) is not { } shift || shift.Other == hero.Id
            || CharacterById(shift.Other) is not { IsAlive: true } partner || LifeOf(partner.Id) is not { } theirs
            || LastMarketShift(theirs, MarketShiftRegionKey) != site
            || LastMarketShift(theirs, MarketShiftPartnerKey) != new LifeAsked(hero.Id, MarketShiftPartnerKey, shift.Day)
            || !_content.TryGetActivity(MarketShiftActivity, out var work) || work is not { Hours: > 0 })
        {
            return null;
        }

        // PayShiftWorker writes both memories up front. A late start can put the end tick on the next day.
        int until = site.Day;
        long start = until - (long)work.Hours * TicksPerHour;
        if (start < 0 || start > Tick || start / TicksPerDay != shift.Day
            || !ConfirmsMarketDelivery(hero, mine, partner.Id, region, shift.Day, until)
            || !ConfirmsMarketDelivery(partner, theirs, hero.Id, region, shift.Day, until))
        {
            return null;
        }

        return new MarketDelivery(partner.Id, region, shift.Day, until, Tick < until);
    }

    private bool ConfirmsMarketDelivery(Character worker, LifeRecord life, int other, int region, int day, int until)
    {
        if (life.BusyUntil < until || SoulOf(worker.Id)?.Memories.Contains(
                new Memory(day, MemoryKind.SharedMarketShift, other, region, MarketShiftWage)) != true)
        {
            return false;
        }

        // New work or a departure after delivery does not move the sacks out of this market.
        return Tick >= until || (life.BusyUntil == until && LocationOf(worker) == region && worker.TravelTo < 0
            && worker.Army < 0 && (worker.Follows < 0 || IsMarketCompanion(worker, other))
            && worker.HeldBy < 0 && worker.Post != CharacterPost.Prisoner
            && life.JailedUntil <= Tick && !IsAsleep(worker) && !IsOfficer(worker));
    }
}
