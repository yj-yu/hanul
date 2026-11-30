using Hanul.Sim.Campaign;
using Hanul.Sim.Campaign.People;
using Hanul.Sim.Content;
using Hanul.Sim.Core;
using Xunit;

namespace Hanul.Sim.Tests;

/// <summary>
/// Cultural traditions: every culture keeps at least one; a court's traditions count in its realm numbers; a legend
/// about one of a tradition's people is stronger; and a victory carries the victor's spreading legend farther, the
/// more so by tradition, taking the field's town from the beaten general's legend.
/// </summary>
public sealed class CampaignTraditionTests
{
    private static readonly Lazy<ContentDatabase> Content = new(() => ContentDatabase.LoadDirectory(RepoPaths.ContentRoot));
    private static readonly ContentId Hanmoe = ContentId.Parse("core:culture/hanmoe");
    private static readonly ContentId Cheonwon = ContentId.Parse("core:culture/cheonwon");

    [Fact]
    public void EveryCultureKeepsATraditionAndItsCourtsCountIt()
    {
        CampaignWorld world = CampaignWorld.Create(CampaignSetup.BorderWar(Content.Value, 401, Hanmoe, Cheonwon));
        foreach (var culture in Content.Value.Cultures)
        {
            Assert.NotEmpty(world.TraditionsOf(culture.Id));
        }

        for (int f = 0; f < world.Factions.Count; f++)
        {
            foreach (int t in world.TraditionsOfFaction(f))
            {
                Assert.Contains(world.Factions[f].Culture, world.TraditionDefs[t].Cultures);
            }
        }

        int hanmoe = Enumerable.Range(0, world.Factions.Count).First(f => world.Factions[f].Culture == Hanmoe);
        int rest = world.TraditionsOfFaction(hanmoe).Sum(t => world.TraditionDefs[t].Effects.Where(e => e.Stat == RealmStat.Rest).Sum(e => e.Value));
        Assert.True(rest > 0);
        Assert.True(world.RealmStatOf(hanmoe, RealmStat.Rest) >= rest);
    }

    [Fact]
    public void AVictoryCarriesTheVictorsLegendFartherAndTakesTheFieldFromTheBeatenGeneralsLegend()
    {
        CampaignWorld world = CampaignWorld.Create(CampaignSetup.BorderWar(Content.Value, 402, Hanmoe, Cheonwon));
        Character victor = world.People.First(p => p.IsAlive && p.Culture == Hanmoe && p.Region >= 0 && p.IsAdultAt(world.Day, world.DaysPerYear));
        Character beaten = world.People.First(p => p.IsAlive && p.Id != victor.Id && p.Region >= 0 && p.IsAdultAt(world.Day, world.DaysPerYear));
        beaten.Region = world.LinksOf(world.LocationOf(victor))[0];
        LegendDef folk = world.LegendDefs.First(d => d.Theme == LegendTheme.Folk);
        SpreadLegend theirs = world.StartLegend(beaten, folk, -1);
        LegendDef bridge = world.LegendDefs.First(d => d.Theme == LegendTheme.Valour && d.Regions >= 8);
        SpreadLegend ours = world.StartLegend(victor, bridge, -1);
        int field = theirs.Origin;
        int fame = victor.Fame;
        int spread = world.TraditionsOf(victor.Culture).Sum(t => world.TraditionDefs[t].VictorySpread);
        int expectedFame = world.TraditionsOf(victor.Culture).Sum(t => world.TraditionDefs[t].VictoryFame);
        Assert.True(spread > 0);

        world.LegendsAfterBattle(victor.Id, beaten.Id, field);

        Assert.Contains(field, ours.Regions);
        Assert.DoesNotContain(field, theirs.Regions);
        Assert.Equal(2 + 1 + spread, ours.Regions.Count); // where it began, the field, one for the victory, more by tradition
        Assert.Equal(fame + expectedFame, victor.Fame);
        Assert.True(world.LegendStrength(victor, bridge) >= bridge.Strength + world.TraditionLegendStrength(victor, LegendTheme.Valour));
    }
}
