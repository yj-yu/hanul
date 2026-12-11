using Hanul.Sim.Campaign.People;
using Hanul.Sim.Content;
using Hanul.Sim.Hashing;
using Hanul.Sim.Serialization;

namespace Hanul.Sim.Campaign;

/// <summary>A hero's course at a training hall: where it is taught, when it began and the day it ends.</summary>
public sealed record DojoCourse(int Hero, ContentId Dojo, int Region, int StartDay, int DueDay);

/// <summary>Practice in a hall's curriculum skill, capped to what the student can still learn.</summary>
public readonly record struct DojoPractice(int Skill, int Points);

/// <summary>The nearest known town offering a particular course away from home.</summary>
public readonly record struct DojoJourney(int Region, int Dojo, int TravelTicks)
{
    public int GateToll { get; init; }
    public int Fee { get; init; }
    public int CourseDays { get; init; }
    public long CompletionTicks { get; init; }
    public long TotalSilver => (long)Fee + GateToll;
    public long SilverShortfall(int purse) => Math.Max(0, TotalSilver - purse);

    public int TravelHours => (int)((TravelTicks + (long)CampaignWorld.TicksPerHour - 1) / CampaignWorld.TicksPerHour);
}

/// <summary>
/// 수련 도장: the towns of held land keep famous training halls, each with a master who teaches one ability. A hero pays
/// the course fee and stays in the town for the course's days; when they end the ability rises by the hall's gain, or by
/// one once the student stands within <see cref="DojoMiddleSpan"/> of the hall's cap, which no course passes. The higher
/// the student already stands, the dearer and longer the course. A curriculum can still raise its skill after the
/// ability stops improving. Leaving the town before the end forfeits the course.
/// Now and then a course ends in insight and gives one point more, decided by the hero and the day; nothing here draws
/// from the world's random stream.
/// </summary>
public sealed partial class CampaignWorld
{
    /// <summary>Below the cap by less than this, a course raises the ability by one only.</summary>
    public const int DojoMiddleSpan = 20;

    /// <summary>One course in this many ends in insight (one point more).</summary>
    public const int DojoInsightEvery = 6;

    private readonly List<DojoCourse> _courses = new();
    private DojoDef[]? _dojoDefs;

    /// <summary>The training halls of the content, in id order; event Values index into this list.</summary>
    public IReadOnlyList<DojoDef> DojoDefs => _dojoDefs ??= Content.Dojos.ToArray();

    /// <summary>Courses under way, in ascending hero order.</summary>
    public IReadOnlyList<DojoCourse> DojoCourses => _courses;

    /// <summary>Index of a hall in <see cref="DojoDefs"/>, or -1.</summary>
    public int DojoIndexOf(ContentId id)
    {
        for (int i = 0; i < DojoDefs.Count; i++)
        {
            if (DojoDefs[i].Id == id)
            {
                return i;
            }
        }

        return -1;
    }

    /// <summary>The ability a hall teaches.</summary>
    public static Ability DojoAbility(DojoDef dojo)
    {
        ArgumentNullException.ThrowIfNull(dojo);
        return AbilityOf(dojo.Ability);
    }

    /// <summary>The halls of the region's town, in index order; empty on sea or unheld land.</summary>
    public IReadOnlyList<int> DojosAt(int region)
    {
        var halls = new List<int>();
        if (region < 0 || region >= _regions.Length || IsSea(region) || _regions[region].Owner < 0)
        {
            return halls;
        }

        ContentId culture = _factions[_regions[region].Owner].Culture;
        for (int i = 0; i < DojoDefs.Count; i++)
        {
            if (DojoDefs[i].Cultures.Count == 0 || DojoDefs[i].Cultures.Contains(culture))
            {
                halls.Add(i);
            }
        }

        return halls;
    }

    /// <summary>The nearest and least expensive towns for each course absent from the present town.</summary>
    public IReadOnlyList<DojoJourney> DojosByRoad(Character hero, Ability ability)
    {
        ArgumentNullException.ThrowIfNull(hero);
        IReadOnlyList<(int Ticks, int GateToll)> routes = KnownRoadTravelEstimates(hero);
        if (routes.Count == 0)
            return [];

        int here = LocationOf(hero);
        var local = DojosAt(here).ToHashSet();
        var closest = new Dictionary<int, DojoJourney>();
        var cheapest = new Dictionary<int, DojoJourney>();
        for (int region = 0; region < routes.Count; region++)
        {
            var (travel, toll) = routes[region];
            if (region == here || travel == int.MaxValue)
                continue;

            foreach (int dojo in DojosAt(region))
            {
                DojoDef hall = DojoDefs[dojo];
                if (local.Contains(dojo) || DojoAbility(hall) != ability || !CanImproveAtDojo(hero, hall))
                    continue;

                int days = DojoDays(hero, hall);
                long arrivalDay = ((long)Tick + travel) / TicksPerDay;
                var journey = new DojoJourney(region, dojo, travel)
                {
                    GateToll = toll,
                    Fee = DojoFee(hero, hall),
                    CourseDays = days,
                    CompletionTicks = (arrivalDay + days) * TicksPerDay - Tick,
                };
                if (!closest.TryGetValue(dojo, out DojoJourney near)
                    || (journey.TravelTicks, journey.GateToll).CompareTo((near.TravelTicks, near.GateToll)) < 0)
                    closest[dojo] = journey;
                if (!cheapest.TryGetValue(dojo, out DojoJourney low)
                    || (journey.GateToll, journey.TravelTicks).CompareTo((low.GateToll, low.TravelTicks)) < 0)
                    cheapest[dojo] = journey;
            }
        }

        return closest.Values.Concat(cheapest.Values).Distinct()
            .OrderBy(journey => journey.SilverShortfall(hero.Silver) > 0)
            .ThenBy(journey => journey.CompletionTicks).ThenBy(journey => journey.TravelTicks)
            .ThenBy(journey => journey.Region).ThenBy(journey => journey.Dojo).ToArray();
    }

    /// <summary>Silver a course at the hall costs the person: the fee, and two in a hundred more for each point they stand at.</summary>
    public static int DojoFee(Character person, DojoDef dojo)
    {
        ArgumentNullException.ThrowIfNull(person);
        ArgumentNullException.ThrowIfNull(dojo);
        return dojo.Fee * (100 + (2 * person.Get(DojoAbility(dojo)))) / 100;
    }

    /// <summary>Days a course at the hall takes the person: the hall's days, and one more for every twenty points they stand at.</summary>
    public static int DojoDays(Character person, DojoDef dojo)
    {
        ArgumentNullException.ThrowIfNull(person);
        ArgumentNullException.ThrowIfNull(dojo);
        return dojo.Days + (person.Get(DojoAbility(dojo)) / 20);
    }

    /// <summary>Points a course at the hall would add to the person's ability, before any insight; 0 when the master has nothing left to teach.</summary>
    public static int DojoGain(Character person, DojoDef dojo)
    {
        ArgumentNullException.ThrowIfNull(person);
        ArgumentNullException.ThrowIfNull(dojo);
        int now = person.Get(DojoAbility(dojo));
        if (now >= dojo.Cap)
        {
            return 0;
        }

        int gain = now < dojo.Cap - DojoMiddleSpan ? dojo.Gain : 1;
        return Math.Min(gain, dojo.Cap - now);
    }

    public DojoPractice? DojoPracticeOf(Character person, DojoDef dojo)
    {
        if (dojo.Curriculum is not { } curriculum || SkillIndex(curriculum.Skill) is not (>= 0 and var skill))
            return null;

        int before = LifeOf(person.Id) is { } life && skill < life.Practice.Length ? life.Practice[skill] : 0;
        int points = Math.Min(curriculum.Points, LifeRecord.LevelPractice[LifeRecord.MaxLevel] - before);
        return points > 0 ? new DojoPractice(skill, points) : null;
    }

    private bool CanImproveAtDojo(Character person, DojoDef dojo) =>
        DojoGain(person, dojo) > 0 || DojoPracticeOf(person, dojo).HasValue;

    /// <summary>The person's course under way, or null.</summary>
    public DojoCourse? CourseOf(int person)
    {
        for (int i = 0; i < _courses.Count; i++)
        {
            if (_courses[i].Hero == person)
            {
                return _courses[i];
            }
        }

        return null;
    }

    /// <summary>Why the hero cannot enrol at hall <paramref name="dojo"/> now ("dead", "travel", "place", "busy", "taught", "silver"), or null when they can.</summary>
    public string? DojoObstacle(Character hero, int dojo)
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
        if (!CanImproveAtDojo(hero, def))
        {
            return "taught";
        }

        return hero.Silver < DojoFee(hero, def) ? "silver" : null;
    }

    private void TrainAtDojoCommanded(TrainAtDojoCommand command)
    {
        Character? hero = CharacterById(HeroOf(command.PlayerId));
        if (hero is not null && DojoObstacle(hero, command.Dojo) is null)
        {
            BeginCourse(hero, command.Dojo);
        }
    }

    /// <summary>The hero enrols at the hall where they stand (call only when <see cref="DojoObstacle"/> is null).</summary>
    internal DojoCourse BeginCourse(Character hero, int dojo)
    {
        DojoDef def = DojoDefs[dojo];
        int region = LocationOf(hero);
        int days = DojoDays(hero, def);
        hero.Silver -= DojoFee(hero, def);
        var course = new DojoCourse(hero.Id, def.Id, region, Day, Day + days);
        _courses.Add(course);
        _courses.Sort((a, b) => a.Hero.CompareTo(b.Hero));
        _events.Add(new CampaignEvent(Tick, CampaignEventKind.TrainingBegun, region, -1, -1, hero.Faction, hero.Id, Value: dojo, Amount: days));
        return course;
    }

    /// <summary>Ends the courses whose days are spent and drops those whose student died or left the town.</summary>
    private void DojosDaily(int nextDay)
    {
        for (int i = 0; i < _courses.Count; i++)
        {
            DojoCourse course = _courses[i];
            Character? hero = CharacterById(course.Hero);
            int index = DojoIndexOf(course.Dojo);
            if (hero is null || index < 0 || !hero.IsAlive || hero.Post == CharacterPost.Prisoner ||
                hero.TravelTo >= 0 || LocationOf(hero) != course.Region)
            {
                AbandonCourse(i, index, hero?.Faction ?? -1);
                i--;
                continue;
            }

            if (nextDay < course.DueDay)
            {
                continue;
            }

            DojoDef def = DojoDefs[index];
            int gain = DojoGain(hero, def);
            bool insight = ((hero.Id * 7) + (nextDay * 3)) % DojoInsightEvery == 0;
            if (gain > 0 && insight)
            {
                gain++;
            }

            hero.Raise(DojoAbility(def), gain);
            if (def.Stress != 0)
            {
                AddStress(hero, def.Stress);
            }

            DojoPractice? study = DojoPracticeOf(hero, def);
            CampaignEvent? growth = null;
            if (study is { } practice)
            {
                int eventStart = _events.Count;
                Practise(hero, practice.Skill, practice.Points);
                growth = _events.Skip(eventStart).FirstOrDefault(entry =>
                    entry.Kind is CampaignEventKind.GeneralTechniqueLearned or CampaignEventKind.GeneralTechniqueAdvanced);
            }

            _events.Add(new CampaignEvent(Tick, CampaignEventKind.TrainingCompleted, course.Region, -1, -1,
                hero.Faction, hero.Id, Value: index, Amount: gain, DojoPractice: study,
                TechniqueLearned: growth?.TechniqueLearned, TechniqueAdvance: growth?.TechniqueAdvance));
            _courses.RemoveAt(i);
            i--;
        }
    }

    // ---------------------------------------------------------------- hash, save, load

    private void WriteDojoHash(StateHasher hasher)
    {
        hasher.Add(_courses.Count);
        for (int i = 0; i < _courses.Count; i++)
        {
            hasher.Add(_courses[i].Hero);
            hasher.Add(_courses[i].Dojo.Value);
            hasher.Add(_courses[i].Region);
            hasher.Add(_courses[i].StartDay);
            hasher.Add(_courses[i].DueDay);
        }
    }

    private void AbandonCourse(int courseIndex, int dojo, int faction)
    {
        DojoCourse course = _courses[courseIndex];
        _courses.RemoveAt(courseIndex);
        _events.Add(new CampaignEvent(Tick, CampaignEventKind.TrainingAbandoned, course.Region, -1, -1, faction, course.Hero, Value: dojo));
    }

    private void SaveDojos(SimWriter writer)
    {
        writer.WriteInt32(_courses.Count);
        for (int i = 0; i < _courses.Count; i++)
        {
            writer.WriteInt32(_courses[i].Hero);
            writer.WriteString(_courses[i].Dojo.Value);
            writer.WriteInt32(_courses[i].Region);
            writer.WriteInt32(_courses[i].StartDay);
            writer.WriteInt32(_courses[i].DueDay);
        }
    }

    private void LoadDojos(SimReader reader)
    {
        _courses.Clear();
        int count = reader.ReadInt32();
        for (int i = 0; i < count; i++)
        {
            int hero = reader.ReadInt32();
            var dojo = ContentId.Parse(reader.ReadString());
            int region = reader.ReadInt32();
            int start = reader.ReadInt32();
            int due = reader.ReadInt32();
            _courses.Add(new DojoCourse(hero, dojo, region, start, due));
        }
    }
}
