using Hanul.Sim.Campaign.People;
using Hanul.Sim.Content;

namespace Hanul.Sim.Campaign;

public readonly record struct IndependentSchoolLesson(int Teacher, int Student, int Region, int Day, Ability Ability);

public sealed partial class CampaignWorld
{
    private const int TeachAwayDays = 90;
    private const int InterestedInLessons = 20;
    private static readonly ContentId PublicSchool = ContentId.Parse("core:structure/school");
    private static readonly ContentId VillageSchool = ContentId.Parse("core:venture/village_school");
    private static readonly ContentId ArmsSchool = ContentId.Parse("core:venture/martial_school");

    public IndependentSchoolLesson? SchoolLessonAt(int region)
    {
        IndependentSchoolLesson? recent = null;
        foreach (DailyRecord record in _daily.Values)
        {
            foreach (int id in record.Disciples)
            {
                if (SoulOf(id) is not { } soul || SchoolJourney(soul) is not { Kind: MemoryKind.IndependentLessonGiven } lesson
                    || lesson.Region != region)
                {
                    continue;
                }

                if (recent is not { } last || lesson.Day > last.Day || (lesson.Day == last.Day && id < last.Teacher))
                {
                    recent = new IndependentSchoolLesson(id, lesson.Other, region, lesson.Day, (Ability)lesson.Value);
                }
            }
        }

        return recent;
    }

    private void RememberDiscipleLesson(Character pupil, Character master, int where)
    {
        if (pupil.Follows != master.Id || SoulOf(pupil.Id) is not { } soul || SchoolJourney(soul) is not null)
        {
            return;
        }

        soul.Remember(new Memory(Day, MemoryKind.LearnedFromMaster, master.Id, where, 0));
    }

    private void RememberDiscipleParting(Character pupil, Character? master, int where)
    {
        if (master is null || (uint)where >= (uint)_regions.Length || _sea[where]
            || SoulOf(pupil.Id) is not { } soul || SchoolJourney(soul) is not { Kind: MemoryKind.LearnedFromMaster } lesson
            || lesson.Other != master.Id)
        {
            return;
        }

        soul.Remember(new Memory(Day, MemoryKind.TeachingOnOwn, master.Id, where, 0));
    }

    private void RememberDiscipleSchoolArrival(CampaignEvent arrival)
    {
        if (CharacterById(arrival.CharacterA) is not { } teacher || teacher.Region != arrival.Region
            || !Mingles(teacher) || SoulOf(teacher.Id) is not { } soul
            || SchoolJourney(soul) is not { Kind: MemoryKind.TeachingOnOwn or MemoryKind.ReachedIndependentSchool } journey
            || DepartureOf(soul) is not { } departure || arrival.Region == departure.Region
            || arrival.Region == journey.Region || Day - departure.Day > TeachAwayDays)
        {
            return;
        }

        if (TownHas(arrival.Region, StructureIndexOf(PublicSchool)) || SchoolVentureAt(arrival.Region) is not null)
        {
            soul.Remember(new Memory(Day, MemoryKind.ReachedIndependentSchool, journey.Other, arrival.Region, 0));
        }
    }

    private void HoldIndependentSchoolLessons(List<int>?[] byRegion)
    {
        foreach (DailyRecord record in _daily.Values)
        {
            foreach (int id in record.Disciples)
            {
                if (CharacterById(id) is not { } teacher || !Mingles(teacher) || IsBusy(teacher)
                    || SoulOf(id) is not { } soul || SchoolJourney(soul) is not { Kind: MemoryKind.ReachedIndependentSchool } journey
                    || DepartureOf(soul) is not { } departure || Day - departure.Day > TeachAwayDays
                    || teacher.Region != journey.Region
                    || (uint)journey.Region >= (uint)byRegion.Length || byRegion[journey.Region] is not { Count: > 1 } locals)
                {
                    continue;
                }

                TeachAtIndependentSchool(teacher, soul, journey.Region, locals);
            }
        }
    }

    private void TeachAtIndependentSchool(Character teacher, Soul teacherSoul, int region, IReadOnlyList<int> locals)
    {
        Venture? school = SchoolVentureAt(region);
        if (school is null && !TownHas(region, StructureIndexOf(PublicSchool)))
        {
            return;
        }

        foreach (int id in locals)
        {
            Character student = _people[id];
            if (student.Id == teacher.Id || IsBusy(student) || SoulOf(id) is not { } studentSoul
                || (AimOf(student)?.Kind != AimKind.Learning && studentSoul.FacetOf(Facet.Curiosity) < InterestedInLessons)
                || student.RelationWith(teacher.Id) < 0 || teacher.RelationWith(student.Id) < 0
                || HadIndependentLessonToday(studentSoul))
            {
                continue;
            }

            int ability = TeachableAbility(student, teacher);
            if (ability < 0)
            {
                continue;
            }

            student.Raise((Ability)ability, 1);
            student.ChangeRelation(teacher.Id, LessonRegard);
            teacherSoul.Remember(new Memory(Day, MemoryKind.IndependentLessonGiven, student.Id, region, ability));
            studentSoul.Remember(new Memory(Day, MemoryKind.LearnedAtIndependentSchool, teacher.Id, region, ability));
            int seatsFilled = 0;
            if (school is not null && school.Members < VentureList[school.Def].MembersPerLevel * school.Level)
            {
                school.Members++;
                seatsFilled = 1;
            }

            _events.Add(new CampaignEvent(Tick, CampaignEventKind.IndependentSchoolLessonHeld, region, -1, -1, -1,
                teacher.Id, student.Id, Value: ability, Amount: seatsFilled));
            return;
        }
    }

    private Venture? SchoolVentureAt(int region)
    {
        foreach (Venture venture in _ventures)
        {
            if (venture.Region != region)
            {
                continue;
            }

            ContentId type = VentureList[venture.Def].Id;
            if (type == VillageSchool || type == ArmsSchool)
            {
                return venture;
            }
        }
        return null;
    }

    private bool HadIndependentLessonToday(Soul pupil)
    {
        for (int i = pupil.Memories.Count - 1; i >= 0 && pupil.Memories[i].Day == Day; i--)
        {
            if (pupil.Memories[i].Kind == MemoryKind.LearnedAtIndependentSchool)
            {
                return true;
            }
        }
        return false;
    }

    private static Memory? DepartureOf(Soul pupil)
    {
        for (int i = pupil.Memories.Count - 1; i >= 0; i--)
        {
            if (pupil.Memories[i].Kind == MemoryKind.TeachingOnOwn)
            {
                return pupil.Memories[i];
            }
        }
        return null;
    }

    private static Memory? SchoolJourney(Soul pupil)
    {
        for (int i = pupil.Memories.Count - 1; i >= 0; i--)
        {
            Memory memory = pupil.Memories[i];
            if (memory.Kind is MemoryKind.LearnedFromMaster or MemoryKind.TeachingOnOwn
                or MemoryKind.ReachedIndependentSchool or MemoryKind.IndependentLessonGiven)
            {
                return memory;
            }
        }
        return null;
    }
}
