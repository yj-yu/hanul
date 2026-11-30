using Hanul.Sim.Battle;
using Hanul.Sim.Campaign;
using Hanul.Sim.Campaign.People;
using Hanul.Sim.Core;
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
        int bold = world.SpiritOf(mine, 1, mine.Node).Total;
        int shaken = world.SpiritOf(theirs, 0, mine.Node).Total;
        Assert.True(bold >= 6, "a rested army is bold");
        Assert.Equal(-12, shaken);

        // Facing each other, the sharper general's wits add a little more (계책 duel).
        bold = world.SpiritOf(mine, 1, mine.Node, theirs).Total;
        shaken = world.SpiritOf(theirs, 0, mine.Node, mine).Total;
        Assert.InRange(shaken, -12, -10);
        foreach (bool swapped in new[] { false, true })
        {
            BattleSetup setup = CampaignBattles.Setup(world, battle, 5, swapped);
            int mySide = swapped ? 1 : 0;
            Assert.Equal(bold, setup.Armies[mySide].MoraleShift);
            Assert.Equal(shaken, setup.Armies[1 - mySide].MoraleShift);
            BattleWorld field = BattleWorld.Create(setup);
            foreach (Squad squad in field.Squads)
            {
                int expected = Math.Clamp(field.UnitTypeOf(squad).Stats.Morale + (squad.Side == mySide ? bold : shaken), 10, 100);
                Assert.Equal(expected, squad.Morale.FloorToInt());
            }
        }

        Assert.Equal(bold, CampaignBattles.ScaledSetup(world, battle, 5, 4).Armies[0].MoraleShift);
    }

    [Fact]
    public void FameARelicHomeGroundAndAHolyWarEachRaiseAnArmysSpirit()
    {
        var simulation = new Simulation<CampaignWorld>(CampaignWorld.Create(CampaignSetup.BorderWar(Content.Value, 7, Hanmoe, Cheonwon)));
        CampaignWorld world = simulation.World;
        Army army = world.Armies.First(a => a.Faction == 1 && a.General >= 0);
        army.Morale = Fix64.FromInt(70);
        Character general = world.CharacterById(army.General)!;
        general.Fame = 0;
        foreach (Item piece in world.Items.Where(i => i.Owner == general.Id))
        {
            piece.Owner = -1;
        }

        int abroad = Enumerable.Range(0, world.Regions.Count).First(r => world.Regions[r].Owner == 0);
        int home = Enumerable.Range(0, world.Regions.Count).First(r => world.Regions[r].Owner == 1);
        Assert.Equal(new WarSpirit(0, 0, 0, 0, 0), world.SpiritOf(army, 0, abroad));
        Assert.Equal(1, world.SpiritOf(army, 0, home).Home);

        general.Fame = 2 * CampaignWorld.FamePerSpirit + 30;
        Assert.Equal(2, world.SpiritOf(army, 0, abroad).Leader);

        ItemDef seal = Content.Value.GetItem(ContentId.Parse("core:item/crafted_jade_seal"));
        Item relic = world.Forge(seal, general);
        relic.Stage = 3;
        Assert.Equal(2, world.SpiritOf(army, 0, abroad).Relic);

        // A holy war called by court 1 on a region of court 0.
        world.ForceRegionFaith(abroad, world.FaithOfFaction(1));
        world.ForceFaith(world.RulerOf(0)!, world.FaithIndexOf(ContentId.Parse("core:faith/first_light")));
        world.AddPiety(world.RulerOf(1)!, 1000);
        Assert.Null(world.HolyWarObstacle(1, abroad));
        simulation.Submit(new HolyWarCommand { Region = world.RegionData(abroad).Id, Tick = world.Tick, PlayerId = 1, Sequence = 0 });
        simulation.Step();
        Assert.Equal(2, world.SpiritOf(army, 0, abroad).Faith);
        Army defender = world.Armies.First(a => a.Faction == 0 && a.IsAlive);
        Assert.Equal(1, world.SpiritOf(defender, 1, abroad).Faith);
        Assert.Equal(CampaignWorld.MaxSpirit, new WarSpirit(6, 2, 2, 2, 1).Total);
    }

    [Fact]
    public void ABoldGeneralAndAnOldGrudgeStirTheMenAndATimidOneShakesThem()
    {
        CampaignWorld world = CampaignWorld.Create(CampaignSetup.BorderWar(Content.Value, 7, Hanmoe, Cheonwon));
        Army army = world.Armies.First(a => a.Faction == 0 && a.General >= 0);
        Army foe = world.Armies.First(a => a.Faction == 1 && a.General >= 0);
        Character general = world.CharacterById(army.General)!;
        Soul soul = world.SoulOf(general.Id)!;
        Assert.True(soul.Tempered);
        int region = foe.Node;

        soul.Facets[(int)Facet.Courage] = 80;
        Assert.Equal(1, world.SpiritOf(army, 1, region, foe).Nerve);
        soul.Facets[(int)Facet.Courage] = -80;
        Assert.Equal(-1, world.SpiritOf(army, 1, region, foe).Nerve);
        soul.Facets[(int)Facet.Courage] = 0;
        Assert.Equal(0, world.SpiritOf(army, 1, region, foe).Nerve);

        Assert.Equal(0, world.SpiritOf(army, 1, region, foe).Grudge);
        general.Nemesis = foe.General;
        Assert.Equal(CampaignWorld.GrudgeSpirit, world.SpiritOf(army, 1, region, foe).Grudge);
        Assert.Equal(0, world.SpiritOf(army, 1, region).Grudge);

        var battle = new PendingBattle(9999, army.Id, foe.Id, region, world.Tick);
        WarSpirit spirit = CampaignBattles.SpiritIn(world, battle, army);
        Assert.Equal(CampaignWorld.GrudgeSpirit, spirit.Grudge);
        Assert.Equal(spirit.Total, CampaignBattles.Setup(world, battle, 5).Armies[0].MoraleShift);
    }
}
