using Hanul.Sim.Campaign;
using Hanul.Sim.Content;
using Xunit;

namespace Hanul.Sim.Tests;

/// <summary>Minor lords: the lesser lordships a scenario seats inside each big culture's land.</summary>
public sealed class CampaignMinorLordTests
{
    private static readonly Lazy<ContentDatabase> Content = new(() => ContentDatabase.LoadDirectory(RepoPaths.ContentRoot));
    private static readonly ContentId FiveContinents = ContentId.Parse("core:scenario/five_continents");

    [Fact]
    public void TheFiveContinentsSeatMinorLordsBesideEveryBigCourt()
    {
        CampaignSetup setup = CampaignSetup.FromScenario(Content.Value, FiveContinents, 3);
        CampaignWorld world = CampaignWorld.Create(setup);
        Faction[] lords = world.Factions.Where(f => f.Minor).ToArray();
        Assert.InRange(lords.Length, 15, 40);
        Assert.InRange(world.Factions.Count, 35, 60);
        foreach (Faction lord in lords)
        {
            Assert.Equal(lord.Index, world.Regions[lord.Seat].Owner);
            Assert.Equal(lord.Seat, world.CapitalOf(lord.Index));
            Assert.False(world.RegionData(lord.Seat).Capital);
            Assert.Equal(lord.Culture, world.RegionData(lord.Seat).Culture);
            Assert.NotNull(world.RulerOf(lord.Index));
            Assert.Contains(world.Armies, a => a.Faction == lord.Index && world.RegionOf(a) == lord.Seat);
            Assert.Contains("영주령", lord.Names.Ko, StringComparison.Ordinal);
        }

        // The culture's main court still rules from the capital and keeps most of its land.
        foreach (Faction court in world.Factions.Where(f => !f.Minor))
        {
            Assert.True(world.RegionData(world.CapitalOf(court.Index)).Capital);
            int kin = lords.Where(l => l.Culture == court.Culture).Sum(l => world.RegionsHeld(l.Index));
            Assert.True(world.RegionsHeld(court.Index) > kin);
        }
    }

    [Fact]
    public void MinorLordsOpenAtPeaceAndOnGoodTermsWithTheirKin()
    {
        CampaignWorld world = CampaignWorld.Create(CampaignSetup.FromScenario(Content.Value, FiveContinents, 3));
        for (int a = 0; a < world.Factions.Count; a++)
        {
            for (int b = 0; b < world.Factions.Count; b++)
            {
                if (a != b && (world.Factions[a].Minor || world.Factions[b].Minor))
                {
                    Assert.False(world.AtWar(a, b));
                }
            }
        }

        Faction lord = world.Factions.First(f => f.Minor);
        int court = world.Factions.First(f => !f.Minor && f.Culture == lord.Culture).Index;
        Assert.True(world.OpinionOf(lord.Index, court) > 0);
    }

    [Fact]
    public void TheSameContentAlwaysSeatsTheSameLords()
    {
        CampaignSetup one = CampaignSetup.FromScenario(Content.Value, FiveContinents, 1);
        CampaignSetup two = CampaignSetup.FromScenario(Content.Value, FiveContinents, 99);
        Assert.Equal(one.Factions.Select(f => f.Seat), two.Factions.Select(f => f.Seat));
        Assert.Equal(one.Factions.Select(f => string.Join(",", f.Holds ?? Array.Empty<ContentId>())), two.Factions.Select(f => string.Join(",", f.Holds ?? Array.Empty<ContentId>())));
    }

    [Fact]
    public void TheWorldWarKeepsItsSevenCourts()
    {
        CampaignWorld world = CampaignWorld.Create(CampaignSetup.WorldWar(Content.Value, 1));
        Assert.DoesNotContain(world.Factions, f => f.Minor);
    }
}
