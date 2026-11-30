using Hanul.Sim.Campaign;
using Hanul.Sim.Campaign.People;
using Hanul.Sim.Content;
using Hanul.Sim.Core;
using Hanul.Sim.Hashing;
using Hanul.Sim.Serialization;
using Xunit;

namespace Hanul.Sim.Tests;

/// <summary>
/// Companions' stories: a trusting companion tells one that fits their background on a day of their own; helping
/// pays its cost and sees it through (or falls short) by a fixed test; turning away, or silence past the days of
/// waiting, costs goodwill and may cost the companion; and a story in the middle of being told survives save and load.
/// </summary>
public sealed class CampaignStoryTests
{
    private static readonly Lazy<ContentDatabase> Content = new(() => ContentDatabase.LoadDirectory(RepoPaths.ContentRoot));
    private static readonly ContentId Hanmoe = ContentId.Parse("core:culture/hanmoe");
    private static readonly ContentId Cheonwon = ContentId.Parse("core:culture/cheonwon");

    [Fact]
    public void EveryonesStoryFitsTheirBackground()
    {
        CampaignWorld world = Border(151).World;
        Assert.True(world.StoryDefs.Count >= 10);
        int checkedPeople = 0;
        foreach (Character person in world.People.Where(p => p.Background is not null))
        {
            int index = world.StoryFor(person);
            Assert.InRange(index, 0, world.StoryDefs.Count - 1);
            StoryDef def = world.StoryDefs[index];
            Assert.True(def.Backgrounds.Count == 0 || def.Backgrounds.Contains(person.Background!.Value));
            Assert.Equal(index, world.StoryFor(person));
            checkedPeople++;
        }

        Assert.True(checkedPeople > 0);
    }

    [Fact]
    public void ATrustingCompanionTellsTheirStoryOnTheirOwnDay()
    {
        var simulation = Border(152);
        CampaignWorld world = simulation.World;
        Character hero = Claim(simulation);
        hero.Silver = 5000;
        Character friend = Recruit(world, hero, loyalty: 95);
        world.ClearEvents();
        StepDays(simulation, CampaignWorld.StoryEvery + 1);

        Assert.Contains(world.Events, e => e.Kind == CampaignEventKind.StoryTold && e.CharacterA == friend.Id && e.CharacterB == hero.Id);
        CompanionStory? story = world.StoryOf(friend.Id);
        Assert.NotNull(story);
        Assert.Equal(world.StoryFor(friend), world.StoryIndexOf(story!.Story));
        Assert.True(story.Status == StoryStatus.Told || world.Day - story.ToldDay >= CampaignWorld.StoryWait);
        Assert.Null(world.TellStory(friend, hero));
        WorldInvariants.Check(world, world.Day);
    }

    [Fact]
    public void HelpingSeesTheStoryThroughOrFallsShort()
    {
        var simulation = Border(153);
        CampaignWorld world = simulation.World;
        Character hero = Claim(simulation);
        hero.Silver = 5000;
        Character strong = Recruit(world, hero, loyalty: 70);
        CompanionStory story = world.TellStory(strong, hero)!;
        StoryDef def = world.StoryDefOf(story);
        SetAll(hero, Character.MaxAbility);
        SetAll(strong, Character.MaxAbility);
        Ability growth = world.GrowthOf(strong);
        strong.Set(growth, Character.MaxAbility - def.Growth);
        int silver = hero.Silver;
        int loyalty = strong.Loyalty;
        simulation.Submit(new AnswerStoryCommand { Tick = world.Tick, PlayerId = CampaignWorld.HeroPlayerId(hero.Id), Sequence = 5, Help = true });
        simulation.Step();

        Assert.Equal(StoryStatus.Kept, story.Status);
        Assert.True(hero.Silver <= silver - def.Cost);
        Assert.True(strong.Loyalty > loyalty);
        Assert.Equal(Character.MaxAbility, strong.Get(growth));
        Assert.Null(world.OpenStoryOf(hero.Id));

        Character weak = Recruit(world, hero, loyalty: 70, skip: strong.Id);
        CompanionStory second = world.TellStory(weak, hero)!;
        SetAll(hero, Character.MinAbility);
        SetAll(weak, Character.MinAbility);
        Assert.False(world.HelpWithStory(hero, second));
        Assert.Equal(StoryStatus.Failed, second.Status);
        WorldInvariants.Check(world, world.Day);
    }

    [Fact]
    public void TurningAwayOrSilenceCostsGoodwillAndMayLoseTheCompanion()
    {
        var simulation = Border(154);
        CampaignWorld world = simulation.World;
        Character hero = Claim(simulation);
        hero.Silver = 5000;
        Character hurt = Recruit(world, hero, loyalty: 5);
        world.TellStory(hurt, hero);
        world.ClearEvents();
        simulation.Submit(new AnswerStoryCommand { Tick = world.Tick, PlayerId = CampaignWorld.HeroPlayerId(hero.Id), Sequence = 5, Help = false });
        simulation.Step();
        Assert.Equal(StoryStatus.Spurned, world.StoryOf(hurt.Id)!.Status);
        Assert.NotEqual(CharacterPost.Companion, hurt.Post);
        Assert.Contains(world.Events, e => e.Kind == CampaignEventKind.StorySpurned && e.CharacterA == hurt.Id && e.Amount == 1);

        Character patient = Recruit(world, hero, loyalty: 100, skip: hurt.Id);
        CompanionStory story = world.TellStory(patient, hero)!;
        int refusal = world.StoryDefOf(story).Refusal;
        StepDays(simulation, CampaignWorld.StoryWait + 1);
        Assert.Equal(StoryStatus.Spurned, story.Status);
        Assert.True(patient.Loyalty <= Character.MaxLoyalty - refusal + CampaignWorld.StoryWait + 2);
        WorldInvariants.Check(world, world.Day);
    }

    [Fact]
    public void StoriesAreDeterministicAndSurviveSaveLoad()
    {
        CampaignSetup setup = CampaignSetup.BorderWar(Content.Value, 155, Hanmoe, Cheonwon);
        var one = new Simulation<CampaignWorld>(CampaignWorld.Create(setup));
        var two = new Simulation<CampaignWorld>(CampaignWorld.Create(setup));
        foreach (var simulation in new[] { one, two })
        {
            Character hero = Claim(simulation);
            hero.Silver = 5000;
            Recruit(simulation.World, hero, loyalty: 95);
            StepDays(simulation, CampaignWorld.StoryEvery + 2);
        }

        Assert.Equal(Hash(one.World), Hash(two.World));
        Assert.NotEmpty(one.World.Stories);

        var writer = new SimWriter();
        one.World.Save(writer);
        CampaignWorld restored = CampaignWorld.Create(setup);
        restored.Load(new SimReader(writer.WrittenMemory));
        Assert.Equal(Hash(one.World), Hash(restored));
        Assert.Equal(one.World.Stories.Count, restored.Stories.Count);
        WorldInvariants.Check(one.World, one.World.Day);
    }

    [Fact]
    public void EveryFirstChapterHasANextChapterForTheSameBackgrounds()
    {
        CampaignWorld world = Border(158).World;
        foreach (StoryDef def in world.StoryDefs.Where(d => d.Follows is null))
        {
            StoryDef? next = world.StoryDefs.FirstOrDefault(d => d.Follows == def.Id);
            Assert.True(next is not null, $"{def.Id} has no second chapter");
            Assert.Equal(def.Backgrounds.OrderBy(b => b.Value), next!.Backgrounds.OrderBy(b => b.Value));
            Assert.Equal(2, world.ChapterOf(next));
        }

        Assert.Contains(world.StoryDefs, d => world.ChapterOf(d) == 3);
    }

    [Fact]
    public void AStorySeenThroughLeadsToItsNextChapterAfterTheGapAndASpurnedOneDoesNot()
    {
        var simulation = Border(159);
        CampaignWorld world = simulation.World;
        Character hero = Claim(simulation);
        hero.Silver = 5000;
        Character kept = Recruit(world, hero, loyalty: 95);
        SetAll(hero, Character.MaxAbility);
        SetAll(kept, Character.MaxAbility);
        CompanionStory first = world.TellStory(kept, hero)!;
        Assert.True(world.HelpWithStory(hero, first));
        Assert.Null(world.TellStory(kept, hero));

        StepDays(simulation, CampaignWorld.StoryChapterGap + 1);
        CompanionStory? second = world.StoryOf(kept.Id) is { } latest && latest.Story != first.Story ? latest : world.TellStory(kept, hero);
        Assert.NotNull(second);
        StoryDef next = world.StoryDefOf(second!);
        Assert.Equal(first.Story, next.Follows);
        Assert.Equal(2, world.ChapterOf(next));
        Assert.Same(world.StoryOf(kept.Id, first.Story), first);
        if (second!.Status == StoryStatus.Told)
        {
            simulation.Submit(new AnswerStoryCommand { Tick = world.Tick, PlayerId = CampaignWorld.HeroPlayerId(hero.Id), Sequence = 9, Help = false });
            simulation.Step();
        }

        Assert.Equal(StoryStatus.Spurned, second.Status);
        StepDays(simulation, CampaignWorld.StoryChapterGap + 1);
        Assert.Null(world.TellStory(kept, hero));
        Assert.Equal(second, world.StoryOf(kept.Id));
        WorldInvariants.Check(world, world.Day);
    }

    private static void SetAll(Character person, int value)
    {
        foreach (Ability ability in Enum.GetValues<Ability>())
        {
            person.Set(ability, value);
        }
    }

    private static Character Recruit(CampaignWorld world, Character hero, int loyalty, int skip = -1)
    {
        Character person = world.People.First(p => p.IsAlive && p.Post == CharacterPost.Drifter && p.Id != hero.Id && p.Id != skip
            && p.Background is not null && p.IsAdultAt(world.Day, world.DaysPerYear) && world.StoryOf(p.Id) is null);
        person.Post = CharacterPost.Companion;
        person.Follows = hero.Id;
        person.Faction = hero.Faction;
        person.Region = world.LocationOf(hero);
        person.Loyalty = loyalty;
        return person;
    }

    private static Character Claim(Simulation<CampaignWorld> simulation)
    {
        CampaignWorld world = simulation.World;
        Character hero = world.People.First(p => p.IsAlive && p.Post == CharacterPost.Drifter && p.Region >= 0 && p.IsAdultAt(world.Day, world.DaysPerYear));
        simulation.Submit(new ClaimHeroCommand { Tick = world.Tick, PlayerId = CampaignWorld.HeroPlayerId(hero.Id), Sequence = 0, CharacterId = hero.Id });
        simulation.Step();
        return hero;
    }

    private static Simulation<CampaignWorld> Border(ulong seed) =>
        new(CampaignWorld.Create(CampaignSetup.BorderWar(Content.Value, seed, Hanmoe, Cheonwon)));

    private static void StepDays(Simulation<CampaignWorld> simulation, int days)
    {
        for (int i = 0; i < days * CampaignWorld.TicksPerDay; i++)
        {
            simulation.Step();
        }
    }

    private static ulong Hash(CampaignWorld world)
    {
        var hasher = new StateHasher();
        hasher.Add(world.Tick);
        world.WriteHash(hasher);
        return hasher.Finish();
    }
}
