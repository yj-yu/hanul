using Hanul.Sim.Campaign;
using Hanul.Sim.Campaign.People;
using Hanul.Sim.Content;
using Hanul.Sim.Core;
using Hanul.Sim.Serialization;
using Xunit;

namespace Hanul.Sim.Tests;

public sealed class PeaceCaptureTests
{
    private static readonly Lazy<ContentDatabase> Content = new(() => ContentDatabase.LoadDirectory(RepoPaths.ContentRoot));

    private static CampaignSetup Border() => CampaignSetup.BorderWar(Content.Value, 7,
        ContentId.Parse("core:culture/hanmoe"), ContentId.Parse("core:culture/cheonwon"));

    private static Army Hire(CampaignWorld world)
    {
        // The company still has its contract after hostilities cease.
        const int men = 21;
        var captain = world.People.First(p => p.IsAlive && p.Post == CharacterPost.Drifter
            && p.IsAdultAt(world.Day, world.DaysPerYear) && p.Region >= 0);
        int player = CampaignWorld.HeroPlayerId(captain.Id);
        captain.Region = world.CapitalOf(1);
        var foot = world.RecruitsOf(captain.Region).First(u => u.Role is UnitRole.Infantry or UnitRole.Spear);
        captain.Silver = CampaignWorld.RecruitPrice(foot) * men + 40;
        world.Regions[captain.Region].Recruits = men;
        world.Factions[1].Silver = 500;
        world.Advance([new ClaimHeroCommand { Tick = world.Tick, PlayerId = player, Sequence = 0, CharacterId = captain.Id }]);
        world.Advance([new RaiseBandCommand
        {
            Tick = world.Tick, PlayerId = player, Sequence = 1, CharacterId = captain.Id, Unit = foot.Id, Count = men,
        }]);
        Assert.Null(world.ContractObstacle(1, captain));
        world.Advance([new ContractCommand { Tick = world.Tick, PlayerId = player, Sequence = 2, CharacterId = captain.Id, Faction = 1 }]);
        var band = world.ArmyById(captain.Army)!;
        Assert.True(band.Free);
        Assert.Equal(1, band.Employer);
        return band;
    }

    private static (CampaignWorld World, int Town, Army Visitor) Camp(bool hired)
    {
        var world = CampaignWorld.Create(Border());
        var visitor = hired ? Hire(world) : world.Armies.First(a => a.Faction == 1 && !a.Militia);
        int town = Enumerable.Range(0, world.RegionCount)
            .First(r => world.Regions[r].Owner == 0 && world.WallsOf(r) >= CampaignBattles.TownSiegeWalls);
        int home = Enumerable.Range(0, world.RegionCount).First(r => r != town && world.Regions[r].Owner == 0);
        foreach (var defender in world.Armies.Where(a => a.Node == town))
            defender.Node = home;
        world.Regions[town].Recruits = 0;
        visitor.Node = visitor.EdgeFrom = town;
        Assert.True(visitor.Strength >= CampaignWorld.MinCaptureStrength);
        Assert.Equal(1, world.SideOf(visitor));
        return (world, town, visitor);
    }

    private static void AssertSafe(CampaignWorld world, int town)
    {
        Assert.Equal(0, world.Regions[town].Owner);
        Assert.Equal(-1, world.Regions[town].CapturingFaction);
        Assert.Equal(0, world.Regions[town].CaptureTicks);
        Assert.DoesNotContain(world.Events, e => e.Kind == CampaignEventKind.RegionCaptured && e.Region == town);
    }

    [Theory]
    [InlineData(false, Stance.Peace)]
    [InlineData(true, Stance.Peace)]
    [InlineData(false, Stance.Alliance)]
    [InlineData(true, Stance.Alliance)]
    public void AVisitingArmyCannotBeginOccupyingAFriendlyTown(bool hired, Stance stance)
    {
        var (world, town, visitor) = Camp(hired);
        world.SetStance(0, 1, stance);
        world.Advance([]);
        Assert.Equal(1, world.SideOf(visitor));
        AssertSafe(world, town);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void APeaceTreatyTakesEffectEvenOnTheLastTickOfOccupation(bool hired)
    {
        var (world, town, _) = Camp(hired);
        int required = world.CaptureTicksRequired(town);
        world.Regions[town].CapturingFaction = 1;
        world.Regions[town].CaptureTicks = required - 2;
        world.Advance([new DiplomacyCommand
        {
            Tick = world.Tick, PlayerId = 0, Sequence = 0, Target = 1, Action = DiplomaticAction.OfferPeace,
        }]);
        Assert.Equal(required - 1, world.Regions[town].CaptureTicks);
        var offer = Assert.Single(world.Offers);
        world.Advance([new AnswerOfferCommand
        {
            Tick = world.Tick, PlayerId = 1, Sequence = 1, OfferId = offer.Id, Accept = true,
        }]);
        Assert.True(world.AtTruce(0, 1));
        AssertSafe(world, town);
    }

    [Fact]
    public void LoadingAnOldPeacetimeCampCancelsProgressBeforeAnotherWar()
    {
        var (world, town, band) = Camp(hired: true);
        world.SetStance(0, 1, Stance.Peace);
        world.Regions[town].CapturingFaction = 1;
        world.Regions[town].CaptureTicks = world.CaptureTicksRequired(town) - 2;
        var writer = new SimWriter();
        world.Save(writer);
        var restored = CampaignWorld.Create(Border());
        restored.Load(new SimReader(writer.WrittenMemory));
        var left = new Simulation<CampaignWorld>(world);
        var right = new Simulation<CampaignWorld>(restored);
        Assert.Equal(left.Step(), right.Step());
        AssertSafe(restored, town);
        Assert.Equal(1, restored.ArmyById(band.Id)!.Employer);

        right.Submit(new DiplomacyCommand
        {
            Tick = restored.Tick, PlayerId = 1, Sequence = 0, Target = 0, Action = DiplomaticAction.DeclareWar,
        });
        right.Advance();
        Assert.True(restored.AtWar(0, 1));
        Assert.Equal(1, restored.Regions[town].CaptureTicks);
        Assert.Equal(1, restored.Regions[town].CapturingFaction);
        Assert.Equal(0, restored.Regions[town].Owner);
    }

    [Theory]
    [InlineData(false, false)]
    [InlineData(true, false)]
    [InlineData(false, true)]
    [InlineData(true, true)]
    public void ACompanyMayStillTakeEnemyOrUnclaimedLandForItsSide(bool hired, bool unclaimed)
    {
        var (world, town, _) = Camp(hired);
        if (unclaimed)
        {
            world.Regions[town].Owner = -1;
            world.SetStance(0, 1, Stance.Peace);
        }
        world.Advance([]);
        Assert.Equal(1, world.Regions[town].CaptureTicks);
        Assert.Equal(1, world.Regions[town].CapturingFaction);
        world.Regions[town].CaptureTicks = world.CaptureTicksRequired(town) - 1;
        world.Advance([]);
        Assert.Equal(1, world.Regions[town].Owner);
        Assert.Contains(world.Events, e => e.Kind == CampaignEventKind.RegionCaptured && e.Region == town && e.Faction == 1);
    }

    [Fact]
    public void AReliefBattleHoldsSiegeProgressOnlyWhileTheCourtsRemainAtWar()
    {
        var (world, town, _) = Camp(hired: false);
        world.Advance([]);
        Assert.Equal(1, world.Regions[town].CaptureTicks);
        world.Armies.First(a => a.Faction == 0 && !a.Militia).Node = town;
        world.Advance([]);
        var battle = Assert.Single(world.PendingBattles, b => b.Region == town);
        Assert.NotNull(CampaignBattles.AssaultOf(world, battle));
        Assert.Equal(1, world.Regions[town].CaptureTicks);
        world.SetStance(0, 1, Stance.Peace);
        world.Advance([]);
        AssertSafe(world, town);
    }
}
