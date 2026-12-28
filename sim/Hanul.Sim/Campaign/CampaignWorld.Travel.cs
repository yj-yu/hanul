using Hanul.Sim.Campaign.People;
using Hanul.Sim.Content;
using Hanul.Sim.Numerics;

namespace Hanul.Sim.Campaign;

/// <summary>The immediate purse changes and travel time for one leg.</summary>
public readonly record struct RoadDepartureQuote(int TravelTicks, int Rations, int RationSilver, int GateSilver)
{
    public int GivenRations { get; init; }
    public int BoughtRations => Rations - GivenRations;
    public LocalizedText? GivenRationSource { get; init; }
    public LocalizedText? RouteMarking { get; init; }
}

/// <summary>The first regular bedtime stop on an immediate leg, based on the rider's current fatigue.</summary>
public readonly record struct RoadCampForecast(int Bedtime, int Wake)
{
    public int RestTicks => Wake - Bedtime;
}

/// <summary>
/// Travel on one's own: a hero of the road who leads no band rides from a region into a neighbouring one without an
/// army, quicker than a column but a link at a time. The rider stands in the region they left until they arrive, the
/// company rides along, and whatever ends the lone road (a band raised, a court entered, a capture) ends the ride.
/// </summary>
public sealed partial class CampaignWorld
{
    // Derived from Character.TravelTo. Ascending ids preserve the order of simultaneous events.
    private readonly List<int> _travellers = new();
    private Action<int, bool>? _onTravelStatusChanged;

    private void SetTraveller(int id, bool travelling)
    {
        int index = _travellers.BinarySearch(id);
        if (travelling && index < 0)
        {
            _travellers.Insert(~index, id);
        }
        else if (!travelling && index >= 0)
        {
            _travellers.RemoveAt(index);
        }
    }

    /// <summary>Map units a lone rider covers in a day on plain ground: twice an army's march.</summary>
    private static readonly Fix64 RiderUnitsPerDay = Fix64.FromInt(80);

    /// <summary>Whether the person may ride on their own: alive and grown, a drifter of the road (or a played hero at court holding no town) with no band, leader or captor.</summary>
    public bool MayTravel(Character person)
    {
        ArgumentNullException.ThrowIfNull(person);
        // A drifter of the road rides where they like; so does a played hero at court who holds no town (to join the
        // court's armies or call on its towns), since nobody else moves them.
        bool free = (person.Post == CharacterPost.Drifter && person.Faction < 0)
            || (person.Post == CharacterPost.Courtier && person.Governs < 0 && IsHero(person.Id))
            || IsVisitingRider(person) || IsHearthRider(person) || IsSwallowRider(person);
        return person.IsAlive && free && person.Army < 0 && person.Follows < 0 && person.HeldBy < 0
            && person.Region >= 0 && person.Region < _regions.Length && person.IsAdultAt(Day, DaysPerYear) && !IsJailed(person);
    }

    /// <summary>Ticks a lone rider needs from one region into a neighbouring one: by distance, the ground entered, the road and the season; a sea link is sailed at the fleet's pace.</summary>
    public int TravelTicks(int from, int to) => TravelTicksAt(from, to, Tick);

    private int TravelTicksAt(int from, int to, int tick)
    {
        Fix64 perDay;
        if (_sea[from] || _sea[to])
        {
            perDay = SailUnitsPerDay;
        }
        else
        {
            Fix64 factor = Region.MarchFactor(_regionData[to].Terrain);
            if (IsRoad(from, to))
            {
                factor *= RoadFactor;
            }

            if (SeasonAt(tick).Season is { } season)
            {
                factor *= season.March;
            }

            perDay = RiderUnitsPerDay * factor;
        }

        Fix64 ticks = LinkLength(from, to) * Fix64.FromInt(TicksPerDay) / perDay;
        return Math.Max(TicksPerHour, ticks.FloorToInt());
    }

    /// <summary>
    /// Why the person cannot ride to the region: "self" (dead), "state" (not a lone drifter of the road), "region", "here"
    /// (standing there already and on the way nowhere), "far" (no link from where they stand); null when they can.
    /// </summary>
    public string? TravelObstacle(Character person, int region)
    {
        ArgumentNullException.ThrowIfNull(person);
        if (!person.IsAlive)
        {
            return "self";
        }

        if (!MayTravel(person))
        {
            return "state";
        }

        if (IsAsleep(person) && (person.TravelTo < 0 || region != person.Region))
        {
            return "asleep";
        }

        if (IsWorkingMarketShift(person))
        {
            return "busy";
        }

        if (person.TravelTo >= 0 && (WayfarerOf(person.Id) is { Held: true } || IsReturningOnRoad(person)))
        {
            return "travel";
        }

        if (region < 0 || region >= _regions.Length)
        {
            return "region";
        }

        if (region == person.Region)
        {
            return person.TravelTo >= 0 ? null : "here";
        }

        if (!Adjacent(person.Region, region))
        {
            return "far";
        }

        return SeasonalCrossingSeason(person.Region, region) is not null
            && !CanCompleteSeasonalCrossing(person.Region, region, Tick, RideTicks(person, person.Region, region))
            ? "seasonal_crossing" : null;
    }

    /// <summary>Hours until the rider arrives, rounded up; 0 when they are on the way nowhere.</summary>
    public int TravelHoursLeft(Character person)
    {
        ArgumentNullException.ThrowIfNull(person);
        return person.TravelTo < 0 ? 0 : Math.Max(0, (person.ArriveTick - Tick + TicksPerHour - 1) / TicksPerHour);
    }

    /// <summary>Whether the traveller is aboard, including when between legs in a sea region.</summary>
    public bool IsAfloat(Character person)
    {
        ArgumentNullException.ThrowIfNull(person);
        return ((uint)person.Region < (uint)_sea.Length && _sea[person.Region])
            || ((uint)person.TravelTo < (uint)_sea.Length && _sea[person.TravelTo])
            || (!IsFollowingCliffDetour(person) && WayOfTraveller(person) is int way && way >= 0 && WildOf(_ways[way]).Sea);
    }

    /// <summary>The planned end of sleep aboard. The boat continues to sail meanwhile.</summary>
    public int? SeaRestUntil(Character person) =>
        IsAfloat(person) && DailyOf(person.Id) is { } record && record.SleepUntil > Tick ? record.SleepUntil : null;

    /// <summary>The wake-up tick of a rider resting on a land road.</summary>
    public int? RoadRestUntil(Character person)
    {
        ArgumentNullException.ThrowIfNull(person);
        if (DailyOf(person.Id) is not { } record || record.SleepUntil <= Tick)
        {
            return null;
        }
        int way = WayOfTraveller(person);
        return way >= 0 && !IsAfloat(person) ? record.SleepUntil : null;
    }

    public RoadCampForecast? ForecastRoadCamp(Character hero, int destination) =>
        QuoteRoadDeparture(hero, destination) is { } quote
            ? ForecastRoadCampOnLeg(hero, hero.Region, destination, quote.TravelTicks)
            : null;

    /// <summary>Forecasts the next regular camp while the traveller continues along the current land route.</summary>
    public RoadCampForecast? ForecastRoadCamp(Character traveller) =>
        ForecastRoadCamp(traveller, restoreBedtime: false);

    private RoadCampForecast? ForecastRoadCamp(Character traveller, bool restoreBedtime)
    {
        int way = WayOfTraveller(traveller);
        if (way < 0 || IsAfloat(traveller) || IsBusy(traveller)
            || WayfarerOf(traveller.Id) is { Halted: true } or { Held: true }
            || DailyOf(traveller.Id) is not { } daily || daily.SleepUntil > Tick
            || !FeelsNeeds(traveller) || IsWorkingMarketShift(traveller))
        {
            return null;
        }

        int deferred = !restoreBedtime && _roadDepartures.TryGetValue(traveller.Id, out RoadLeg leg)
            && OnRecordedLeg(traveller, leg) ? leg.CampDeferredAt : -1;
        return ForecastRoadCampAt(daily.Fatigue, Tick, traveller.ArriveTick, deferred);
    }

    private RoadCampForecast? ForecastRoadCampOnLeg(Character hero, int from, int to, int travelTicks)
    {
        if (hero.TravelTo >= 0 || from != hero.Region || DailyOf(hero.Id) is not { } daily ||
            daily.SleepUntil > Tick || !FeelsNeeds(hero) || IsWorkingMarketShift(hero))
        {
            return null;
        }

        int way = WayBetween(from, to);
        if (way < 0 || WildOf(_ways[way]).Sea)
        {
            return null;
        }

        return ForecastRoadCampAt(daily.Fatigue, Tick, (long)Tick + travelTicks);
    }

    private static RoadCampForecast? ForecastRoadCampAt(int startingFatigue, int fromTick, long arrival, int deferred = -1)
    {
        long bedtime = (long)(fromTick / TicksPerDay) * TicksPerDay + BedHour * TicksPerHour;
        if (bedtime <= fromTick)
        {
            bedtime += TicksPerDay;
        }
        if (bedtime == deferred)
            bedtime += TicksPerDay;
        long wake = bedtime + NightHours * TicksPerHour;
        int fatigue = startingFatigue + (int)(bedtime / TicksPerHour - fromTick / TicksPerHour) * FatiguePerHour;
        return wake <= int.MaxValue && fatigue < CollapseFatigue &&
            NeedsRoadCamp(fatigue, bedtime - 1, arrival)
            ? new RoadCampForecast((int)bedtime, (int)wake)
            : null;
    }

    private bool Adjacent(int a, int b) => IsLinked(a, b);

    /// <summary>Travel time for a neighbouring leg with this rider's mount and guide.</summary>
    public int RideTicks(Character hero, int from, int to) => RideTicksAt(hero, from, to, Tick);

    private int RideTicksAt(Character hero, int from, int to, int tick, bool cliffPath = false) =>
        RideTicksAt(hero, from, to, tick, cliffPath, out _);

    private int RideTicksAt(Character hero, int from, int to, int tick, bool cliffPath, out FestivalDef? marking)
    {
        int day = tick / TicksPerDay;
        int ticks = MountedTicks(hero, from, to, GuidedTravelTicks(hero, from, to, RideTicksAt(from, to, tick, cliffPath), day));
        marking = cliffPath ? null : RouteMarkingAt(from, to, day);
        return marking?.Observance?.Route is { } route ? (int)(((long)ticks * route.TimePercent + 99) / 100) : ticks;
    }

    private bool CanTakeCliffPath(Character hero, int destination) => hero.TravelTo < 0 && IsCliffRoute(hero.Region, destination);

    private bool IsCliffRoute(int from, int to)
    {
        int way = WayBetween(from, to);
        return way >= 0 && WildOf(_ways[way]).Tidal;
    }

    /// <summary>What the rider would pay now for an adjacent destination, before any events en route.</summary>
    public RoadDepartureQuote? QuoteRoadDeparture(Character hero, int destination, bool cliffPath = false, bool initialClaim = false)
    {
        if (TravelObstacle(hero, destination) is not null || destination == hero.Region ||
            (cliffPath && !CanTakeCliffPath(hero, destination)))
        {
            return null;
        }

        int ticks = RideTicksAt(hero, hero.Region, destination, Tick, cliffPath, out FestivalDef? marking);
        return RoadDepartureCosts(hero, destination, ticks, marking, initialClaim);
    }

    private RoadDepartureQuote RoadDepartureCosts(Character hero, int destination, int ticks, FestivalDef? marking, bool initialClaim = false)
    {
        // At the prologue the player's claim precedes travel in the very first
        // tick. Preview those needs without creating any simulated state.
        var daily = DailyOf(hero.Id) ?? (initialClaim && Tick == 0 ? new DailyRecord(hero.Id) : null);
        (int bought, int given, SagaRoadMeal? meal) = RationsToPack(hero, daily, ticks);
        int rationSilver = bought * MealPrice;
        int way = WayBetween(hero.Region, destination);
        int gateSilver = PayableHeroToll(hero, way, destination, hero.Silver - rationSilver);
        return new RoadDepartureQuote(ticks, bought + given, rationSilver, gateSilver)
        {
            GivenRations = given,
            GivenRationSource = meal?.Place,
            RouteMarking = marking?.Names,
        };
    }

    /// <summary>A local sign can point around a closed crossing through one neighbouring town.
    /// The first leg still needs a normal travel order. No sea, tidal or seasonal shortcuts.</summary>
    public bool CanMarkCrossingBypass(Character hero, int via, int destination)
    {
        ArgumentNullException.ThrowIfNull(hero);
        if (hero.Army >= 0 || hero.TravelTo >= 0 || via == destination || !HasTown(hero.Region)
            || TravelObstacle(hero, destination) != "seasonal_crossing"
            || TravelObstacle(hero, via) != null || !HasTown(via)) return false;
        return OrdinaryLand(hero.Region, via) && OrdinaryLand(via, destination);

        bool OrdinaryLand(int from, int to) =>
            !_sea[from] && !_sea[to] && SeasonalCrossingSeason(from, to) == null
            && WayBetween(from, to) is >= 0 and var way && WildOf(_ways[way]) is { Sea: false, Tidal: false };
    }

    private void Travel(TravelCommand command)
    {
        Character? hero = CharacterById(HeroOf(command.PlayerId));
        if (hero is null || hero.TravelTo == command.Region || TravelObstacle(hero, command.Region) is not null ||
            (command.CliffPath && !CanTakeCliffPath(hero, command.Region)))
        {
            return;
        }

        if (command.ReliefEscort is { } escort && (command.CliffPath || escort.To != command.Region
            || QuoteReliefEscortDeparture(hero, escort.Wagon) != escort))
            return;

        if (command.BanditHunt is { } hunt && (command.CliffPath || command.ReliefEscort.HasValue
            || hunt.Destination != command.Region || QuoteBanditHunt(hero, hunt.Way) != hunt))
            return;

        if (command.FoxRoad is { } fox && (command.CliffPath || command.ReliefEscort.HasValue || command.BanditHunt.HasValue
            || QuoteFoxRoad(hero, command.Region) != fox))
            return;

        if (command.Fellow is { } fellow && (!IsHero(hero.Id) || command.CliffPath || command.ReliefEscort.HasValue
            || command.BanditHunt.HasValue || command.FoxRoad.HasValue || hero.TravelTo >= 0
            || command.Region != fellow.To || GateTravellerFor(hero) != fellow || !GateTravellerReady(fellow)))
            return;

        if (command.MarketGuide && (!IsHero(hero.Id) || hero.TravelTo >= 0 || command.ReliefEscort.HasValue
            || command.BanditHunt.HasValue || command.FoxRoad.HasValue || command.Fellow.HasValue))
            return;

        if (command.MarkedCrossing != -1)
        {
            if (!IsHero(hero.Id) || command.CliffPath || command.ReliefEscort.HasValue || command.BanditHunt.HasValue
                || command.FoxRoad.HasValue || command.Fellow.HasValue || command.MarketGuide
                || !CanMarkCrossingBypass(hero, command.Region, command.MarkedCrossing)) return;
            // At the first departure the explorer has only just been created. Remember the
            // witnessed place by name, without opening the crossing or visiting its sites.
            See(ExplorerFor(hero), command.MarkedCrossing, RegionKnowledge.Known);
        }

        if (hero.TravelTo >= 0)
            ReleaseReliefEscort(hero);

        if (command.Region == hero.Region)
        {
            _roadDepartures.Remove(hero.Id);
            hero.TravelTo = -1;
            hero.ArriveTick = -1;
            return;
        }

        if (command.AbandonTraining && _courses.FindIndex(course => course.Hero == hero.Id && course.Region == hero.Region) is >= 0 and var course)
            AbandonCourse(course, DojoIndexOf(_courses[course].Dojo), hero.Faction);

        if (command.MarketGuide) LeaveWatchToTown(hero, command.Region);
        hero.TravelTo = command.Region;
        if (WayfarerOf(hero.Id) is { } wayfarer)
        {
            wayfarer.Halted = false;
            wayfarer.Held = false;
            wayfarer.CampAt = -1;
        }

        int travel = command.FoxRoad?.Road.TravelTicks ?? command.ReliefEscort?.Road.TravelTicks
            ?? RideTicksAt(hero, hero.Region, command.Region, Tick, command.CliffPath);
        hero.ArriveTick = Tick + travel;
        if (IsHero(hero.Id) || command.CliffPath)
        {
            _roadDepartures[hero.Id] = new RoadLeg(hero.Region, command.Region, Tick, hero.ArriveTick - Tick, -1,
                CliffPath: command.CliffPath)
            {
                FoxRoad = command.FoxRoad.HasValue,
                MarketGood = command.MarketGuide ? MarketPackGood(hero.Region, command.Region) : -1,
            };
        }
        if (command.Fellow is { } partner) SetOutTogether(partner, hero);
        // Price the journey with the rider's original pack. The offered meal is not automatically replaced.
        PackRations(hero, hero.ArriveTick - Tick);
        if (command.FoxRoad.HasValue)
            DailyOf(hero.Id)!.Rations--;
        HeroPaysToll(hero);
        WayDangers(hero, command.CliffPath);
        if (command.ReliefEscort is { } departure && PasserById(departure.Wagon) is { } wagon)
        {
            AttachRoadEscort(hero, wagon);
            wagon.Done |= 1 << (int)PasserAct.Escort;
            _events.Add(new CampaignEvent(Tick, CampaignEventKind.PasserMet, hero.Region, -1, -1, -1, hero.Id,
                Value: wagon.Id, Amount: (int)PasserAct.Escort, ReliefCargo: ReliefCargoOf(wagon)));
        }

        if (WayOfTraveller(hero) is int way and >= 0 && _ways[way].Camp > 0)
        {
            Wayfarer barred = WayfarerFor(hero);
            barred.Held = false;
            barred.CampAt = Tick + ((hero.ArriveTick - Tick) / 2);
        }
    }

    /// <summary>
    /// At the end of every tick: riders who are due arrive where they were going, and whoever stopped being a lone rider
    /// on the way (a band raised, a court joined, a capture, a death) is on the way nowhere any more.
    /// </summary>
    private void TravellersStep()
    {
        if (_localPatrols.Count != 0) ResolveLocalWatches();
        int next = 0;
        while (next < _travellers.Count)
        {
            int id = _travellers[next];
            AdvanceTraveller(_people[id]);

            if (next < _travellers.Count && _travellers[next] == id)
            {
                next++;
            }
            else
            {
                // Arrival can stop a rider or start another one. Continue with the first id after this one.
                int index = _travellers.BinarySearch(id);
                next = index >= 0 ? index + 1 : ~index;
            }
        }

        SettleInnArrivals();
        foreach (var (hero, from, to) in _settledReliefAtGate)
        {
            if (CharacterById(hero) is { IsAlive: true } guard && guard.Region == to && guard.TravelTo < 0)
                RecordEscortedRelief(guard, from, to);
        }
        _settledReliefAtGate.Clear();
    }

    private void AdvanceTraveller(Character person)
    {
        if (!MayTravel(person) || person.TravelTo >= _regions.Length)
        {
            ReleaseReliefEscort(person);
            person.TravelTo = -1;
            person.ArriveTick = -1;
            return;
        }

        bool resting = _daily.Count > 0 && RoadRestUntil(person).HasValue;
        Wayfarer? wayfarer = _wayfarers.Count > 0 ? WayfarerOf(person.Id) : null;
        if (!resting && wayfarer is not null)
        {
            if (wayfarer.CampAt >= 0 && Tick >= wayfarer.CampAt)
            {
                BanditsBar(person, wayfarer);
            }

            if (wayfarer.Held)
            {
                // An army or bounty hunter may clear the camp while the hero is held.
                // Release only the forced halt, not an ordinary stop to explore.
                int way = WayOfTraveller(person);
                if (way < 0 || _ways[way].Camp <= 0)
                {
                    wayfarer.Held = false;
                    wayfarer.Halted = false;
                }
            }
        }

        if (resting || wayfarer is { Halted: true } || TideHoldsTraveller(person))
        {
            // A stopped rider gains no distance; an ambush further along the road waits too.
            RecordRoadHalt(person.Id);
            person.ArriveTick++;
            DelayReliefEscort(person);
            if (wayfarer is { CampAt: >= 0 })
            {
                wayfarer.CampAt++;
            }
            return;
        }

        if (Tick >= person.ArriveTick)
        {
            int from = person.Region;
            int to = person.TravelTo;
            if (HoldMarketReturn(person, from, to))
            {
                return;
            }
            bool retreat = IsReturningOnRoad(person);
            bool landArrival = !retreat && IsHero(person.Id) && !IsAfloat(person);
            if (_roadDepartures.Count > 0)
            {
                RecordRoadArrival(person, to);
            }
            if (!retreat)
                WearWay(from, to, person);
            if (!_sea[to] && SeaRestUntil(person) is int restingUntil)
            {
                WakeAshore(person, to, restingUntil);
            }
            person.Region = to;
            person.TravelTo = -1;
            person.ArriveTick = -1;
            if (ExplorerOf(person.Id) is { } explorer)
            {
                if (_banditClearances.Count > 0)
                    HearBanditClearances(person, explorer, to);
                HearBanditRoadCargoNews(person, explorer, to);
            }
            // Arrival listeners can present the town approach that the person actually used.
            _events.Add(new CampaignEvent(Tick, CampaignEventKind.Arrived, to, -1, -1, -1, person.Id, Value: from));
            if (retreat)
                return;

            ObserveAspirationJourney(person, to);
            ReliefDeliveryArrived(person, to);
            if (!_sea[to] && (_sea[from] || SeasonalCrossingSeason(from, to) is not null))
            {
                WitnessChildhood(person, to, ChildhoodExample.WaterJourney);
            }
            CaptiveGuidanceOnRiderArrival(person, to);
            NoteInnArrival(person, to);
            NoteRefugeeReturn(person, to);
            NoteMarketHomecoming(person, to, from);
            if (landArrival)
            {
                RecordArrivalBeats(person, to);
            }
        }
    }
}
