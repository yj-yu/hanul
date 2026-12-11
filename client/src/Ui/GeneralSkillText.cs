using Hanul.Sim.Battle;
using Hanul.Sim.Campaign;
using Hanul.Sim.Core;
using Hanul.Sim.Content;

namespace Hanul.Client.Ui;

/// <summary>The combat values shared by the battle tooltip and the campaign loadout.</summary>
internal static class GeneralSkillText
{
    internal static string FogReload(int seconds) =>
        Loc.F("적 원거리 부대 재장전 중. 다음 사격까지 약 {0}초", seconds);

    public static string Effect(GeneralSkill skill) =>
        skill.Kind switch
        {
            GeneralSkillKind.Bind => Loc.F("아군 부대의 사기 +{0}, {1}초 동안 패주 방지", skill.Power, skill.Duration),
            GeneralSkillKind.Fervour => Loc.F("아군 부대의 사기 +{0}, 다음 공격을 즉시 준비", skill.Power),
            GeneralSkillKind.Terror => Loc.F("적 부대의 사기 −{0}", skill.Power),
            GeneralSkillKind.Fog => Loc.F("적 원거리 부대의 사격을 {0}초 동안 방해", skill.Duration),
            GeneralSkillKind.Sweep => Loc.F("주위의 적 병사와 장수를 공격, 위력 {0}", skill.Power),
            GeneralSkillKind.Bulwark => Loc.F("아군 병사가 {0}초 동안 받는 피해를 3분의 1 줄인다.", skill.Duration),
            GeneralSkillKind.FieldAid => Loc.F("아군 전열의 부상병이 체력을 최대 {0}씩 회복한다.", skill.Power),
            GeneralSkillKind.BreakCharge => Loc.F("적 부대의 돌격 보너스를 {0}초 동안 막는다.", skill.Duration),
            _ => string.Empty,
        };

    internal static int StaminaShortfall(GeneralAbilityStatus status, int stamina) =>
        Math.Max(0, status.StaminaCost - stamina);

    internal static string Readiness(GeneralAbilityStatus status, int stamina)
    {
        if (status.Blocker == GeneralAbilityBlocker.Unavailable)
            return Loc.T("사용할 수 없음");

        int shortfall = StaminaShortfall(status, stamina);
        string shortage = shortfall > 0 ? Loc.F("기력 {0} 부족", shortfall) : string.Empty;
        if (status.Blocker == GeneralAbilityBlocker.Cooldown)
        {
            int seconds = (status.CooldownTicks + SimClock.BattleTicksPerSecond - 1) / SimClock.BattleTicksPerSecond;
            string cooldown = Loc.F("재사용까지 {0}초", seconds);
            return shortage.Length == 0 ? cooldown : $"{cooldown}, {shortage}";
        }
        return shortage.Length == 0 ? Loc.T("사용 가능") : shortage;
    }

    public static string PracticeProgress(GeneralTraining training) =>
        Loc.F("수련 진척 {0}/{1}", Math.Min(training.Practice, training.RequiredPractice), training.RequiredPractice);

    public static string MasteryProgress(GeneralTraining training) => training.NextPracticeLevel == 0
        ? Loc.F("숙련 {0}단계", training.Signature.Rank)
        : Loc.F("숙련 {0}단계, {1} {2}단에서 다음 단계 ({3}/{4})",
            training.Signature.Rank, training.PracticeSkill.Names.Local(), training.NextPracticeLevel,
            training.Practice, training.NextPractice);

    public static string FieldPracticeProgress(GeneralTraining training, int earned, int maximum)
    {
        string points = Loc.F("이번 전투 수련 {0}/{1}점", earned, maximum);
        int remaining = training.NextPractice - training.Practice - earned;
        if (!training.Learned)
            return remaining <= 0
                ? Loc.F("{0}, 전투 뒤 {1} 습득 예상", points, training.Signature.Names.Local())
                : Loc.F("{0}, {1} 습득까지 {2}점", points, training.Signature.Names.Local(), remaining);
        string next = remaining <= 0 && training.NextMastery is { } mastery
            ? Loc.F("전투 뒤 숙련 {0}단계 예상", mastery.Rank)
            : Loc.F("다음 숙련까지 {0}점", Math.Max(0, remaining));
        return Loc.F("{0}, {1}", points, next);
    }

    public static string BattlePracticeGoal(GeneralTraining training)
    {
        if (training.NextPracticeLevel == 0)
            return Loc.F("숙련 {0}단계", training.Signature.Rank);

        int remaining = training.NextPractice - training.Practice;
        if (training.Signature.Kind == GeneralSkillKind.BreakCharge)
        {
            return remaining switch
            {
                1 => Loc.T("다음 숙련까지 1점. 돌격 피해를 한 번 줄이면 도달한다."),
                BattleTechniquePractice.MaxPoints => Loc.F("다음 숙련까지 {0}점. 이번 전투에서 돌격 피해를 {1}회 줄이면 도달한다.",
                    remaining, BattleTechniquePractice.ChargeHitsForMaxPoints),
                _ => Loc.F("다음 숙련까지 {0}점. 돌격 피해를 줄이면 수련 점수를 얻는다.", remaining),
            };
        }
        if (remaining <= BattleTechniquePractice.MaxPoints)
        {
            if (remaining <= 1)
                return Loc.T("다음 숙련까지 1점. 이번 전투에서 한 번 효과를 내면 도달한다.");
            return training.Signature.Kind switch
            {
                GeneralSkillKind.Bind or GeneralSkillKind.Fervour => Loc.F("다음 숙련까지 {0}점. {1}회 효과를 내거나 동요하는 아군을 한 번 진정시키면 도달한다.",
                    remaining, BattleTechniquePractice.EffectiveCastsForMaxPoints),
                GeneralSkillKind.Terror => Loc.F("다음 숙련까지 {0}점. {1}회 효과를 내거나, 보호받지 않는 적의 사기를 패주 기준 아래로 낮추면 도달한다.",
                    remaining, BattleTechniquePractice.EffectiveCastsForMaxPoints),
                GeneralSkillKind.FieldAid => Loc.F("다음 숙련까지 {0}점. {1}회 효과를 내거나, 한 번에 중상자 {2}명을 회복시키면 도달한다.",
                    remaining, BattleTechniquePractice.EffectiveCastsForMaxPoints, BattleWorld.FieldAidWoundsForDecisiveCast),
                _ => Loc.F("다음 숙련까지 {0}점. 이번 전투에서 {1}회 효과를 내면 도달한다.",
                    remaining, BattleTechniquePractice.EffectiveCastsForMaxPoints),
            };
        }

        return Loc.F("다음 숙련까지 {0}점. 전투에서 효과를 내면 수련 점수를 얻는다.", remaining);
    }

    public static string PracticeForecast(GeneralTraining training, ActivityDef lesson)
    {
        TechniquePracticePreview preview = training.PreviewPractice(lesson);
        string progress = Loc.F("수련 진척 {0}/{1} → {2}/{1}", preview.Before, preview.Target, PracticeAfter(preview));

        if (preview.Milestone == TechniqueMilestone.FurtherPractice)
        {
            return progress;
        }

        bool certain = preview.Milestone == TechniqueMilestone.Guaranteed;
        string outcome = training.Learned
            ? Loc.T(certain ? "한 번 수련하면 다음 숙련 단계에 오른다." : "이번 수련으로 다음 숙련 단계에 오를 수 있다.")
            : Loc.T(certain ? "한 번 수련하면 이 기술을 익힌다." : "이번 수련으로 이 기술을 익힐 수 있다.");
        string mastery = NextMasteryEffects(training);
        return mastery.Length > 0 ? $"{progress}  {outcome}\n{mastery}" : $"{progress}  {outcome}";
    }

    public static string PracticeResult(GeneralTraining training, TechniquePracticePreview preview) =>
        (training.Learned, preview.Milestone) switch
        {
            (false, TechniqueMilestone.Guaranteed) => Loc.T("이번에 습득"),
            (false, TechniqueMilestone.Possible) => Loc.T("습득 가능"),
            (true, TechniqueMilestone.Guaranteed) => Loc.T("다음 단계 확정"),
            (true, TechniqueMilestone.Possible) => Loc.T("다음 단계 가능"),
            _ => Loc.F("{0} → {1}", preview.Before, $"{PracticeAfter(preview)}/{preview.Target}"),
        };

    private static string PracticeAfter(TechniquePracticePreview preview) =>
        preview.MinimumAfter == preview.MaximumAfter ? preview.MinimumAfter.ToString()
            : Loc.F("{0}~{1}", preview.MinimumAfter, preview.MaximumAfter);

    public static string NextMasteryEffects(GeneralTraining training)
    {
        if (training.NextMastery is not { } next)
            return string.Empty;

        GeneralSkill before = training.Signature;
        List<string> changes = EffectChanges(before, next);
        if (next.Flourish != before.Flourish && Flourish(next) is { Length: > 0 } bonus)
            changes.Add(bonus);

        return changes.Count == 0 ? string.Empty
            : Loc.F("다음 숙련 단계에서 {0}", string.Join("  /  ", changes));
    }

    public static string Flourish(GeneralSkill skill) => skill.Flourish switch
    {
        SkillFlourish.Rally => Loc.T("숙련 효과로 아군의 사기가 더 오른다."),
        SkillFlourish.Ward => Loc.T("숙련 효과로 아군이 잠시 보호받는다."),
        SkillFlourish.SecondWind => Loc.T("숙련 효과로 자신의 기력을 일부 되찾는다."),
        SkillFlourish.Sting => Loc.T("숙련 효과로 아주 가까운 적 병사에게 한 번 더 피해를 준다."),
        _ => string.Empty,
    };

    public static string GrowthHeadline(CampaignEvent entry, GeneralSkill skill) =>
        entry.TechniqueAdvance is not null
            ? Loc.F("‘{0}’ 숙련 {1}단계", skill.Names.Local(), skill.Rank)
            : skill.Rank > 0
                ? Loc.F("새로 배운 무예 ‘{0}’, 숙련 {1}단계", skill.Names.Local(), skill.Rank)
                : Loc.F("새로 배운 무예 ‘{0}’", skill.Names.Local());

    public static string GrowthDetails(CampaignEvent entry, GeneralSkill skill) =>
        entry.TechniqueAdvance is { } advance ? AdvanceDetails(advance) : Effect(skill);

    public static string AdvanceDetails(TechniqueAdvance advance)
    {
        GeneralSkill before = advance.Previous;
        GeneralSkill after = advance.Current;
        if (after.Flourish != before.Flourish && Flourish(after) is { Length: > 0 } bonus)
            return bonus;

        return string.Join(", ", EffectChanges(before, after).Take(2));
    }

    public static string BattleProfileChanges(BattleTechniqueProfile profile, GeneralSkill current)
    {
        GeneralSkill previous = profile.ApplyTo(current);
        List<string> changes = EffectChanges(previous, current);
        if (current.Rank != previous.Rank)
            changes.Insert(0, Loc.F("숙련 {0} → {1}단계", previous.Rank, current.Rank));
        if (current.Flourish != previous.Flourish && Flourish(current) is { Length: > 0 } bonus)
            changes.Add(bonus);
        return changes.Count > 0 ? Loc.F("지난 전투와 비교, {0}", string.Join(", ", changes)) : string.Empty;
    }

    private static List<string> EffectChanges(GeneralSkill before, GeneralSkill after)
    {
        var changes = new List<string>(5);
        if (before.Power != after.Power && after.Kind is not (GeneralSkillKind.Fog or GeneralSkillKind.Bulwark or GeneralSkillKind.BreakCharge))
            changes.Add(Loc.F("위력 {0} → {1}", before.Power, after.Power));
        if (before.Duration != after.Duration && after.Kind is GeneralSkillKind.Bind or GeneralSkillKind.Fog
            or GeneralSkillKind.Bulwark or GeneralSkillKind.BreakCharge)
            changes.Add(Loc.F("지속 {0}초 → {1}초", before.Duration, after.Duration));
        if (before.Radius != after.Radius)
            changes.Add(Loc.F("반경 {0:0.#}칸 → {1:0.#}칸", before.Radius.ToDouble(), after.Radius.ToDouble()));
        if (before.Cooldown != after.Cooldown)
            changes.Add(Loc.F("재사용 {0}초 → {1}초", before.Cooldown, after.Cooldown));
        if (before.Stamina != after.Stamina)
            changes.Add(Loc.F("기력 소모 {0} → {1}", before.Stamina, after.Stamina));
        return changes;
    }

    public static string Terms(GeneralSkill skill) => Loc.F("기력 {0}, 재사용 {1}초, 반경 {2:0.#}칸",
        skill.Stamina, skill.Cooldown, skill.Radius.ToDouble());
}
