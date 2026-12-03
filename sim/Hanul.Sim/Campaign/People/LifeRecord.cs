namespace Hanul.Sim.Campaign.People;

/// <summary>
/// What the town life remembers of one person: practice in each skill, the watch's memory of their crimes, when they
/// are free again, the cache they heard of and whom they last asked what.
/// </summary>
public sealed class LifeRecord
{
    /// <summary>Practice needed for each skill level; index n is level n.</summary>
    public static readonly int[] LevelPractice = { 0, 5, 15, 30, 50, 75, 105, 140, 180, 225, 275 };

    public const int MaxLevel = 10;

    public const int MaxHeat = 100;

    public LifeRecord(int person, int skills)
    {
        Person = person;
        Practice = new int[skills];
    }

    public int Person { get; }

    /// <summary>Practice in each skill, by the index of the skill in the content's skill list.</summary>
    public int[] Practice { get; }

    /// <summary>악명 0..100: how well the watch remembers the person's crimes; it fades a little every day.</summary>
    public int Heat { get; set; }

    /// <summary>Tick until which the person is taken up by what they are doing (or the lockup).</summary>
    public int BusyUntil { get; set; } = -1;

    /// <summary>Tick until which the person sits in a lockup, or -1.</summary>
    public int JailedUntil { get; set; } = -1;

    /// <summary>Region where a cache the person heard of lies hidden, or -1.</summary>
    public int CacheRegion { get; set; } = -1;

    /// <summary>The region the person stood in at the last daily look, for the encounters of arrival.</summary>
    public int LastRegion { get; set; } = -1;

    /// <summary>The calling followed (an index into the calling list), or -1.</summary>
    public int Calling { get; set; } = -1;

    /// <summary>The rank reached in the calling, from 0.</summary>
    public int CallingRank { get; set; }

    /// <summary>The day the last test of the calling was failed, or a day long past.</summary>
    public int ExamDay { get; set; } = -1000;

    /// <summary>평판: the person's good name in each town (region id to -100..100); towns that never heard of them are left out.</summary>
    public SortedDictionary<int, int> Repute { get; } = new();

    /// <summary>Interactions asked lately: whom, which (index into the interaction list) and the day; kept for the cooldowns.</summary>
    public List<LifeAsked> Asked { get; } = new();

    public static int LevelOf(int practice)
    {
        int level = 0;
        while (level < MaxLevel && practice >= LevelPractice[level + 1])
        {
            level++;
        }

        return level;
    }
}

/// <summary>A dated interaction. Negative market shift keys track the last partner or the region and end tick.</summary>
public readonly record struct LifeAsked(int Other, int Interaction, int Day);

/// <summary>
/// A venture someone keeps: a trading house, a school, a shrine, an estate. It pays its owner every day and passes to
/// their spouse or eldest child when they die.
/// </summary>
public sealed class Venture
{
    public Venture(int id, int def, int owner, int region, int foundedDay)
    {
        Id = id;
        Def = def;
        Owner = owner;
        Region = region;
        FoundedDay = foundedDay;
    }

    public int Id { get; }

    /// <summary>Index into the content's venture list.</summary>
    public int Def { get; }

    public int Owner { get; set; }

    public int Region { get; }

    public int FoundedDay { get; }

    public int Level { get; set; } = 1;

    /// <summary>Disciples, the faithful or hands it has gathered.</summary>
    public int Members { get; set; }

    /// <summary>Silver it paid its owners since it was founded.</summary>
    public int Earned { get; set; }
}

/// <summary>A scene of an encounter waiting for a person's answer.</summary>
public sealed class ActiveEncounter
{
    public ActiveEncounter(int id, int person, int def, int other, int region, int expiresDay)
    {
        Id = id;
        Person = person;
        Def = def;
        Other = other;
        Region = region;
        ExpiresDay = expiresDay;
    }

    public int Id { get; }

    public int Person { get; }

    /// <summary>Index into the content's encounter list; another encounter's scenes may take it over.</summary>
    public int Def { get; set; }

    /// <summary>Index of the scene being shown.</summary>
    public int Scene { get; set; }

    /// <summary>The person playing the other part, or -1.</summary>
    public int Other { get; set; }

    public int Region { get; }

    /// <summary>Day after which an unanswered scene is let go.</summary>
    public int ExpiresDay { get; set; }

    /// <summary>The venture (by id) the scene is about, for a happening of a business; -1 for none.</summary>
    public int Venture { get; set; } = -1;
}

/// <summary>What a line of the town-life log is about.</summary>
public enum LifeNoteKind : byte
{
    Activity,
    Encounter,
    Interaction,
    Gamble,
    Venture,
    Rumor,
    Arrest,

    /// <summary>Took up, rose in or left a calling: Detail the rank, Detail2 0 took up, 1 a test, 2 left.</summary>
    Calling,

    /// <summary>A hard time broke out (Success) or ended in the region: Def the hardship.</summary>
    Hardship,

    /// <summary>The region remembers a hard time of its court: grateful (Success) or aggrieved; Def the hardship, Detail the court.</summary>
    Remembered,

    /// <summary>Paid practice at a tea house: Def is the skill and Detail is practice gained.</summary>
    TeaHouseLesson,

    /// <summary>Left for refuge (Detail the haven) or returned (Success) after a market shortage.</summary>
    MarketMovement,
}

/// <summary>What kind of rumour a person overheard.</summary>
public enum RumorKind : byte
{
    /// <summary>An outlaw band (Detail its army) haunts the region, with a bounty (Detail2).</summary>
    Outlaws,

    /// <summary>A person of note (Other) without a lord stays in the region.</summary>
    Talent,

    /// <summary>An item (Detail) lies unclaimed in the region.</summary>
    Treasure,

    /// <summary>Two courts (Detail and Detail2) are at war.</summary>
    War,

    /// <summary>A cache lies hidden in the region.</summary>
    Cache,

    /// <summary>The region is the richest in reach (Detail its income).</summary>
    Wealth,

    /// <summary>Nothing worth the telling.</summary>
    Idle,

    /// <summary>The region suffers hard time Detail (an index into the hardship list), Detail2 days more.</summary>
    Hardship,
}

/// <summary>
/// One line of the town-life log for the screens: what a person did and what came of it. Presentation only, like the
/// campaign events: never hashed, saved or read by the simulation.
/// </summary>
public sealed record LifeNote(
    int Tick,
    int Person,
    LifeNoteKind Kind,
    int Def,
    bool Success,
    int Silver = 0,
    int Fame = 0,
    int Stress = 0,
    int Heat = 0,
    int Other = -1,
    int Region = -1,
    int Detail = -1,
    int Detail2 = -1,
    int Option = -1,
    int Item = -1);
