using Hanul.Sim.Campaign.People;

namespace Hanul.Client.Campaign;

/// <summary>Korean words for the people system's enums, for the court screen and the chronicle.</summary>
public static class PeopleText
{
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

    public static string Sex(Sex sex) => sex == Sim.Campaign.People.Sex.Female ? "여" : "남";
}
