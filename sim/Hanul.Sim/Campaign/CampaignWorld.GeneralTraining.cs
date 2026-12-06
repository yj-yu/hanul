using Hanul.Sim.Battle;
using Hanul.Sim.Campaign.People;
using Hanul.Sim.Content;
using Hanul.Sim.Core;
using Hanul.Sim.Hashing;
using Hanul.Sim.Serialization;

namespace Hanul.Sim.Campaign;

public enum TechniqueMilestone { FurtherPractice, Possible, Guaranteed }

public readonly record struct TechniquePracticePreview(int Before, int Target, int MinimumGain, int MaximumGain)
{
    public int MinimumAfter => Math.Max(0, Before + MinimumGain);
    public int MaximumAfter => Math.Max(0, Before + MaximumGain);
    public TechniqueMilestone Milestone => Target <= 0 || MaximumGain <= 0 || MaximumAfter < Target
        ? TechniqueMilestone.FurtherPractice
        : MinimumGain > 0 && MinimumAfter >= Target ? TechniqueMilestone.Guaranteed : TechniqueMilestone.Possible;
}

public sealed record GeneralTraining(
    TrainingTechniqueDef Technique, SkillDef PracticeSkill, int Level, bool Learned, bool Equipped,
    GeneralSkill Signature, GeneralSkill? Replaces, int Slot, Facet Aptitude, int Practice)
{
    public int RequiredPractice => LifeRecord.LevelPractice[Technique.RequiredLevel];
    public int NextPracticeLevel => Learned
        ? Signature.Rank < SkillPaths.MaxRank ? PracticeLevel(Technique.RequiredLevel, Signature.Rank + 1) : 0
        : Technique.RequiredLevel;
    public int NextPractice => LifeRecord.LevelPractice[NextPracticeLevel];
    public GeneralSkill? NextMastery { get; init; }

    public TechniquePracticePreview PreviewPractice(ActivityDef lesson)
    {
        var (minimum, maximum) = lesson.PracticeGain(PracticeSkill.Id);
        return new TechniquePracticePreview(Practice, NextPractice, minimum, maximum);
    }

    internal static int PracticeRank(int requiredLevel, int level)
    {
        for (int rank = SkillPaths.MaxRank; rank > 0; rank--)
        {
            if (level >= PracticeLevel(requiredLevel, rank))
                return rank;
        }

        return 0;
    }

    private static int PracticeLevel(int requiredLevel, int rank) =>
        Math.Min(LifeRecord.MaxLevel, requiredLevel + (rank == SkillPaths.MaxRank ? 4 : rank));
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
        bool learned = _learnedGeneralTechniques.TryGetValue(person.Id, out ContentId learnedId);
        return TrainingFor(person, learned ? FindTechniquePath(learnedId) : AptitudePath(person), learned);
    }

    /// <summary>Training choices for the strongest aptitude, or just the signature once a commander learns one.</summary>
    public IEnumerable<GeneralTraining> GeneralTrainingOptionsOf(Character person)
    {
        if (_learnedGeneralTechniques.TryGetValue(person.Id, out ContentId learned))
        {
            if (TrainingFor(person, FindTechniquePath(learned), learned: true) is { } signature)
                yield return signature;
            yield break;
        }

        if (AptitudePath(person) is not { } aptitude)
            yield break;
        foreach (SkillPathDef path in PracticePaths(aptitude))
        {
            if (TrainingFor(person, path, learned: false) is { } option)
                yield return option;
        }
    }

    public GeneralTraining? GeneralTrainingForPractice(Character person, ContentId practice) =>
        GeneralTrainingOptionsOf(person).FirstOrDefault(training => training.PracticeSkill.Id == practice);

    public GeneralTraining? GeneralTrainingForLesson(Character person, ActivityDef lesson) =>
        GeneralTrainingOptionsOf(person).FirstOrDefault(training => training.NextPracticeLevel > 0
            && lesson.PracticeGain(training.PracticeSkill.Id).Max > 0);

    private IEnumerable<SkillPathDef> PracticePaths(SkillPathDef aptitude)
    {
        yield return aptitude;
        foreach (SkillPathDef path in _content.SkillPathList)
        {
            if (path.PracticeAlternative && path.Facet == aptitude.Facet)
                yield return path;
        }
    }

    private GeneralTraining? TrainingFor(Character person, SkillPathDef? path, bool learned)
    {
        if (path?.Technique is not { } technique || !_content.TryGetSkill(technique.PracticeSkill, out SkillDef? practice) || practice is null)
        {
            return null;
        }

        ContentId culture = ArmyLedBy(person.Id)?.Culture ?? person.Culture;
        IReadOnlyList<GeneralSkill> skills = BattleSetup.GeneralStatsOf(_content, culture).Skills;
        int slot = TechniqueSlot(skills, technique.Skill);
        int rank = SkillPaths.RankFor(person.Victories);
        GeneralSkill? replaces = slot < skills.Count ? GrowCultureSkill(person, skills[slot], slot, rank) : null;
        int progress = TechniquePractice(person, technique);
        int level = LifeRecord.LevelOf(progress);
        GeneralSkill signature = GrowTechnique(path, technique, rank, progress);
        return new GeneralTraining(technique, practice, level,
            learned, learned && (replaces is null || !_preferCultureSkill.Contains(person.Id)), signature, replaces, slot, path.Facet, progress)
        {
            NextMastery = learned && signature.Rank < SkillPaths.MaxRank
                ? GrowSkill(technique.Skill, path, signature.Rank + 1)
                : null,
        };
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

    private SkillPathDef? LearnedTechniquePath(Character person) =>
        _learnedGeneralTechniques.TryGetValue(person.Id, out ContentId learned)
            ? FindTechniquePath(learned) : null;

    private SkillPathDef? FindTechniquePath(ContentId id) => _content.SkillPathList.FirstOrDefault(path => path.Id == id);

    private int TechniquePractice(Character person, TrainingTechniqueDef technique)
    {
        int index = SkillIndex(technique.PracticeSkill);
        return LifeOf(person.Id) is { } life && index >= 0 && index < life.Practice.Length
            ? life.Practice[index] : 0;
    }

    private static int TechniqueRank(TrainingTechniqueDef technique, int victoryRank, int practice) =>
        Math.Max(victoryRank, GeneralTraining.PracticeRank(technique.RequiredLevel, LifeRecord.LevelOf(practice)));

    private static GeneralSkill GrowTechnique(SkillPathDef path, TrainingTechniqueDef technique, int victoryRank, int practice) =>
        GrowSkill(technique.Skill, path, TechniqueRank(technique, victoryRank, practice));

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

        IReadOnlyList<SkillPathDef> paths = _content.CultureSkillPaths;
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

        foreach (SkillPathDef path in _content.SkillPathList)
        {
            int score = soul.FacetOf(path.Facet);
            if (path.TechniqueOnly && !path.PracticeAlternative && score > bestScore)
            {
                best = path;
                bestScore = score;
            }
        }

        return best;
    }

    private void UpdateGeneralTechniqueAfterPractice(Character person, int practicedSkill, int previous, int practice)
    {
        int previousLevel = LifeRecord.LevelOf(previous);
        int level = LifeRecord.LevelOf(practice);
        if (level == 0)
            return;

        if (_learnedGeneralTechniques.ContainsKey(person.Id))
        {
            if (level > previousLevel && IsHero(person.Id)
                && LearnedTechniquePath(person) is { Technique: { } learned } path
                && SkillList[practicedSkill].Id == learned.PracticeSkill)
            {
                int victoryRank = SkillPaths.RankFor(person.Victories);
                NoteTechniqueAdvance(person, path, learned,
                    TechniqueRank(learned, victoryRank, previous), TechniqueRank(learned, victoryRank, practice));
            }
            return;
        }

        if (AptitudePath(person) is not { } aptitude)
            return;

        ContentId practiceSkill = SkillList[practicedSkill].Id;
        foreach (SkillPathDef path in PracticePaths(aptitude))
        {
            if (path.Technique is not { } technique || technique.PracticeSkill != practiceSkill || level < technique.RequiredLevel)
                continue;

            _learnedGeneralTechniques.Add(person.Id, path.Id);
            if (IsHero(person.Id))
            {
                int rank = TechniqueRank(technique, SkillPaths.RankFor(person.Victories), practice);
                _events.Add(new CampaignEvent(Tick, CampaignEventKind.GeneralTechniqueLearned, LocationOf(person),
                    -1, -1, person.Faction, person.Id, Amount: rank, TechniqueName: technique.Skill.Names));
            }
            return;
        }
    }

    internal void CreditCharacterVictory(Character person)
    {
        int previous = SkillPaths.RankFor(person.Victories);
        person.Victories++;
        int rank = SkillPaths.RankFor(person.Victories);
        if (rank > previous && IsHero(person.Id) && LearnedTechniquePath(person) is { Technique: { } technique } path)
        {
            int practice = TechniquePractice(person, technique);
            NoteTechniqueAdvance(person, path, technique,
                TechniqueRank(technique, previous, practice), TechniqueRank(technique, rank, practice));
        }
    }

    private void NoteTechniqueAdvance(Character person, SkillPathDef path, TrainingTechniqueDef technique, int previous, int rank)
    {
        if (rank <= previous)
            return;

        var advance = new TechniqueAdvance(GrowSkill(technique.Skill, path, previous), GrowSkill(technique.Skill, path, rank));
        _events.Add(new CampaignEvent(Tick, CampaignEventKind.GeneralTechniqueAdvanced, LocationOf(person),
            -1, -1, person.Faction, person.Id, TechniqueAdvance: advance));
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
