using Hanul.Sim.Campaign;
using Hanul.Sim.Campaign.People;
using Hanul.Sim.Content;
using Hanul.Sim.Core;
using Xunit;

namespace Hanul.Sim.Tests;

public sealed class CampaignRoadEscortTests
{
    [Fact]
    public void CaravanGuardsHelpOnlyWhileTravellingTogether()
    {
        ContentDatabase content = ContentDatabase.LoadDirectory(RepoPaths.ContentRoot);
        CampaignSetup setup = CampaignSetup.BorderWar(content, 8,
            ContentId.Parse("core:culture/hanmoe"), ContentId.Parse("core:culture/cheonwon"));
        var simulation = new Simulation<CampaignWorld>(CampaignWorld.Create(setup));
        CampaignWorld world = simulation.World;
        Character hero = world.People.First(p => p.IsAlive && p.Post == CharacterPost.Drifter
            && p.Region >= 0 && !world.IsSea(p.Region) && p.IsAdultAt(world.Day, world.DaysPerYear));
        simulation.Submit(new ClaimHeroCommand
        {
            Tick = world.Tick, PlayerId = CampaignWorld.HeroPlayerId(hero.Id),
            Sequence = 0, CharacterId = hero.Id,
        });
        simulation.Step();

        Passer? caravan = null;
        for (int day = 0; day < 20 && caravan is null; day++)
        {
            for (int i = 0; i < CampaignWorld.TicksPerDay; i++)
            {
                simulation.Step();
            }

            caravan = world.Passers.FirstOrDefault(p => world.PasserKindOf(p).Offers.Contains("escort")
                && world.PasserKindOf(p).Guards > 0);
        }

        Assert.NotNull(caravan);
        // Fix the encounter to the current tick; no chance roll is needed to test displayed odds.
        caravan.Start = world.Tick;
        caravan.Arrive = world.Tick + CampaignWorld.TicksPerHour;
        world.Ways[caravan.Way].Camp = 5;
        hero.Set(Ability.Valour, 55);
        hero.Region = caravan.From;
        hero.TravelTo = caravan.To;
        hero.ArriveTick = caravan.Arrive;

        int Odds() => world.BanditOdds(hero, caravan.Way);
        int alone = Odds();
        caravan.Escort = hero.Id;
        Assert.True(Odds() > alone, "a caravan's guards help its fellow traveller");

        // Turning back or stopping at the origin cannot grant the caravan's support.
        hero.Region = caravan.To;
        hero.TravelTo = caravan.From;
        int reverseWithAssignment = Odds();
        caravan.Escort = -1;
        Assert.Equal(Odds(), reverseWithAssignment);

        hero.Region = caravan.From;
        hero.TravelTo = -1;
        int stopped = Odds();
        caravan.Escort = hero.Id;
        Assert.Equal(stopped, Odds());
    }
}
