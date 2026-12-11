using Hanul.Sim.Campaign.People;
using Hanul.Sim.Content;
using Hanul.Sim.Core;
using Hanul.Sim.Hashing;
using Hanul.Sim.Serialization;

namespace Hanul.Sim.Campaign;

public enum ChildhoodExample : byte { Relief, Smithing, WaterJourney, HouseholdLedger, HousePeace }
public enum ChildhoodResponse : byte { Unresolved, HearThem, GiveResponsibility }
public enum SiblingReunionChoice : byte { None, Remember, WorkTogether, RememberOnRoad, SeekCounsel }

public readonly record struct ChildhoodEpisode(int Child, int Witness, int Region, int Day, int Stage,
    ChildhoodExample Example, ChildhoodResponse Response = ChildhoodResponse.Unresolved, int Teacher = -1,
    SiblingReunionChoice Reunion = SiblingReunionChoice.None);

public readonly record struct SiblingChildhoodLesson(int Teacher, int SourceStage, ChildhoodResponse Response);

public sealed record ChildhoodLessonCommand : SimCommand
{
    public required int Child { get; init; }
    public required int Stage { get; init; }
    public required ChildhoodResponse Response { get; init; }
    public ChildhoodExample? ExpectedExample { get; init; }
    public SiblingChildhoodLesson? SiblingLesson { get; init; }
}

public sealed partial class CampaignWorld
{
    public const int FirstChildhoodAge = 8;
    public const int SecondChildhoodAge = 12;
    private const int HouseholdLessonInterval = 7;
    private const int SiblingCareDelay = 2 * HouseholdLessonInterval;
    private const int HouseholdLessonAgeOffset = 2;
    private const int SiblingLedgerAgeOffset = HouseholdLessonAgeOffset + 1;
    public const int HearChildHours = 3;
    public const int ResponsibilityHours = 2;
    public const int ResponsibilitySilver = 6;

    private const uint ChildhoodSaveTag = 0x444C4843; // CHLD
    private const int ChildhoodSaveVersion = 2;
    private static readonly ContentId SmithingSkill = ContentId.Parse("core:skill/smithing");
    private static readonly ContentId LettersSkill = ContentId.Parse("core:skill/letters");
    private readonly List<ChildhoodEpisode> _childhood = new();

    public IEnumerable<ChildhoodEpisode> ChildhoodOf(int child) => _childhood.Where(episode => episode.Child == child);

    public IEnumerable<ChildhoodEpisode> ChildhoodLessonsFor(int parent) => _childhood.Where(episode =>
        episode.Response == ChildhoodResponse.Unresolved && CharacterById(episode.Child) is { IsAlive: true } child
        && (child.Father == parent || child.Mother == parent) && ChildhoodStageOf(child) == episode.Stage);

    /// <summary>The earlier resolved lesson that the child can draw on in the next stage.</summary>
    public ChildhoodEpisode? PriorChildhoodLesson(ChildhoodEpisode current)
    {
        if (current.Stage == 0)
            return null;

        foreach (ChildhoodEpisode lesson in _childhood)
        {
            if (lesson.Child == current.Child && lesson.Stage < current.Stage && lesson.Response != ChildhoodResponse.Unresolved)
                return lesson;
        }
        return null;
    }

    public int ChildhoodLessonHours(ChildhoodEpisode episode, int teacher, ChildhoodResponse response)
    {
        int hours = response == ChildhoodResponse.HearThem ? HearChildHours : ResponsibilityHours;
        return PriorChildhoodLesson(episode) is { } prior && prior.Teacher == teacher && prior.Response != response ? hours - 1 : hours;
    }

    public int ChildhoodStageOf(Character child)
    {
        int age = child.AgeAt(Day, DaysPerYear);
        return child.Post != CharacterPost.Child || age < FirstChildhoodAge || age >= Character.AdultAge ? -1
            : age < SecondChildhoodAge ? 0 : 1;
    }

    /// <summary>First day on which the current childhood stage's lessons will no longer be available.</summary>
    public int ChildhoodStageEndDay(Character child) => ChildhoodStageEndDay(child, ChildhoodStageOf(child));

    /// <summary>First day after a particular stage, even if the child has already grown past it.</summary>
    public int ChildhoodStageEndDay(Character child, int stage) => stage switch
    {
        0 => child.BirthDay + SecondChildhoodAge * DaysPerYear,
        1 => child.BirthDay + Character.AdultAge * DaysPerYear,
        _ => -1,
    };

    private void WitnessChildhood(Character parent, int region, ChildhoodExample example)
    {
        if (!parent.IsAlive || parent.Children == 0 || region < 0 || ChildhoodPlace(parent) != region)
        {
            return;
        }

        foreach (Character child in _people)
        {
            if (!IsParent(parent, child) || !child.IsAlive || child.Post != CharacterPost.Child
                || child.HeldBy >= 0 || IsJailed(child) || ChildhoodPlace(child) != region)
            {
                continue;
            }

            int stage = ChildhoodStageOf(child);
            if (stage < 0)
                continue;

            int existing = _childhood.FindIndex(episode => episode.Child == child.Id && episode.Stage == stage);
            // A more particular experience can replace an ordinary day that the family has not discussed yet.
            if (existing < 0 || _childhood[existing] is { Example: ChildhoodExample.HouseholdLedger, Response: ChildhoodResponse.Unresolved })
                RecordChildhood(parent, child, region, stage, example, existing);
        }
    }

    private void RecordChildhood(Character parent, Character child, int region, int stage, ChildhoodExample example, int existing = -1)
    {
        var episode = new ChildhoodEpisode(child.Id, parent.Id, region, Day, stage, example);
        if (existing < 0)
            _childhood.Add(episode);
        else
            _childhood[existing] = episode;

        _events.Add(new CampaignEvent(Tick, CampaignEventKind.ChildhoodWitnessed, region, -1, -1, parent.Faction,
            parent.Id, child.Id, Value: (int)example));
    }

    private void ChildhoodDaily(int day)
    {
        if (day <= 0 || day % HouseholdLessonInterval != 0)
            return;

        var recorded = _childhood.Select((episode, index) => (episode, index))
            .ToDictionary(item => (item.episode.Child, item.episode.Stage), item => item.index);
        ILookup<int, ChildhoodEpisode>? taughtLessons = null;
        foreach (Character child in _people)
        {
            if (!child.IsAlive || child.Post != CharacterPost.Child || child.HeldBy >= 0 || IsJailed(child))
                continue;

            int stage = ChildhoodStageOf(child);
            int startAge = stage == 0 ? FirstChildhoodAge : SecondChildhoodAge;
            if (stage < 0 || child.AgeAt(Day, DaysPerYear) < startAge + HouseholdLessonAgeOffset)
                continue;

            int existing = recorded.GetValueOrDefault((child.Id, stage), -1);
            if (existing >= 0 && (stage != 1 || _childhood[existing] is not
                { Example: ChildhoodExample.HouseholdLedger, Response: ChildhoodResponse.Unresolved }))
                continue;

            int region = ChildhoodPlace(child);
            if (region < 0 || !HasTown(region))
                continue;
            if (HouseholdTeacher(child, region) is { } parent)
            {
                ChildhoodExample example = stage == 1 && HasChildhoodWeddingStory(child, parent, region)
                    ? ChildhoodExample.HousePeace : ChildhoodExample.HouseholdLedger;
                if (existing < 0 || example == ChildhoodExample.HousePeace)
                    RecordChildhood(parent, child, region, stage, example, existing);
                continue;
            }

            // A local parent may simply be busy. Give the family another year before a sibling starts the ledger.
            if (existing >= 0 || child.AgeAt(Day, DaysPerYear) < startAge + SiblingLedgerAgeOffset
                || PlayerFamily(child) || ParentLivesHere(child.Father, region) || ParentLivesHere(child.Mother, region)
                || FindSibling(child, ChildhoodExample.HouseholdLedger, minimumRegard: 1) is not { } lesson)
                continue;

            int index = _childhood.Count;
            _childhood.Add(new ChildhoodEpisode(child.Id, lesson.Teacher, region, Day, stage, ChildhoodExample.HouseholdLedger));
            ResolveChildhoodLesson(index, _people[lesson.Teacher], child, lesson.Response);
        }

        for (int index = 0; index < _childhood.Count; index++)
        {
            ChildhoodEpisode episode = _childhood[index];
            if (episode.Response != ChildhoodResponse.Unresolved || Day - episode.Day < HouseholdLessonInterval
                || CharacterById(episode.Child) is not { IsAlive: true } child || ChildhoodStageOf(child) != episode.Stage
                || PlayerFamily(child))
                continue;

            int region = ChildhoodPlace(child);
            if (region < 0)
                continue;

            if (HouseholdTeacher(child, region) is not { } parent)
            {
                if (Day - episode.Day < SiblingCareDelay || !HasTown(region))
                    continue;

                if (FindSibling(child, episode.Example, minimumRegard: 0) is { } sibling)
                    ResolveChildhoodLesson(index, _people[sibling.Teacher], child, sibling.Response);
                continue;
            }

            Soul? soul = SoulOf(parent.Id);
            int practical = parent.Governance / 4 + (soul?.FacetOf(Facet.Honor) ?? 0);
            int reflective = parent.Wisdom / 4 + (soul?.FacetOf(Facet.Compassion) ?? 0);
            ChildhoodResponse response = practical > reflective && parent.Silver >= 2 * ResponsibilitySilver
                ? ChildhoodResponse.GiveResponsibility : ChildhoodResponse.HearThem;
            if (PresentChildhoodLessonObstacle(parent, child, response) is null)
                ResolveChildhoodLesson(index, parent, child, response);
        }

        SiblingChildhoodLesson? FindSibling(Character child, ChildhoodExample example, int minimumRegard)
        {
            // Newly completed lessons today belong to children and cannot produce an adult teacher on this pass.
            taughtLessons ??= _childhood.Where(source => source.Teacher >= 0
                && source.Response != ChildhoodResponse.Unresolved).ToLookup(source => source.Teacher);
            var householdLessons = taughtLessons[child.Father].Concat(taughtLessons[child.Mother]);
            return SiblingLessons(child, example, householdLessons)
                .Where(offer => !IsPlayerParent(offer.Teacher) && child.RelationWith(offer.Teacher) >= minimumRegard)
                .OrderByDescending(offer => child.RelationWith(offer.Teacher) + _people[offer.Teacher].RelationWith(child.Id))
                .ThenBy(offer => offer.Teacher)
                .Select(offer => (SiblingChildhoodLesson?)offer)
                .FirstOrDefault();
        }
    }

    private bool HasChildhoodWeddingStory(Character child, Character parent, int region)
    {
        int otherParent = child.Father == parent.Id ? child.Mother : child.Father;
        return CharacterById(otherParent) is { IsAlive: true } spouse && LifeStateObstacle(spouse) is null
            && ChildhoodPlace(spouse) == region
            && RememberedHouseWedding(parent, spouse) is not null;
    }

    private bool ParentLivesHere(int id, int region) =>
        CharacterById(id) is { IsAlive: true } parent && LocationOf(parent) == region;

    private bool PlayerFamily(Character child) => IsPlayerParent(child.Father) || IsPlayerParent(child.Mother);

    private bool IsPlayerParent(int id) =>
        CharacterById(id) is { IsAlive: true } parent && (IsHero(id) || parent.Post == CharacterPost.Ruler);

    private Character? HouseholdTeacher(Character child, int region)
    {
        Character? father = CharacterById(child.Father);
        Character? mother = CharacterById(child.Mother);
        bool Present(Character? parent) => parent is not null && LifeStateObstacle(parent) is null
            && ArmyById(parent.Army) is not { IsAlive: true, State: not ArmyState.Idle } && ChildhoodPlace(parent) == region;
        if (!Present(father))
            return Present(mother) ? mother : null;
        if (!Present(mother))
            return father;
        return child.RelationWith(father!.Id) >= child.RelationWith(mother!.Id) ? father : mother;
    }

    public string? ChildhoodLessonObstacle(Character parent, ChildhoodEpisode episode, ChildhoodResponse response)
    {
        ArgumentNullException.ThrowIfNull(parent);
        if (response is not (ChildhoodResponse.HearThem or ChildhoodResponse.GiveResponsibility)
            || episode.Response != ChildhoodResponse.Unresolved
            || CharacterById(episode.Child) is not { IsAlive: true } child || !IsParent(parent, child)
            || ChildhoodStageOf(child) != episode.Stage || !_childhood.Contains(episode))
        {
            return "state";
        }

        return PresentChildhoodLessonObstacle(parent, child, response);
    }

    /// <summary>Adult siblings who can pass on a lesson they received from this parent.</summary>
    public IEnumerable<SiblingChildhoodLesson> SiblingChildhoodLessons(Character parent, ChildhoodEpisode episode) =>
        ChildhoodLessonObstacle(parent, episode, ChildhoodResponse.HearThem) is null
            && CharacterById(episode.Child) is { } child
            ? SiblingLessons(child, episode.Example, _childhood.Where(source => source.Teacher == parent.Id))
            : Array.Empty<SiblingChildhoodLesson>();

    private IEnumerable<SiblingChildhoodLesson> SiblingLessons(Character child, ChildhoodExample example,
        IEnumerable<ChildhoodEpisode> householdLessons)
    {
        var lessons = householdLessons
            .Where(source => source.Example == example && source.Response != ChildhoodResponse.Unresolved
                && source.Child != child.Id)
            .GroupBy(source => source.Child)
            .Select(group => group.OrderByDescending(source => source.Stage).First())
            .OrderBy(source => source.Child);
        foreach (ChildhoodEpisode source in lessons)
        {
            if (CharacterById(source.Child) is { IsAlive: true } sibling
                && (sibling.Father == source.Teacher || sibling.Mother == source.Teacher)
                && sibling.Post != CharacterPost.Child && sibling.IsAdultAt(Day, DaysPerYear) && !IsHero(sibling.Id)
                && ArmyById(sibling.Army) is not { IsAlive: true, State: not ArmyState.Idle }
                && sibling.RelationWith(child.Id) >= 0 && sibling.RelationWith(source.Teacher) >= 0
                && PresentChildhoodLessonObstacle(sibling, child, source.Response) is null)
                yield return new SiblingChildhoodLesson(sibling.Id, source.Stage, source.Response);
        }
    }

    private static bool SharesParent(Character sibling, Character child) => sibling.Id != child.Id
        && ((sibling.Father >= 0 && sibling.Father == child.Father) || (sibling.Mother >= 0 && sibling.Mother == child.Mother));

    private string? PresentChildhoodLessonObstacle(Character parent, Character child, ChildhoodResponse response)
    {
        if (LifeStateObstacle(parent) is { } obstacle)
        {
            return obstacle;
        }

        int here = ChildhoodPlace(parent);
        if (here < 0 || child.HeldBy >= 0 || IsJailed(child) || ChildhoodPlace(child) != here)
        {
            return "family_apart";
        }

        return response == ChildhoodResponse.GiveResponsibility && parent.Silver < ResponsibilitySilver ? "silver" : null;
    }

    private void TeachChildhoodLesson(ChildhoodLessonCommand command)
    {
        Character? parent = CharacterById(HeroOf(command.PlayerId))
            ?? (ValidFaction(command.PlayerId) ? RulerOf(command.PlayerId) : null);
        int index = _childhood.FindIndex(e => e.Child == command.Child && e.Stage == command.Stage);
        if (parent is null || index < 0)
            return;

        ChildhoodEpisode episode = _childhood[index];
        if (command.ExpectedExample is { } expected && episode.Example != expected)
            return;

        Character teacher = parent;
        if (command.SiblingLesson is { } sibling)
        {
            if (command.Response != sibling.Response || !SiblingChildhoodLessons(parent, episode).Contains(sibling))
                return;

            teacher = _people[sibling.Teacher];
        }
        else if (ChildhoodLessonObstacle(parent, episode, command.Response) is not null)
            return;

        ResolveChildhoodLesson(index, teacher, _people[episode.Child], command.Response);
    }

    private void ResolveChildhoodLesson(int index, Character teacher, Character child, ChildhoodResponse response)
    {
        ChildhoodEpisode episode = _childhood[index];
        _childhood[index] = episode with { Response = response, Teacher = teacher.Id };
        bool hearing = response == ChildhoodResponse.HearThem;
        if (!hearing)
        {
            teacher.Silver -= ResponsibilitySilver;
        }

        int hours = ChildhoodLessonHours(episode, teacher.Id, response);
        Life(teacher).BusyUntil = Tick + hours * TicksPerHour;
        child.ChangeRelation(teacher.Id, hearing ? 8 : 3);
        teacher.ChangeRelation(child.Id, hearing ? 5 : 2);
        _events.Add(new CampaignEvent(Tick, CampaignEventKind.ChildhoodDiscussed, LocationOf(teacher), -1, -1,
            teacher.Faction, teacher.Id, child.Id, Value: (int)episode.Example, Amount: (int)response));
    }

    private void ApplyChildhood(Character child)
    {
        Soul? soul = SoulOf(child.Id);
        foreach (ChildhoodEpisode episode in ChildhoodOf(child.Id))
        {
            if (episode.Response == ChildhoodResponse.Unresolved)
            {
                continue;
            }

            bool hearing = episode.Response == ChildhoodResponse.HearThem;
            if (hearing)
            {
                child.Raise(Ability.Wisdom, 2);
                if (soul is not null)
                {
                    Facet lesson = episode.Example switch
                    {
                        ChildhoodExample.Relief or ChildhoodExample.HousePeace => Facet.Compassion,
                        ChildhoodExample.WaterJourney => Facet.Courage,
                        ChildhoodExample.HouseholdLedger => Facet.Temperance,
                        _ => Facet.Curiosity,
                    };
                    Drift(soul, lesson, 3);
                }
            }
            else
            {
                if (episode.Example == ChildhoodExample.Relief)
                {
                    child.Raise(Ability.Governance, 2);
                }
                else
                {
                    Practise(child, ChildhoodPracticeSkill(episode.Example), 6);
                }

                AddPrestige(HouseOf(child), 1);
                if (soul is not null)
                {
                    Drift(soul, Facet.Honor, 3);
                }
            }

            soul?.Remember(new Memory(Day, hearing ? MemoryKind.ChildhoodHeard : MemoryKind.ChildhoodTrusted,
                episode.Teacher, episode.Region, (int)episode.Example));
            _events.Add(new CampaignEvent(Tick, CampaignEventKind.ChildhoodApplied, episode.Region, -1, -1,
                child.Faction, episode.Teacher, child.Id, Value: (int)episode.Example, Amount: (int)episode.Response));
        }
    }

    public int ChildhoodPracticeSkill(ChildhoodExample example) => example switch
    {
        ChildhoodExample.Smithing => SkillIndex(SmithingSkill),
        ChildhoodExample.WaterJourney or ChildhoodExample.HousePeace => SkillIndex(LettersSkill),
        ChildhoodExample.HouseholdLedger => TradeSkill,
        _ => -1,
    };

    private int ChildhoodPlace(Character person)
    {
        Army? army = ArmyById(person.Army);
        if (person.TravelTo >= 0 || army is { State: ArmyState.InBattle })
        {
            return -1;
        }

        int region = army is { IsAlive: true } ? army.Node : LocationOf(person);
        return (uint)region < (uint)_regions.Length && !_sea[region] ? region : -1;
    }

    private static bool IsParent(Character parent, Character child) => child.Father == parent.Id || child.Mother == parent.Id;

    private void HashChildhood(StateHasher hasher)
    {
        if (_childhood.Count == 0)
        {
            return;
        }

        hasher.Add(ChildhoodSaveTag);
        hasher.Add(_childhood.Count);
        foreach (ChildhoodEpisode entry in _childhood)
        {
            hasher.Add(entry.Child);
            hasher.Add(entry.Witness);
            hasher.Add(entry.Region);
            hasher.Add(entry.Day);
            hasher.Add(entry.Stage);
            hasher.Add((int)entry.Example);
            hasher.Add((int)entry.Response);
            hasher.Add(entry.Teacher);
        }

        for (int i = 0; i < _childhood.Count; i++)
        {
            if (_childhood[i].Reunion == SiblingReunionChoice.None)
                continue;

            hasher.Add(ChildhoodSaveVersion);
            hasher.Add(i);
            hasher.Add((int)_childhood[i].Reunion);
        }
    }

    private void SaveChildhood(SimWriter writer)
    {
        if (_childhood.Count == 0)
        {
            return;
        }

        var block = new SimWriter();
        int version = _childhood.Any(entry => entry.Reunion != SiblingReunionChoice.None) ? ChildhoodSaveVersion : 1;
        block.WriteInt32(version);
        block.WriteInt32(_childhood.Count);
        foreach (ChildhoodEpisode entry in _childhood)
        {
            block.WriteInt32(entry.Child);
            block.WriteInt32(entry.Witness);
            block.WriteInt32(entry.Region);
            block.WriteInt32(entry.Day);
            block.WriteByte((byte)entry.Stage);
            block.WriteByte((byte)entry.Example);
            block.WriteByte((byte)entry.Response);
            block.WriteInt32(entry.Teacher);
            if (version >= 2)
                block.WriteByte((byte)entry.Reunion);
        }

        writer.WriteUInt32(ChildhoodSaveTag);
        writer.WriteBytes(block.WrittenMemory.Span);
    }

    private void LoadChildhood(SimReader reader)
    {
        _childhood.Clear();
        if (!reader.TryReadTag(ChildhoodSaveTag))
        {
            return;
        }

        var block = new SimReader(reader.ReadBytes());
        int version = block.ReadInt32();
        int count = block.ReadInt32();
        if (version is < 1 or > ChildhoodSaveVersion || count < 0 || count > _people.Count * 2)
        {
            throw new InvalidDataException("Invalid childhood snapshot section.");
        }

        var stages = new HashSet<(int, int)>();
        for (int i = 0; i < count; i++)
        {
            var entry = new ChildhoodEpisode(block.ReadInt32(), block.ReadInt32(), block.ReadInt32(), block.ReadInt32(),
                block.ReadByte(), (ChildhoodExample)block.ReadByte(), (ChildhoodResponse)block.ReadByte(), block.ReadInt32(),
                version >= 2 ? (SiblingReunionChoice)block.ReadByte() : SiblingReunionChoice.None);
            if (CharacterById(entry.Child) is not { } child || CharacterById(entry.Witness) is not { } witness
                || (!IsParent(witness, child) && !(entry.Example == ChildhoodExample.HouseholdLedger
                    && entry.Response != ChildhoodResponse.Unresolved && entry.Teacher == witness.Id && SharesParent(witness, child)))
                || (uint)entry.Region >= (uint)_regions.Length || entry.Stage > 1
                || !Enum.IsDefined(entry.Example) || !Enum.IsDefined(entry.Response) || !Enum.IsDefined(entry.Reunion)
                || (entry.Reunion != SiblingReunionChoice.None && (entry.Response == ChildhoodResponse.Unresolved
                    || CharacterById(entry.Teacher) is not { } sibling || !SharesParent(sibling, child)
                    || entry.Reunion == SiblingReunionChoice.WorkTogether && entry.Response != ChildhoodResponse.GiveResponsibility
                    || entry.Reunion == SiblingReunionChoice.SeekCounsel && entry.Response != ChildhoodResponse.HearThem))
                || !stages.Add((entry.Child, entry.Stage))
                || (entry.Response == ChildhoodResponse.Unresolved ? entry.Teacher != -1
                    : CharacterById(entry.Teacher) is not { } teacher || (!IsParent(teacher, child) && !SharesParent(teacher, child))))
            {
                throw new InvalidDataException("Invalid childhood episode.");
            }

            _childhood.Add(entry);
        }

        if (!block.EndOfData)
        {
            throw new InvalidDataException("Unexpected data in the childhood snapshot section.");
        }
    }
}
