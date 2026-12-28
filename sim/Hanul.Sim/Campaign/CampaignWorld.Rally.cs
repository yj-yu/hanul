using Hanul.Sim.Battle;
using Hanul.Sim.Campaign.People;
using Hanul.Sim.Content;
using Hanul.Sim.Core;
using Hanul.Sim.Serialization;

namespace Hanul.Sim.Campaign;

/// <summary>A grain cart bound for Town along the road from To. The town lends its own recruits.</summary>
public readonly record struct RallyOffer(int Hero, int Town, int To, int Way, int Day, int Guards)
{
    /// <summary>Grain still aboard if the guards save the cart. A defeat delivers nothing.</summary>
    public int Delivery(int damage) => Math.Max(1, Guards / 5 - damage);
}

public readonly record struct RallyReport(RallyOffer Offer, bool Won, int Losses, int Grain)
{
    // A local offer identifies the resident who commanded the watch.
    public bool Local { get; init; }
}

public sealed record ResolveRallyCommand : SimCommand
{
    public required RallyOffer Offer { get; init; }
    public required bool Won { get; init; }
    public required int Losses { get; init; }
    public int CartDamage { get; init; }
}

public sealed partial class CampaignWorld
{
    private const int MinGuards = 10;
    private const int MaxGuards = 20;
    private readonly SortedDictionary<int, RallyReport> _rallies = new();

    public RallyReport? RallyAt(int town) => _rallies.TryGetValue(town, out var report) ? report : null;

    /// <summary>Prefer the nearest active camp. Otherwise guard the shortest accessible cart road.</summary>
    public RallyOffer? QuoteRally(Character hero)
    {
        ArgumentNullException.ThrowIfNull(hero);
        int town = hero.Region;
        if ((uint)town >= (uint)_regions.Length || _sea[town] || hero.Follows >= 0
            || CharacterById(hero.Id) != hero || (!IsHero(hero.Id) && Tick != 0)
            || DailyObstacle(hero) != null || LocationOf(hero) != town
            || CityAt(town) is not { Peril: < 2 } || WarIn(town) || RallyAt(town)?.Offer.Day == Day
            || _localPatrols.ContainsKey(town) || _regions[town].Recruits < MinGuards || RallyStaple(town) < 0)
            return null;

        int owner = _regions[town].Owner;
        if (owner < 0 || (ServiceOf(hero) is >= 0 and var side && AtWar(side, owner))) return null;

        // The local watch meets an incoming cart on its own stretch of road.
        // Its commander keeps their post and never becomes a travelling rider.
        bool local = hero.Post is CharacterPost.Ruler or CharacterPost.Governor;
        if (local && (hero.Faction != owner || LifeStateObstacle(hero) != null
            || _regions[town].CapturingFaction >= 0
            || (hero.Post == CharacterPost.Ruler ? RulerOf(owner) != hero : hero.Governs != town)))
            return null;

        int chosen = -1;
        (int Priority, int Ticks, int Way) best = default;
        foreach (int index in WaysOf(town))
        {
            if (index < 0) continue;
            Way way = _ways[index];
            int to = way.Other(town);
            if (_sea[to] || WildOf(way).Sea) continue;
            int ticks;
            if (local)
            {
                if (!Adjacent(town, to) || WartimeTradeBlocked(town, to) || !LetterStopOpen(to)) continue;
                ticks = RideTicksAt(to, town, Tick);
                if (!CanCompleteSeasonalCrossing(to, town, Tick, ticks)
                    || WildOf(way).Tidal && (IsHighTide(Tick) || FloodOvertakes(way, Tick, Tick + ticks))) continue;
            }
            else
            {
                if (TravelObstacle(hero, to) != null) continue;
                ticks = RideTicks(hero, town, to);
            }
            var rank = (way.Camp > 0 ? 0 : 1, ticks, index);
            if (chosen >= 0 && rank.CompareTo(best) >= 0) continue;
            chosen = index;
            best = rank;
        }

        return chosen < 0 ? null : new RallyOffer(hero.Id, town, _ways[chosen].Other(town), chosen,
            Day, Math.Min(MaxGuards, _regions[town].Recruits));
    }

    private int RallyStaple(int town) => ReliefStaple(town) is >= 0 and var staple ? staple
        : Array.FindIndex(_commodityDefs, c => c.Kind == CommodityKind.Staple);

    private void ResolveRally(ResolveRallyCommand command)
    {
        RallyOffer offer = command.Offer;
        if (HeroOf(command.PlayerId) != offer.Hero || !IsHero(offer.Hero)
            || CharacterById(offer.Hero) is not { } hero || command.Losses < 0 || command.Losses > offer.Guards
            || command.CartDamage is < 0 or > BattleWorld.MaxCartDamage || QuoteRally(hero) != offer)
            return;

        // The field runs while the campaign is paused. Survivors return to the same recruiting pool.
        int grain = command.Won ? offer.Delivery(command.CartDamage) : 0;
        ApplyRally(new RallyReport(offer, command.Won, command.Losses, grain), hero);
    }

    private void ApplyRally(RallyReport report, Character hero)
    {
        var offer = report.Offer;
        _rallies[offer.Town] = report;
        _regions[offer.Town].Recruits -= report.Losses;
        Way way = _ways[offer.Way];
        // A small field leaves one search's worth of traces, even where sentries prevent a new camp.
        if (report.Losses > 0 || !report.Won) way.Remains = Math.Max(way.Remains, 250);
        if (report.Won)
        {
            City market = CityAt(offer.Town)!;
            bool fed = FoodStatus(market, blocked: 0).HasRoomToFeedReturnees;
            market.Stock[RallyStaple(offer.Town)] += report.Grain * 1000L;
            _cityDirty = true;
            if (!report.Local && !fed && FoodStatus(market, blocked: 0) is { HasRoomToFeedReturnees: true } supply)
                RememberMarketRelief(market, hero, supply.Coverage);

            if (way.Camp <= 0) return;
            PostBanditClearance(offer.Way, hero.Id);
            ReturnReward(way);
            way.Camp = 0;
            way.Loot = 0;
            _events.Add(new CampaignEvent(Tick, CampaignEventKind.BanditsGone, way.A, -1, -1, -1,
                hero.Id, Value: offer.Way, Amount: 1));
        }
        else if (_banditKind >= 0)
        {
            // Driven off the road, the guards leave a real camp for the next traveller to face.
            if (way.Camp == 0)
            {
                if (way.Paved || way.Toll > 0 || IsTrodden(way)) return;
                _banditClearances.Remove(offer.Way);
                _banditRoadNotices.Remove((offer.Way, way.A));
                _banditRoadNotices.Remove((offer.Way, way.B));
                way.Gang = offer.Way % Math.Max(1, _passerDefs[_banditKind].Gangs.Count);
                way.Loot = 0;
                _events.Add(new CampaignEvent(Tick, CampaignEventKind.BanditsCamped, way.A, -1, -1, -1,
                    Value: offer.Way, Amount: way.Gang));
            }
            way.Camp = Math.Min(MaxCamp, Math.Max(3, way.Camp + 1));
            way.LastRobbed = Day;
        }
    }

    // An untouched world keeps its original snapshot and hash. The latest result replaces a town's older one.
    private const uint RallyTag = 0x31594C52; // RLY1
    private const uint DamagedRallyTag = 0x32594C52; // RLY2

    internal bool HasDamagedRally() => _rallies.Count != 0 &&
        _rallies.Values.Any(report => report.Won && report.Grain < report.Offer.Delivery(0));

    private SimWriter? RallyBlock(out uint tag)
    {
        tag = HasDamagedRally() ? DamagedRallyTag : RallyTag;
        if (_rallies.Count == 0) return null;
        var writer = new SimWriter();
        foreach (var report in _rallies.Values)
        {
            var o = report.Offer;
            writer.WriteInt32(o.Hero);
            writer.WriteInt32(o.Town);
            writer.WriteInt32(o.To);
            writer.WriteInt32(o.Way);
            writer.WriteInt32(o.Day);
            writer.WriteInt32(o.Guards);
            // A victory always saves at least one sack, so zero still denotes a defeat.
            if (tag == DamagedRallyTag) writer.WriteByte((byte)report.Grain);
            else writer.WriteBool(report.Won);
            writer.WriteInt32(report.Losses);
        }
        return writer;
    }

    private void LoadRallies(SimReader reader)
    {
        _rallies.Clear();
        bool measured = reader.TryReadTag(DamagedRallyTag);
        if (!measured && !reader.TryReadTag(RallyTag)) return;
        const int size = 7 * sizeof(int) + 1;
        byte[] block = reader.ReadBytes();
        if (block.Length == 0 || block.Length % size != 0 || block.Length / size > _regions.Length)
            throw new InvalidDataException("Invalid grain cart reports.");

        var r = new SimReader(block);
        int previous = -1;
        while (!r.EndOfData)
        {
            var o = new RallyOffer(r.ReadInt32(), r.ReadInt32(), r.ReadInt32(), r.ReadInt32(), r.ReadInt32(), r.ReadInt32());
            byte result = r.ReadByte();
            int losses = r.ReadInt32();
            if (o.Town <= previous || (uint)o.Town >= (uint)_regions.Length || (uint)o.To >= (uint)_regions.Length
                || CharacterById(o.Hero) == null || CityAt(o.Town) == null || _sea[o.Town] || _sea[o.To]
                || o.Way < 0 || WayBetween(o.Town, o.To) != o.Way || WildOf(_ways[o.Way]).Sea
                || o.Day < 0 || o.Day > Day || o.Guards is < MinGuards or > MaxGuards
                || losses < 0 || losses > o.Guards || !measured && result > 1)
                throw new InvalidDataException("Invalid grain cart report.");
            int grain = measured || result == 0 ? result : o.Delivery(0);
            if (grain != 0 && (grain < o.Delivery(BattleWorld.MaxCartDamage) || grain > o.Delivery(0)))
                throw new InvalidDataException("Invalid grain cart load.");
            _rallies.Add(o.Town, new RallyReport(o, result != 0, losses, grain));
            previous = o.Town;
        }
        if (measured && !HasDamagedRally())
            throw new InvalidDataException("Missing damaged grain cart.");
    }
}
