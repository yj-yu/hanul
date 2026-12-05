using Hanul.Sim.Campaign;
using Hanul.Sim.Campaign.People;
using Hanul.Sim.Content;
using Hanul.Sim.Core;
using Hanul.Sim.Serialization;
using Xunit;

namespace Hanul.Sim.Tests;

public sealed class CampaignEldmarkShardTests
{
    private static readonly Lazy<ContentDatabase> Content = new(() => ContentDatabase.LoadDirectory(RepoPaths.ContentRoot));
    private static readonly ContentId Loengard = ContentId.Parse("core:region/loengard");
    private static readonly ContentId Ridbruck = ContentId.Parse("core:region/ridbruck");
    private static readonly ContentId Mirzavan = ContentId.Parse("core:region/mirzavan");
    private static readonly ContentId Charter = ContentId.Parse("core:saga/sc1_vault");

    [Theory]
    [InlineData(0, "01_royal_guard", 30)]
    [InlineData(1, "01_old_stairs", 0)]
    [InlineData(2, "01_open_door", 70)]
    public void ARealCourtChoiceOpensTheShrineOnlyWhenItsCharterTakesEffect(
        int answer, string ending, int cost)
    {
        ContentDatabase content = Content.Value;
        CampaignSetup board = CampaignSetup.FromScenario(content, CampaignSetup.DefaultScenario, 123);
        ContentId eldmark = ContentId.Parse("core:culture/eldmark");
        ContentId karamsar = ContentId.Parse("core:culture/karamsar");
        FactionSetup crown = board.Factions.Single(faction => faction.Culture == eldmark && !faction.Minor);
        FactionSetup shah = board.Factions.Single(faction => faction.Culture == karamsar && !faction.Minor);
        var setup = new CampaignSetup(content, board.Seed,
            [crown with { Holds = [Loengard] }, shah with { Holds = [Mirzavan, Ridbruck] }], [],
            board.Regions.Where(region => region.Id == Loengard || region.Id == Ridbruck || region.Id == Mirzavan).ToArray(),
            calendar: board.Calendar, drifters: 4) { Wars = "none" };
        CampaignWorld world = CampaignWorld.Create(setup);
        int seat = world.RegionIndexOf(Loengard);
        int bridge = world.RegionIndexOf(Ridbruck);
        int oneFlame = world.FaithIndexOf(ContentId.Parse("core:faith/one_flame"));
        int firstLight = world.FaithIndexOf(ContentId.Parse("core:faith/first_light"));
        int toll = world.TaxIndexOf(ContentId.Parse("core:tax/toll"));
        int originalToll = world.CityAt(seat)!.TaxLevels[toll];
        int shardCount = world.ShardsHeld(0);
        Character pilgrim = Claim(world, bridge, oneFlame);
        int hero = pilgrim.Id;
        Assert.Equal(firstLight, world.FaithOfRegion(seat));
        Assert.Contains(seat, world.HolySitesOf(firstLight));
        Assert.DoesNotContain(seat, world.PilgrimageSitesOf(oneFlame));
        Through(world, 40);
        int choice = CourtEntry(world, Charter);
        Assert.True(choice >= 0);
        SagaEntry hearing = world.SagaLog[choice];
        Assert.Equal(seat, hearing.Region);
        world.Factions[0].Silver = 29;
        Assert.Equal("silver", world.SagaChoiceObstacle(hearing, world.SagaBeats[hearing.Beat].Options[0]));
        Assert.Null(world.SagaChoiceObstacle(hearing, world.SagaBeats[hearing.Beat].Options[1]));
        Assert.Equal("silver", world.SagaChoiceObstacle(hearing, world.SagaBeats[hearing.Beat].Options[2]));
        world.Factions[0].Silver = 100;
        Choose(world, choice, answer);
        Assert.Equal(100 - cost, world.Factions[0].Silver);
        Assert.Equal(answer == 2 ? 0 : originalToll, world.CityAt(seat)!.TaxLevels[toll]);
        Assert.Equal(shardCount, world.ShardsHeld(0));

        CampaignTestTravel.RideTo(world, pilgrim, seat);
        int due = hearing.Day + 22;
        ContentId outcome = Beat(ending);
        Through(world, due - 1);
        Assert.Equal(-1, CourtEntry(world, outcome));
        Assert.Equal("site", world.PilgrimageObstacle(pilgrim, seat, hero: true));
        world.Regions[seat].Food = 0;
        Through(world, due);
        Assert.True(CourtEntry(world, outcome) >= 0);
        Assert.Single(new[] { "01_royal_guard", "01_old_stairs", "01_open_door" }, branch => CourtEntry(world, Beat(branch)) >= 0);
        if (answer == 1)
        {
            Assert.True(world.Regions[seat].Food >= 18);
        }

        world = Reload(world, setup);
        pilgrim = world.CharacterById(hero)!;
        Assert.Equal(answer == 2, world.PilgrimageSitesOf(oneFlame).Contains(seat));
        Assert.DoesNotContain(seat, world.HolySitesOf(oneFlame));
        Assert.Equal("site", world.PilgrimageObstacle(pilgrim, seat, hero: false));
        if (answer == 2)
        {
            world.Regions[seat].Owner = 1;
            Assert.DoesNotContain(seat, world.PilgrimageSitesOf(oneFlame));
            world.Regions[seat].Owner = 0;
            Assert.Contains(seat, world.PilgrimageSitesOf(oneFlame));
        }

        int piety = world.PietyOf(pilgrim);
        Pray(world, pilgrim);
        Assert.Equal(answer == 2 ? 100 - CampaignWorld.PilgrimageSilver : 100, pilgrim.Silver);
        Assert.Equal(piety + (answer == 2 ? world.PilgrimagePietyOf(oneFlame) : 0), world.PietyOf(pilgrim));
        Assert.Equal(answer == 2, HeardPrayer(world, pilgrim));
        Assert.Equal(firstLight, world.FaithOfRegion(seat));
        Assert.Equal(oneFlame, world.FaithOf(pilgrim));

        AgeRecord record = WorldLegacy.Record(world, "shard-custody", CampaignSetup.DefaultScenario.Value, hero,
            AgeEnding.LaidDown, new PlainLegacyNames(content));
        Assert.Equal(outcome, Assert.Single(record.Decisions, item => item.Beat == Charter).EchoBeat);
        var annals = new WorldLegacy(new[] { record });
        CampaignSetup inherited = setup.WithLegacy(WorldLegacy.FromBytes(annals.ToBytes()));
        CampaignWorld successor = CampaignWorld.Create(inherited);
        Assert.Equal(answer == 2, successor.PilgrimageSitesOf(oneFlame).Contains(seat));
        if (answer == 2)
        {
            successor.Regions[seat].Owner = 1;
            Assert.DoesNotContain(seat, successor.PilgrimageSitesOf(oneFlame));
            successor.Regions[seat].Owner = 0;
            Character nextPilgrim = Claim(successor, seat, oneFlame);
            Pray(successor, nextPilgrim);
            Assert.True(HeardPrayer(successor, nextPilgrim));

            Through(successor, 40);
            int newCharter = CourtEntry(successor, Charter);
            Assert.True(newCharter >= 0);
            successor.Factions[0].Silver = 100;
            Choose(successor, newCharter, 0);
            Assert.Contains(seat, successor.PilgrimageSitesOf(oneFlame));
            Through(successor, successor.SagaLog[newCharter].Day + 22);
            Assert.DoesNotContain(seat, successor.PilgrimageSitesOf(oneFlame));
        }
    }

    private static CampaignWorld Reload(CampaignWorld old, CampaignSetup setup)
    {
        var writer = new SimWriter();
        old.Save(writer);
        CampaignWorld copy = CampaignWorld.Create(setup);
        copy.Load(new SimReader(writer.WrittenMemory));
        return copy;
    }

    private static Character Claim(CampaignWorld world, int region, int faith)
    {
        Character pilgrim = world.People.First(person => person.Post == CharacterPost.Drifter && person.IsAdultAt(world.Day, world.DaysPerYear));
        pilgrim.Region = region;
        world.ForceFaith(pilgrim, faith);
        world.Advance([new ClaimHeroCommand
        {
            Tick = world.Tick, PlayerId = CampaignWorld.HeroPlayerId(pilgrim.Id), Sequence = 0, CharacterId = pilgrim.Id,
        }]);
        return pilgrim;
    }

    private static void Pray(CampaignWorld world, Character pilgrim)
    {
        pilgrim.Silver = 100;
        world.Advance([new PilgrimageCommand
        {
            Tick = world.Tick, PlayerId = CampaignWorld.HeroPlayerId(pilgrim.Id), Sequence = 0, Site = Loengard,
        }]);
    }

    private static bool HeardPrayer(CampaignWorld world, Character pilgrim) =>
        world.SagaLog.Any(entry => entry.Hero == pilgrim.Id && entry.Beat == world.BeatIndex(Beat("02_first_prayer")));

    private static ContentId Beat(string suffix) => ContentId.Parse("core:saga/zzz_zzz_zzz_zz_eldmark_shard_" + suffix);

    private static int CourtEntry(CampaignWorld world, ContentId id)
    {
        int beat = world.BeatIndex(id);
        return Enumerable.Range(0, world.SagaLog.Count).FirstOrDefault(index =>
            world.SagaLog[index].Hero == -1 && world.SagaLog[index].Court == 0 && world.SagaLog[index].Beat == beat, -1);
    }

    private static void Choose(CampaignWorld world, int choice, int answer)
    {
        world.Advance([new ChooseSagaCommand { Tick = world.Tick, PlayerId = 0, Sequence = 0, Entry = choice, Option = answer }]);
        Assert.Equal(answer, world.SagaChosen(choice));
    }

    private static void Through(CampaignWorld world, int day)
    {
        while (world.Day <= day)
        {
            world.Advance(Array.Empty<SimCommand>());
        }
    }
}
