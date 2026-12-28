using Hanul.Sim.Campaign;
using Hanul.Sim.Campaign.People;

namespace Hanul.Client.Campaign;

public sealed partial class CampaignRun
{
    // Check again when the walk ends. A change of employer need not move a
    // resident, and a rider still carries the departure town until landing.
    internal bool IsNewsContact(Character person, int region) => CanMeetHere(person, region, afterShift: false);

    private bool CanMeetHere(Character person, int region, bool afterShift) =>
        Hero is { } hero && World.HasTown(region) && StationaryTownOf(hero) == region
        && !Autoplay && !Sleeping && AwaitingBattle == null && AutoResolvingBattle == null && RoadPlan == null
        && hero.Post is not (CharacterPost.Prisoner or CharacterPost.Child) && hero.IsAdultAt(World.Day, World.DaysPerYear)
        && World.EncounterOf(hero.Id) == null
        && (!World.IsBusy(hero) || OngoingConversation(hero.Id) >= 0)
        && person.Id != hero.Id && !World.IsHero(person.Id) && person.Army < 0 && person.Follows < 0
        && !World.IsOfficer(person) && person.Post is not (CharacterPost.Prisoner or CharacterPost.Child)
        && person.IsAdultAt(World.Day, World.DaysPerYear) && StationaryTownOf(person) == region
        && !World.IsAsleep(person) && World.EncounterOf(person.Id) == null
        && (!World.IsBusy(person) || afterShift && MarketRelease(person.Id, region) > World.Tick);

    private bool ArrivedForTalent(StreetNews news, int region) =>
        (RumorKind)news.Rumor.Def == RumorKind.Talent && news.Destination == region
        && NewsArrival?.News == news && _newsLeg is { } leg && leg.To == region && leg.Fits(World, HeroId);

    internal Character? NewsTalentHere(StreetNews news, int region)
    {
        if ((RumorKind)news.Rumor.Def != RumorKind.Talent || news.Destination != region) return null;
        // A fresh conversation can name someone in this very town. A report
        // carried from another town still needs a confirmed arrival.
        if (!ArrivedForTalent(news, region) && (_newsLeg != null || NewsFrom(news.Speaker) != news
            || World.CharacterById(news.Speaker) is not { } local || StationaryTownOf(local) != region))
            return null;
        return World.CharacterById(news.Rumor.Other) is { } person && IsNewsContact(person, region) ? person : null;
    }

    // A witness can name a stop from a personal encounter or from news that
    // actually reached this town. Neither source tells us where the subject
    // is now. The speaker's offer is only remembered after the player accepts.
    internal StreetNews? NextTalentNews(StreetNews news, int region, int speaker)
    {
        if (!ArrivedForTalent(news, region) || speaker == news.Rumor.Other
            || World.CharacterById(speaker) is not { } witness || !IsNewsContact(witness, region)
            || World.CharacterById(news.Rumor.Other) is not { } subject
            || subject.TravelTo < 0 && World.LocationOf(subject) == region)
            return null;

        // Encounters and rumours carry a day, not a tick. A report from the
        // same day might predate our original conversation.
        if (PersonTrailFor(witness, subject.Id, region) is not
                { Source: PersonTrailSource.MetInTown or PersonTrailSource.Rumour } trail
            || trail.Region == region || trail.Day <= news.Rumor.Tick / CampaignWorld.TicksPerDay)
            return null;

        var note = news.Rumor with { Tick = World.Tick, Region = trail.Region };
        string name = subject.Shown();
        string town = RegionName(trail.Region);
        string words = trail.Source == PersonTrailSource.MetInTown
            ? Loc.IsEnglish ? $"I met {name} in {town}." : $"{town}에서 {PeopleText.Object(name)} 만났어요."
            : Loc.IsEnglish ? $"I heard {name} stopped in {town}." : $"{PeopleText.Subject(name)} {town}에 들렀대요.";
        var next = new StreetNews(note, words, trail.Region, speaker);
        return NewsRoad(region, next) >= 0 ? next : null;
    }
}
