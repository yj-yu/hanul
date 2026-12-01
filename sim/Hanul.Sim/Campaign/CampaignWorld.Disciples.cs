using Hanul.Sim.Campaign.People;

namespace Hanul.Sim.Campaign;

/// <summary>
/// Disciples (제자): a played hero takes a companion as their disciple and teaches them on the road, each lesson a step
/// of the ability the master leads them in most. A disciple stays a disciple when they part ways, and the first one
/// taken inherits the story after the hero's children and spouse — a school's line beside the blood line.
/// </summary>
public sealed partial class CampaignWorld
{
    /// <summary>How many disciples one hero may take.</summary>
    public const int MaxDisciples = 3;

    /// <summary>Fatigue a day of teaching costs the master.</summary>
    public const int TeachFatigue = 15;

    /// <summary>How much taking someone as a disciple warms both sides.</summary>
    public const int DiscipleRegard = 10;

    /// <summary>How much each lesson warms the disciple to the master.</summary>
    public const int LessonRegard = 3;

    /// <summary>The disciples the hero took, in the order they were taken (empty for anyone who never played).</summary>
    public IReadOnlyList<int> DisciplesOf(int heroId) => DailyOf(heroId)?.Disciples ?? (IReadOnlyList<int>)Array.Empty<int>();

    /// <summary>The played hero (past or present) whose disciple the person is, or null.</summary>
    public int? MasterOf(int personId)
    {
        int found = -1;
        foreach (KeyValuePair<int, DailyRecord> pair in _daily)
        {
            if (pair.Value.Disciples.Contains(personId) && (found < 0 || pair.Key < found))
            {
                found = pair.Key;
            }
        }

        return found < 0 ? null : found;
    }

    public bool IsDiscipleOf(int heroId, int personId) => DailyOf(heroId)?.Disciples.Contains(personId) ?? false;

    /// <summary>
    /// Why the hero cannot take the person as a disciple now: "self" (dead or themselves), "state" (either is a child,
    /// a prisoner or held, or the person plays), "post" (not a companion of the hero's), "disciple" (already theirs),
    /// "master" (another hero's disciple), "full" (<see cref="MaxDisciples"/> taken) or null.
    /// </summary>
    public string? DiscipleObstacle(Character hero, Character person)
    {
        ArgumentNullException.ThrowIfNull(hero);
        ArgumentNullException.ThrowIfNull(person);
        if (!hero.IsAlive || !person.IsAlive || hero.Id == person.Id)
        {
            return "self";
        }

        if (hero.Post is CharacterPost.Child or CharacterPost.Prisoner || hero.HeldBy >= 0
            || person.Post is CharacterPost.Child or CharacterPost.Prisoner || person.HeldBy >= 0 || IsHero(person.Id))
        {
            return "state";
        }

        if (person.Post != CharacterPost.Companion || person.Follows != hero.Id)
        {
            return "post";
        }

        if (IsDiscipleOf(hero.Id, person.Id))
        {
            return "disciple";
        }

        if (MasterOf(person.Id) is not null)
        {
            return "master";
        }

        return DisciplesOf(hero.Id).Count >= MaxDisciples ? "full" : null;
    }

    /// <summary>
    /// Why the hero cannot teach today: "self" (dead), "state" (child, prisoner, held), "weary" (too tired),
    /// "taught" (already today), "pupils" (no disciple stands with them), "teach" (none of them can learn from the hero
    /// — the hero leads them in nothing by ten) or null.
    /// </summary>
    public string? TeachObstacle(Character hero)
    {
        ArgumentNullException.ThrowIfNull(hero);
        if (!hero.IsAlive)
        {
            return "self";
        }

        if (hero.Post is CharacterPost.Child or CharacterPost.Prisoner || hero.HeldBy >= 0)
        {
            return "state";
        }

        DailyRecord? record = DailyOf(hero.Id);
        if (record is not null && record.Fatigue >= WearyFatigue)
        {
            return "weary";
        }

        if (record is not null && record.TaughtDay == Day)
        {
            return "taught";
        }

        int present = 0;
        int teachable = 0;
        int where = LocationOf(hero);
        IReadOnlyList<int> disciples = DisciplesOf(hero.Id);
        for (int i = 0; i < disciples.Count; i++)
        {
            if (CharacterById(disciples[i]) is { IsAlive: true } pupil && PresentForLesson(hero, pupil, where))
            {
                present++;
                if (TeachableAbility(pupil, hero) >= 0)
                {
                    teachable++;
                }
            }
        }

        return present == 0 ? "pupils" : teachable == 0 ? "teach" : null;
    }

    /// <summary>Lessons may happen in the travelling company, but not with pupils who only share its departure region.</summary>
    private bool PresentForLesson(Character hero, Character pupil, int where)
    {
        if (where < 0 || LocationOf(pupil) != where)
        {
            return false;
        }

        if (pupil.Follows == hero.Id && hero.Follows < 0)
        {
            return true;
        }

        // LocationOf keeps independent riders at their departure region and reads through to a pupil's leader.
        return hero.TravelTo < 0 && pupil.TravelTo < 0
            && !(pupil.Follows >= 0 && CharacterById(pupil.Follows) is { IsAlive: true, Follows: < 0, TravelTo: >= 0 });
    }

    private void TakeDisciple(TakeDiscipleCommand command)
    {
        Character? hero = CharacterById(HeroOf(command.PlayerId));
        Character? person = CharacterById(command.CharacterId);
        if (hero is null || person is null || !IsHero(hero.Id) || DiscipleObstacle(hero, person) is not null)
        {
            return;
        }

        DailyRecord record = Daily(hero);
        record.Disciples.Add(person.Id);
        hero.ChangeRelation(person.Id, DiscipleRegard);
        person.ChangeRelation(hero.Id, DiscipleRegard);
        Record(hero, DeedKind.TookDisciple, person.Id);
        _events.Add(new CampaignEvent(Tick, CampaignEventKind.DiscipleTaken, LocationOf(hero), -1, -1, hero.Faction, hero.Id, person.Id, Amount: record.Disciples.Count));
    }

    private void Teach(TeachCommand command)
    {
        Character? hero = CharacterById(HeroOf(command.PlayerId));
        if (hero is null || !IsHero(hero.Id) || TeachObstacle(hero) is not null)
        {
            return;
        }

        DailyRecord record = Daily(hero);
        int where = LocationOf(hero);
        int learned = 0;
        int first = -1;
        for (int i = 0; i < record.Disciples.Count; i++)
        {
            if (CharacterById(record.Disciples[i]) is not { IsAlive: true } pupil || !PresentForLesson(hero, pupil, where))
            {
                continue;
            }

            int ability = TeachableAbility(pupil, hero);
            if (ability < 0)
            {
                continue;
            }

            pupil.Raise((Ability)ability, 1);
            RememberDiscipleLesson(pupil, hero, where);
            pupil.ChangeRelation(hero.Id, LessonRegard);
            learned++;
            if (first < 0)
            {
                first = ability;
            }
        }

        record.TaughtDay = Day;
        record.Fatigue = Math.Min(MaxNeed, record.Fatigue + TeachFatigue);
        _events.Add(new CampaignEvent(Tick, CampaignEventKind.Taught, where, -1, -1, hero.Faction, hero.Id, Value: Math.Max(0, first), Amount: learned));
    }

    /// <summary>The first disciple taken who could take up the hero's story now, or -1.</summary>
    private int FirstDiscipleWhoCouldInherit(Character hero)
    {
        IReadOnlyList<int> disciples = DisciplesOf(hero.Id);
        for (int i = 0; i < disciples.Count; i++)
        {
            if (CharacterById(disciples[i]) is { } pupil && CouldInherit(pupil, hero.Id))
            {
                return pupil.Id;
            }
        }

        return -1;
    }
}
