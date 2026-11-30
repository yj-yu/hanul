using Hanul.Sim.Battle;
using Hanul.Sim.Campaign;
using Hanul.Sim.Content;
using Hanul.Sim.Core;
using Hanul.Sim.Hashing;
using Hanul.Sim.Numerics;
using Hanul.Sim.Serialization;
using Xunit;

namespace Hanul.Sim.Tests;

/// <summary>Soldiers who live through a battle are veterans: they fight steadier next time, and the band keeps them through saves and losses.</summary>
public sealed class VeterancyTests
{
    private static readonly Lazy<ContentDatabase> Content = new(() => ContentDatabase.LoadDirectory(RepoPaths.ContentRoot));
    private static readonly ContentId Hanmoe = ContentId.Parse("core:culture/hanmoe");
    private static readonly ContentId Cheonwon = ContentId.Parse("core:culture/cheonwon");
    private static readonly ContentId Nakunseong = ContentId.Parse("core:region/nakunseong");

    [Fact]
    public void VeteransTakeTheFrontSlotsWithMoreHitPointsAndAFreshSquadIsUntouched()
    {
        ContentDatabase content = Content.Value;
        List<(ContentId Unit, int Count)> left = CampaignSetup.StandardArmy(content, Hanmoe, 1).Select(s => (s.Unit, s.Count)).ToList();
        List<(ContentId Unit, int Count)> right = CampaignSetup.StandardArmy(content, Cheonwon, 1).Select(s => (s.Unit, s.Count)).ToList();
        var veterans = left.Select(b => b.Count / 2).ToList();
        BattleSetup setup = BattleSetup.FromArmies(content, 7, Hanmoe, left, Cheonwon, right, leftVeterans: veterans);
        BattleWorld world = BattleWorld.Create(setup);

        for (int s = 0; s < left.Count; s++)
        {
            Squad squad = world.Squads[s];
            Assert.Equal(veterans[s], squad.Veterans);
            int hp = content.GetUnit(left[s].Unit).Stats.Hp;
            for (int slot = 0; slot < squad.SoldierCount; slot++)
            {
                int expected = slot < veterans[s] ? hp + hp * Veterancy.HpPercent / 100 : hp;
                Assert.Equal(expected, world.Soldiers[squad.FirstSoldier + slot].Hp);
            }
        }

        // The other side was given no veterans and fights exactly as its unit types say.
        for (int s = left.Count; s < world.Squads.Count; s++)
        {
            Squad squad = world.Squads[s];
            Assert.Equal(0, squad.Veterans);
            int hp = content.GetUnit(right[s - left.Count].Unit).Stats.Hp;
            Assert.Equal(hp, world.Soldiers[squad.FirstSoldier].Hp);
        }
    }

    [Fact]
    public void ASquadWithoutVeteransFeelsTheWholeShockAndASeasonedOneShrugsOffPart()
    {
        Assert.Equal(Fix64.FromFraction(260 * 3, 40), Veterancy.Shock(260, 3, 40, 0));
        Fix64 whole = Veterancy.Shock(260, 3, 40, 0);
        Fix64 seasoned = Veterancy.Shock(260, 3, 40, 40);
        Fix64 half = Veterancy.Shock(260, 3, 40, 20);
        Assert.Equal(Fix64.FromFraction(260 * 3 * (100 - Veterancy.ShockResistPercent), 100 * 40), seasoned);
        Assert.True(seasoned < half && half < whole);

        // More veterans than men cannot make the shock vanish.
        Assert.Equal(seasoned, Veterancy.Shock(260, 3, 40, 400));
    }

    [Fact]
    public void TheSurvivorsOfAFoughtBattleBecomeVeteransAndStayThroughTheSave()
    {
        ContentDatabase content = Content.Value;
        var setup = new CampaignSetup(
            content,
            seed: 12,
            new[] { new FactionSetup(Hanmoe, content.GetCulture(Hanmoe).Names), new FactionSetup(Cheonwon, content.GetCulture(Cheonwon).Names) },
            new[] { new ArmyPlacement(0, Nakunseong, CampaignSetup.StandardArmy(content, Hanmoe, 1)) },
            content.GetScenario(CampaignSetup.BorderWarScenario).Regions!.Select(content.GetRegion).ToList(),
            levyPercent: 50);
        var simulation = new Simulation<CampaignWorld>(CampaignWorld.Create(setup));
        CampaignWorld world = simulation.World;
        simulation.Step();
        Army army = world.Armies[0];
        Army militia = Assert.Single(world.Armies, a => a.Militia);
        Assert.All(army.Squads, s => Assert.Equal(0, s.Veterans));
        PendingBattle battle = Assert.Single(world.PendingBattles);

        simulation.Submit(new BattleResultCommand
        {
            Tick = world.Tick,
            PlayerId = -1,
            Sequence = 1,
            BattleId = battle.Id,
            Winner = 0,
            SurvivorsA = army.Squads.Select(s => s.Count - 2).ToArray(),
            SurvivorsB = militia.Squads.Select(s => s.Count / 4).ToArray(),
        });
        simulation.Step();
        Assert.All(army.Squads, s => Assert.Equal(s.Count, s.Veterans));
        Assert.All(army.Squads, s => Assert.True(s.Veterans > 0));
        Assert.Contains(world.Events, e => e.Kind == CampaignEventKind.Seasoned && e.ArmyA == army.Id && e.Amount == army.Squads.Sum(s => s.Count));

        // The veterans take the field next time, and the save carries them.
        Assert.Equal(army.Squads.Select(s => s.Veterans).ToList(), CampaignBattles.Veterans(army, 1));
        Assert.Equal(army.Squads.Select(s => s.Veterans / 4).ToList(), CampaignBattles.Veterans(army, 4));
        var writer = new SimWriter();
        world.Save(writer);
        CampaignWorld copy = CampaignWorld.Create(setup);
        copy.Load(new SimReader(writer.WrittenMemory));
        Assert.Equal(Hash(world), Hash(copy));
        Assert.Equal(army.Squads.Select(s => s.Veterans).ToList(), copy.Armies[0].Squads.Select(s => s.Veterans).ToList());
    }

    [Fact]
    public void LossesOnTheRoadKeepTheVeteransAsLongAsTheyFitAndRecruitsAreGreen()
    {
        var squad = new ArmySquad(ContentId.Parse("core:unit/hanmoe_infantry"), 40, 40).Seasoned(30);
        Assert.Equal(30, squad.Count);
        Assert.Equal(30, squad.Veterans);
        ArmySquad refilled = squad with { Count = 40 };
        Assert.Equal(30, refilled.Veterans);
        Assert.Equal(30, refilled.Shrunk(35).Veterans);
        Assert.Equal(12, refilled.Shrunk(12).Veterans);
    }

    private static ulong Hash(CampaignWorld world)
    {
        var hasher = new StateHasher();
        world.WriteHash(hasher);
        return hasher.Finish();
    }
}
