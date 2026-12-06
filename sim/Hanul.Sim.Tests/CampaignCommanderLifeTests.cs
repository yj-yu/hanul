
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
        Character friend = world.People.First(p => p.Id != person.Id && p.Post == CharacterPost.Drifter && world.MayTravel(p));
        friend.Region = to;
        person.ChangeRelation(friend.Id, 80);
        world.CityAt(to)!.Peril = 0;

        Assert.Equal(to, world.ChooseUncommittedRide(person));
        world.CityAt(to)!.Peril = 2;
        Assert.Equal(-1, world.ChooseUncommittedRide(person));
        world.CityAt(to)!.Peril = 0;

        int player = CampaignWorld.HeroPlayerId(person.Id);
        world.Advance(new SimCommand[] { new ClaimHeroCommand { Tick = world.Tick, PlayerId = player, Sequence = 0, CharacterId = person.Id } });
        Assert.Equal(-1, world.ChooseUncommittedRide(person));
    }

    [Fact]
    public void PeopleOnTheSameRoadChooseDifferentTownsBecauseTheyTrustDifferentPeople()
    {
        CampaignWorld world = CampaignWorld.Create(Setup(26));
        Character[] people = world.People.Where(p => p.Post == CharacterPost.Drifter && world.MayTravel(p)).Take(4).ToArray();
        int from = Enumerable.Range(0, world.RegionCount).First(r => NearbyTowns(r).Take(2).Count() == 2);
        int[] towns = NearbyTowns(from).Take(2).ToArray();
        world.Regions[from].Food = 0;
        foreach (int link in world.LinksOf(from))
        {
            world.Regions[link].Food = 0;
            world.Regions[link].CapturingFaction = 0;
        }
        for (int i = 0; i < towns.Length; i++)
        {
            world.Regions[towns[i]].Food = 60;
            world.Regions[towns[i]].CapturingFaction = -1;
            world.CityAt(towns[i])!.Peril = 0;
            people[2 + i].Region = towns[i];
        }

        for (int i = 0; i < 2; i++)
        {
            Character person = people[i];
            person.Region = from;
            person.Relations.Clear();
            person.ChangeRelation(people[2 + i].Id, 100);
            person.ChangeRelation(people[3 - i].Id, -100);
            Assert.Equal(towns[i], world.ChooseUncommittedRide(person));
        }

        IEnumerable<int> NearbyTowns(int region) => world.LinksOf(region).Where(to => world.CityAt(to) is not null
            && world.Regions[to].Owner == world.Regions[region].Owner
            && world.RideTicks(people[0], region, to) < CampaignWorld.TicksPerDay * 2
            && world.TradeWarClosureBetween(region, to) == WartimeTradeClosure.None);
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


