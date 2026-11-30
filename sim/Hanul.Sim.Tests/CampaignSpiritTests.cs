using Hanul.Sim.Battle;
using Hanul.Sim.Campaign;
using Hanul.Sim.Content;
using Hanul.Sim.Numerics;
using Xunit;

namespace Hanul.Sim.Tests;

/// <summary>The spirit an army keeps on the map is the morale its squads start the battle with.</summary>
public sealed class CampaignSpiritTests
{
    private static readonly Lazy<ContentDatabase> Content = new(() => ContentDatabase.LoadDirectory(RepoPaths.ContentRoot));
    private static readonly ContentId Hanmoe = ContentId.Parse("core:culture/hanmoe");
    private static readonly ContentId Cheonwon = ContentId.Parse("core:culture/cheonwon");

    [Fact]
    public void AStarvingArmyStartsShakenAndARestedOneStartsBold()
    {
        CampaignWorld world = CampaignWorld.Create(CampaignSetup.BorderWar(Content.Value, 7, Hanmoe, Cheonwon));
        Army mine = world.Armies.First(a => a.Faction == 0);
        Army theirs = world.Armies.First(a => a.Faction == 1);
        mine.Morale = Fix64.FromInt(100);
        theirs.Morale = Fix64.Zero;
        Assert.Equal(6, CampaignBattles.SpiritOf(mine));
        Assert.Equal(-12, CampaignBattles.SpiritOf(theirs));

        var battle = new PendingBattle(9999, mine.Id, theirs.Id, mine.Node, world.Tick);
        foreach (bool swapped in new[] { false, true })
        {
            BattleSetup setup = CampaignBattles.Setup(world, battle, 5, swapped);
            int mySide = swapped ? 1 : 0;
            Assert.Equal(6, setup.Armies[mySide].MoraleShift);
            Assert.Equal(-12, setup.Armies[1 - mySide].MoraleShift);
            BattleWorld field = BattleWorld.Create(setup);
            foreach (Squad squad in field.Squads)
            {
                int expected = Math.Clamp(field.UnitTypeOf(squad).Stats.Morale + (squad.Side == mySide ? 6 : -12), 10, 100);
                Assert.Equal(expected, squad.Morale.FloorToInt());
            }
        }

        Assert.Equal(6, CampaignBattles.ScaledSetup(world, battle, 5, 4).Armies[0].MoraleShift);
    }
}
