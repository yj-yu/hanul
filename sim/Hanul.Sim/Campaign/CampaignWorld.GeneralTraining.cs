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
    private const uint TechniqueRepertoireTag = 0x52504552; // REPR
    private readonly SortedDictionary<int, ContentId> _learnedGeneralTechniques = new();
    private readonly SortedDictionary<int, SortedSet<ContentId>> _additionalTechniques = new();
    private readonly SortedSet<int> _preferCultureSkill = new();

    /// <summary>The signature skill this person can learn, or has already learned, and where it fits.</summary>
    public GeneralTraining? GeneralTrainingOf(Character person)
    {
        bool learned = _learnedGeneralTechniques.TryGetValue(person.Id, out ContentId learnedId);
        return TrainingFor(person, learned ? FindTechniquePath(learnedId) : AptitudePath(person), learned);
    }

    /// <summary>Known signatures and the lessons suited to this commander's aptitudes.</summary>
    public IEnumerable<GeneralTraining> GeneralTrainingOptionsOf(Character person)
    {
        foreach (SkillPathDef path in LearnedTechniquePaths(person))
        {
            if (TrainingFor(person, path, learned: true) is { } signature)
                yield return signature;
        }

        foreach (SkillPathDef path in UnlearnedTechniquePaths(person))
        {
            if (TrainingFor(person, path, learned: false) is { } option)
                yield return option;
        }
    }

    public IEnumerable<(ContentId Path, GeneralTraining Training)> LearnedTechniquesOf(Character person)
    {
        foreach (SkillPathDef path in LearnedTechniquePaths(person))
        {
            if (TrainingFor(person, path, learned: true) is { } training)
                yield return (path.Id, training);
        }
    }

    public bool KnowsTechnique(Character person, ContentId path) =>
        (_learnedGeneralTechniques.TryGetValue(person.Id, out ContentId first) && first == path
            || _additionalTechniques.TryGetValue(person.Id, out var others) && others.Contains(path))
        && FindTechniquePath(path)?.Technique is not null;

    public (GeneralTraining Training, int Points)? BattleTechniqueGain(int commander, ContentId culture, BattleTechniquePractice effort)
    {
        if (effort.Points is < 1 or > BattleTechniquePractice.MaxPoints
            || CharacterById(commander) is not { IsAlive: true } person)
            return null;

        foreach (SkillPathDef path in LearnedTechniquePaths(person))
        {
            if (path.Technique?.Skill.Id != effort.Skill || TrainingFor(person, path, learned: true) is not { NextPracticeLevel: > 0 } training)
                continue;
            return (training, Math.Min(effort.Points, LifeRecord.LevelPractice[LifeRecord.MaxLevel] - training.Practice));
        }

        foreach (GeneralSkill standard in BattleSetup.GeneralStatsOf(_content, culture).Skills)
        {
            if (standard.Id != effort.Skill)
                continue;

            foreach (SkillPathDef path in UnlearnedTechniquePaths(person))
            {
                if (path.Technique?.Skill.Kind == standard.Kind
                    && TrainingFor(person, path, learned: false) is { Practice: > 0 } student
                    && student.Practice < student.RequiredPractice)
                    return (student, 1);
            }
        }
        return null;
    }

    public IEnumerable<(BattleTechniquePractice Effort, GeneralTraining Training, int Points)> BattleTechniqueGains(
        int commander, ContentId culture, int side, IReadOnlyList<BattleTechniquePractice> practice)
    {
        var studied = new HashSet<ContentId>();
        foreach (BattleTechniquePractice effort in practice)
        {
            if (effort.Army == side && BattleTechniqueGain(commander, culture, effort) is { } gain
                && studied.Add(gain.Training.PracticeSkill.Id))
                yield return (effort, gain.Training, gain.Points);
        }
    }

    public IReadOnlyList<BattleTechniquePractice> EligibleBattleTechniquePractice(PendingBattle battle, IReadOnlyList<BattleTechniquePractice> practice)
    {
        if (practice.Count == 0)
            return practice;

        return Eligible(ArmyById(battle.ArmyA), 0).Concat(Eligible(ArmyById(battle.ArmyB), 1)).ToArray();

        IEnumerable<BattleTechniquePractice> Eligible(Army? army, int side) => army is null ? []
            : BattleTechniqueGains(army.General, army.Culture, side, practice).Select(gain => gain.Effort);
    }

    private void ApplyBattleTechniquePractice(int region, int generalA, int generalB, ContentId cultureA, ContentId cultureB,
        IReadOnlyList<BattleTechniquePractice> practice)
    {
        if (practice.Count == 0)
            return;

        // Use the paths available before applying any of this battle's practice.
        var gains = BattleTechniqueGains(generalA, cultureA, 0, practice)
            .Concat(BattleTechniqueGains(generalB, cultureB, 1, practice)).ToArray();
        foreach (var (effort, training, points) in gains)
        {
            int commander = effort.Army == 0 ? generalA : generalB;
            Character person = CharacterById(commander)!;
            Practise(person, SkillIndex(training.PracticeSkill.Id), points);
            if (IsHero(commander))
                _events.Add(new CampaignEvent(Tick, CampaignEventKind.GeneralTechniquePractised, region,
                    -1, -1, person.Faction, commander, Amount: points, TechniqueName: training.Signature.Names));
        }
    }


    public GeneralTraining? GeneralTrainingForPractice(Character person, ContentId practice, string? preferredTechnique = null)
    {
        var choices = GeneralTrainingOptionsOf(person).Where(training => training.PracticeSkill.Id == practice);
        if (preferredTechnique is null)
            return choices.FirstOrDefault();
        return choices.OrderByDescending(training => training.Signature.Id == preferredTechnique).FirstOrDefault();
    }

    public GeneralTraining? GeneralTrainingForLesson(Character person, ActivityDef lesson) =>
        GeneralTrainingOptionsOf(person).Where(training => training.NextPracticeLevel > 0
            && lesson.PracticeGain(training.PracticeSkill.Id).Max > 0)
            .OrderByDescending(training => training.PreviewPractice(lesson).Milestone)
            .ThenBy(training => training.Learned).FirstOrDefault();

    private IEnumerable<SkillPathDef> UnlearnedTechniquePaths(Character person)
    {
        if (AptitudePath(person) is not { } aptitude)
            yield break;

        bool experienced = _learnedGeneralTechniques.ContainsKey(person.Id);
        var practiceSkills = new HashSet<ContentId>(LearnedTechniquePaths(person)
            .Where(path => path.Technique is not null).Select(path => path.Technique!.PracticeSkill));
        var paths = PracticePaths(aptitude);
        if (experienced && AptitudePath(person, aptitude.Facet) is { } supporting)
            paths = paths.Concat(PracticePaths(supporting));
        foreach (SkillPathDef path in paths)
        {
            if (path.Technique is { } technique && practiceSkills.Add(technique.PracticeSkill))
                yield return path;
        }
    }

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
            learned, learned && _learnedGeneralTechniques.GetValueOrDefault(person.Id) == path.Id
                && (replaces is null || !_preferCultureSkill.Contains(person.Id)), signature, replaces, slot, path.Facet, progress)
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

    private IEnumerable<SkillPathDef> LearnedTechniquePaths(Character person)
    {
        if (LearnedTechniquePath(person) is { } first)
            yield return first;
        if (_additionalTechniques.TryGetValue(person.Id, out var others))
        {
            foreach (ContentId id in others)
            {
                if (FindTechniquePath(id) is { } other)
                    yield return other;
            }
        }
    }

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

    private SkillPathDef? AptitudePath(Character person, Facet? exclude = null)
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
            if (path.Facet != exclude && path.Technique is not null && score > bestScore)
            {
                best = path;
                bestScore = score;
            }
        }

        foreach (SkillPathDef path in _content.SkillPathList)
        {
            int score = soul.FacetOf(path.Facet);
            if (path.Facet != exclude && path.TechniqueOnly && !path.PracticeAlternative && score > bestScore)
            {
                best = path;
                bestScore = score;
            }
        }

        return best;
    }

    private void CommanderPracticeDaily()
    {
        foreach (Army army in _armies)
        {
            if (army.State == ArmyState.Idle && army.Node >= 0 && HasTown(army.Node)
                && (army.Faction < 0 || _regions[army.Node].Owner == army.Faction)
                && CharacterById(army.General) is { IsAlive: true } general && (Day + general.Id) % 5 == 0)
                PractiseNpcCommander(general);
        }
    }

    internal void PractiseNpcCommander(Character general)
    {
        if (IsHero(general.Id) || LifeStateObstacle(general) is not null)
            return;

        IReadOnlyList<int> halls = DojosAt(LocationOf(general));
        GeneralTraining? option = GeneralTrainingOptionsOf(general)
            .Where(training => training.NextPracticeLevel > 0 && (ActivityList.Any(lesson => !lesson.Story && !lesson.Crime
                    && lesson.PracticeGain(training.PracticeSkill.Id).Max > 0 && ActivityObstacle(general, lesson) is null)
                || halls.Any(index => DojoDefs[index].Curriculum?.Skill == training.PracticeSkill.Id)))
            .OrderBy(training => training.Learned)
            .ThenBy(training => Math.Max(0, training.NextPractice - training.Practice)).FirstOrDefault();
        if (option is not null)
            Practise(general, SkillIndex(option.PracticeSkill.Id), 2);
    }

    private void UpdateGeneralTechniqueAfterPractice(Character person, int practicedSkill, int previous, int practice)
    {
        int previousLevel = LifeRecord.LevelOf(previous);
        int level = LifeRecord.LevelOf(practice);
        if (level == 0)
            return;

        ContentId practiceSkill = SkillList[practicedSkill].Id;
        if (LearnedTechniquePaths(person).FirstOrDefault(path => path.Technique?.PracticeSkill == practiceSkill) is { Technique: { } learned } known)
        {
            if (level > previousLevel && IsHero(person.Id))
            {
                int victoryRank = SkillPaths.RankFor(person.Victories);
                NoteTechniqueAdvance(person, known, learned,
                    TechniqueRank(learned, victoryRank, previous), TechniqueRank(learned, victoryRank, practice));
            }
            return;
        }

        foreach (SkillPathDef path in UnlearnedTechniquePaths(person))
        {
            if (path.Technique is not { } technique || technique.PracticeSkill != practiceSkill || level < technique.RequiredLevel)
                continue;

            if (!_learnedGeneralTechniques.TryAdd(person.Id, path.Id))
            {
                if (!_additionalTechniques.TryGetValue(person.Id, out var others))
                    _additionalTechniques[person.Id] = others = new SortedSet<ContentId>();
                others.Add(path.Id);
            }
            if (IsHero(person.Id))
            {
                int rank = TechniqueRank(technique, SkillPaths.RankFor(person.Victories), practice);
                _events.Add(new CampaignEvent(Tick, CampaignEventKind.GeneralTechniqueLearned, LocationOf(person),
                    -1, -1, person.Faction, person.Id, Amount: rank, TechniqueName: technique.Skill.Names,
                    TechniqueLearned: GrowSkill(technique.Skill, path, rank)));
            }
            return;
        }
    }

    internal void CreditCharacterVictory(Character person)
    {
        int previous = SkillPaths.RankFor(person.Victories);
        person.Victories++;
        int rank = SkillPaths.RankFor(person.Victories);
        if (rank <= previous || !IsHero(person.Id))
            return;
        foreach (SkillPathDef path in LearnedTechniquePaths(person))
        {
            if (path.Technique is not { } technique)
                continue;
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

    /// <summary>Edits two signature slots without dropping a learned technique when it moves to the other slot.</summary>
    public BattleTechniqueChoice? ChooseDeploymentSlot(Army army, int slot, ContentId? selected, ContentId? current, ContentId? other)
    {
        if ((uint)slot >= GeneralArchetype.MaxSkills)
            return null;

        if (selected.HasValue && selected == other)
            other = current;

        BattleTechniqueChoice choice = selected is { } path ? new(army.Id, true, path, slot, other)
            : other is { } kept ? new(army.Id, true, kept, 1 - slot)
            : new(army.Id, false);
        return FitsTechniqueChoice(army, choice) ? choice : null;
    }

    /// <summary>Rebuilds the recorded loadout in its original order if the commander can still field it.</summary>
    public BattleTechniqueChoice? RecallTechniqueChoice(Army army, SavedBattleReview review)
    {
        if (review.TechniqueUses.Count is 0 or > GeneralArchetype.MaxSkills || army.General != review.Commander
            || CharacterById(army.General) is not { IsAlive: true } commander)
            return null;

        var learned = LearnedTechniquesOf(commander).ToArray();
        ContentId? PathAt(int slot) => slot < review.TechniqueUses.Count
            ? learned.Where(option => option.Training.Signature.Id == review.TechniqueUses[slot].Skill)
                .Select(option => (ContentId?)option.Path).FirstOrDefault()
            : null;

        ContentId? first = PathAt(0);
        ContentId? second = PathAt(1);
        BattleTechniqueChoice choice = first is { } primary ? new(army.Id, true, primary, 0, second)
            : second is { } secondary ? new(army.Id, true, secondary, 1)
            : new(army.Id, false);
        if (!FitsTechniqueChoice(army, choice))
            return null;

        var skills = GeneralStatsFor(army, choice.EquipSignature, choice.SignaturePath, choice.SignatureSlot, choice.SecondSignaturePath).Skills;
        return skills.Select(skill => skill.Id).SequenceEqual(review.TechniqueUses.Select(use => use.Skill), StringComparer.Ordinal)
            ? choice : null;
    }

    public bool FitsTechniqueChoice(Army army, BattleTechniqueChoice choice)
    {
        if (choice.ArmyId != army.Id)
            return false;
        if (choice.SignaturePath is not { } path)
            return choice.SignatureSlot is null && choice.SecondSignaturePath is null;
        if (!choice.EquipSignature || CharacterById(army.General) is not { IsAlive: true } general
            || !KnowsTechnique(general, path) || FindTechniquePath(path)?.Technique is not { } technique)
            return false;

        if (choice.SecondSignaturePath is { } second)
        {
            return choice.SignatureSlot is >= 0 and < GeneralArchetype.MaxSkills && KnowsTechnique(general, second)
                && FindTechniquePath(second)?.Technique is { } other && technique.Skill.Kind != other.Skill.Kind;
        }

        return choice.SignatureSlot is not int slot
            || CanPlaceSignature(BattleSetup.GeneralStatsOf(_content, army.Culture).Skills, technique.Skill, slot);
    }

    internal static bool CanPlaceSignature(IReadOnlyList<GeneralSkill> skills, GeneralSkill technique, int slot)
    {
        int standard = TechniqueSlot(skills, technique);
        if (slot == standard)
            return true;
        // Fill an empty slot first and never give two copies of a tactic independent cooldowns.
        return skills.Count == GeneralArchetype.MaxSkills && (uint)slot < (uint)skills.Count
            && skills[standard].Kind != technique.Kind;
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
        if (_additionalTechniques.Count > 0)
        {
            hasher.Add(TechniqueRepertoireTag);
            hasher.Add(_additionalTechniques.Count);
            foreach (var (person, paths) in _additionalTechniques)
            {
                hasher.Add(person);
                hasher.Add(paths.Count);
                foreach (ContentId path in paths)
                    hasher.Add(path.Value);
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
        if (_additionalTechniques.Count > 0)
        {
            writer.WriteUInt32(TechniqueRepertoireTag);
            writer.WriteInt32(_additionalTechniques.Count);
            foreach (var (person, paths) in _additionalTechniques)
            {
                writer.WriteInt32(person);
                writer.WriteInt32(paths.Count);
                foreach (ContentId path in paths)
                    writer.WriteString(path.Value);
            }
        }
    }

    private void LoadGeneralTraining(SimReader reader)
    {
        _learnedGeneralTechniques.Clear();
        _preferCultureSkill.Clear();
        _additionalTechniques.Clear();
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

        if (reader.TryReadTag(CultureSkillLoadoutTag))
        {
            int preferences = reader.ReadInt32();
            if (preferences < 0 || preferences > _learnedGeneralTechniques.Count)
            {
                throw new InvalidDataException("Invalid general loadout count.");
            }
            for (int i = 0; i < preferences; i++)
            {
                int person = reader.ReadInt32();
                if (!_learnedGeneralTechniques.ContainsKey(person) || !_preferCultureSkill.Add(person))
                    throw new InvalidDataException("Invalid general loadout preference.");
            }
        }

        if (!reader.TryReadTag(TechniqueRepertoireTag))
            return;
        int commanders = reader.ReadInt32();
        if (commanders < 0 || commanders > count)
            throw new InvalidDataException("Invalid technique repertoire count.");
        for (int i = 0; i < commanders; i++)
        {
            int person = reader.ReadInt32();
            int size = reader.ReadInt32();
            var paths = new SortedSet<ContentId>();
            if (size is < 1 or > 1024 || !_learnedGeneralTechniques.TryGetValue(person, out ContentId first)
                || !_additionalTechniques.TryAdd(person, paths))
                throw new InvalidDataException("Invalid technique repertoire.");
            for (int j = 0; j < size; j++)
            {
                if (!ContentId.TryParse(reader.ReadString(), out ContentId path) || path.Category != "skillpath"
                    || path == first || !paths.Add(path))
                    throw new InvalidDataException("Invalid additional technique.");
            }
        }
    }
}
