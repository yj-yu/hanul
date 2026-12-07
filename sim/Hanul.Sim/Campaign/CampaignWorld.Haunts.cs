using Hanul.Sim.Campaign.People;
using Hanul.Sim.Content;
using Hanul.Sim.Hashing;
using Hanul.Sim.Numerics;
using Hanul.Sim.Serialization;

namespace Hanul.Sim.Campaign;

/// <summary>What a battlefield keeps of its dead: the restless spirits (0 to 100) and the days its memorial flowers still bloom.</summary>
public sealed record Haunt(int Region, int Spirits, int Bloom);

/// <summary>
/// 원혼과 꽃밭: every decisive battle leaves restless spirits on its field (more for a bigger beaten army, capped at
/// <see cref="MaxSpirits"/>), and they fade slowly. While a field is haunted (at least <see cref="HauntedAt"/>) an army
/// resting there loses a point of morale each day. A hero may hold a memorial rite there: the spirits are laid to rest
/// and flowers cover the field for the rite's days, during which an army resting there gains a point of morale a day.
/// Morale stays inside 0..100. Blood spilt again tramples the flowers. Places where wars were fought keep their
/// history, and laying the dead to rest turns a cursed field into a place to rally.
/// </summary>
public sealed partial class CampaignWorld
{
    /// <summary>Spirits every decisive battle leaves, before the size of the beaten army.</summary>
    public const int SpiritsPerBattle = 12;

    /// <summary>Spirits for each squad the beaten army still had (at most ten count).</summary>
    public const int SpiritsPerSquad = 2;

    /// <summary>Most spirits a field holds.</summary>
    public const int MaxSpirits = 100;

    /// <summary>Spirits at which a field is haunted.</summary>
    public const int HauntedAt = 40;

    /// <summary>Days for the spirits to fade by one.</summary>
    public const int SpiritFadeEvery = 5;

    private readonly List<Haunt> _haunts = new();
    private RiteDef[]? _riteDefs;

    /// <summary>The memorial rites, in content id order.</summary>
    public IReadOnlyList<RiteDef> RiteDefs => _riteDefs ??= Content.Rites.ToArray();

    /// <summary>Every field that keeps spirits or flowers, by region.</summary>
    public IReadOnlyList<Haunt> Haunts => _haunts;

    /// <summary>What the field at <paramref name="region"/> keeps, or null.</summary>
    public Haunt? HauntOf(int region)
    {
        for (int i = 0; i < _haunts.Count; i++)
        {
            if (_haunts[i].Region == region)
            {
                return _haunts[i];
            }
        }

        return null;
    }

    /// <summary>True when restless spirits haunt the field.</summary>
    public bool IsHaunted(int region) => HauntOf(region) is { Spirits: >= HauntedAt, Bloom: 0 };

    /// <summary>True when memorial flowers bloom on the field.</summary>
    public bool IsBlooming(int region) => HauntOf(region) is { Bloom: > 0 };

    /// <summary>The rites the land at <paramref name="region"/> keeps (indices into <see cref="RiteDefs"/>).</summary>
    public IReadOnlyList<int> RitesAt(int region)
    {
        var found = new List<int>();
        if (region < 0 || region >= _regionData.Length)
        {
            return found;
        }

        ContentId culture = _regionData[region].Culture;
        for (int i = 0; i < RiteDefs.Count; i++)
        {
            if (RiteDefs[i].Cultures.Count == 0 || RiteDefs[i].Cultures.Contains(culture))
            {
                found.Add(i);
            }
        }

        return found;
    }

    /// <summary>Silver rite <paramref name="rite"/> costs on the field at <paramref name="region"/>.</summary>
    public int RiteCost(int region, int rite) => RiteDefs[rite].Cost + (HauntOf(region)?.Spirits ?? 0);

    /// <summary>Why the hero cannot hold rite <paramref name="rite"/> here ("dead", "place", "rite", "calm", "silver"), or null.</summary>
    public string? RiteObstacle(Character hero, int rite)
    {
        ArgumentNullException.ThrowIfNull(hero);
        if (!hero.IsAlive || hero.Post is CharacterPost.Prisoner or CharacterPost.Child)
        {
            return "dead";
        }

        int region = LocationOf(hero);
        if (region < 0 || region >= _regions.Length || IsSea(region) || hero.TravelTo >= 0
            || ArmyLedBy(hero.Id) is { State: ArmyState.InBattle or ArmyState.Marching })
        {
            return "place";
        }

        if (rite < 0 || rite >= RiteDefs.Count || !RitesAt(region).Contains(rite))
        {
            return "rite";
        }

        if (!IsHaunted(region))
        {
            return "calm";
        }

        return hero.Silver < RiteCost(region, rite) ? "silver" : null;
    }

    /// <summary>A decisive battle leaves spirits on its field and tramples any flowers there.</summary>
    internal void HauntAfterBattle(Army loser, int region)
    {
        if (region < 0 || region >= _regions.Length)
        {
            return;
        }

        Haunt before = HauntOf(region) ?? new Haunt(region, 0, 0);
        int spirits = Math.Min(MaxSpirits, before.Spirits + SpiritsPerBattle + (SpiritsPerSquad * Math.Min(10, loser.Squads.Count)));
        SetHaunt(new Haunt(region, spirits, 0));
        if (before.Spirits < HauntedAt && spirits >= HauntedAt)
        {
            _events.Add(new CampaignEvent(Tick, CampaignEventKind.FieldHaunted, region, -1, -1, _regions[region].Owner, Amount: spirits));
        }
    }

    /// <summary>Once a day: flowers wither, spirits fade, and armies resting on a haunted or blooming field feel it.</summary>
    internal void HauntsDaily()
    {
        bool fade = Day % SpiritFadeEvery == 0;
        for (int i = _haunts.Count - 1; i >= 0; i--)
        {
            Haunt haunt = _haunts[i];
            haunt = haunt with { Bloom = Math.Max(0, haunt.Bloom - 1), Spirits = fade ? Math.Max(0, haunt.Spirits - 1) : haunt.Spirits };
            if (haunt.Spirits == 0 && haunt.Bloom == 0)
            {
                _haunts.RemoveAt(i);
            }
            else
            {
                _haunts[i] = haunt;
            }
        }

        if (_haunts.Count == 0)
        {
            return;
        }

        for (int a = 0; a < _armies.Count; a++)
        {
            Army army = _armies[a];
            if (!army.IsAlive || army.State != ArmyState.Idle || army.Node < 0)
            {
                continue;
            }

            if (IsHaunted(army.Node))
            {
                army.Morale = Fix64.Max(Fix64.Zero, army.Morale - Fix64.One);
            }
            else if (IsBlooming(army.Node))
            {
                army.Morale = Fix64.Min(Fix64.FromInt(MaxMorale), army.Morale + Fix64.One);
            }
        }
    }

    private void MournFieldCommanded(MournFieldCommand command)
    {
        Character? hero = CharacterById(HeroOf(command.PlayerId));
        if (hero is not null && RiteObstacle(hero, command.Rite) is null
            && (command.ExpectedRegion < 0 || LocationOf(hero) == command.ExpectedRegion)
            && (!command.OwnArmyOnly || CanHonorOwnArmy(hero)))
        {
            LayDeadToRest(hero, command.Rite, command.OwnArmyOnly);
        }
    }

    /// <summary>The hero lays the field's dead to rest (call only when <see cref="RiteObstacle"/> is null).</summary>
    internal void LayDeadToRest(Character hero, int rite, bool ownArmyOnly = false)
    {
        int region = LocationOf(hero);
        int cost = RiteCost(region, rite);
        int spirits = HauntOf(region)!.Spirits;
        hero.Silver -= cost;
        hero.Fame += 2;
        AddStress(hero, -3);
        SetHaunt(new Haunt(region, 0, RiteDefs[rite].Bloom));
        Army? honoredArmy = ownArmyOnly ? ArmyLedBy(hero.Id) : null;
        if (honoredArmy is { } army)
            army.Morale = Fix64.Min(Fix64.FromInt(MaxMorale), army.Morale + Fix64.FromInt(OwnArmyMemorialMorale));
        else if (!ownArmyOnly)
        {
            AddRepute(hero, region, SharedMemorialRepute);
            StartRumour(RumourKind.SharedMemorial, hero.Id, -1, region, -1, reach: SharedMemorialReputeReach);
        }

        MemorialWitness[] witnesses = MemorialWitnesses(hero, ownArmyOnly).ToArray();
        RememberMemorialBetweenHouses(hero, region, witnesses);
        foreach (MemorialWitness witness in witnesses)
        {
            var kind = witness.Included ? MemoryKind.HonoredMyFallen : MemoryKind.PassedOverMyFallen;
            SoulOf(witness.Person)!.Remember(new Memory(Day, kind, hero.Id, region, witness.Fallen));
        }
        _events.Add(new CampaignEvent(Tick, CampaignEventKind.RiteHeld, region, honoredArmy?.Id ?? -1, spirits, _regions[region].Owner, hero.Id, Value: rite, Amount: cost));
    }

    private void SetHaunt(Haunt haunt)
    {
        int at = _haunts.FindIndex(h => h.Region == haunt.Region);
        if (at >= 0)
        {
            _haunts[at] = haunt;
            return;
        }

        _haunts.Add(haunt);
        _haunts.Sort((a, b) => a.Region.CompareTo(b.Region));
    }

    // ---------------------------------------------------------------- hash, save, load

    private void WriteHauntHash(StateHasher hasher)
    {
        hasher.Add(_haunts.Count);
        for (int i = 0; i < _haunts.Count; i++)
        {
            hasher.Add(_haunts[i].Region);
            hasher.Add(_haunts[i].Spirits);
            hasher.Add(_haunts[i].Bloom);
        }
    }

    private void SaveHaunts(SimWriter writer)
    {
        writer.WriteInt32(_haunts.Count);
        for (int i = 0; i < _haunts.Count; i++)
        {
            writer.WriteInt32(_haunts[i].Region);
            writer.WriteInt32(_haunts[i].Spirits);
            writer.WriteInt32(_haunts[i].Bloom);
        }
    }

    private void LoadHaunts(SimReader reader)
    {
        _haunts.Clear();
        int count = reader.ReadInt32();
        for (int i = 0; i < count; i++)
        {
            int region = reader.ReadInt32();
            int spirits = reader.ReadInt32();
            int bloom = reader.ReadInt32();
            _haunts.Add(new Haunt(region, spirits, bloom));
        }
    }
}
