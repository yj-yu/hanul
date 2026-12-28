using Hanul.Sim.Campaign;
using Hanul.Sim.Campaign.People;
using Hanul.Sim.Content;
using Hanul.Sim.Core;
using Hanul.Sim.Hashing;
using Hanul.Sim.Serialization;
using Xunit;

namespace Hanul.Sim.Tests;

/// <summary>
/// The saga and the codex: prologues are put together from content; the age opens on the first day and each court's arc
/// begins; courts know their own lore from the start and find more by holding regions; gathering star shards sets off the
/// main storyline; a played hero's story follows where they stand; a court beat posts its story quest; and all of it is
/// hashed, survives save and load and runs alike twice.
/// </summary>
public sealed class CampaignSagaTests
{
    private static readonly Lazy<ContentDatabase> Content = new(() => ContentDatabase.LoadDirectory(RepoPaths.ContentRoot));
    private static readonly ContentId Hanmoe = ContentId.Parse("core:culture/hanmoe");
    private static readonly ContentId Cheonwon = ContentId.Parse("core:culture/cheonwon");

    [Fact]
    public void APrologueOpensWithTheWorldThenTheCultureThenTheHero()
    {
        ContentDatabase content = Content.Value;
        PrologueDef world = content.Prologues.Single(p => p.Scope == PrologueScope.World);
        PrologueDef hanmoe = content.Prologues.Single(p => p.Scope == PrologueScope.Culture && p.Cultures.Contains(Hanmoe));
        PrologueDef hero = content.Prologues.Single(p => p.Scope == PrologueScope.Hero);

        IReadOnlyList<ProloguePanel> campaign = content.PrologueFor(Hanmoe, hero: false);
        Assert.Equal(world.Panels.Count + hanmoe.Panels.Count, campaign.Count);
        Assert.Same(world.Panels[0], campaign[0]);
        Assert.Same(hanmoe.Panels[0], campaign[world.Panels.Count]);

        IReadOnlyList<ProloguePanel> drifter = content.PrologueFor(Hanmoe, hero: true);
        Assert.Equal(campaign.Count + hero.Panels.Count, drifter.Count);
        Assert.Same(hero.Panels[^1], drifter[^1]);

        // Every culture has a prologue of its own, but the wild lands nobody plays.
        foreach (Culture culture in content.Cultures.Where(c => c.Id.Name != "untamed"))
        {
            Assert.True(content.PrologueFor(culture.Id, hero: false).Count > world.Panels.Count, $"{culture.Id} has no prologue");
        }
    }

    [Fact]
    public void TheAgeOpensAndEachCourtBeginsItsOwnArcKnowingItsOwnLore()
    {
        Simulation<CampaignWorld> simulation = Border(11);
        CampaignWorld world = simulation.World;
        int hanmoe = Court(world, Hanmoe);
        int cheonwon = Court(world, Cheonwon);
        int realmHanmoe = world.LoreIndex(ContentId.Parse("core:lore/realm_hanmoe"));
        int heavenspire = world.LoreIndex(ContentId.Parse("core:lore/heavenspire"));
        int iceRiver = world.LoreIndex(ContentId.Parse("core:lore/ice_river"));
        int lightFire = world.LoreIndex(ContentId.Parse("core:lore/light_fire_war"));

        Assert.True(world.KnowsLore(heavenspire, hanmoe) && world.KnowsLore(heavenspire, cheonwon), "Heavenspire is common lore");
        Assert.True(world.KnowsLore(realmHanmoe, hanmoe));
        Assert.False(world.KnowsLore(realmHanmoe, cheonwon), "Cheonwon knows Hanmoe's own lore only by finding it");
        Assert.True(world.KnowsLore(iceRiver, hanmoe) && world.KnowsLore(iceRiver, cheonwon), "both fought at Ice River");
        Assert.False(world.KnowsLore(lightFire, hanmoe));
        Assert.Empty(world.SagaLog);

        StepDays(simulation, 4);
        int opens = world.BeatIndex(ContentId.Parse("core:saga/w01_age_opens"));
        Assert.True(world.WorldBeatHappened(opens));
        Assert.Single(world.SagaLog, e => e.Beat == opens);
        Assert.True(world.BeatHappened(world.BeatIndex(ContentId.Parse("core:saga/c_hanmoe_1")), hanmoe));
        Assert.False(world.BeatHappened(world.BeatIndex(ContentId.Parse("core:saga/c_hanmoe_1")), cheonwon), "a court beat follows only its culture");
        Assert.True(world.BeatHappened(world.BeatIndex(ContentId.Parse("core:saga/c_cheonwon_1")), cheonwon));
        Assert.True(world.KnowsLore(world.LoreIndex(ContentId.Parse("core:lore/hanui")), hanmoe));

        // A beat happens once: a week more adds no second opening.
        StepDays(simulation, 7);
        Assert.Single(world.SagaLog, e => e.Beat == opens);
        Assert.Equal(CampaignWorld.FirstStrifeYear, world.StrifeYear);
        WorldInvariants.Check(world, world.Day);
    }

    [Fact]
    public void ACourtFindsTheLoreOfTheRegionsItHolds()
    {
        Simulation<CampaignWorld> simulation = Border(12);
        CampaignWorld world = simulation.World;
        int cheonwon = Court(world, Cheonwon);
        int skyPond = world.LoreIndex(ContentId.Parse("core:lore/sky_pond"));
        Assert.False(world.KnowsLore(skyPond, cheonwon));

        int huinmoe = world.RegionIndexOf(ContentId.Parse("core:region/huinmoe"));
        world.Regions[huinmoe].Owner = cheonwon;
        world.ClearEvents();
        StepDays(simulation, 1);
        Assert.True(world.KnowsLore(skyPond, cheonwon));
        Assert.Contains(world.Events, e => e.Kind == CampaignEventKind.LoreFound && e.Faction == cheonwon && e.Value == skyPond && e.Region == huinmoe);
        Assert.True(world.LoreKnownCount(cheonwon) > world.LoreDefs.Count(l => l.Known));
    }

    [Fact]
    public void GatheringStarShardsSetsOffTheMainStoryline()
    {
        Simulation<CampaignWorld> simulation = new(CampaignWorld.Create(CampaignSetup.WorldWar(Content.Value, 21)));
        CampaignWorld world = simulation.World;
        IReadOnlyList<int> shards = world.ShardRegions();
        Assert.Equal(7, shards.Count);
        int taker = world.Regions[shards[0]].Owner;
        Assert.Equal(1, world.ShardsHeld(taker));
        int song = world.BeatIndex(ContentId.Parse("core:saga/w05_two_shards"));
        int three = world.BeatIndex(ContentId.Parse("core:saga/w10_three_shards"));
        StepDays(simulation, 2);
        Assert.False(world.WorldBeatHappened(song), "nobody holds two shards yet");

        // Handed over in the day's last hour, before a garrison nearby can take it back.
        StepTicks(simulation, CampaignWorld.TicksPerDay - 1);
        world.Regions[shards[1]].Owner = taker;
        StepTicks(simulation, 1);
        Assert.True(world.WorldBeatHappened(song));
        SagaEntry entry = world.SagaLog.Single(e => e.Beat == song);
        Assert.Equal(taker, entry.Court);
        int shardSong = world.LoreIndex(ContentId.Parse("core:lore/shard_song"));
        for (int f = 0; f < world.Factions.Count; f++)
        {
            Assert.True(world.KnowsLore(shardSong, f), "a world beat reveals its lore to every court");
        }

        Assert.False(world.WorldBeatHappened(three));
        StepTicks(simulation, CampaignWorld.TicksPerDay - 1);
        world.Regions[shards[2]].Owner = taker;
        StepTicks(simulation, 1);
        Assert.True(world.WorldBeatHappened(three));
        Assert.Equal(3, world.ShardsHeld(taker));
    }

    [Fact]
    public void AHerosStoryFollowsWhereTheyStand()
    {
        Simulation<CampaignWorld> simulation = Border(13);
        CampaignWorld world = simulation.World;
        Character hero = world.People.First(p => p.IsAlive && p.Post == CharacterPost.Drifter && p.Region >= 0 && p.IsAdultAt(world.Day, world.DaysPerYear));
        int origin = hero.Region;
        simulation.Submit(new ClaimHeroCommand { Tick = world.Tick, PlayerId = CampaignWorld.HeroPlayerId(hero.Id), Sequence = 0, CharacterId = hero.Id });
        StepDays(simulation, 2);
        int first = world.BeatIndex(ContentId.Parse("core:saga/h01_first_road"));
        Assert.True(world.BeatHappened(first, -1, hero.Id));
        Assert.True(world.KnowsLore(world.LoreIndex(ContentId.Parse("core:lore/gilbeot")), -1, hero.Id));

        int well = world.BeatIndex(ContentId.Parse("core:saga/h07_great_well"));
        Assert.False(world.BeatHappened(well, -1, hero.Id));
        int baramjae = world.RegionIndexOf(ContentId.Parse("core:region/baramjae"));
        int fame = hero.Fame;
        hero.Region = baramjae;
        hero.TravelTo = -1;
        StepDays(simulation, 1);
        Assert.True(world.BeatHappened(well, -1, hero.Id));
        SagaEntry entry = world.SagaLog.Single(e => e.Beat == well);
        Assert.Equal(hero.Id, entry.Hero);
        Assert.Equal(baramjae, entry.Region);
        Assert.True(hero.Fame >= fame + world.SagaBeats[well].Fame - 3, "the great well gives renown");

        Assert.NotEqual(origin, baramjae);
        LocalizedText opening = FirstRoadAt(world, hero.Id, origin);
        Assert.DoesNotContain("뱃사람", opening.Ko);
        Assert.DoesNotContain("sailors", opening.En);
    }

    [Fact]
    public void TheFirstDaysSailorsRemainInTheJournalAfterLanding()
    {
        var world = CampaignWorld.Create(CampaignSetup.FromScenario(Content.Value, CampaignSetup.DefaultScenario, 4));
        Character hero = world.People.First(world.MayTravel);
        int sea = world.RegionIndexOf(ContentId.Parse("core:region/sea_blue_dawn_sea"));
        hero.Region = sea;
        // Run just the daily story check at the end of day one.
        typeof(SimWorld).GetProperty(nameof(SimWorld.Tick))!.SetValue(world, 2 * CampaignWorld.TicksPerDay - 1);
        world.Advance([new ClaimHeroCommand { Tick = world.Tick, PlayerId = CampaignWorld.HeroPlayerId(hero.Id), Sequence = 0, CharacterId = hero.Id }]);
        hero.Region = world.LinksOf(sea).First(r => !world.IsSea(r));
        LocalizedText opening = FirstRoadAt(world, hero.Id, sea);
        Assert.Contains("뱃사람", opening.Ko);
        Assert.Contains("sailors", opening.En);
    }

    private static LocalizedText FirstRoadAt(CampaignWorld world, int hero, int origin)
    {
        int beat = world.BeatIndex(ContentId.Parse("core:saga/h01_first_road"));
        int index = Enumerable.Range(0, world.SagaLog.Count).Single(i => world.SagaLog[i].Beat == beat && world.SagaLog[i].Hero == hero);
        Assert.Equal(origin, world.SagaLog[index].Region);
        LocalizedText text = world.SagaNarration(index);
        Assert.Contains("{region}", text.Ko);
        Assert.Contains("{region}", text.En);
        Assert.Contains("길벗", text.Ko);
        Assert.Contains("Gilbeot", text.En);
        Assert.DoesNotContain("주막에서", text.Ko);
        Assert.DoesNotContain("at an inn", text.En);
        return text;
    }

    [Fact]
    public void ACourtBeatPostsItsStoryQuestThatTheBoardNeverDrawsOnItsOwn()
    {
        Simulation<CampaignWorld> simulation = Border(14);
        CampaignWorld world = simulation.World;
        ContentId almanac = ContentId.Parse("core:quest/story_cheonwon_almanac");
        StepDays(simulation, 39);
        Assert.DoesNotContain(world.Missions, m => m.Quest == almanac);
        StepDays(simulation, 3);
        Mission? posted = world.Missions.SingleOrDefault(m => m.Quest == almanac);
        Assert.NotNull(posted);
        Assert.Equal(world.RegionIndexOf(ContentId.Parse("core:region/baeksugwan")), posted!.Region);
        Assert.Equal(Court(world, Cheonwon), posted.Faction);

        // Story quests are never drawn for the board by the dice.
        Assert.All(world.Missions.Where(m => m.Quest is { } q && Content.Value.GetQuest(q).Story), m => Assert.Equal(almanac, m.Quest));
    }

    [Fact]
    public void TheSagaSurvivesSaveAndLoadAndRunsAlikeTwice()
    {
        Simulation<CampaignWorld> simulation = Border(15);
        CampaignWorld world = simulation.World;
        StepDays(simulation, 46);
        Assert.True(world.SagaLog.Count >= 4);

        var writer = new SimWriter();
        world.Save(writer);
        CampaignWorld restored = CampaignWorld.Create(CampaignSetup.BorderWar(Content.Value, 15, Hanmoe, Cheonwon));
        restored.Load(new SimReader(writer.WrittenMemory));
        Assert.Equal(Hash(world), Hash(restored));
        Assert.Equal(world.SagaLog, restored.SagaLog);
        for (int f = 0; f < world.Factions.Count; f++)
        {
            Assert.Equal(world.LoreKnownCount(f), restored.LoreKnownCount(f));
        }

        var again = new Simulation<CampaignWorld>(restored);
        StepDays(simulation, 5);
        StepDays(again, 5);
        Assert.Equal(Hash(world), Hash(restored));

        Simulation<CampaignWorld> twin = Border(15);
        StepDays(twin, 51);
        Assert.Equal(Hash(world), Hash(twin.World));

    }

    private static int Court(CampaignWorld world, ContentId culture)
    {
        for (int f = 0; f < world.Factions.Count; f++)
        {
            if (world.Factions[f].Culture == culture)
            {
                return f;
            }
        }

        throw new InvalidOperationException($"no court of {culture}");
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

    private static void StepTicks(Simulation<CampaignWorld> simulation, int ticks)
    {
        for (int i = 0; i < ticks; i++)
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
