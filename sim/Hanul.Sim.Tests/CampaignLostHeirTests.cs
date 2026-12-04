using Hanul.Sim.Campaign;
using Hanul.Sim.Campaign.People;
using Hanul.Sim.Content;
using Hanul.Sim.Core;
using Hanul.Sim.Serialization;
using Xunit;

namespace Hanul.Sim.Tests;

public sealed class CampaignLostHeirTests
{
    private static readonly Lazy<ContentDatabase> Content = new(() => ContentDatabase.LoadDirectory(RepoPaths.ContentRoot));
    private static readonly ContentId Cheonwon = ContentId.Parse("core:culture/cheonwon");
    private static readonly ContentId Hanmoe = ContentId.Parse("core:culture/hanmoe");
    private static readonly ContentId Baeksu = ContentId.Parse("core:region/baeksugwan");
    private static readonly ContentId Court = ContentId.Parse("core:region/taegyeong");
    private static readonly ContentId Archive = ContentId.Parse("core:saga/lh2_archive");
    private static readonly ContentId Hearing = ContentId.Parse("core:saga/lh3_adoption");

    [Theory]
    [InlineData(-1, "lh3_house_calls")]
    [InlineData(0, "01_signed")]
    [InlineData(1, "01_new_name")]
    [InlineData(2, "01_filed")]
    public void EnteringTheHouseCanPassItsHeadshipWithoutChangingTheHerosBirth(int answer, string ending)
    {
        CampaignSetup board = CampaignSetup.BorderWar(Content.Value, 731, Cheonwon, Hanmoe);
        var setup = new CampaignSetup(Content.Value, board.Seed, board.Factions, [], board.Regions,
            calendar: board.Calendar) { Wars = "none" };
        CampaignWorld world = CampaignWorld.Create(setup);
        int baeksu = world.RegionIndexOf(Baeksu);
        int court = world.RegionIndexOf(Court);
        Character hero = world.People.First(person => person.IsAlive && person.Culture == Cheonwon
            && person.Post == CharacterPost.Drifter && person.IsAdultAt(world.Day, world.DaysPerYear)
            && world.HouseOf(person)?.Head == person.Id);
        hero.Region = baeksu;
        hero.Fame = 25;
        int id = hero.Id;
        int player = CampaignWorld.HeroPlayerId(id);
        int birth = hero.BirthDay;
        int father = hero.Father;
        int mother = hero.Mother;
        string family = hero.FamilyName;
        House former = world.HouseOf(hero)!;
        world.Advance([new ClaimHeroCommand { Tick = world.Tick, PlayerId = player, Sequence = 0, CharacterId = id }]);

        Through(world, 30);
        int letter = Entry(world, id, ContentId.Parse("core:saga/lh1_letter"));
        Assert.True(letter >= 0);
        Choose(world, player, letter, 0);
        Assert.Contains(world.PromisedSagaVisits(id), reminder => reminder.SourceEntry == letter && reminder.Region == court);
        Assert.Equal(-1, Entry(world, id, Archive));
        CampaignTestTravel.RideTo(world, hero, court);
        Through(world, Math.Max(world.Day, world.SagaLog[letter].Day + 5));
        int record = Entry(world, id, Archive);
        Assert.True(record >= 0);
        Choose(world, player, record, answer < 0 ? 0 : 1);
        if (answer < 0)
        {
            SagaVisit invitation = Assert.Single(world.PromisedSagaVisits(id), visit => visit.SourceEntry == record);
            Assert.Equal(baeksu, invitation.Region);
            CampaignTestTravel.RideTo(world, hero, baeksu);
            Through(world, invitation.EarliestDay);
            ContentId gathering = ContentId.Parse("core:saga/" + ending);
            Assert.True(Entry(world, id, gathering) >= 0);
            Assert.Equal(-1, Entry(world, id, Hearing));
            AgeRecord account = WorldLegacy.Record(world, "retainers", CampaignSetup.BorderWarScenario.Value, id,
                AgeEnding.LaidDown, new PlainLegacyNames(Content.Value));
            Assert.Equal(gathering, Assert.Single(account.Decisions, decision => decision.Beat == Archive).EchoBeat);
            return;
        }

        Through(world, world.SagaLog[record].Day + 12);
        int hearing = Entry(world, id, Hearing);
        Assert.True(hearing >= 0);
        SagaEntry scene = world.SagaLog[hearing];
        Character head = world.CharacterById(scene.Subject)!;
        House offered = world.HouseOf(head)!;
        Assert.Equal(head.Id, offered.Head);
        Assert.Equal(-1, offered.Heir);
        if (answer == 1)
        {
            offered.Heir = former.Head;
            Assert.Equal("houseOffer", world.SagaChoiceObstacle(scene, world.SagaBeats[scene.Beat].Options[1]));
            world.Advance([new ChooseSagaCommand { Tick = world.Tick, PlayerId = player, Sequence = 0, Entry = hearing, Option = 1 }]);
            Assert.True(world.SagaWaits(hearing));
            Assert.Equal(former.Id, hero.House);
            offered.Heir = -1;
        }

        Choose(world, player, hearing, answer);
        Assert.Equal(answer == 1 ? offered.Id : former.Id, hero.House);
        Assert.Equal(answer == 1 ? offered.Name : family, hero.FamilyName);
        Assert.Equal(answer == 1 ? hero.Id : -1, offered.Heir);
        Assert.Equal(birth, hero.BirthDay);
        Assert.Equal(father, hero.Father);
        Assert.Equal(mother, hero.Mother);
        if (answer == 1)
        {
            Assert.NotEqual(id, former.Head);
            Assert.Contains(world.Events, item => item.Kind == CampaignEventKind.HeirNamed
                && item.CharacterA == id && item.CharacterB == head.Id);
        }

        var writer = new SimWriter();
        world.Save(writer);
        CampaignWorld copy = CampaignWorld.Create(setup);
        copy.Load(new SimReader(writer.WrittenMemory));
        Assert.Equal(answer, copy.SagaChosen(hearing));
        Assert.Equal(offered.Heir, copy.HouseById(offered.Id)!.Heir);
        Assert.Equal(hero.FamilyName, copy.CharacterById(id)!.FamilyName);

        int due = copy.SagaLog[hearing].Day + 10;
        ContentId outcome = ContentId.Parse("core:saga/zzz_zzz_zz_house_of_ashes_" + ending);
        Through(copy, due - 1);
        Assert.Equal(-1, Entry(copy, id, outcome));
        Through(copy, due);
        int result = Entry(copy, id, outcome);
        Assert.True(result >= 0);
        Assert.Equal(head.Id, copy.SagaLog[result].Subject);
        AgeRecord age = WorldLegacy.Record(copy, "house-ashes", CampaignSetup.BorderWarScenario.Value, id,
            AgeEnding.LaidDown, new PlainLegacyNames(Content.Value));
        Assert.Equal(outcome, Assert.Single(age.Decisions, decision => decision.Beat == Hearing).EchoBeat);

        if (answer == 1)
        {
            Character livingHead = copy.CharacterById(head.Id)!;
            Assert.True(livingHead.IsAlive);
            House inherited = copy.HouseById(offered.Id)!;
            int generations = inherited.Generations;
            copy.Die(livingHead, copy.Day, CampaignEventKind.CharacterDied, livingHead.Faction);
            Assert.Equal(id, inherited.Head);
            Assert.Equal(generations + 1, inherited.Generations);
            Assert.NotEqual(id, copy.Factions[0].Ruler);
        }
    }

    private static int Entry(CampaignWorld world, int hero, ContentId name)
    {
        int beat = world.BeatIndex(name);
        return Enumerable.Range(0, world.SagaLog.Count).FirstOrDefault(index =>
            world.SagaLog[index].Hero == hero && world.SagaLog[index].Beat == beat, -1);
    }

    private static void Choose(CampaignWorld world, int player, int entry, int option)
    {
        world.Advance([new ChooseSagaCommand { Tick = world.Tick, PlayerId = player, Sequence = 0, Entry = entry, Option = option }]);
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
