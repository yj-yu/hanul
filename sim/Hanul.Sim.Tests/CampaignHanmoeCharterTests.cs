using Hanul.Sim.Campaign;
using Hanul.Sim.Campaign.People;
using Hanul.Sim.Content;
using Hanul.Sim.Core;
using Hanul.Sim.Serialization;
using Xunit;

namespace Hanul.Sim.Tests;

public sealed class CampaignHanmoeCharterTests
{
    private static readonly Lazy<ContentDatabase> Content = new(() => ContentDatabase.LoadDirectory(RepoPaths.ContentRoot));
    private static readonly ContentId Hanmoe = ContentId.Parse("core:culture/hanmoe");
    private static readonly ContentId Baramjae = ContentId.Parse("core:region/baramjae");
    private static readonly ContentId Huinmoe = ContentId.Parse("core:region/huinmoe");

    [Theory]
    [InlineData(SuccessionLaw.OpenBow, 0, "he2_young_bow", 0, "zzz_zzz_hanmoe_charter_01_open_bow", "02_read_open", 0)]
    [InlineData(SuccessionLaw.LandedBow, 0, "he2_young_bow", 1, "zzz_zzz_hanmoe_charter_01_landed_bow", "02_read_landed", 1)]
    [InlineData(SuccessionLaw.Elective, 1, "he2_three_left", 0, "he2_three_left", "02_read_vote", 1)]
    public void HanmoeEnactsItsLawAndTheNextAgeReadsWhatTheCouncilKept(SuccessionLaw law, int firstAnswer, string secondBeat,
        int secondAnswer, string witness, string reading, int travelerAnswer)
    {
        CampaignSetup board = CampaignSetup.BorderWar(Content.Value, 711, Hanmoe, ContentId.Parse("core:culture/cheonwon"));
        var setup = new CampaignSetup(Content.Value, board.Seed, [board.Factions[0]], [], board.Regions,
            calendar: board.Calendar, drifters: 3);
        CampaignWorld world = CampaignWorld.Create(setup);
        Assert.Equal(SuccessionLaw.Eldest, world.SuccessionLawOf(0));
        WaitUntil(world, 40);
        int founding = Entry(world, -1, "he1_bow_or_vote");
        Assert.True(founding >= 0);
        int reigning = world.Factions[0].Ruler;
        Choose(world, 0, founding, firstAnswer);
        Assert.Equal(firstAnswer == 0 ? SuccessionLaw.OpenBow : SuccessionLaw.Elective, world.SuccessionLawOf(0));
        Assert.Equal(reigning, world.Factions[0].Ruler);

        WaitUntil(world, 90);
        int hearing = Entry(world, -1, secondBeat);
        Assert.True(hearing >= 0);
        int hall = world.RegionIndexOf(Baramjae);
        world.Factions[0].Silver = 100;
        world.RealmOf(hall).Order = 50;
        Choose(world, 0, hearing, secondAnswer);
        if (law == SuccessionLaw.Elective)
        {
            Assert.Equal(76, world.Factions[0].Silver);
            Assert.Equal(55, world.RealmOf(hall).Order);
        }
        else
        {
            WaitUntil(world, 98);
            Assert.Equal(-1, Entry(world, -1, witness));
            WaitUntil(world, 99);
            Assert.True(Entry(world, -1, witness) >= 0);
        }

        var writer = new SimWriter();
        world.Save(writer);
        world = CampaignWorld.Create(setup);
        world.Load(new SimReader(writer.WrittenMemory));
        Assert.Equal(law, world.SuccessionLawOf(0));
        AssertSeatsCandidate(world, law);

        AgeRecord record = WorldLegacy.Record(world, "hanmoe", CampaignSetup.BorderWarScenario.Value, -1,
            AgeEnding.LaidDown, new PlainLegacyNames(Content.Value));
        string source = law == SuccessionLaw.Elective ? "he1_bow_or_vote" : secondBeat;
        Assert.Equal(Beat(witness), Assert.Single(record.Decisions, decision => decision.Beat == Beat(source)).EchoBeat);

        var legacy = new WorldLegacy(new[] { record });
        CampaignSetup inherited = setup.WithLegacy(WorldLegacy.FromBytes(legacy.ToBytes()));
        CampaignWorld next = CampaignWorld.Create(inherited);
        Assert.Equal(law, next.SuccessionLawOf(0));
        WaitUntil(next, 40);
        Assert.Equal(-1, Entry(next, -1, "he1_bow_or_vote"));
        Assert.Equal(law, next.SuccessionLawOf(0));

        Character traveler = next.People.First(person => person.IsAlive && person.Post == CharacterPost.Drifter
            && person.IsAdultAt(next.Day, next.DaysPerYear));
        traveler.Region = hall;
        int player = CampaignWorld.HeroPlayerId(traveler.Id);
        next.Advance([new ClaimHeroCommand { Tick = next.Tick, PlayerId = player, Sequence = 0, CharacterId = traveler.Id }]);
        WaitUntil(next, next.Day + 1);
        string prefix = "zzz_zzz_hanmoe_charter_";
        Assert.Equal(-1, Entry(next, traveler.Id, prefix + reading));
        AgeSite inscription = Assert.Single(next.AgeSites, site => site.Kind == AgeSiteKind.Inscription
            && next.Sites[site.Site].Region == hall);
        next.Advance([new ExploreSiteCommand { Tick = next.Tick, PlayerId = player, Sequence = 0, Site = inscription.Site, Press = true }]);
        WaitUntil(next, next.Day + 1);
        Assert.Equal(SiteKnowledge.Visited, next.ExplorerOf(traveler.Id)!.Sites[inscription.Site]);
        Assert.True(Entry(next, traveler.Id, prefix + reading) >= 0);
        Assert.Single(new[] { "02_read_open", "02_read_landed", "02_read_vote" },
            name => Entry(next, traveler.Id, prefix + name) >= 0);

        string request = prefix + "03_read_the_rules";
        Assert.Equal(-1, Entry(next, traveler.Id, request));
        CampaignTestTravel.RideTo(next, traveler, next.RegionIndexOf(Huinmoe));
        WaitUntil(next, next.Day + 1);
        traveler.Silver = 20;
        int review = Entry(next, traveler.Id, request);
        Assert.True(review >= 0);
        Choose(next, player, review, travelerAnswer);
        Assert.Equal(travelerAnswer == 0 ? 8 : 20, traveler.Silver);

        string response = prefix + (travelerAnswer == 0 ? "04_copy_at_gate" : "04_words_carried");
        Assert.Equal(-1, Entry(next, traveler.Id, response));
        if (travelerAnswer == 0)
        {
            CampaignTestTravel.RideTo(next, traveler, hall);
        }

        WaitUntil(next, Math.Max(next.Day + 1, next.SagaLog[review].Day + (travelerAnswer == 0 ? 7 : 3)));
        Assert.True(Entry(next, traveler.Id, response) >= 0);
        AgeRecord later = WorldLegacy.Record(next, "charter", CampaignSetup.BorderWarScenario.Value, traveler.Id,
            AgeEnding.LaidDown, new PlainLegacyNames(Content.Value));
        Assert.Equal(Beat(response), Assert.Single(later.Decisions, decision => decision.Beat == Beat(request)).EchoBeat);
        AssertSeatsCandidate(next, law);
    }

    private static void AssertSeatsCandidate(CampaignWorld world, SuccessionLaw law)
    {
        Character[] candidates = world.People.Where(person => person.IsAlive && person.Faction == 0
            && person.Post is CharacterPost.Courtier or CharacterPost.General or CharacterPost.Governor).ToArray();
        foreach (Character person in candidates)
        {
            person.Raise(Ability.Valour, -100);
            person.Raise(Ability.Command, -100);
            person.Raise(Ability.Governance, -100);
            person.Raise(Ability.Charm, -100);
        }

        Character archer = candidates.First(person => person.Post == CharacterPost.Courtier);
        Character governor = candidates.First(person => person.Post == CharacterPost.Governor
            && person.Governs >= 0 && world.Regions[person.Governs].Owner == 0);
        Character statesman = candidates.First(person => person.Id != archer.Id && person.Id != governor.Id);
        archer.Raise(Ability.Valour, 100);
        governor.Raise(Ability.Valour, 50);
        statesman.Raise(Ability.Command, 100);
        statesman.Raise(Ability.Governance, 100);
        statesman.Raise(Ability.Charm, 100);

        Character expected = law switch
        {
            SuccessionLaw.OpenBow => archer,
            SuccessionLaw.LandedBow => governor,
            _ => statesman,
        };
        world.Die(world.RulerOf(0)!, world.Day, CampaignEventKind.CharacterDied, 0);
        Assert.Equal(expected.Id, world.Factions[0].Ruler);
    }

    private static ContentId Beat(string name) => ContentId.Parse("core:saga/" + name);

    private static int Entry(CampaignWorld world, int hero, string name) => Enumerable.Range(0, world.SagaLog.Count)
        .FirstOrDefault(index => world.SagaLog[index].Hero == hero && world.SagaLog[index].Beat == world.BeatIndex(Beat(name)), -1);

    private static void Choose(CampaignWorld world, int player, int entry, int choice)
    {
        world.Advance([new ChooseSagaCommand { Tick = world.Tick, PlayerId = player, Sequence = 0, Entry = entry, Option = choice }]);
        Assert.Equal(choice, world.SagaChosen(entry));
    }

    private static void WaitUntil(CampaignWorld world, int day)
    {
        while (world.Day <= day)
        {
            world.Advance(Array.Empty<SimCommand>());
        }
    }
}
