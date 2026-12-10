using Hanul.Sim.Campaign.People;

namespace Hanul.Sim.Campaign;

public readonly record struct ShortRoadCamp(int Wake, int Arrive, int FatigueAfter, bool Rough);
public readonly record struct RoadCampArrival(int Tick, RoadSeasonalWait? SeasonalWait = null, long? DeadlineMargin = null);
public readonly record struct RoadCampSupplies(int RationsAtBedtime, int CanBuyBeforeLeaving, bool TheftRisk, int? BanditReportDay)
{
    public int MoreMealsNeeded { get; init; }
}
public readonly record struct RoadCampChoices(int Way, int Departure, RoadCampForecast? RegularCamp, ShortRoadCamp? ShortCamp,
    int? FatigueIfPressingOn, int? DeferredBedtime)
{
    public RoadCampForecast? RestoredCamp { get; init; }
}

public sealed partial class CampaignWorld
{
    private const int ShortRoadCampHours = 4;
    public const int RoadPressOnStress = 3;

    /// <summary>Food and known risks at the next regular camp, assuming the ride continues uninterrupted.</summary>
    public RoadCampSupplies? ForecastRoadCampSupplies(Character hero, int destination)
    {
        if (DailyOf(hero.Id) is not { } needs)
            return null;

        int packed = 0, silver = hero.Silver, gate = 0;
        RoadCampForecast? camp;
        if (hero.TravelTo == destination)
        {
            camp = ForecastRoadCamp(hero);
        }
        else if (hero.TravelTo < 0 && QuoteRoadDeparture(hero, destination) is { } quote)
        {
            camp = ForecastRoadCampOnLeg(hero, hero.Region, destination, quote.TravelTicks);
            packed = quote.Rations;
            gate = quote.GateSilver;
            silver -= quote.RationSilver + quote.GateSilver;
        }
        else
        {
            return null;
        }

        if (camp is not { } overnight)
            return null;

        int hunger = needs.Hunger;
        int meals = 0;
        int hours = overnight.Bedtime / TicksPerHour - Tick / TicksPerHour;
        for (int hour = 0; hour < hours; hour++)
        {
            hunger = Math.Min(MaxNeed, hunger + HungerPerHour);
            if (hunger >= AutoMealHunger)
            {
                hunger = Math.Max(0, hunger - MealFill);
                meals++;
            }
        }

        int remaining = Math.Max(0, needs.Rations + packed - meals);
        int buy = remaining == 0 ? Math.Max(0, meals + 1 - needs.Rations) : 0;
        if (buy > MaxRations - needs.Rations || buy * MealPrice > hero.Silver - gate
            || hero.TravelTo >= 0 || PackObstacle(hero) is not null)
            buy = 0;

        int way = WayBetween(hero.Region, destination);
        int? report = ExplorerOf(hero.Id) is { } explorer && KnownBanditReports(explorer).TryGetValue(way, out int day) ? day : null;
        return new RoadCampSupplies(remaining, buy, remaining == 0 && silver > 0 && !HasCampWatch(hero), report)
        {
            MoreMealsNeeded = Math.Max(0, meals + 1 - needs.Rations - packed),
        };
    }

    private bool HasCampWatch(Character hero) =>
        _people.Any(person => person.IsAlive && person.Post == CharacterPost.Companion && person.Follows == hero.Id);

    /// <summary>Projects a camp choice to the pinned destination, including a seasonal wait and any work due there.</summary>
    public RoadCampArrival? ForecastRoadCampArrival(Character hero, IReadOnlyList<int> stops, int leg, int legArrival, RoadLead? lead = null)
    {
        if (ForecastPinnedRoad(hero, stops, leg, Tick, legArrival, allowSeasonalWait: true) is not { } journey)
            return null;

        long? margin = lead is { } timed && timed.Region == stops[^1] ? RoadDeadlineMargin(timed, journey.Ticks) : null;
        return new RoadCampArrival(Tick + journey.Ticks, journey.FirstSeasonalWait, margin);
    }

    /// <summary>Options available on this exact leg, while a played traveler is free to decide where to rest.</summary>
    public RoadCampChoices? QuoteRoadCampChoices(Character hero)
    {
        int way = WayOfTraveller(hero);
        if (way < 0 || !IsHero(hero.Id) || !MayTravel(hero) || IsAfloat(hero) || IsBusy(hero)
            || WayfarerOf(hero.Id) is { Held: true } || DailyOf(hero.Id) is not { } needs || needs.SleepUntil > Tick
            || !_roadDepartures.TryGetValue(hero.Id, out RoadLeg leg) || !OnRecordedLeg(hero, leg))
            return null;

        bool moving = !IsHalted(hero);
        RoadCampForecast? overnight = moving ? ForecastRoadCamp(hero) : null;
        int? fatigueIfPressingOn = null;
        if (overnight is { } regular && leg.CampDeferredAt < 0 && hero.ArriveTick < (long)regular.Bedtime + TicksPerDay)
        {
            // A planned push still leaves room to get there awake if nothing delays the rider.
            long hours = ((long)hero.ArriveTick + 1) / TicksPerHour - Tick / TicksPerHour;
            long fatigue = needs.Fatigue + hours * FatiguePerHour;
            if (fatigue < CollapseFatigue)
                fatigueIfPressingOn = (int)Math.Max(needs.Fatigue, fatigue);
        }

        ShortRoadCamp? shortCamp = null;
        // Do not deliberately stop on a tidal shore or in the middle of a seasonal crossing.
        if (needs.Fatigue >= SleepyFatigue && (!WildOf(_ways[way]).Tidal || leg.CliffPath)
            && SeasonalCrossingSeason(hero.Region, hero.TravelTo) is null)
        {
            long wake = ((long)Tick / TicksPerHour + ShortRoadCampHours) * TicksPerHour;
            long arrival = (long)hero.ArriveTick + wake - Tick - 1;
            bool rough = needs.Rations <= 0;
            int rested = Math.Max(0, needs.Fatigue - ShortRoadCampHours * (rough ? RoughRestPerHour : RestPerHour));
            if (wake < int.MaxValue && arrival < int.MaxValue)
            {
                int extraRest = ForecastRoadCampAt(rested, (int)wake, arrival, leg.CampDeferredAt)?.RestTicks ?? 0;
                if (arrival + extraRest <= int.MaxValue)
                    shortCamp = new ShortRoadCamp((int)wake, (int)(arrival + extraRest), rested, rough);
            }
        }

        int? deferred = leg.CampDeferredAt > Tick ? leg.CampDeferredAt : null;
        return shortCamp.HasValue || fatigueIfPressingOn.HasValue || deferred.HasValue
            ? new RoadCampChoices(way, leg.Departure, overnight, shortCamp, fatigueIfPressingOn, deferred)
            {
                RestoredCamp = deferred.HasValue ? ForecastRoadCamp(hero, restoreBedtime: true) : null,
            }
            : null;
    }

    public bool RoadCampDeferred(Character hero) =>
        _roadDepartures.TryGetValue(hero.Id, out RoadLeg leg) && leg.CampDeferredAt > Tick && OnRecordedLeg(hero, leg);

    private void ChooseRoadCamp(ChooseRoadCampCommand command)
    {
        if (CharacterById(HeroOf(command.PlayerId)) is not { } hero
            || QuoteRoadCampChoices(hero) is not { } choices || choices.Way != command.Way || choices.Departure != command.Departure)
            return;

        RoadLeg leg = _roadDepartures[hero.Id];
        switch (command.Choice)
        {
            case RoadCampChoice.RestNow when choices.ShortCamp is { } camp:
                MakeCamp(hero, Daily(hero), camp.Wake);
                break;
            case RoadCampChoice.RidePastBedtime when choices.FatigueIfPressingOn.HasValue
                && choices.RegularCamp is { } regular && regular.Bedtime == command.Bedtime:
                _roadDepartures[hero.Id] = leg with { CampDeferredAt = regular.Bedtime };
                break;
            case RoadCampChoice.RestoreBedtime when choices.DeferredBedtime == command.Bedtime:
                _roadDepartures[hero.Id] = leg with { CampDeferredAt = -1 };
                break;
        }
    }

    private bool RideThroughBedtime(Character hero)
    {
        if (!_roadDepartures.TryGetValue(hero.Id, out RoadLeg leg) || leg.CampDeferredAt != Tick + 1
            || !OnRecordedLeg(hero, leg) || IsHalted(hero) || IsBusy(hero))
            return false;

        AddStress(hero, RoadPressOnStress);
        _events.Add(new CampaignEvent(Tick, CampaignEventKind.RodePastBedtime, LocationOf(hero), -1, -1, hero.Faction, hero.Id,
            Amount: RoadPressOnStress));
        return true;
    }
}
