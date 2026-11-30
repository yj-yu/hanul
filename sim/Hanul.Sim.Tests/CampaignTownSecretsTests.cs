using Hanul.Sim.Campaign;
using Hanul.Sim.Campaign.People;
using Hanul.Sim.Content;
using Hanul.Sim.Core;
using Hanul.Sim.Hashing;
using Hanul.Sim.Serialization;
using Xunit;

namespace Hanul.Sim.Tests;

public sealed class CampaignTownSecretsTests
{
    private static readonly Lazy<ContentDatabase> Content = new(() => ContentDatabase.LoadDirectory(RepoPaths.ContentRoot));
    private static readonly ContentId Hanmoe = ContentId.Parse("core:culture/hanmoe");
    private static readonly ContentId Cheonwon = ContentId.Parse("core:culture/cheonwon");

    private static CampaignWorld Border(ulong seed) => CampaignWorld.Create(CampaignSetup.BorderWar(Content.Value, seed, Hanmoe, Cheonwon));

    private static (Simulation<CampaignWorld> Simulation, Character Hero, int Sequence) Hero(ulong seed)
    {
        var simulation = new Simulation<CampaignWorld>(Border(seed));
        CampaignWorld world = simulation.World;
        Character hero = world.People.First(p => p.IsAlive && p.Post == CharacterPost.Drifter && p.Region >= 0 && p.IsAdultAt(world.Day, world.DaysPerYear)
            && world.TownSpotsOf(p.Region).Count > 0);
        int sequence = 0;
        simulation.Submit(new ClaimHeroCommand { Tick = world.Tick, PlayerId = CampaignWorld.HeroPlayerId(hero.Id), Sequence = sequence++, CharacterId = hero.Id });
        simulation.Step();
        for (int i = 0; i < 6 && world.EncounterOf(hero.Id) is not null; i++)
        {
            simulation.Submit(new AnswerEncounterCommand { Tick = world.Tick, PlayerId = CampaignWorld.HeroPlayerId(hero.Id), Sequence = sequence++, Option = 0 });
            simulation.Step();
        }

        Assert.Null(world.EncounterOf(hero.Id));
        return (simulation, hero, sequence);
    }

    private static void Search(Simulation<CampaignWorld> simulation, Character hero, TownSpot spot, ref int sequence)
    {
        CampaignWorld world = simulation.World;
        simulation.Submit(new SearchTownSpotCommand
        {
            Tick = world.Tick, PlayerId = CampaignWorld.HeroPlayerId(hero.Id), Sequence = sequence++, Region = world.LocationOf(hero), X = spot.X, Y = spot.Y,
        });
        simulation.Step();
    }

    [Fact]
    public void TownsKeepHiddenSpotsOnTheirStreetsApartFromEachOther()
    {
        CampaignWorld world = Border(7);
        int towns = 0;
        for (int r = 0; r < world.Regions.Count; r++)
        {
            IReadOnlyList<TownSpot> spots = world.TownSpotsOf(r);
            if (spots.Count == 0)
            {
                continue;
            }

            towns++;
            TownPlan plan = world.TownPlanOf(r);
            Assert.True(spots.Count <= 6);
            for (int i = 0; i < spots.Count; i++)
            {
                Assert.True(plan[spots[i].X, spots[i].Y] is TownTile.Road or TownTile.Lane, $"spot {spots[i]} is not on a street");
                Assert.Contains(spots[i].Kind, new[] { "lane", "water", "wall" });
                for (int j = 0; j < i; j++)
                {
                    Assert.True(Math.Abs(spots[i].X - spots[j].X) + Math.Abs(spots[i].Y - spots[j].Y) >= 8);
                }
            }

            Assert.Equal(spots, Border(7).TownSpotsOf(r));
        }

        Assert.True(towns > world.Regions.Count / 2, $"only {towns} of {world.Regions.Count} towns have hidden spots");
    }

    [Fact]
    public void SearchingASpotOpensAFindAndTheSpotStaysBareAWhile()
    {
        (Simulation<CampaignWorld> simulation, Character hero, int sequence) = Hero(11);
        CampaignWorld world = simulation.World;
        int where = world.LocationOf(hero);
        TownSpot spot = world.TownSpotsOf(where)[0];
        Assert.Null(world.TownSpotObstacle(hero, where, spot.X, spot.Y));

        Search(simulation, hero, spot, ref sequence);
        ActiveEncounter? found = world.EncounterOf(hero.Id);
        Assert.NotNull(found);
        Assert.Contains("hidden", world.EncounterList[found!.Def].Venues);
        Assert.Equal(world.Day, world.TownSpotSearchedOn(where, spot.X, spot.Y));

        simulation.Submit(new AnswerEncounterCommand { Tick = world.Tick, PlayerId = CampaignWorld.HeroPlayerId(hero.Id), Sequence = sequence++, Option = 0 });
        simulation.Step();
        Assert.Equal("searched", world.TownSpotObstacle(hero, where, spot.X, spot.Y));
        Assert.Equal("spot", world.TownSpotObstacle(hero, where, -5, -5));
    }

    [Fact]
    public void SearchesSurviveSaveAndLoadAndFeedTheHash()
    {
        (Simulation<CampaignWorld> simulation, Character hero, int sequence) = Hero(13);
        CampaignWorld world = simulation.World;
        var before = new StateHasher();
        world.WriteHash(before);
        TownSpot spot = world.TownSpotsOf(world.LocationOf(hero))[0];
        Search(simulation, hero, spot, ref sequence);
        Assert.True(world.TownSpotSearchedOn(world.LocationOf(hero), spot.X, spot.Y) >= 0);

        var writer = new SimWriter();
        world.Save(writer);
        CampaignWorld copy = Border(13);
        copy.Load(new SimReader(writer.ToArray()));
        var a = new StateHasher();
        var b = new StateHasher();
        world.WriteHash(a);
        copy.WriteHash(b);
        Assert.Equal(a.Finish(), b.Finish());
        Assert.NotEqual(before.Finish(), a.Finish());
        Assert.Equal(world.TownSpotSearchedOn(world.LocationOf(hero), spot.X, spot.Y), copy.TownSpotSearchedOn(world.LocationOf(hero), spot.X, spot.Y));
    }
}
