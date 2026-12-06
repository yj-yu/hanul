using Hanul.Sim.Campaign.People;
using Hanul.Sim.Hashing;
using Hanul.Sim.Serialization;

namespace Hanul.Sim.Campaign;

/// <summary>A recorded travel leg, including pauses, delays and whether the traveller chose a cliff detour.</summary>
public readonly record struct RoadLeg(int From, int To, int Departure, int ExpectedTicks, int Arrival, int HaltedTicks = 0, bool CliffPath = false)
{
    public int ElapsedTicks => Arrival - Departure;
    internal int CampDeferredAt { get; init; } = -1;
    internal int RetreatLeadTicks { get; init; }
}

public sealed partial class CampaignWorld
{
    private const int RoadMemoryTag = 0x524F4144;
    private const int RoadMemoryWithCliffsTag = 0x32444152;
    private const int RoadMemoryWithCampPlansTag = 0x33444152;
    private const int RoadMemoryWithRetreatsTag = 0x34444152;
    private const int RoadLegLimit = 16;
    private readonly SortedDictionary<int, RoadLeg> _roadDepartures = new();
    private readonly SortedDictionary<int, List<RoadLeg>> _roadMemory = new();

    public IReadOnlyList<RoadLeg> RecentRoadLegs(int hero) =>
        _roadMemory.TryGetValue(hero, out List<RoadLeg>? legs) ? legs : Array.Empty<RoadLeg>();

    /// <summary>Whether this traveller is on a cliff detour, including after reloading the journey.</summary>
    public bool IsFollowingCliffDetour(Character person) =>
        _roadDepartures.TryGetValue(person.Id, out RoadLeg leg) && leg.CliffPath && OnRecordedLeg(person, leg);

    private bool HasRecordedCliffRoute() => _roadDepartures.Values.Any(leg => leg.CliffPath)
        || _roadMemory.Values.Any(history => history.Exists(leg => leg.CliffPath));

    private bool ReturningFromBandits(Character person) =>
        _roadDepartures.TryGetValue(person.Id, out RoadLeg leg) && leg.RetreatLeadTicks > 0 && OnRecordedLeg(person, leg);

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

        if (!_roadMemory.TryGetValue(person.Id, out List<RoadLeg>? legs))
        {
            legs = new List<RoadLeg>();
            _roadMemory.Add(person.Id, legs);
        }
        legs.RemoveAll(old => old.From == leg.From && old.To == to);
        legs.Insert(0, leg with { Arrival = Tick, CampDeferredAt = -1 });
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

    private void WriteRoadMemoryHash(StateHasher hash)
    {
        if (_roadDepartures.Count == 0 && _roadMemory.Count == 0)
        {
            return;
        }
        bool retreats = _roadDepartures.Values.Any(leg => leg.RetreatLeadTicks > 0);
        bool campPlans = retreats || _roadDepartures.Values.Any(leg => leg.CampDeferredAt >= 0);
        bool cliffRoutes = campPlans || HasRecordedCliffRoute();
        hash.Add(retreats ? RoadMemoryWithRetreatsTag
            : campPlans ? RoadMemoryWithCampPlansTag : cliffRoutes ? RoadMemoryWithCliffsTag : RoadMemoryTag);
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
        }
    }

    private void SaveRoadMemory(SimWriter writer)
    {
        if (_roadDepartures.Count == 0 && _roadMemory.Count == 0)
        {
            return;
        }
        bool retreats = _roadDepartures.Values.Any(leg => leg.RetreatLeadTicks > 0);
        bool campPlans = retreats || _roadDepartures.Values.Any(leg => leg.CampDeferredAt >= 0);
        bool cliffRoutes = campPlans || HasRecordedCliffRoute();
        writer.WriteInt32(retreats ? RoadMemoryWithRetreatsTag
            : campPlans ? RoadMemoryWithCampPlansTag : cliffRoutes ? RoadMemoryWithCliffsTag : RoadMemoryTag);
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
        }
    }

    private void LoadRoadMemory(SimReader reader)
    {
        _roadDepartures.Clear();
        _roadMemory.Clear();
        bool retreats = reader.TryReadTag(RoadMemoryWithRetreatsTag);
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
            if ((uint)leg.From >= (uint)_regions.Length || (uint)leg.To >= (uint)_regions.Length || !Adjacent(leg.From, leg.To)
                || leg.Departure < 0 || leg.Departure > Tick || leg.ExpectedTicks <= 0
                || leg.HaltedTicks < 0 || leg.HaltedTicks > Tick - leg.Departure
                || leg.RetreatLeadTicks < 0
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
