using Hanul.Sim.Battle;
using Hanul.Sim.Campaign.People;
using Hanul.Sim.Content;
using Hanul.Sim.Core;
using Hanul.Sim.Hashing;
using Hanul.Sim.Serialization;

namespace Hanul.Sim.Campaign;

public sealed record GeneralTraining(
    TrainingTechniqueDef Technique, SkillDef PracticeSkill, int Level, bool Learned, bool Equipped,
    GeneralSkill Signature, GeneralSkill? Replaces, int Slot, Facet Aptitude, int Practice)
{
    public int RequiredPractice => LifeRecord.LevelPractice[Technique.RequiredLevel];
}

public sealed record SetGeneralTechniqueCommand : SimCommand
{
    public required bool Equipped { get; init; }
}

public sealed partial class CampaignWorld
{
    private const uint GeneralTrainingTag = 0x4E525447; // GTRN
    private const uint CultureSkillLoadoutTag = 0x4F4C4353; // SCLO
    private readonly SortedDictionary<int, ContentId> _learnedGeneralTechniques = new();
    private readonly SortedSet<int> _preferCultureSkill = new();

    /// <summary>The signature skill this person can learn, or has already learned, and where it fits.</summary>
    public GeneralTraining? GeneralTrainingOf(Character person)
    {
        bool learned = _learnedGeneralTechniques.TryGetValue(person.Id, out ContentId learnedPath);
        SkillPathDef? path = learned
            ? _content.SkillPathList.FirstOrDefault(p => p.Id == learnedPath)
            : AptitudePath(person);
        if (path?.Technique is not { } technique || !_content.TryGetSkill(technique.PracticeSkill, out SkillDef? practice) || practice is null)
        {
            return null;
        }

        ContentId culture = ArmyLedBy(person.Id)?.Culture ?? person.Culture;
        IReadOnlyList<GeneralSkill> skills = BattleSetup.GeneralStatsOf(_content, culture).Skills;
        int slot = TechniqueSlot(skills, technique.Skill);
        int rank = SkillPaths.RankFor(person.Victories);
        GeneralSkill? replaces = slot < skills.Count ? GrowCultureSkill(person, skills[slot], slot, rank) : null;
        GeneralSkill signature = GrowSkill(technique.Skill, path, rank);
        int skillIndex = SkillIndex(technique.PracticeSkill);
        int progress = LifeOf(person.Id) is { } life && skillIndex >= 0 && skillIndex < life.Practice.Length
            ? life.Practice[skillIndex] : 0;
        return new GeneralTraining(technique, practice, LifeRecord.LevelOf(progress),
            learned, learned && (replaces is null || !_preferCultureSkill.Contains(person.Id)), signature, replaces, slot, path.Facet, progress);
    }

    private void SetGeneralTechnique(SetGeneralTechniqueCommand command)
    {
        int id = HeroOf(command.PlayerId);
        if (!IsHero(id) || CharacterById(id) is not { IsAlive: true } hero
            || GeneralTrainingOf(hero) is not { Learned: true, Replaces: not null })
        {
            return;
        }

        if (command.Equipped)
        {
            _preferCultureSkill.Remove(id);
        }
        else
        {
            _preferCultureSkill.Add(id);
        }
    }

    private GeneralSkill GrowCultureSkill(Character person, GeneralSkill skill, int slot, int rank) =>
        GrowSkill(skill, rank > 0 ? SkillPathOf(person, skill.Kind, slot) : null, rank);

    private static GeneralSkill GrowSkill(GeneralSkill skill, SkillPathDef? path, int rank) =>
        path is not null && rank > 0 ? SkillPaths.Apply(skill, path, rank) : skill;

    private SkillPathDef? AptitudePath(Character person)
    {
        if (SoulOf(person.Id) is not { Tempered: true } soul)
        {
            return null;
        }

        IReadOnlyList<SkillPathDef> paths = _content.SkillPathList;
        SkillPathDef? best = null;
        int bestScore = int.MinValue;
        // Start at a different path for tied facets, without consuming campaign randomness.
        for (int offset = 0; offset < paths.Count; offset++)
        {
            SkillPathDef path = paths[(person.Id + offset) % paths.Count];
            int score = soul.FacetOf(path.Facet);
            if (path.Technique is not null && score > bestScore)
            {
                best = path;
                bestScore = score;
            }
        }

        return best;
    }

    private void TryLearnGeneralTechnique(Character person, int practicedSkill, int practice)
    {
        if (practice < LifeRecord.LevelPractice[1] || _learnedGeneralTechniques.ContainsKey(person.Id))
        {
            return;
        }

        if (AptitudePath(person) is { Technique: { } technique } path
            && SkillList[practicedSkill].Id == technique.PracticeSkill
            && LifeRecord.LevelOf(practice) >= technique.RequiredLevel)
        {
            _learnedGeneralTechniques.Add(person.Id, path.Id);
            if (IsHero(person.Id))
            {
                _events.Add(new CampaignEvent(Tick, CampaignEventKind.GeneralTechniqueLearned, LocationOf(person),
                    -1, -1, person.Faction, person.Id, TechniqueName: technique.Skill.Names));
            }
        }
    }

    private static int TechniqueSlot(IReadOnlyList<GeneralSkill> skills, GeneralSkill technique)
    {
        // Replace a matching kind first to avoid two independent cooldowns for the same tactic.
        for (int slot = skills.Count - 1; slot >= 0; slot--)
        {
            if (skills[slot].Kind == technique.Kind)
            {
                return slot;
            }
        }

        return Math.Min(skills.Count, GeneralArchetype.MaxSkills - 1);
    }

    private void HashGeneralTraining(StateHasher hasher)
    {
        if (_learnedGeneralTechniques.Count == 0)
        {
            return;
        }

        hasher.Add(GeneralTrainingTag);
        hasher.Add(_learnedGeneralTechniques.Count);
        foreach (var (person, path) in _learnedGeneralTechniques)
        {
            hasher.Add(person);
            hasher.Add(path.Value);
        }

        if (_preferCultureSkill.Count > 0)
        {
            hasher.Add(CultureSkillLoadoutTag);
            hasher.Add(_preferCultureSkill.Count);
            foreach (int person in _preferCultureSkill)
            {
                hasher.Add(person);
            }
        }
    }

    private void SaveGeneralTraining(SimWriter writer)
    {
        if (_learnedGeneralTechniques.Count == 0)
        {
            return;
        }

        writer.WriteUInt32(GeneralTrainingTag);
        writer.WriteInt32(_learnedGeneralTechniques.Count);
        foreach (var (person, path) in _learnedGeneralTechniques)
        {
            writer.WriteInt32(person);
            writer.WriteString(path.Value);
        }

        if (_preferCultureSkill.Count > 0)
        {
            writer.WriteUInt32(CultureSkillLoadoutTag);
            writer.WriteInt32(_preferCultureSkill.Count);
            foreach (int person in _preferCultureSkill)
            {
                writer.WriteInt32(person);
            }
        }
    }

    private void LoadGeneralTraining(SimReader reader)
    {
        _learnedGeneralTechniques.Clear();
        _preferCultureSkill.Clear();
        if (!reader.TryReadTag(GeneralTrainingTag))
        {
            return;
        }

        int count = reader.ReadInt32();
        if (count < 0 || count > _people.Count)
        {
            throw new InvalidDataException("Invalid general training count.");
        }

        for (int i = 0; i < count; i++)
        {
            int person = reader.ReadInt32();
            string path = reader.ReadString();
            if (CharacterById(person) is null || !ContentId.TryParse(path, out ContentId id)
                || id.Category != "skillpath" || !_learnedGeneralTechniques.TryAdd(person, id))
            {
                throw new InvalidDataException("Invalid learned general technique.");
            }
        }

        if (!reader.TryReadTag(CultureSkillLoadoutTag))
        {
            return;
        }

        int preferences = reader.ReadInt32();
        if (preferences < 0 || preferences > _learnedGeneralTechniques.Count)
        {
            throw new InvalidDataException("Invalid general loadout count.");
        }

        for (int i = 0; i < preferences; i++)
        {
            int person = reader.ReadInt32();
            if (!_learnedGeneralTechniques.ContainsKey(person) || !_preferCultureSkill.Add(person))
            {
                throw new InvalidDataException("Invalid general loadout preference.");
            }
        }
    }
}
