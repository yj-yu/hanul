using Hanul.Sim.Campaign;
using Hanul.Sim.Campaign.Ai;
using Hanul.Sim.Campaign.People;
using Hanul.Sim.Content;
using Hanul.Sim.Core;
using Hanul.Sim.Hashing;
using Hanul.Sim.Serialization;
using Xunit;
using Xunit.Abstractions;

namespace Hanul.Sim.Tests;

public sealed class CampaignIntrigueTests
{
    private static readonly Lazy<ContentDatabase> Content = new(() => ContentDatabase.LoadDirectory(RepoPaths.ContentRoot));
    private static readonly ContentId Hanmoe = ContentId.Parse("core:culture/hanmoe");
    private static readonly ContentId Cheonwon = ContentId.Parse("core:culture/cheonwon");
    private readonly ITestOutputHelper _output;

    public CampaignIntrigueTests(ITestOutputHelper output)
    {
        _output = output;
    }

    [Fact]
    public void CourtEventsLoadInIdOrderWithOptionsForEveryNature()
    {
        IReadOnlyList<CourtEventDef> defs = CampaignWorld.Create(CampaignSetup.BorderWar(Content.Value, 1, Hanmoe, Cheonwon)).CourtEventDefs;
        Assert.True(defs.Count >= 12);
        for (int i = 1; i < defs.Count; i++)
        {
            Assert.True(defs[i - 1].Id.CompareTo(defs[i].Id) < 0);
        }

        Assert.Contains(defs, d => d.Subject == CourtEventSubject.Ruler);
        Assert.Contains(defs, d => d.Other == "rival");
        Assert.Contains(defs, d => d.MinStress > 0);
        Assert.All(defs, d => Assert.True(d.Options.Count >= 2, $"{d.Id} offers no choice"));
    }

    [Fact]
    public void AMurderPlotKillsTheTargetAndLeavesASecretOnlyThePlotterKnows()
    {
        int murders = 0;
        for (ulong seed = 1; seed <= 12; seed++)
        {
            Simulation<CampaignWorld> simulation = Border(seed);
            CampaignWorld world = simulation.World;
            Character ruler = world.RulerOf(0)!;
            Character victim = Courtier(world, 1);
            Sharpen(ruler);
            victim.Set(Ability.Wisdom, 1);
            simulation.Submit(new StartSchemeCommand { Tick = world.Tick, PlayerId = 0, Sequence = 0, OwnerId = ruler.Id, Kind = SchemeKind.Murder, Target = victim.Id });
            simulation.Step();
            Scheme scheme = Assert.Single(world.Schemes);
            Assert.Equal(SchemeKind.Murder, scheme.Kind);
            Assert.True(world.SchemeOdds(scheme) >= 60, $"odds {world.SchemeOdds(scheme)}");
            scheme.Progress = CampaignWorld.SchemeDone - 1;
            world.ClearEvents();
            StepDays(simulation, 1);
            // The ruler's plot is resolved either way; courtiers may have begun plots of their own meanwhile.
            Assert.DoesNotContain(world.Schemes, s => s.Owner == ruler.Id);
            if (victim.IsAlive)
            {
                continue;
            }

            murders++;
            Assert.Contains(world.Events, e => e.Kind == CampaignEventKind.Murdered && e.CharacterA == victim.Id);
            Secret secret = Assert.Single(world.Secrets, s => s.Kind == SecretKind.Murder);
            Assert.Equal(ruler.Id, secret.Owner);
            Assert.Equal(victim.Id, secret.Other);
            Assert.Equal(new[] { ruler.Id }, secret.KnownBy);
            Assert.Contains(ruler.Deeds, d => d.Kind == DeedKind.SchemeDone && d.Subject == victim.Id);
            WorldInvariants.Check(world, world.Day);
        }

        Assert.True(murders >= 6, $"only {murders} of 12 plots worked");
    }

    [Fact]
    public void AFoundOutPlotAgainstOnesLordExilesThePlotterAndHandsTheLordAStrongHook()
    {
        Simulation<CampaignWorld> simulation = Border(4);
        CampaignWorld world = simulation.World;
        Character ruler = world.RulerOf(0)!;
        Character plotter = Courtier(world, 0);
        simulation.Submit(new StartSchemeCommand { Tick = world.Tick, PlayerId = 0, Sequence = 0, OwnerId = plotter.Id, Kind = SchemeKind.Murder, Target = ruler.Id });
        simulation.Step();
        Assert.Empty(world.Schemes);

        // Only the plotter's own player may start their plot: the court acts for its ruler alone.
        Scheme scheme = StartFor(world, plotter, SchemeKind.Murder, ruler.Id);
        int liked = ruler.RelationWith(plotter.Id);
        world.Expose(scheme, plotter);
        Assert.Empty(world.Schemes);
        Assert.Equal(CharacterPost.Drifter, plotter.Post);
        Assert.Equal(-1, plotter.Faction);
        Hook hook = Assert.Single(world.Hooks);
        Assert.Equal(ruler.Id, hook.Holder);
        Assert.Equal(plotter.Id, hook.Target);
        Assert.True(hook.Strong);
        Assert.Equal(Math.Max(-100, liked - 60), ruler.RelationWith(plotter.Id));
        Secret plot = Assert.Single(world.Secrets);
        Assert.Equal(SecretKind.Plot, plot.Kind);
        Assert.True(plot.Knows(ruler.Id));
        Assert.Contains(world.Events, e => e.Kind == CampaignEventKind.SchemeExposed && e.CharacterA == plotter.Id && e.CharacterB == ruler.Id);

        // The hook drags the exile back into service, and a strong hook is ready again a year on.
        Assert.Equal("court", world.HookObstacle(hook, HookDemand.Loyalty));
        Assert.Null(world.HookObstacle(hook, HookDemand.Service));
        simulation.Submit(new UseHookCommand { Tick = world.Tick, PlayerId = 0, Sequence = 1, HolderId = ruler.Id, TargetId = plotter.Id, Demand = HookDemand.Service });
        simulation.Step();
        Assert.Equal(0, plotter.Faction);
        Assert.Equal(CharacterPost.Courtier, plotter.Post);
        Assert.Same(hook, world.HookOn(ruler.Id, plotter.Id));
        Assert.Equal(world.Day + world.DaysPerYear, hook.ReadyDay);
        Assert.Equal("cooldown", world.HookObstacle(hook, HookDemand.Loyalty));
        WorldInvariants.Check(world, world.Day);
    }

    [Fact]
    public void ASpymasterReadsTheCourtsSecretsAndTheRulerHoldsThemOverTheirOwners()
    {
        Simulation<CampaignWorld> simulation = Border(6);
        CampaignWorld world = simulation.World;
        Character ruler = world.RulerOf(0)!;
        Character spy = Courtier(world, 0);
        Character thief = world.People.First(p => p.IsAlive && p.Faction == 0 && p.Id != spy.Id && p.Id != ruler.Id && p.Post is CharacterPost.Courtier or CharacterPost.Governor);
        Secret skim = world.AddSecret(SecretKind.Embezzlement, thief, 0);
        spy.Set(Ability.Wisdom, 100);
        simulation.Submit(new AppointSpymasterCommand { Tick = world.Tick, PlayerId = 0, Sequence = 0, CharacterId = spy.Id });
        simulation.Step();
        Assert.Same(spy, world.SpymasterOf(0));
        for (int day = 0; day < 120 && !skim.Knows(ruler.Id); day++)
        {
            StepDays(simulation, 1);
        }

        Assert.True(skim.Knows(ruler.Id), "the spymaster found nothing in four months");
        Assert.True(skim.Knows(spy.Id));
        Hook hook = Assert.Single(world.Hooks, h => h.Target == thief.Id);
        Assert.Equal(ruler.Id, hook.Holder);
        Assert.False(hook.Strong);

        // Told to the world, the skimming costs the governor their seat and half their purse; the hook is spent.
        thief.Silver = 100;
        int treasury = world.Factions[0].Silver;
        simulation.Submit(new ExposeSecretCommand { Tick = world.Tick, PlayerId = 0, Sequence = 1, HolderId = ruler.Id, SecretId = skim.Id });
        simulation.Step();
        Assert.DoesNotContain(skim, world.Secrets);
        Assert.Null(world.HookOn(ruler.Id, thief.Id));
        Assert.Equal(50, thief.Silver);
        Assert.True(world.Factions[0].Silver >= treasury + 50);
        Assert.NotEqual(CharacterPost.Governor, thief.Post);
        Assert.Contains(world.Events, e => e.Kind == CampaignEventKind.SecretExposed && e.CharacterA == thief.Id && e.Value == (int)SecretKind.Embezzlement);
        WorldInvariants.Check(world, world.Day);
    }

    [Fact]
    public void StressBreaksTheMindIntoAfflictionsAndCuttingDownACaptiveGrievesAGentleRuler()
    {
        Simulation<CampaignWorld> simulation = Border(3);
        CampaignWorld world = simulation.World;
        Character ruler = world.RulerOf(0)!;
        ruler.TraitA = CharacterTrait.Kind;
        ruler.TraitB = CharacterTrait.Brave;
        Character captive = Courtier(world, 1);
        world.Capture(captive, 0, world.CapitalOf(0));
        Assert.Equal(CharacterPost.Prisoner, captive.Post);
        int before = ruler.Stress;
        simulation.Submit(new PrisonerCommand { Tick = world.Tick, PlayerId = 0, Sequence = 0, CharacterId = captive.Id, Fate = PrisonerFate.Execute });
        simulation.Step();
        Assert.False(captive.IsAlive);
        Assert.Equal(before + CampaignWorld.AgainstNatureStress, ruler.Stress);

        world.AddStress(ruler, CampaignWorld.MaxStress);
        Assert.NotEqual(Affliction.None, ruler.Afflictions);
        Assert.Equal(50, ruler.Stress);
        Assert.Contains(world.Events, e => e.Kind == CampaignEventKind.StressBreak && e.CharacterA == ruler.Id);
        Assert.Contains(ruler.Deeds, d => d.Kind == DeedKind.BrokeDown);

        // Grief: the spouse of someone who dies carries it.
        Character? widow = world.People.FirstOrDefault(p => p.IsAlive && p.Spouse >= 0 && p.Faction == 1 && p.Post != CharacterPost.Ruler);
        if (widow is not null)
        {
            Character late = world.People[widow.Spouse];
            int grief = widow.Stress;
            world.Die(late, world.Day, CampaignEventKind.CharacterDied, late.Faction);
            Assert.True(widow.Stress >= grief + 20);
        }

        WorldInvariants.Check(world, world.Day);
    }

    [Fact]
    public void AForgedClaimPressedInWarEndsTheWarWhenTheRegionFallsAndBecomesTheClaimantsFief()
    {
        Simulation<CampaignWorld> simulation = Border(8);
        CampaignWorld world = simulation.World;
        world.SetStance(0, 1, Stance.Peace);
        (Army army, Character general) = FieldArmy(world, 0);
        int prize = world.Regions.Select((r, i) => (r, i)).Where(x => x.r.Owner == 1 && x.i != world.CapitalOf(1)).Select(x => x.i).First();
        Assert.Null(world.PressableClaim(0, prize));
        world.AddClaim(ClaimKind.Fabricated, general.Id, -1, prize);
        Assert.NotNull(world.PressableClaim(0, prize));
        int opinion = world.OpinionOf(1, 0);
        int sequence = 0;
        simulation.Submit(new PressClaimCommand { Tick = world.Tick, PlayerId = 0, Sequence = sequence++, Region = prize });
        simulation.Step();
        Assert.True(world.AtWar(0, 1));
        ClaimWar war = Assert.Single(world.ClaimWars);
        Assert.Equal(new ClaimWar(0, 1, prize, general.Id), war);
        Assert.Equal(opinion - 10, world.OpinionOf(1, 0));

        int refuge = Enumerable.Range(0, world.RegionCount).First(r => world.Regions[r].Owner == 1 && r != prize);
        foreach (Army other in world.Armies.Where(a => a.IsAlive && a.Faction == 1 && a.Node == prize))
        {
            other.Node = refuge;
        }

        army.Node = prize;
        world.ClearEvents();
        for (int day = 0; day < 14 && world.Regions[prize].Owner != 0; day++)
        {
            StepDays(simulation, 1, ref sequence);
        }

        Assert.Equal(0, world.Regions[prize].Owner);
        Assert.False(world.AtWar(0, 1));
        Assert.Empty(world.ClaimWars);
        Assert.False(world.HasRegionClaim(general.Id, prize));
        Assert.Equal(prize, general.Fief);
        Assert.Contains(world.Events, e => e.Kind == CampaignEventKind.ClaimWon && e.Region == prize && e.CharacterA == general.Id);

        // The loser remembers the land as its own.
        Claim ancestral = Assert.Single(world.Claims, c => c.Kind == ClaimKind.Ancestral && c.Region == prize);
        Assert.Equal(1, ancestral.Court);
        Assert.Same(ancestral, world.PressableClaim(1, prize));
        WorldInvariants.Check(world, world.Day);
    }

    [Fact]
    public void PassedOverChildrenKeepAClaimOnTheSeatAndRallyAFactionThatCanUnseatTheRuler()
    {
        for (ulong seed = 1; seed <= 40; seed++)
        {
            Simulation<CampaignWorld> simulation = Border(seed);
            CampaignWorld world = simulation.World;
            Character ruler = world.RulerOf(0)!;
            List<Character> children = world.People.Where(p => p.IsAlive && p.Faction == 0 && (p.Father == ruler.Id || p.Mother == ruler.Id)
                && p.Post is CharacterPost.Courtier or CharacterPost.General or CharacterPost.Governor).ToList();
            if (children.Count < 2)
            {
                continue;
            }

            world.Die(ruler, world.Day, CampaignEventKind.CharacterDied, 0);
            Character heir = world.RulerOf(0)!;
            List<Character> passed = children.Where(c => c.Id != heir.Id).ToList();
            Assert.NotEmpty(passed);
            Assert.All(passed, c => Assert.True(world.HasThroneClaim(c.Id, 0), $"{c.Name} kept no claim"));
            Assert.False(world.HasThroneClaim(heir.Id, 0));

            // The court sours on the new ruler: the malcontents rally to the claimant they like best. Their loyalty stays above the
            // mark at which people walk out of a court, so that the claimant is still there to be rallied to.
            Character claimant = passed[0];
            foreach (Character member in world.People.Where(p => p.IsAlive && p.Faction == 0 && p.Id != heir.Id && p.Post is CharacterPost.Courtier or CharacterPost.General or CharacterPost.Governor))
            {
                member.Loyalty = CampaignWorld.LeavingLoyalty + 5;
                member.ChangeRelation(claimant.Id, 60);
                member.ChangeRelation(heir.Id, -60);
            }

            StepDays(simulation, 4);
            CourtFaction faction = Assert.Single(world.CourtFactions, c => c.Court == 0);
            Assert.Equal(CourtFactionKind.Claimant, faction.Kind);
            Assert.Equal(claimant.Id, faction.Claimant);
            Assert.True(faction.Has(claimant.Id));
            Assert.True(world.FactionPowerPercent(faction) >= 50, $"power {world.FactionPowerPercent(faction)}");

            // At the boiling point the faction demands on the first day it has the weight; those who joined the court since sour on
            // the heir like the rest, so a fresh recruit's loyalty does not tip the scales back.
            for (int pressed = 0; pressed < 8 && faction.DemandDay < 0; pressed++)
            {
                foreach (Character member in world.People.Where(p => p.IsAlive && p.Faction == 0 && p.Id != heir.Id && !faction.Has(p.Id)
                    && p.Post is CharacterPost.Courtier or CharacterPost.General or CharacterPost.Governor))
                {
                    member.Loyalty = CampaignWorld.LeavingLoyalty + 5;
                    member.ChangeRelation(claimant.Id, 60);
                    member.ChangeRelation(heir.Id, -60);
                }

                faction.Discontent = 99;
                StepDays(simulation, 1);
            }

            Assert.True(faction.DemandDay >= 0, $"seed {seed}: the faction never demanded, at power {world.FactionPowerPercent(faction)}");
            Assert.Contains(world.Events, e => e.Kind == CampaignEventKind.FactionDemand && e.Amount == faction.Id);
            simulation.Submit(new AnswerFactionCommand { Tick = world.Tick, PlayerId = 0, Sequence = 0, CourtFactionId = faction.Id, Accept = true });
            simulation.Step();
            Assert.Equal(claimant.Id, world.Factions[0].Ruler);
            Assert.Equal(CharacterPost.Ruler, claimant.Post);
            Assert.Equal(CharacterPost.Courtier, heir.Post);
            Assert.Contains(heir.Deeds, d => d.Kind == DeedKind.Deposed);
            Assert.DoesNotContain(world.CourtFactions, c => c.Id == faction.Id);
            Assert.False(world.HasThroneClaim(claimant.Id, 0));
            WorldInvariants.Check(world, world.Day);
            return;
        }

        Assert.Fail("no seed gave a ruler two grown children at court");
    }

    [Fact]
    public void ARefusedLibertyFactionRisesAndIsEitherBrokenOrPaidOff()
    {
        int won = 0;
        int lost = 0;
        for (ulong seed = 1; seed <= 10; seed++)
        {
            Simulation<CampaignWorld> simulation = Border(seed);
            CampaignWorld world = simulation.World;
            Character ruler = world.RulerOf(0)!;
            foreach (Character member in world.People.Where(p => p.IsAlive && p.Faction == 0 && p.Id != ruler.Id && p.Post is CharacterPost.Courtier or CharacterPost.General or CharacterPost.Governor))
            {
                member.Loyalty = 5;
            }

            StepDays(simulation, 4);
            CourtFaction? faction = world.CourtFactions.FirstOrDefault(c => c.Court == 0);
            Assert.NotNull(faction);
            Assert.Equal(CourtFactionKind.Liberty, faction!.Kind);
            Assert.True(faction.Members.Count >= 2);
            faction.Discontent = 99;
            StepDays(simulation, 1);
            Assert.True(faction.DemandDay >= 0);
            world.ClearEvents();
            int silver = world.Factions[0].Silver;
            int prestige = world.HouseOf(ruler)!.Prestige;
            simulation.Submit(new AnswerFactionCommand { Tick = world.Tick, PlayerId = 0, Sequence = 0, CourtFactionId = faction.Id, Accept = false });
            simulation.Step();
            CampaignEvent revolt = Assert.Single(world.Events, e => e.Kind == CampaignEventKind.Revolt);
            if (revolt.Value == 1)
            {
                won++;
                Assert.True(world.Factions[0].Silver < silver / 2 + 1);
                Assert.True(world.HouseOf(ruler)!.Prestige < prestige);
            }
            else
            {
                lost++;
                Assert.Contains(world.Hooks, h => h.Holder == ruler.Id && faction.Members.Contains(h.Target));
                Assert.Contains(world.Secrets, s => s.Kind == SecretKind.Treason && s.Knows(ruler.Id));
                Assert.NotEqual(0, world.People[faction.Leader].Faction);
            }

            Assert.Equal(ruler.Id, world.Factions[0].Ruler);
            WorldInvariants.Check(world, world.Day);
        }

        Assert.True(won + lost == 10);
        _output.WriteLine($"liberty revolts: {won} won, {lost} broken");
    }

    [Fact]
    public void RenownBuysLegaciesThatShapeTheChildrenOfTheHouse()
    {
        Simulation<CampaignWorld> simulation = Border(5);
        CampaignWorld world = simulation.World;
        Character ruler = world.RulerOf(0)!;
        House house = world.HouseOf(ruler)!;
        int renown = house.Renown;
        house.Renown = renown + 1000;
        simulation.Submit(new UnlockLegacyCommand { Tick = world.Tick, PlayerId = 1, Sequence = 0, HouseId = house.Id, Track = LegacyTrack.Martial });
        simulation.Step();
        Assert.Equal(0, house.Legacy(LegacyTrack.Martial));
        simulation.Submit(new UnlockLegacyCommand { Tick = world.Tick, PlayerId = 0, Sequence = 1, HouseId = house.Id, Track = LegacyTrack.Martial });
        simulation.Submit(new UnlockLegacyCommand { Tick = world.Tick, PlayerId = 0, Sequence = 2, HouseId = house.Id, Track = LegacyTrack.Martial });
        simulation.Step();
        Assert.Equal(2, house.Legacy(LegacyTrack.Martial));
        Assert.Equal(renown + 1000 - 150 - 300, house.Renown);
        Assert.Contains(ruler.Deeds, d => d.Kind == DeedKind.TookLegacy && d.Subject == (int)LegacyTrack.Martial);

        // A child of the house who comes of age carries the martial road in their arms.
        Character? child = world.People.FirstOrDefault(p => p.IsAlive && p.House == house.Id && p.Post == CharacterPost.Child);
        if (child is not null)
        {
            int valour = child.Valour;
            world.ApplyLegacy(child);
            Assert.Equal(Math.Min(Character.MaxAbility, valour + 4), child.Valour);
        }

        WorldInvariants.Check(world, world.Day);
    }

    [Fact]
    public void ARulersCourtEventWaitsForTheCourtAndLapsesToTheRulersNature()
    {
        Simulation<CampaignWorld> simulation = Border(2);
        CampaignWorld world = simulation.World;
        PendingCourtEvent? pending = null;
        for (int day = 0; day < 200 && pending is null; day++)
        {
            StepDays(simulation, 1);
            pending = world.PendingCourtEvents.FirstOrDefault();
        }

        Assert.NotNull(pending);
        Character subject = world.People[pending!.Subject];
        Assert.Equal(CharacterPost.Ruler, subject.Post);
        CourtEventDef def = world.Content.GetCourtEvent(pending.EventId);
        int option = def.Options.Count - 1;
        world.ClearEvents();
        simulation.Submit(new ChooseCourtEventCommand { Tick = world.Tick, PlayerId = 1 - pending.Court, Sequence = 0, EventId = pending.Id, Option = option });
        simulation.Step();
        Assert.Contains(pending, world.PendingCourtEvents);
        simulation.Submit(new ChooseCourtEventCommand { Tick = world.Tick, PlayerId = pending.Court, Sequence = 1, EventId = pending.Id, Option = option });
        simulation.Step();
        Assert.DoesNotContain(pending, world.PendingCourtEvents);
        Assert.Contains(world.Events, e => e.Kind == CampaignEventKind.CourtEventChosen && e.CharacterA == subject.Id && e.Value == option);

        // Unanswered, the next one is settled by the ruler's nature when its days run out.
        PendingCourtEvent? next = null;
        for (int day = 0; day < 300 && next is null; day++)
        {
            StepDays(simulation, 1);
            next = world.PendingCourtEvents.FirstOrDefault();
        }

        Assert.NotNull(next);
        int natural = world.CourtEventAiChoice(next!);
        world.ClearEvents();
        StepDays(simulation, CampaignWorld.CourtEventDays + 1);
        Assert.DoesNotContain(next, world.PendingCourtEvents);
        Assert.Contains(world.Events, e => e.Kind == CampaignEventKind.CourtEventChosen && e.CharacterA == next!.Subject && e.Value == natural);
        WorldInvariants.Check(world, world.Day);
    }

    [Fact]
    public void AHeroWhoRulesAnswersTheirCourtsEventsFromTheCourtsSeat()
    {
        Simulation<CampaignWorld> simulation = Border(2);
        CampaignWorld world = simulation.World;
        PendingCourtEvent? pending = null;
        for (int day = 0; day < 200 && pending is null; day++)
        {
            StepDays(simulation, 1);
            pending = world.PendingCourtEvents.FirstOrDefault();
        }

        Assert.NotNull(pending);
        Character ruler = world.People[pending!.Subject];
        Assert.Equal(CharacterPost.Ruler, ruler.Post);
        simulation.Submit(new ClaimHeroCommand { Tick = world.Tick, PlayerId = CampaignWorld.HeroPlayerBase + ruler.Id, Sequence = 0, CharacterId = ruler.Id });
        simulation.Step();
        Assert.True(world.IsHero(ruler.Id));
        Assert.Contains(pending, world.PendingCourtEvents);

        world.ClearEvents();
        simulation.Submit(new ChooseCourtEventCommand { Tick = world.Tick, PlayerId = pending.Court, Sequence = 1, EventId = pending.Id, Option = 0 });
        simulation.Step();
        Assert.DoesNotContain(pending, world.PendingCourtEvents);
        Assert.Contains(world.Events, e => e.Kind == CampaignEventKind.CourtEventChosen && e.CharacterA == ruler.Id && e.Value == 0);
    }

    [Fact]
    public void IntrigueStateRoundTripsThroughSaveAndHashesTheSame()
    {
        Simulation<CampaignWorld> simulation = Border(7);
        CampaignWorld world = simulation.World;
        Character ruler = world.RulerOf(0)!;
        Character other = Courtier(world, 1);
        int sequence = 0;
        simulation.Submit(new StartSchemeCommand { Tick = world.Tick, PlayerId = 0, Sequence = sequence++, OwnerId = ruler.Id, Kind = SchemeKind.Sway, Target = other.Id });
        simulation.Submit(new StartSchemeCommand { Tick = world.Tick, PlayerId = 0, Sequence = sequence++, OwnerId = ruler.Id, Kind = SchemeKind.Network, Target = 1 });
        simulation.Submit(new AppointSpymasterCommand { Tick = world.Tick, PlayerId = 0, Sequence = sequence++, CharacterId = Courtier(world, 0).Id });
        simulation.Step();
        world.AddSecret(SecretKind.Lover, other, ruler.Id).Learn(ruler.Id);
        world.GainHook(ruler, other, strong: false, secret: -1);
        world.AddClaim(ClaimKind.Fabricated, ruler.Id, -1, world.CapitalOf(1));
        world.AddStress(other, 120);
        world.HouseOf(ruler)!.SetLegacy(LegacyTrack.Kinship, 2);
        StepDays(simulation, 6);
        Assert.NotEmpty(world.Schemes);

        var writer = new SimWriter();
        world.Save(writer);
        CampaignWorld copy = CampaignWorld.Create(CampaignSetup.BorderWar(Content.Value, 7, Hanmoe, Cheonwon));
        copy.Load(new SimReader(writer.ToArray()));
        Assert.Equal(Hash(world), Hash(copy));
        Assert.Equal(world.Schemes.Count, copy.Schemes.Count);
        Assert.Equal(2, copy.HouseOf(copy.RulerOf(0)!)!.Legacy(LegacyTrack.Kinship));
        Assert.Equal(world.People[other.Id].Afflictions, copy.People[other.Id].Afflictions);

        var twin = new Simulation<CampaignWorld>(copy);
        StepDays(simulation, 10);
        StepDays(twin, 10);
        Assert.Equal(Hash(world), Hash(copy));
    }

    [Fact]
    public void YearsOfCourtLifeUnderTheAiBreedPlotsFactionsAndChoicesWithoutContradiction()
    {
        // Two years of the border war with every court run by the AI and the battles fought out: intrigue must
        // happen, and must never leave the world contradicting itself.
        Simulation<CampaignWorld> simulation = Border(9);
        CampaignWorld world = simulation.World;
        var commanders = new List<CampaignAi> { new(0, 0), new(1, 1) };
        var bands = new BandsAi();
        int sequence = 0;
        var seen = new Dictionary<CampaignEventKind, int>();
        int days = 2 * world.DaysPerYear;
        for (int ran = 0; ran < days * CampaignWorld.TicksPerDay; ran++)
        {
            foreach (PendingBattle pending in world.PendingBattles.ToList())
            {
                simulation.Submit(CampaignBattles.FightHeadless(world, pending, maxTicks: 4000, playerId: -1, sequence++));
            }

            foreach (CampaignAi ai in commanders)
            {
                foreach (SimCommand command in ai.Think(world))
                {
                    simulation.Submit(command);
                }
            }

            foreach (SimCommand command in bands.Think(world))
            {
                simulation.Submit(command);
            }

            simulation.Step();
            foreach (CampaignEvent e in world.Events)
            {
                seen[e.Kind] = seen.GetValueOrDefault(e.Kind) + 1;
            }

            if (ran % CampaignWorld.TicksPerDay == CampaignWorld.TicksPerDay - 1)
            {
                WorldInvariants.Check(world, world.Day);
            }

            world.ClearEvents();
        }

        foreach (CampaignEventKind kind in new[] { CampaignEventKind.SchemeStarted, CampaignEventKind.SpymasterAppointed, CampaignEventKind.CourtEventChosen, CampaignEventKind.ClaimGained })
        {
            Assert.True(seen.GetValueOrDefault(kind) > 0, $"two years without {kind}");
        }

        _output.WriteLine(string.Join(", ", seen.Where(p => p.Key >= CampaignEventKind.SchemeStarted).OrderBy(p => p.Key).Select(p => $"{p.Key} {p.Value}")));
        _output.WriteLine($"stressed: {world.People.Count(p => p.IsAlive && p.Stress >= 50)}, afflicted: {world.People.Count(p => p.Afflictions != Affliction.None)}, claims {world.Claims.Count}, factions {world.CourtFactions.Count}");
    }

    // ---------------------------------------------------------------- helpers

    private static Scheme StartFor(CampaignWorld world, Character owner, SchemeKind kind, int target)
    {
        Assert.Null(world.SchemeObstacle(owner, kind, target));
        world.BeginScheme(owner, kind, target, -1);
        return Assert.Single(world.Schemes, s => s.Owner == owner.Id);
    }

    private static void Sharpen(Character person)
    {
        person.Set(Ability.Wisdom, 100);
        person.Set(Ability.Valour, 100);
        person.Set(Ability.Charm, 100);
    }

    private static Character Courtier(CampaignWorld world, int faction) =>
        world.People.First(p => p.IsAlive && p.Faction == faction && p.Post == CharacterPost.Courtier && p.IsAdultAt(world.Day, world.DaysPerYear));

    private static Simulation<CampaignWorld> Border(ulong seed) =>
        new(CampaignWorld.Create(CampaignSetup.BorderWar(Content.Value, seed, Hanmoe, Cheonwon)));

    private static (Army Army, Character General) FieldArmy(CampaignWorld world, int faction)
    {
        Army army = world.Armies.Where(a => a.IsAlive && a.Faction == faction && !a.Militia && a.General >= 0 && a.Node >= 0 && a.State == ArmyState.Idle)
            .OrderByDescending(a => a.Strength).ThenBy(a => a.Id).First();
        return (army, world.People[army.General]);
    }

    private static void StepDays(Simulation<CampaignWorld> simulation, int days)
    {
        for (int i = 0; i < days * CampaignWorld.TicksPerDay; i++)
        {
            simulation.Step();
        }
    }

    private static void StepDays(Simulation<CampaignWorld> simulation, int days, ref int sequence)
    {
        CampaignWorld world = simulation.World;
        for (int i = 0; i < days * CampaignWorld.TicksPerDay; i++)
        {
            foreach (PendingBattle pending in world.PendingBattles.ToList())
            {
                simulation.Submit(CampaignBattles.FightHeadless(world, pending, maxTicks: 6000, playerId: -1, sequence++));
            }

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
