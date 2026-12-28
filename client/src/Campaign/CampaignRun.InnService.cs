using Hanul.Sim.Campaign;
using Hanul.Sim.Campaign.People;
using Hanul.Sim.Core;
using Hanul.Shared.Time;

namespace Hanul.Client.Campaign;

internal enum InnOrder { Dine, Lodge, Sleep, Pack, Home }

// The clock can run between showing a choice and accepting it. Compare only
// the terms of that offer so an unrelated change won't cancel an order.
internal readonly record struct InnTerms(int Hero, int Region, int Day, int HomeRegion, int PaidUntil,
    int InnPrice, int HomePrice, int SleepPrice)
{
    internal bool Home => HomeRegion == Region;
    internal bool Room => PaidUntil >= Day;
    internal bool Outside => SleepPrice < 0;

    internal bool Matches(InnOrder order, InnTerms now)
    {
        if (Hero != now.Hero || Region != now.Region) return false;
        return order switch
        {
            InnOrder.Lodge => Day == now.Day && PaidUntil == now.PaidUntil && Home == now.Home && InnPrice == now.InnPrice,
            InnOrder.Sleep => Day == now.Day && PaidUntil == now.PaidUntil && Home == now.Home && SleepPrice == now.SleepPrice,
            InnOrder.Home => HomeRegion == now.HomeRegion && HomePrice == now.HomePrice,
            _ => true, // The meal and road ration have fixed prices.
        };
    }
}

public sealed partial class CampaignRun
{
    internal InnTerms QuoteInn(Character hero, int region)
    {
        int day = World.Day, home = World.HomeOf(hero), price = World.InnPrice(region);
        int paidUntil = World.DailyOf(hero.Id) is { } bed && bed.LodgedRegion == region && bed.LodgedUntilDay >= day
            ? bed.LodgedUntilDay : -1;
        // BedDown at the inn uses a paid bed first, buys a room if possible,
        // and otherwise sleeps rough. A change between these needs a new choice.
        int sleep = home == region || paidUntil >= day ? 0 : hero.Silver >= price ? price : -1;
        return new(hero.Id, region, day, home, paidUntil, price, World.HomePrice(region), sleep);
    }

    // TownView checks the inn and the keeper's reach. Recheck the person's
    // actual settlement here, even on the paused first visit before a claim.
    internal string? InnObstacle(Character hero, int region, InnOrder order)
    {
        if (!hero.IsAlive || hero.Id != HeroId) return "self";
        if (!HeroMode || Autoplay) return "state";
        if (World.DailyObstacle(hero) is { } blocked) return blocked;
        if (region < 0 || hero.Region != region || World.LocationOf(hero) != region
            || StationaryTownOf(hero) != region) return "place";
        if (!CanActAtTea) return "busy";

        bool claimed = World.IsHero(hero.Id);
        if (_simulation.Commands.NextTick == World.Tick)
        {
            foreach (var queued in _simulation.Commands.Snapshot())
            {
                if (queued.PlayerId != HeroPlayer || queued.Tick != World.Tick) continue;
                if (queued.Sequence >= _sequence) return "busy";
                // A monthly plan writes slots only. Never advance an earlier
                // purchase, invitation or departure by taking another order.
                if (claimed && queued is SetAgendaCommand) continue;
                if (claimed || !AwaitingInitialClaim || queued is not ClaimHeroCommand { Needs: true } initial
                    || initial.CharacterId != hero.Id) return "busy";
                claimed = true;
            }
        }
        if (!claimed && !(AwaitingInitialClaim && _sequence == 0)) return "state";

        return order switch
        {
            InnOrder.Dine => World.DineObstacle(hero),
            InnOrder.Lodge when World.HomeOf(hero) == region => "home",
            InnOrder.Lodge => World.LodgeObstacle(hero, 1),
            InnOrder.Sleep => null, // Already checked the daily obstacles.
            InnOrder.Pack => World.PackObstacle(hero),
            InnOrder.Home => World.HomeObstacle(hero),
            _ => "state",
        };
    }

    // A walk home can be interrupted. Check the same offer before setting out
    // and on arrival, without claiming the hero or queuing an order in between.
    internal string? CheckInnOrder(int region, InnOrder choice, InnTerms shown)
    {
        if (Hero is not { IsAlive: true } hero) return "self";
        if (!shown.Matches(choice, QuoteInn(hero, region))) return "changed";
        return InnObstacle(hero, region, choice);
    }

    internal string? ServeAtInn(int region, InnOrder choice, InnTerms shown)
    {
        if (CheckInnOrder(region, choice, shown) is { } why) return why;

        int tick = World.Tick, player = HeroPlayer;
        bool waitForMorning = choice == InnOrder.Sleep && Time.PlayerPaused && Time.LastStop == AutoPauseKind.None;
        ResumeInitialClaim();
        SimCommand order = choice switch
        {
            InnOrder.Dine => new DineCommand { Tick = tick, PlayerId = player, Sequence = _sequence++ },
            InnOrder.Lodge => new LodgeCommand { Tick = tick, PlayerId = player, Sequence = _sequence++, Nights = 1 },
            InnOrder.Sleep => new SleepCommand { Tick = tick, PlayerId = player, Sequence = _sequence++, Hours = CampaignWorld.NightHours },
            InnOrder.Pack => new PackCommand { Tick = tick, PlayerId = player, Sequence = _sequence++, Meals = 1 },
            _ => new BuyHomeCommand { Tick = tick, PlayerId = player, Sequence = _sequence++ },
        };
        int first = _fresh.Count;
        _simulation.Submit(order);
        // Follow the normal one-tick path, including calendar stops, without
        // unpausing. A refused tick must never charge the player later.
        if (!AdvanceClockTick())
        {
            _simulation.Commands.Remove(order);
            return "busy";
        }
        WatchCalendar(tick, World.Tick);

        // A tick can also include wages, automatic meals and road purchases.
        // Only the new receipt for this person, town and order counts.
        for (int i = first; i < _fresh.Count; i++)
        {
            var e = _fresh[i];
            if (e.Tick != tick || e.CharacterA != shown.Hero || e.Region != region) continue;
            bool served = order switch
            {
                DineCommand => e.Kind == CampaignEventKind.Dined && e.Amount == CampaignWorld.DinnerPrice,
                LodgeCommand => e.Kind == CampaignEventKind.Lodged && e.Amount == 1,
                SleepCommand => e.Kind == CampaignEventKind.Slept && e.Amount == CampaignWorld.NightHours,
                PackCommand => e.Kind == CampaignEventKind.Packed && e.Value == -1 && e.Amount == 1,
                _ => e.Kind == CampaignEventKind.HomeBought,
            };
            if (!served) continue;
            if (waitForMorning) BeginTownRest(region, shown.Hero);
            return null;
        }
        return "busy";
    }
}
