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
        "stone_footed" => Loc.T("돌발"),
        "forest_born" => Loc.T("숲태생"),
        "terrifying" => Loc.T("공포"),
        "amphibious" => Loc.T("물뭍"),
        "swift" => Loc.T("질주"),
        "elusive" => Loc.T("신출귀몰"),
        "giant" => Loc.T("거인"),
        "marsh_born" => Loc.T("늪태생"),
        _ => tag,
    };

    /// <summary>What a people's battle trait does, in a line.</summary>
    public static string UnitTraitRule(string tag) => tag switch
    {
        "stone_footed" => Loc.T("돌격의 충격을 받지 않고 언덕에서 더 세게 친다"),
        "forest_born" => Loc.T("숲에서 제 속도로 달리고 화살의 절반만 맞는다"),
        "terrifying" => Loc.T("이들 손에 쓰러진 병사는 아군 사기를 두 배로 꺾는다"),
        "amphibious" => Loc.T("여울과 늪, 깊은 물에서도 뭍처럼 움직이고 물속에서 더 강하다"),
        "swift" => Loc.T("열린 땅과 길에서 2할 더 빠르다"),
        "elusive" => Loc.T("화살이 3분의 1만큼 덜 맞는다"),
        "giant" => Loc.T("돌격에 밀리지 않지만 화살은 늘 맞는다"),
        "marsh_born" => Loc.T("늪과 여울을 뭍처럼 달리고 독침이 적의 사기를 깎는다"),
        _ => string.Empty,
    };

    /// <summary>Korean word for how a people regards a faction.</summary>
    public static string Standing(StandingBand band) => band switch
    {
        StandingBand.Hostile => Loc.T("적대"),
        StandingBand.Cold => Loc.T("냉담"),
        StandingBand.Neutral => Loc.T("무심"),
        StandingBand.Friendly => Loc.T("우호"),
        StandingBand.Sworn => Loc.T("맹약"),
        _ => band.ToString(),
    };

    public static string Marriage(string rule) => rule switch
    {
        "open" => Loc.T("사람과 혼인한다"),
        "rare" => Loc.T("사람과는 드물게 혼인한다"),
        "never" => Loc.T("사람과 혼인하지 않는다"),
        _ => rule,
    };

    public static string Post(CharacterPost post) => post switch
    {
        CharacterPost.Drifter => Loc.T("유랑"),
        CharacterPost.Child => Loc.T("아이"),
        CharacterPost.Courtier => Loc.T("신하"),
        CharacterPost.General => Loc.T("장수"),
        CharacterPost.Governor => Loc.T("총독"),
        CharacterPost.Ruler => Loc.T("군주"),
        CharacterPost.Prisoner => Loc.T("포로"),
        CharacterPost.Captain => Loc.T("부대장"),
        CharacterPost.Chief => Loc.T("두목"),
        CharacterPost.Companion => Loc.T("길벗"),
        _ => post.ToString(),
    };

    /// <summary>Why a companion and their hero parted, as the chronicle says it.</summary>
    public static string Parting(CompanionParting why) => why switch
    {
        CompanionParting.Dismissed => Loc.T("보냄"),
        CompanionParting.Unpaid => Loc.T("급료가 밀림"),
        CompanionParting.LeaderLost => Loc.T("주인을 잃음"),
        CompanionParting.Restless => Loc.T("발길 따라"),
        CompanionParting.Introduced => Loc.T("천거되어 입조"),
        CompanionParting.Spurned => Loc.T("사연을 외면당함"),
        _ => why.ToString(),
    };

    public static string Trait(CharacterTrait trait) => trait switch
    {
        CharacterTrait.Brave => Loc.T("용맹"),
        CharacterTrait.Cautious => Loc.T("신중"),
        CharacterTrait.Loyal => Loc.T("충직"),
        CharacterTrait.Ambitious => Loc.T("야심"),
        CharacterTrait.Greedy => Loc.T("탐욕"),
        CharacterTrait.Scholarly => Loc.T("학구"),
        CharacterTrait.Charming => Loc.T("매력"),
        CharacterTrait.Cruel => Loc.T("잔혹"),
        CharacterTrait.Pious => Loc.T("독실"),
        CharacterTrait.Wanderer => Loc.T("방랑"),
        CharacterTrait.Stubborn => Loc.T("고집"),
        CharacterTrait.Kind => Loc.T("인자"),
        _ => trait.ToString(),
    };

    public static string Ability(Ability ability) => ability switch
    {
        Sim.Campaign.People.Ability.Valour => Loc.T("무용"),
        Sim.Campaign.People.Ability.Wisdom => Loc.T("지략"),
        Sim.Campaign.People.Ability.Command => Loc.T("통솔"),
        Sim.Campaign.People.Ability.Governance => Loc.T("정치"),
        Sim.Campaign.People.Ability.Charm => Loc.T("매력"),
        _ => ability.ToString(),
    };

    /// <summary>"무55 지40 통60 정30 매45".</summary>
    public static string Abilities(Character person) =>
        Loc.F("무{0,2} 지{1,2} 통{2,2} 정{3,2} 매{4,2}", person.Valour, person.Wisdom, person.Command, person.Governance, person.Charm);

    public static string Traits(Character person) => $"{Trait(person.TraitA)}, {Trait(person.TraitB)}";

    public static string RankName(HouseRank rank) => rank switch
    {
        HouseRank.Royal => Loc.T("왕가"),
        HouseRank.Great => Loc.T("명문"),
        HouseRank.Notable => Loc.T("이름난 가문"),
        _ => Loc.T("평민"),
    };

    public static string MissionName(MissionKind kind) => kind switch
    {
        MissionKind.HuntOutlaws => Loc.T("도적 토벌"),
        MissionKind.DriveOut => Loc.T("침입자 축출"),
        MissionKind.Courier => Loc.T("심부름"),
        MissionKind.DeliverRelief => Loc.T("구호 물자 전달"),
        MissionKind.Escort => Loc.T("호위"),
        MissionKind.Introduce => Loc.T("천거"),
        _ => Loc.T("공략"),
    };

    /// <summary>Korean name of a companion's role in the company.</summary>
    public static string Role(CompanionRole role) => role switch
    {
        CompanionRole.Blade => Loc.T("검객"),
        CompanionRole.Counsel => Loc.T("책사"),
        CompanionRole.Lieutenant => Loc.T("부장"),
        CompanionRole.Steward => Loc.T("살림꾼"),
        _ => Loc.T("이야기꾼"),
    };

    /// <summary>What a companion's role does for the hero, in a line.</summary>
    public static string RoleRule(CompanionRole role) => role switch
    {
        CompanionRole.Blade => Loc.F("싸움에서 공격 +{0}%", CampaignWorld.BladeAttack),
        CompanionRole.Counsel => Loc.F("{0}일마다 스트레스 -1", CampaignWorld.CounselDays),
        CompanionRole.Lieutenant => Loc.F("싸움에서 방어 +{0}", CampaignWorld.LieutenantDefense),
        CompanionRole.Steward => Loc.F("길벗마다 하루 급료 -{0}", CampaignWorld.StewardSaving),
        _ => Loc.F("{0}일마다 명망 +1", CampaignWorld.BardDays),
    };

    public static string MissionStateName(MissionState state) => state switch
    {
        MissionState.Open => Loc.T("열림"),
        MissionState.Taken => Loc.T("진행 중"),
        MissionState.Done => Loc.T("완수"),
        MissionState.Failed => Loc.T("실패"),
        _ => Loc.T("거둠"),
    };

    /// <summary>A court rank when the culture names none of its own: 0 is no rank at all.</summary>
    public static string RankTitle(int rank) => rank switch
    {
        0 => Loc.T("무품"),
        1 => Loc.T("초급 관원"),
        2 => Loc.T("중급 관원"),
        3 => Loc.T("상급 관원"),
        4 => Loc.T("고관"),
        _ => Loc.T("최고관"),
    };

    public static string LawName(SuccessionLaw law) => law switch
    {
        SuccessionLaw.Elective => Loc.T("추대"),
        SuccessionLaw.Chosen => Loc.T("지명"),
        SuccessionLaw.Strongest => Loc.T("무용 계승"),
        SuccessionLaw.OpenBow => Loc.T("공개 활쏘기"),
        SuccessionLaw.LandedBow => Loc.T("성주 활쏘기"),
        SuccessionLaw.DucalJoust => Loc.T("공작 마상 시합"),
        SuccessionLaw.ChurchJoust => Loc.T("교단 천거를 더한 마상 시합"),
        _ => Loc.T("장자 계승"),
    };

    /// <summary>
    /// Picks the particle by the sound the word ends on: 범을, 비결를, 범이, 비결가. Closing brackets and quotes are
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

    public static string Object(string word) => Loc.IsEnglish ? word : word + Josa(word, "을", "를");

    public static string Subject(string word) => Loc.IsEnglish ? word : word + Josa(word, "이", "가");

    public static string With(string word) => Loc.IsEnglish ? word : word + Josa(word, "과", "와");

    public static string Topic(string word) => Loc.IsEnglish ? word : word + Josa(word, "은", "는");

    public static string StanceName(Stance stance) => stance switch
    {
        Stance.War => Loc.T("전쟁"),
        Stance.Alliance => Loc.T("동맹"),
        _ => Loc.T("평화"),
    };

    public static string ActionName(DiplomaticAction action) => action switch
    {
        DiplomaticAction.DeclareWar => Loc.T("선전포고"),
        DiplomaticAction.OfferPeace => Loc.T("화친"),
        DiplomaticAction.ProposeAlliance => Loc.T("동맹"),
        DiplomaticAction.BreakAlliance => Loc.T("동맹 파기"),
        DiplomaticAction.SendGift => Loc.T("선물"),
        DiplomaticAction.DemandTribute => Loc.T("조공 요구"),
        DiplomaticAction.DemandCession => Loc.T("할양 요구"),
        _ => Loc.T("몸값"),
    };

    public static string SlotName(ItemSlot slot) => slot switch
    {
        ItemSlot.Weapon => Loc.T("무기"),
        ItemSlot.Armour => Loc.T("갑옷"),
        ItemSlot.Mount => Loc.T("탈것"),
        ItemSlot.Trinket => Loc.T("패물"),
        _ => Loc.T("보물"),
    };

    public static string? WarBannerBonus(Item item) => CampaignWorld.WarBannerStitches(item) is int stitches
        ? Loc.F("승전 자수 {0}/{1}, 장착 시 휴식 사기 회복 +{2}%", stitches,
            CampaignWorld.WarBannerStitchLimit, stitches * CampaignWorld.WarBannerMoralePerStitch)
        : null;

    public static string TierName(int tier) => tier switch
    {
        1 => Loc.T("범품"),
        2 => Loc.T("명품"),
        3 => Loc.T("보물"),
        _ => Loc.T("신기"),
    };

    /// <summary>What an item does, short enough for a table cell: 무+2 공+12% 체+8% 방+2 속+5% 명망+12/년.</summary>
    public static string Effects(ItemDef def)
    {
        var parts = new List<string>();
        foreach ((string key, string label) in new[] { ("valour", Loc.T("무")), ("wisdom", Loc.T("지")), ("command", Loc.T("통")), ("governance", Loc.T("정")), ("charm", Loc.T("매")) })
        {
            if (def.Abilities.TryGetValue(key, out int shift) && shift != 0)
            {
                parts.Add($"{label}{shift:+0;-0}");
            }
        }

        if (def.AttackPercent != 0)
        {
            parts.Add(Loc.F("공{0:+0;-0}%", def.AttackPercent));
        }

        if (def.HpPercent != 0)
        {
            parts.Add(Loc.F("체{0:+0;-0}%", def.HpPercent));
        }

        if (def.Defense != 0)
        {
            parts.Add(Loc.F("방{0:+0;-0}", def.Defense));
        }

        if (def.SpeedPercent != 0)
        {
            parts.Add(Loc.F("속{0:+0;-0}%", def.SpeedPercent));
        }

        if (def.Prestige > 0)
        {
            parts.Add(Loc.F("명망+{0}/년", def.Prestige));
        }

        return parts.Count == 0 ? "—" : string.Join(" ", parts);
    }

    public static string Sex(Sex sex) => sex == Sim.Campaign.People.Sex.Female ? Loc.T("여") : Loc.T("남");
}
