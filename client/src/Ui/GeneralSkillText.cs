using Hanul.Sim.Campaign;
using Hanul.Sim.Content;

namespace Hanul.Client.Ui;

/// <summary>The combat values shared by the battle tooltip and the campaign loadout.</summary>
internal static class GeneralSkillText
{
    public static string Effect(GeneralSkill skill) =>
        skill.Kind switch
        {
            GeneralSkillKind.Bind => Loc.F("아군 부대의 사기 +{0}, {1}초 동안 패주 방지", skill.Power, skill.Duration),
            GeneralSkillKind.Fervour => Loc.F("아군 부대의 사기 +{0}, 다음 공격을 즉시 준비", skill.Power),
            GeneralSkillKind.Terror => Loc.F("적 부대의 사기 −{0}", skill.Power),
            GeneralSkillKind.Fog => Loc.F("적 원거리 부대의 사격을 {0}초 동안 방해", skill.Duration),
            GeneralSkillKind.Sweep => Loc.F("주위의 적 병사와 장수를 공격, 위력 {0}", skill.Power),
            _ => string.Empty,
        };

    public static string PracticeProgress(GeneralTraining training) =>
        Loc.F("수련 진척 {0}/{1}", Math.Min(training.Practice, training.RequiredPractice), training.RequiredPractice);

    public static string Terms(GeneralSkill skill) => Loc.F("기력 {0}, 재사용 {1}초, 반경 {2:0.#}칸",
        skill.Stamina, skill.Cooldown, skill.Radius.ToDouble());
}
