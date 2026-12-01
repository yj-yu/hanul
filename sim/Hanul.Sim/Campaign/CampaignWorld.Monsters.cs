using Hanul.Sim.Campaign.People;
using Hanul.Sim.Content;
using Hanul.Sim.Hashing;
using Hanul.Sim.Serialization;

namespace Hanul.Sim.Campaign;

/// <summary>A beast settled in a region: its kind, where it lairs, the wounds hunters gave it and when it came.</summary>
public sealed class Monster
{
    public required int Id { get; init; }

    public required ContentId Kind { get; init; }

    public required int Region { get; init; }

    /// <summary>Hunts it drove off; each one takes <see cref="CampaignWorld.MonsterWoundMight"/> off its might.</summary>
    public int Wounds { get; set; }

    public required int SpawnDay { get; init; }
}

/// <summary>
/// 괴수 토벌: every so often a beast settles in a wild region of its ground with no army in it and eats the region's
/// granary each day. An army of enough men marching through kills it; a played hero standing there can hunt it with
/// their companions (H at the map) for the lord's bounty, renown and, for some beasts, a trophy. A hunt that fails
/// costs the hero their calm but leaves the beast wounded. Beasts that nobody kills move on after their days.
/// Where and what settles is fixed by the day, not drawn, so beasts shift no other dice; only a hunt rolls.
/// </summary>
public sealed partial class CampaignWorld
{
    public const int FirstMonsterDay = 18;

    /// <summary>Days between one beast settling and the next.</summary>
    public const int MonsterInterval = 30;

    /// <summary>Might taken off a beast by each hunt it drove off.</summary>
    public const int MonsterWoundMight = 8;

    /// <summary>Might each companion at the hunter's side adds.</summary>
    public const int CompanionHuntMight = 6;

    /// <summary>The widest a hunt's luck runs, added to the hunter's might.</summary>
    public const int HuntLuck = 40;

    private const int BaitHuntMight = 9;

    /// <summary>Stress a failed hunt costs.</summary>
    public const int HuntFailStress = 12;

    private readonly List<Monster> _monsters = new();
    private int _nextMonsterId;
    private MonsterDef[]? _monsterDefs;

    /// <summary>The kinds of beast in id order; event Values index into this list.</summary>
    public IReadOnlyList<MonsterDef> MonsterDefs => _monsterDefs ??= Content.Monsters.ToArray();

    /// <summary>Beasts at large, in id order.</summary>
    public IReadOnlyList<Monster> Monsters => _monsters;

    /// <summary>Most beasts at large at once.</summary>
    public int MaxMonsters => Math.Max(2, _regionData.Length / 20);

    public MonsterDef DefOf(Monster monster) => _content.Monsters.First(d => d.Id == monster.Kind);

    /// <summary>The beast lairing in the region, or null.</summary>
    public Monster? MonsterIn(int region)
    {
        for (int i = 0; i < _monsters.Count; i++)
        {
            if (_monsters[i].Region == region)
            {
                return _monsters[i];
            }
        }

        return null;
    }

    /// <summary>True when the item is some beast's trophy: those are only won by killing it, never looted or inherited.</summary>
    public bool IsTrophy(ContentId item)
    {
        for (int i = 0; i < MonsterDefs.Count; i++)
        {
            if (MonsterDefs[i].Trophy == item)
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>How hard the beast is to kill now, after the wounds hunters gave it.</summary>
    public int MightOf(Monster monster) => Math.Max(1, DefOf(monster).Might - (monster.Wounds * MonsterWoundMight));

    /// <summary>What the hunter brings to a hunt before luck: valour, and help from each companion riding with them.</summary>
    public int HuntMightOf(Character hunter)
    {
        var companions = new List<Character>();
        int count = CompanionsOf(hunter.Id, companions);
        return EffectiveAbility(hunter, Ability.Valour) + (count * CompanionHuntMight);
    }

    /// <summary>The exact number of winning hunt rolls, out of HuntLuck + 1.</summary>
    public int WinningHuntRolls(Character hunter, Monster monster, bool bait = false) =>
        Math.Clamp(HuntLuck + 1 + HuntMightOf(hunter) + (bait ? BaitHuntMight : 0) - MightOf(monster), 0, HuntLuck + 1);

    public int HuntBounty(Monster monster)
    {
        int owner = _regions[monster.Region].Owner;
        int bounty = DefOf(monster).Bounty;
        return owner >= 0 ? Math.Min(bounty, Math.Max(0, _factions[owner].Silver)) : bounty / 2;
    }

    public string? LairHuntObstacle(Character hero, Monster monster, bool bait)
    {
        if (!hero.IsAlive || hero.TravelTo >= 0 || hero.HeldBy >= 0 || IsJailed(hero))
        {
            return "state";
        }

        if (MonsterIn(LocationOf(hero)) != monster)
        {
            return "none";
        }

        return bait && DailyOf(hero.Id) is not { Rations: > 0 } ? "ration" : null;
    }

    /// <summary>Why the hero cannot hunt now, or null: "dead", "none" (no beast where they stand).</summary>
    public string? HuntObstacle(Character hero)
    {
        if (!hero.IsAlive)
        {
            return "dead";
        }

        return MonsterIn(LocationOf(hero)) is null ? "none" : null;
    }

    /// <summary>Places a beast of the kind in the region now (tests and the daily settling use it).</summary>
    internal Monster Settle(int kindIndex, int region)
    {
        var monster = new Monster { Id = _nextMonsterId++, Kind = MonsterDefs[kindIndex].Id, Region = region, SpawnDay = Day };
        _monsters.Add(monster);
        _events.Add(new CampaignEvent(Tick, CampaignEventKind.MonsterAppeared, region, -1, -1, _regions[region].Owner, Value: kindIndex, Amount: monster.Id));
        return monster;
    }

    private int KindIndexOf(Monster monster)
    {
        for (int i = 0; i < MonsterDefs.Count; i++)
        {
            if (MonsterDefs[i].Id == monster.Kind)
            {
                return i;
            }
        }

        return -1;
    }

    private void MonstersDaily(int day)
    {
        if (MonsterDefs.Count == 0)
        {
            return;
        }

        if (day >= FirstMonsterDay && (day - FirstMonsterDay) % MonsterInterval == 0 && _monsters.Count < MaxMonsters)
        {
            int kind = ((day - FirstMonsterDay) / MonsterInterval) % MonsterDefs.Count;
            int region = LairFor(MonsterDefs[kind], day);
            if (region >= 0)
            {
                Settle(kind, region);
            }
        }

        for (int i = _monsters.Count - 1; i >= 0; i--)
        {
            Monster monster = _monsters[i];
            MonsterDef def = DefOf(monster);
            RegionState state = _regions[monster.Region];
            state.Food = Math.Max(0, state.Food - def.Ravage);
            if (ArmyThatKills(monster) is { } army)
            {
                Character? general = CharacterById(army.General);
                if (general is not null)
                {
                    general.Fame += def.Fame / 2;
                }

                _monsters.RemoveAt(i);
                _events.Add(new CampaignEvent(Tick, CampaignEventKind.MonsterSlain, monster.Region, army.Id, 0, army.Faction, general?.Id ?? -1, Value: KindIndexOf(monster), Amount: monster.Id));
            }
            else if (day - monster.SpawnDay >= def.Days)
            {
                _monsters.RemoveAt(i);
                _events.Add(new CampaignEvent(Tick, CampaignEventKind.MonsterLeft, monster.Region, -1, -1, state.Owner, Value: KindIndexOf(monster), Amount: monster.Id));
            }
        }
    }

    /// <summary>A land region of the beast's ground with no beast and no army in it, searched from a point the day fixes; -1 when none fits.</summary>
    private int LairFor(MonsterDef def, int day)
    {
        int count = _regionData.Length;
        int start = ((day * 37) + 11) % count;
        for (int k = 0; k < count; k++)
        {
            int r = (start + k) % count;
            Region data = _regionData[r];
            if (data.IsSea || MonsterIn(r) is not null || (def.Terrains.Count > 0 && !def.Terrains.Contains(data.Terrain.ToString().ToLowerInvariant())))
            {
                continue;
            }

            bool occupied = false;
            for (int a = 0; a < _armies.Count && !occupied; a++)
            {
                occupied = _armies[a].IsAlive && _armies[a].Node == r;
            }

            if (!occupied)
            {
                return r;
            }
        }

        return -1;
    }

    /// <summary>The lowest-id living army of a court (not outlaws, not at sea) standing in the beast's region with men enough to kill it.</summary>
    private Army? ArmyThatKills(Monster monster)
    {
        int might = MightOf(monster);
        for (int a = 0; a < _armies.Count; a++)
        {
            Army army = _armies[a];
            if (army.IsAlive && !army.Outlaw && !army.AtSea && army.Faction >= 0 && army.Node == monster.Region && army.Strength >= might)
            {
                return army;
            }
        }

        return null;
    }

    private void HuntMonster(HuntMonsterCommand command)
    {
        Character? hero = CharacterById(HeroOf(command.PlayerId));
        if (hero is null || HuntObstacle(hero) is not null || MonsterIn(LocationOf(hero)) is not { } monster)
        {
            return;
        }

        if (command.Target is { } target && (target != monster.Id || LairHuntObstacle(hero, monster, command.Bait) is not null))
        {
            return;
        }
        if (command.Bait)
        {
            if (command.Target is null)
            {
                return;
            }
            DailyOf(hero.Id)!.Rations--;
        }
        Hunt(hero, monster, command.Bait);
    }

    /// <summary>The hunter goes after the beast: might plus luck against the beast's might. True when it dies.</summary>
    internal bool Hunt(Character hunter, Monster monster, bool bait = false)
    {
        MonsterDef def = DefOf(monster);
        int kind = KindIndexOf(monster);
        int roll = Random.NextInt(HuntLuck + 1);
        if (roll < HuntLuck + 1 - WinningHuntRolls(hunter, monster, bait))
        {
            monster.Wounds++;
            AddStress(hunter, HuntFailStress);
            _events.Add(new CampaignEvent(Tick, CampaignEventKind.MonsterHuntFailed, monster.Region, -1, -1, hunter.Faction, hunter.Id, Value: kind, Amount: monster.Id));
            return false;
        }

        int owner = _regions[monster.Region].Owner;
        int bounty = HuntBounty(monster);
        if (owner >= 0)
        {
            _factions[owner].Silver -= bounty;
        }

        hunter.Silver += bounty;
        hunter.Fame += def.Fame;
        AddStress(hunter, -5);
        if (def.Trophy is { } trophy && _content.TryGetItem(trophy, out ItemDef? item))
        {
            Forge(item!, hunter, region: monster.Region);
        }

        _monsters.Remove(monster);
        _events.Add(new CampaignEvent(Tick, CampaignEventKind.MonsterSlain, monster.Region, -1, bounty, owner, hunter.Id, Value: kind, Amount: monster.Id));
        return true;
    }

    // ---------------------------------------------------------------- hash, save, load

    private void WriteMonsterHash(StateHasher hasher)
    {
        hasher.Add(_nextMonsterId);
        hasher.Add(_monsters.Count);
        for (int i = 0; i < _monsters.Count; i++)
        {
            Monster monster = _monsters[i];
            hasher.Add(monster.Id);
            hasher.Add(monster.Kind.Value);
            hasher.Add(monster.Region);
            hasher.Add(monster.Wounds);
            hasher.Add(monster.SpawnDay);
        }
    }

    private void SaveMonsters(SimWriter writer)
    {
        writer.WriteInt32(_nextMonsterId);
        writer.WriteInt32(_monsters.Count);
        for (int i = 0; i < _monsters.Count; i++)
        {
            Monster monster = _monsters[i];
            writer.WriteInt32(monster.Id);
            writer.WriteString(monster.Kind.Value);
            writer.WriteInt32(monster.Region);
            writer.WriteInt32(monster.Wounds);
            writer.WriteInt32(monster.SpawnDay);
        }
    }

    private void LoadMonsters(SimReader reader)
    {
        _monsters.Clear();
        _nextMonsterId = reader.ReadInt32();
        int count = reader.ReadInt32();
        for (int i = 0; i < count; i++)
        {
            int id = reader.ReadInt32();
            var kind = ContentId.Parse(reader.ReadString());
            int region = reader.ReadInt32();
            int wounds = reader.ReadInt32();
            int day = reader.ReadInt32();
            _monsters.Add(new Monster { Id = id, Kind = kind, Region = region, Wounds = wounds, SpawnDay = day });
        }
    }
}
