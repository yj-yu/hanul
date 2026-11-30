using Hanul.Sim.Campaign.People;
using Hanul.Sim.Content;

namespace Hanul.Sim.Campaign;

/// <summary>
/// Callings of the town life: a person follows one calling (smith, physician, merchant…), climbs its ranks by tests of
/// its skill, earns the rank's wage every day and does better at the checks of its skill the higher they stand.
/// </summary>
public sealed partial class CampaignWorld
{
    /// <summary>Days before a failed test of a calling may be sat again.</summary>
    public const int ExamCooldownDays = 10;

    /// <summary>Hours a test of a calling takes.</summary>
    public const int ExamHours = 6;

    /// <summary>Points a rank adds to the score of a check of the calling's skill.</summary>
    public const int CallingRankBonus = 3;

    private CallingDef[]? _callingDefs;

    /// <summary>Callings in content order.</summary>
    public IReadOnlyList<CallingDef> CallingList => _callingDefs ??= _content.Callings.ToArray();

    /// <summary>The calling the person follows (an index into the calling list) and their rank, or (-1, 0).</summary>
    public (int Calling, int Rank) CallingOf(int person) =>
        LifeOf(person) is { Calling: >= 0 } record && record.Calling < CallingList.Count ? (record.Calling, record.CallingRank) : (-1, 0);

    /// <summary>What the person's rank adds to a check of the skill: three points a rank when the skill is the calling's own.</summary>
    private int CallingBonus(Character person, ContentId? skill)
    {
        if (skill is not { } id)
        {
            return 0;
        }

        (int calling, int rank) = CallingOf(person.Id);
        return calling >= 0 && CallingList[calling].Skill == id ? (rank + 1) * CallingRankBonus : 0;
    }

    /// <summary>
    /// Why the person cannot take up the calling: a town-life state code, "same" when they already follow it, "skill"
    /// short of the first rank, any requirement code; null when they can.
    /// </summary>
    public string? TakeCallingObstacle(Character person, CallingDef def)
    {
        ArgumentNullException.ThrowIfNull(person);
        ArgumentNullException.ThrowIfNull(def);
        (int calling, _) = CallingOf(person.Id);
        if (calling >= 0 && ReferenceEquals(CallingList[calling], def))
        {
            return "same";
        }

        string? state = LifeStateObstacle(person);
        if (state is not null)
        {
            return state;
        }

        if (SkillLevel(person.Id, def.Skill) < def.Ranks[0].SkillLevel)
        {
            return "skill";
        }

        return person.Fame < def.Ranks[0].MinFame ? "fame" : RequireObstacle(person, def.Requires);
    }

    /// <summary>
    /// Why the person cannot sit the test for the next rank: a town-life state code, "calling" when they follow none,
    /// "top" at the last rank, "skill", "fame", "cooldown" after a recent failure, "silver" for the fee; null when they can.
    /// </summary>
    public string? ExamObstacle(Character person)
    {
        ArgumentNullException.ThrowIfNull(person);
        string? state = LifeStateObstacle(person);
        if (state is not null)
        {
            return state;
        }

        (int calling, int rank) = CallingOf(person.Id);
        if (calling < 0)
        {
            return "calling";
        }

        CallingDef def = CallingList[calling];
        if (rank + 1 >= def.Ranks.Count)
        {
            return "top";
        }

        CallingRankDef next = def.Ranks[rank + 1];
        if (SkillLevel(person.Id, def.Skill) < next.SkillLevel)
        {
            return "skill";
        }

        if (person.Fame < next.MinFame)
        {
            return "fame";
        }

        if (Day - Life(person).ExamDay < ExamCooldownDays)
        {
            return "cooldown";
        }

        return person.Silver < next.Fee ? "silver" : null;
    }

    /// <summary>The check of the test for the next rank of the person's calling, or null when there is none.</summary>
    public LifeCheck? ExamCheck(Character person)
    {
        ArgumentNullException.ThrowIfNull(person);
        (int calling, int rank) = CallingOf(person.Id);
        if (calling < 0 || rank + 1 >= CallingList[calling].Ranks.Count)
        {
            return null;
        }

        CallingDef def = CallingList[calling];
        return new LifeCheck { Ability = def.Ability, Skill = def.Skill, Difficulty = def.Ranks[rank + 1].Difficulty };
    }

    private void TakeCalling(TakeCallingCommand command)
    {
        Character? hero = CharacterById(HeroOf(command.PlayerId));
        if (hero is null || !_content.TryGetCalling(command.Calling, out CallingDef? def) || TakeCallingObstacle(hero, def!) is not null)
        {
            return;
        }

        TakeUpCalling(hero, def!);
    }

    /// <summary>The person takes up the calling at its first rank (tests call it directly).</summary>
    internal void TakeUpCalling(Character person, CallingDef def)
    {
        LifeRecord record = Life(person);
        var tally = new LifeTally(person, record.Heat);
        record.Calling = IndexOf(CallingList, def);
        record.CallingRank = 0;
        record.ExamDay = -1000;
        record.BusyUntil = Tick + TicksPerHour;
        person.Fame += def.Ranks[0].Fame;
        tally.Detail = 0;
        tally.Detail2 = 0;
        Note(tally.Close(Tick, LifeNoteKind.Calling, record.Calling, true, LocationOf(person), -1, record.Heat));
    }

    private void CallingExam(CallingExamCommand command)
    {
        Character? hero = CharacterById(HeroOf(command.PlayerId));
        if (hero is null || ExamObstacle(hero) is not null)
        {
            return;
        }

        SitExam(hero);
    }

    /// <summary>The person sits the test for the next rank: pays the fee, spends the hours and rises or goes home sore (tests call it directly).</summary>
    internal bool SitExam(Character person)
    {
        LifeRecord record = Life(person);
        CallingDef def = CallingList[record.Calling];
        CallingRankDef next = def.Ranks[record.CallingRank + 1];
        var tally = new LifeTally(person, record.Heat);
        person.Silver -= next.Fee;
        record.BusyUntil = Tick + ExamHours * TicksPerHour;
        LifeCheck check = ExamCheck(person)!;
        bool passed = Random.NextInt(100) < CheckChance(person, check);
        Practise(person, SkillIndex(def.Skill), passed ? 3 : 2);
        if (passed)
        {
            record.CallingRank++;
            person.Fame += next.Fame;
        }
        else
        {
            record.ExamDay = Day;
            AddStress(person, 4);
        }

        tally.Detail = record.CallingRank;
        tally.Detail2 = 1;
        Note(tally.Close(Tick, LifeNoteKind.Calling, record.Calling, passed, LocationOf(person), -1, record.Heat));
        return passed;
    }

    private void LeaveCalling(LeaveCallingCommand command)
    {
        Character? hero = CharacterById(HeroOf(command.PlayerId));
        if (hero is null || CallingOf(hero.Id).Calling < 0)
        {
            return;
        }

        LifeRecord record = Life(hero);
        var tally = new LifeTally(hero, record.Heat);
        int was = record.Calling;
        tally.Detail = record.CallingRank;
        tally.Detail2 = 2;
        record.Calling = -1;
        record.CallingRank = 0;
        Note(tally.Close(Tick, LifeNoteKind.Calling, was, true, LocationOf(hero), -1, record.Heat));
    }

    /// <summary>Pays every free person who follows a calling the wage of their rank.</summary>
    private void CallingsDaily()
    {
        foreach (LifeRecord record in _lives.Values)
        {
            if (record.Calling < 0 || record.Calling >= CallingList.Count)
            {
                continue;
            }

            Character person = _people[record.Person];
            if (!person.IsAlive || IsJailed(person) || person.HeldBy >= 0)
            {
                continue;
            }

            person.Silver += CallingList[record.Calling].Ranks[record.CallingRank].Wage;
        }
    }

    /// <summary>Sells the person's spare plain and fine wares at the percent of their value (they go to the town's market); returns how many went.</summary>
    private int SellWares(Character person, int percent)
    {
        int rate = percent + 2 * SkillLevel(person.Id, TradeSkill);
        int sold = 0;
        for (int i = 0; i < _items.Count; i++)
        {
            Item item = _items[i];
            if (item.Owner != person.Id || item.Equipped || item.Heirloom >= 0)
            {
                continue;
            }

            ItemDef def = _content.GetItem(item.Def);
            if (def.Tier > 2 || def.Unique)
            {
                continue;
            }

            Drop(item, LocationOf(person));
            person.Silver += def.Value * rate / 100;
            sold++;
        }

        return sold;
    }

    /// <summary>The trade skill (by role "trade"), or -1.</summary>
    private int TradeSkill => SkillByRole("trade");
}
