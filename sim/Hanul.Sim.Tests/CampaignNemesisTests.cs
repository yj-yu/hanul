using Hanul.Sim.Campaign;
using Hanul.Sim.Campaign.Ai;
using Hanul.Sim.Campaign.People;
using Hanul.Sim.Content;
using Hanul.Sim.Core;
using Hanul.Sim.Hashing;
using Hanul.Sim.Serialization;
using Xunit;

namespace Hanul.Sim.Tests;

/// <summary>
/// Nemeses: two defeats running at the same hands swear a nemesis, beating them ends the feud with relief and renown,
/// a nemesis's death ends it too, and feuds survive save, load and hashing.
/// </summary>
public sealed class CampaignNemesisTests
{
    private static readonly Lazy<ContentDatabase> Content = new(() => ContentDatabase.LoadDirectory(RepoPaths.ContentRoot));
    private static readonly ContentId Hanmoe = ContentId.Parse("core:culture/hanmoe");
    private static readonly ContentId Cheonwon = ContentId.Parse("core:culture/cheonwon");

    [Fact]
    public void TwoDefeatsRunningAtTheSameHandsSwearANemesisAndRevengeEndsTheFeud()
    {
        CampaignWorld world = Border(71).World;
        (Character a, Character b, Character c) = Generals(world);

        world.Feud(b, a, 0);
        Assert.Equal(-1, a.Nemesis);
        world.Feud(c, a, 0);
        Assert.Equal(-1, a.Nemesis);
        world.Feud(b, a, 0);
        Assert.Equal(-1, a.Nemesis);
        world.Feud(b, a, 0);
        Assert.Equal(b.Id, a.Nemesis);
        Assert.True(a.RelationWith(b.Id) <= CampaignWorld.NemesisRelation);
        Assert.Contains(world.Events, e => e.Kind == CampaignEventKind.NemesisSworn && e.CharacterA == a.Id && e.CharacterB == b.Id);
        Assert.Contains(a.Deeds, d => d.Kind == DeedKind.SworeNemesis && d.Subject == b.Id);

        int stress = a.Stress = 60;
        world.Feud(b, a, 0);
        Assert.True(a.Stress > stress, "another defeat by the nemesis cost nothing");
        Assert.Equal(b.Id, a.Nemesis);

        a.Stress = 60;
        a.Set(Ability.Valour, 50);
        int fame = a.Fame;
        world.Feud(a, b, 0);
        Assert.Equal(-1, a.Nemesis);
        Assert.Equal(30, a.Stress);
        Assert.Equal(52, a.Valour);
        Assert.Equal(fame + CampaignWorld.AvengedFame, a.Fame);
        Assert.Contains(a.Deeds, d => d.Kind == DeedKind.AvengedNemesis && d.Subject == b.Id);
        WorldInvariants.Check(world, world.Day);
    }

    [Fact]
    public void ANemesisDeathEndsTheFeudTheNextDay()
    {
        Simulation<CampaignWorld> simulation = Border(72);
        CampaignWorld world = simulation.World;
        (Character a, Character b, _) = Generals(world);
        world.Feud(b, a, 0);
        world.Feud(b, a, 0);
        Assert.Equal(b.Id, a.Nemesis);
        a.Stress = 50;
        world.Die(b, world.Day, CampaignEventKind.CharacterDied, b.Faction);
        StepDays(simulation, 1);
        Assert.Equal(-1, a.Nemesis);
        Assert.True(a.Stress < 50);
        Assert.Contains(world.Events, e => e.Kind == CampaignEventKind.NemesisGone && e.CharacterA == a.Id && e.CharacterB == b.Id);
        WorldInvariants.Check(world, world.Day);
    }

    [Fact]
    public void FeudsSurviveSaveLoadAndHashing()
    {
        CampaignSetup setup = CampaignSetup.BorderWar(Content.Value, 73, Hanmoe, Cheonwon);
        CampaignWorld world = CampaignWorld.Create(setup);
        (Character a, Character b, Character c) = Generals(world);
        world.Feud(b, a, 0);
        world.Feud(b, a, 0);
        world.Feud(a, c, 0);

        var writer = new SimWriter();
        world.Save(writer);
        CampaignWorld restored = CampaignWorld.Create(setup);
        restored.Load(new SimReader(writer.WrittenMemory));
        Assert.Equal(Hash(world), Hash(restored));
        Assert.Equal(b.Id, restored.CharacterById(a.Id)!.Nemesis);
        Assert.Equal(a.Id, restored.CharacterById(c.Id)!.LastBeatenBy);

        restored.CharacterById(a.Id)!.Nemesis = -1;
        Assert.NotEqual(Hash(world), Hash(restored));
    }

    [Fact]
    public void FortyDaysOfBorderWarKeepFeudsConsistent()
    {
        Simulation<CampaignWorld> simulation = Border(74);
        CampaignWorld world = simulation.World;
        var commanders = new List<CampaignAi> { new(0, 0), new(1, 1) };
        int sequence = 0;
        for (int ran = 0; ran < 40 * CampaignWorld.TicksPerDay; ran++)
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
            if (ran % CampaignWorld.TicksPerDay == CampaignWorld.TicksPerDay - 1)
            {
                WorldInvariants.Check(world, world.Day);
                foreach (Character person in world.People.Where(p => p.IsAlive && p.Nemesis >= 0))
                {
                    Assert.True(world.People[person.Nemesis].IsAlive || world.People[person.Nemesis].DeathDay >= world.Day, $"{person.Name} feuds with the long dead");
                }
            }
        }

        foreach (CampaignEvent e in world.Events.Where(e => e.Kind == CampaignEventKind.NemesisSworn))
        {
            Assert.Contains(world.People[e.CharacterA].Deeds, d => d.Kind == DeedKind.SworeNemesis && d.Subject == e.CharacterB);
        }
    }

    private static (Character A, Character B, Character C) Generals(CampaignWorld world)
    {
        List<Character> grown = world.People.Where(p => p.IsAlive && p.IsAdultAt(world.Day, world.DaysPerYear) && p.Post is CharacterPost.General or CharacterPost.Courtier).Take(3).ToList();
        return (grown[0], grown[1], grown[2]);
    }

    private static Simulation<CampaignWorld> Border(ulong seed) =>
        new(CampaignWorld.Create(CampaignSetup.BorderWar(Content.Value, seed, Hanmoe, Cheonwon)));

    private static void StepDays(Simulation<CampaignWorld> simulation, int days)
    {
        for (int i = 0; i < days * CampaignWorld.TicksPerDay; i++)
        {
            simulation.Step();
        }
    }

    private static ulong Hash(CampaignWorld world)
    {
        var hasher = new StateHasher();
        hasher.Add(world.Tick);
        world.WriteHash(hasher);
        return hasher.Finish();
    }
}
