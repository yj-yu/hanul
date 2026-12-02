using Hanul.Sim.Campaign.People;
using Hanul.Sim.Content;
using Hanul.Sim.Hashing;
using Hanul.Sim.Serialization;

namespace Hanul.Sim.Campaign;

/// <summary>A hero's bout with the master of a training hall: which hall, the day and whether the hero won.</summary>
public sealed record HallChallenge(int Hero, ContentId Dojo, int Day, bool Won);

/// <summary>
/// 도장 깨기: a hero who stands at least <see cref="HallChallengeMinimum"/> in a hall's ability may challenge its master.
/// The hero's score is the ability (with items) plus the day's luck, the master's is the hall's cap less
/// <see cref="MasterSlack"/> plus their own luck; both lucks come from the hero, the hall and the day, never the
/// world's random stream. A win takes the hall's signboard for good (renown, a purse of three course fees, a lighter
/// heart); a loss weighs on the heart and bars that hall for <see cref="HallRematchDays"/> days. A hero in a course
/// cannot challenge.
/// </summary>
public sealed partial class CampaignWorld
{
    /// <summary>The least standing in the hall's ability that a master will accept a challenge from.</summary>
    public const int HallChallengeMinimum = 40;

    /// <summary>The master fights at the hall's cap less this.</summary>
    public const int MasterSlack = 15;

    /// <summary>Luck on either side runs 0 to this.</summary>
    public const int HallLuck = 30;

    /// <summary>Days before a beaten hero may challenge the same hall again.</summary>
    public const int HallRematchDays = 20;

    /// <summary>Renown a hero gains for taking a signboard.</summary>
    public const int SignboardFame = 6;

    /// <summary>Stress a lost bout costs.</summary>
    public const int HallDefeatStress = 6;

    private readonly List<HallChallenge> _hallChallenges = new();

    /// <summary>The last bout of every hero at every hall, by hero then hall id.</summary>
    public IReadOnlyList<HallChallenge> HallChallenges => _hallChallenges;

    /// <summary>The hero's last bout at the hall, or null.</summary>
    public HallChallenge? HallChallengeOf(int hero, ContentId dojo)
    {
        for (int i = 0; i < _hallChallenges.Count; i++)
        {
            if (_hallChallenges[i].Hero == hero && _hallChallenges[i].Dojo == dojo)
            {
                return _hallChallenges[i];
            }
        }

        return null;
    }

    /// <summary>The signboards the hero has taken.</summary>
    public int SignboardsOf(int hero)
    {
        int count = 0;
        for (int i = 0; i < _hallChallenges.Count; i++)
        {
            if (_hallChallenges[i].Hero == hero && _hallChallenges[i].Won)
            {
                count++;
            }
        }

        return count;
    }

    /// <summary>The hero's score against the hall's master on the day.</summary>
    public int ChallengerScore(Character hero, int dojo, int day)
    {
        ArgumentNullException.ThrowIfNull(hero);
        DojoDef def = DojoDefs[dojo];
        return EffectiveAbility(hero, DojoAbility(def)) + (int)((((long)hero.Id * 13) + ((long)dojo * 7) + ((long)day * 5)) % (HallLuck + 1));
    }

    /// <summary>The master's score against the hero on the day.</summary>
    public int MasterScore(Character hero, int dojo, int day)
    {
        ArgumentNullException.ThrowIfNull(hero);
        DojoDef def = DojoDefs[dojo];
        return def.Cap - MasterSlack + (int)((((long)hero.Id * 5) + ((long)dojo * 11) + ((long)day * 3) + 17) % (HallLuck + 1));
    }

    /// <summary>Why the hero cannot challenge hall <paramref name="dojo"/> now ("dead", "travel", "place", "busy", "weak", "taken", "soon"), or null when they can.</summary>
    public string? HallChallengeObstacle(Character hero, int dojo)
    {
        ArgumentNullException.ThrowIfNull(hero);
        if (!hero.IsAlive || hero.Post is CharacterPost.Prisoner or CharacterPost.Child)
        {
            return "dead";
        }

        if (hero.TravelTo >= 0)
        {
            return "travel";
        }

        if (dojo < 0 || dojo >= DojoDefs.Count || !DojosAt(LocationOf(hero)).Contains(dojo))
        {
            return "place";
        }

        if (CourseOf(hero.Id) is not null)
        {
            return "busy";
        }

        DojoDef def = DojoDefs[dojo];
        if (hero.Get(DojoAbility(def)) < HallChallengeMinimum)
        {
            return "weak";
        }

        if (HallChallengeOf(hero.Id, def.Id) is { } last)
        {
            if (last.Won)
            {
                return "taken";
            }

            if (Day - last.Day < HallRematchDays)
            {
                return "soon";
            }
        }

        return null;
    }

    private void ChallengeHallCommanded(ChallengeHallCommand command)
    {
        Character? hero = CharacterById(HeroOf(command.PlayerId));
        if (hero is not null && HallChallengeObstacle(hero, command.Dojo) is null)
        {
            ChallengeHall(hero, command.Dojo);
        }
    }

    /// <summary>The hero fights the hall's master (call only when <see cref="HallChallengeObstacle"/> is null); true when they win.</summary>
    internal bool ChallengeHall(Character hero, int dojo)
    {
        DojoDef def = DojoDefs[dojo];
        int region = LocationOf(hero);
        int mine = ChallengerScore(hero, dojo, Day);
        int theirs = MasterScore(hero, dojo, Day);
        bool won = mine > theirs;
        int purse = 0;
        if (won)
        {
            purse = def.Fee * 3;
            hero.Silver += purse;
            hero.Fame += SignboardFame;
            AddStress(hero, -4);
        }
        else
        {
            AddStress(hero, HallDefeatStress);
        }

        var bout = new HallChallenge(hero.Id, def.Id, Day, won);
        bool found = false;
        for (int i = 0; i < _hallChallenges.Count; i++)
        {
            if (_hallChallenges[i].Hero == hero.Id && _hallChallenges[i].Dojo == def.Id)
            {
                _hallChallenges[i] = bout;
                found = true;
                break;
            }
        }

        if (!found)
        {
            _hallChallenges.Add(bout);
            _hallChallenges.Sort((a, b) => a.Hero != b.Hero ? a.Hero.CompareTo(b.Hero) : string.CompareOrdinal(a.Dojo.Value, b.Dojo.Value));
        }

        _events.Add(new CampaignEvent(Tick, won ? CampaignEventKind.HallChallengeWon : CampaignEventKind.HallChallengeLost, region, mine, theirs, hero.Faction, hero.Id, Value: dojo, Amount: purse));
        return won;
    }

    private int MartialSignboardsOf(int hero)
    {
        int wins = 0;
        foreach (HallChallenge bout in _hallChallenges)
        {
            if (bout.Hero == hero && bout.Won && DojoIndexOf(bout.Dojo) is int dojo and >= 0
                && DojoAbility(DojoDefs[dojo]) == Ability.Valour)
            {
                wins++;
            }
        }

        return wins;
    }

    // ---------------------------------------------------------------- hash, save, load

    private void WriteHallChallengeHash(StateHasher hasher)
    {
        hasher.Add(_hallChallenges.Count);
        for (int i = 0; i < _hallChallenges.Count; i++)
        {
            hasher.Add(_hallChallenges[i].Hero);
            hasher.Add(_hallChallenges[i].Dojo.Value);
            hasher.Add(_hallChallenges[i].Day);
            hasher.Add(_hallChallenges[i].Won ? 1 : 0);
        }
    }

    private void SaveHallChallenges(SimWriter writer)
    {
        writer.WriteInt32(_hallChallenges.Count);
        for (int i = 0; i < _hallChallenges.Count; i++)
        {
            writer.WriteInt32(_hallChallenges[i].Hero);
            writer.WriteString(_hallChallenges[i].Dojo.Value);
            writer.WriteInt32(_hallChallenges[i].Day);
            writer.WriteInt32(_hallChallenges[i].Won ? 1 : 0);
        }
    }

    private void LoadHallChallenges(SimReader reader)
    {
        _hallChallenges.Clear();
        int count = reader.ReadInt32();
        for (int i = 0; i < count; i++)
        {
            int hero = reader.ReadInt32();
            var dojo = ContentId.Parse(reader.ReadString());
            int day = reader.ReadInt32();
            bool won = reader.ReadInt32() != 0;
            _hallChallenges.Add(new HallChallenge(hero, dojo, day, won));
        }
    }
}
