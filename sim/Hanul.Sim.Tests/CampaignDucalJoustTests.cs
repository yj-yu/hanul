using Hanul.Sim.Campaign;
using Hanul.Sim.Campaign.People;
using Hanul.Sim.Content;
using Hanul.Sim.Core;
using Hanul.Sim.Serialization;
using Xunit;

namespace Hanul.Sim.Tests;

public sealed class CampaignDucalJoustTests
{
    private static readonly Lazy<ContentDatabase> Content = new(() => ContentDatabase.LoadDirectory(RepoPaths.ContentRoot));
    private static readonly ContentId Eldmark = ContentId.Parse("core:culture/eldmark");
    private static readonly ContentId Loengard = ContentId.Parse("core:region/loengard");
    private static readonly ContentId Opening = Beat("ld1_empty_chair");

    [Theory]
    [InlineData(0, 0, SuccessionLaw.ChurchJoust, "01_eighth")]
    [InlineData(0, 1, SuccessionLaw.DucalJoust, "01_seven")]
    [InlineData(1, 0, SuccessionLaw.DucalJoust, "01_spring")]
    [InlineData(1, 1, SuccessionLaw.Eldest, "01_child")]
    public void TheCouncilKeepsItsVerdictAndAChurchVoteCanDecideACloseJoust(int start, int decision, SuccessionLaw law, string ending)
    {
        ContentDatabase content = Content.Value;
        CampaignSetup board = CampaignSetup.FromScenario(content, CampaignSetup.DefaultScenario, 472);
        FactionSetup ruler = board.Factions.Single(faction => faction.Culture == Eldmark && !faction.Minor);
        string[] regionNames = ["loengard", "brantholm", "ridbruck", "greenford"];
        var setup = new CampaignSetup(content, board.Seed, [ruler], [],
            board.Regions.Where(region => regionNames.Contains(region.Id.Name)).ToArray(), calendar: board.Calendar, drifters: 0);
        CampaignWorld world = CampaignWorld.Create(setup);
        Assert.Equal(SuccessionLaw.Eldest, world.SuccessionLawOf(0));
        Through(world, 40);
        int opening = Entry(world, Opening);
        Assert.True(opening >= 0);
        world.Factions[0].Silver = 100;
        Choose(world, opening, start);
        Assert.Equal(start == 0 ? 72 : 100, world.Factions[0].Silver);

        ContentId votes = Beat(start == 0 ? "ld2_relic_price" : "ld2_north_winter");
        Through(world, 90);
        int hearing = Entry(world, votes);
        Assert.True(hearing >= 0);
        world.Factions[0].Silver = 100;
        Choose(world, hearing, decision);
        Assert.Equal(law, world.SuccessionLawOf(0));
        Assert.Equal(start == 1 && decision == 0 ? 64 : 100, world.Factions[0].Silver);

        ContentId outcome = Beat("zzz_zzz_zzz_eldmark_" + ending);
        Through(world, 97);
        Assert.Equal(-1, Entry(world, outcome));
        Through(world, 98);
        Assert.True(Entry(world, outcome) >= 0);

        var writer = new SimWriter();
        world.Save(writer);
        CampaignWorld restored = CampaignWorld.Create(setup);
        restored.Load(new SimReader(writer.WrittenMemory));
        Assert.Equal(law, restored.SuccessionLawOf(0));
        AgeRecord age = WorldLegacy.Record(restored, "eighth-chair", CampaignSetup.DefaultScenario.Value, -1,
            AgeEnding.LaidDown, new PlainLegacyNames(content));
        Assert.Equal(outcome, Assert.Single(age.Decisions, record => record.Beat == votes).EchoBeat);
        var legacy = new WorldLegacy(new[] { age });
        CampaignSetup later = setup.WithLegacy(WorldLegacy.FromBytes(legacy.ToBytes()));
        CampaignWorld successor = CampaignWorld.Create(later);
        Assert.Equal(law, successor.SuccessionLawOf(0));
        Through(successor, 40);
        Assert.Equal(-1, Entry(successor, Opening));

        if (law is SuccessionLaw.DucalJoust or SuccessionLaw.ChurchJoust)
        {
            AssertJoust(restored, law, censured: false);
            AssertJoust(successor, law, censured: law == SuccessionLaw.ChurchJoust);
        }
    }

    private static void AssertJoust(CampaignWorld world, SuccessionLaw law, bool censured)
    {
        Character[] contestants = world.People.Where(person => person.IsAlive && person.Faction == 0
            && person.Post == CharacterPost.Governor && person.Governs >= 0
            && world.Regions[person.Governs].Owner == 0).ToArray();
        Assert.True(contestants.Length >= 2);
        foreach (Character person in contestants)
        {
            person.Raise(Ability.Valour, -100);
            person.Raise(Ability.Command, -100);
            world.AddPiety(person, -2000);
        }

        Character knight = contestants[0];
        Character devotee = contestants[1];
        knight.Raise(Ability.Valour, 60);
        knight.Raise(Ability.Command, 45);
        devotee.Raise(Ability.Valour, 60);
        devotee.Raise(Ability.Command, 30);
        world.AddPiety(devotee, 1000);
        Assert.Equal(world.FaithOfFaction(0), world.FaithOf(devotee));
        if (censured)
        {
            world.ForceExcommunication(devotee);
            Assert.True(world.IsExcommunicated(devotee));
        }

        Character expected = law == SuccessionLaw.ChurchJoust && !censured ? devotee : knight;
        Character previous = world.RulerOf(0)!;
        Assert.Equal(world.RegionIndexOf(Loengard), world.CapitalOf(0));
        world.Die(previous, world.Day, CampaignEventKind.CharacterDied, 0);
        Assert.Equal(expected.Id, world.Factions[0].Ruler);
    }

    private static ContentId Beat(string name) => ContentId.Parse("core:saga/" + name);

    private static int Entry(CampaignWorld world, ContentId id)
    {
        int beat = world.BeatIndex(id);
        return Enumerable.Range(0, world.SagaLog.Count).FirstOrDefault(index =>
            world.SagaLog[index].Court == 0 && world.SagaLog[index].Beat == beat, -1);
    }

    private static void Choose(CampaignWorld world, int entry, int option)
    {
        world.Advance([new ChooseSagaCommand { Tick = world.Tick, PlayerId = 0, Sequence = 0, Entry = entry, Option = option }]);
        Assert.Equal(option, world.SagaChosen(entry));
    }

    private static void Through(CampaignWorld world, int day)
    {
        while (world.Day <= day)
        {
            world.Advance(Array.Empty<SimCommand>());
        }
    }
}
