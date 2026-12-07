using Hanul.Sim.Campaign.People;
using Hanul.Sim.Content;
using Hanul.Sim.Core;
using Hanul.Sim.Hashing;
using Hanul.Sim.Numerics;
using Hanul.Sim.Serialization;

namespace Hanul.Sim.Campaign;

/// <summary>The spoils an army took in its last won battle, waiting to be shared out, and the day they were taken.</summary>
public sealed record SpoilsPool(int Army, int Silver, int Day);

/// <summary>The actual shares and capped army effects of a custom, based on the current pool and condition.</summary>
public readonly record struct SpoilsShareQuote(SpoilsPool Pool, int Revel, int Kept, Fix64 MoraleBefore, Fix64 MoraleAfter,
    Fix64 FatigueBefore, Fix64 FatigueAfter)
{
    public int SoldiersShare => Pool.Silver - Kept;
}

/// <summary>An offer to buy market grain from an army's unshared spoils.</summary>
public readonly record struct SpoilsRationOffer(int Army, int Market, int Commodity, int Silver, int SpoilsBefore,
    long Grain, Fix64 Rations);

public sealed record BuySpoilsRationsCommand : SimCommand
{
    public required SpoilsRationOffer Offer { get; init; }
    public int TargetDays { get; init; } = 2;
}

/// <summary>
/// 승전 잔치와 전리품: an army led by a general that wins a battle takes spoils (more from a bigger beaten foe, capped);
/// for <see cref="SpoilsDays"/> days the played hero leading it may share them out by a custom (a feast, an even share,
/// keeping the lion's share ...). The custom sets how much silver the general keeps and how much heart it puts into
/// the soldiers (a greedy share makes them grumble), always inside the 0..100 bounds of morale and fatigue. Unshared
/// spoils go stale and are lost, so every won battle asks the hero to choose between silver and the army's heart.
/// </summary>
public sealed partial class CampaignWorld
{
    /// <summary>Days the spoils wait to be shared before they are lost.</summary>
    public const int SpoilsDays = 8;

    /// <summary>Spoils every won battle brings before the size of the beaten foe.</summary>
    public const int SpoilsBase = 40;

    /// <summary>Spoils for each squad the beaten foe still had (at most ten squads count).</summary>
    public const int SpoilsPerSquad = 8;

    /// <summary>Most spoils an army can hold unshared.</summary>
    public const int SpoilsCap = 200;

    private readonly List<SpoilsPool> _spoils = new();
    private RevelDef[]? _revelDefs;

    /// <summary>The ways to share out spoils, in content id order.</summary>
    public IReadOnlyList<RevelDef> RevelDefs => _revelDefs ??= Content.Revels.ToArray();

    /// <summary>Every army's unshared spoils, by army id.</summary>
    public IReadOnlyList<SpoilsPool> Spoils => _spoils;

    /// <summary>The army's unshared spoils that have not gone stale, or null.</summary>
    public SpoilsPool? SpoilsOf(int army)
    {
        for (int i = 0; i < _spoils.Count; i++)
        {
            if (_spoils[i].Army == army)
            {
                return Day - _spoils[i].Day <= SpoilsDays ? _spoils[i] : null;
            }
        }

        return null;
    }

    /// <summary>The customs the army keeps (indices into <see cref="RevelDefs"/>).</summary>
    public IReadOnlyList<int> RevelsFor(Army army)
    {
        ArgumentNullException.ThrowIfNull(army);
        var found = new List<int>();
        for (int i = 0; i < RevelDefs.Count; i++)
        {
            if (RevelDefs[i].Cultures.Count == 0 || RevelDefs[i].Cultures.Contains(army.Culture))
            {
                found.Add(i);
            }
        }

        return found;
    }

    /// <summary>Silver the general keeps when sharing <paramref name="silver"/> spoils by custom <paramref name="revel"/>.</summary>
    public int SpoilsKept(int silver, int revel) => silver * RevelDefs[revel].Keep / 100;

    /// <summary>Why the hero cannot share spoils by custom <paramref name="revel"/> now ("dead", "army", "battle", "spoils", "custom"), or null.</summary>
    public string? ShareSpoilsObstacle(Character hero, int revel)
    {
        ArgumentNullException.ThrowIfNull(hero);
        if (!hero.IsAlive || hero.Post is CharacterPost.Prisoner or CharacterPost.Child)
        {
            return "dead";
        }

        if (ArmyLedBy(hero.Id) is not { } army)
        {
            return "army";
        }

        if (army.State == ArmyState.InBattle)
        {
            return "battle";
        }

        if (SpoilsOf(army.Id) is null)
        {
            return "spoils";
        }

        return revel < 0 || revel >= RevelDefs.Count || !RevelsFor(army).Contains(revel) ? "custom" : null;
    }

    public SpoilsShareQuote? QuoteSpoilsShare(Character hero, int revel) =>
        ShareSpoilsObstacle(hero, revel) is null ? SpoilsShareFor(ArmyLedBy(hero.Id)!, revel) : null;

    private SpoilsShareQuote SpoilsShareFor(Army army, int revel)
    {
        RevelDef custom = RevelDefs[revel];
        SpoilsPool pool = SpoilsOf(army.Id)!;
        return new SpoilsShareQuote(pool, revel, SpoilsKept(pool.Silver, revel), army.Morale,
            Fix64.Clamp(army.Morale + Fix64.FromInt(custom.Morale), Fix64.Zero, Fix64.FromInt(MaxMorale)), army.Fatigue,
            Fix64.Max(Fix64.Zero, army.Fatigue - Fix64.FromInt(custom.Fatigue)));
    }

    /// <summary>A won battle fills the winner's pool of spoils (stale and dead pools are dropped first).</summary>
    internal void SpoilsAfterBattle(Army winner, Army loser, int region)
    {
        if (winner.General < 0 || !winner.IsAlive)
        {
            return;
        }

        for (int i = _spoils.Count - 1; i >= 0; i--)
        {
            if (Day - _spoils[i].Day > SpoilsDays || ArmyById(_spoils[i].Army) is not { IsAlive: true })
            {
                _spoils.RemoveAt(i);
            }
        }

        int taken = SpoilsBase + (SpoilsPerSquad * Math.Min(10, loser.Squads.Count));
        int at = _spoils.FindIndex(s => s.Army == winner.Id);
        int held = at >= 0 ? _spoils[at].Silver : 0;
        var pool = new SpoilsPool(winner.Id, Math.Min(SpoilsCap, held + taken), Day);
        if (at >= 0)
        {
            _spoils[at] = pool;
        }
        else
        {
            _spoils.Add(pool);
            _spoils.Sort((a, b) => a.Army.CompareTo(b.Army));
        }

        _events.Add(new CampaignEvent(Tick, CampaignEventKind.SpoilsTaken, region, winner.Id, loser.Id, winner.Faction, winner.General, Amount: pool.Silver - held));
    }

    /// <summary>Top up to one or two days of rations using only grain above the market’s own demand.</summary>
    public SpoilsRationOffer? SpoilsRationsOf(Character hero, Army army, int targetDays = 2) =>
        targetDays is 1 or 2 && IsHero(hero.Id) && army.Faction >= 0 ? SpoilsRationsFor(hero, army, targetDays) : null;

    private SpoilsRationOffer? SpoilsRationsFor(Character commander, Army army, int targetDays = 2)
    {
        const int punPerSilverTimesGrainScale = 100_000;
        Fix64 target = Fix64.FromInt(targetDays);
        if (!commander.IsAlive || commander.Post is CharacterPost.Prisoner or CharacterPost.Child
            || army.General != commander.Id || army.Outlaw
            || army is not { IsAlive: true, State: ArmyState.Idle, Node: >= 0, Pursuing: < 0 }
            || army.Food >= target || IsSea(army.Node) || _cityRules is null
            || SpoilsOf(army.Id) is not { Silver: > 0 } pool)
        {
            return null;
        }

        int owner = _regions[army.Node].Owner;
        City? market = owner >= 0 && !HostileToLand(army, owner) && CityAt(army.Node) is { Peril: < 2 } local
            ? local : SupplyDepotAt(army, army.Node);
        if (market is null || HostileArmyAt(market.Region, army) || MarketFoodAt(market.Region).InCrisis)
            return null;

        long dailyGrain = (long)army.Strength * SoldierGrain;
        Fix64 room = target - army.Food;
        long needed = (long)(((Int128)room.Raw * dailyGrain + Fix64.OneRaw - 1) / Fix64.OneRaw);
        SpoilsRationOffer? best = null;
        foreach (int commodity in _cityRules.KindMembers[(int)CommodityKind.Staple])
        {
            int price = PriceOf(market, commodity);
            long affordable = (long)pool.Silver * punPerSilverTimesGrainScale / price;
            long grain = Math.Min(Math.Min(needed, affordable), market.Stock[commodity] - market.Desired[commodity]);
            if (grain <= 0)
                continue;

            Fix64 rations = Fix64.Min(room, Fix64.FromFraction(grain, dailyGrain));
            if (rations < Fix64.FromFraction(1, 100))
                continue;

            int silver = (int)((grain * price + punPerSilverTimesGrainScale - 1) / punPerSilverTimesGrainScale);
            if (best is not { } previous || grain > previous.Grain || (grain == previous.Grain && silver < previous.Silver))
                best = new SpoilsRationOffer(army.Id, market.Region, commodity, silver, pool.Silver, grain, rations);
        }

        return best;
    }

    private void BuySpoilsRations(BuySpoilsRationsCommand command)
    {
        SpoilsRationOffer offer = command.Offer;
        if (CharacterById(HeroOf(command.PlayerId)) is not { } hero || ArmyById(offer.Army) is not { } army
            || SpoilsRationsOf(hero, army, command.TargetDays) != offer)
        {
            return;
        }

        ApplySpoilsRations(hero, army, offer);
    }

    private void ApplySpoilsRations(Character commander, Army army, SpoilsRationOffer offer)
    {
        int index = _spoils.FindIndex(pool => pool.Army == army.Id);
        if (offer.Silver == offer.SpoilsBefore)
            _spoils.RemoveAt(index);
        else
            _spoils[index] = _spoils[index] with { Silver = offer.SpoilsBefore - offer.Silver };

        City market = CityAt(offer.Market)!;
        market.Stock[offer.Commodity] -= offer.Grain;
        market.Coffer += offer.Silver * 100L;
        army.Food += offer.Rations;
        _cityDirty = true;
        _events.Add(new CampaignEvent(Tick, CampaignEventKind.ArmyRationsBoughtWithSpoils, offer.Market, army.Id, -1,
            army.Faction, commander.Id, Amount: offer.Silver));
    }

    private void ShareSpoilsCommanded(ShareSpoilsCommand command)
    {
        Character? hero = CharacterById(HeroOf(command.PlayerId));
        if (hero is not null && QuoteSpoilsShare(hero, command.Revel) is { } current
            && (command.Expected is null || command.Expected == current))
        {
            ApplySpoilsShare(hero, current);
        }
    }

    /// <summary>The hero shares the army's spoils by the custom (call only when <see cref="ShareSpoilsObstacle"/> is null).</summary>
    internal void ShareSpoils(Character hero, int revel) => ApplySpoilsShare(hero, SpoilsShareFor(ArmyLedBy(hero.Id)!, revel));

    private void ApplySpoilsShare(Character hero, SpoilsShareQuote quote)
    {
        Army army = ArmyById(quote.Pool.Army)!;
        hero.Silver += quote.Kept;
        army.Morale = quote.MoraleAfter;
        army.Fatigue = quote.FatigueAfter;
        AddStress(hero, RevelDefs[quote.Revel].Keep >= 50 ? 1 : -2);
        int place = RegionOf(army);
        foreach (SpoilsReaction reaction in SpoilsReactions(quote))
            SoulOf(reaction.Witness)!.Remember(new Memory(Day, reaction.Kind, hero.Id, place, reaction.Regard));

        _spoils.Remove(quote.Pool);
        _events.Add(new CampaignEvent(Tick, CampaignEventKind.SpoilsShared, place, army.Id, quote.Kept, army.Faction, hero.Id,
            Value: quote.Revel, Amount: (quote.MoraleAfter - quote.MoraleBefore).FloorToInt()));
    }

    // ---------------------------------------------------------------- hash, save, load

    private void WriteSpoilsHash(StateHasher hasher)
    {
        hasher.Add(_spoils.Count);
        for (int i = 0; i < _spoils.Count; i++)
        {
            hasher.Add(_spoils[i].Army);
            hasher.Add(_spoils[i].Silver);
            hasher.Add(_spoils[i].Day);
        }
    }

    private void SaveSpoils(SimWriter writer)
    {
        writer.WriteInt32(_spoils.Count);
        for (int i = 0; i < _spoils.Count; i++)
        {
            writer.WriteInt32(_spoils[i].Army);
            writer.WriteInt32(_spoils[i].Silver);
            writer.WriteInt32(_spoils[i].Day);
        }
    }

    private void LoadSpoils(SimReader reader)
    {
        _spoils.Clear();
        int count = reader.ReadInt32();
        for (int i = 0; i < count; i++)
        {
            int army = reader.ReadInt32();
            int silver = reader.ReadInt32();
            int day = reader.ReadInt32();
            _spoils.Add(new SpoilsPool(army, silver, day));
        }
    }
}
