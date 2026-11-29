using Hanul.Sim.Campaign;
using Hanul.Sim.Campaign.People;
using Hanul.Sim.Content;
using Hanul.Sim.Core;
using Hanul.Sim.Hashing;
using Hanul.Sim.Serialization;
using Xunit;

namespace Hanul.Sim.Tests;

/// <summary>
/// Court feasts: each court has its own feast day every interval, throws a kind its culture keeps, skips the feast
/// when it cannot pay, seats a guest of its own, raises a toast and lets one incident befall a guest, and a run of
/// feasts stays deterministic through save and load.
/// </summary>
public sealed class CampaignFeastTests
{
    private static readonly Lazy<ContentDatabase> Content = new(() => ContentDatabase.LoadDirectory(RepoPaths.ContentRoot));
    private static readonly ContentId Hanmoe = ContentId.Parse("core:culture/hanmoe");
    private static readonly ContentId Cheonwon = ContentId.Parse("core:culture/cheonwon");

    [Fact]
    public void EachCourtFeastsOnceAnIntervalOnAKindItsCultureKeeps()
    {
        CampaignWorld world = CampaignWorld.Create(CampaignSetup.BorderWar(Content.Value, 141, Hanmoe, Cheonwon));
        Assert.True(world.FeastDefs.Count >= 8);
        Assert.True(world.FeastIncidentDefs.Count >= 10);
        for (int f = 0; f < world.Factions.Count; f++)
        {
            int first = world.NextFeastDay(f, 0);
            Assert.True(first >= CampaignWorld.FirstFeastDay);
            Assert.True(world.IsFeastDay(f, first));
            Assert.Equal(first + CampaignWorld.FeastInterval, world.NextFeastDay(f, first + 1));
            for (int day = first + 1; day < first + CampaignWorld.FeastInterval; day++)
            {
                Assert.False(world.IsFeastDay(f, day));
            }

            int kind = world.FeastKindFor(f, first);
            Assert.InRange(kind, 0, world.FeastDefs.Count - 1);
            FeastDef def = world.FeastDefs[kind];
            Assert.True(def.Cultures.Count == 0 || def.Cultures.Contains(world.Factions[f].Culture));
        }
    }

    [Fact]
    public void ARichCourtThrowsFeastsAndEveryFeastSeatsItsOwnGuestAndRaisesAToast()
    {
        var simulation = new Simulation<CampaignWorld>(CampaignWorld.Create(CampaignSetup.BorderWar(Content.Value, 142, Hanmoe, Cheonwon)));
        CampaignWorld world = simulation.World;
        var held = new List<CampaignEvent>();
        var toasts = new List<CampaignEvent>();
        var incidents = new List<CampaignEvent>();
        for (int d = 0; d < 200; d++)
        {
            for (int f = 0; f < world.Factions.Count; f++)
            {
                world.Factions[f].Silver = Math.Max(world.Factions[f].Silver, 1000);
            }

            world.ClearEvents();
            StepDays(simulation, 1);
            foreach (CampaignEvent e in world.Events.Where(e => e.Kind == CampaignEventKind.FeastHeld))
            {
                Assert.Equal(world.CapitalOf(e.Faction), e.Region);
                Assert.Equal(world.RulerOf(e.Faction)!.Id, e.CharacterA);
                if (e.CharacterB >= 0)
                {
                    Assert.Equal(e.Faction, world.CharacterById(e.CharacterB)!.Faction);
                }

                held.Add(e);
            }

            toasts.AddRange(world.Events.Where(e => e.Kind == CampaignEventKind.FeastToast));
            incidents.AddRange(world.Events.Where(e => e.Kind == CampaignEventKind.FeastIncident));
        }

        Assert.NotEmpty(held);
        Assert.Equal(held.Count, toasts.Count);
        Assert.Equal(held.Count, incidents.Count);
        foreach (CampaignEvent e in held)
        {
            Assert.Equal(world.FeastDefs[e.Value].Cost, e.Amount);
        }

        foreach (CampaignEvent e in incidents)
        {
            Assert.InRange(e.Value, 0, world.FeastIncidentDefs.Count - 1);
        }

        WorldInvariants.Check(world, world.Day);
    }

    [Fact]
    public void APennilessCourtThrowsNoFeast()
    {
        var simulation = new Simulation<CampaignWorld>(CampaignWorld.Create(CampaignSetup.BorderWar(Content.Value, 143, Hanmoe, Cheonwon)));
        CampaignWorld world = simulation.World;
        for (int d = 0; d < 120; d++)
        {
            for (int f = 0; f < world.Factions.Count; f++)
            {
                world.Factions[f].Silver = 0;
            }

            world.ClearEvents();
            StepDays(simulation, 1);
            Assert.DoesNotContain(world.Events, e => e.Kind is CampaignEventKind.FeastHeld or CampaignEventKind.FeastToast or CampaignEventKind.FeastIncident);
        }
    }

    [Fact]
    public void TheToastScoreIsTheHostsAbilityPlusABoundedFixedLuck()
    {
        CampaignWorld world = CampaignWorld.Create(CampaignSetup.BorderWar(Content.Value, 144, Hanmoe, Cheonwon));
        FeastDef def = world.FeastDefs[0];
        Character host = world.RulerOf(0)!;
        int score = world.ToastScore(host, def, 30);
        Assert.Equal(score, world.ToastScore(host, def, 30));
        int ability = world.EffectiveAbility(host, def.ToastAbility switch
        {
            "valour" => Ability.Valour,
            "wisdom" => Ability.Wisdom,
            "command" => Ability.Command,
            "governance" => Ability.Governance,
            _ => Ability.Charm,
        });
        Assert.InRange(score - ability, 0, CampaignWorld.ToastLuck);
    }

    [Fact]
    public void FeastsAreDeterministicAndSurviveSaveLoad()
    {
        CampaignSetup setup = CampaignSetup.BorderWar(Content.Value, 145, Hanmoe, Cheonwon);
        var one = new Simulation<CampaignWorld>(CampaignWorld.Create(setup));
        var two = new Simulation<CampaignWorld>(CampaignWorld.Create(setup));
        for (int f = 0; f < one.World.Factions.Count; f++)
        {
            one.World.Factions[f].Silver = 2000;
            two.World.Factions[f].Silver = 2000;
        }

        int days = CampaignWorld.FirstFeastDay + CampaignWorld.FeastInterval + 2;
        StepDays(one, days);
        StepDays(two, days);
        Assert.Equal(Hash(one.World), Hash(two.World));

        var writer = new SimWriter();
        one.World.Save(writer);
        CampaignWorld restored = CampaignWorld.Create(setup);
        restored.Load(new SimReader(writer.WrittenMemory));
        Assert.Equal(Hash(one.World), Hash(restored));
        WorldInvariants.Check(one.World, one.World.Day);
    }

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
