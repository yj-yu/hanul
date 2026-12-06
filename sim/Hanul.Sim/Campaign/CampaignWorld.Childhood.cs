using Hanul.Sim.Campaign.People;
using Hanul.Sim.Content;
using Hanul.Sim.Core;
using Hanul.Sim.Hashing;
using Hanul.Sim.Serialization;

namespace Hanul.Sim.Campaign;

public enum ChildhoodExample : byte { Relief, Smithing, WaterJourney }
public enum ChildhoodResponse : byte { Unresolved, HearThem, GiveResponsibility }

public readonly record struct ChildhoodEpisode(int Child, int Parent, int Region, int Day, int Stage,
    ChildhoodExample Example, ChildhoodResponse Response = ChildhoodResponse.Unresolved, int Teacher = -1);

public sealed record ChildhoodLessonCommand : SimCommand
{
    public required int Child { get; init; }
    public required int Stage { get; init; }
    public required ChildhoodResponse Response { get; init; }
}

public sealed partial class CampaignWorld
{
    public const int FirstChildhoodAge = 8;
    public const int SecondChildhoodAge = 12;
    public const int HearChildHours = 3;
    public const int ResponsibilityHours = 2;
    public const int ResponsibilitySilver = 6;

    private const uint ChildhoodSaveTag = 0x444C4843; // CHLD
    private const int ChildhoodSaveVersion = 1;
    private static readonly ContentId SmithingSkill = ContentId.Parse("core:skill/smithing");
    private static readonly ContentId LettersSkill = ContentId.Parse("core:skill/letters");
    private readonly List<ChildhoodEpisode> _childhood = new();

    public IEnumerable<ChildhoodEpisode> ChildhoodOf(int child) => _childhood.Where(episode => episode.Child == child);

    public IEnumerable<ChildhoodEpisode> ChildhoodLessonsFor(int parent) => _childhood.Where(episode =>
        episode.Response == ChildhoodResponse.Unresolved && CharacterById(episode.Child) is { IsAlive: true } child
        && (child.Father == parent || child.Mother == parent) && ChildhoodStageOf(child) == episode.Stage);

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
            if (stage < 0 || _childhood.Any(episode => episode.Child == child.Id && episode.Stage == stage))
            {
                continue;
            }

            _childhood.Add(new ChildhoodEpisode(child.Id, parent.Id, region, Day, stage, example));
            _events.Add(new CampaignEvent(Tick, CampaignEventKind.ChildhoodWitnessed, region, -1, -1, parent.Faction,
                parent.Id, child.Id, Value: (int)example));
        }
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
        if (parent is null || index < 0 || ChildhoodLessonObstacle(parent, _childhood[index], command.Response) is not null)
        {
            return;
        }

        ChildhoodEpisode episode = _childhood[index];
        Character child = _people[episode.Child];
        _childhood[index] = episode with { Response = command.Response, Teacher = parent.Id };
        bool hearing = command.Response == ChildhoodResponse.HearThem;
        if (!hearing)
        {
            parent.Silver -= ResponsibilitySilver;
        }

        int hours = hearing ? HearChildHours : ResponsibilityHours;
        Life(parent).BusyUntil = Tick + hours * TicksPerHour;
        child.ChangeRelation(parent.Id, hearing ? 8 : 3);
        parent.ChangeRelation(child.Id, hearing ? 5 : 2);
        _events.Add(new CampaignEvent(Tick, CampaignEventKind.ChildhoodDiscussed, LocationOf(parent), -1, -1,
            parent.Faction, parent.Id, child.Id, Value: (int)episode.Example, Amount: (int)command.Response));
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
                        ChildhoodExample.Relief => Facet.Compassion,
                        ChildhoodExample.WaterJourney => Facet.Courage,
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
                    ContentId practice = episode.Example == ChildhoodExample.WaterJourney ? LettersSkill : SmithingSkill;
                    if (SkillIndex(practice) is int skill and >= 0)
                    {
                        Practise(child, skill, 6);
                    }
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
            hasher.Add(entry.Parent);
            hasher.Add(entry.Region);
            hasher.Add(entry.Day);
            hasher.Add(entry.Stage);
            hasher.Add((int)entry.Example);
            hasher.Add((int)entry.Response);
            hasher.Add(entry.Teacher);
        }
    }

    private void SaveChildhood(SimWriter writer)
    {
        if (_childhood.Count == 0)
        {
            return;
        }

        var block = new SimWriter();
        block.WriteInt32(ChildhoodSaveVersion);
        block.WriteInt32(_childhood.Count);
        foreach (ChildhoodEpisode entry in _childhood)
        {
            block.WriteInt32(entry.Child);
            block.WriteInt32(entry.Parent);
            block.WriteInt32(entry.Region);
            block.WriteInt32(entry.Day);
            block.WriteByte((byte)entry.Stage);
            block.WriteByte((byte)entry.Example);
            block.WriteByte((byte)entry.Response);
            block.WriteInt32(entry.Teacher);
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
        if (version != ChildhoodSaveVersion || count < 0 || count > _people.Count * 2)
        {
            throw new InvalidDataException("Invalid childhood snapshot section.");
        }

        var stages = new HashSet<(int, int)>();
        for (int i = 0; i < count; i++)
        {
            var entry = new ChildhoodEpisode(block.ReadInt32(), block.ReadInt32(), block.ReadInt32(), block.ReadInt32(),
                block.ReadByte(), (ChildhoodExample)block.ReadByte(), (ChildhoodResponse)block.ReadByte(), block.ReadInt32());
            if (CharacterById(entry.Child) is not { } child || CharacterById(entry.Parent) is not { } parent
                || !IsParent(parent, child) || (uint)entry.Region >= (uint)_regions.Length || entry.Stage > 1
                || !Enum.IsDefined(entry.Example) || !Enum.IsDefined(entry.Response) || !stages.Add((entry.Child, entry.Stage))
                || (entry.Response == ChildhoodResponse.Unresolved ? entry.Teacher != -1
                    : CharacterById(entry.Teacher) is not { } teacher || !IsParent(teacher, child)))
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
