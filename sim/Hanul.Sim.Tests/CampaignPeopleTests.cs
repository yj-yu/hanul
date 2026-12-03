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

public sealed class CampaignPeopleTests
{
    private static readonly Lazy<ContentDatabase> Content = new(() => ContentDatabase.LoadDirectory(RepoPaths.ContentRoot));
    private static readonly ContentId Hanmoe = ContentId.Parse("core:culture/hanmoe");
    private static readonly ContentId Cheonwon = ContentId.Parse("core:culture/cheonwon");
    private static readonly ContentId Eldmark = ContentId.Parse("core:culture/eldmark");
    private static readonly ContentId Huinmoe = ContentId.Parse("core:region/huinmoe");

    [Fact]
    public void EveryCourtOpensWithARulerGeneralsForItsArmiesAndGovernorsForItsRegions()
    {
        ContentDatabase content = Content.Value;
        CampaignWorld world = CampaignWorld.Create(CampaignSetup.WorldWar(content, 7));
        Assert.Equal(60, world.People.Count(p => p.Post == CharacterPost.Drifter));
        for (int f = 0; f < world.Factions.Count; f++)
        {
            Character? ruler = world.RulerOf(f);
            Assert.NotNull(ruler);
            Assert.Equal(CharacterPost.Ruler, ruler!.Post);
            Assert.Equal(f, ruler.Faction);
            Assert.Equal(world.Factions[f].Culture, ruler.Culture);
            Assert.InRange(world.AgeOf(ruler), 35, 56);
            Assert.Equal(CampaignWorld.StartingSilver, world.Factions[f].Silver);

            foreach (Army army in world.Armies.Where(a => a.Faction == f))
            {
                Character? general = world.CharacterById(army.General);
                Assert.NotNull(general);
                Assert.Equal(CharacterPost.General, general!.Post);
                Assert.Equal(army.Id, general.Army);
                Assert.Equal(f, general.Faction);
                Assert.Equal(world.RegionOf(army), world.LocationOf(general));
            }

            int seat = world.CapitalOf(f);
            Assert.True(world.RegionData(seat).Capital);
            for (int r = 0; r < world.RegionCount; r++)
            {
                if (world.Regions[r].Owner == f && r != seat)
                {
                    Character? governor = world.GovernorOf(r);
                    Assert.NotNull(governor);
                    Assert.Equal(f, governor!.Faction);
                    Assert.Equal(CharacterPost.Governor, governor.Post);
                }
            }

            int court = world.People.Count(p => p.Faction == f && p.IsAlive);
            Assert.InRange(court, 10, 40);
        }

        Assert.All(world.People, p => Assert.NotEqual(p.TraitA, p.TraitB));
        Assert.All(world.People, p => Assert.InRange(p.AbilitySum, 5 * Character.MinAbility, 5 * Character.MaxAbility));
    }

    [Fact]
    public void NamesFollowTheCultureRules()
    {
        ContentDatabase content = Content.Value;
        CampaignWorld world = CampaignWorld.Create(CampaignSetup.WorldWar(content, 3));
        Culture hanmoe = content.GetCulture(Hanmoe);
        Culture eldmark = content.GetCulture(Eldmark);
        int checkedHanmoe = 0;
        int checkedEldmark = 0;
        foreach (Character person in world.People)
        {
            if (person.Culture == Hanmoe)
            {
                Assert.True(CanBuild(person.GivenName, hanmoe.NameRules.Given), $"{person.GivenName} is not a Hanmoe given name.");
                Assert.Contains(person.FamilyName, hanmoe.NameRules.Family!.Parts);
                Assert.Equal(person.FamilyName + person.GivenName, person.Name);
                checkedHanmoe++;
            }
            else if (person.Culture == Eldmark)
            {
                Assert.True(CanBuild(person.GivenName, eldmark.NameRules.Given), $"{person.GivenName} is not an Eldmark given name.");
                Assert.Contains(person.FamilyName, eldmark.NameRules.Family!.Parts);
                Assert.Equal(person.GivenName + " " + person.FamilyName, person.Name);
                checkedEldmark++;
            }
        }

        Assert.True(checkedHanmoe > 10);
        Assert.True(checkedEldmark > 10);

        // Children carry their father's house.
        foreach (Character child in world.People.Where(p => p.Father >= 0))
        {
            Assert.Equal(world.CharacterById(child.Father)!.FamilyName, child.FamilyName);
        }
    }

    [Fact]
    public void ARecruitedDrifterJoinsTheCourtAndIsPaidFor()
    {
        ContentDatabase content = Content.Value;
        int accepted = 0;
        int refused = 0;
        for (ulong seed = 1; seed <= 24; seed++)
        {
            CampaignWorld world = CampaignWorld.Create(CampaignSetup.BorderWar(content, seed, Hanmoe, Cheonwon));
            Character? drifter = world.People.FirstOrDefault(p => p.Post == CharacterPost.Drifter && world.Regions[p.Region].Owner == 0);
            if (drifter is null)
            {
                continue;
            }

            int cost = CampaignWorld.RecruitCost(drifter);
            var simulation = new Simulation<CampaignWorld>(world);
            simulation.Submit(new RecruitCharacterCommand { Tick = 0, PlayerId = 0, Sequence = 0, CharacterId = drifter.Id });
            simulation.Step();
            CampaignEvent e = Assert.Single(world.Events, e => e.CharacterA == drifter.Id);
            Assert.Equal(0, world.Day - drifter.LastApproach);
            if (e.Kind == CampaignEventKind.CharacterRecruited)
            {
                accepted++;
                Assert.Equal(CharacterPost.Courtier, drifter.Post);
                Assert.Equal(0, drifter.Faction);
                Assert.Equal(CampaignWorld.StartingSilver - cost, world.Factions[0].Silver);
                Assert.Equal(world.RulerOf(0)!.Id, e.CharacterB);
            }
            else
            {
                Assert.Equal(CampaignEventKind.CharacterRefused, e.Kind);
                refused++;
                Assert.Equal(CharacterPost.Drifter, drifter.Post);
                Assert.Equal(CampaignWorld.StartingSilver, world.Factions[0].Silver);
            }

            // Asking again the same day changes nothing: the door is closed for ten days.
            world.ClearEvents();
            simulation.Submit(new RecruitCharacterCommand { Tick = world.Tick, PlayerId = 0, Sequence = 1, CharacterId = drifter.Id });
            simulation.Step();
            Assert.DoesNotContain(world.Events, e => e.CharacterA == drifter.Id);
        }

        Assert.True(accepted > 0, "no drifter ever accepted");
        Assert.True(refused > 0, "no drifter ever refused");
    }

    [Fact]
    public void AnEnvoyCanApproachADrifterAfterArrivalRatherThanInterruptTheirJourney()
    {
        CampaignWorld world = CampaignWorld.Create(CampaignSetup.BorderWar(Content.Value, 5, Hanmoe, Cheonwon));
        var route = world.TradeRoutes.First(road => !road.BySea
            && world.Regions[road.A].Owner == 0 && world.Regions[road.B].Owner == 0);
        Character drifter = world.People.First(world.MayTravel);
        drifter.Region = route.A;
        drifter.TravelTo = route.B;
        drifter.ArriveTick = world.Tick + 2;
        int previousApproach = drifter.LastApproach;
        int silver = world.Factions[0].Silver;
        var envoy = new RecruitCharacterCommand { Tick = world.Tick, PlayerId = 0, Sequence = 0, CharacterId = drifter.Id };
        var simulation = new Simulation<CampaignWorld>(world);
        simulation.Submit(envoy);
        simulation.Step();

        Assert.Equal(route.B, drifter.TravelTo);
        Assert.Equal(route.A, drifter.Region);
        Assert.Equal(previousApproach, drifter.LastApproach);
        Assert.Equal(silver, world.Factions[0].Silver);
        Assert.DoesNotContain(world.Events, e => e.CharacterA == drifter.Id
            && e.Kind is CampaignEventKind.CharacterRecruited or CampaignEventKind.CharacterRefused);

        while (drifter.TravelTo >= 0 && world.Tick <= 4)
        {
            simulation.Step();
        }
        Assert.Equal(route.B, drifter.Region);
        Assert.Equal(-1, drifter.TravelTo);
        Assert.Equal(CharacterPost.Drifter, drifter.Post);
        world.ClearEvents();
        simulation.Submit(envoy with { Tick = world.Tick, Sequence = 1 });
        simulation.Step();
        Assert.Contains(world.Events, e => e.Region == route.B && e.CharacterA == drifter.Id
            && e.Kind is CampaignEventKind.CharacterRecruited or CampaignEventKind.CharacterRefused);
    }

    [Fact]
    public void AnotherFactionCannotHireOrAppointThroughSomeoneElsesCourt()
    {
        ContentDatabase content = Content.Value;
        CampaignWorld world = CampaignWorld.Create(CampaignSetup.BorderWar(content, 5, Hanmoe, Cheonwon));
        Character courtier = world.People.First(p => p.Faction == 0 && p.Post == CharacterPost.Courtier);
        Army army = world.Armies.First(a => a.Faction == 0);
        int before = army.General;
        var simulation = new Simulation<CampaignWorld>(world);
        simulation.Submit(new AppointCommand { Tick = 0, PlayerId = 1, Sequence = 0, CharacterId = courtier.Id, Post = CharacterPost.General, Target = army.Id });
        simulation.Step();
        Assert.Equal(before, army.General);
        Assert.Equal(CharacterPost.Courtier, courtier.Post);

        simulation.Submit(new AppointCommand { Tick = world.Tick, PlayerId = 0, Sequence = 1, CharacterId = courtier.Id, Post = CharacterPost.General, Target = army.Id });
        simulation.Step();
        Assert.Equal(courtier.Id, army.General);
        Assert.Equal(CharacterPost.General, courtier.Post);
        Assert.Equal(army.Id, courtier.Army);
        Character previous = world.CharacterById(before)!;
        Assert.Equal(CharacterPost.Courtier, previous.Post);
        Assert.Equal(-1, previous.Army);
        Assert.Equal(army.Node, previous.Region);
        Assert.Contains(world.Events, e => e.Kind == CampaignEventKind.CharacterAppointed && e.CharacterA == courtier.Id && e.ArmyA == army.Id);
    }

    [Fact]
    public void CouplesHaveChildrenWhoComeOfAgeAtSixteenAndTheOldDieAndAreSucceeded()
    {
        ContentDatabase content = Content.Value;
        CampaignWorld world = CampaignWorld.Create(CampaignSetup.BorderWar(content, 3, Hanmoe, Cheonwon));
        int peopleAtStart = world.People.Count;
        var births = new List<(int Day, int Child)>();
        var ofAge = new List<(int Day, int Child)>();
        int deaths = 0;
        int successions = 0;
        int left = 0;
        const int years = 34;
        for (int day = 1; day <= years * world.DaysPerYear; day++)
        {
            world.PeopleDaily(day);
            foreach (CampaignEvent e in world.Events)
            {
                switch (e.Kind)
                {
                    case CampaignEventKind.Birth:
                        births.Add((day, e.CharacterA));
                        Character child = world.CharacterById(e.CharacterA)!;
                        Assert.Equal(CharacterPost.Child, child.Post);
                        Assert.Equal(e.CharacterB, child.Mother);
                        Assert.Equal(day, child.BirthDay);
                        Assert.True(child.Father >= 0);
                        Assert.Equal(world.CharacterById(child.Mother)!.Faction, child.Faction);
                        break;
                    case CampaignEventKind.ComingOfAge:
                        ofAge.Add((day, e.CharacterA));
                        break;
                    case CampaignEventKind.CharacterDied:
                        deaths++;
                        Assert.False(world.CharacterById(e.CharacterA)!.IsAlive);
                        break;
                    case CampaignEventKind.RulerSucceeded:
                        successions++;
                        Assert.Equal(CharacterPost.Ruler, world.CharacterById(e.CharacterA)!.Post);
                        Assert.Equal(e.CharacterA, world.Factions[e.Faction].Ruler);
                        break;
                    case CampaignEventKind.CharacterLeft:
                        left++;
                        Assert.Equal(CharacterPost.Drifter, world.CharacterById(e.CharacterA)!.Post);
                        break;
                    default:
                        break;
                }
            }

            world.ClearEvents();
        }

        Assert.True(births.Count >= 3, $"only {births.Count} births in {years} years");
        Assert.True(world.People.Count > peopleAtStart);
        foreach ((int day, int childId) in births.Where(b => b.Day + Character.AdultAge * world.DaysPerYear <= years * world.DaysPerYear))
        {
            (int grownDay, _) = Assert.Single(ofAge, a => a.Child == childId);
            Assert.Equal(day + Character.AdultAge * world.DaysPerYear, grownDay);
            Character grown = world.CharacterById(childId)!;
            Assert.True(!grown.IsAlive || grown.Post != CharacterPost.Child);
            Assert.True(grown.AbilitySum > 5 * 10, "a grown child has learned something");
        }

        Assert.True(deaths > 0, "nobody died in a generation");
        Assert.True(successions > 0, "no seat ever passed on");
        foreach (Faction faction in world.Factions)
        {
            Assert.True(faction.Silver > CampaignWorld.StartingSilver, "regions pay silver daily");
        }
    }

    [Fact]
    public void DisloyalCourtiersWalkOutAndLoyalOnesNever()
    {
        ContentDatabase content = Content.Value;
        int walkedOut = 0;
        for (ulong seed = 1; seed <= 6; seed++)
        {
            CampaignWorld world = CampaignWorld.Create(CampaignSetup.BorderWar(content, seed, Hanmoe, Cheonwon));
            Character unhappy = world.People.First(p => p.Faction == 0 && p.Post == CharacterPost.Courtier);
            unhappy.TraitA = CharacterTrait.Wanderer;
            unhappy.TraitB = CharacterTrait.Greedy;
            unhappy.Loyalty = 0;
            Character steady = world.People.First(p => p.Faction == 0 && p.Post == CharacterPost.Governor);
            steady.TraitA = CharacterTrait.Loyal;
            steady.TraitB = CharacterTrait.Stubborn;
            steady.Loyalty = 0;
            for (int day = 1; day <= 40; day++)
            {
                world.PeopleDaily(day);
            }

            if (unhappy.Post == CharacterPost.Drifter)
            {
                walkedOut++;
                Assert.Equal(-1, unhappy.Faction);
                Assert.True(unhappy.Region >= 0);
            }

            Assert.Equal(CharacterPost.Governor, steady.Post);
            Assert.Equal(0, steady.Faction);
            Assert.True(steady.Loyalty > 0, "loyalty climbs toward what the court deserves");
        }

        Assert.True(walkedOut >= 3, $"only {walkedOut} of 6 unhappy courtiers left");
    }

    [Fact]
    public void TheGeneralOfADestroyedArmyIsTakenFallsOrEscapesAndAPrisonerCanBeFreed()
    {
        ContentDatabase content = Content.Value;
        int captured = 0;
        int fell = 0;
        int escaped = 0;
        for (ulong seed = 1; seed <= 12; seed++)
        {
            CampaignWorld world = TwoArmiesAtHuinmoe(content, seed);
            var simulation = new Simulation<CampaignWorld>(world);
            simulation.Step();
            PendingBattle battle = Assert.Single(world.PendingBattles);
            Army a = world.ArmyById(battle.ArmyA)!;
            Army b = world.ArmyById(battle.ArmyB)!;
            Character general = world.CharacterById(a.General)!;
            Character victor = world.CharacterById(b.General)!;
            world.ClearEvents();
            simulation.Submit(new BattleResultCommand
            {
                Tick = world.Tick,
                PlayerId = -1,
                Sequence = 0,
                BattleId = battle.Id,
                Winner = 1,
                SurvivorsA = a.Squads.Select(_ => 0).ToList(),
                SurvivorsB = b.Squads.Select(s => s.Count).ToList(),
            });
            simulation.Step();
            Assert.False(a.IsAlive);
            Assert.Equal(-1, a.General);
            Assert.Equal(1, general.Battles);
            Assert.Equal(1, victor.Victories);
            Assert.True(victor.Fame > 0);
            Assert.True(general.RelationWith(victor.Id) < 0);

            if (general.Post == CharacterPost.Prisoner)
            {
                captured++;
                Assert.Equal(b.Faction, general.HeldBy);
                Assert.Equal(a.Faction, general.Faction);
                Assert.Contains(world.Events, e => e.Kind == CampaignEventKind.CharacterCaptured && e.CharacterA == general.Id && e.Faction == b.Faction);

                simulation.Submit(new PrisonerCommand { Tick = world.Tick, PlayerId = b.Faction, Sequence = 1, CharacterId = general.Id, Fate = PrisonerFate.Release });
                simulation.Step();
                Assert.Equal(CharacterPost.Drifter, general.Post);
                Assert.Equal(-1, general.HeldBy);
                Assert.Equal(-1, general.Faction);
                Assert.True(general.RelationWith(world.RulerOf(b.Faction)!.Id) > 0);
            }
            else if (!general.IsAlive)
            {
                fell++;
                Assert.Contains(world.Events, e => e.Kind == CampaignEventKind.CharacterFell && e.CharacterA == general.Id && e.ArmyA == a.Id);
            }
            else
            {
                escaped++;
                Assert.Equal(CharacterPost.Courtier, general.Post);
                Assert.Equal(world.CapitalOf(a.Faction), general.Region);
                Assert.Contains(world.Events, e => e.Kind == CampaignEventKind.CharacterEscaped && e.CharacterA == general.Id);
            }
        }

        Assert.Equal(12, captured + fell + escaped);
        Assert.True(captured > 0 && escaped > 0, $"captured {captured}, fell {fell}, escaped {escaped}");
    }

    [Fact]
    public void TheGeneralsValourAndCommandShapeTheirBattleStats()
    {
        ContentDatabase content = Content.Value;
        CampaignWorld world = CampaignWorld.Create(CampaignSetup.BorderWar(content, 2, Hanmoe, Cheonwon));
        Army army = world.Armies.First(a => a.Faction == 0);
        Character general = world.CharacterById(army.General)!;
        GeneralStats archetype = BattleSetup.GeneralStatsOf(content, Hanmoe);

        general.Set(Ability.Valour, 70);
        general.Set(Ability.Command, 50);
        Assert.Equal(archetype.Hp, world.GeneralStatsFor(army).Hp);
        Assert.Equal(archetype.Attack, world.GeneralStatsFor(army).Attack);
        Assert.Equal(archetype.Defense, world.GeneralStatsFor(army).Defense);

        general.Set(Ability.Valour, 100);
        general.Set(Ability.Command, 100);
        GeneralStats hero = world.GeneralStatsFor(army);
        Assert.Equal(archetype.Hp * 130 / 100, hero.Hp);
        Assert.Equal(archetype.Attack * 130 / 100, hero.Attack);
        Assert.Equal(archetype.Defense + 5, hero.Defense);
        Assert.Same(archetype.Skills, hero.Skills);

        army.General = -1;
        Assert.Equal(archetype.Hp, world.GeneralStatsFor(army).Hp);
    }

    [Fact]
    public void TheCourtAiHiresAppointsAndTutorsAndTheWorldSurvivesSaveAndLoad()
    {
        ContentDatabase content = Content.Value;
        CampaignSetup setup = CampaignSetup.BorderWar(content, 9, Hanmoe, Cheonwon);
        var simulation = new Simulation<CampaignWorld>(CampaignWorld.Create(setup));
        CampaignWorld world = simulation.World;
        var commanders = new[] { new CampaignAi(0, 0), new CampaignAi(1, 1) };
        var kinds = new HashSet<CampaignEventKind>();
        int sequence = 0;
        for (int ran = 0; ran < 3 * CampaignWorld.TicksPerDay; ran++)
        {
            foreach (PendingBattle pending in world.PendingBattles.ToList())
            {
                simulation.Submit(CampaignBattles.FightHeadless(world, pending, maxTicks: 12000, playerId: -1, sequence++));
            }

            foreach (CampaignAi ai in commanders)
            {
                foreach (SimCommand command in ai.Think(world))
                {
                    simulation.Submit(command);
                }
            }

            simulation.Step();
            foreach (CampaignEvent e in world.Events)
            {
                kinds.Add(e.Kind);
            }

            world.ClearEvents();
        }

        Assert.True(kinds.Contains(CampaignEventKind.CharacterRecruited) || kinds.Contains(CampaignEventKind.CharacterRefused), "the court never approached a drifter");
        Assert.All(world.People.Where(p => p.Post == CharacterPost.Child && p.Faction >= 0), child => Assert.True(child.Education >= 0));

        var writer = new SimWriter();
        world.Save(writer);
        CampaignWorld restored = CampaignWorld.Create(setup);
        restored.Load(new SimReader(writer.WrittenMemory));
        Assert.Equal(HashOf(world), HashOf(restored));
        Assert.Equal(world.People.Count, restored.People.Count);
        for (int i = 0; i < world.People.Count; i++)
        {
            Assert.Equal(world.People[i].Name, restored.People[i].Name);
            Assert.Equal(world.People[i].Post, restored.People[i].Post);
            Assert.Equal(world.People[i].Loyalty, restored.People[i].Loyalty);
            Assert.Equal(world.People[i].Relations, restored.People[i].Relations);
        }

        for (int f = 0; f < world.Factions.Count; f++)
        {
            Assert.Equal(world.Factions[f].Ruler, restored.Factions[f].Ruler);
            Assert.Equal(world.Factions[f].Silver, restored.Factions[f].Silver);
        }
    }

    /// <summary>Whether <paramref name="name"/> can be spelled from the rule's parts within its part count, with or without a suffix.</summary>
    private static bool CanBuild(string name, NameRule rule)
    {
        var endings = new List<string> { string.Empty };
        endings.AddRange(rule.Suffixes);
        foreach (string suffix in endings)
        {
            if (!name.EndsWith(suffix, StringComparison.Ordinal))
            {
                continue;
            }

            string stem = name[..^suffix.Length];
            for (int count = rule.MinParts; count <= rule.MaxParts; count++)
            {
                if (Spells(stem, rule, count))
                {
                    return true;
                }
            }
        }

        return false;
    }

    private static bool Spells(string text, NameRule rule, int parts)
    {
        if (parts == 0)
        {
            return text.Length == 0;
        }

        foreach (string part in rule.Parts)
        {
            string head = parts == 1 ? part : part + rule.Joiner;
            if (text.StartsWith(head, StringComparison.Ordinal) && Spells(text[head.Length..], rule, parts - 1))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>A Hanmoe and a Cheonwon army standing in the same region, so a battle opens on the first tick.</summary>
    private static CampaignWorld TwoArmiesAtHuinmoe(ContentDatabase content, ulong seed)
    {
        Scenario border = content.GetScenario(CampaignSetup.BorderWarScenario);
        var regions = border.Regions!.Select(content.GetRegion).ToList();
        var setup = new CampaignSetup(
            content,
            seed,
            new[] { new FactionSetup(Hanmoe, content.GetCulture(Hanmoe).Names), new FactionSetup(Cheonwon, content.GetCulture(Cheonwon).Names) },
            new[]
            {
                new ArmyPlacement(0, Huinmoe, CampaignSetup.StandardArmy(content, Hanmoe, 1)),
                new ArmyPlacement(1, Huinmoe, CampaignSetup.StandardArmy(content, Cheonwon, 1)),
            },
            regions);
        return CampaignWorld.Create(setup);
    }

    private static ulong HashOf(CampaignWorld world)
    {
        var hasher = new StateHasher();
        hasher.Add(world.Tick);
        world.WriteHash(hasher);
        return hasher.Finish();
    }
}
