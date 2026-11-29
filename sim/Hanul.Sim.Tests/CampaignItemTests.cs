using Hanul.Sim.Battle;
using Hanul.Sim.Campaign;
using Hanul.Sim.Campaign.Ai;
using Hanul.Sim.Campaign.People;
using Hanul.Sim.Content;
using Hanul.Sim.Core;
using Hanul.Sim.Hashing;
using Hanul.Sim.Serialization;
using Xunit;

namespace Hanul.Sim.Tests;

public sealed class CampaignItemTests
{
    private static readonly Lazy<ContentDatabase> Content = new(() => ContentDatabase.LoadDirectory(RepoPaths.ContentRoot));
    private static readonly ContentId Hanmoe = ContentId.Parse("core:culture/hanmoe");
    private static readonly ContentId Cheonwon = ContentId.Parse("core:culture/cheonwon");
    private static readonly ContentId SteelSpear = ContentId.Parse("core:item/steel_spear");
    private static readonly ContentId FrostBlade = ContentId.Parse("core:item/frost_blade");

    [Fact]
    public void EveryDynastyStartsWithAnHeirloomOfItsCulture()
    {
        CampaignWorld world = CampaignWorld.Create(CampaignSetup.WorldWar(Content.Value, 7));
        for (int f = 0; f < world.Factions.Count; f++)
        {
            Character ruler = world.RulerOf(f)!;
            var held = new List<Item>();
            world.ItemsOf(ruler, held);
            Item relic = Assert.Single(held, i => i.Heirloom == ruler.House);
            ItemDef def = world.ItemDefOf(relic);
            Assert.Equal(3, def.Tier);
            Assert.Equal(ruler.Culture, def.Culture);
            Assert.Equal(def.Slot != ItemSlot.Treasure, relic.Equipped);
            Assert.Contains(ruler.Deeds, d => d.Kind == DeedKind.GotItem && d.Subject == relic.Id);
        }
    }

    [Fact]
    public void GearLiftsAGeneralsBattleNumbersUntilItIsPutAway()
    {
        var simulation = new Simulation<CampaignWorld>(CampaignWorld.Create(CampaignSetup.BorderWar(Content.Value, 5, Hanmoe, Cheonwon)));
        CampaignWorld world = simulation.World;
        Army army = world.Armies.First(a => a.Faction == 0 && a.General >= 0);
        Character general = world.CharacterById(army.General)!;
        foreach (Item item in world.Items.Where(i => i.Owner == general.Id))
        {
            item.Equipped = false;
        }

        GeneralStats bare = world.GeneralStatsFor(army);
        Item blade = world.Forge(Content.Value.GetItem(FrostBlade), general);
        Assert.True(blade.Equipped, "a free weapon hand takes the blade at once");
        GeneralStats armed = world.GeneralStatsFor(army);
        Assert.True(armed.Attack > bare.Attack, $"attack {armed.Attack} should beat {bare.Attack}");
        Assert.Equal(general.Valour + 2, world.EffectiveAbility(general, Ability.Valour));

        simulation.Submit(new EquipItemCommand { Tick = world.Tick, PlayerId = 0, Sequence = 0, ItemId = blade.Id, Equip = false });
        simulation.Step();
        Assert.False(blade.Equipped);
        Assert.Equal(bare.Attack, world.GeneralStatsFor(army).Attack);

        // Another faction cannot dress my general.
        simulation.Submit(new EquipItemCommand { Tick = world.Tick, PlayerId = 1, Sequence = 1, ItemId = blade.Id, Equip = true });
        simulation.Step();
        Assert.False(blade.Equipped);
    }

    [Fact]
    public void AGiftFromTheRulerWinsLoyaltyAndAnHeirloomStaysInTheHouse()
    {
        var simulation = new Simulation<CampaignWorld>(CampaignWorld.Create(CampaignSetup.WorldWar(Content.Value, 7)));
        CampaignWorld world = simulation.World;
        Character ruler = world.RulerOf(0)!;
        Character courtier = world.People.First(p => p.IsAlive && p.Faction == 0 && p.Post == CharacterPost.Courtier && p.House != ruler.House);
        courtier.Loyalty = 50;
        Item spear = world.Forge(Content.Value.GetItem(SteelSpear), ruler);
        int before = courtier.RelationWith(ruler.Id);

        simulation.Submit(new GiveItemCommand { Tick = world.Tick, PlayerId = 0, Sequence = 0, ItemId = spear.Id, CharacterId = courtier.Id });
        simulation.Step();
        Assert.Equal(courtier.Id, spear.Owner);
        Assert.Equal(58, courtier.Loyalty);
        Assert.Equal(before + 12, courtier.RelationWith(ruler.Id));
        Assert.Contains(world.Events, e => e.Kind == CampaignEventKind.ItemGiven && e.CharacterA == courtier.Id && e.CharacterB == ruler.Id && e.Value == spear.Id);
        Assert.Contains(courtier.Deeds, d => d.Kind == DeedKind.GotItem && d.Subject == spear.Id);

        Item relic = world.Items.First(i => i.Owner == ruler.Id && i.Heirloom == ruler.House);
        simulation.Submit(new GiveItemCommand { Tick = world.Tick, PlayerId = 0, Sequence = 1, ItemId = relic.Id, CharacterId = courtier.Id });
        simulation.Step();
        Assert.Equal(ruler.Id, relic.Owner);
    }

    [Fact]
    public void WhatTheDeadHeldMovesOnAndTheHeirloomFollowsTheHeadship()
    {
        CampaignWorld world = CampaignWorld.Create(CampaignSetup.WorldWar(Content.Value, 7));
        int f = Enumerable.Range(0, world.Factions.Count).First(i => world.RulerOf(i)!.Spouse >= 0);
        Character ruler = world.RulerOf(f)!;
        Character spouse = world.CharacterById(ruler.Spouse)!;
        House house = world.HouseOf(ruler)!;
        Item relic = world.Items.First(i => i.Owner == ruler.Id && i.Heirloom == house.Id);
        Item spear = world.Forge(Content.Value.GetItem(SteelSpear), ruler);

        world.Die(ruler, world.Day, CampaignEventKind.CharacterDied, f);
        Assert.Equal(spouse.Id, spear.Owner);
        if (house.Head >= 0)
        {
            Assert.Equal(house.Head, relic.Owner);
            Assert.NotEqual(ruler.Id, relic.Owner);
        }
        else
        {
            Assert.Equal(-1, relic.Owner);
            Assert.True(relic.Region >= 0);
        }

        Assert.Contains(world.Events, e => e.Kind == CampaignEventKind.ItemInherited && e.CharacterB == ruler.Id && e.Value == spear.Id);
        Assert.DoesNotContain(world.Items, i => i.Owner == ruler.Id);
    }

    [Fact]
    public void TheVictorPlundersTheBeatenGeneralButNotTheirHeirlooms()
    {
        CampaignWorld world = CampaignWorld.Create(CampaignSetup.WorldWar(Content.Value, 7));
        Character loser = world.RulerOf(0)!;
        Character winner = world.People.First(p => p.IsAlive && p.Faction == 1 && p.Post == CharacterPost.General);
        Item relic = world.Items.First(i => i.Owner == loser.Id && i.Heirloom == loser.House);
        Item spear = world.Forge(Content.Value.GetItem(SteelSpear), loser);

        world.Plunder(loser, winner, 0);
        Assert.Equal(winner.Id, spear.Owner);
        Assert.Equal(loser.Id, relic.Owner);
        Assert.Contains(world.Events, e => e.Kind == CampaignEventKind.ItemTaken && e.CharacterA == winner.Id && e.CharacterB == loser.Id && e.Value == spear.Id);
        Assert.Contains(winner.Deeds, d => d.Kind == DeedKind.GotItem && d.Subject == spear.Id);
    }

    [Fact]
    public void AChronicleKeepsItsLinesInDayOrderAndDropsTheEarliest()
    {
        CampaignWorld world = CampaignWorld.Create(CampaignSetup.BorderWar(Content.Value, 5, Hanmoe, Cheonwon));
        Character person = world.RulerOf(0)!;
        person.Deeds.Clear();
        for (int day = 30; day >= 1; day--)
        {
            world.Record(person, DeedKind.Victory, day, day);
        }

        world.Record(person, DeedKind.Defeat, 99, 15);
        Assert.Equal(Character.MaxDeeds, person.Deeds.Count);
        for (int d = 1; d < person.Deeds.Count; d++)
        {
            Assert.True(person.Deeds[d - 1].Day <= person.Deeds[d].Day);
        }

        Assert.Equal(30, person.Deeds[^1].Day);
        Assert.Contains(person.Deeds, d => d.Kind == DeedKind.Defeat && d.Day == 15);
    }

    [Fact]
    public void ItemsAndChroniclesSurviveSaveAndLoadAndCountInTheHash()
    {
        ContentDatabase content = Content.Value;
        CampaignSetup setup = CampaignSetup.BorderWar(content, 9, Hanmoe, Cheonwon);
        var simulation = new Simulation<CampaignWorld>(CampaignWorld.Create(setup));
        CampaignWorld world = simulation.World;
        var commanders = new[] { new CampaignAi(0, 0), new CampaignAi(1, 1) };
        int sequence = 0;
        for (int ran = 0; ran < CampaignWorld.TicksPerDay; ran++)
        {
            foreach (PendingBattle pending in world.PendingBattles.ToList())
            {
                simulation.Submit(CampaignBattles.FightHeadless(world, pending, maxTicks: 6000, playerId: -1, sequence++));
            }

            foreach (CampaignAi ai in commanders)
            {
                foreach (SimCommand command in ai.Think(world))
                {
                    simulation.Submit(command);
                }
            }

            simulation.Step();
            world.ClearEvents();
        }

        Assert.NotEmpty(world.Items);
        Assert.Contains(world.People, p => p.Deeds.Count > 0);
        var writer = new SimWriter();
        world.Save(writer);
        CampaignWorld restored = CampaignWorld.Create(setup);
        restored.Load(new SimReader(writer.WrittenMemory));
        Assert.Equal(Hash(world), Hash(restored));
        Assert.Equal(world.Items.Count, restored.Items.Count);
        for (int i = 0; i < world.Items.Count; i++)
        {
            Assert.Equal(world.Items[i].Owner, restored.Items[i].Owner);
            Assert.Equal(world.Items[i].Equipped, restored.Items[i].Equipped);
        }

        restored.Items[0].Legend++;
        Assert.NotEqual(Hash(world), Hash(restored));
        WorldInvariants.Check(world, world.Day);
    }

    private static ulong Hash(CampaignWorld world)
    {
        var hasher = new StateHasher();
        hasher.Add(world.Tick);
        world.WriteHash(hasher);
        return hasher.Finish();
    }
}
