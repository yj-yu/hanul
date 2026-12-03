using System.Buffers.Binary;
using Hanul.Sim.Campaign;
using Hanul.Sim.Campaign.People;
using Hanul.Sim.Content;
using Hanul.Sim.Core;
using Hanul.Sim.Serialization;
using Xunit;
using static Hanul.Sim.Tests.CampaignTestTravel;

namespace Hanul.Sim.Tests;

public sealed class CampaignSharedInscriptionsTests
{
    private static readonly Lazy<ContentDatabase> Content = new(() => ContentDatabase.LoadDirectory(RepoPaths.ContentRoot));
    private static readonly ContentId Pass = ContentId.Parse("core:region/baeksugwan");
    private static readonly ContentId Original = ContentId.Parse("core:saga/zz_baeksu_threshold_01_door");

    [Theory]
    [InlineData(0, 0, 23)]
    [InlineData(0, 1, 26)]
    [InlineData(1, 0, 25)]
    [InlineData(1, 1, 27)]
    public void ASharedStoneKeepsOlderWordsAndOnlyTheLatestWitnessedDecisionOpensItsStory(int precedent, int option, int delay)
    {
        CampaignSetup setup = Setup();
        string route = precedent == 0 ? "private" : "public";
        string other = precedent == 0 ? "public" : "private";
        AgeDecision earlier = Outcome(1 - precedent, other);
        AgeDecision witnessed = Outcome(precedent, route);
        AgeDecision undecided = earlier with { Echo = null, EchoBeat = null };
        var history = new WorldLegacy(new[] { Age(1, earlier), Age(2, witnessed), Age(3, undecided) });
        CampaignWorld world = CampaignWorld.Create(setup.WithLegacy(history));
        int region = world.RegionIndexOf(Pass);
        AgeSite marker = Assert.Single(world.AgeSites, mark => mark.Kind == AgeSiteKind.Inscription && world.Sites[mark.Site].Region == region);
        Assert.Equal(2, marker.Age);
        Assert.Equal(CampaignWorld.AgeInscriptionKind, world.KindOf(world.Sites[marker.Site]).Id);
        Assert.Equal(new[] { undecided, witnessed, earlier }, world.InscribedDecisions(marker).Select(record => record.Decision));
        Assert.Equal(new[] { 3, 2, 1 }, world.InscribedDecisions(marker).Select(record => record.Age.Number));

        ContentId opening = Inherited(route + "_01");
        ContentId otherOpening = Inherited(other + "_01");
        Character hero = world.People.First(person => person.IsAlive && person.Post == CharacterPost.Drifter
            && person.IsAdultAt(world.Day, world.DaysPerYear));
        int heroId = hero.Id;
        int player = CampaignWorld.HeroPlayerId(heroId);
        hero.Region = world.RegionIndexOf(ContentId.Parse("core:region/dolgol"));
        world.Advance(new SimCommand[] { new ClaimHeroCommand { Tick = world.Tick, PlayerId = player, Sequence = 0, CharacterId = heroId } });
        RideTo(world, hero, region);
        Assert.Equal(SiteKnowledge.Found, world.ExplorerOf(heroId)!.Sites[marker.Site]);
        AdvanceToDay(world, world.Day + 2);
        Assert.Equal(-1, Entry(world, heroId, opening));
        Assert.Equal(-1, Entry(world, heroId, otherOpening));

        world.Advance(new SimCommand[] { new ExploreSiteCommand { Tick = world.Tick, PlayerId = player, Sequence = 1, Site = marker.Site, Press = true } });
        world = Restore(setup, Save(world));
        Assert.Equal(SiteKnowledge.Visited, world.ExplorerOf(heroId)!.Sites[marker.Site]);
        Assert.Equal(CampaignWorld.AgeInscriptionKind, world.KindOf(world.Sites[marker.Site]).Id);
        AdvanceToDay(world, world.Day + 2);
        int hearing = Entry(world, heroId, opening);
        Assert.True(hearing >= 0);
        Assert.True(world.SagaWaits(hearing));
        Assert.Equal(-1, Entry(world, heroId, otherOpening));
        int deadline = world.SagaLog[hearing].Day + delay;
        world.Advance(new SimCommand[] { new ChooseSagaCommand { Tick = world.Tick, PlayerId = player, Sequence = 2, Entry = hearing, Option = option } });
        Assert.Equal(option, world.SagaChosen(hearing));

        Character traveler = world.CharacterById(heroId)!;
        traveler.Silver = 300;
        int destination = world.RegionIndexOf(ContentId.Parse(precedent == 0 ? "core:region/baramjae" : "core:region/taegyeong"));
        RideTo(world, traveler, destination);
        ContentId ending = Inherited($"{route}_02_{option}");
        AdvanceToDay(world, deadline - 1);
        Assert.Equal(-1, Entry(world, heroId, ending));
        world = Restore(setup, Save(world));
        AdvanceToDay(world, deadline + 2);
        int conclusion = Entry(world, heroId, ending);
        Assert.True(conclusion >= 0);
        Assert.Equal(destination, world.SagaLog[conclusion].Region);
        Assert.Equal(-1, Entry(world, heroId, Inherited($"{route}_02_{1 - option}")));
        Assert.Equal(-1, Entry(world, heroId, otherOpening));

        AgeRecord age = WorldLegacy.Record(world, "shared-inscription", "core:scenario/border_war", heroId,
            AgeEnding.LaidDown, new PlainLegacyNames(Content.Value));
        AgeDecision recorded = Assert.Single(age.Decisions, decision => decision.Beat == opening);
        Assert.Equal(ending, recorded.EchoBeat);
    }

    [Fact]
    public void OlderSnapshotsKeepTheLayoutOfExistingRuins()
    {
        CampaignSetup setup = Setup();
        AgeDecision witnessed = Outcome(0, "private");
        AgeDecision undecided = witnessed with { Echo = null, EchoBeat = null };
        var history = new WorldLegacy(new[] { Age(1, witnessed), Age(2, undecided) });
        CampaignWorld generated = CampaignWorld.Create(setup.WithLegacy(history));
        AgeSite marker = Assert.Single(generated.AgeSites, mark => mark.Kind == AgeSiteKind.Inscription);
        Assert.Equal(CampaignWorld.AgeInscriptionKind, generated.KindOf(generated.Sites[marker.Site]).Id);

        byte[] oldSnapshot = Save(generated);
        int tag = oldSnapshot.AsSpan().IndexOf("AGES"u8);
        Assert.True(tag >= 0);
        Span<byte> version = oldSnapshot.AsSpan(tag + sizeof(uint) + sizeof(int), sizeof(int));
        Assert.Equal(2, BinaryPrimitives.ReadInt32LittleEndian(version));
        // The legacy block payload is unchanged. Version 1 reconstructs the original ruin layout.
        BinaryPrimitives.WriteInt32LittleEndian(version, 1);

        CampaignWorld restored = Restore(setup, oldSnapshot);
        Assert.Equal(generated.AgeSites, restored.AgeSites);
        Assert.Equal(CampaignWorld.AgeRuinKind, restored.KindOf(restored.Sites[marker.Site]).Id);
        Assert.True(restored.RoomsOf(restored.Sites[marker.Site]) > 0);
        Assert.Equal(undecided, Assert.Single(restored.InscribedDecisions(marker)).Decision);
        Assert.Equal(oldSnapshot, Save(restored));
    }

    private static CampaignSetup Setup() => CampaignSetup.BorderWar(Content.Value, 711,
        ContentId.Parse("core:culture/hanmoe"), ContentId.Parse("core:culture/cheonwon"));

    private static ContentId Inherited(string suffix) => ContentId.Parse("core:saga/zz_baeksu_inherited_oath_" + suffix);

    private static AgeDecision Outcome(int option, string route)
    {
        ContentId ending = ContentId.Parse($"core:saga/zz_baeksu_threshold_04_{route}_return");
        Assert.True(Content.Value.TryGetSagaBeat(Original, out var source));
        Assert.True(Content.Value.TryGetSagaBeat(ending, out var result));
        return new AgeDecision(Original, Pass, source!.Names, source.Options[option].Names, result!.AnnalsEcho!.Text, ending);
    }

    private static AgeRecord Age(int number, AgeDecision decision) => new(number, $"history-{number}", "core:scenario/border_war", 70,
        AgeEnding.LaidDown, new LocalizedText { Ko = "", En = "" }, Array.Empty<AgeRealm>(), Array.Empty<AgePerson>(),
        Array.Empty<AgeRelic>(), Array.Empty<AgeField>()) { Decisions = new[] { decision } };

    private static int Entry(CampaignWorld world, int hero, ContentId id)
    {
        int beat = world.BeatIndex(id);
        return Enumerable.Range(0, world.SagaLog.Count)
            .FirstOrDefault(i => world.SagaLog[i].Hero == hero && world.SagaLog[i].Beat == beat, -1);
    }

    private static void AdvanceToDay(CampaignWorld world, int day)
    {
        while (world.Day < day)
        {
            world.Advance(Array.Empty<SimCommand>());
        }
    }

    private static byte[] Save(CampaignWorld world)
    {
        var writer = new SimWriter();
        world.Save(writer);
        return writer.ToArray();
    }

    private static CampaignWorld Restore(CampaignSetup setup, byte[] bytes)
    {
        CampaignWorld world = CampaignWorld.Create(setup);
        world.Load(new SimReader(bytes));
        return world;
    }
}
