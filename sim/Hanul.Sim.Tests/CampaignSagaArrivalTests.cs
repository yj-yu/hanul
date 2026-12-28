using Hanul.Sim.Campaign;
using Hanul.Sim.Campaign.People;
using Hanul.Sim.Content;
using Hanul.Sim.Serialization;
using Xunit;

namespace Hanul.Sim.Tests;

public sealed class CampaignSagaArrivalTests
{
    private static readonly ContentDatabase Content = ContentDatabase.LoadDirectory(RepoPaths.ContentRoot);
    private static readonly ContentId Tower = Region("misttower");
    private static readonly ContentId Story = ContentId.Parse("core:saga/h06_tower");

    [Fact]
    public void TheTowerIsDiscoveredOnceOnTheLastStepAfterMidnight()
    {
        CampaignWorld world = ApproachTower(steps: 2);
        Army army = world.Armies[0];
        Character hero = world.People[army.General];
        int tower = world.RegionIndexOf(Tower);
        int beat = world.BeatIndex(Story);
        int lore = world.LoreIndex(ContentId.Parse("core:lore/towers_stir"));
        world.Advance([]);
        Assert.Equal(CampaignWorld.TicksPerDay, world.Tick);
        Assert.Equal(tower, world.LocationOf(hero)); // The nearer end of the link already changed.
        Assert.Equal(-1, army.Node);
        Assert.False(world.BeatHappened(beat, -1, hero.Id));
        Assert.False(world.KnowsLore(lore, -1, hero.Id));

        var restored = NewWorld();
        restored.Load(new SimReader(Save(world)));
        int fame = hero.Fame;
        var pending = world.SagaPendings.ToArray();
        world.Advance([]);
        restored.Advance([]);
        Assert.Equal(Save(world), Save(restored));
        Assert.Equal(tower, army.Node);
        Assert.Equal(fame + world.SagaBeats[beat].Fame, hero.Fame);
        Assert.True(world.KnowsLore(lore, -1, hero.Id));
        Assert.Equal(pending, world.SagaPendings);
        Assert.Single(world.Events, e => e.Kind == CampaignEventKind.SagaBeat && e.Value == beat
            && e.Tick == world.Tick - 1 && e.CharacterA == hero.Id && e.Region == tower);

        while (world.Tick < 2 * CampaignWorld.TicksPerDay)
        {
            world.Advance([]);
        }

        SagaEntry entry = Assert.Single(world.SagaLog, e => e.Beat == beat && e.Hero == hero.Id);
        Assert.Equal((1, tower), (entry.Day, entry.Region));
    }

    [Fact]
    public void TurningBackOnTheLastStepDoesNotDiscoverTheTower()
    {
        CampaignWorld world = ApproachTower(steps: 1);
        Army army = world.Armies[0];
        int home = army.EdgeFrom;
        world.Advance([new ArmyMoveCommand
        {
            Tick = world.Tick, PlayerId = CampaignWorld.HeroPlayerId(army.General), Sequence = 2,
            ArmyId = army.Id, Target = world.RegionData(home).Id, FixedPath = [home],
        }]);
        Assert.Equal((world.RegionIndexOf(Tower), home), (army.EdgeFrom, army.EdgeTo));
        army.Progress = world.LinkLength(army.EdgeFrom, home) - world.MarchPerTick(army, army.EdgeFrom, home);
        world.Advance([]);
        Assert.Equal(home, army.Node);
        Assert.False(world.BeatHappened(world.BeatIndex(Story), -1, army.General));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void PassingThroughOrOpeningBattleAtMidnightIsNotAVisit(bool passingThrough)
    {
        CampaignWorld world = ApproachTower(steps: 1, passingThrough);
        Army army = world.Armies[0];
        int tower = world.RegionIndexOf(Tower);
        if (!passingThrough)
        {
            world.Armies[1].Node = tower;
        }

        world.Advance([]);
        Assert.Equal(tower, army.Node);
        Assert.Equal(passingThrough ? ArmyState.Marching : ArmyState.InBattle, army.State);
        Assert.False(world.BeatHappened(world.BeatIndex(Story), -1, army.General));
    }

    [Theory]
    [InlineData("veinfen", "cloudtower", "h06_tower")]
    [InlineData("maenaru", "baramjae", "h07_great_well")]
    [InlineData("canalmarket", "veinden", "h08_wild_well")]
    public void TheRiderDiscoversThePlaceOnArrival(string from, string to, string story)
    {
        CampaignWorld world = NewWorld();
        Character hero = world.People.First(p => p.Post == CharacterPost.Drifter && world.MayTravel(p));
        hero.Region = world.RegionIndexOf(Region(from));
        int destination = world.RegionIndexOf(Region(to));
        int beat = world.BeatIndex(ContentId.Parse($"core:saga/{story}"));

        // A rider leaving a wild well is still listed at that well at midnight.
        if (from == "veinfen")
        {
            while (world.Tick < CampaignWorld.TicksPerDay - 1)
            {
                world.Advance([]);
            }
        }

        world.Advance([Claim(world, hero.Id), new TravelCommand
        {
            Tick = world.Tick, PlayerId = CampaignWorld.HeroPlayerId(hero.Id), Sequence = 1, Region = destination,
        }]);
        Assert.Equal(destination, hero.TravelTo);
        Assert.False(world.BeatHappened(beat, -1, hero.Id));
        if (from == "veinfen")
        {
            Assert.False(world.BeatHappened(world.BeatIndex(ContentId.Parse("core:saga/h08_wild_well")), -1, hero.Id));
            Assert.False(world.KnowsLore(world.LoreIndex(ContentId.Parse("core:lore/wild_wells")), -1, hero.Id));
        }

        int before = world.SagaLog.Count;
        hero.ArriveTick = world.Tick;
        world.Advance([]);
        Assert.Equal(destination, hero.Region);
        SagaEntry entry = Assert.Single(world.SagaLog.Skip(before));
        Assert.Equal((hero.Id, beat, destination), (entry.Hero, entry.Beat, entry.Region));
    }

    private static CampaignWorld ApproachTower(int steps, bool passingThrough = false)
    {
        CampaignWorld world = NewWorld();
        while (world.Tick < CampaignWorld.TicksPerDay - 2)
        {
            world.Advance([]);
        }

        Army army = world.Armies[0];
        world.Advance([Claim(world, army.General), new ArmyMoveCommand
        {
            Tick = world.Tick, PlayerId = CampaignWorld.HeroPlayerId(army.General), Sequence = 1, ArmyId = army.Id,
            Target = passingThrough ? Region("starlake") : Tower, Via = passingThrough ? Tower : null,
        }]);
        Assert.Equal(world.RegionIndexOf(Tower), army.EdgeTo);
        army.Progress = world.LinkLength(army.EdgeFrom, army.EdgeTo)
            - world.MarchPerTick(army, army.EdgeFrom, army.EdgeTo) * steps;
        return world;
    }

    private static ClaimHeroCommand Claim(CampaignWorld world, int id) => new()
    {
        Tick = world.Tick, PlayerId = CampaignWorld.HeroPlayerId(id), Sequence = 0, CharacterId = id,
    };

    private static ContentId Region(string name) => ContentId.Parse($"core:region/{name}");

    private static CampaignWorld NewWorld()
    {
        var mist = Content.GetCulture(Content.GetRegion(Tower).Culture);
        var hanmoe = Content.GetCulture(Content.GetRegion(Region("baramjae")).Culture);
        string[] places = ["lanterncity", "misttower", "starlake", "veinfen", "cloudtower", "maenaru", "baramjae", "canalmarket", "veinden"];
        return CampaignWorld.Create(new CampaignSetup(Content, 1, [new(mist.Id, mist.Names), new(hanmoe.Id, hanmoe.Names)],
            [new(0, Region("lanterncity"), CampaignSetup.StandardArmy(Content, mist.Id, 1)),
             new(1, Region("baramjae"), CampaignSetup.StandardArmy(Content, hanmoe.Id, 1))],
            places.Select(name => Content.GetRegion(Region(name))).ToArray()));
    }

    private static byte[] Save(CampaignWorld world)
    {
        var writer = new SimWriter();
        world.Save(writer);
        return writer.ToArray();
    }
}
