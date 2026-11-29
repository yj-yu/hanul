using System.Collections.Generic;
using Hanul.Sim.Campaign;
using Hanul.Sim.Campaign.People;
using Hanul.Sim.Content;

namespace Hanul.Client.Campaign;

/// <summary>Korean words for the people system's enums, for the court screen and the chronicle.</summary>
public static class PeopleText
{
    /// <summary>Korean name of a people's battle trait tag.</summary>
    public static string UnitTrait(string tag) => tag switch
    {
        "stone_footed" => "돌발",
        "forest_born" => "숲태생",
        "terrifying" => "공포",
        "amphibious" => "물뭍",
        "swift" => "질주",
        "elusive" => "신출귀몰",
        "giant" => "거인",
        "marsh_born" => "늪태생",
        _ => tag,
    };

    /// <summary>What a people's battle trait does, in a line.</summary>
    public static string UnitTraitRule(string tag) => tag switch
    {
        "stone_footed" => "돌격의 충격을 받지 않고 언덕에서 더 세게 친다",
        "forest_born" => "숲에서 제 속도로 달리고 화살의 절반만 맞는다",
        "terrifying" => "이들 손에 쓰러진 병사는 아군 사기를 두 배로 꺾는다",
        "amphibious" => "여울·물·늪을 뭍처럼 달리고 물에서 더 세게 친다",
        "swift" => "열린 땅과 길에서 2할 더 빠르다",
        "elusive" => "화살이 3분의 1만큼 덜 맞는다",
        "giant" => "돌격에 밀리지 않지만 화살은 늘 맞는다",
        "marsh_born" => "늪과 여울을 뭍처럼 달리고 독침이 적의 사기를 깎는다",
        _ => string.Empty,
    };

    /// <summary>Korean word for how a people regards a faction.</summary>
    public static string Standing(StandingBand band) => band switch
    {
        StandingBand.Hostile => "적대",
        StandingBand.Cold => "냉담",
        StandingBand.Neutral => "무심",
        StandingBand.Friendly => "우호",
        StandingBand.Sworn => "맹약",
        _ => band.ToString(),
    };

    public static string Marriage(string rule) => rule switch
    {
        "open" => "사람과 혼인한다",
        "rare" => "사람과는 드물게 혼인한다",
        "never" => "사람과 혼인하지 않는다",
        _ => rule,
    };

    public static string Post(CharacterPost post) => post switch
    {
        CharacterPost.Drifter => "유랑",
        CharacterPost.Child => "아이",
        CharacterPost.Courtier => "신하",
        CharacterPost.General => "장수",
        CharacterPost.Governor => "총독",
        CharacterPost.Ruler => "군주",
        CharacterPost.Prisoner => "포로",
        CharacterPost.Captain => "부대장",
        CharacterPost.Chief => "두목",
        CharacterPost.Companion => "길벗",
        _ => post.ToString(),
    };

    /// <summary>Why a companion and their hero parted, as the chronicle says it.</summary>
    public static string Parting(CompanionParting why) => why switch
    {
        CompanionParting.Dismissed => "보냄",
        CompanionParting.Unpaid => "급료가 밀림",
        CompanionParting.LeaderLost => "주인을 잃음",
        CompanionParting.Restless => "발길 따라",
        CompanionParting.Introduced => "천거되어 입조",
        _ => why.ToString(),
    };

    public static string Trait(CharacterTrait trait) => trait switch
    {
        CharacterTrait.Brave => "용맹",
        CharacterTrait.Cautious => "신중",
        CharacterTrait.Loyal => "충직",
        CharacterTrait.Ambitious => "야심",
        CharacterTrait.Greedy => "탐욕",
        CharacterTrait.Scholarly => "학구",
        CharacterTrait.Charming => "매력",
        CharacterTrait.Cruel => "잔혹",
        CharacterTrait.Pious => "독실",
        CharacterTrait.Wanderer => "방랑",
        CharacterTrait.Stubborn => "고집",
        CharacterTrait.Kind => "인자",
        _ => trait.ToString(),
    };

    public static string Ability(Ability ability) => ability switch
    {
        Sim.Campaign.People.Ability.Valour => "무용",
        Sim.Campaign.People.Ability.Wisdom => "지략",
        Sim.Campaign.People.Ability.Command => "통솔",
        Sim.Campaign.People.Ability.Governance => "정치",
        Sim.Campaign.People.Ability.Charm => "매력",
        _ => ability.ToString(),
    };

    /// <summary>"무55 지40 통60 정30 매45".</summary>
    public static string Abilities(Character person) =>
        $"무{person.Valour,2} 지{person.Wisdom,2} 통{person.Command,2} 정{person.Governance,2} 매{person.Charm,2}";

    public static string Traits(Character person) => $"{Trait(person.TraitA)}·{Trait(person.TraitB)}";

    public static string RankName(HouseRank rank) => rank switch
    {
        HouseRank.Royal => "왕가",
        HouseRank.Great => "명문",
        HouseRank.Notable => "이름난 가문",
        _ => "평민",
    };

    public static string MissionName(MissionKind kind) => kind switch
    {
        MissionKind.HuntOutlaws => "도적 토벌",
        MissionKind.DriveOut => "침입자 축출",
        MissionKind.Courier => "심부름",
        MissionKind.Escort => "호위",
        MissionKind.Introduce => "천거",
        _ => "공략",
    };

    /// <summary>Korean name of a companion's role in the company.</summary>
    public static string Role(CompanionRole role) => role switch
    {
        CompanionRole.Blade => "검객",
        CompanionRole.Counsel => "책사",
        CompanionRole.Lieutenant => "부장",
        CompanionRole.Steward => "살림꾼",
        _ => "이야기꾼",
    };

    /// <summary>What a companion's role does for the hero, in a line.</summary>
    public static string RoleRule(CompanionRole role) => role switch
    {
        CompanionRole.Blade => $"싸움에서 공격 +{CampaignWorld.BladeAttack}%",
        CompanionRole.Counsel => $"{CampaignWorld.CounselDays}일마다 스트레스 -1",
        CompanionRole.Lieutenant => $"싸움에서 방어 +{CampaignWorld.LieutenantDefense}",
        CompanionRole.Steward => $"길벗마다 하루 급료 -{CampaignWorld.StewardSaving}",
        _ => $"{CampaignWorld.BardDays}일마다 명망 +1",
    };

    public static string MissionStateName(MissionState state) => state switch
    {
        MissionState.Open => "열림",
        MissionState.Taken => "진행 중",
        MissionState.Done => "완수",
        MissionState.Failed => "실패",
        _ => "거둠",
    };

    /// <summary>A court rank when the culture names none of its own: 0 is no rank at all.</summary>
    public static string RankTitle(int rank) => rank switch
    {
        0 => "무품",
        1 => "초급 관원",
        2 => "중급 관원",
        3 => "상급 관원",
        4 => "고관",
        _ => "최고관",
    };

    public static string LawName(SuccessionLaw law) => law switch
    {
        SuccessionLaw.Elective => "추대",
        SuccessionLaw.Chosen => "지명",
        SuccessionLaw.Strongest => "무용 계승",
        _ => "장자 계승",
    };

    /// <summary>
    /// Picks the particle by the sound the word ends on: 범을·비결를, 범이·비결가. Closing brackets and quotes are
    /// skipped, digits read as their Korean numerals, and anything else keeps the written "을(를)" form.
    /// </summary>
    public static string Josa(string word, string afterFinal, string afterVowel)
    {
        int i = (word ?? string.Empty).Length - 1;
        while (i >= 0 && ")]}\"'…》」 ".IndexOf(word![i]) >= 0)
        {
            i--;
        }

        if (i < 0)
        {
            return $"{afterFinal}({afterVowel})";
        }

        char last = word![i];
        if (last is >= '\uAC00' and <= '\uD7A3')
        {
            return (last - 0xAC00) % 28 != 0 ? afterFinal : afterVowel;
        }

        if (last is >= '0' and <= '9')
        {
            return "0136789".IndexOf(last) >= 0 ? afterFinal : afterVowel;
        }

        return $"{afterFinal}({afterVowel})";
    }

    public static string Object(string word) => word + Josa(word, "을", "를");

    public static string Subject(string word) => word + Josa(word, "이", "가");

    public static string With(string word) => word + Josa(word, "과", "와");

    public static string Topic(string word) => word + Josa(word, "은", "는");

    public static string StanceName(Stance stance) => stance switch
    {
        Stance.War => "전쟁",
        Stance.Alliance => "동맹",
        _ => "평화",
    };

    public static string ActionName(DiplomaticAction action) => action switch
    {
        DiplomaticAction.DeclareWar => "선전포고",
        DiplomaticAction.OfferPeace => "화친",
        DiplomaticAction.ProposeAlliance => "동맹",
        DiplomaticAction.BreakAlliance => "동맹 파기",
        DiplomaticAction.SendGift => "선물",
        _ => "몸값",
    };

    public static string SlotName(ItemSlot slot) => slot switch
    {
        ItemSlot.Weapon => "무기",
        ItemSlot.Armour => "갑옷",
        ItemSlot.Mount => "탈것",
        ItemSlot.Trinket => "패물",
        _ => "보물",
    };

    public static string TierName(int tier) => tier switch
    {
        1 => "범품",
        2 => "명품",
        3 => "보물",
        _ => "신기",
    };

    /// <summary>What an item does, short enough for a table cell: 무+2 공+12% 체+8% 방+2 속+5% 명망+12/년.</summary>
    public static string Effects(ItemDef def)
    {
        var parts = new List<string>();
        foreach ((string key, string label) in new[] { ("valour", "무"), ("wisdom", "지"), ("command", "통"), ("governance", "정"), ("charm", "매") })
        {
            if (def.Abilities.TryGetValue(key, out int shift) && shift != 0)
            {
                parts.Add($"{label}{shift:+0;-0}");
            }
        }

        if (def.AttackPercent != 0)
        {
            parts.Add($"공{def.AttackPercent:+0;-0}%");
        }

        if (def.HpPercent != 0)
        {
            parts.Add($"체{def.HpPercent:+0;-0}%");
        }

        if (def.Defense != 0)
        {
            parts.Add($"방{def.Defense:+0;-0}");
        }

        if (def.SpeedPercent != 0)
        {
            parts.Add($"속{def.SpeedPercent:+0;-0}%");
        }

        if (def.Prestige > 0)
        {
            parts.Add($"명망+{def.Prestige}/년");
        }

        return parts.Count == 0 ? "—" : string.Join(" ", parts);
    }

    public static string Sex(Sex sex) => sex == Sim.Campaign.People.Sex.Female ? "여" : "남";
}
