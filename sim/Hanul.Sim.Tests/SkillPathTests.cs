using Hanul.Sim.Battle;
using Hanul.Sim.Campaign;
using Hanul.Sim.Campaign.People;
using Hanul.Sim.Content;
using Hanul.Sim.Core;
using Hanul.Sim.Hashing;
using Hanul.Sim.Serialization;
using Hanul.Sim.Numerics;
using Xunit;

namespace Hanul.Sim.Tests;

/// <summary>Skill paths: generals grow into their culture skills along the path their temperament suits, a little at a time.</summary>
public sealed class SkillPathTests
{
    private static readonly Lazy<ContentDatabase> Content = new(() => ContentDatabase.LoadDirectory(RepoPaths.ContentRoot));
    private static readonly ContentId Hanmoe = ContentId.Parse("core:culture/hanmoe");
    private static readonly ContentId Cheonwon = ContentId.Parse("core:culture/cheonwon");

    [Fact]
    public void EveryPathIsSmallAndEndsInAFlourish()
    {
        Assert.True(Content.Value.SkillPathList.Count >= 4);
        SkillPathDef[] primary = Content.Value.SkillPathList.Where(path => !path.PracticeAlternative).ToArray();
        Assert.Equal(primary.Length, primary.Select(path => path.Facet).Distinct().Count());
        foreach (var group in Content.Value.SkillPathList.Where(path => path.Technique is not null).GroupBy(path => path.Facet))
        {
            Assert.Single(group, path => !path.PracticeAlternative);
            Assert.Equal(group.Count(), group.Select(path => path.Technique!.PracticeSkill).Distinct().Count());
        }
        foreach (SkillPathDef path in Content.Value.SkillPathList)
        {
            Assert.NotEqual(SkillFlourish.None, path.Flourish);
            Assert.InRange(path.PerRank.Power * SkillPaths.MaxRank, -45, 45);
        }
    }

    [Fact]
    public void AFierceGeneralHitsHarderAndWaitsLongerOnlyOnceRanked()
    {
        SkillPathDef fierce = Path("fierce");
        GeneralSkill skill = Content.Value.GetCulture(Hanmoe).General!.Skills[0];
        Assert.Equal(skill with { Rank = 0, Path = fierce.Names }, SkillPaths.Apply(skill, fierce, 0));

        GeneralSkill two = SkillPaths.Apply(skill, fierce, 2);
        GeneralSkill three = SkillPaths.Apply(skill, fierce, 3);
        Assert.Equal(skill.Power * (100 + 2 * fierce.PerRank.Power) / 100, two.Power);
        Assert.True(three.Power > two.Power && two.Power > skill.Power);
        Assert.True(three.Cooldown >= skill.Cooldown);
        Assert.Equal(SkillFlourish.None, two.Flourish);
        Assert.Equal(fierce.Flourish, three.Flourish);
        Assert.Equal(3, SkillPaths.RankFor(9));
        Assert.Equal(3, SkillPaths.RankFor(40));
        Assert.Equal(0, SkillPaths.RankFor(2));
    }

    [Fact]
    public void DistantLessonsUseTheDestinationsRequirementsWithoutMovingTheTraveller()
    {
        CampaignWorld world = CampaignWorld.Create(CampaignSetup.BorderWar(Content.Value, 31, Hanmoe, Cheonwon));
        Character hero = world.CharacterById(world.Armies.First(army => army.Faction == 0 && army.General >= 0).General)!;
        int here = world.LocationOf(hero);
        int other = world.LandRegions.First(town => world.RegionData(town).Culture != world.RegionData(here).Culture);
        ActivityDef template = world.ActivityList.Single(def => def.Id.Name == "drill_arms");
        ActivityDef lesson = template with { Requires = new LifeRequire { Cultures = [world.RegionData(other).Culture] } };
        var before = new StateHasher();
        world.WriteHash(before);

        Assert.False(world.ActivityOffered(hero, lesson));
        Assert.Equal(world.ActivityOffered(hero, lesson), world.ActivityOfferedAt(hero, lesson, here));
        Assert.True(world.ActivityOfferedAt(hero, lesson, other));
        Assert.False(world.ActivityOfferedAt(hero, lesson with { Requires = lesson.Requires with { MinFame = hero.Fame + 1 } }, other));
        Assert.False(world.ActivityOfferedAt(hero, lesson with { Story = true }, other));
        var after = new StateHasher();
        world.WriteHash(after);
        Assert.Equal(before.Finish(), after.Finish());
    }

    [Fact]
    public void PracticePreviewDistinguishesGuaranteedAndPossibleUnlocks()
    {
        CampaignWorld world = CampaignWorld.Create(CampaignSetup.BorderWar(Content.Value, 31, Hanmoe, Cheonwon));
        Character hero = world.CharacterById(world.Armies.First(army => army.Faction == 0 && army.General >= 0).General)!;
        Soul soul = world.SoulOf(hero.Id)!;
        Array.Fill(soul.Facets, (sbyte)0);
        soul.Facets[(int)Path("swift").Facet] = 95;
        GeneralTraining training = world.GeneralTrainingOf(hero)!;
        ActivityDef readStars = world.ActivityList.Single(def => def.Id.Name == "read_stars");
        ActivityDef tellFortunes = world.ActivityList.Single(def => def.Id.Name == "street_fortune");
        int target = training.NextPractice;

        var close = training with { Practice = target - 2 };
        TechniquePracticePreview uncertain = close.PreviewPractice(readStars);
        Assert.Equal(TechniqueMilestone.Possible, uncertain.Milestone);
        Assert.Equal(target - 1, uncertain.MinimumAfter);
        Assert.Equal(target + 1, uncertain.MaximumAfter);
        TechniquePracticePreview certain = close.PreviewPractice(tellFortunes);
        Assert.Equal(TechniqueMilestone.Guaranteed, certain.Milestone);
        Assert.Equal(target, certain.MinimumAfter);
        Assert.Equal(target + 1, certain.MaximumAfter);
        Assert.Equal(TechniqueMilestone.FurtherPractice, (training with { Practice = target - 4 }).PreviewPractice(readStars).Milestone);
    }

    [Fact]
    public void AWardingFlourishVeilsTheSquadsAroundTheGeneral()
    {
        GeneralSkill skill = SkillPaths.Apply(Content.Value.GetCulture(Hanmoe).General!.Skills[0], Path("prayerful"), SkillPaths.MaxRank);
        GeneralStats stats = BattleSetup.GeneralStatsOf(Content.Value, Hanmoe) with { Skills = new[] { skill } };
        var setup = new BattleSetup(
            Content.Value,
            5,
            new ArmySetup(0, Hanmoe, new[] { new SquadSetup(ContentId.Parse("core:unit/hanmoe_infantry"), 30, FixVec2.FromInts(18, 20), Fix64.Zero) }),
            new ArmySetup(1, Cheonwon, new[] { new SquadSetup(ContentId.Parse("core:unit/cheonwon_infantry"), 30, FixVec2.FromInts(80, 20), Fix64.Pi) }),
            new[] { new GeneralSetup(0, 0, FixVec2.FromInts(20, 20), Fix64.Zero, stats) });
        var sim = new Simulation<BattleWorld>(BattleWorld.Create(setup));
        sim.Run(1);
        Assert.Equal(0, sim.World.Squads[0].WardTicks);
        General caster = sim.World.Generals[0];
        Assert.True(sim.World.IsGeneralSkillFlourishSquadTarget(caster, skill, sim.World.Squads[0]));
        Assert.False(sim.World.IsGeneralSkillFlourishSquadTarget(caster, skill, sim.World.Squads[1]));
        Assert.False(sim.World.IsGeneralSkillFlourishSquadTarget(caster, skill with { Flourish = SkillFlourish.None }, sim.World.Squads[0]));
        sim.Submit(new GeneralInputCommand { Tick = sim.World.Tick, PlayerId = 0, Sequence = 0, GeneralId = 0, Buttons = GeneralButtons.Skill1 });
        sim.Run(2);
        Assert.True(sim.World.Squads[0].WardTicks > 0, "the mastered path laid no ward");
    }

    [Fact]
    public void AVeteranGeneralFightsWithSkillsGrownAlongTheirTemperament()
    {
        CampaignWorld world = CampaignWorld.Create(CampaignSetup.BorderWar(Content.Value, 11, Hanmoe, Cheonwon));
        Army army = world.Armies.First(a => a.Faction == 0 && a.General >= 0);
        Character general = world.CharacterById(army.General)!;
        GeneralStats green = world.GeneralStatsFor(army);
        Assert.All(green.Skills, s => Assert.Equal(0, s.Rank));

        general.Victories = 9;
        GeneralStats veteran = world.GeneralStatsFor(army);
        Assert.All(veteran.Skills, s => Assert.Equal(SkillPaths.MaxRank, s.Rank));
        Assert.All(veteran.Skills, s => Assert.NotEqual(SkillFlourish.None, s.Flourish));
        for (int k = 0; k < veteran.Skills.Count; k++)
        {
            SkillPathDef path = world.SkillPathOf(general, veteran.Skills[k].Kind, k)!;
            Assert.Equal(path.Names, veteran.Skills[k].Path);
            if (world.SoulOf(general.Id) is { Tempered: true } soul)
            {
                // The path's facet is the strongest of the person's facets among the paths that fit.
                int strongest = Content.Value.SkillPathList.Where(p => p.Fits(veteran.Skills[k].Kind)).Max(p => (int)soul.Facets[(int)p.Facet]);
                Assert.Equal(strongest, soul.Facets[(int)path.Facet]);
            }
        }
    }

    [Theory]
    [InlineData("fierce", "drill_arms", GeneralSkillKind.Sweep, 31)]
    [InlineData("prayerful", "great_rite", GeneralSkillKind.Fog, 47)]
    [InlineData("steadfast", "herb_lore", GeneralSkillKind.Bind, 53)]
    [InlineData("swift", "read_stars", GeneralSkillKind.Fervour, 67)]
    [InlineData("wide", "busk", GeneralSkillKind.Terror, 79)]
    [InlineData("bannerwise", "study", GeneralSkillKind.Bind, 83)]
    [InlineData("hearthwise", "tavern_chores", GeneralSkillKind.Fervour, 89)]
    [InlineData("trailwise", "hunt", GeneralSkillKind.Fog, 97)]
    [InlineData("iron_screen", "bellows", GeneralSkillKind.Bulwark, 101)]
    [InlineData("line_medic", "herb_lore", GeneralSkillKind.FieldAid, 103)]
    [InlineData("rein_reader", "hunt", GeneralSkillKind.BreakCharge, 107)]
    public void MatchingPracticeTeachesAndPreservesTheTechnique(
        string pathName, string activityName, GeneralSkillKind kind, int seed)
    {
        CampaignSetup setup = CampaignSetup.BorderWar(Content.Value, (ulong)seed, Hanmoe, Cheonwon);
        CampaignWorld world = CampaignWorld.Create(setup);
        Army army = world.Armies.First(a => a.Faction == 0 && a.General >= 0);
        Character general = world.CharacterById(army.General)!;
        Soul soul = world.SoulOf(general.Id)!;
        SkillPathDef path = Path(pathName);
        Array.Fill(soul.Facets, (sbyte)0);
        soul.Facets[(int)path.Facet] = 85;

        GeneralTraining before = Assert.Single(world.GeneralTrainingOptionsOf(general),
            option => option.Technique == path.Technique);
        if (path.PracticeAlternative)
        {
            Assert.Equal(2, world.GeneralTrainingOptionsOf(general).Count());
            Assert.NotEqual(before.Technique, world.GeneralTrainingOf(general)!.Technique);
        }
        Assert.Equal(kind, before.Technique.Skill.Kind);
        Assert.False(before.Learned);
        Assert.Null(before.NextMastery);
        Assert.Equal(0, before.Practice);
        IReadOnlyList<GeneralSkill> original = world.GeneralStatsFor(army).Skills;
        Assert.DoesNotContain(original, skill => skill.Id == before.Technique.Skill.Id);
        int practiceIndex = world.SkillIndex(before.PracticeSkill.Id);
        LifeRecord life = world.LifeOrNew(general);
        life.Practice[practiceIndex] = LifeRecord.LevelPractice[before.Technique.RequiredLevel] - 1;

        // The same save shape as an existing campaign: the optional section is absent before the first unlock.
        var legacy = new SimWriter();
        world.Save(legacy);
        world.Load(new SimReader(legacy.WrittenMemory));
        army = world.ArmyById(army.Id)!;
        general = world.CharacterById(general.Id)!;
        soul = world.SoulOf(general.Id)!;
        GeneralTraining restoredPractice = world.GeneralTrainingForPractice(general, before.PracticeSkill.Id)!;
        Assert.False(restoredPractice.Learned);
        Assert.Equal(restoredPractice.RequiredPractice - 1, restoredPractice.Practice);
        int player = CampaignWorld.HeroPlayerId(general.Id);
        world.Advance([new ClaimHeroCommand { Tick = world.Tick, PlayerId = player, Sequence = 0, CharacterId = general.Id }]);
        Assert.True(world.IsHero(general.Id));

        ActivityDef lesson = world.ActivityList.Single(a => a.Id.Name == activityName);
        ActivityDef other = world.ActivityList.Single(a => a.Id.Name == (activityName == "busk" ? "read_stars" : "busk"));
        world.PerformActivity(general, other);
        Assert.False(world.GeneralTrainingOf(general)!.Learned);
        world.PerformActivity(general, lesson);

        GeneralTraining learned = world.GeneralTrainingOf(general)!;
        Assert.True(learned.Learned);
        Assert.Equal(learned, Assert.Single(world.GeneralTrainingOptionsOf(general), option => option.Learned));
        Assert.True(learned.Practice >= learned.RequiredPractice);
        Assert.Contains(world.Events, e => e.Kind == CampaignEventKind.GeneralTechniqueLearned
            && e.CharacterA == general.Id && e.TechniqueName == learned.Technique.Skill.Names
            && e.TechniqueLearned == learned.Signature);
        world.ClearEvents();
        world.PerformActivity(general, lesson);
        Assert.DoesNotContain(world.Events, e => e.Kind == CampaignEventKind.GeneralTechniqueLearned);
        Assert.Equal(0, general.Victories);
        IReadOnlyList<GeneralSkill> equipped = world.GeneralStatsFor(army).Skills;
        Assert.Equal(before.Technique.Skill, equipped[learned.Slot]);
        Assert.Equal(original[1 - learned.Slot], equipped[1 - learned.Slot]);

        var battle = new BattleSetup(
            Content.Value,
            (ulong)seed,
            new ArmySetup(0, Hanmoe, [new SquadSetup(ContentId.Parse("core:unit/hanmoe_infantry"), 30, FixVec2.FromInts(18, 20), Fix64.Zero)]),
            new ArmySetup(1, Cheonwon, [new SquadSetup(ContentId.Parse("core:unit/cheonwon_archer"), 30, FixVec2.FromInts(24, 20), Fix64.Pi)]),
            [new GeneralSetup(0, 0, FixVec2.FromInts(20, 20), Fix64.Zero, world.GeneralStatsFor(army))]);
        var combat = new Simulation<BattleWorld>(BattleWorld.Create(battle));
        combat.Run(1);
        combat.Submit(new GeneralInputCommand
        {
            Tick = combat.World.Tick, PlayerId = 0, Sequence = 0, GeneralId = 0,
            Buttons = learned.Slot == 0 ? GeneralButtons.Skill1 : GeneralButtons.Skill2,
        });
        combat.Run(2);
        Assert.True(combat.World.Generals[0].SkillCooldowns[learned.Slot] > 0);

        Array.Fill(soul.Facets, (sbyte)0);
        soul.Facets[(int)Path(pathName == "wide" ? "swift" : "wide").Facet] = 90;
        // Wins below the threshold are silent, then the next victory reports the new rank.
        general.Victories = SkillPaths.VictoriesPerRank - 2;
        world.ClearEvents();
        world.CreditCharacterVictory(general);
        Assert.DoesNotContain(world.Events, e => e.Kind == CampaignEventKind.GeneralTechniqueAdvanced);
        world.CreditCharacterVictory(general);
        TechniqueAdvance victoryAdvance = Assert.Single(world.Events, e => e.Kind == CampaignEventKind.GeneralTechniqueAdvanced)
            .TechniqueAdvance!;
        Assert.Equal(0, victoryAdvance.Previous.Rank);
        Assert.Equal(1, victoryAdvance.Current.Rank);

        // In the training route, the same technique can mature before the first victory.
        general.Victories = 0;
        LifeRecord practiced = world.LifeOf(general.Id)!;
        foreach (int rank in Enumerable.Range(1, SkillPaths.MaxRank))
        {
            GeneralTraining developing = world.GeneralTrainingOf(general)!;
            Assert.Equal(rank - 1, developing.Signature.Rank);
            Assert.Equal(developing.Technique.RequiredLevel + (rank == SkillPaths.MaxRank ? 4 : rank), developing.NextPracticeLevel);
            practiced.Practice[practiceIndex] = developing.NextPractice - 1;
            Assert.Equal(rank - 1, world.GeneralStatsFor(army).Skills[developing.Slot].Rank);
            world.ClearEvents();
            world.PerformActivity(general, other);
            Assert.DoesNotContain(world.Events, e => e.Kind == CampaignEventKind.GeneralTechniqueAdvanced);
            world.PerformActivity(general, lesson);
            GeneralTraining trained = world.GeneralTrainingOf(general)!;
            Assert.Equal(rank, trained.Signature.Rank);
            Assert.Equal(trained.Signature, developing.NextMastery);
            CampaignEvent announcement = Assert.Single(world.Events, e => e.Kind == CampaignEventKind.GeneralTechniqueAdvanced);
            Assert.Equal(general.Id, announcement.CharacterA);
            TechniqueAdvance practiceAdvance = Assert.IsType<TechniqueAdvance>(announcement.TechniqueAdvance);
            Assert.Equal(rank - 1, practiceAdvance.Previous.Rank);
            Assert.Equal(trained.Signature, practiceAdvance.Current);
            world.ClearEvents();
            world.PerformActivity(general, lesson);
            Assert.DoesNotContain(world.Events, e => e.Kind == CampaignEventKind.GeneralTechniqueAdvanced);
            Assert.Equal(trained.Signature, world.GeneralStatsFor(army).Skills[trained.Slot]);
            Assert.Equal(original[1 - trained.Slot], world.GeneralStatsFor(army).Skills[1 - trained.Slot]);
        }

        Assert.Equal(0, general.Victories);
        Assert.Equal(0, world.GeneralTrainingOf(general)!.NextPracticeLevel);
        Assert.Null(world.GeneralTrainingOf(general)!.NextMastery);
        GeneralSkill mastered = world.GeneralStatsFor(army).Skills[learned.Slot];
        Assert.Equal(learned.Technique.Skill.Id, mastered.Id);
        Assert.Equal(path.Flourish, mastered.Flourish);

        var saved = new SimWriter();
        world.Save(saved);
        CampaignWorld loaded = CampaignWorld.Create(setup);
        loaded.Load(new SimReader(saved.WrittenMemory));
        Assert.DoesNotContain(loaded.Events, e => e.Kind is CampaignEventKind.GeneralTechniqueLearned
            or CampaignEventKind.GeneralTechniqueAdvanced);
        CampaignWorld untrained = CampaignWorld.Create(setup);
        untrained.Load(new SimReader(legacy.WrittenMemory));
        var worldHash = new StateHasher();
        var loadedHash = new StateHasher();
        world.WriteHash(worldHash);
        loaded.WriteHash(loadedHash);
        Assert.Equal(worldHash.Finish(), loadedHash.Finish());
        Army loadedArmy = loaded.ArmyById(army.Id)!;
        Character loadedGeneral = loaded.CharacterById(general.Id)!;
        Assert.True(loaded.GeneralTrainingOf(loadedGeneral)!.Equipped);
        Assert.Equal(mastered, loaded.GeneralStatsFor(loadedArmy).Skills[learned.Slot]);

        untrained.Advance([new SetGeneralTechniqueCommand { Tick = untrained.Tick, PlayerId = player, Sequence = 1, Equipped = false }]);
        Assert.False(untrained.GeneralTrainingOf(untrained.CharacterById(general.Id)!)!.Learned);
        loaded.Advance([new SetGeneralTechniqueCommand { Tick = loaded.Tick, PlayerId = 0, Sequence = 1, Equipped = false }]);
        Assert.True(loaded.GeneralTrainingOf(loadedGeneral)!.Equipped);
        loaded.Advance([new SetGeneralTechniqueCommand { Tick = loaded.Tick, PlayerId = player, Sequence = 1, Equipped = false }]);
        GeneralTraining stored = loaded.GeneralTrainingOf(loadedGeneral)!;
        Assert.True(stored.Learned);
        Assert.False(stored.Equipped);
        Assert.Equal(stored.Replaces, loaded.GeneralStatsFor(loadedArmy).Skills[stored.Slot]);
        Assert.Equal(mastered, stored.Signature);

        var otherLoadout = new SimWriter();
        loaded.Save(otherLoadout);
        CampaignWorld restored = CampaignWorld.Create(setup);
        restored.Load(new SimReader(otherLoadout.WrittenMemory));
        Character restoredGeneral = restored.CharacterById(general.Id)!;
        Assert.False(restored.GeneralTrainingOf(restoredGeneral)!.Equipped);
        Assert.Equal(stored.Replaces, restored.GeneralStatsFor(restored.ArmyById(army.Id)!).Skills[stored.Slot]);
        restored.Advance([new SetGeneralTechniqueCommand { Tick = restored.Tick, PlayerId = player, Sequence = 2, Equipped = true }]);
        Assert.True(restored.GeneralTrainingOf(restoredGeneral)!.Equipped);
        Assert.Equal(mastered, restored.GeneralStatsFor(restored.ArmyById(army.Id)!).Skills[stored.Slot]);
        Assert.DoesNotContain(restored.Events, e => e.Kind == CampaignEventKind.GeneralTechniqueLearned);
    }

    [Theory]
    [InlineData(false, false)]
    [InlineData(false, true)]
    [InlineData(true, true)]
    public void TheChosenTechniqueFollowsItsArmyWithoutChangingTheCampaignLoadout(bool siege, bool armyBOnLeft)
    {
        CampaignWorld world = CampaignWorld.Create(CampaignSetup.BorderWar(Content.Value, 7, Hanmoe, Cheonwon));
        Army mine = world.Armies.First(a => a.Faction == 0 && a.General >= 0);
        Army theirs = world.Armies.First(a => a.Faction == 1 && a.General >= 0);
        Character general = world.CharacterById(mine.General)!;
        Soul soul = world.SoulOf(general.Id)!;
        Array.Fill(soul.Facets, (sbyte)0);
        soul.Facets[(int)Facet.Compassion] = 85;
        int region = Enumerable.Range(0, world.Regions.Count)
            .First(r => world.Regions[r].Owner == mine.Faction && !world.IsSea(r)
                && (world.WallsOf(r) >= CampaignBattles.TownSiegeWalls) == siege);
        mine.Node = region;
        var battle = new PendingBattle(90, mine.Id, theirs.Id, region, world.Tick);
        int cooking = world.SkillIndex(ContentId.Parse("core:skill/cooking"));
        world.LifeOrNew(general).Practice[cooking] = LifeRecord.LevelPractice[2] - 1;
        world.PerformActivity(general, world.ActivityList.Single(a => a.Id.Name == "tavern_chores"));
        GeneralTraining training = world.GeneralTrainingOf(general)!;
        Assert.True(training.Equipped);

        ulong seed = CampaignBattles.SeedFor(world.Seed, battle);
        var choice = new BattleTechniqueChoice(mine.Id, EquipSignature: false);
        BattleSetup normal = CampaignBattles.Setup(world, battle, seed, armyBOnLeft);
        BattleSetup chosen = CampaignBattles.Setup(world, battle, seed, armyBOnLeft, choice);
        Assert.Equal(siege, chosen.Field.HasWalls);
        Assert.Equal(normal.Field.Checksum, chosen.Field.Checksum);
        Assert.Equal(normal.Kit, chosen.Kit);
        Assert.Equal(normal.GateHp, chosen.GateHp);
        int side = armyBOnLeft ? 1 : 0;
        GeneralSetup own = chosen.Generals.Single(g => g.Side == side && g.FieldCorps == 0);
        Assert.Equal(training.Replaces, own.Stats!.Skills[training.Slot]);
        Assert.Equal(normal.Generals.Single(g => g.Side != side && g.FieldCorps == 0).Stats!.Skills,
            chosen.Generals.Single(g => g.Side != side && g.FieldCorps == 0).Stats!.Skills);
        Assert.Equal(training.Signature, world.GeneralStatsFor(mine).Skills[training.Slot]);

        bool aiBLeft = CampaignBattles.AssaultFromB(world, battle);
        BattleSetup aiSetup = CampaignBattles.Setup(world, battle, seed, aiBLeft, choice);
        BattleOutcome expected = CampaignBattles.Fight(aiSetup, seed, 120, aiBLeft);
        BattleResultCommand resolved = CampaignBattles.FightHeadless(world, battle, 120, 0, 0, choice);
        Assert.Equal(expected.Winner, resolved.Winner);
        Assert.Equal(expected.SurvivorsA, resolved.SurvivorsA);
        Assert.Equal(expected.SurvivorsB, resolved.SurvivorsB);

        HeadlessBatch batch = HeadlessBatch.Prepare(world, [battle], 120, technique: choice);
        batch.Fight();
        BattleResultCommand background = Assert.Single(batch.Commands(world, 0, 0));
        Assert.Equal(resolved.Winner, background.Winner);
        Assert.Equal(resolved.SurvivorsA, background.SurvivorsA);
        Assert.Equal(resolved.SurvivorsB, background.SurvivorsB);
        Assert.True(world.GeneralTrainingOf(general)!.Equipped);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void PendingBattleTechniqueSurvivesSavingOnlyForItsOwnArmy(bool withTrainingVisit)
    {
        CampaignSetup setup = CampaignSetup.BorderWar(Content.Value, 7, Hanmoe, Cheonwon);
        CampaignWorld world = CampaignWorld.Create(setup);
        Army mine = world.Armies.First(army => army.Faction == 0 && army.General >= 0);
        Army enemy = world.Armies.First(army => army.Faction == 1 && army.General >= 0);
        Character hero = world.CharacterById(mine.General)!;
        world.Advance([new ClaimHeroCommand
        {
            Tick = world.Tick, PlayerId = CampaignWorld.HeroPlayerId(hero.Id), Sequence = 0, CharacterId = hero.Id,
        }]);
        var soul = world.SoulOf(hero.Id)!;
        Array.Fill(soul.Facets, (sbyte)0);
        soul.Facets[(int)Facet.Compassion] = 85;
        int cooking = world.SkillIndex(ContentId.Parse("core:skill/cooking"));
        world.LifeOrNew(hero).Practice[cooking] = LifeRecord.LevelPractice[2] - 1;
        ActivityDef lesson = world.ActivityList.Single(activity => activity.Id.Name == "tavern_chores");
        world.PerformActivity(hero, lesson);
        GeneralTraining training = Assert.IsType<GeneralTraining>(world.GeneralTrainingOf(hero));
        Assert.True(training.Equipped);
        int town = world.LocationOf(hero);
        var battle = new PendingBattle(90, mine.Id, enemy.Id, town, world.Tick);
        ((List<PendingBattle>)world.PendingBattles).Add(battle);

        var header = new CampaignSaveHeader(CampaignSetup.BorderWarScenario.ToString(), Hanmoe.ToString(), Cheonwon.ToString(),
            world.Seed, -1, hero.Id, Content.Value.Version, "Test", "", "", world.Tick);
        var choice = new SavedBattleTechnique(battle.Id, new BattleTechniqueChoice(mine.Id, EquipSignature: false));
        SavedTrainingVisit? visit = withTrainingVisit ? new(hero.Id, town, lesson.Id) : null;
        var extras = new CampaignSaveExtras([], [], TrainingVisit: visit, BattleTechnique: choice);

        byte[] bytes = CampaignSaveFile.Write(header, extras, world);
        var loaded = CampaignSaveFile.Restore(Content.Value, bytes);
        Assert.Equal(15, loaded.Header.Version);
        Assert.Equal(choice, loaded.Extras.BattleTechnique);
        Assert.Equal(visit, loaded.Extras.TrainingVisit);
        Assert.True(loaded.World.GeneralTrainingOf(loaded.World.CharacterById(hero.Id)!)!.Equipped);
        Assert.Equal(bytes, CampaignSaveFile.Write(loaded.Header, loaded.Extras, loaded.World));
        Assert.Null(Restore(extras with { BattleTechnique = choice with { Battle = battle.Id + 1 } }));
        Assert.Null(Restore(extras with { BattleTechnique = choice with { Choice = choice.Choice with { ArmyId = enemy.Id } } }));
        Assert.Null(Restore(extras with { AnsweredBattles = [battle.Id] }));

        SavedBattleTechnique? Restore(CampaignSaveExtras candidate) =>
            CampaignSaveFile.Restore(Content.Value, CampaignSaveFile.Write(header, candidate, world)).Extras.BattleTechnique;
    }

    private static SkillPathDef Path(string name) => Content.Value.SkillPathList.Single(p => p.Id.Name == name);
}
