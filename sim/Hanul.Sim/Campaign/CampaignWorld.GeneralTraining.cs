using Hanul.Sim.Battle;
using Hanul.Sim.Campaign.People;
using Hanul.Sim.Content;
using Hanul.Sim.Hashing;
using Hanul.Sim.Serialization;

namespace Hanul.Sim.Campaign;

public sealed record GeneralTraining(
    TrainingTechniqueDef Technique, SkillDef PracticeSkill, int Level, bool Learned, GeneralSkill? Replaces, int Slot);

public sealed partial class CampaignWorld
{
    private const uint GeneralTrainingTag = 0x4E525447; // GTRN
    private readonly SortedDictionary<int, ContentId> _learnedGeneralTechniques = new();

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
        return new GeneralTraining(technique, practice, SkillLevel(person.Id, technique.PracticeSkill),
            learned, slot < skills.Count ? skills[slot] : null, slot);
    }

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
    }

    private void LoadGeneralTraining(SimReader reader)
    {
        _learnedGeneralTechniques.Clear();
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
    }
}
