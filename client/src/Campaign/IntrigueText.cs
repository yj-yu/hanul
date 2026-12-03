using System.Collections.Generic;
using Hanul.Sim.Campaign.People;

namespace Hanul.Client.Campaign;

/// <summary>Korean words for intrigue: plots, secrets, hooks, claims, factions, afflictions and legacies.</summary>
public static class IntrigueText
{
    public static string Scheme(SchemeKind kind) => kind switch
    {
        SchemeKind.Murder => Loc.T("암살"),
        SchemeKind.Seduce => Loc.T("유혹"),
        SchemeKind.Sway => Loc.T("회유"),
        SchemeKind.Fabricate => Loc.T("명분 날조"),
        _ => Loc.T("첩보망"),
    };

    public static string Secret(SecretKind kind) => kind switch
    {
        SecretKind.Murder => Loc.T("살인"),
        SecretKind.Lover => Loc.T("밀통"),
        SecretKind.Forgery => Loc.T("문서 위조"),
        SecretKind.Plot => Loc.T("음모 발각"),
        SecretKind.Embezzlement => Loc.T("공금 횡령"),
        SecretKind.HiddenFaith => Loc.T("숨은 신앙"),
        _ => Loc.T("반역 가담"),
    };

    public static string Demand(HookDemand demand) => demand switch
    {
        HookDemand.Loyalty => Loc.T("충성 강요"),
        HookDemand.Silver => Loc.T("은 갈취"),
        _ => Loc.T("출사 강요"),
    };

    public static string Claim(ClaimKind kind) => kind switch
    {
        ClaimKind.Ancestral => Loc.T("고토 회복"),
        ClaimKind.Fabricated => Loc.T("날조 명분"),
        ClaimKind.Holy => Loc.T("성전 명분"),
        _ => Loc.T("계승권"),
    };

    public static string Faction(CourtFactionKind kind) => kind == CourtFactionKind.Claimant ? Loc.T("옹립파") : Loc.T("자립파");

    public static string Legacy(LegacyTrack track) => track switch
    {
        LegacyTrack.Martial => Loc.T("무략"),
        LegacyTrack.Intrigue => Loc.T("책략"),
        LegacyTrack.Blood => Loc.T("혈통"),
        LegacyTrack.Stewardship => Loc.T("치세"),
        _ => Loc.T("인망"),
    };

    public static string LegacyRule(LegacyTrack track) => track switch
    {
        LegacyTrack.Martial => Loc.T("성년이 되는 자손의 무예와 통솔이 단계마다 2씩 증가"),
        LegacyTrack.Intrigue => Loc.T("가문의 음모 +8, 음모 방어 +8/단계"),
        LegacyTrack.Blood => Loc.T("성년이 되는 자손의 모든 능력 +1/단계"),
        LegacyTrack.Stewardship => Loc.T("성년이 되는 자손의 정 +3/단계"),
        _ => Loc.T("식구의 충성 +3/단계, 스트레스가 빨리 풀린다"),
    };

    public static string Afflictions(Affliction afflictions)
    {
        var names = new List<string>(3);
        if ((afflictions & Affliction.Melancholy) != 0)
        {
            names.Add(Loc.T("우울"));
        }

        if ((afflictions & Affliction.Paranoia) != 0)
        {
            names.Add(Loc.T("의심병"));
        }

        if ((afflictions & Affliction.Drink) != 0)
        {
            names.Add(Loc.T("폭음"));
        }

        return names.Count == 0 ? Loc.T("없음") : string.Join(", ", names);
    }

    /// <summary>"평온", "긴장", "괴로움", "한계" by the stress level.</summary>
    public static string StressBand(int stress) => stress switch
    {
        < 25 => Loc.T("평온"),
        < 50 => Loc.T("긴장"),
        < 75 => Loc.T("괴로움"),
        _ => Loc.T("한계"),
    };
}
