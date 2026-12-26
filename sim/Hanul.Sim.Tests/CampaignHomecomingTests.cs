using Hanul.Sim.Campaign;
using Hanul.Sim.Campaign.People;
using Hanul.Sim.Content;
using Xunit;

namespace Hanul.Sim.Tests;

public sealed class CampaignHomecomingTests
{
    private static readonly Lazy<ContentDatabase> Content = new(() => ContentDatabase.LoadDirectory(RepoPaths.ContentRoot));

    [Theory]
    [InlineData(true, 11, 20)]
    [InlineData(true, 0, 20)]
    [InlineData(false, 11, 0)]
    public void OneRosterServesBothTheFieldAndTheTown(bool guard, int locals, int reserve)
    {
        var world = CampaignWorld.Create(CampaignSetup.BorderWar(Content.Value, 7,
            ContentId.Parse("core:culture/hanmoe"), ContentId.Parse("core:culture/cheonwon")));
        var ruler = world.RulerOf(1)!;
        var army = world.Armies.First(a => a.IsAlive && a.Faction == ruler.Faction && !a.Militia
            && a.State == ArmyState.Idle && a.Node >= 0 && world.Regions[a.Node].Owner == ruler.Faction);
        ruler.Region = army.Node;
        int player = CampaignWorld.HeroPlayerId(ruler.Id);
        world.Advance([new ClaimHeroCommand { Tick = 0, PlayerId = player, Sequence = 0, CharacterId = ruler.Id, Needs = true }]);
        world.Advance([new TakeFieldCommand { Tick = 1, PlayerId = player, Sequence = 1, ArmyId = army.Id }]);
        Assert.Equal(army.Id, ruler.Army);
        var town = world.Regions[army.Node];
        town.Recruits = locals;
        army.Squads[0] = army.Squads[0].Seasoned(army.Squads[0].Count - 15);
        int initial = army.Strength;
        Assert.Null(world.QuoteHomecoming(army.Id, army.Node, player, guard));
        army.Battles = 1;
        var offer = Assert.IsType<HomecomingOffer>(world.QuoteHomecoming(army.Id, army.Node, player, guard));
        Assert.Equal(guard ? CampaignWorld.MilitiaMinimum - locals : locals, offer.Count);
        var command = new HomecomingCommand
        {
            Tick = world.Tick, PlayerId = player, Sequence = 2, ArmyId = army.Id, Region = army.Node,
            ExpectedStrength = initial, ExpectedRecruits = locals, Unit = offer.Unit, GuardTown = guard,
        };
        world.Advance([command with { ExpectedStrength = initial + 1 }]);
        Assert.Equal(initial, army.Strength);
        Assert.Equal(locals, town.Recruits);

        world.Advance([command with { Tick = world.Tick, Sequence = 3 }, command with { Tick = world.Tick, Sequence = 4 }]);
        Assert.Equal(reserve, town.Recruits);
        Assert.Equal(initial + locals - reserve, army.Strength);
        Assert.All(army.Squads, s => Assert.InRange(s.Veterans, 0, s.Count));
        Assert.Null(world.QuoteHomecoming(army.Id, army.Node, player, false));
        var rebuild = world.QuoteHomecoming(army.Id, army.Node, player, true);
        if (guard) Assert.Null(rebuild);
        else Assert.Equal(CampaignWorld.MilitiaMinimum, rebuild?.Count);
    }
}
