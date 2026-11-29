using System.Collections.Generic;
using Hanul.Sim.Campaign.People;

namespace Hanul.Client.Campaign;

/// <summary>Korean words for intrigue: plots, secrets, hooks, claims, factions, afflictions and legacies.</summary>
public static class IntrigueText
{
    public static string Scheme(SchemeKind kind) => kind switch
    {
        SchemeKind.Murder => "암살",
        SchemeKind.Seduce => "유혹",
        SchemeKind.Sway => "회유",
        SchemeKind.Fabricate => "명분 날조",
        _ => "첩보망",
    };

    public static string Secret(SecretKind kind) => kind switch
    {
        SecretKind.Murder => "살인",
        SecretKind.Lover => "밀통",
        SecretKind.Forgery => "문서 위조",
        SecretKind.Plot => "음모 발각",
        SecretKind.Embezzlement => "공금 횡령",
        _ => "반역 가담",
    };

    public static string Demand(HookDemand demand) => demand switch
    {
        HookDemand.Loyalty => "충성 강요",
        HookDemand.Silver => "은 갈취",
        _ => "출사 강요",
    };

    public static string Claim(ClaimKind kind) => kind switch
    {
        ClaimKind.Ancestral => "고토 회복",
        ClaimKind.Fabricated => "날조 명분",
        _ => "계승권",
    };

    public static string Faction(CourtFactionKind kind) => kind == CourtFactionKind.Claimant ? "옹립파" : "자립파";

    public static string Legacy(LegacyTrack track) => track switch
    {
        LegacyTrack.Martial => "무략",
        LegacyTrack.Intrigue => "책략",
        LegacyTrack.Blood => "혈통",
        LegacyTrack.Stewardship => "치세",
        _ => "인망",
    };

    public static string LegacyRule(LegacyTrack track) => track switch
    {
        LegacyTrack.Martial => "성년이 되는 자손의 무·통 +2/단계",
        LegacyTrack.Intrigue => "가문의 음모 +8, 음모 방어 +8/단계",
        LegacyTrack.Blood => "성년이 되는 자손의 모든 능력 +1/단계",
        LegacyTrack.Stewardship => "성년이 되는 자손의 정 +3/단계",
        _ => "식구의 충성 +3/단계, 스트레스가 빨리 풀린다",
    };

    public static string Afflictions(Affliction afflictions)
    {
        var names = new List<string>(3);
        if ((afflictions & Affliction.Melancholy) != 0)
        {
            names.Add("우울");
        }

        if ((afflictions & Affliction.Paranoia) != 0)
        {
            names.Add("의심병");
        }

        if ((afflictions & Affliction.Drink) != 0)
        {
            names.Add("폭음");
        }

        return names.Count == 0 ? "없음" : string.Join("·", names);
    }

    /// <summary>"평온", "긴장", "괴로움", "한계" by the stress level.</summary>
    public static string StressBand(int stress) => stress switch
    {
        < 25 => "평온",
        < 50 => "긴장",
        < 75 => "괴로움",
        _ => "한계",
    };
}
