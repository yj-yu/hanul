using Hanul.Sim.Campaign.People;
using Hanul.Sim.Content;
using Hanul.Sim.Core;

namespace Hanul.Sim.Campaign;

public readonly record struct TeaHouseLessonQuote(int Venture, int Mentor, int Region, int Skill, int Silver, int Practice);

public sealed record TeaHouseLessonCommand : SimCommand
{
    public required TeaHouseLessonQuote Offer { get; init; }
}

public sealed partial class CampaignWorld
{
    private static readonly ContentId TeaHouseVenture = ContentId.Parse("core:venture/tea_house");
    public const int TeaHouseLessonPractice = 2;

    /// <summary>The first open, local tea house whose present owner can still teach the hero.</summary>
    public TeaHouseLessonQuote? TeaHouseLessonOf(Character hero)
    {
        int region = TeaHouseLessonRegion(hero);
        if (region < 0)
        {
            return null;
        }

        foreach (Venture venue in _ventures)
        {
            if (QuoteTeaHouseLesson(hero, region, venue) is { } offer)
            {
                return offer;
            }
        }

        return null;
    }

    public bool CanTakeTeaHouseLesson(Character hero, TeaHouseLessonQuote offer) =>
        TeaHouseLessonRegion(hero) == offer.Region && offer.Region >= 0
        && VentureById(offer.Venture) is { } venue && QuoteTeaHouseLesson(hero, offer.Region, venue) == offer;

    private int TeaHouseLessonRegion(Character hero)
    {
        if (!IsHero(hero.Id) || hero.Army >= 0 || hero.Follows >= 0 || IsAsleep(hero) || LifeStateObstacle(hero) is not null)
        {
            return -1;
        }

        int region = LocationOf(hero);
        return CityAt(region) is not null ? region : -1;
    }

    private TeaHouseLessonQuote? QuoteTeaHouseLesson(Character hero, int region, Venture venue)
    {
        if (venue.Region != region || VentureList[venue.Def] is not { Skill: { } skillId } def || def.Id != TeaHouseVenture
            || CharacterById(venue.Owner) is not { } mentor || !Mingles(mentor) || mentor.Region != region
            || IsBusy(mentor) || IsAsleep(mentor) || OpinionOf(mentor, hero) < -20
            || LifeOf(mentor.Id) is not { } teaching)
        {
            return null;
        }

        int skill = SkillIndex(skillId);
        if (skill < 0 || SkillLevel(hero.Id, skill) >= LifeRecord.MaxLevel)
        {
            return null;
        }

        int learned = LifeOf(hero.Id)?.Practice[skill] ?? 0;
        int amount = Math.Min(TeaHouseLessonPractice, teaching.Practice[skill] - learned - 1);
        int silver = VentureIncome(venue);
        if (amount <= 0 || silver <= 0 || hero.Silver < silver || mentor.Silver > int.MaxValue - silver || venue.Earned > int.MaxValue - silver)
        {
            return null;
        }

        return new TeaHouseLessonQuote(venue.Id, mentor.Id, region, skill, silver, amount);
    }

    private void TakeTeaHouseLesson(TeaHouseLessonCommand command)
    {
        if (CharacterById(HeroOf(command.PlayerId)) is not { } hero || !CanTakeTeaHouseLesson(hero, command.Offer))
        {
            return;
        }

        var offer = command.Offer;
        Venture venue = VentureById(offer.Venture)!;
        Character mentor = CharacterById(offer.Mentor)!;
        hero.Silver -= offer.Silver;
        mentor.Silver += offer.Silver;
        venue.Earned += offer.Silver;
        Practise(hero, offer.Skill, offer.Practice);
        Busy(hero, InteractionHours);
        Busy(mentor, InteractionHours);
        var note = new LifeNote(Tick, hero.Id, LifeNoteKind.TeaHouseLesson, offer.Skill, true,
            Silver: -offer.Silver, Other: mentor.Id, Region: offer.Region, Detail: offer.Practice, Detail2: venue.Id);
        Note(note);
        TellTown(note);
    }
}
