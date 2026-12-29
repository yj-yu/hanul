using Hanul.Sim.Campaign.People;
using Hanul.Sim.Content;
using Hanul.Sim.Hashing;
using Hanul.Sim.Serialization;

namespace Hanul.Sim.Campaign;

/// <summary>A recorded travel leg, including pauses, delays and whether the traveller chose a cliff detour.</summary>
public readonly record struct RoadLeg(int From, int To, int Departure, int ExpectedTicks, int Arrival, int HaltedTicks = 0, bool CliffPath = false)
{
    public int ElapsedTicks => Arrival - Departure;
    public bool FoxRoad { get; init; }
    public int MarketGood { get; init; } = -1;
    public int MarketBuyer { get; init; } = -1;
    public bool MarketSold { get; init; }
    internal int CampDeferredAt { get; init; } = -1;
    internal int RetreatLeadTicks { get; init; }
    internal bool TideStones { get; init; }
    internal int TideWaitUntil { get; init; }
}

public sealed partial class CampaignWorld
{
    private const int RoadMemoryTag = 0x524F4144;
    private const int RoadMemoryWithCliffsTag = 0x32444152;
    private const int RoadMemoryWithCampPlansTag = 0x33444152;
    private const int RoadMemoryWithRetreatsTag = 0x34444152;
    private const int RoadMemoryWithFoxesTag = 0x35444152;
    private const int RoadMemoryWithTidesTag = 0x36444152;
    private const int RoadMemoryWithMarketsTag = 0x37444152;
    private const int RoadLegLimit = 16;
    private readonly SortedDictionary<int, RoadLeg> _roadDepartures = new();
    private readonly SortedDictionary<int, List<RoadLeg>> _roadMemory = new();

    public IReadOnlyList<RoadLeg> RecentRoadLegs(int hero) =>
        _roadMemory.TryGetValue(hero, out List<RoadLeg>? legs) ? legs : Array.Empty<RoadLeg>();

    internal bool HasRecordedMarketPack() => _roadDepartures.Values.Any(leg => leg.MarketGood >= 0)
        || _roadMemory.Values.Any(history => history.Exists(leg => leg.MarketGood >= 0));

    // A purchase empties the newest delivery. An older load must never reappear
    // simply because its replacement has been sold.
    private int MarketPackIndex(List<RoadLeg> legs, int region)
    {
        for (int i = 0; i < legs.Count; i++)
        {
            RoadLeg leg = legs[i];
            if (Tick - leg.Arrival >= 2 * TicksPerDay) break;
            if (leg.To == region && leg.MarketBuyer >= 0) return i;
        }
        return -1;
    }

    /// <summary>The most recent accepted load at this market in the past two days, even after purchase.</summary>
    public RoadLeg? RecentMarketPack(int hero, int region) =>
        _roadMemory.TryGetValue(hero, out var legs) && MarketPackIndex(legs, region) is >= 0 and var index
            ? legs[index] : null;

    private void MarkMarketPackSold(int hero, int region, int commodity)
    {
        if (_roadMemory.TryGetValue(hero, out var legs) && MarketPackIndex(legs, region) is >= 0 and var index
            && legs[index].MarketGood == commodity)
            legs[index] = legs[index] with { MarketSold = true };
    }

    /// <summary>Whether this traveller is on a cliff detour, including after reloading the journey.</summary>
    public bool IsFollowingCliffDetour(Character person) =>
        _roadDepartures.TryGetValue(person.Id, out RoadLeg leg) && leg.CliffPath && OnRecordedLeg(person, leg);

    private bool HasRecordedCliffRoute() => _roadDepartures.Values.Any(leg => leg.CliffPath)
        || _roadMemory.Values.Any(history => history.Exists(leg => leg.CliffPath));

    /// <summary>The traveller is retracing a partial leg after a halt, a warning or a bandit encounter.</summary>
    public bool IsReturningOnRoad(Character person) =>
        _roadDepartures.TryGetValue(person.Id, out RoadLeg leg) && leg.RetreatLeadTicks > 0 && OnRecordedLeg(person, leg);

    internal bool OnSearchRoad(Character person, int departure) =>
        _roadDepartures.TryGetValue(person.Id, out var leg) && OnRecordedLeg(person, leg)
        && leg.Departure == departure && !leg.CliffPath && !leg.FoxRoad && leg.MarketGood < 0 && leg.RetreatLeadTicks == 0;

    // On a reversed leg Region is the far end used to draw the way. The traveller
    // never reached it, so visits and errands still belong to the original stop.
    private int LastReachedRegion(Character person) =>
        person.TravelTo >= 0 && IsReturningOnRoad(person) ? person.TravelTo : LocationOf(person);

    /// <summary>The active recorded road leg's progress in per mille, excluding time halted.</summary>
    public int? RecordedRoadProgress(Character hero)
    {
        ArgumentNullException.ThrowIfNull(hero);
        if (!_roadDepartures.TryGetValue(hero.Id, out RoadLeg leg) || !OnRecordedLeg(hero, leg))
        {
            return null;
        }

        long walked = Math.Max(0L, (long)Tick - leg.Departure - leg.HaltedTicks) + leg.RetreatLeadTicks;
        long remaining = Math.Max(0L, (long)hero.ArriveTick - Tick);
        return (int)(walked * 1000 / Math.Max(1L, walked + remaining));
    }

    // Time spent off the road advances both the clock and HaltedTicks. This pair
    // identifies a stop even when the progress strip still rounds to the same pixel.
    public (int Departure, int Walked)? RoadHaltStamp(Character person) =>
        IsHalted(person) && WayfarerOf(person.Id) is { Held: false } && RoadRestUntil(person) == null
        && _roadDepartures.TryGetValue(person.Id, out var leg) && OnRecordedLeg(person, leg) && !leg.CliffPath
            ? (leg.Departure, Tick - leg.Departure - leg.HaltedTicks) : null;

    // A player can walk off the lane while the clock is paused. Identify the
    // exact leg and distance for a halt already requested but not yet stepped.
    public (int Departure, int Walked)? PendingHaltStamp(Character person) =>
        IsHero(person.Id) && person is { IsAlive: true, TravelTo: >= 0, Army: < 0, HeldBy: < 0 }
        && !IsHalted(person) && WayfarerOf(person.Id) is not { Held: true }
        && !IsBusy(person) && RoadRestUntil(person) == null
        && _roadDepartures.TryGetValue(person.Id, out var leg) && OnRecordedLeg(person, leg) && !leg.CliffPath
            ? (leg.Departure, Tick - leg.Departure - leg.HaltedTicks) : null;

    private void RecordRoadHalt(int hero)
    {
        if (_roadDepartures.Count > 0 && _roadDepartures.TryGetValue(hero, out RoadLeg leg))
        {
            _roadDepartures[hero] = leg with { HaltedTicks = leg.HaltedTicks + 1 };
        }
    }

    private void RecordRoadArrival(Character person, int to)
    {
        if (!_roadDepartures.Remove(person.Id, out RoadLeg leg) || leg.From != person.Region || leg.To != to
            || leg.RetreatLeadTicks > 0)
        {
            return;
        }

        if (leg.MarketGood >= 0)
            leg = SettleMarketPack(person, leg);

        if (!_roadMemory.TryGetValue(person.Id, out List<RoadLeg>? legs))
        {
            legs = new List<RoadLeg>();
            _roadMemory.Add(person.Id, legs);
        }
        legs.RemoveAll(old => old.From == leg.From && old.To == to);
        legs.Insert(0, leg with { Arrival = Tick, CampDeferredAt = -1, TideStones = false, TideWaitUntil = 0 });
        if (legs.Count > RoadLegLimit)
        {
            legs.RemoveAt(legs.Count - 1);
        }
    }

    private static bool OnRecordedLeg(Character? hero, RoadLeg leg) => hero is { IsAlive: true }
        && hero.Region == leg.From && hero.TravelTo == leg.To;

    private void ForgetAbandonedRoadLegs()
    {
        if (_roadDepartures.Count == 0)
        {
            return;
        }
        // A later action in the tick can arrest a rider or assign them to a host.
        List<int>? abandoned = null;
        foreach ((int id, RoadLeg leg) in _roadDepartures)
        {
            if (!OnRecordedLeg(CharacterById(id), leg))
            {
                (abandoned ??= new List<int>()).Add(id);
            }
        }
        if (abandoned is not null)
        {
            foreach (int id in abandoned)
            {
                _roadDepartures.Remove(id);
            }
        }
    }

    // Each format includes the preceding fields. Keep the oldest sufficient layout.
    private int RoadMemoryWriteTag(out bool cliffRoutes, out bool campPlans, out bool retreats,
        out bool foxes, out bool tides, out bool markets)
    {
        markets = HasRecordedMarketPack();
        tides = markets || _roadDepartures.Values.Any(leg => leg.TideStones || leg.TideWaitUntil != 0);
        foxes = tides || _roadDepartures.Values.Any(leg => leg.FoxRoad)
            || _roadMemory.Values.Any(history => history.Exists(leg => leg.FoxRoad));
        retreats = foxes || _roadDepartures.Values.Any(leg => leg.RetreatLeadTicks > 0);
        campPlans = retreats || _roadDepartures.Values.Any(leg => leg.CampDeferredAt >= 0);
        cliffRoutes = campPlans || HasRecordedCliffRoute();
        return markets ? RoadMemoryWithMarketsTag : tides ? RoadMemoryWithTidesTag
            : foxes ? RoadMemoryWithFoxesTag : retreats ? RoadMemoryWithRetreatsTag
            : campPlans ? RoadMemoryWithCampPlansTag : cliffRoutes ? RoadMemoryWithCliffsTag : RoadMemoryTag;
    }

    private void WriteRoadMemoryHash(StateHasher hash)
    {
        if (_roadDepartures.Count == 0 && _roadMemory.Count == 0)
        {
            return;
        }
        hash.Add(RoadMemoryWriteTag(out bool cliffRoutes, out bool campPlans, out bool retreats,
            out bool foxes, out bool tides, out bool markets));
        hash.Add(_roadDepartures.Count);
        foreach ((int hero, RoadLeg leg) in _roadDepartures)
        {
            hash.Add(hero);
            Add(leg);
        }
        hash.Add(_roadMemory.Count);
        foreach ((int hero, List<RoadLeg> legs) in _roadMemory)
        {
            hash.Add(hero);
            hash.Add(legs.Count);
            foreach (RoadLeg leg in legs)
            {
                Add(leg);
            }
        }

        void Add(RoadLeg leg)
        {
            hash.Add(leg.From);
            hash.Add(leg.To);
            hash.Add(leg.Departure);
            hash.Add(leg.ExpectedTicks);
            hash.Add(leg.Arrival);
            hash.Add(leg.HaltedTicks);
            if (cliffRoutes)
            {
                hash.Add(leg.CliffPath);
            }
            if (campPlans)
                hash.Add(leg.CampDeferredAt);
            if (retreats)
                hash.Add(leg.RetreatLeadTicks);
            if (foxes)
                hash.Add(leg.FoxRoad);
            if (tides && leg.Arrival < 0)
            {
                hash.Add(leg.TideStones);
                hash.Add(leg.TideWaitUntil);
            }
            if (markets)
            {
                hash.Add(leg.MarketGood);
                hash.Add(leg.MarketBuyer);
                hash.Add(leg.MarketSold);
            }
        }
    }

    private void SaveRoadMemory(SimWriter writer)
    {
        if (_roadDepartures.Count == 0 && _roadMemory.Count == 0)
        {
            return;
        }
        writer.WriteInt32(RoadMemoryWriteTag(out bool cliffRoutes, out bool campPlans, out bool retreats,
            out bool foxes, out bool tides, out bool markets));
        writer.WriteInt32(_roadDepartures.Count);
        foreach ((int hero, RoadLeg leg) in _roadDepartures)
        {
            writer.WriteInt32(hero);
            Write(leg);
        }
        writer.WriteInt32(_roadMemory.Count);
        foreach ((int hero, List<RoadLeg> legs) in _roadMemory)
        {
            writer.WriteInt32(hero);
            writer.WriteInt32(legs.Count);
            foreach (RoadLeg leg in legs)
            {
                Write(leg);
            }
        }

        void Write(RoadLeg leg)
        {
            writer.WriteInt32(leg.From);
            writer.WriteInt32(leg.To);
            writer.WriteInt32(leg.Departure);
            writer.WriteInt32(leg.ExpectedTicks);
            writer.WriteInt32(leg.Arrival);
            writer.WriteInt32(leg.HaltedTicks);
            if (cliffRoutes)
            {
                writer.WriteBool(leg.CliffPath);
            }
            if (campPlans)
                writer.WriteInt32(leg.CampDeferredAt);
            if (retreats)
                writer.WriteInt32(leg.RetreatLeadTicks);
            if (foxes)
                writer.WriteBool(leg.FoxRoad);
            if (tides && leg.Arrival < 0)
            {
                writer.WriteBool(leg.TideStones);
                writer.WriteInt32(leg.TideWaitUntil);
            }
            if (markets)
            {
                writer.WriteInt32(leg.MarketGood);
                writer.WriteInt32(leg.MarketBuyer);
                writer.WriteBool(leg.MarketSold);
            }
        }
    }

    private void LoadRoadMemory(SimReader reader)
    {
        _roadDepartures.Clear();
        _roadMemory.Clear();
        bool markets = reader.TryReadTag(RoadMemoryWithMarketsTag);
        bool tides = markets || reader.TryReadTag(RoadMemoryWithTidesTag);
        bool foxes = tides || reader.TryReadTag(RoadMemoryWithFoxesTag);
        bool retreats = foxes || reader.TryReadTag(RoadMemoryWithRetreatsTag);
        bool campPlans = retreats || reader.TryReadTag(RoadMemoryWithCampPlansTag);
        bool cliffRoutes = campPlans || reader.TryReadTag(RoadMemoryWithCliffsTag);
        if (!cliffRoutes && !reader.TryReadTag(RoadMemoryTag))
        {
            return;
        }

        int departures = ReadCount(_people.Count);
        for (int i = 0; i < departures; i++)
        {
            int hero = reader.ReadInt32();
            RoadLeg leg = Read();
            if (leg.Arrival != -1 || !OnRecordedLeg(CharacterById(hero), leg) || !_roadDepartures.TryAdd(hero, leg))
            {
                throw new InvalidDataException("Invalid remembered road departure.");
            }
        }
        int histories = ReadCount(_people.Count);
        for (int i = 0; i < histories; i++)
        {
            int hero = reader.ReadInt32();
            int count = ReadCount(RoadLegLimit);
            var legs = new List<RoadLeg>(count);
            if (CharacterById(hero) is null || count == 0 || !_roadMemory.TryAdd(hero, legs))
            {
                throw new InvalidDataException("Invalid road history owner.");
            }
            for (int j = 0; j < count; j++)
            {
                RoadLeg leg = Read();
                if (leg.Arrival <= leg.Departure || leg.Arrival > Tick || leg.HaltedTicks > leg.ElapsedTicks
                    || leg.CampDeferredAt != -1 || leg.RetreatLeadTicks != 0 || (j > 0 && legs[^1].Arrival < leg.Arrival)
                    || legs.Exists(old => old.From == leg.From && old.To == leg.To))
                {
                    throw new InvalidDataException("Invalid completed road leg.");
                }
                legs.Add(leg);
            }
        }

        int ReadCount(int max)
        {
            int count = reader.ReadInt32();
            return count >= 0 && count <= max ? count : throw new InvalidDataException("Invalid road history count.");
        }

        RoadLeg Read()
        {
            var leg = new RoadLeg(reader.ReadInt32(), reader.ReadInt32(), reader.ReadInt32(), reader.ReadInt32(),
                reader.ReadInt32(), reader.ReadInt32(), CliffPath: cliffRoutes && reader.ReadBool());
            if (campPlans)
                leg = leg with { CampDeferredAt = reader.ReadInt32() };
            if (retreats)
                leg = leg with { RetreatLeadTicks = reader.ReadInt32() };
            if (foxes)
                leg = leg with { FoxRoad = reader.ReadBool() };
            if (tides && leg.Arrival < 0)
            {
                leg = leg with { TideStones = reader.ReadBool(), TideWaitUntil = reader.ReadInt32() };
            }
            if (markets)
            {
                leg = leg with
                {
                    MarketGood = reader.ReadInt32(),
                    MarketBuyer = reader.ReadInt32(),
                    MarketSold = reader.ReadBool(),
                };
                // The buyer may have left town or died since accepting the load.
                if (leg.MarketGood < -1 || leg.MarketGood >= _commodityDefs.Length
                    || leg.MarketGood >= 0 && (leg.FoxRoad || leg.RetreatLeadTicks != 0
                        || _commodityDefs[leg.MarketGood].Kind is not (CommodityKind.Food or CommodityKind.Staple)
                        || CityAt(leg.From) == null || CityAt(leg.To) == null)
                    || leg.MarketBuyer < -1 || leg.MarketBuyer >= 0
                        && (leg.Arrival < 0 || leg.MarketGood < 0 || CharacterById(leg.MarketBuyer) == null)
                    || leg.MarketSold && leg.MarketBuyer < 0)
                    throw new InvalidDataException("Invalid market load on remembered road.");
            }
            // A daylight fox leg can outlive the market delivery that allowed its departure.
            if ((uint)leg.From >= (uint)_regions.Length || (uint)leg.To >= (uint)_regions.Length || !Adjacent(leg.From, leg.To)
                || leg.Departure < 0 || leg.Departure > Tick || leg.ExpectedTicks <= 0
                || leg.HaltedTicks < 0 || leg.HaltedTicks > Tick - leg.Departure
                || leg.RetreatLeadTicks < 0
                || (leg.TideStones || leg.TideWaitUntil != 0) && !TidalFlats(leg)
                || leg.TideWaitUntil != 0 && (leg.TideStones || leg.TideWaitUntil <= leg.Departure
                    || leg.TideWaitUntil > (long)Tick + TideWaitLimit || leg.HaltedTicks == 0)
                || leg.FoxRoad && (leg.CliffPath || leg.RetreatLeadTicks != 0 || !IsFoxRoadLink(leg.From, leg.To)
                    || leg.ExpectedTicks < TicksPerHour)
                || leg.CampDeferredAt < -1 || leg.CampDeferredAt >= 0
                    && (leg.CampDeferredAt <= leg.Departure || leg.CampDeferredAt > (long)Tick + TicksPerDay
                        || leg.CampDeferredAt % TicksPerDay != BedHour * TicksPerHour || _sea[leg.From] || _sea[leg.To])
                || (leg.CliffPath && !IsCliffRoute(leg.From, leg.To)))
            {
                throw new InvalidDataException("Invalid remembered road leg.");
            }
            return leg;
        }
    }
}
