using Hanul.Sim.Campaign;
using Hanul.Sim.Campaign.People;
using Hanul.Sim.Content;
using Hanul.Sim.Core;
using Xunit;

namespace Hanul.Sim.Tests;

/// <summary>
/// Legends and war: a victory carries the victor's spreading legend one town farther and takes the field's town from
/// the beaten general's legend, and a court's traditions of a matching pillar make its people's legends stronger.
/// </summary>
public sealed class CampaignLegendWarTests
{
    private static readonly Lazy<ContentDatabase> Content = new(() => ContentDatabase.LoadDirectory(RepoPaths.ContentRoot));
    private static readonly ContentId Hanmoe = ContentId.Parse("core:culture/hanmoe");
    private static readonly ContentId Cheonwon = ContentId.Parse("core:culture/cheonwon");

    [Fact]
    public void AVictoryCarriesTheVictorsLegendFartherAndTakesTheFieldFromTheBeatenGeneralsLegend()
    {
        CampaignWorld world = CampaignWorld.Create(CampaignSetup.BorderWar(Content.Value, 402, Hanmoe, Cheonwon));
        Character victor = world.People.First(p => p.IsAlive && p.Culture == Hanmoe && p.Region >= 0 && p.IsAdultAt(world.Day, world.DaysPerYear));
        Character beaten = world.People.First(p => p.IsAlive && p.Id != victor.Id && p.Region >= 0 && p.IsAdultAt(world.Day, world.DaysPerYear));
        beaten.Region = world.LinksOf(world.LocationOf(victor))[0];
        LegendDef folk = world.LegendDefs.First(d => d.Theme == LegendTheme.Folk);
        SpreadLegend theirs = world.StartLegend(beaten, folk, -1);
        LegendDef deed = world.LegendDefs.First(d => d.Theme == LegendTheme.Valour && d.Regions >= 8);
        SpreadLegend ours = world.StartLegend(victor, deed, -1);
        int field = theirs.Origin;

        world.LegendsAfterBattle(victor.Id, beaten.Id, field);

        Assert.Contains(field, ours.Regions);
        Assert.DoesNotContain(field, theirs.Regions);
        Assert.Equal(3, ours.Regions.Count); // where it began, the field, and one more for the victory
    }

    [Fact]
    public void ACourtsMartialTraditionsMakeItsPeoplesTalesOfValourStronger()
    {
        CampaignWorld world = CampaignWorld.Create(CampaignSetup.BorderWar(Content.Value, 403, Hanmoe, Cheonwon));
        LegendDef deed = world.LegendDefs.First(d => d.Theme == LegendTheme.Valour);
        Character? person = world.People.FirstOrDefault(p => p.IsAlive && p.Faction >= 0
            && world.TraditionsOf(p.Faction).Any(t => world.TraditionList[t].Pillar == TraditionPillar.Martial));
        Assert.NotNull(person);
        int martial = world.TraditionsOf(person!.Faction).Count(t => world.TraditionList[t].Pillar == TraditionPillar.Martial);

        Assert.Equal(martial * CampaignWorld.LegendTraditionStrength, world.TraditionLegendStrength(person, LegendTheme.Valour));
        Assert.True(world.LegendStrength(person, deed) >= deed.Strength + world.TraditionLegendStrength(person, LegendTheme.Valour));
    }
}
