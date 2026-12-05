using Hanul.Sim.Campaign;
using Hanul.Sim.Campaign.Ai;
using Hanul.Sim.Campaign.People;
using Hanul.Sim.Content;
using Hanul.Sim.Core;
using Hanul.Sim.Hashing;
using Hanul.Sim.Numerics;
using Hanul.Sim.Serialization;
using Xunit;

namespace Hanul.Sim.Tests;

/// <summary>
/// The town life: activities take hours and silver and pay by their checks, crimes make the watch remember, encounters
/// run scene by scene, interactions move feelings both ways, duels move renown and lives, games of chance pay what they
/// say, ventures earn and pass to heirs, and all of it hashes, saves, loads and keeps the world's invariants over weeks.
/// </summary>
public sealed class CampaignLifeTests
{
    private static readonly Lazy<ContentDatabase> Content = new(() => ContentDatabase.LoadDirectory(RepoPaths.ContentRoot));
    private static readonly ContentId Hanmoe = ContentId.Parse("core:culture/hanmoe");
    private static readonly ContentId Cheonwon = ContentId.Parse("core:culture/cheonwon");

    [Fact]
    public void TheTownLifeContentLoadsAndEveryEncounterSceneCanBeReached()
    {
        ContentDatabase content = Content.Value;
        Assert.True(content.Skills.Count() >= 10, "too few skills");
        Assert.True(content.Activities.Count() >= 50, "too few activities");
        Assert.True(content.Encounters.Count() >= 30, "too few encounters");
        Assert.True(content.Interactions.Count() >= 20, "too few interactions");
        Assert.True(content.Ventures.Count() >= 10, "too few ventures");
        Assert.Single(content.Skills, s => s.Role == "gambling");
        Assert.Single(content.Skills, s => s.Role == "arms");
        foreach (EncounterDef encounter in content.Encounters)
        {
            var reached = new HashSet<string> { encounter.Scenes[0].Id };
            var queue = new Queue<EncounterScene>();
            queue.Enqueue(encounter.Scenes[0]);
            while (queue.Count > 0)
            {
                foreach (EncounterOption option in queue.Dequeue().Options)
                {
                    foreach (string? next in new[] { option.Next, option.FailNext })
                    {
                        if (next is not null && reached.Add(next))
                        {
                            queue.Enqueue(encounter.Scenes.First(s => s.Id == next));
                        }
                    }
                }
            }

            Assert.True(reached.Count == encounter.Scenes.Count, $"{encounter.Id} has a scene nothing leads to");
            Assert.False(string.IsNullOrWhiteSpace(encounter.Scenes[0].Text.En), $"{encounter.Id} has no English");
        }
    }

    [Fact]
    public void AnActivityTakesItsHoursAndPaysWhatItSays()
    {
        (Simulation<CampaignWorld> simulation, Character hero, int sequence) = Hero(31);
        CampaignWorld world = simulation.World;
        ActivityDef chores = Content.Value.Activities.First(a => a.Id.Value == "core:activity/tavern_chores");
        Assert.Null(world.ActivityObstacle(hero, chores));
        Assert.Contains(chores, world.ActivitiesFor(hero));
        int silver = hero.Silver;

        // Only the hero's own player sends the hero to work.
        simulation.Submit(new DoActivityCommand { Tick = world.Tick, PlayerId = 0, Sequence = sequence++, Activity = chores.Id });
        simulation.Step();
        Assert.Equal(silver, hero.Silver);

        Do(simulation, hero, chores.Id, ref sequence);
        Assert.InRange(hero.Silver - silver, 3, 5);
        Assert.True(world.IsBusy(hero));
        Assert.Equal("busy", world.ActivityObstacle(hero, chores));
        Assert.True(world.SkillLevel(hero.Id, world.SkillIndex(ContentId.Parse("core:skill/cooking"))) == 0);
        Assert.Equal(2, world.LifeOf(hero.Id)!.Practice[world.SkillIndex(ContentId.Parse("core:skill/cooking"))]);
        LifeNote note = world.LifeNotes[^1];
        Assert.Equal(LifeNoteKind.Activity, note.Kind);
        Assert.Equal(hero.Silver - silver, note.Silver);

        // A busy hero's commands do nothing until the hours are up.
        int now = hero.Silver;
        Do(simulation, hero, chores.Id, ref sequence);
        Assert.Equal(now, hero.Silver);
        for (int i = 0; i < chores.Hours * CampaignWorld.TicksPerHour; i++)
        {
            simulation.Step();
        }

        Assert.False(world.IsBusy(hero));
        Assert.Null(world.ActivityObstacle(hero, chores));
        WorldInvariants.Check(world, world.Day);
    }

    [Fact]
    public void ATemporaryBlockerDoesNotOfferAnActivityThatRequiresAnotherTown()
    {
        var (simulation, hero, _) = Hero(31);
        CampaignWorld world = simulation.World;
        ActivityDef local = world.ActivityList.Single(a => a.Id.Name == "herb_lore");
        ActivityDef outOfTown = world.ActivityList.Single(a => a.Id.Name == "caravan_tales");
        Assert.NotNull(world.ActivityObstacle(hero, outOfTown));
        Assert.Contains(local, world.ActivitiesFor(hero));

        hero.Silver = 0;
        Assert.Equal("silver", world.ActivityObstacle(hero, local));
        Assert.Equal("silver", world.ActivityObstacle(hero, outOfTown));
        Assert.Contains(local, world.ActivitiesFor(hero));
        Assert.DoesNotContain(outOfTown, world.ActivitiesFor(hero));

        world.LifeOrNew(hero).BusyUntil = world.Tick + CampaignWorld.TicksPerHour;
        Assert.Equal("busy", world.ActivityObstacle(hero, local));
        Assert.Equal("busy", world.ActivityObstacle(hero, outOfTown));
        Assert.Contains(local, world.ActivitiesFor(hero));
        Assert.DoesNotContain(outOfTown, world.ActivitiesFor(hero));
    }

    [Fact]
    public void ChecksFollowTheAbilityAndTheSkillAndStayWithinBounds()
    {
        (Simulation<CampaignWorld> simulation, Character hero, _) = Hero(32);
        CampaignWorld world = simulation.World;
        hero.Set(Ability.Charm, 40);
        var plain = new LifeCheck { Ability = "charm", Difficulty = 40 };
        Assert.Equal(50, world.CheckChance(hero, plain));
        hero.Set(Ability.Charm, 50);
        Assert.Equal(65, world.CheckChance(hero, plain));
        hero.Set(Ability.Charm, 100);
        Assert.Equal(95, world.CheckChance(hero, plain));
        hero.Set(Ability.Charm, 1);
        Assert.Equal(5, world.CheckChance(hero, plain));

        // Practice adds six points a level on top of the ability; a check of the skill alone reads it as ten plus twelve a level.
        hero.Set(Ability.Charm, 40);
        var skilled = new LifeCheck { Ability = "charm", Skill = ContentId.Parse("core:skill/performance"), Difficulty = 40 };
        Assert.Equal(50, world.CheckChance(hero, skilled));
        world.LifeOrNew(hero).Practice[world.SkillIndex(ContentId.Parse("core:skill/performance"))] = LifeRecord.LevelPractice[2];
        Assert.Equal(68, world.CheckChance(hero, skilled));
        Assert.Equal(2, LifeRecord.LevelOf(LifeRecord.LevelPractice[2]));
        Assert.Equal(1, LifeRecord.LevelOf(LifeRecord.LevelPractice[2] - 1));
        Assert.Equal(LifeRecord.MaxLevel, LifeRecord.LevelOf(100000));
    }

    [Fact]
    public void RequirementsReadThePlaceAndThePerson()
    {
        (Simulation<CampaignWorld> simulation, Character hero, _) = Hero(33);
        CampaignWorld world = simulation.World;
        int where = world.LocationOf(hero);
        Assert.Null(world.RequireObstacle(hero, new LifeRequire()));
        Assert.Equal("fame", world.RequireObstacle(hero, new LifeRequire { MinFame = hero.Fame + 1 }));
        Assert.Equal("skill", world.RequireObstacle(hero, new LifeRequire { Skill = ContentId.Parse("core:skill/smithing"), SkillLevel = 1 }));
        Assert.Equal("ability", world.RequireObstacle(hero, new LifeRequire { Ability = "valour", AbilityMin = hero.Valour + 1 }));
        Assert.Equal("ability", world.RequireObstacle(hero, new LifeRequire { Ability = "valour", AbilityMax = hero.Valour - 1 }));
        Assert.Equal("development", world.RequireObstacle(hero, new LifeRequire { MinDevelopment = world.RealmOf(where).Development + 1 }));
        Assert.Equal("silver", world.RequireObstacle(hero, new LifeRequire { MinSilver = hero.Silver + 1 }));
        Assert.Equal("cache", world.RequireObstacle(hero, new LifeRequire { Cache = true }));
        Assert.Equal("heat", world.RequireObstacle(hero, new LifeRequire { MinHeat = 1 }));
        string wrong = world.RegionData(where).Terrain == Terrain.Desert ? "coast" : "desert";
        Assert.Equal("terrain", world.RequireObstacle(hero, new LifeRequire { Terrains = new[] { wrong } }));
        Assert.Equal(world.Regions[where].Owner >= 0 ? "land" : null, world.RequireObstacle(hero, new LifeRequire { Land = "wild" }));
    }

    [Fact]
    public void ACrimeMakesTheWatchRememberAndTheWantedAreCaught()
    {
        (Simulation<CampaignWorld> simulation, Character hero, int sequence) = Hero(34, held: true);
        CampaignWorld world = simulation.World;
        int where = world.LocationOf(hero);
        int holder = world.Regions[where].Owner;
        ActivityDef pickpocket = Content.Value.Activities.First(a => a.Id.Value == "core:activity/pickpocket");
        Assert.True(pickpocket.Crime);
        Do(simulation, hero, pickpocket.Id, ref sequence);
        Assert.True(world.HeatOf(hero.Id) >= 3, "a crime in a held land leaves no mark");

        // A wanted face with an empty purse goes to the lockup and cannot ride away.
        world.LifeOrNew(hero).Heat = 100;
        hero.Silver = 0;
        int treasury = world.Factions[holder].Silver;
        for (int day = 0; day < 40 && !world.IsJailed(hero); day++)
        {
            world.LifeOrNew(hero).Heat = Math.Max(world.HeatOf(hero.Id), 90);
            StepDays(simulation, 1);
        }

        Assert.True(world.IsJailed(hero), "the watch never caught the most wanted face in the land");
        Assert.Contains(world.Events, e => e.Kind == CampaignEventKind.Arrested && e.CharacterA == hero.Id);
        Assert.True(world.HeatOf(hero.Id) < 90, "an arrest should halve the heat");
        Assert.Equal("jailed", world.ActivityObstacle(hero, pickpocket));
        Assert.False(world.MayTravel(hero));
        Assert.True(world.Factions[holder].Silver >= treasury);
        WorldInvariants.Check(world, world.Day);

        // A paid fine keeps the purse-holder out of the cells.
        (Simulation<CampaignWorld> rich, Character wealthy, _) = Hero(34, held: true);
        rich.World.LifeOrNew(wealthy).Heat = 100;
        wealthy.Silver = 10000;
        for (int day = 0; day < 40 && !rich.World.Events.Any(e => e.Kind == CampaignEventKind.Arrested); day++)
        {
            rich.World.LifeOrNew(wealthy).Heat = Math.Max(rich.World.HeatOf(wealthy.Id), 90);
            rich.World.ClearEvents();
            StepDays(rich, 1);
        }

        CampaignEvent arrest = rich.World.Events.First(e => e.Kind == CampaignEventKind.Arrested);
        Assert.Equal(0, arrest.Value);
        Assert.True(arrest.Amount >= 180);
        Assert.False(rich.World.IsJailed(wealthy));
    }

    [Fact]
    public void TheRoadCaveCanOnlyBeDrawnWhenTheWaterIsLow()
    {
        var (simulation, hero, _) = Hero(31);
        CampaignWorld world = simulation.World;
        int shore = Enumerable.Range(0, world.RegionCount)
            .First(region => !world.IsSea(region) && world.RegionData(region).Terrain == Terrain.Coast);
        hero.Region = shore;
        int cave = Index(world.EncounterList, "core:encounter/ebb_tide_cave");

        Assert.True(world.IsHighTide(world.Tick));
        for (int draw = 0; draw < 100; draw++)
        {
            world.DrawEncounter(hero, "road", shore);
            Assert.NotEqual(cave, world.EncounterOf(hero.Id)?.Def ?? -1);
        }

        int firstEbb = world.NextLowTideChange(world.Tick);
        while (world.Tick < firstEbb)
        {
            simulation.Advance();
        }

        Assert.True(world.IsLowTide(world.Tick));
        for (int draw = 0; draw < 100 && world.EncounterOf(hero.Id)?.Def != cave; draw++)
        {
            world.DrawEncounter(hero, "road", shore);
        }

        ActiveEncounter encounter = Assert.IsType<ActiveEncounter>(world.EncounterOf(hero.Id));
        Assert.Equal(cave, encounter.Def);
        EncounterOption enter = world.SceneOf(encounter).Options[0];
        Assert.Null(world.AnswerObstacle(hero, enter));

        int afterEbb = world.NextLowTideChange(world.Tick);
        while (world.Tick < afterEbb)
        {
            simulation.Advance();
        }

        Assert.Equal("encounter-tide", world.AnswerObstacle(hero, enter));
        world.Answer(hero, 0);
        Assert.Same(encounter, world.EncounterOf(hero.Id));
        world.Answer(hero, 1);
        Assert.Null(world.EncounterOf(hero.Id));
        Assert.Equal(LifeNoteKind.Encounter, world.LifeNotes[^1].Kind);
    }

    [Fact]
    public void AnEncounterRunsSceneBySceneAndEndsWhereAnAnswerLeadsNowhere()
    {
        (Simulation<CampaignWorld> simulation, Character hero, int sequence) = Hero(35);
        CampaignWorld world = simulation.World;
        int brawler = Index(world.EncounterList, "core:encounter/drunk_brawler");
        int where = world.LocationOf(hero);
        world.OpenEncounter(hero, brawler, where, -1);
        ActiveEncounter active = world.EncounterOf(hero.Id)!;
        Assert.Equal("start", world.SceneOf(active).Id);
        Assert.Equal("encounter", world.ActivityObstacle(hero, world.ActivityList[0]));

        // The paid answer needs the silver; without it nothing happens.
        int pay = world.SceneOf(active).Options.ToList().FindIndex(o => o.Cost > 0);
        int cost = world.SceneOf(active).Options[pay].Cost;
        hero.Silver = cost - 1;
        Assert.Equal("silver", world.AnswerObstacle(hero, world.SceneOf(active).Options[pay]));
        Answer(simulation, hero, pay, ref sequence);
        Assert.Same(active, world.EncounterOf(hero.Id));

        hero.Silver = cost + 10;
        Answer(simulation, hero, pay, ref sequence);
        Assert.Null(world.EncounterOf(hero.Id));
        Assert.Equal(10, hero.Silver);
        Assert.Equal(LifeNoteKind.Encounter, world.LifeNotes[^1].Kind);

        // A scene that leads on: the fight answer either ends it or goes to the beaten scene.
        for (int tries = 0; tries < 30; tries++)
        {
            world.OpenEncounter(hero, brawler, where, -1);
            hero.Set(Ability.Valour, 1);
            Answer(simulation, hero, 0, ref sequence);
            if (world.EncounterOf(hero.Id) is { } next)
            {
                Assert.Equal("beaten", world.SceneOf(next).Id);
                return;
            }
        }

        Assert.Fail("a hero of valour 1 never lost a tavern brawl");
    }

    [Fact]
    public void AStorytellerTeachesTheHeroTheFolktaleTheyAskForAndItKeepsThroughSaveAndLoad()
    {
        (Simulation<CampaignWorld> simulation, Character hero, int sequence) = Hero(36);
        CampaignWorld world = simulation.World;
        int teller = Index(world.EncounterList, "core:encounter/folk_teller_tavern");
        int lore = world.LoreIndex(ContentId.Parse("core:lore/tiger_persimmon"));
        Assert.Equal(LoreCategory.Folktale, world.LoreDefs[lore].Category);
        Assert.False(world.KnowsLore(lore, -1, hero.Id));

        world.OpenEncounter(hero, teller, world.LocationOf(hero), -1);
        ActiveEncounter active = world.EncounterOf(hero.Id)!;
        int ask = world.SceneOf(active).Options.ToList().FindIndex(o => o.Effects.Any(e => e.Kind == LifeEffectKind.Lore && e.Lore!.Value.Value == "core:lore/tiger_persimmon"));
        Answer(simulation, hero, ask, ref sequence);
        Assert.Null(world.EncounterOf(hero.Id));
        Assert.True(world.KnowsLore(lore, -1, hero.Id));
        Assert.Contains(world.Events, e => e.Kind == CampaignEventKind.LoreFound && e.Value == lore);

        var writer = new SimWriter();
        world.Save(writer);
        CampaignWorld restored = CampaignWorld.Create(CampaignSetup.BorderWar(Content.Value, 36, Hanmoe, Cheonwon));
        restored.Load(new SimReader(writer.WrittenMemory));
        Assert.Equal(Hash(world), Hash(restored));
        Assert.True(restored.KnowsLore(lore, -1, hero.Id));
    }

    [Fact]
    public void AnUnansweredEncounterIsLetGoAfterItsDays()
    {
        (Simulation<CampaignWorld> simulation, Character hero, _) = Hero(36);
        CampaignWorld world = simulation.World;
        world.OpenEncounter(hero, 0, world.LocationOf(hero), -1);
        Assert.NotNull(world.EncounterOf(hero.Id));
        StepDays(simulation, CampaignWorld.EncounterDays + 2);
        Assert.True(world.EncounterOf(hero.Id) is null || world.EncounterOf(hero.Id)!.ExpiresDay >= world.Day - 1);
    }

    [Fact]
    public void AGiftWarmsBothAndCannotBeRepeatedAtOnce()
    {
        (Simulation<CampaignWorld> simulation, Character hero, int sequence) = Hero(37);
        CampaignWorld world = simulation.World;
        Character other = Bystander(world, hero);
        InteractionDef gift = Content.Value.Interactions.First(i => i.Id.Value == "core:interaction/gift_small");
        int mine = hero.RelationWith(other.Id);
        int theirs = other.RelationWith(hero.Id);
        int purse = other.Silver;
        int silver = hero.Silver;
        Assert.Null(world.InteractionObstacle(hero, other, gift));
        Interact(simulation, hero, other, gift.Id, ref sequence);
        Assert.Equal(silver - gift.Cost, hero.Silver);
        Assert.Equal(purse + 20, other.Silver);
        Assert.InRange(hero.RelationWith(other.Id) - mine, 8, 14);
        Assert.Equal(hero.RelationWith(other.Id) - mine, other.RelationWith(hero.Id) - theirs);
        Wait(simulation, hero);
        Assert.Equal("cooldown", world.InteractionObstacle(hero, other, gift));

        // Someone elsewhere cannot be spoken to.
        other.Region = world.LinksOf(world.LocationOf(hero))[0];
        InteractionDef chat = Content.Value.Interactions.First(i => i.Id.Value == "core:interaction/chat");
        Assert.Equal("target", world.InteractionObstacle(hero, other, chat));
        Assert.Equal("target", world.InteractionObstacle(hero, hero, chat));
    }

    [Fact]
    public void ATravellerCannotReceiveATownGiftAtTheirDepartureRegion()
    {
        (Simulation<CampaignWorld> simulation, Character hero, int sequence) = Hero(37);
        CampaignWorld world = simulation.World;
        Character other = Bystander(world, hero);
        InteractionDef gift = Content.Value.Interactions.First(i => i.Id.Value == "core:interaction/gift_small");
        int origin = world.LocationOf(hero);
        Assert.Null(world.InteractionObstacle(hero, other, gift));

        other.TravelTo = world.LinksOf(origin)[0];
        other.ArriveTick = world.Tick + CampaignWorld.TicksPerDay;
        Assert.Equal(origin, world.LocationOf(other));
        Assert.Equal("target", world.InteractionObstacle(hero, other, gift));
        int silver = hero.Silver;
        int relation = hero.RelationWith(other.Id);
        Interact(simulation, hero, other, gift.Id, ref sequence);
        Assert.Equal(silver, hero.Silver);
        Assert.Equal(relation, hero.RelationWith(other.Id));
        Assert.False(world.IsBusy(hero));

        // Returning to the departure town restores the ordinary interaction.
        other.TravelTo = -1;
        other.ArriveTick = -1;
        Assert.Null(world.InteractionObstacle(hero, other, gift));
        Interact(simulation, hero, other, gift.Id, ref sequence);
        Assert.Equal(silver - gift.Cost, hero.Silver);
    }

    [Fact]
    public void ADuelPassesRenownAndADuelToTheDeathTakesALife()
    {
        (Simulation<CampaignWorld> simulation, Character hero, int sequence) = Hero(38);
        CampaignWorld world = simulation.World;
        Character rival = Bystander(world, hero);
        hero.Set(Ability.Valour, 100);
        rival.Set(Ability.Valour, 1);
        rival.Fame = 100;
        hero.Fame = 10;
        InteractionDef duel = Content.Value.Interactions.First(i => i.Special == InteractionSpecial.Duel);
        Assert.Null(world.InteractionObstacle(hero, rival, duel));
        Interact(simulation, hero, rival, duel.Id, ref sequence);
        Assert.True(hero.Fame >= 10 + 10, $"the winner took only {hero.Fame - 10} renown");
        Assert.True(rival.Fame <= 90);

        InteractionDef death = Content.Value.Interactions.First(i => i.Special == InteractionSpecial.DeathDuel);
        Wait(simulation, hero);
        Assert.Equal("relation", world.InteractionObstacle(hero, rival, death));
        rival.ChangeRelation(hero.Id, -200);
        Character? child = world.People.FirstOrDefault(p => p.IsAlive && (p.Father == rival.Id || p.Mother == rival.Id));
        Interact(simulation, hero, rival, death.Id, ref sequence);
        Assert.False(rival.IsAlive);
        Assert.True(hero.IsAlive);
        if (child is not null)
        {
            Assert.True(child.RelationWith(hero.Id) <= -50);
        }

        WorldInvariants.Check(world, world.Day);
    }

    [Fact]
    public void TeachingRaisesTheAbilityTheTeacherIsMostAheadIn()
    {
        (Simulation<CampaignWorld> simulation, Character hero, int sequence) = Hero(39);
        CampaignWorld world = simulation.World;
        Character master = Bystander(world, hero);
        for (int a = 0; a < Character.AbilityCount; a++)
        {
            hero.Set((Ability)a, 40);
            master.Set((Ability)a, 45);
        }

        InteractionDef teach = Content.Value.Interactions.First(i => i.Special == InteractionSpecial.Teach);
        master.ChangeRelation(hero.Id, 100);
        Assert.Equal("teach", world.InteractionObstacle(hero, master, teach));
        master.Set(Ability.Command, 80);
        Assert.Equal((int)Ability.Command, world.TeachableAbility(hero, master));
        hero.Set(Ability.Charm, 100);
        Interact(simulation, hero, master, teach.Id, ref sequence);
        Assert.InRange(hero.Command, 40, 42);
        Assert.Equal(40, hero.Valour);
    }

    [Fact]
    public void GamesOfChancePayWhatTheySay()
    {
        (Simulation<CampaignWorld> simulation, Character hero, int sequence) = Hero(40);
        CampaignWorld world = simulation.World;
        int where = world.LocationOf(hero);
        world.RealmOf(where).Development = Math.Max(2, world.RealmOf(where).Development);
        int wins = 0;
        int losses = 0;
        for (int game = 0; game < 40; game++)
        {
            hero.Silver = 100;
            Assert.Null(world.GambleObstacle(hero, 20));
            simulation.Submit(new GambleCommand { Tick = world.Tick, PlayerId = CampaignWorld.HeroPlayerId(hero.Id), Sequence = sequence++, Game = (GambleGame)(game % 3), Stake = 20, Pick = game % 2 });
            simulation.Step();
            LifeNote note = world.LifeNotes[^1];
            Assert.Equal(LifeNoteKind.Gamble, note.Kind);
            Assert.Equal(note.Success ? 18 : -20, hero.Silver - 100);
            int mine = note.Detail / 256;
            int house = note.Detail % 256;
            switch ((GambleGame)note.Def)
            {
                case GambleGame.OddEven:
                    Assert.Equal((mine + house) % 2 == note.Option, note.Success);
                    break;
                case GambleGame.HighLow:
                    Assert.Equal(mine + house != 7 && (mine + house > 7) == (note.Option == 1), note.Success);
                    break;
                default:
                    Assert.Equal(mine > house, note.Success);
                    break;
            }

            wins += note.Success ? 1 : 0;
            losses += note.Success ? 0 : 1;
            Wait(simulation, hero);
        }

        Assert.True(wins > 0 && losses > 0, $"{wins} wins and {losses} losses in forty games");
        Assert.Equal("stake", world.GambleObstacle(hero, hero.Silver + 1));
        Assert.Equal("stake", world.GambleObstacle(hero, world.StakeLimit(hero) + 1));

        // A cheat that is caught loses the stake and is remembered.
        world.LifeOrNew(hero).Heat = 0;
        bool caught = false;
        for (int game = 0; game < 60 && !caught; game++)
        {
            hero.Silver = 100;
            world.Play(hero, GambleGame.Cards, 10, 0, cheat: true);
            caught = world.LifeNotes[^1].Detail2 == 2;
            Assert.Equal(caught ? 90 : 109, hero.Silver);
        }

        Assert.True(caught, "sixty cheats and none caught");
        Assert.True(world.HeatOf(hero.Id) >= 15);
    }

    [Fact]
    public void AVenturePaysItsOwnerEveryDayAndPassesToTheHeir()
    {
        (Simulation<CampaignWorld> simulation, Character hero, int sequence) = Hero(41);
        CampaignWorld world = simulation.World;
        int where = world.LocationOf(hero);
        world.RealmOf(where).Development = Math.Max(3, world.RealmOf(where).Development);
        VentureDef inn = Content.Value.Ventures.First(v => v.Id.Value == "core:venture/inn");
        hero.Silver = 1000;
        Assert.Null(world.FoundObstacle(hero, inn));
        simulation.Submit(new FoundVentureCommand { Tick = world.Tick, PlayerId = CampaignWorld.HeroPlayerId(hero.Id), Sequence = sequence++, Venture = inn.Id });
        simulation.Step();
        Venture venture = Assert.Single(world.VenturesOf(hero.Id));
        Assert.Equal(1000 - inn.Cost, hero.Silver);
        Assert.Equal(where, venture.Region);
        Wait(simulation, hero);
        Assert.Equal("owned", world.FoundObstacle(hero, inn));

        int income = world.VentureIncome(venture);
        Assert.True(income >= inn.Income);
        StepDays(simulation, 3);
        Assert.True(venture.Earned >= income * 2, $"earned {venture.Earned} in three days at {income} a day");

        // Raised a level, it pays double its base.
        int raise = world.RaiseCost(venture);
        Assert.Equal(inn.Cost * 2, raise);
        hero.Silver = raise;
        simulation.Submit(new RaiseVentureCommand { Tick = world.Tick, PlayerId = CampaignWorld.HeroPlayerId(hero.Id), Sequence = sequence++, VentureId = venture.Id });
        simulation.Step();
        Assert.Equal(2, venture.Level);
        Assert.True(world.VentureIncome(venture) >= income + inn.Income);

        // The owner dies: a spouse takes it.
        Character spouse = Bystander(world, hero);
        hero.Spouse = spouse.Id;
        spouse.Spouse = hero.Id;
        world.Die(hero, world.Day, CampaignEventKind.CharacterDied, -1);
        Assert.Equal(spouse.Id, venture.Owner);
        WorldInvariants.Check(world, world.Day);

        // Nobody to take it: it closes.
        world.Die(spouse, world.Day, CampaignEventKind.CharacterDied, -1);
        Assert.DoesNotContain(venture, world.Ventures);
    }

    [Fact]
    public void SellingAVentureReturnsHalfOfWhatItCost()
    {
        (Simulation<CampaignWorld> simulation, Character hero, int sequence) = Hero(42);
        CampaignWorld world = simulation.World;
        VentureDef boats = Content.Value.Ventures.First(v => v.Requires.Port == false && v.Requires.Skill is null && v.Requires.MinFame == 0
            && v.Requires.Terrains.Count == 0 && v.Requires.Land is null);
        world.RealmOf(world.LocationOf(hero)).Development = 5;
        hero.Silver = boats.Cost;
        Venture venture = world.Found(hero, boats);
        Assert.Equal(0, hero.Silver);
        Wait(simulation, hero);
        simulation.Submit(new SellVentureCommand { Tick = world.Tick, PlayerId = CampaignWorld.HeroPlayerId(hero.Id), Sequence = sequence++, VentureId = venture.Id });
        simulation.Step();
        Assert.Equal(boats.Cost / 2, hero.Silver);
        Assert.Empty(world.VenturesOf(hero.Id));
    }

    [Fact]
    public void RumoursTellTheTruthAndACacheCanBeDugUp()
    {
        (Simulation<CampaignWorld> simulation, Character hero, int sequence) = Hero(43);
        CampaignWorld world = simulation.World;
        ActivityDef listen = Content.Value.Activities.First(a => a.Id.Value == "core:activity/bounty_board");
        var kinds = new HashSet<RumorKind>();
        for (int i = 0; i < 30; i++)
        {
            int at = world.Tick;
            Do(simulation, hero, listen.Id, ref sequence);
            foreach (LifeNote note in world.LifeNotes.Where(n => n.Kind == LifeNoteKind.Rumor && n.Person == hero.Id && n.Tick == at))
            {
                var kind = (RumorKind)note.Def;
                kinds.Add(kind);
                switch (kind)
                {
                    case RumorKind.Outlaws:
                        Army band = world.ArmyById(note.Detail)!;
                        Assert.True(band.Outlaw);
                        Assert.Equal(world.RegionOf(band), note.Region);
                        break;
                    case RumorKind.Talent:
                        Assert.Equal(CharacterPost.Drifter, world.CharacterById(note.Other)!.Post);
                        break;
                    case RumorKind.Cache:
                        Assert.Equal(note.Region, world.LifeOf(hero.Id)!.CacheRegion);
                        break;
                }
            }

            Wait(simulation, hero);
            for (int n = 0; n < 6 && world.EncounterOf(hero.Id) is { } active; n++)
            {
                Answer(simulation, hero, world.SceneOf(active).Options.Count - 1, ref sequence);
            }
        }

        Assert.True(kinds.Count >= 2, $"thirty rumours of only {string.Join(",", kinds)}");

        // Standing on the cache, the dig is open and takes the cache either way.
        ActivityDef dig = Content.Value.Activities.First(a => a.Requires.Cache);
        LifeRecord record = world.LifeOrNew(hero);
        record.CacheRegion = world.LocationOf(hero);
        Assert.Null(world.ActivityObstacle(hero, dig));
        world.PerformActivity(hero, dig);
        Assert.Equal(-1, record.CacheRegion);
    }

    [Fact]
    public void TheTownLifeSurvivesSaveLoadAndHashing()
    {
        (Simulation<CampaignWorld> simulation, Character hero, int sequence) = Hero(44);
        CampaignWorld world = simulation.World;
        world.RealmOf(world.LocationOf(hero)).Development = 5;
        hero.Silver = 2000;
        world.Found(hero, Content.Value.Ventures.First(v => v.Id.Value == "core:venture/inn")).Members = 3;
        world.LifeOrNew(hero).Heat = 12;
        world.LifeOrNew(hero).CacheRegion = 2;
        world.OpenEncounter(hero, 1, world.LocationOf(hero), -1);
        world.EncounterOf(hero.Id)!.Venture = world.Ventures[0].Id;
        Character other = Bystander(world, hero);
        world.LifeOrNew(hero).Asked.Add(new LifeAsked(other.Id, 3, world.Day));
        world.TakeUpCalling(hero, Content.Value.Callings.First());
        world.AddRepute(hero, world.LocationOf(hero), 33);
        world.AddRepute(hero, (world.LocationOf(hero) + 1) % world.RegionCount, -12);
        world.BreakOut(world.LocationOf(hero), 0);
        StepDays(simulation, 2);

        var writer = new SimWriter();
        world.Save(writer);
        CampaignWorld restored = CampaignWorld.Create(CampaignSetup.BorderWar(Content.Value, 44, Hanmoe, Cheonwon));
        restored.Load(new SimReader(writer.WrittenMemory));
        Assert.Equal(Hash(world), Hash(restored));
        Assert.Equal(world.Ventures.Count, restored.Ventures.Count);
        Assert.Equal(world.HeatOf(hero.Id), restored.HeatOf(hero.Id));
        Assert.Equal(world.CallingOf(hero.Id), restored.CallingOf(hero.Id));
        Assert.Equal(world.LifeOf(hero.Id)!.Repute, restored.LifeOf(hero.Id)!.Repute);
        Assert.NotEmpty(world.Hardships);
        Assert.Equal(world.Hardships, restored.Hardships);

        // A change to the town life changes the hash.
        restored.LifeOrNew(restored.CharacterById(hero.Id)!).Heat++;
        Assert.NotEqual(Hash(world), Hash(restored));
    }

    [Fact]
    public void ACallingGivesItsFirstTitleAndPaysItsWageEveryDay()
    {
        (Simulation<CampaignWorld> simulation, Character hero, int sequence) = Hero(51);
        CampaignWorld world = simulation.World;
        CallingDef smith = Content.Value.Callings.First(c => c.Id.Value == "core:calling/smith");
        Assert.Equal((-1, 0), world.CallingOf(hero.Id));
        simulation.Submit(new TakeCallingCommand { Tick = world.Tick, PlayerId = CampaignWorld.HeroPlayerId(hero.Id), Sequence = sequence++, Calling = smith.Id });
        simulation.Step();
        Assert.Equal(0, world.CallingOf(hero.Id).Rank);
        Assert.Same(smith, world.CallingList[world.CallingOf(hero.Id).Calling]);
        Assert.Equal("same", world.TakeCallingObstacle(hero, smith));
        Assert.Equal(LifeNoteKind.Calling, world.LifeNotes[^1].Kind);

        // The wage comes with each new day: against the same world without the calling, the hero is richer by it.
        (Simulation<CampaignWorld> twin, Character twinHero, _) = Hero(51);
        twin.Step();
        int day = world.Day;
        while (world.Day < day + 2)
        {
            simulation.Step();
            twin.Step();
        }

        Assert.Equal(twin.World.Tick, world.Tick);
        Assert.Equal(twinHero.Silver + 2 * smith.Ranks[0].Wage, hero.Silver);

        // The calling's checks go better than a stranger's to the craft.
        var check = new LifeCheck { Ability = "valour", Skill = smith.Skill, Difficulty = 60 };
        int chance = world.CheckChance(hero, check);
        simulation.Submit(new LeaveCallingCommand { Tick = world.Tick, PlayerId = CampaignWorld.HeroPlayerId(hero.Id), Sequence = sequence++ });
        simulation.Step();
        Assert.Equal(-1, world.CallingOf(hero.Id).Calling);
        Assert.True(world.CheckChance(hero, check) < chance || chance == 95);
    }

    [Fact]
    public void ATestOfTheCallingNeedsTheSkillAndRaisesTheRankOrMakesOneWait()
    {
        (Simulation<CampaignWorld> simulation, Character hero, _) = Hero(52);
        CampaignWorld world = simulation.World;
        CallingDef smith = Content.Value.Callings.First(c => c.Id.Value == "core:calling/smith");
        world.TakeUpCalling(hero, smith);
        Wait(simulation, hero);
        Assert.Equal("skill", world.ExamObstacle(hero));
        int skill = world.SkillIndex(smith.Skill);
        world.LifeOrNew(hero).Practice[skill] = LifeRecord.LevelPractice[smith.Ranks[1].SkillLevel];
        Assert.Null(world.ExamObstacle(hero));

        // Sit the test until it is passed, waiting out the days after each failure.
        hero.Silver = 1000;
        for (int tries = 0; tries < 30 && world.CallingOf(hero.Id).Rank == 0; tries++)
        {
            int fame = hero.Fame;
            int silver = hero.Silver;
            bool passed = world.SitExam(hero);
            Assert.Equal(silver - smith.Ranks[1].Fee, hero.Silver);
            if (passed)
            {
                Assert.Equal(fame + smith.Ranks[1].Fame, hero.Fame);
                break;
            }

            Wait(simulation, hero);
            Assert.Equal("cooldown", world.ExamObstacle(hero));
            StepDays(simulation, CampaignWorld.ExamCooldownDays);
            Wait(simulation, hero);
        }

        Assert.Equal(1, world.CallingOf(hero.Id).Rank);

        // The work of the rank opens; the test for the next waits on more skill.
        Wait(simulation, hero);
        ActivityDef spear = Content.Value.Activities.First(a => a.Id.Value == "core:activity/forge_spear");
        Assert.Null(world.ActivityObstacle(hero, spear));
        Assert.Equal("skill", world.ExamObstacle(hero));
    }

    [Fact]
    public void WorkOfACallingWaitsForTheCallingAndItsRank()
    {
        (Simulation<CampaignWorld> simulation, Character hero, _) = Hero(53);
        CampaignWorld world = simulation.World;
        ActivityDef sword = Content.Value.Activities.First(a => a.Id.Value == "core:activity/forge_sword");
        ActivityDef spear = Content.Value.Activities.First(a => a.Id.Value == "core:activity/forge_spear");
        Assert.Equal("calling", world.ActivityObstacle(hero, sword));
        world.TakeUpCalling(hero, Content.Value.Callings.First(c => c.Id.Value == "core:calling/smith"));
        Wait(simulation, hero);
        Assert.Null(world.ActivityObstacle(hero, sword));
        Assert.Equal("calling", world.ActivityObstacle(hero, spear));
        world.LifeOrNew(hero).CallingRank = 1;
        Assert.Null(world.ActivityObstacle(hero, spear));
    }

    [Fact]
    public void KindDeedsRaiseATownsGoodNameAndCrimesThereSullyIt()
    {
        (Simulation<CampaignWorld> simulation, Character hero, int sequence) = Hero(61, held: true);
        CampaignWorld world = simulation.World;
        int here = world.LocationOf(hero);
        Assert.Equal(0, world.ReputeIn(hero.Id, here));
        Do(simulation, hero, ContentId.Parse("core:activity/donate"), ref sequence);
        int kind = world.ReputeIn(hero.Id, here);
        Assert.True(kind > 0, "a gift to the temple did not raise the good name");

        // Notoriety earned in the town costs half of it (rounded up) of its good name, and only there.
        world.AddHeat(hero, 9);
        Assert.Equal(kind - 5, world.ReputeIn(hero.Id, here));
        Assert.Equal(0, world.ReputeIn(hero.Id, (here + 1) % world.RegionCount));

        // A name of nought is forgotten, and a name never passes the bounds.
        world.AddRepute(hero, here, -world.ReputeIn(hero.Id, here));
        Assert.False(world.LifeOf(hero.Id)!.Repute.ContainsKey(here));
        world.AddRepute(hero, here, 500);
        Assert.Equal(CampaignWorld.MaxRepute, world.ReputeIn(hero.Id, here));
    }

    [Fact]
    public void AGoodNameEasesChecksAndOpensItsOwnDoors()
    {
        (Simulation<CampaignWorld> simulation, Character hero, _) = Hero(62);
        CampaignWorld world = simulation.World;
        int here = world.LocationOf(hero);
        var check = new LifeCheck { Ability = "charm", Difficulty = 60 };
        int plain = world.CheckChance(hero, check);
        ActivityDef rite = Content.Value.Activities.First(a => a.Id.Value == "core:activity/lead_village_rite");
        ActivityDef apology = Content.Value.Activities.First(a => a.Id.Value == "core:activity/public_apology");
        Assert.Equal("repute", world.RequireObstacle(hero, rite.Requires));
        Assert.Equal("repute", world.RequireObstacle(hero, apology.Requires));

        world.AddRepute(hero, here, 50);
        Assert.True(world.CheckChance(hero, check) > plain || plain == 95);
        Assert.Null(world.RequireObstacle(hero, rite.Requires));
        world.AddRepute(hero, here, -100);
        Assert.True(world.CheckChance(hero, check) < plain || plain == 5);
        Assert.Null(world.RequireObstacle(hero, apology.Requires));
        Assert.Equal("repute", world.RequireObstacle(hero, rite.Requires));
    }

    [Fact]
    public void GoodAndBadNamesFadeOnlyBeyondTheHold()
    {
        (Simulation<CampaignWorld> simulation, Character hero, _) = Hero(63);
        CampaignWorld world = simulation.World;
        int here = world.LocationOf(hero);
        int there = (here + 1) % world.RegionCount;
        world.AddRepute(hero, here, CampaignWorld.ReputeHold + 3);
        world.AddRepute(hero, there, -CampaignWorld.ReputeHold);
        StepDays(simulation, CampaignWorld.ReputeFadeDays * 5);
        Assert.Equal(CampaignWorld.ReputeHold, world.ReputeIn(hero.Id, here));
        Assert.Equal(-CampaignWorld.ReputeHold, world.ReputeIn(hero.Id, there));
    }

    [Fact]
    public void ABusinessMeetsHappeningsOfItsKindEveryFewDays()
    {
        (Simulation<CampaignWorld> simulation, Character hero, _) = Hero(64);
        CampaignWorld world = simulation.World;
        hero.Silver = 2000;
        VentureDef school = Content.Value.Ventures.First(v => v.Id.Value == "core:venture/martial_school");
        Venture venture = world.Found(hero, school);
        int opened = 0;
        for (int day = 0; day < CampaignWorld.VentureHappeningDays * 3; day++)
        {
            StepDays(simulation, 1);
            if (world.EncounterOf(hero.Id) is { } active)
            {
                EncounterDef def = world.EncounterList[active.Def];
                Assert.Equal(venture.Id, active.Venture);
                Assert.Contains(CampaignWorld.VentureVenue, def.Venues);
                Assert.True(def.Requires.Venture is null || def.Requires.Venture == school.Id, $"{def.Id} is not a happening of a martial school");
                world.Answer(hero, world.SceneOf(active).Options.Count - 1);
                while (world.EncounterOf(hero.Id) is { } still)
                {
                    world.Answer(hero, world.SceneOf(still).Options.Count - 1);
                }

                opened++;
            }
        }

        Assert.InRange(opened, 2, 3);
    }

    [Fact]
    public void AnswersToAHappeningShapeThatVeryBusiness()
    {
        (Simulation<CampaignWorld> simulation, Character hero, _) = Hero(65);
        CampaignWorld world = simulation.World;
        hero.Silver = 2000;
        ActivityDef open = Content.Value.Activities.First(a => a.Id.Value == "core:activity/dojo_open_bout");
        Assert.Equal("business", world.RequireObstacle(hero, open.Requires));
        Venture venture = world.Found(hero, Content.Value.Ventures.First(v => v.Id.Value == "core:venture/martial_school"));
        Assert.Null(world.RequireObstacle(hero, open.Requires));
        venture.Members = 3;

        // Standing by brawling pupils keeps two more of them and costs the town's good name.
        int grudge = world.EncounterList.ToList().FindIndex(e => e.Id.Value == "core:encounter/dojo_grudge");
        world.OpenEncounter(hero, grudge, venture.Region, -1);
        world.EncounterOf(hero.Id)!.Venture = venture.Id;
        Assert.Same(venture, world.VentureInQuestion(hero));
        world.Answer(hero, 1);
        Assert.Equal(5, venture.Members);
        Assert.True(world.ReputeIn(hero.Id, venture.Region) < 0);

        // Punishing them sends two away; a business never falls below no hands or level one.
        world.OpenEncounter(hero, grudge, venture.Region, -1);
        world.EncounterOf(hero.Id)!.Venture = venture.Id;
        world.Answer(hero, 0);
        Assert.Equal(3, venture.Members);
        Assert.Equal(1, venture.Level);
    }

    [Fact]
    public void TownsfolkTakeUpCallingsAndTheirTownsHearOfIt()
    {
        (Simulation<CampaignWorld> simulation, Character hero, _) = Hero(66);
        CampaignWorld world = simulation.World;
        StepDays(simulation, CampaignWorld.FolkLifeDays * 3);
        List<Character> working = world.People.Where(p => p.Id != hero.Id && world.CallingOf(p.Id).Calling >= 0).ToList();
        Assert.NotEmpty(working);
        Assert.All(working, p => Assert.False(world.IsHero(p.Id)));
        Character one = working[0];
        // The town where they took it up (drifters move on) heard of it; the hero's own log did not.
        Assert.Contains(Enumerable.Range(0, world.RegionCount), r => world.TownNewsOf(r).Any(n => n.Person == one.Id && n.Kind == LifeNoteKind.Calling));
        Assert.DoesNotContain(world.LifeNotes, n => n.Person == one.Id);

        // A townsperson with silver put by and some years at a craft opens a business of it.
        CallingDef smith = Content.Value.Callings.First(c => c.Id.Value == "core:calling/smith");
        Character folk = world.People.First(p => p.IsAlive && p.Id != hero.Id && p.Post == CharacterPost.Drifter && p.Army < 0
            && p.IsAdultAt(world.Day, world.DaysPerYear) && !world.IsBusy(p) && world.EncounterOf(p.Id) is null
            && p.TravelTo < 0 && world.VenturesOf(p.Id).Count == 0 && world.RealmOf(world.LocationOf(p)).Development >= 0);
        world.TakeUpCalling(folk, smith);
        world.RealmOf(world.LocationOf(folk)).Development = 5;
        folk.Silver = 5000;
        folk.Fame = 0;
        Wait(simulation, folk);
        for (int i = 0; i < 20 && world.VenturesOf(folk.Id).Count == 0; i++)
        {
            world.LifeOrNew(folk).BusyUntil = -1;
            world.FolkStep(folk);
        }

        Assert.Single(world.VenturesOf(folk.Id));
        Assert.Equal(smith.Skill, world.VentureList[world.VenturesOf(folk.Id)[0].Def].Skill);
    }

    [Fact]
    public void AFamineStarvesTheLandThinsItsLeviesUnsettlesItAndRaisesItsPrices()
    {
        (Simulation<CampaignWorld> simulation, Character hero, _) = Hero(71, held: true);
        CampaignWorld world = simulation.World;
        int where = world.LocationOf(hero);
        int famine = HardshipIndex(world, "core:hardship/famine");
        int inn = world.InnPrice(where);
        int order = world.OrderBreakdownOf(where).Total;
        world.BreakOut(where, famine);
        Assert.True(world.SuffersHardship(where, world.HardshipList[famine].Id));
        Assert.Equal(world.HardshipList[famine].Food, world.HardshipFood(where));
        Assert.Equal(world.HardshipList[famine].Recruits, world.HardshipRecruits(where));
        Assert.Equal(world.HardshipList[famine].Order, world.OrderBreakdownOf(where).Hardship);
        Assert.Equal(order + world.HardshipList[famine].Order, world.OrderBreakdownOf(where).Total);
        Assert.True(world.InnPrice(where) > inn);
        Assert.Contains(world.TownNewsOf(where), n => n.Kind == LifeNoteKind.Hardship && n.Success && n.Def == famine);

        // The land regrows less food under it than a twin world spared it.
        var spared = new Simulation<CampaignWorld>(CampaignWorld.Create(CampaignSetup.BorderWar(Content.Value, 71, Hanmoe, Cheonwon)));
        world.Regions[where].Food = 0;
        spared.World.Regions[where].Food = 0;
        StepDays(simulation, 1);
        StepDays(spared, 1);
        Assert.True(world.Regions[where].Food < spared.World.Regions[where].Food);
    }

    [Fact]
    public void HardTimesEndAndOftenBringOnWhatFollowsThem()
    {
        (Simulation<CampaignWorld> simulation, _, _) = Hero(72);
        CampaignWorld world = simulation.World;
        int drought = HardshipIndex(world, "core:hardship/drought");
        int famine = HardshipIndex(world, "core:hardship/famine");
        var struck = new List<int>();
        for (int r = 0; r < world.RegionCount; r++)
        {
            world.BreakOut(r, drought);
            if (world.Suffers(r, drought))
            {
                struck.Add(r);
                world.Relieve(r, 1000);
            }
        }

        Assert.NotEmpty(struck);
        StepDays(simulation, 1);
        Assert.All(struck, r => Assert.False(world.Suffers(r, drought)));
        Assert.All(struck, r => Assert.Contains(world.TownNewsOf(r), n => n.Kind == LifeNoteKind.Hardship && !n.Success && n.Def == drought));
        Assert.Contains(struck, r => world.Suffers(r, famine));
        Assert.Contains(struck, r => !world.Suffers(r, famine));
    }

    [Fact]
    public void ReliefWorkIsOpenOnlyInStrickenTownsAndShortensTheHardTime()
    {
        (Simulation<CampaignWorld> simulation, Character hero, int sequence) = Hero(73);
        CampaignWorld world = simulation.World;
        int where = world.LocationOf(hero);
        world.RealmOf(where).Development = 5;
        ActivityDef relief = Content.Value.Activities.First(a => a.Id.Value == "core:activity/give_relief_grain");
        Assert.Equal("hardship", world.RequireObstacle(hero, relief.Requires));
        int famine = HardshipIndex(world, "core:hardship/famine");
        world.BreakOut(where, famine);
        Assert.Null(world.RequireObstacle(hero, relief.Requires));
        int until = world.HardshipsIn(where).First().Until;
        Do(simulation, hero, relief.Id, ref sequence);
        Wait(simulation, hero);
        Assert.True(world.HardshipsIn(where).FirstOrDefault().Until <= until - 3 || !world.Suffers(where, famine));
    }

    [Fact]
    public void APlagueInTheCampDisheartensTheArmiesStandingThere()
    {
        var sick = new Simulation<CampaignWorld>(CampaignWorld.Create(CampaignSetup.BorderWar(Content.Value, 74, Hanmoe, Cheonwon)));
        var well = new Simulation<CampaignWorld>(CampaignWorld.Create(CampaignSetup.BorderWar(Content.Value, 74, Hanmoe, Cheonwon)));
        Army army = sick.World.Armies.First(a => a.IsAlive && a.EdgeTo < 0);
        int plague = HardshipIndex(sick.World, "core:hardship/plague");
        sick.World.BreakOut(army.Node, plague);
        StepDays(sick, 2);
        StepDays(well, 2);
        Assert.True(army.Morale < well.World.Armies.First(a => a.Id == army.Id).Morale);
    }

    [Fact]
    public void ACourtThatOpensItsGranariesShortensTheHardTimeAndSteadiesTheLand()
    {
        var simulation = new Simulation<CampaignWorld>(CampaignWorld.Create(CampaignSetup.BorderWar(Content.Value, 75, Hanmoe, Cheonwon)));
        CampaignWorld world = simulation.World;
        int land = Enumerable.Range(0, world.RegionCount).First(r => world.Regions[r].Owner == 0);
        Assert.Equal("spared", world.ReliefObstacle(0, land));
        world.BreakOut(land, HardshipIndex(world, "core:hardship/famine"));
        Assert.Equal("held", world.ReliefObstacle(1, land));
        world.Factions[0].Silver = 5000;
        int price = world.ReliefPrice(land);
        int until = world.HardshipsIn(land).First().Until;
        world.RealmOf(land).Order = 30;
        simulation.Submit(new ReliefCommand { Tick = world.Tick, PlayerId = 0, Sequence = 0, Region = land });
        simulation.Step();
        Assert.Equal(5000 - price, world.Factions[0].Silver);
        // A town market with the grain to spare for it makes the relief go further.
        Assert.Contains(world.HardshipsIn(land).First().Until, new[] { until - CampaignWorld.ReliefDays, until - CampaignWorld.ReliefDays - CampaignWorld.ReliefGranaryDays });
        Assert.True(world.RealmOf(land).Order >= 30 + CampaignWorld.ReliefOrder - 1);
        Assert.Contains(world.Events, e => e.Kind == CampaignEventKind.ReliefGiven && e.Region == land && e.Amount == price);
    }

    [Fact]
    public void AnAiCourtWithSilverToSpareRelievesItsStrickenLand()
    {
        var simulation = new Simulation<CampaignWorld>(CampaignWorld.Create(CampaignSetup.BorderWar(Content.Value, 76, Hanmoe, Cheonwon)));
        CampaignWorld world = simulation.World;
        int land = Enumerable.Range(0, world.RegionCount).First(r => world.Regions[r].Owner == 0);
        world.BreakOut(land, HardshipIndex(world, "core:hardship/plague"));
        var poor = new List<SimCommand>();
        var rich = new List<SimCommand>();
        // The court sits once a day; think at every tick of a day, poor and then rich.
        for (int i = 0; i < CampaignWorld.TicksPerDay; i++)
        {
            world.Factions[0].Silver = 10;
            poor.AddRange(new CampaignAi(0, 0).Think(world));
            world.Factions[0].Silver = 5000;
            rich.AddRange(new CampaignAi(0, 0).Think(world));
            simulation.Step();
        }

        Assert.Contains(rich, c => c is ReliefCommand relief && relief.Region == land);
        Assert.DoesNotContain(poor, c => c is ReliefCommand);
    }

    [Fact]
    public void TheHoldersMenStandingInARisingTownPutItDownSooner()
    {
        var simulation = new Simulation<CampaignWorld>(CampaignWorld.Create(CampaignSetup.BorderWar(Content.Value, 77, Hanmoe, Cheonwon)));
        CampaignWorld world = simulation.World;
        Army army = world.Armies.First(a => a.IsAlive && a.EdgeTo < 0 && a.Node >= 0 && world.Regions[a.Node].Owner == a.Faction);
        int unrest = HardshipIndex(world, "core:hardship/unrest");
        Assert.True(world.HardshipList[unrest].Suppress > 0);
        world.BreakOut(army.Node, unrest);
        int until = world.HardshipsIn(army.Node).First(h => h.Def == unrest).Until;
        StepDays(simulation, 1);
        Assert.True(!world.Suffers(army.Node, unrest) || world.HardshipsIn(army.Node).First(h => h.Def == unrest).Until <= until - world.HardshipList[unrest].Suppress);
    }

    [Fact]
    public void APlagueTellsHowMuchHeartArmiesLoseThere()
    {
        CampaignWorld world = CampaignWorld.Create(CampaignSetup.BorderWar(Content.Value, 78, Hanmoe, Cheonwon));
        int land = Enumerable.Range(0, world.RegionCount).First(r => !world.IsSea(r));
        Assert.Equal(0, world.HardshipMorale(land));
        int plague = HardshipIndex(world, "core:hardship/plague");
        world.BreakOut(land, plague);
        Assert.Equal(world.HardshipList[plague].Morale, world.HardshipMorale(land));
    }

    [Fact]
    public void AGoodHarvestFillsTheGranariesUntilAHardTimeOverrulesIt()
    {
        CampaignWorld world = CampaignWorld.Create(CampaignSetup.BorderWar(Content.Value, 79, Hanmoe, Cheonwon));
        int land = Enumerable.Range(0, world.RegionCount).First(r => world.Regions[r].Owner == 0);
        int harvest = HardshipIndex(world, "core:hardship/bumper_harvest");
        int famine = HardshipIndex(world, "core:hardship/famine");
        Assert.True(world.HardshipList[harvest].Boon);
        world.BreakOut(land, harvest);
        Assert.True(world.HardshipFood(land) > 100);
        Assert.True(world.HardshipPrices(land) < 100);
        Assert.Equal(0, world.ReliefPrice(land));
        int until = world.HardshipsIn(land).First().Until;
        world.Relieve(land, 5);
        Assert.Equal(until, world.HardshipsIn(land).First().Until);

        world.BreakOut(land, famine);
        Assert.Equal(world.HardshipList[famine].Food, world.HardshipFood(land));
        Assert.Equal(world.HardshipList[famine].Prices, world.HardshipPrices(land));
        Assert.True(world.ReliefPrice(land) > 0);
    }

    [Fact]
    public void AGreatFairDrawsTheDriftersOfTheNeighbourhoodAndAHarvestCheersTheCamp()
    {
        var simulation = new Simulation<CampaignWorld>(CampaignWorld.Create(CampaignSetup.BorderWar(Content.Value, 80, Hanmoe, Cheonwon)));
        CampaignWorld world = simulation.World;
        Army army = world.Armies.First(a => a.IsAlive && a.EdgeTo < 0 && a.Node >= 0);
        int fair = army.Node;
        int fairDef = HardshipIndex(world, "core:hardship/great_fair");
        int harvest = HardshipIndex(world, "core:hardship/bumper_harvest");
        int neighbour = world.LinksOf(fair).First(r => !world.IsSea(r));
        List<Character> drifters = world.People.Where(p => p.IsAlive && p.Post == CharacterPost.Drifter && p.Army < 0 && p.TravelTo < 0 && p.HeldBy < 0).Take(20).ToList();
        foreach (Character drifter in drifters)
        {
            drifter.Region = neighbour;
        }

        army.Morale = Fix64.FromInt(50);
        world.BreakOut(fair, fairDef);
        world.BreakOut(fair, harvest);
        StepDays(simulation, 10);
        Assert.Contains(drifters, d => d.Region == fair);
        Assert.True(world.HardshipMorale(fair) < 0);
    }

    private static int HardshipIndex(CampaignWorld world, string id)
    {
        for (int i = 0; i < world.HardshipList.Count; i++)
        {
            if (world.HardshipList[i].Id.Value == id)
            {
                return i;
            }
        }

        throw new KeyNotFoundException(id);
    }

    [Fact]
    public void SellingWaresPartsWithSpareGoodsOnly()
    {
        (Simulation<CampaignWorld> simulation, Character hero, _) = Hero(54);
        CampaignWorld world = simulation.World;
        ItemDef sword = Content.Value.Items.First(i => i.Id.Value == "core:item/iron_sword");
        Item worn = world.Forge(sword, hero);
        Item spare = world.Forge(sword, hero);
        Assert.True(worn.Equipped);
        Assert.False(spare.Equipped);
        int silver = hero.Silver;
        world.PerformActivity(hero, Content.Value.Activities.First(a => a.Id.Value == "core:activity/sell_wares"));
        Assert.Equal(silver + sword.Value * 50 / 100, hero.Silver);
        Assert.Equal(hero.Id, worn.Owner);
        Assert.Equal(-1, spare.Owner);
        Assert.Equal(1, world.LifeNotes[^1].Detail);
    }

    [Fact]
    public void TwoRunsOfTheSameTownLifeAreTheSame()
    {
        ulong a = Run(45);
        ulong b = Run(45);
        Assert.Equal(a, b);
    }

    [Fact]
    public void WeeksOfTownLifeKeepTheWorldWhole()
    {
        Run(46, days: 40, check: true);
    }

    /// <summary>A hero living in town for some days: an activity, an encounter answer, an interaction and a game whenever free.</summary>
    private static ulong Run(ulong seed, int days = 12, bool check = false)
    {
        (Simulation<CampaignWorld> simulation, Character hero, int sequence) = Hero(seed);
        CampaignWorld world = simulation.World;
        int player = CampaignWorld.HeroPlayerId(hero.Id);
        int step = 0;
        for (int day = 0; day < days && hero.IsAlive; day++)
        {
            for (int t = 0; t < CampaignWorld.TicksPerDay; t += CampaignWorld.TicksPerHour)
            {
                step++;
                if (world.EncounterOf(hero.Id) is { } active)
                {
                    simulation.Submit(new AnswerEncounterCommand { Tick = world.Tick, PlayerId = player, Sequence = sequence++, Option = step % world.SceneOf(active).Options.Count });
                }
                else if (!world.IsBusy(hero) && hero.IsAlive)
                {
                    List<ActivityDef> open = world.ActivitiesFor(hero).Where(a => world.ActivityObstacle(hero, a) is null).ToList();
                    Character? other = world.People.FirstOrDefault(p => p.Id != hero.Id && p.IsAlive && world.LocationOf(p) == world.LocationOf(hero) && p.IsAdultAt(world.Day, world.DaysPerYear));
                    switch (step % 4)
                    {
                        case 0 when other is not null:
                            InteractionDef def = world.InteractionList[step % world.InteractionList.Count];
                            simulation.Submit(new InteractCommand { Tick = world.Tick, PlayerId = player, Sequence = sequence++, Target = other.Id, Interaction = def.Id });
                            break;
                        case 1:
                            simulation.Submit(new GambleCommand { Tick = world.Tick, PlayerId = player, Sequence = sequence++, Game = (GambleGame)(step % 3), Stake = Math.Max(1, Math.Min(10, hero.Silver)), Pick = step % 2, Cheat = step % 7 == 0 });
                            break;
                        default:
                            if (open.Count > 0)
                            {
                                simulation.Submit(new DoActivityCommand { Tick = world.Tick, PlayerId = player, Sequence = sequence++, Activity = open[step % open.Count].Id });
                            }

                            break;
                    }
                }

                for (int h = 0; h < CampaignWorld.TicksPerHour; h++)
                {
                    simulation.Step();
                }
            }

            if (day == 1 && hero.IsAlive && world.CallingList.FirstOrDefault(c => world.TakeCallingObstacle(hero, c) is null) is { } calling)
            {
                simulation.Submit(new TakeCallingCommand { Tick = world.Tick, PlayerId = player, Sequence = sequence++, Calling = calling.Id });
            }

            if (day % 5 == 4 && hero.IsAlive)
            {
                simulation.Submit(new CallingExamCommand { Tick = world.Tick, PlayerId = player, Sequence = sequence++ });
            }

            if (day == 3 && hero.IsAlive)
            {
                VentureDef? venture = world.VentureList.FirstOrDefault(v => world.FoundObstacle(hero, v) is null);
                if (venture is not null)
                {
                    simulation.Submit(new FoundVentureCommand { Tick = world.Tick, PlayerId = player, Sequence = sequence++, Venture = venture.Id });
                }
            }

            if (check)
            {
                WorldInvariants.Check(world, world.Day);
                CheckLife(world);
            }
        }

        return Hash(world);
    }

    /// <summary>What the town life itself promises: heat in range, one scene per person, ventures owned by the living in real regions.</summary>
    private static void CheckLife(CampaignWorld world)
    {
        foreach (Character person in world.People)
        {
            Assert.InRange(world.HeatOf(person.Id), 0, LifeRecord.MaxHeat);
        }

        Assert.Equal(world.ActiveEncounters.Count, world.ActiveEncounters.Select(a => a.Person).Distinct().Count());
        foreach (ActiveEncounter active in world.ActiveEncounters)
        {
            Assert.True(world.CharacterById(active.Person)!.IsAlive);
            Assert.InRange(active.Def, 0, world.EncounterList.Count - 1);
        }

        foreach (Venture venture in world.Ventures)
        {
            Assert.True(world.CharacterById(venture.Owner)!.IsAlive, "a venture owned by the dead");
            Assert.InRange(venture.Region, 0, world.RegionCount - 1);
            Assert.InRange(venture.Level, 1, world.VentureList[venture.Def].MaxLevel);
        }

        foreach (Character person in world.People)
        {
            (int calling, int rank) = world.CallingOf(person.Id);
            Assert.True(calling < 0 || rank < world.CallingList[calling].Ranks.Count, "a rank the calling does not have");
        }
    }

    private static (Simulation<CampaignWorld> Simulation, Character Hero, int Sequence) Hero(ulong seed, bool held = false)
    {
        var simulation = new Simulation<CampaignWorld>(CampaignWorld.Create(CampaignSetup.BorderWar(Content.Value, seed, Hanmoe, Cheonwon)));
        CampaignWorld world = simulation.World;
        Character hero = world.People.First(p => p.IsAlive && p.Post == CharacterPost.Drifter && p.Region >= 0 && p.IsAdultAt(world.Day, world.DaysPerYear)
            && (!held || world.Regions[p.Region].Owner >= 0));
        hero.Silver = 300;
        hero.Fame = 20;
        int sequence = 0;
        simulation.Submit(new ClaimHeroCommand { Tick = world.Tick, PlayerId = CampaignWorld.HeroPlayerId(hero.Id), Sequence = sequence++, CharacterId = hero.Id });
        simulation.Step();
        Assert.True(world.IsHero(hero.Id));
        return (simulation, hero, sequence);
    }

    /// <summary>A grown drifter brought to where the hero stands, no kin of theirs.</summary>
    private static Character Bystander(CampaignWorld world, Character hero)
    {
        Character other = world.People.First(p => p.IsAlive && p.Id != hero.Id && p.Post == CharacterPost.Drifter && p.IsAdultAt(world.Day, world.DaysPerYear)
            && p.Father != hero.Id && p.Mother != hero.Id && hero.Father != p.Id && hero.Mother != p.Id && p.Spouse < 0);
        other.Region = world.LocationOf(hero);
        return other;
    }

    private static int Index(IReadOnlyList<EncounterDef> list, string id)
    {
        for (int i = 0; i < list.Count; i++)
        {
            if (list[i].Id.Value == id)
            {
                return i;
            }
        }

        throw new KeyNotFoundException(id);
    }

    private static void Do(Simulation<CampaignWorld> simulation, Character hero, ContentId activity, ref int sequence)
    {
        CampaignWorld world = simulation.World;
        simulation.Submit(new DoActivityCommand { Tick = world.Tick, PlayerId = CampaignWorld.HeroPlayerId(hero.Id), Sequence = sequence++, Activity = activity });
        simulation.Step();
    }

    private static void Answer(Simulation<CampaignWorld> simulation, Character hero, int option, ref int sequence)
    {
        CampaignWorld world = simulation.World;
        simulation.Submit(new AnswerEncounterCommand { Tick = world.Tick, PlayerId = CampaignWorld.HeroPlayerId(hero.Id), Sequence = sequence++, Option = option });
        simulation.Step();
    }

    private static void Interact(Simulation<CampaignWorld> simulation, Character hero, Character other, ContentId interaction, ref int sequence)
    {
        CampaignWorld world = simulation.World;
        simulation.Submit(new InteractCommand { Tick = world.Tick, PlayerId = CampaignWorld.HeroPlayerId(hero.Id), Sequence = sequence++, Target = other.Id, Interaction = interaction });
        simulation.Step();
    }

    /// <summary>Steps until the hero is free again.</summary>
    private static void Wait(Simulation<CampaignWorld> simulation, Character hero)
    {
        for (int i = 0; i < 4 * CampaignWorld.TicksPerDay && simulation.World.IsBusy(hero); i++)
        {
            simulation.Step();
        }
    }

    [Fact]
    public void ALandFedByItsCourtThroughAFamineRemembersItWithGratitude()
    {
        var simulation = new Simulation<CampaignWorld>(CampaignWorld.Create(CampaignSetup.BorderWar(Content.Value, 81, Hanmoe, Cheonwon)));
        CampaignWorld world = simulation.World;
        int land = Enumerable.Range(0, world.RegionCount).First(r => world.Regions[r].Owner == 0);
        int famine = HardshipIndex(world, "core:hardship/famine");
        world.BreakOut(land, famine);
        Assert.False(world.ReliefReached(0, land));
        world.Relieve(land, 1000, by: 0);
        Assert.True(world.ReliefReached(0, land));
        StepDays(simulation, 1);

        Assert.False(world.Suffers(land, famine));
        HardMemory memory = Assert.IsType<HardMemory>(world.MemoryOf(land));
        Assert.True(memory.Grateful);
        Assert.Equal(0, memory.Faction);
        Assert.Equal(famine, memory.Def);
        Assert.Equal(CampaignWorld.GratitudeRecruits, world.MemoryRecruits(land));
        int hard = world.HardshipsIn(land).Sum(h => world.HardshipList[h.Def].Order);
        Assert.Equal(hard + CampaignWorld.GratitudeOrder, world.HardshipOrder(land));
        Assert.Contains(world.TownNewsOf(land), n => n.Kind == LifeNoteKind.Remembered && n.Success && n.Detail == 0);
    }

    [Fact]
    public void ALandLeftToStarveHoldsItAgainstItsCourtAndKeepsItThroughSaveAndLoad()
    {
        var simulation = new Simulation<CampaignWorld>(CampaignWorld.Create(CampaignSetup.BorderWar(Content.Value, 82, Hanmoe, Cheonwon)));
        CampaignWorld world = simulation.World;
        int land = Enumerable.Range(0, world.RegionCount).First(r => world.Regions[r].Owner == 0);
        int famine = HardshipIndex(world, "core:hardship/famine");
        world.BreakOut(land, famine);
        // This is the unattended case: keep the simulated couriers occupied during the crisis.
        for (int day = 0; day <= CampaignWorld.GrievanceMinDays; day++)
        {
            foreach (Character person in world.People)
            {
                world.SoulOf(person.Id)!.RestUntil = CampaignWorld.GrievanceMinDays + 2;
            }

            StepDays(simulation, 1);
        }

        Assert.DoesNotContain(world.Missions, m => m.Kind == MissionKind.DeliverRelief
            && m.Region == land && m.State == MissionState.Done);
        Assert.Null(world.MemoryOf(land));
        world.Relieve(land, 1000);
        StepDays(simulation, 1);

        HardMemory memory = Assert.IsType<HardMemory>(world.MemoryOf(land));
        Assert.False(memory.Grateful);
        Assert.Equal(CampaignWorld.GrievanceRecruits, world.MemoryRecruits(land));
        int hard = world.HardshipsIn(land).Sum(h => world.HardshipList[h.Def].Order);
        Assert.Equal(hard + CampaignWorld.GrievanceOrder, world.HardshipOrder(land));

        var writer = new SimWriter();
        world.Save(writer);
        CampaignWorld restored = CampaignWorld.Create(CampaignSetup.BorderWar(Content.Value, 82, Hanmoe, Cheonwon));
        restored.Load(new SimReader(writer.WrittenMemory));
        Assert.Equal(Hash(world), Hash(restored));
        Assert.Equal(memory, restored.MemoryOf(land));

        // The grudge fades with its season.
        StepDays(simulation, CampaignWorld.GrievanceDays);
        Assert.DoesNotContain(memory, world.HardMemories);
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
