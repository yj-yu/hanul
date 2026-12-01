using Hanul.Sim.Campaign;
using Hanul.Sim.Campaign.People;
using Hanul.Sim.Content;
using Hanul.Sim.Core;
using Hanul.Sim.Hashing;
using Hanul.Sim.Serialization;
using Xunit;

namespace Hanul.Sim.Tests;

public sealed class CampaignTeaHouseLessonTests
{
    private static readonly Lazy<ContentDatabase> Content = new(() => ContentDatabase.LoadDirectory(RepoPaths.ContentRoot));

    [Fact]
    public void ALocalTeaHouseLessonMovesBothPursesAndTheLedgerOnceAndCapsPractice()
    {
        var (world, _, hero, mentor, venue) = Start();
        TeaHouseLessonQuote offer = Assert.IsType<TeaHouseLessonQuote>(world.TeaHouseLessonOf(hero));
        Assert.Equal(1, offer.Practice);
        Assert.Equal(world.VentureIncome(venue), offer.Silver);
        int heroSilver = hero.Silver, mentorSilver = mentor.Silver, earned = venue.Earned;
        world.Advance(new SimCommand[] { Command(world, hero, offer), Command(world, hero, offer, 1) });
        Assert.Equal(heroSilver - offer.Silver, hero.Silver);
        Assert.Equal(mentorSilver + offer.Silver, mentor.Silver);
        Assert.Equal(earned + offer.Silver, venue.Earned);
        Assert.Equal(3, world.LifeOf(hero.Id)!.Practice[offer.Skill]);
        Assert.Equal(4, world.LifeOf(mentor.Id)!.Practice[offer.Skill]);
        Assert.Equal(CampaignWorld.InteractionHours, world.BusyHoursLeft(hero));
        Assert.Equal(CampaignWorld.InteractionHours, world.BusyHoursLeft(mentor));
        Assert.Single(world.LifeNotes, n => n.Kind == LifeNoteKind.TeaHouseLesson && n.Other == mentor.Id && n.Detail == 1);
        Assert.Single(world.TownNewsOf(venue.Region), n => n.Kind == LifeNoteKind.TeaHouseLesson && n.Detail2 == venue.Id);
        while (world.IsBusy(hero))
        {
            world.Advance(Array.Empty<SimCommand>());
        }

        Assert.Null(world.TeaHouseLessonOf(hero));
    }

    [Theory]
    [InlineData("current mentor")]
    [InlineData("learner left")]
    [InlineData("mentor left")]
    [InlineData("mentor riding")]
    [InlineData("mentor busy")]
    [InlineData("cost changed")]
    [InlineData("insufficient silver")]
    [InlineData("stale practice")]
    [InlineData("another player")]
    public void AStaleOrIneligibleLessonLeavesTheWorldAsIfNoCommandWasIssued(string variant)
    {
        var (world, setup, hero, mentor, venue) = Start();
        TeaHouseLessonQuote offer = Assert.IsType<TeaHouseLessonQuote>(world.TeaHouseLessonOf(hero));
        int to = world.LinksOf(venue.Region).First();
        switch (variant)
        {
            case "current mentor": venue.Owner = hero.Id; break;
            case "learner left": hero.Region = to; break;
            case "mentor left": mentor.Region = to; break;
            case "mentor riding": mentor.TravelTo = to; mentor.ArriveTick = world.Tick + 30; break;
            case "mentor busy": world.LifeOf(mentor.Id)!.BusyUntil = world.Tick + 30; break;
            case "cost changed": offer = offer with { Silver = offer.Silver + 1 }; break;
            case "insufficient silver": hero.Silver = 0; break;
            case "stale practice": offer = offer with { Practice = offer.Practice + 1 }; break;
        }

        var writer = new SimWriter();
        world.Save(writer);
        CampaignWorld control = CampaignWorld.Create(setup);
        control.Load(new SimReader(writer.WrittenMemory));
        var command = Command(world, hero, offer);
        world.Advance(new SimCommand[] { variant == "another player" ? command with { PlayerId = 0 } : command });
        control.Advance(Array.Empty<SimCommand>());
        var a = new StateHasher();
        var b = new StateHasher();
        world.WriteHash(a);
        control.WriteHash(b);
        Assert.Equal(a.Finish(), b.Finish());
        Assert.DoesNotContain(world.LifeNotes, n => n.Kind == LifeNoteKind.TeaHouseLesson);
    }

    private static (CampaignWorld World, CampaignSetup Setup, Character Hero, Character Mentor, Venture Venue) Start()
    {
        var setup = CampaignSetup.BorderWar(Content.Value, 211, ContentId.Parse("core:culture/hanmoe"), ContentId.Parse("core:culture/cheonwon"));
        CampaignWorld world = CampaignWorld.Create(setup);
        var hero = world.CharacterById(29)!;
        var mentor = world.CharacterById(33)!;
        hero.Region = mentor.Region = 9;
        hero.Silver = mentor.Silver = 300;
        mentor.ChangeRelation(hero.Id, 60);
        world.Advance(new SimCommand[] { new ClaimHeroCommand { Tick = world.Tick, PlayerId = CampaignWorld.HeroPlayerId(hero.Id),
            Sequence = 0, CharacterId = hero.Id } });
        var def = world.VentureList.Single(d => d.Id == ContentId.Parse("core:venture/tea_house"));
        int skill = world.SkillIndex(def.Skill!.Value);
        var venue = world.Found(mentor, def);
        world.LifeOf(mentor.Id)!.BusyUntil = world.Tick;
        world.LifeOf(mentor.Id)!.Practice[skill] = 4;
        world.LifeOrNew(hero).Practice[skill] = 2;
        return (world, setup, hero, mentor, venue);
    }

    private static TeaHouseLessonCommand Command(CampaignWorld world, Character hero, TeaHouseLessonQuote offer, int sequence = 0) =>
        new() { Tick = world.Tick, PlayerId = CampaignWorld.HeroPlayerId(hero.Id), Sequence = sequence, Offer = offer };
}
