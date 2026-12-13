using Hanul.Sim.Campaign.People;

namespace Hanul.Sim.Campaign;

public enum RoadLeadKind { Mission, Rumour, Site, Pilgrim, ChildhoodLesson, MemorialVisit, TravellerDirections }
public enum RoadIntent { KeepPromises, HelpPeople, Explore }

/// <summary>A lead available to the traveller, with travel estimated from the map they know.</summary>
public readonly record struct RoadLead(RoadLeadKind Kind, int Id, int Region, int? TravelHours, int NextRegion, int? DueDay);

public enum RoadContinuationPreference { Fastest, LowestToll, FewerBanditReports }

public enum RoadItineraryKind { Fastest, LowestToll, Alternate, FewerBanditReports, Sailing, BanditDetour, SeasonalWait, TravellerDirections, ShelterDetour }
public readonly record struct ReportedBanditLeg(int Way, int From, int To, int Day);
public readonly record struct RoadBanditOutlook(ReportedBanditLeg Report, int? EntryTick)
{
    public int? AgeAtEntry => EntryTick / CampaignWorld.TicksPerDay - Report.Day;
    public bool OlderOnArrival => AgeAtEntry > CampaignWorld.RoadReportRecentDays;
}
public readonly record struct RoadLandingDetour(ReportedBanditLeg Warning, RoadItinerary Route)
{
    public RoadBanditOutlook? Outlook { get; init; }
}
public readonly record struct RoadSeasonalWait(int From, int To, int Arrival, int Departure);
public readonly record struct RoadSeasonalPassage(int From, int To, int Departure);
public readonly record struct PinnedRoadForecast(int Ticks, int GateToll, RoadCampForecast? FirstCamp,
    RoadSeasonalWait? FirstSeasonalWait)
{
    public RoadSeasonalPassage? FirstSeasonalPassage { get; init; }
}
public readonly record struct RoadShelterLayover(RoadRestStop Stop, RoadRestBenefits Benefits, int TravelTicks)
{
    public RoadSeasonalPassage? LaterOpening { get; init; }
}
public readonly record struct RoadShelterPlanReview(int? ContinueTicks, int? RestTicks, RoadItinerary? Shortcut)
{
    public RoadSeasonalPassage? LaterOpening { get; init; }
}
public readonly record struct RoadInnStop(int Hours, int Wake, int FatigueAfter, int Silver, int? TravelTicks,
    RoadCampForecast? NextLegCamp, RoadSeasonalWait? FirstSeasonalWait)
{
    public RoadRestStop? RecordedStop { get; init; }
    public RoadSeasonalPassage? FirstSeasonalPassage { get; init; }
}

public readonly record struct RoadItinerary(IReadOnlyList<int> Regions, int TravelTicks, int GateToll, RoadItineraryKind Kind)
{
    public int TravelHours => (int)((TravelTicks + (long)CampaignWorld.TicksPerHour - 1) / CampaignWorld.TicksPerHour);
    public int ReportedLegs { get; init; }
    public int OlderReportsOnArrival { get; init; }
    public int? LatestReportDay { get; init; }
    public RoadCampForecast? FirstCamp { get; init; }
    public RoadSeasonalWait? FirstSeasonalWait { get; init; }
    public RoadSeasonalPassage? FirstSeasonalPassage { get; init; }
    public RoadRestStop? Shelter { get; init; }
}

public sealed partial class CampaignWorld
{
    public const int RoadLeadLimit = 6;
    public const int RoadReportRecentDays = 12;
    private const int BanditRetreatFollowUpDays = 2;

    /// <summary>Estimate one known leg at its projected departure; a seasonal link must remain open through the crossing.</summary>
    public int? EstimateRoadLegTicks(Character hero, int from, int to, int departure)
    {
        // Ordinary roads also depend on the departure's season, tide and remaining guide days.
        int ticks = RideTicksAt(hero, from, to, departure);
        return CanCompleteSeasonalCrossing(from, to, departure, ticks) ? ticks : null;
    }

    /// <summary>Estimate the remaining pinned journey. An alternate arrival can replace the timing of the leg in progress.</summary>
    public PinnedRoadForecast? ForecastPinnedRoad(Character hero, IReadOnlyList<int> stops, int firstLeg,
        int departure, int? currentLegArrival = null, bool allowSeasonalWait = false) =>
        ForecastPinnedRoad(hero, stops, firstLeg, departure, currentLegArrival, departureFatigue: null, allowSeasonalWait);

    /// <summary>Prices a bed at the current stop and estimates the pinned ride if the traveller departs when they wake.</summary>
    public RoadInnStop? ForecastRoadInnStop(Character hero, IReadOnlyList<int> stops, int firstLeg, int hours = 4)
    {
        if (hours is < 1 or > 16 || (uint)firstLeg >= (uint)stops.Count || !IsHero(hero.Id) || !MayTravel(hero)
            || hero.TravelTo >= 0 || DailyObstacle(hero) is not null || DailyOf(hero.Id) is not { Fatigue: >= RestPerHour } daily
            || !TravelLinksOf(hero.Region).Contains(stops[firstLeg]))
            return null;

        int price = HasPaidBed(daily, hero.Region, Day) ? 0 : InnPrice(hero.Region);
        return hero.Silver < price ? null : ForecastRestBeforeRoad(hero, stops, firstLeg, daily, hours, price);
    }

    /// <summary>The longest inn stop of up to eight hours that still catches the current crossing from this shore.</summary>
    public RoadInnStop? ForecastRoadInnStopBeforeCrossing(Character hero, IReadOnlyList<int> stops, int firstLeg)
    {
        if ((uint)firstLeg >= (uint)stops.Count || hero.TravelTo >= 0
            || ForecastSeasonalLastDeparture(hero, hero.Region, stops[firstLeg], Tick) is not int deadline)
            return null;

        int hours = Math.Min(8, (deadline - Tick - 1) / TicksPerHour);
        for (; hours > 0; hours--)
        {
            RoadInnStop? offer = ForecastRoadInnStop(hero, stops, firstLeg, hours);
            if (!offer.HasValue)
                return null;
            if (offer.Value.FirstSeasonalPassage is { } passage && passage.Departure <= deadline)
                return offer;
        }
        return null;
    }

    /// <summary>Estimates the remaining journey after resting at a well or tea house recorded in the travel journal.</summary>
    public RoadInnStop? ForecastRoadRestStop(Character hero, RoadRestStop stop, IReadOnlyList<int> stops, int firstLeg,
        int earliestDeparture = 0) => ForecastRoadRestStop(hero, stop, stops, firstLeg, earliestDeparture, null);

    private RoadInnStop? ForecastRoadRestStop(Character hero, RoadRestStop stop, IReadOnlyList<int> stops, int firstLeg,
        int earliestDeparture, List<RoadSeasonalPassage>? crossings)
    {
        if ((uint)firstLeg >= (uint)stops.Count || hero.TravelTo >= 0 || !CanRestAtRoadStop(hero, stop)
            || DailyOf(hero.Id) is not { } daily || !TravelLinksOf(stop.Region).Contains(stops[firstLeg]))
            return null;

        return ForecastRestBeforeRoad(hero, stops, firstLeg, daily, stop.Hours, price: 0, earliestDeparture, crossings) is { } forecast
            ? forecast with { RecordedStop = stop } : null;
    }

    /// <summary>The recorded shelters this journey can use, ordered by arrival time and benefits.</summary>
    public IReadOnlyList<RoadShelterLayover> ForecastRoadShelterLayovers(Character hero, IReadOnlyList<int> stops)
    {
        if (stops.Count < 2 || hero.TravelTo >= 0 || !MayTravel(hero) || DailyOf(hero.Id) is null)
            return [];

        var available = new List<RoadShelterLayover>();
        List<RoadSeasonalPassage>? directCrossings = null;
        foreach (RoadRestStop stop in KnownRoadRestStops(hero))
        {
            var crossingsAfterRest = new List<RoadSeasonalPassage>();
            if (QuoteRoadShelterLayover(hero, stops, 0, stop, crossings: crossingsAfterRest) is { } candidate)
            {
                if (directCrossings is null)
                {
                    directCrossings = new();
                    if (ForecastPinnedRoad(hero, stops, 0, Tick, null, null, allowSeasonalWait: true, crossings: directCrossings) is null)
                        directCrossings.Clear();
                }
                available.Add(candidate with { LaterOpening = LaterSeasonalOpening(directCrossings, crossingsAfterRest) });
            }
        }

        return available.OrderBy(candidate => (candidate.TravelTicks, !candidate.Benefits.Supplies, -candidate.Benefits.Comfort)).ToArray();
    }

    public RoadShelterLayover? ForecastRoadShelterLayover(Character hero, IReadOnlyList<int> stops)
    {
        var available = ForecastRoadShelterLayovers(hero, stops);
        return available.Count > 0 ? available[0] : null;
    }

    public RoadShelterLayover? ForecastPlannedRoadShelter(Character hero, IReadOnlyList<int> stops, int firstLeg, RoadRestStop stop) =>
        DailyOf(hero.Id) is not null && MayTravel(hero) && KnownRoadRestStops(hero).Contains(stop)
            ? QuoteRoadShelterLayover(hero, stops, firstLeg, stop) : null;

    /// <summary>Compare continuing, keeping the rest stop, and changing roads without the planned rest.</summary>
    public RoadShelterPlanReview ReviewRoadShelterPlan(Character hero, IReadOnlyList<int> stops, int firstLeg,
        RoadRestStop shelter, int? waitUntil = null)
    {
        if ((uint)firstLeg >= (uint)stops.Count || !MayTravel(hero) || IsAsleep(hero) || IsHalted(hero))
            return default;

        int departure = Math.Max(Tick, waitUntil ?? Tick);
        var directCrossings = new List<RoadSeasonalPassage>();
        var crossingsAfterRest = new List<RoadSeasonalPassage>();
        int? continueTicks = ForecastPinnedRoad(hero, stops, firstLeg, departure, null, null,
            allowSeasonalWait: true, crossings: directCrossings)?.Ticks;
        int? restTicks = LocationOf(hero) == shelter.Region
            ? ForecastRoadRestStop(hero, shelter, stops, firstLeg, departure, crossingsAfterRest)?.TravelTicks
            : KnownRoadRestStops(hero).Contains(shelter)
                ? QuoteRoadShelterLayover(hero, stops, firstLeg, shelter, departure, crossingsAfterRest)?.TravelTicks : null;
        return new RoadShelterPlanReview(continueTicks, restTicks, BetterRoadWithoutShelter())
        {
            LaterOpening = continueTicks.HasValue && restTicks.HasValue
                ? LaterSeasonalOpening(directCrossings, crossingsAfterRest) : null,
        };

        RoadItinerary? BetterRoadWithoutShelter()
        {
            if (hero.TravelTo >= 0)
                return null;

            RoadItinerary? best = null;
            foreach (RoadItinerary candidate in RoadItineraries(hero, stops[^1]))
            {
                if (candidate.Regions.SequenceEqual(stops.Skip(firstLeg)))
                    continue;

                int leaves = candidate.Regions[0] == stops[firstLeg] ? departure : Tick;
                if (ForecastPinnedRoad(hero, candidate.Regions, 0, leaves, allowSeasonalWait: true) is not { } trip
                    || continueTicks is int current && trip.Ticks >= current
                    || best is { } faster && (trip.Ticks, trip.GateToll).CompareTo((faster.TravelTicks, faster.GateToll)) >= 0)
                    continue;

                best = candidate with
                {
                    TravelTicks = trip.Ticks, GateToll = trip.GateToll,
                    FirstCamp = trip.FirstCamp, FirstSeasonalWait = trip.FirstSeasonalWait, FirstSeasonalPassage = trip.FirstSeasonalPassage,
                };
            }
            return best;
        }
    }

    private RoadShelterLayover? QuoteRoadShelterLayover(Character hero, IReadOnlyList<int> stops, int firstLeg, RoadRestStop stop,
        int? departure = null, List<RoadSeasonalPassage>? crossings = null)
    {
        if ((uint)firstLeg >= (uint)stops.Count || stops[^1] == stop.Region || LocationOf(hero) == stop.Region
            || !stops.Skip(firstLeg).Contains(stop.Region) || WarIn(stop.Region))
            return null;

        return ForecastPinnedRoad(hero, stops, firstLeg, departure ?? Tick, currentLegArrival: null, departureFatigue: null,
            allowSeasonalWait: true, layover: stop, crossings: crossings) is { } trip
            ? new RoadShelterLayover(stop, RoadRestBenefitsAt(hero, stop), trip.Ticks) : null;
    }

    private RoadSeasonalPassage? LaterSeasonalOpening(List<RoadSeasonalPassage> direct, List<RoadSeasonalPassage> afterRest)
    {
        // Both forecasts follow the same legs, so crossings appear in the same order even after a delay.
        foreach (var (planned, passage) in direct.Zip(afterRest))
        {
            if (OpeningDay(passage) > OpeningDay(planned))
                return passage;
        }
        return null;

        int OpeningDay(RoadSeasonalPassage crossing) => crossing.Departure / TicksPerDay - SeasonAt(crossing.Departure).Day;
    }

    private RoadInnStop? ForecastRestBeforeRoad(Character hero, IReadOnlyList<int> stops, int firstLeg,
        DailyRecord daily, int hours, int price, int earliestDeparture = 0, List<RoadSeasonalPassage>? crossings = null)
    {
        long wake = (long)Tick + 1 + hours * TicksPerHour;
        if (wake > int.MaxValue)
            return null;

        int restHours = (int)(wake / TicksPerHour - Tick / TicksPerHour);
        int fatigue = Math.Max(0, daily.Fatigue - restHours * RestPerHour);
        var trip = ForecastPinnedRoad(hero, stops, firstLeg, Math.Max((int)wake, earliestDeparture), currentLegArrival: null,
            departureFatigue: fatigue, allowSeasonalWait: true, crossings: crossings);
        return new RoadInnStop(hours, (int)wake, fatigue, price, trip?.Ticks, trip?.FirstCamp, trip?.FirstSeasonalWait)
        {
            FirstSeasonalPassage = trip?.FirstSeasonalPassage,
        };
    }

    private PinnedRoadForecast? ForecastPinnedRoad(Character hero, IReadOnlyList<int> stops, int firstLeg,
        int departure, int? currentLegArrival, int? departureFatigue, bool allowSeasonalWait = false, RoadRestStop? layover = null,
        List<RoadSeasonalPassage>? crossings = null, Action<int, int, int>? visitLeg = null)
    {
        if ((uint)firstLeg >= (uint)stops.Count || departure < Tick
            || currentLegArrival.HasValue && (hero.TravelTo < 0 || currentLegArrival < Tick)
            || hero.TravelTo >= 0 && (hero.TravelTo != stops[firstLeg] || departure != Tick))
        {
            return null;
        }

        int from = LocationOf(hero);
        if ((uint)from >= (uint)RegionCount)
            return null;

        long arrives = departure;
        RoadSeasonalWait? firstWait = null;
        RoadSeasonalPassage? firstPassage = null;
        int toll = 0;
        RoadCampForecast? firstCamp = departure != Tick || currentLegArrival.HasValue ? null
            : hero.TravelTo < 0 ? ForecastRoadCamp(hero, stops[firstLeg]) : ForecastRoadCamp(hero);
        for (int leg = firstLeg; leg < stops.Count; leg++)
        {
            int to = stops[leg];
            if (!TravelLinksOf(from).Contains(to))
                return null;

            if (leg == firstLeg && hero.TravelTo == to)
            {
                visitLeg?.Invoke(from, to, Tick);
                arrives = currentLegArrival ?? Math.Max(Tick, hero.ArriveTick);
                if (!currentLegArrival.HasValue)
                {
                    if (RoadRestUntil(hero) is int wake)
                        arrives += Math.Max(0, wake - Tick - 1);
                    else if (firstCamp is { } ahead)
                        arrives += ahead.RestTicks;
                }
            }
            else
            {
                int legDeparture = (int)arrives;
                if (EstimateRoadLegTicks(hero, from, to, legDeparture) is not int legTicks)
                {
                    if (!allowSeasonalWait || NextSeasonalLeg(hero, from, to, (int)arrives) is not { } crossing)
                        return null;

                    firstWait ??= new RoadSeasonalWait(from, to, (int)arrives, crossing.Departure);
                    arrives = crossing.Departure;
                    legTicks = crossing.Ticks;
                    if (leg == firstLeg)
                        firstCamp = null;
                }

                if ((firstPassage is null || crossings is not null) && SeasonalCrossingSeason(from, to) is not null)
                {
                    var passage = new RoadSeasonalPassage(from, to, (int)arrives);
                    firstPassage ??= passage;
                    crossings?.Add(passage);
                }
                visitLeg?.Invoke(from, to, (int)arrives);
                int way = WayBetween(from, to);
                toll += HeroToll(hero, way, to, (int)arrives);
                // A rest quote knows fatigue at wake-up, before any wait for a crossing.
                if (leg == firstLeg && arrives == legDeparture && departureFatigue is int rested
                    && way >= 0 && !WildOf(_ways[way]).Sea)
                    firstCamp = ForecastRoadCampAt(rested, (int)arrives, arrives + legTicks);
                arrives += legTicks;
                if (leg == firstLeg && firstCamp is { } overnight)
                    arrives += overnight.RestTicks;
            }

            if (layover is { } shelter && to == shelter.Region)
            {
                if (RoadRestStopAvailableDay(hero, shelter) is int available && arrives / TicksPerDay < available)
                    return null;

                arrives += 1L + shelter.Hours * TicksPerHour;
                layover = null;
            }

            if (arrives > int.MaxValue)
                return null;

            from = to;
        }

        return new PinnedRoadForecast((int)arrives - Tick, toll, firstCamp, firstWait) { FirstSeasonalPassage = firstPassage };
    }

    /// <summary>Ticks to spare after the estimated ride and any work the lead requires.</summary>
    public long? RoadDeadlineMargin(RoadLead lead, int travelTicks)
    {
        if (lead.DueDay is not int day)
        {
            return null;
        }

        int actionHours = lead.Kind switch
        {
            RoadLeadKind.Rumour => RumourInquiryHours,
            RoadLeadKind.MemorialVisit => MemorialStoryHours,
            _ => 0,
        };
        long actionTicks = (long)actionHours * TicksPerHour;
        return ((long)day + 1) * TicksPerDay - Tick - actionTicks - travelTicks;
    }

    /// <summary>The destination and deadline of a solo errand that can be planned from the mission board.</summary>
    public RoadLead? MissionRoadLead(Character hero, Mission mission)
    {
        if (!IsHero(hero.Id) || hero.TravelTo >= 0 || !MayTravel(hero)
            || !_missions.Contains(mission) || Day > mission.DueDay
            || mission.Kind is not (MissionKind.Courier or MissionKind.DeliverRelief or MissionKind.Introduce)
            || !(mission.State == MissionState.Taken && mission.Assignee == hero.Id
                || mission.State == MissionState.Open && TakeObstacle(hero, mission) is null
                    && (mission.OfferedTo == hero.Id || _regions[hero.Region].Owner == mission.Faction)))
        {
            return null;
        }

        // An introduction only has a travel destination once the companion joins.
        if (mission.Kind == MissionKind.Introduce && CharacterById(mission.TargetCharacter)?.Follows != hero.Id)
            return null;

        int destination = MissionRoadDestination(mission);
        return (uint)destination < (uint)RegionCount && destination != LocationOf(hero)
            ? new RoadLead(RoadLeadKind.Mission, mission.Id, destination, null, -1, mission.DueDay)
            : null;
    }

    private int MissionRoadDestination(Mission mission) =>
        mission.Kind == MissionKind.Introduce ? CapitalOf(mission.Faction) : mission.Region;

    /// <summary>Local offers, promises already made, talk heard here, and sites on the traveller's map.</summary>
    public IReadOnlyList<RoadLead> RoadLeads(Character hero, RoadIntent intent, IReadOnlyList<SavedRumourNote>? notes = null)
    {
        ArgumentNullException.ThrowIfNull(hero);
        int here = LocationOf(hero);
        if (!IsHero(hero.Id) || ExplorerOf(hero.Id) is not { } explorer || LifeStateObstacle(hero) is not (null or "busy")
            || ArmyById(hero.Army) is { State: ArmyState.InBattle })
        {
            return Array.Empty<RoadLead>();
        }

        (int[] ticks, int[] first, _) = KnownRoads(hero, here, explorer);
        int localCourt = _regions[here].Owner;
        var candidates = new List<(RoadLead Lead, int Priority)>();

        void Add(RoadLeadKind kind, int id, int region, int? due, int priority, bool active = false)
        {
            if ((uint)region >= (uint)_regions.Length)
            {
                return;
            }

            int? hours = ticks[region] == int.MaxValue ? null : (ticks[region] + TicksPerHour - 1) / TicksPerHour;
            var lead = new RoadLead(kind, id, region, hours, first[region], due);
            if (!active && ticks[region] < int.MaxValue && RoadDeadlineMargin(lead, ticks[region]) is <= 0)
            {
                return;
            }

            if (kind != RoadLeadKind.Mission && !hours.HasValue)
            {
                return;
            }

            candidates.Add((lead, priority));
        }

        foreach (Mission mission in _missions)
        {
            bool active = mission.State == MissionState.Taken && mission.Assignee == hero.Id;
            bool offer = mission.State == MissionState.Open && (mission.OfferedTo == hero.Id || mission.Faction == localCourt)
                && TakeObstacle(hero, mission) is null;
            if ((!active && !offer) || Day > mission.DueDay)
            {
                continue;
            }

            // Do not expose an introduction target's movements. Once they join, the destination is the receiving capital.
            if (mission.Kind == MissionKind.Introduce && CharacterById(mission.TargetCharacter)?.Follows != hero.Id)
            {
                continue;
            }

            int priority = active ? 100 : mission.OfferedTo == hero.Id ? 85 : 36;
            if (mission.Kind == MissionKind.DeliverRelief && intent == RoadIntent.HelpPeople)
            {
                priority += 50;
            }
            else if (intent == RoadIntent.KeepPromises)
            {
                priority += 20;
            }

            Add(RoadLeadKind.Mission, mission.Id, MissionRoadDestination(mission), mission.DueDay, priority, active: active);
        }

        var noted = notes is { Count: > 0 }
            ? _rumours.Where(rumour => notes.Any(note => note.Fits(this, hero, rumour))).ToArray()
            : Array.Empty<Rumour>();
        var notedIds = noted.Select(rumour => rumour.Id).ToHashSet();
        foreach (Rumour rumour in noted.Concat(RumoursHeardAt(here, 40)).DistinctBy(rumour => rumour.Id))
        {
            bool writtenDown = notedIds.Contains(rumour.Id);
            if ((!writtenDown && RumourTone(rumour.Kind) >= 0) || !HasTown(rumour.Region) || rumour.Planter == hero.Id
                || RumourReportOf(hero.Id, rumour.Id).HasValue || hero.Silver < RumourInquiryFee
                || (here == rumour.Region && RumourInquiryObstacle(hero, rumour, RumourInquiryAction.Investigate) is not (null or "busy")))
            {
                continue;
            }

            int priority = intent == RoadIntent.HelpPeople ? 63 : 22;
            Add(RoadLeadKind.Rumour, rumour.Id, rumour.Region, rumour.Day + RumourDays, priority + (writtenDown ? 20 : 0));
        }

        if (hero.TravelTo < 0 && hero.Silver >= RumourInquiryFee && SoulOf(hero.Id) is { } soul)
        {
            var openCases = soul.Memories
                .Where(memory => memory.Kind is MemoryKind.RumourUnclear or MemoryKind.RumourFabricated)
                .Select(memory => memory.Value).ToHashSet();
            foreach (Rumour rumour in _rumours)
            {
                if (!openCases.Contains(rumour.Id) || !CanSeekRumourWitness(hero, rumour))
                    continue;

                int[] towns = rumour.Regions
                    .Where(town => (uint)town < (uint)ticks.Length && ticks[town] < int.MaxValue
                        && RoadDeadlineMargin(RumourWitnessLead(rumour, town), ticks[town]) is > 0
                        && (town == here
                            ? RumourInquiryObstacle(hero, rumour, RumourInquiryAction.CheckWitness) is null or "busy"
                            : CanFollowRumourLead(hero, rumour, town)))
                    .OrderBy(town => ticks[town]).ThenByDescending(town => RumourWitnessTrust(hero, town))
                    .ThenBy(town => town).ToArray();
                if (towns.Length == 0)
                    continue;

                // The quickest interview and the town most willing to talk can be different trips.
                int quickest = towns[0];
                int friendliest = towns.MaxBy(town => RumourWitnessTrust(hero, town));
                int priority = intent == RoadIntent.HelpPeople ? 81 : 43;
                int due = rumour.Day + RumourDays;
                Add(RoadLeadKind.Rumour, rumour.Id, quickest, due, priority);
                if (friendliest != quickest)
                    Add(RoadLeadKind.Rumour, rumour.Id, friendliest, due, priority);
            }
        }

        foreach (MemorialInvitation invitation in MemorialInvitations(hero))
            Add(RoadLeadKind.MemorialVisit, invitation.Mourner, invitation.Town, invitation.DueDay,
                intent == RoadIntent.HelpPeople ? 82 : 42);

        foreach (Character pilgrim in _people)
        {
            if (pilgrim.Region == here && pilgrim.Post == CharacterPost.Drifter && SupportPilgrimObstacle(hero, pilgrim) is null)
            {
                Add(RoadLeadKind.Pilgrim, pilgrim.Id, here, null, intent == RoadIntent.HelpPeople ? 80 : 34);
            }
        }

        foreach (Site site in _sites)
        {
            if (explorer.Sites[site.Id] is SiteKnowledge.Rumoured or SiteKnowledge.Found)
            {
                Add(RoadLeadKind.Site, site.Id, site.Region, null, intent == RoadIntent.Explore ? 70 : 26);
            }
        }

        if (intent == RoadIntent.Explore)
        {
            const int directionPriority = 74;
            const int directionLimit = 2;
            int offered = 0;
            Dictionary<int, int>? reports = null;
            foreach (JournalEntry directions in explorer.Journal.AsEnumerable().Reverse()
                .Where(entry => IsUnvisitedRoadDirection(explorer, entry) && entry.Region != here)
                .DistinctBy(entry => entry.Region))
            {
                if (first[directions.Region] >= 0)
                {
                    Add(RoadLeadKind.TravellerDirections, directions.Site, directions.Region, null, directionPriority);
                }
                else if (hero.TravelTo < 0 &&
                    BuildRoadDirectionsItinerary(hero, here, directions, reports ??= KnownBanditReports(explorer))
                        is { FirstSeasonalWait: not null } route)
                {
                    var lead = new RoadLead(RoadLeadKind.TravellerDirections, directions.Site,
                        directions.Region, route.TravelHours, route.Regions[0], null);
                    candidates.Add((lead, directionPriority));
                }
                else
                {
                    continue;
                }

                if (++offered == directionLimit)
                    break;
            }
        }

        return candidates.OrderByDescending(c => c.Priority - Math.Min(24, (c.Lead.TravelHours ?? 96) / 4))
            .ThenBy(c => c.Lead.DueDay ?? int.MaxValue)
            .ThenBy(c => c.Lead.Kind).ThenBy(c => c.Lead.Id)
            .Take(RoadLeadLimit).Select(c => c.Lead).ToArray();
    }

    /// <summary>The first stop on the fastest known road to each reachable destination, or -1 where there is no route.</summary>
    public IReadOnlyList<int> RoadFirstStops(Character hero)
    {
        ArgumentNullException.ThrowIfNull(hero);
        if (!IsHero(hero.Id) || hero.TravelTo >= 0 || !MayTravel(hero) || ExplorerOf(hero.Id) is not { } explorer)
        {
            return Array.Empty<int>();
        }

        return KnownRoads(hero, LocationOf(hero), explorer).First;
    }

    /// <summary>Fastest known journey in ticks to each region, with int.MaxValue for unreachable destinations.</summary>
    public IReadOnlyList<int> KnownRoadTravelTicks(Character hero) =>
        KnownRoadTravelEstimates(hero).Select(estimate => estimate.Ticks).ToArray();

    /// <summary>Time and gate toll on the fastest known route to each region. Unreachable regions have int.MaxValue ticks.</summary>
    public IReadOnlyList<(int Ticks, int GateToll)> KnownRoadTravelEstimates(Character hero)
    {
        int here = LocationOf(hero);
        if (!IsHero(hero.Id) || hero.TravelTo >= 0 || !MayTravel(hero)
            || (uint)here >= (uint)_regions.Length || ExplorerOf(hero.Id) is not { } explorer)
            return Array.Empty<(int, int)>();

        var (ticks, first, previous) = KnownRoads(hero, here, explorer);
        var estimates = new (int Ticks, int GateToll)[ticks.Length];
        for (int i = 0; i < ticks.Length; i++)
            estimates[i] = (ticks[i], 0);

        foreach (int region in Enumerable.Range(0, ticks.Length).Where(i => first[i] >= 0).OrderBy(i => ticks[i]))
        {
            int prior = previous[region];
            int toll = HeroToll(hero, WayBetween(prior, region), region, Tick + ticks[prior]);
            estimates[region].GateToll = estimates[prior].GateToll + toll;
        }
        return estimates;
    }

    private bool IsUnvisitedRoadDirection(Explorer explorer, JournalEntry entry) =>
        entry.Kind == JournalKind.RoadFoodDirections && (uint)entry.Region < (uint)RegionCount
        && explorer.Regions[entry.Region] == RegionKnowledge.Known;

    public JournalEntry? RoadDirectionsFor(Character hero, int destination)
    {
        if (!IsHero(hero.Id) || ExplorerOf(hero.Id) is not { } explorer)
            return null;

        for (int i = explorer.Journal.Count - 1; i >= 0; i--)
        {
            JournalEntry entry = explorer.Journal[i];
            if (entry.Region == destination && IsUnvisitedRoadDirection(explorer, entry))
                return entry;
        }
        return null;
    }

    /// <summary>The current route described by a still-unvisited journal entry, including a possible seasonal wait.</summary>
    public RoadItinerary? RoadDirectionsItinerary(Character hero, JournalEntry note)
    {
        ArgumentNullException.ThrowIfNull(hero);
        int here = LocationOf(hero);
        if (hero.TravelTo >= 0 || !MayTravel(hero) || here == note.Region || ExplorerOf(hero.Id) is not { } explorer
            || RoadDirectionsFor(hero, note.Region) != note)
        {
            return null;
        }

        return BuildRoadDirectionsItinerary(hero, here, note, KnownBanditReports(explorer));
    }

    /// <summary>Known routes by speed, cost, or a different first departure when needed.</summary>
    public IReadOnlyList<RoadItinerary> RoadItineraries(Character hero, int destination, bool includeDirections = false,
        bool includeShelterDetour = false)
    {
        ArgumentNullException.ThrowIfNull(hero);
        if (!IsHero(hero.Id) || ExplorerOf(hero.Id) is not { } explorer ||
            (uint)destination >= (uint)_regions.Length || !MayTravel(hero))
        {
            return Array.Empty<RoadItinerary>();
        }

        int here = LocationOf(hero);
        if (here == destination)
        {
            return Array.Empty<RoadItinerary>();
        }

        Dictionary<int, int> reports = KnownBanditReports(explorer);
        RoadItinerary? directions = includeDirections && hero.TravelTo < 0
            && RoadDirectionsFor(hero, destination) is { } note
            ? BuildRoadDirectionsItinerary(hero, here, note, reports)
            : null;
        bool knowsSeasonalCrossing = hero.TravelTo < 0 && SeasonalCrossingEdges.Any(link =>
            explorer.Regions[link.From] != RegionKnowledge.Unknown && explorer.Regions[link.To] != RegionKnowledge.Unknown);
        RoadItinerary? seasonal = knowsSeasonalCrossing
            ? BuildRoadItinerary(hero, here, destination, explorer, reports, RoadItineraryKind.SeasonalWait)
            : null;
        if (BuildRoadItinerary(hero, here, destination, explorer, reports, RoadItineraryKind.Fastest) is not { } fastest)
        {
            return WithOptionalRoutes(seasonal is { } onlyRoute ? [onlyRoute] : []);
        }

        var routes = new List<RoadItinerary>(3) { fastest };
        if (RecentBanditRetreat(hero) is { } retreat && _ways[retreat.Value].Other(here) == fastest.Regions[0]
            && BuildRoadItinerary(hero, here, destination, explorer, reports, RoadItineraryKind.BanditDetour, excludedWay: retreat.Value) is { } detour)
        {
            routes.Add(detour);
        }

        RoadItinerary? cheapestWithoutWait = fastest.GateToll > 0
            ? BuildRoadItinerary(hero, here, destination, explorer, reports, RoadItineraryKind.LowestToll)
            : null;
        if (seasonal is { } shortcut && shortcut.TravelTicks < fastest.TravelTicks)
        {
            routes.Insert(0, shortcut);
        }
        else if (knowsSeasonalCrossing && cheapestWithoutWait is { GateToll: > 0 } immediate
            && BuildRoadItinerary(hero, here, destination, explorer, reports, RoadItineraryKind.SeasonalWait, tollFirst: true) is { } cheaper
            && cheaper.GateToll < immediate.GateToll)
        {
            routes.Add(cheaper);
        }

        if (routes.Count < 3 && cheapestWithoutWait is { } lower
            && lower.GateToll < fastest.GateToll
            && !routes.Any(route => route.Regions.SequenceEqual(lower.Regions)))
        {
            routes.Add(lower);
        }

        bool showAlternate = routes.Count == 1 || routes[1].Regions[0] == fastest.Regions[0];
        if (routes.Count < 3 && fastest.ReportedLegs > 0
            && BuildRoadItinerary(hero, here, destination, explorer, reports, RoadItineraryKind.FewerBanditReports) is { } cautious
            && cautious.ReportedLegs < fastest.ReportedLegs && !routes.Any(route => route.Regions.SequenceEqual(cautious.Regions)))
        {
            routes.Add(cautious);
        }

        if (routes.Count < 3 && showAlternate
            && BuildRoadItinerary(hero, here, destination, explorer, reports, RoadItineraryKind.Alternate, fastest.Regions[0]) is { } alternate
            && !routes.Any(route => route.Regions.SequenceEqual(alternate.Regions)))
        {
            routes.Add(alternate);
        }
        return WithOptionalRoutes(routes);

        IReadOnlyList<RoadItinerary> WithOptionalRoutes(List<RoadItinerary> choices)
        {
            if (directions is { } offered)
            {
                int same = choices.FindIndex(choice => choice.Regions.SequenceEqual(offered.Regions));
                if (same >= 0)
                    choices[same] = offered;
                else
                    choices.Insert(Math.Min(1, choices.Count), offered);
            }

            if (includeShelterDetour && BuildRoadShelterDetour(hero, here, destination, explorer, reports, choices) is { } detour)
                choices.Add(detour);
            return choices;
        }
    }

    private RoadItinerary? BuildRoadShelterDetour(Character hero, int here, int destination, Explorer explorer,
        IReadOnlyDictionary<int, int> reports, IReadOnlyList<RoadItinerary> choices)
    {
        if (hero.TravelTo >= 0 || DailyOf(hero.Id) is null || explorer.Regions[destination] == RegionKnowledge.Unknown)
            return null;

        RoadRestStop[] shelters = KnownRoadRestStops(hero)
            .Where(stop => stop.Region != here && stop.Region != destination && !WarIn(stop.Region)
                && explorer.Regions[stop.Region] != RegionKnowledge.Unknown)
            .ToArray();
        if (shelters.Length == 0)
            return null;

        var (outboundTicks, outboundFirst, outboundPrevious) = KnownRoads(hero, here, explorer, allowSeasonalWait: true,
            excludedRegions: new HashSet<int> { destination });
        RoadItinerary? best = null;
        foreach (RoadRestStop shelter in shelters)
        {
            int stop = shelter.Region;
            if (outboundFirst[stop] < 0)
                continue;

            int reaches = Tick + outboundTicks[stop];
            long leaves = (long)reaches + 1 + shelter.Hours * TicksPerHour;
            if (leaves > int.MaxValue || RoadRestStopAvailableDay(hero, shelter) is int available && reaches / TicksPerDay < available)
                continue;

            RoadItinerary outbound = DescribeRoadItinerary(hero, here, stop, outboundTicks, outboundPrevious, reports,
                RoadItineraryKind.ShelterDetour, includeSeasonalWait: true);
            var passed = outbound.Regions.ToHashSet();
            passed.Add(here);
            var (onwardTicks, onwardFirst, onwardPrevious) = KnownRoads(hero, stop, explorer, allowSeasonalWait: true,
                departure: (int)leaves, excludedRegions: passed);
            if (onwardFirst[destination] < 0)
                continue;

            RoadItinerary onward = DescribeRoadItinerary(hero, stop, destination, onwardTicks, onwardPrevious, reports,
                RoadItineraryKind.ShelterDetour, (int)leaves, includeSeasonalWait: true);
            int[] path = [.. outbound.Regions, .. onward.Regions];
            if (choices.Any(choice => choice.Regions.SequenceEqual(path))
                || ForecastPinnedRoad(hero, path, 0, Tick, currentLegArrival: null, departureFatigue: null,
                    allowSeasonalWait: true, layover: shelter) is not { } trip
                || best is { } current && (trip.Ticks, trip.GateToll).CompareTo((current.TravelTicks, current.GateToll)) >= 0)
                continue;

            best = new RoadItinerary(path, trip.Ticks, trip.GateToll, RoadItineraryKind.ShelterDetour)
            {
                Shelter = shelter,
                FirstCamp = trip.FirstCamp,
                FirstSeasonalWait = trip.FirstSeasonalWait,
                FirstSeasonalPassage = trip.FirstSeasonalPassage,
                ReportedLegs = outbound.ReportedLegs + onward.ReportedLegs,
                OlderReportsOnArrival = outbound.OlderReportsOnArrival + onward.OlderReportsOnArrival,
                LatestReportDay = Math.Max(outbound.LatestReportDay ?? -1, onward.LatestReportDay ?? -1) is >= 0 and var day ? day : null,
            };
        }
        return best;
    }

    private RoadItinerary? BuildRoadDirectionsItinerary(Character hero, int here, JournalEntry note,
        IReadOnlyDictionary<int, int> reports)
    {
        int via = note.Value;
        if ((uint)via >= (uint)RegionCount || WayBetween(via, note.Region) < 0)
            return null;

        IReadOnlyList<int> approach;
        if (via == here)
        {
            approach = Array.Empty<int>();
        }
        else if (RoadContinuation(hero, here, via) is { } toJunction && !toJunction.Regions.Contains(note.Region))
        {
            approach = toJunction.Regions;
        }
        else
        {
            return null;
        }

        int[] stops = [.. approach, note.Region];
        int warnings = 0;
        int olderOnArrival = 0;
        int lastReport = -1;
        if (ForecastPinnedRoad(hero, stops, 0, Tick, null, null, allowSeasonalWait: true, visitLeg: CountReport) is not { } forecast)
            return null;

        void CountReport(int from, int to, int departure)
        {
            if (reports.TryGetValue(WayBetween(from, to), out int report))
            {
                warnings++;
                if (departure / TicksPerDay - report > RoadReportRecentDays)
                    olderOnArrival++;
                lastReport = Math.Max(lastReport, report);
            }
        }

        return new RoadItinerary(stops, forecast.Ticks, forecast.GateToll, RoadItineraryKind.TravellerDirections)
        {
            FirstCamp = forecast.FirstCamp,
            FirstSeasonalWait = forecast.FirstSeasonalWait,
            FirstSeasonalPassage = forecast.FirstSeasonalPassage,
            ReportedLegs = warnings,
            OlderReportsOnArrival = olderOnArrival,
            LatestReportDay = lastReport >= 0 ? lastReport : null,
        };
    }

    /// <summary>The first still-current report on the remaining itinerary, based on the traveller's journal.</summary>
    public ReportedBanditLeg? FirstReportedBanditLeg(Character hero, IReadOnlyList<int> stops, int firstLeg)
    {
        if ((uint)firstLeg >= (uint)stops.Count || ExplorerOf(hero.Id) is not { } explorer)
            return null;

        int from = LocationOf(hero);
        if ((uint)from >= (uint)RegionCount || hero.TravelTo >= 0 && stops[firstLeg] != hero.TravelTo)
            return null;

        return FirstReportedBanditLeg(from, stops, firstLeg, KnownBanditReports(explorer));
    }

    /// <summary>Highlights the first report still recent at the planned entry, or the first older report if none will be recent.</summary>
    public RoadBanditOutlook? ForecastRoadBanditOutlook(Character hero, IReadOnlyList<int> stops, int firstLeg,
        int? departure = null, RoadRestStop? layover = null)
    {
        if ((uint)firstLeg >= (uint)stops.Count || ExplorerOf(hero.Id) is not { } explorer)
            return null;

        return ForecastRoadBanditOutlook(hero, stops, firstLeg, departure ?? Tick, layover, KnownBanditReports(explorer), skipCurrent: false);
    }

    private RoadBanditOutlook? ForecastRoadBanditOutlook(Character hero, IReadOnlyList<int> stops, int firstLeg, int departure,
        RoadRestStop? layover, IReadOnlyDictionary<int, int> reports, bool skipCurrent)
    {
        int from = skipCurrent ? hero.TravelTo : LocationOf(hero);
        if (reports.Count == 0 || (uint)from >= (uint)RegionCount
            || hero.TravelTo >= 0 && stops[firstLeg] != hero.TravelTo
            || FirstReportedBanditLeg(from, stops, firstLeg + (skipCurrent ? 1 : 0), reports) is not { } firstReport)
            return null;

        RoadBanditOutlook? recent = null, older = null;
        bool skipLeg = skipCurrent;
        var trip = ForecastPinnedRoad(hero, stops, firstLeg, departure, null, null, allowSeasonalWait: true, layover: layover,
            visitLeg: RateReport);
        return trip.HasValue ? recent ?? older : new RoadBanditOutlook(firstReport, null);

        void RateReport(int origin, int next, int enter)
        {
            if (skipLeg)
            {
                skipLeg = false;
                return;
            }
            int way = WayBetween(origin, next);
            if (!reports.TryGetValue(way, out int day))
                return;
            var outlook = new RoadBanditOutlook(new ReportedBanditLeg(way, origin, next, day), enter);
            if (outlook.OlderOnArrival)
                older ??= outlook;
            else
                recent ??= outlook;
        }
    }

    private ReportedBanditLeg? FirstReportedBanditLeg(int from, IReadOnlyList<int> stops, int firstLeg,
        IReadOnlyDictionary<int, int> reports)
    {
        for (int leg = firstLeg; leg < stops.Count; leg++)
        {
            int to = stops[leg];
            if ((uint)to >= (uint)RegionCount)
                return null;

            int way = WayBetween(from, to);
            if (reports.TryGetValue(way, out int day))
                return new(way, from, to, day);
            from = to;
        }

        return null;
    }

    /// <summary>Replan from the current stop without using the reported way in either direction.</summary>
    public RoadItinerary? RoadDetourAround(Character hero, int destination, int reportedWay)
    {
        if (hero.TravelTo >= 0 || !IsHero(hero.Id) || !MayTravel(hero) || hero.Region == destination
            || (uint)destination >= (uint)RegionCount || ExplorerOf(hero.Id) is not { } explorer)
            return null;

        Dictionary<int, int> reports = KnownBanditReports(explorer);
        return reports.ContainsKey(reportedWay) ? BuildRoadItinerary(hero, hero.Region, destination, explorer,
            reports, RoadItineraryKind.BanditDetour, excludedWay: reportedWay) : null;
    }

    /// <summary>A recent return from a blocked road that the traveller can still reconsider from the same stop.</summary>
    public JournalEntry? RecentBanditRetreat(Character hero)
    {
        if (hero.TravelTo >= 0 || !IsHero(hero.Id) || !MayTravel(hero) || ExplorerOf(hero.Id) is not { } explorer)
            return null;

        for (int i = explorer.Journal.Count - 1; i >= 0; i--)
        {
            JournalEntry entry = explorer.Journal[i];
            if (Day - entry.Day >= BanditRetreatFollowUpDays)
                break;
            if (entry.Kind is not (JournalKind.BanditRetreat or JournalKind.BanditReportRetreat) || entry.Region != hero.Region
                || (uint)entry.Value >= (uint)_ways.Count)
                continue;

            if (RecentRoadLegs(hero.Id).Any(leg => leg.Departure > entry.Site)
                || explorer.Journal.Skip(i + 1).Any(newer => newer.IsBanditClearance && newer.Value == entry.Value))
                return null;

            Way way = _ways[entry.Value];
            return way.A == hero.Region || way.B == hero.Region ? entry : null;
        }

        return null;
    }

    /// <summary>Seaward departures from this port, using only charted water and charted landfalls.</summary>
    public IReadOnlyList<RoadItinerary> SailingItineraries(Character hero)
    {
        ArgumentNullException.ThrowIfNull(hero);
        if (!IsHero(hero.Id) || hero.TravelTo >= 0 || !MayTravel(hero)
            || ExplorerOf(hero.Id) is not { } explorer || !_regionData[hero.Region].Port)
        {
            return Array.Empty<RoadItinerary>();
        }

        int here = hero.Region;
        (int[] ticks, int[] first, int[] previous) = KnownRoads(hero, here, explorer, seaOnly: true);
        IEnumerable<int> landfalls = _landRegions.Where(r => first[r] >= 0 && _regionData[r].Port);
        if (!landfalls.Any())
        {
            // A traveller with an incomplete chart can still sail into the first known waters.
            landfalls = TravelLinksOf(here).Where(r => first[r] >= 0 && _sea[r]);
        }

        Dictionary<int, int> reports = KnownBanditReports(explorer);
        return landfalls.OrderBy(r => ticks[r]).ThenBy(r => r)
            .Select(r => DescribeRoadItinerary(hero, here, r, ticks, previous, reports, RoadItineraryKind.Sailing))
            .ToArray();
    }

    /// <summary>Estimate a second leg between two known stops without changing the rider's position or plans.</summary>
    public RoadItinerary? RoadContinuation(Character hero, int from, int destination, int? departure = null,
        RoadContinuationPreference preference = RoadContinuationPreference.Fastest)
    {
        ArgumentNullException.ThrowIfNull(hero);
        int start = departure ?? Tick;
        if (start < Tick || !IsHero(hero.Id) || !MayTravel(hero) || ExplorerOf(hero.Id) is not { } explorer
            || (uint)from >= (uint)_regions.Length || (uint)destination >= (uint)_regions.Length
            || from == destination || explorer.Regions[from] == RegionKnowledge.Unknown)
        {
            return null;
        }

        Dictionary<int, int> reports = KnownBanditReports(explorer);
        RoadItineraryKind kind = preference switch
        {
            RoadContinuationPreference.LowestToll => RoadItineraryKind.LowestToll,
            RoadContinuationPreference.FewerBanditReports => RoadItineraryKind.FewerBanditReports,
            _ => RoadItineraryKind.Fastest,
        };
        var (ticks, first, previous) = KnownRoads(hero, from, explorer, tollFirst: kind == RoadItineraryKind.LowestToll,
            reports: kind == RoadItineraryKind.FewerBanditReports ? reports : null, allowSeasonalWait: true, departure: start);
        if (first[destination] < 0)
            return null;

        return DescribeRoadItinerary(hero, from, destination, ticks, previous, reports, kind,
            departure: start, includeSeasonalWait: true);
    }

    /// <summary>Keep the leg in progress and estimate the remaining route from its landing. The current leg has already been paid.</summary>
    public RoadItinerary? RoadAfterCurrentLeg(Character hero, int destination,
        RoadContinuationPreference preference = RoadContinuationPreference.Fastest)
    {
        if (CurrentRoadLeg(hero) is not { } current)
            return null;

        int junction = hero.TravelTo;
        int remaining = current.Ticks;
        if (junction == destination)
            return new RoadItinerary([junction], remaining, 0, RoadItineraryKind.Fastest) { FirstCamp = current.FirstCamp };

        return RoadContinuation(hero, junction, destination, Tick + remaining, preference) is { } onward
            ? IncludeCurrentRoadLeg(onward, junction, current)
            : null;
    }

    /// <summary>A way around the first reported road beyond the current ride, with arrival and costs from now.</summary>
    public RoadLandingDetour? RoadDetourAfterCurrentLeg(Character hero, IReadOnlyList<int> stops, int firstLeg, RoadRestStop? layover = null)
    {
        if ((uint)firstLeg >= (uint)stops.Count || stops[firstLeg] != hero.TravelTo
            || firstLeg == stops.Count - 1 || (uint)stops[^1] >= (uint)RegionCount
            || CurrentRoadLeg(hero) is not { } current || ExplorerOf(hero.Id) is not { } explorer)
            return null;

        int junction = hero.TravelTo;
        int destination = stops[^1];
        if (explorer.Regions[junction] == RegionKnowledge.Unknown)
            return null;

        var reports = KnownBanditReports(explorer);
        if (ForecastRoadBanditOutlook(hero, stops, firstLeg, Tick, layover, reports, skipCurrent: true) is not { } outlook)
            return null;

        ReportedBanditLeg warning = outlook.Report;
        int departure = Tick + current.Ticks;
        var (ticks, first, previous) = KnownRoads(hero, junction, explorer, reports: reports, excludedWay: warning.Way,
            allowSeasonalWait: true, departure: departure);
        if (first[destination] < 0)
            return null;

        RoadItinerary route = DescribeRoadItinerary(hero, junction, destination, ticks, previous, reports, RoadItineraryKind.BanditDetour,
            departure: departure, includeSeasonalWait: true);
        return new(warning, IncludeCurrentRoadLeg(route, junction, current)) { Outlook = outlook };
    }

    private PinnedRoadForecast? CurrentRoadLeg(Character hero) =>
        IsHero(hero.Id) && MayTravel(hero) && hero.TravelTo >= 0 && hero.ArriveTick >= Tick
            ? ForecastPinnedRoad(hero, [hero.TravelTo], 0, Tick) : null;

    private static RoadItinerary IncludeCurrentRoadLeg(RoadItinerary onward, int junction, PinnedRoadForecast current) =>
        onward with { Regions = [junction, .. onward.Regions], TravelTicks = current.Ticks + onward.TravelTicks,
            FirstCamp = current.FirstCamp };

    /// <summary>Known detour from the original stop after a retreat, avoiding that reported stretch entirely.</summary>
    public RoadItinerary? ForecastReportedRoadDetour(Character hero, int destination, ReportedRoadRetreat retreat)
    {
        if ((uint)destination >= (uint)RegionCount || destination == hero.Region
            || QuoteReportedRoadRetreat(hero) != retreat || ExplorerOf(hero.Id) is not { } explorer)
            return null;

        int departure = Tick + retreat.ReturnTicks;
        Dictionary<int, int> reports = KnownBanditReports(explorer);
        var (ticks, first, previous) = KnownRoads(hero, hero.Region, explorer, reports: reports,
            excludedWay: retreat.Way, allowSeasonalWait: true, departure: departure);
        return first[destination] >= 0
            ? DescribeRoadItinerary(hero, hero.Region, destination, ticks, previous, reports, RoadItineraryKind.BanditDetour,
                departure: departure, includeSeasonalWait: true)
            : null;
    }

    private Dictionary<int, int> KnownBanditReports(Explorer explorer)
    {
        var latest = new Dictionary<int, JournalEntry>();
        for (int i = explorer.Journal.Count - 1; i >= 0; i--)
        {
            JournalEntry entry = explorer.Journal[i];
            if ((entry.IsBanditReport || entry.IsBanditClearance)
                && entry.BanditNewsDay >= 0 && Day - entry.BanditNewsDay is >= 0 and <= RoadReportRecentDays
                && (uint)entry.Value < (uint)_ways.Count
                && (!latest.TryGetValue(entry.Value, out JournalEntry newer) || entry.BanditNewsDay > newer.BanditNewsDay))
            {
                latest[entry.Value] = entry;
            }
        }

        // Firsthand clearance supersedes older reports along the same road.
        return latest.Where(item => item.Value.IsBanditReport)
            .ToDictionary(item => item.Key, item => item.Value.BanditNewsDay);
    }

    private RoadItinerary? BuildRoadItinerary(Character hero, int from, int destination, Explorer explorer,
        IReadOnlyDictionary<int, int> reports, RoadItineraryKind kind, int excludedFirst = -1, int excludedWay = -1, bool tollFirst = false)
    {
        bool compareWarnings = kind is RoadItineraryKind.FewerBanditReports or RoadItineraryKind.BanditDetour;
        bool compareTolls = tollFirst || kind is RoadItineraryKind.LowestToll or RoadItineraryKind.Alternate;
        (int[] ticks, int[] first, int[] previous) = KnownRoads(hero, from, explorer, excludedFirst, compareTolls,
            compareWarnings ? reports : null, excludedWay: excludedWay, allowSeasonalWait: kind == RoadItineraryKind.SeasonalWait);
        if (first[destination] < 0)
        {
            return null;
        }

        RoadItinerary route = DescribeRoadItinerary(hero, from, destination, ticks, previous, reports, kind);
        if (kind != RoadItineraryKind.SeasonalWait)
            return route;

        return ForecastPinnedRoad(hero, route.Regions, 0, Tick, allowSeasonalWait: true) is { FirstSeasonalWait: { } wait } forecast
            ? route with
            {
                TravelTicks = forecast.Ticks, GateToll = forecast.GateToll, FirstCamp = forecast.FirstCamp,
                FirstSeasonalWait = wait, FirstSeasonalPassage = forecast.FirstSeasonalPassage,
            }
            : null;
    }

    private RoadItinerary DescribeRoadItinerary(Character hero, int from, int destination, int[] ticks, int[] previous,
        IReadOnlyDictionary<int, int> reports, RoadItineraryKind kind, int? departure = null, bool includeSeasonalWait = false)
    {
        int start = departure ?? Tick;
        RoadSeasonalWait? firstWait = null;
        RoadSeasonalPassage? firstPassage = null;
        var path = new List<int>();
        int toll = 0;
        int reportedLegs = 0;
        int olderReportsOnArrival = 0;
        int reportedDay = -1;
        for (int region = destination; region != from; region = previous[region])
        {
            path.Add(region);
            int origin = previous[region];
            int leave = start + ticks[origin];
            if (includeSeasonalWait && EstimateRoadLegTicks(hero, origin, region, leave) is null
                && NextSeasonalLeg(hero, origin, region, leave) is { } crossing)
            {
                firstWait = new RoadSeasonalWait(origin, region, leave, crossing.Departure);
                leave = crossing.Departure;
            }
            if (SeasonalCrossingSeason(origin, region) is not null)
                firstPassage = new RoadSeasonalPassage(origin, region, leave);
            int way = WayBetween(origin, region);
            toll += HeroToll(hero, way, region, leave);
            if (reports.TryGetValue(way, out int day))
            {
                reportedLegs++;
                if (leave / TicksPerDay - day > RoadReportRecentDays)
                    olderReportsOnArrival++;
                reportedDay = Math.Max(reportedDay, day);
            }
        }

        path.Reverse();
        return new RoadItinerary(path.ToArray(), ticks[destination], toll, kind)
        {
            ReportedLegs = reportedLegs,
            OlderReportsOnArrival = olderReportsOnArrival,
            LatestReportDay = reportedDay >= 0 ? reportedDay : null,
            FirstCamp = kind != RoadItineraryKind.Sailing && start == Tick && from == hero.Region
                ? ForecastRoadCamp(hero, path[0]) : null,
            FirstSeasonalWait = firstWait,
            FirstSeasonalPassage = firstPassage,
        };
    }

    private (int[] Ticks, int[] First, int[] Previous) KnownRoads(Character hero, int here, Explorer explorer,
        int excludedFirst = -1, bool tollFirst = false, IReadOnlyDictionary<int, int>? reports = null, bool seaOnly = false,
        int excludedWay = -1, bool allowSeasonalWait = false, int? departure = null, IReadOnlySet<int>? excludedRegions = null)
    {
        int start = departure ?? Tick;
        int[] ticks = new int[_regions.Length];
        int[] first = new int[_regions.Length];
        int[] previous = new int[_regions.Length];
        int[]? primary = tollFirst || reports is not null ? new int[_regions.Length] : null;
        Array.Fill(ticks, int.MaxValue);
        Array.Fill(first, -1);
        ticks[here] = 0;
        if (primary is not null)
        {
            Array.Fill(primary, int.MaxValue);
            primary[here] = 0;
        }
        if (!MayTravel(hero))
        {
            return (ticks, first, previous);
        }

        var frontier = new PriorityQueue<int, (int Primary, int Ticks, int Region)>();
        frontier.Enqueue(here, (0, 0, here));
        while (frontier.TryDequeue(out int from, out var priority))
        {
            if (priority.Ticks != ticks[from] || priority.Primary != (primary?[from] ?? 0))
            {
                continue;
            }

            if (seaOnly && from != here && !_sea[from])
            {
                continue;
            }

            foreach (int next in TravelLinksOf(from))
            {
                if (explorer.Regions[next] == RegionKnowledge.Unknown || from == here && next == excludedFirst
                    || seaOnly && from == here && !_sea[next]
                    || excludedWay >= 0 && WayBetween(from, next) == excludedWay || excludedRegions?.Contains(next) == true)
                {
                    continue;
                }

                int arrival = start + ticks[from];
                int leave = arrival;
                if (EstimateRoadLegTicks(hero, from, next, leave) is not int legTicks)
                {
                    if (!allowSeasonalWait || NextSeasonalLeg(hero, from, next, arrival) is not { } crossing)
                        continue;

                    leave = crossing.Departure;
                    legTicks = crossing.Ticks;
                }

                int campTicks = !seaOnly && from == here && leave == Tick
                    ? ForecastRoadCampOnLeg(hero, from, next, legTicks)?.RestTicks ?? 0 : 0;
                long nextArrival = (long)leave + legTicks + campTicks;
                if (nextArrival > int.MaxValue)
                    continue;
                int cost = (int)nextArrival - start;
                int rank = primary?[from] ?? 0;
                if (primary is not null)
                {
                    int way = WayBetween(from, next);
                    rank += tollFirst ? HeroToll(hero, way, next, leave) : reports!.ContainsKey(way) ? 1 : 0;
                }

                int previousRank = primary?[next] ?? 0;
                if (rank < previousRank || rank == previousRank && cost < ticks[next])
                {
                    ticks[next] = cost;
                    first[next] = from == here ? next : first[from];
                    previous[next] = from;
                    if (primary is not null)
                    {
                        primary[next] = rank;
                    }
                    frontier.Enqueue(next, (rank, cost, next));
                }
            }
        }

        return (ticks, first, previous);
    }
}
