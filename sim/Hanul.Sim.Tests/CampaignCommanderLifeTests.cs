
using Hanul.Sim.Campaign;
using Hanul.Sim.Campaign.Ai;
using Hanul.Sim.Campaign.People;
using Hanul.Sim.Content;
using Hanul.Sim.Core;
using Hanul.Sim.Hashing;
using Hanul.Sim.Numerics;
using Hanul.Sim.Serialization;
using Xunit;

namespace Hanul.Sim.Tests;

public sealed class CampaignCommanderLifeTests
{
    private static readonly ContentDatabase Content = ContentDatabase.LoadDirectory(RepoPaths.ContentRoot);

    [Fact]
    public void AnUncommittedTravellerChoosesAFamiliarTownAndRespectsClosedGatesAndPlayerControl()
    {
        CampaignWorld world = CampaignWorld.Create(Setup(26));
        Character person = world.People.First(p => p.Post == CharacterPost.Drifter && world.MayTravel(p));
        (int from, int to) = Enumerable.Range(0, world.RegionCount)
            .SelectMany(r => world.LinksOf(r).Where(n => world.CityAt(r) is not null && world.CityAt(n) is not null
                && world.Regions[r].Owner == world.Regions[n].Owner).Select(n => (r, n))).First();
        person.Region = from;
        foreach (int link in world.LinksOf(from))
        {
            world.Regions[link].CapturingFaction = 0;
            world.Regions[link].Food = 0;
        }
        world.Regions[to].CapturingFaction = -1;
        world.Regions[to].Food = 60;
        world.Regions[from].Food = 0;
        world.AddRepute(person, to, 80);
        world.CityAt(to)!.Peril = 0;

        Assert.Equal(to, world.ChooseUncommittedRide(person, 0));
        world.CityAt(to)!.Peril = 2;
        Assert.Equal(-1, world.ChooseUncommittedRide(person, 0));
        world.CityAt(to)!.Peril = 0;

        int player = CampaignWorld.HeroPlayerId(person.Id);
        world.Advance(new SimCommand[] { new ClaimHeroCommand { Tick = world.Tick, PlayerId = player, Sequence = 0, CharacterId = person.Id } });
        Assert.Equal(-1, world.ChooseUncommittedRide(person, 0));
    }

    [Fact]
    public void RecoveryAssessmentAndAiCommandsAreStableAfterLoading()
    {
        CampaignWorld world = CampaignWorld.Create(Setup(31));
        Army army = world.Armies.First(a => a.IsAlive && a.Faction >= 0 && a.Node >= 0);
        army.Fatigue = Fix64.FromInt(85);
        army.Morale = Fix64.FromInt(30);
        Assert.True(CampaignAi.ShouldRecover(world, army));

        var writer = new SimWriter();
        world.Save(writer);
        CampaignWorld restored = CampaignWorld.Create(Setup(31));
        restored.Load(new SimReader(writer.WrittenMemory));

        var before = new CampaignAi(army.Faction, army.Faction).Think(world).ToArray();
        var after = new CampaignAi(army.Faction, army.Faction).Think(restored).ToArray();
        Assert.Equal(before, after);
        Assert.Equal(Hash(world), Hash(restored));

        Army healthy = restored.ArmyById(army.Id)!;
        healthy.Fatigue = Fix64.FromInt(12);
        healthy.Morale = Fix64.FromInt(75);
        Assert.False(CampaignAi.ShouldRecover(restored, healthy));
    }

    private static CampaignSetup Setup(ulong seed) =>
        CampaignSetup.FromScenario(Content, ContentId.Parse("core:scenario/five_continents"), seed);

    private static ulong Hash(CampaignWorld world)
    {
        var hash = new StateHasher();
        world.WriteHash(hash);
        return hash.Finish();
    }
}


