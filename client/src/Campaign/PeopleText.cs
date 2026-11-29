using Hanul.Sim.Campaign;
using Hanul.Sim.Campaign.People;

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
        _ => post.ToString(),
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

    public static string LawName(SuccessionLaw law) => law switch
    {
        SuccessionLaw.Elective => "추대",
        SuccessionLaw.Chosen => "지명",
        SuccessionLaw.Strongest => "무용 계승",
        _ => "장자 계승",
    };

    public static string Sex(Sex sex) => sex == Sim.Campaign.People.Sex.Female ? "여" : "남";
}
