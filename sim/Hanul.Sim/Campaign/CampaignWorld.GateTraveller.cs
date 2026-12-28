using Hanul.Sim.Campaign.People;

namespace Hanul.Sim.Campaign;

/// <summary>One local rider offers their own next leg. No recruitment or reserved passage.</summary>
public readonly record struct GateTraveller(int Person, int From, int To);

public sealed partial class CampaignWorld
{
    public GateTraveller? GateTravellerFor(Character hero)
    {
        ArgumentNullException.ThrowIfNull(hero);
        int town = hero.Region;
        // The first claim and departure can be submitted together at tick zero.
        if ((!IsHero(hero.Id) && Tick != 0) || CharacterById(hero.Id) != hero
            || !MayTravel(hero) || DailyObstacle(hero) != null || LocationOf(hero) != town
            || CityAt(town) is not { Peril: < 2 } || WarIn(town) || QuoteRally(hero) != null || GateGuideFor(hero) != null
            || RallyAt(town) is { } report && Day - report.Offer.Day <= 1
            || SoulOf(hero.Id) is not { } player || RecentlySetOut(player))
            return null;

        // Let the receiving merchant see the delivery through before
        // offering this same traveller a ride away from the stall.
        int tending = RecentMarketPack(hero.Id, town) is { MarketSold: false } load ? load.MarketBuyer : -1;
        GateTraveller? best = null;
        int bestTrust = int.MinValue;
        foreach (Character rider in _people)
        {
            if (rider.Region != town || rider.Id == hero.Id || rider.Id == tending || rider.Post != CharacterPost.Drifter
                || !HasOwnWill(rider) || !Mingles(rider) || !MayTravel(rider)
                || IsBusy(rider) || IsAsleep(rider) || Awaiting(rider.Id) || IsWorkingMarketShift(rider)
                || rider.Stress >= 70 || rider.Nemesis == hero.Id || hero.Nemesis == rider.Id
                || MissionOf(rider.Id) != null || OathOf(rider.Id) != null || CourseOf(rider.Id) != null
                || _kitchenVisits.Any(v => v.Visitor == rider.Id)
                || SoulOf(rider.Id) is not { } soul || Day < soul.RestUntil || InnStaysOrReturns(soul)
                || PendingGuestWelcome(soul) != null || ReliefReturnIntentOf(soul) != null
                || MarketExileOf(soul) != null || CanStayWithRefugeFamily(rider)
                || RecentlySetOut(soul) || soul.LastWith(hero.Id, MemoryKind.SetOutTogether) >= Day - FreshTalkDays
                || player.LastWith(rider.Id, MemoryKind.SetOutTogether) >= Day - FreshTalkDays)
                continue;

            var nature = PersonalityOf(rider);
            int opinion = OpinionOf(rider, hero);
            int trust = opinion + nature.Sociability / 3 - rider.Stress / 2;
            if (opinion <= -30 || trust < -10 || trust <= bestTrust) continue;

            int to = GateDestination(rider, soul, nature);
            // An inaccessible leg doesn't let the hero steer the rider to a different destination.
            if (to < 0 || TravelObstacle(hero, to) != null) continue;
            bestTrust = trust;
            best = new GateTraveller(rider.Id, town, to);
        }
        return best;
    }

    private bool RecentlySetOut(Soul soul) =>
        soul.Memories.Any(m => m.Kind == MemoryKind.SetOutTogether && Day - m.Day < RoadGreetingRestDays);

    private int GateDestination(Character rider, Soul soul, AiPersonality nature)
    {
        // A personal pursuit may need retargeting at daybreak. Leave it to that person's planner.
        if (soul.HasAim && (soul.TargetPerson >= 0 || AimOf(rider) is not { } aim || Day - soul.Since > aim.Days))
            return -1;

        int town = rider.Region;
        int destination = -1;
        (int Interest, int Ticks, int Way) best = default;
        foreach (int index in WaysOf(town))
        {
            if (index < 0) continue;
            Way way = _ways[index];
            int to = way.Other(town);
            if (soul.HasAim && soul.Target != to || _sea[to] || way.Camp > 0 || WartimeTradeBlocked(town, to)
                || CityAt(to) is not { Peril: < 2 } city || WarIn(to) || TravelObstacle(rider, to) != null)
                continue;
            int ticks = TravelTicks(town, to);
            if (!CanCompleteSeasonalCrossing(town, to, Tick, ticks)) continue;

            // Free wanderers look for quiet trails, traders seek busy markets,
            // the wary keep to well-trodden roads. Other riders take the shortest leg.
            int interest = rider.HasTrait(CharacterTrait.Wanderer) ? way.Worn
                : nature.Greed > 25 ? -city.Population : nature.Boldness < 0 ? -way.Worn : 0;
            var rank = (interest, ticks, index);
            if (destination >= 0 && rank.CompareTo(best) >= 0) continue;
            best = rank;
            destination = to;
        }
        return destination;
    }

    /// <summary>A shore traveller stays by the post until the high water recedes.</summary>
    public bool GateTravellerReady(GateTraveller offer) =>
        WayBetween(offer.From, offer.To) is >= 0 and var index && (!WildOf(_ways[index]).Tidal || !IsHighTide(Tick));

    // Travel already validated the offer. The other rider keeps the normal NPC pace
    // and can arrive independently if the hero stops, turns back, or is delayed.
    private void SetOutTogether(GateTraveller offer, Character hero)
    {
        Character rider = _people[offer.Person];
        rider.TravelTo = offer.To;
        rider.ArriveTick = Tick + TravelTicks(offer.From, offer.To);
        Soul player = _souls[hero.Id];
        Soul other = _souls[rider.Id];
        if (other.HasAim) other.Steps++;
        player.Remember(new Memory(Day, MemoryKind.SetOutTogether, rider.Id, offer.From, offer.To));
        other.Remember(new Memory(Day, MemoryKind.SetOutTogether, hero.Id, offer.From, offer.To));
    }
}
