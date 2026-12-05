using Hanul.Sim.Campaign.People;
using Hanul.Sim.Content;
using Hanul.Sim.Hashing;
using Hanul.Sim.Numerics;
using Hanul.Sim.Serialization;

namespace Hanul.Sim.Campaign;

/// <summary>A hero's record in the wrestling rings: bouts won, the last day they wrestled, and whether they are a grand champion.</summary>
public sealed record WrestlingRecord(int Hero, int Wins, int LastDay, bool Grand);

/// <summary>
/// 저잣거리 씨름판: every held town keeps a ring on its market days (the same days as its cockpit) and a champion of its
/// culture, picked by the region. A hero may wrestle once a day: three rounds, each the hero's valour plus a round's
/// luck against the champion's strength plus theirs, all fixed by hero, region, round and day, so no random draw is
/// spent. Two rounds take the prize ox (its worth in silver) and renown; the army the hero leads cheers its general
/// (morale, bounded at 100), which is how the ring reaches the war. <see cref="GrandChampionWins"/> bouts won make the
/// hero a grand champion (천하장사) once, for a burst of renown.
/// </summary>
public sealed partial class CampaignWorld
{
    /// <summary>Luck in each round runs 0 to this, on either side.</summary>
    public const int WrestleLuck = 25;

    /// <summary>Renown a won bout brings.</summary>
    public const int WrestleFame = 2;

    /// <summary>Morale the army a winning general leads takes from the cheer.</summary>
    public const int WrestleMorale = 5;

    /// <summary>Bouts won that make a grand champion.</summary>
    public const int GrandChampionWins = 3;

    /// <summary>Renown a grand champion gains once.</summary>
    public const int GrandChampionFame = 8;

    private readonly List<WrestlingRecord> _wrestling = new();
    private WrestlerDef[]? _wrestlerDefs;

    /// <summary>The town wrestling champions, in content id order.</summary>
    public IReadOnlyList<WrestlerDef> WrestlerDefs => _wrestlerDefs ??= Content.Wrestlers.ToArray();

    /// <summary>Every hero's wrestling record, by hero.</summary>
    public IReadOnlyList<WrestlingRecord> WrestlingRecords => _wrestling;

    /// <summary>The hero's record, or null when they have never wrestled.</summary>
    public WrestlingRecord? WrestlingOf(int hero)
    {
        for (int i = 0; i < _wrestling.Count; i++)
        {
            if (_wrestling[i].Hero == hero)
            {
                return _wrestling[i];
            }
        }

        return null;
    }

    /// <summary>The champion of the region's ring (an index into <see cref="WrestlerDefs"/>), or -1 without a held town.</summary>
    public int ChampionOf(int region)
    {
        if (region < 0 || region >= _regions.Length || IsSea(region) || _regions[region].Owner < 0)
        {
            return -1;
        }

        ContentId culture = _factions[_regions[region].Owner].Culture;
        var fits = new List<int>();
        for (int i = 0; i < WrestlerDefs.Count; i++)
        {
            if (WrestlerDefs[i].Cultures.Count == 0 || WrestlerDefs[i].Cultures.Contains(culture))
            {
                fits.Add(i);
            }
        }

        return fits.Count == 0 ? -1 : fits[region % fits.Count];
    }

    /// <summary>The hero's score in round <paramref name="round"/> (0 to 2) on the day.</summary>
    public int WrestlerScore(Character hero, int region, int round, int day)
    {
        ArgumentNullException.ThrowIfNull(hero);
        return EffectiveAbility(hero, Ability.Valour) + (int)((((long)hero.Id * 7) + ((long)region * 3) + ((long)round * 11) + ((long)day * 5)) % (WrestleLuck + 1));
    }

    /// <summary>The champion's score in round <paramref name="round"/> on the day.</summary>
    public int ChampionScore(int champion, int region, int round, int day) =>
        WrestlerDefs[champion].Strength + (int)((((long)region * 5) + ((long)round * 13) + ((long)day * 3) + 9) % (WrestleLuck + 1));

    /// <summary>Why the hero cannot wrestle now ("dead", "travel", "place", "closed", "done"), or null when they can.</summary>
    public string? WrestleObstacle(Character hero)
    {
        ArgumentNullException.ThrowIfNull(hero);
        if (!hero.IsAlive || hero.Post is CharacterPost.Prisoner or CharacterPost.Child)
        {
            return "dead";
        }

        // A lone rider retains the departure region until arrival, but is no longer at its market.
        if (hero.TravelTo >= 0)
        {
            return "travel";
        }

        int region = LocationOf(hero);
        if (ChampionOf(region) < 0)
        {
            return "place";
        }

        if (!IsCockpitDay(region, Day))
        {
            return "closed";
        }

        return WrestlingOf(hero.Id) is { } record && record.LastDay == Day ? "done" : null;
    }

    private void WrestleCommanded(WrestleCommand command)
    {
        Character? hero = CharacterById(HeroOf(command.PlayerId));
        if (hero is not null && WrestleObstacle(hero) is null)
        {
            Wrestle(hero);
        }
    }

    /// <summary>The hero wrestles the ring's champion (call only when <see cref="WrestleObstacle"/> is null); true on a win.</summary>
    internal bool Wrestle(Character hero)
    {
        int region = LocationOf(hero);
        int champion = ChampionOf(region);
        WrestlerDef def = WrestlerDefs[champion];
        int rounds = 0;
        for (int round = 0; round < 3; round++)
        {
            if (WrestlerScore(hero, region, round, Day) > ChampionScore(champion, region, round, Day))
            {
                rounds++;
            }
        }

        bool won = rounds >= 2;
        WrestlingRecord before = WrestlingOf(hero.Id) ?? new WrestlingRecord(hero.Id, 0, -1, false);
        int wins = before.Wins + (won ? 1 : 0);
        bool crowned = won && !before.Grand && wins >= GrandChampionWins;
        if (won)
        {
            hero.Silver += def.Prize;
            hero.Fame += WrestleFame + (crowned ? GrandChampionFame : 0);
            AddStress(hero, -3);
            if (ArmyLedBy(hero.Id) is { } army)
            {
                army.Morale = Fix64.Min(Fix64.FromInt(MaxMorale), army.Morale + Fix64.FromInt(WrestleMorale));
            }
        }
        else
        {
            AddStress(hero, 2);
        }

        var record = new WrestlingRecord(hero.Id, wins, Day, before.Grand || crowned);
        int at = _wrestling.FindIndex(r => r.Hero == hero.Id);
        if (at >= 0)
        {
            _wrestling[at] = record;
        }
        else
        {
            _wrestling.Add(record);
            _wrestling.Sort((a, b) => a.Hero.CompareTo(b.Hero));
        }

        _events.Add(new CampaignEvent(Tick, won ? CampaignEventKind.WrestlingWon : CampaignEventKind.WrestlingLost, region, rounds, crowned ? 1 : 0, hero.Faction, hero.Id,
            Value: champion, Amount: won ? def.Prize : 0));
        if (IsHero(hero.Id))
        {
            RecordStoryWrestling(hero, region, won);
        }
        return won;
    }

    // ---------------------------------------------------------------- hash, save, load

    private void WriteWrestlingHash(StateHasher hasher)
    {
        hasher.Add(_wrestling.Count);
        for (int i = 0; i < _wrestling.Count; i++)
        {
            hasher.Add(_wrestling[i].Hero);
            hasher.Add(_wrestling[i].Wins);
            hasher.Add(_wrestling[i].LastDay);
            hasher.Add(_wrestling[i].Grand ? 1 : 0);
        }
    }

    private void SaveWrestling(SimWriter writer)
    {
        writer.WriteInt32(_wrestling.Count);
        for (int i = 0; i < _wrestling.Count; i++)
        {
            writer.WriteInt32(_wrestling[i].Hero);
            writer.WriteInt32(_wrestling[i].Wins);
            writer.WriteInt32(_wrestling[i].LastDay);
            writer.WriteInt32(_wrestling[i].Grand ? 1 : 0);
        }
    }

    private void LoadWrestling(SimReader reader)
    {
        _wrestling.Clear();
        int count = reader.ReadInt32();
        for (int i = 0; i < count; i++)
        {
            int hero = reader.ReadInt32();
            int wins = reader.ReadInt32();
            int day = reader.ReadInt32();
            bool grand = reader.ReadInt32() != 0;
            _wrestling.Add(new WrestlingRecord(hero, wins, day, grand));
        }
    }
}
