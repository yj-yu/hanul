using Hanul.Sim.Battle;
using Hanul.Sim.Battle.Ai;
using Hanul.Sim.Campaign;
using Hanul.Sim.Campaign.People;
using Hanul.Sim.Content;
using Hanul.Sim.Core;
using Hanul.Sim.Numerics;
using Xunit;

namespace Hanul.Sim.Tests;

public sealed class CommanderDeploymentTests
{
    private static readonly Lazy<ContentDatabase> Content = new(() => ContentDatabase.LoadDirectory(RepoPaths.ContentRoot));
    private static readonly ContentId Hanmoe = ContentId.Parse("core:culture/hanmoe");
    private static readonly ContentId Cheonwon = ContentId.Parse("core:culture/cheonwon");
    private static readonly ContentId ChargeBreak = ContentId.Parse("core:skillpath/rein_reader");
    private static readonly ContentId Medic = ContentId.Parse("core:skillpath/line_medic");
    private static readonly ContentId Banner = ContentId.Parse("core:skillpath/bannerwise");
    private static readonly ContentId Echo = ContentId.Parse("core:skillpath/wide");

    [Theory]
    [InlineData(null, false)]
    [InlineData(0, false)]
    [InlineData(0, true)]
    [InlineData(1, true)]
    public void MultipleSignaturesAndTheSelectedDeploymentSurviveAResume(int? slot, bool both)
    {
        var (world, mine, enemy, commander) = Fixture(19);
        world.Advance([new ClaimHeroCommand
        {
            Tick = world.Tick, PlayerId = CampaignWorld.HeroPlayerId(commander.Id), Sequence = 0, CharacterId = commander.Id,
        }]);
        LearnThree(world, commander);
        Assert.Equal(3, world.LearnedTechniquesOf(commander).Count());
        Assert.True(world.GeneralTrainingOf(commander)!.Equipped);
        int region = world.LocationOf(commander);
        var battle = new PendingBattle(90, mine.Id, enemy.Id, region, world.Tick);
        ((List<PendingBattle>)world.PendingBattles).Add(battle);
        var header = new CampaignSaveHeader(CampaignSetup.BorderWarScenario.ToString(), Hanmoe.Value, Cheonwon.Value,
            world.Seed, -1, commander.Id, Content.Value.Version, "Test", "", "", world.Tick);
        var choice = new BattleTechniqueChoice(mine.Id, true, Medic, slot, both ? ChargeBreak : null);
        var extras = new CampaignSaveExtras([], [], BattleTechnique: new SavedBattleTechnique(battle.Id, choice));
        byte[] saved = CampaignSaveFile.Write(header, extras, world);
        var restored = CampaignSaveFile.Restore(Content.Value, saved);
        var restoredCommander = restored.World.CharacterById(commander.Id)!;
        Assert.Equal(both ? 27 : slot.HasValue ? 22 : 16, restored.Header.Version);
        Assert.Equal(extras.BattleTechnique, restored.Extras.BattleTechnique);
        Assert.Equal(saved, CampaignSaveFile.Write(restored.Header, restored.Extras, restored.World));
        Assert.Equal(3, restored.World.LearnedTechniquesOf(restoredCommander).Count());
        Assert.Contains(restored.World.GeneralStatsFor(restored.World.ArmyById(mine.Id)!).Skills,
            skill => skill.Kind == GeneralSkillKind.Sweep);
        foreach (bool reverse in new[] { false, true })
        {
            BattleSetup field = CampaignBattles.Setup(restored.World, battle, 19, reverse, choice);
            var skills = field.Generals.Single(general => general.Side == (reverse ? 1 : 0) && general.FieldCorps == 0).Stats!.Skills;
            Assert.Equal(GeneralSkillKind.FieldAid, skills[slot ?? 1].Kind);
            GeneralSkillKind other = both ? GeneralSkillKind.BreakCharge
                : slot == 0 ? GeneralSkillKind.Fog : GeneralSkillKind.Fervour;
            Assert.Equal(other, skills[slot == 0 ? 1 : 0].Kind);
            Assert.DoesNotContain(skills, skill => skill.Kind == GeneralSkillKind.Sweep);
        }
    }

    [Theory]
    [InlineData(0, false)]
    [InlineData(1, false)]
    [InlineData(0, true)]
    [InlineData(1, true)]
    public void ARecordedLoadoutCanBeRecalledAfterTraining(int slot, bool both)
    {
        var (world, mine, enemy, commander) = Fixture(19);
        LearnThree(world, commander);
        var battle = new PendingBattle(90, mine.Id, enemy.Id, world.LocationOf(commander), world.Tick);
        var prior = new BattleTechniqueChoice(mine.Id, true, Medic, slot, both ? ChargeBreak : null);
        var priorSkills = CampaignBattles.Setup(world, battle, 19, false, prior).Generals
            .Single(general => general.Side == 0 && general.FieldCorps == 0).Stats!.Skills;
        var review = new SavedBattleReview(90, world.Tick, battle.Region, mine.Id, commander.Id, mine.Strength, mine.Strength,
            enemy.Id, -1, BattleReviewCommanderStatus.None, -1)
        {
            TechniqueUses = priorSkills.Select(skill => new BattleTechniqueUse(0, skill.Id, skill.Names, 0, 0, 0)
                { Profile = BattleTechniqueProfile.Of(skill) }).ToArray(),
        };

        ContentId medicine = ContentId.Parse("core:skill/medicine");
        var training = world.GeneralTrainingForPractice(commander, medicine)!;
        world.LifeOrNew(commander).Practice[world.SkillIndex(medicine)] = training.NextPractice - 1;
        world.PerformActivity(commander, world.ActivityList.Single(activity => activity.Id.Name == "herb_lore"));
        BattleTechniqueChoice recalled = Assert.IsType<BattleTechniqueChoice>(world.RecallTechniqueChoice(mine, review));
        var newSkills = CampaignBattles.Setup(world, battle, 19, false, recalled).Generals
            .Single(general => general.Side == 0 && general.FieldCorps == 0).Stats!.Skills;
        Assert.Equal(priorSkills.Select(skill => skill.Id), newSkills.Select(skill => skill.Id));
        Assert.True(newSkills[slot].Rank > priorSkills[slot].Rank);
        Assert.Null(world.RecallTechniqueChoice(mine, review with { Commander = enemy.General }));
        Assert.Null(world.RecallTechniqueChoice(mine, review with
        {
            TechniqueUses = [review.TechniqueUses[0] with { Skill = "removed-technique" }, review.TechniqueUses[1]],
        }));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    public void EffectivePracticeSurvivesAQueuedSaveAndCountsOnceInADraw(int pendingChoice)
    {
        var (world, mine, enemy, commander) = Fixture(19);
        int player = CampaignWorld.HeroPlayerId(commander.Id);
        world.Advance([new ClaimHeroCommand
        {
            Tick = world.Tick, PlayerId = player, Sequence = 0, CharacterId = commander.Id,
        }]);
        LearnThree(world, commander);
        var medicine = ContentId.Parse("core:skill/medicine");
        var hunting = ContentId.Parse("core:skill/hunting");
        GeneralTraining before = world.GeneralTrainingForPractice(commander, medicine)!;
        world.LifeOrNew(commander).Practice[world.SkillIndex(medicine)] = before.NextPractice - 1;
        int originalHunting = world.GeneralTrainingForPractice(commander, hunting)!.Practice;
        int region = world.LocationOf(commander);
        var battle = new PendingBattle(90, mine.Id, enemy.Id, region, world.Tick);
        var waiting = battle with { Id = 91 };
        ((List<PendingBattle>)world.PendingBattles).AddRange([battle, waiting]);
        var header = new CampaignSaveHeader(CampaignSetup.BorderWarScenario.ToString(), Hanmoe.Value, Cheonwon.Value,
            world.Seed, -1, commander.Id, Content.Value.Version, "Test", "", "", world.Tick);
        var result = new SavedBattleResult(battle.Id, BattleOutcome.Draw, mine.Squads.Select(s => s.Count).ToArray(),
            enemy.Squads.Select(s => s.Count).ToArray(), true)
        {
            TechniquePractice = [new BattleTechniquePractice(0, before.Signature.Id, 1)],
        };
        SavedBattleTechnique? choice = pendingChoice == 0 ? null
            : new SavedBattleTechnique(waiting.Id, new BattleTechniqueChoice(mine.Id, pendingChoice >= 2,
                pendingChoice >= 2 ? Medic : null, pendingChoice == 3 ? 0 : null));
        byte[] saved = CampaignSaveFile.Write(header, new CampaignSaveExtras([], [battle.Id],
            BattleResults: [result], BattleTechnique: choice), world);
        var restored = CampaignSaveFile.Restore(Content.Value, saved);
        Assert.Equal(pendingChoice == 3 ? 22 : 17, restored.Header.Version);
        Assert.Equal(choice, restored.Extras.BattleTechnique);
        var queued = Assert.Single(restored.Extras.BattleResults!);
        Assert.Equal(result.TechniquePractice, queued.TechniquePractice);
        Assert.Equal(saved, CampaignSaveFile.Write(restored.Header, restored.Extras, restored.World));

        var loaded = restored.World;
        var loadedCommander = loaded.CharacterById(commander.Id)!;
        loaded.Advance([queued.Command(loaded.Tick, -1, 0)]);
        GeneralTraining trained = loaded.GeneralTrainingForPractice(loadedCommander, medicine)!;
        Assert.Equal(1, trained.Signature.Rank);
        Assert.Equal(before.NextPractice, trained.Practice);
        Assert.Equal(originalHunting, loaded.GeneralTrainingForPractice(loadedCommander, hunting)!.Practice);
        Assert.Contains(loaded.Events, e => e.Kind == CampaignEventKind.GeneralTechniquePractised && e.Amount == 1);
        loaded.Advance([queued.Command(loaded.Tick, -1, 1)]);
        Assert.Equal(trained.Practice, loaded.GeneralTrainingForPractice(loadedCommander, medicine)!.Practice);
    }

    [Theory]
    [InlineData(19, Facet.Compassion, GeneralSkillKind.Fervour)]
    [InlineData(31, Facet.Ambition, GeneralSkillKind.Fervour)]
    [InlineData(73, Facet.Piety, GeneralSkillKind.Fog)]
    public void FamiliarBattleTechniquesAdvanceARelatedStudyThatHasAlreadyBegun(
        int seed, Facet aptitude, GeneralSkillKind kind)
    {
        var (world, mine, enemy, commander) = Fixture(seed);
        int player = CampaignWorld.HeroPlayerId(commander.Id);
        world.Advance([new ClaimHeroCommand { Tick = world.Tick, PlayerId = player, Sequence = 0, CharacterId = commander.Id }]);
        Soul soul = world.SoulOf(commander.Id)!;
        Array.Fill(soul.Facets, (sbyte)0);
        soul.Facets[(int)aptitude] = 95;
        GeneralTraining student = world.GeneralTrainingOf(commander)!;
        Assert.False(student.Learned);
        Assert.Equal(kind, student.Signature.Kind);
        GeneralStats standards = BattleSetup.GeneralStatsOf(Content.Value, mine.Culture);
        GeneralSkill skill = Assert.Single(standards.Skills, standard => standard.Kind == kind);

        var battlefield = new Simulation<BattleWorld>(BattleWorld.Create(new BattleSetup(Content.Value, (ulong)seed,
            new ArmySetup(0, Hanmoe, [new SquadSetup(ContentId.Parse("core:unit/hanmoe_infantry"), 12,
                FixVec2.FromInts(100, 101), Fix64.Zero)]),
            new ArmySetup(1, Cheonwon, [new SquadSetup(ContentId.Parse("core:unit/cheonwon_archer"), 12,
                FixVec2.FromInts(104, 101), Fix64.Pi)]),
            [new GeneralSetup(0, 0, FixVec2.FromInts(100, 100), Fix64.Zero, standards with { Skills = [skill] })],
            weather: BattleWeather.Clear)));
        Squad ally = battlefield.World.Squads[0];
        ally.Morale = Fix64.FromInt(39);
        ally.State = SquadState.Wavering;
        Assert.Empty(CampaignBattles.TechniquePracticeOf(battlefield.World, false));
        battlefield.Submit(new GeneralInputCommand
        {
            Tick = battlefield.World.Tick, GeneralId = 0, PlayerId = 0, Sequence = 0, Buttons = GeneralButtons.Skill1,
        });
        battlefield.Step();
        BattleTechniquePractice effort = Assert.Single(CampaignBattles.TechniquePracticeOf(battlefield.World, false));
        Assert.Equal(skill.Id, effort.Skill);
        Assert.Null(world.BattleTechniqueGain(commander.Id, mine.Culture, effort));

        int discipline = world.SkillIndex(student.PracticeSkill.Id);
        world.LifeOrNew(commander).Practice[discipline] = student.RequiredPractice - 1;
        var quote = world.BattleTechniqueGain(commander.Id, mine.Culture, effort);
        Assert.Equal(1, quote?.Points);
        Assert.Equal(student.Technique, quote?.Training.Technique);
        Assert.Null(world.BattleTechniqueGain(commander.Id, mine.Culture, effort with { Skill = "unknown" }));
        Assert.Null(world.BattleTechniqueGain(commander.Id, mine.Culture, effort with { Points = 0 }));
        GeneralSkill otherSkill = Assert.Single(standards.Skills, standard => standard.Kind != kind);
        Assert.Null(world.BattleTechniqueGain(commander.Id, mine.Culture, effort with { Skill = otherSkill.Id }));

        var battle = new PendingBattle(90, mine.Id, enemy.Id, world.LocationOf(commander), world.Tick);
        ((List<PendingBattle>)world.PendingBattles).Add(battle);
        var header = new CampaignSaveHeader(CampaignSetup.BorderWarScenario.ToString(), Hanmoe.Value, Cheonwon.Value,
            world.Seed, -1, commander.Id, Content.Value.Version, "Test", "", "", world.Tick);
        var result = new SavedBattleResult(battle.Id, BattleOutcome.Draw, mine.Squads.Select(s => s.Count).ToArray(),
            enemy.Squads.Select(s => s.Count).ToArray(), true)
        {
            TechniquePractice = world.EligibleBattleTechniquePractice(battle, [effort, effort]),
        };
        Assert.Equal(effort, Assert.Single(result.TechniquePractice));
        byte[] saved = CampaignSaveFile.Write(header, new CampaignSaveExtras([], [battle.Id], BattleResults: [result]), world);
        var restored = CampaignSaveFile.Restore(Content.Value, saved);
        var queued = Assert.Single(restored.Extras.BattleResults!);
        CampaignWorld loaded = restored.World;
        Character veteran = loaded.CharacterById(commander.Id)!;
        loaded.Advance([queued.Command(loaded.Tick, -1, 0)]);
        GeneralTraining learned = loaded.GeneralTrainingForPractice(veteran, student.PracticeSkill.Id)!;
        Assert.True(learned.Learned);
        Assert.Equal(student.RequiredPractice, learned.Practice);
        Assert.Single(loaded.Events, e => e.Kind == CampaignEventKind.GeneralTechniquePractised && e.Amount == 1);
        Assert.Single(loaded.Events, e => e.Kind == CampaignEventKind.GeneralTechniqueLearned);
        loaded.Advance([queued.Command(loaded.Tick, -1, 1)]);
        Assert.Equal(learned.Practice, loaded.GeneralTrainingForPractice(veteran, student.PracticeSkill.Id)?.Practice);
    }

    [Theory]
    [InlineData(19)]
    [InlineData(31)]
    [InlineData(73)]
    public void EnemyLoadoutAdaptsToCompositionAndGroundInDirectAndScaledBattles(int seed)
    {
        var (world, army, foe, commander) = Fixture(seed);
        LearnThree(world, commander);
        army.Squads.Clear();
        army.Squads.Add(new ArmySquad(ContentId.Parse("core:unit/hanmoe_infantry"), 48));
        foe.Squads.Clear();
        foe.Squads.Add(new ArmySquad(ContentId.Parse("core:unit/cheonwon_cavalry"), 18));
        foe.Squads.Add(new ArmySquad(ContentId.Parse("core:unit/cheonwon_infantry"), 22));
        int open = world.LandRegions.First(region => world.RegionData(region).Terrain is Terrain.Plain or Terrain.Steppe);
        int forest = world.LandRegions.First(region => world.RegionData(region).Terrain is Terrain.Forest or Terrain.River or Terrain.Mountain);
        army.Node = foe.Node = -1;
        PendingBattle charge = BattleWithChargeDivisor(world, army, foe, open, divisor: 1);
        var woods = charge with { Region = forest };
        Assert.Equal(ChargeBreak, CampaignBattles.RecommendTechnique(world, charge, army)?.SignaturePath);
        Assert.NotEqual(ChargeBreak, CampaignBattles.RecommendTechnique(world, woods, army)?.SignaturePath);
        Assert.Equal(TechniqueFit.OpenGroundCavalry, CampaignBattles.BriefTechniques(world, charge, army)!
            .Signatures.Single(option => option.Path == ChargeBreak).Fit);
        Assert.Equal(TechniqueFit.RestrictedCavalry, CampaignBattles.BriefTechniques(world, woods, army)!
            .Signatures.Single(option => option.Path == ChargeBreak).Fit);
        foreach (PendingBattle battle in new[] { charge, woods })
        {
            var direct = CampaignBattles.Setup(world, battle, (ulong)seed);
            var scaled = CampaignBattles.ScaledSetup(world, battle, (ulong)seed, 2);
            Assert.Equal(direct.Generals[0].Stats!.Skills, scaled.Generals[0].Stats!.Skills);
            Assert.Equal(battle.Region == open, direct.Generals[0].Stats!.Skills.Any(skill => skill.Kind == GeneralSkillKind.BreakCharge));
            var briefing = CampaignBattles.BriefTechniques(world, battle, army)!;
            ulong encounterSeed = CampaignBattles.SeedFor(world.Seed, battle);
            foreach (SignatureDeployment option in briefing.Signatures)
            {
                Assert.Equal(briefing.CultureSkills[option.Training.Slot], option.Training.Replaces);
                foreach (SignaturePlacement placement in option.Placements)
                {
                    int slot = placement.Slot;
                    var selection = new BattleTechniqueChoice(army.Id, true, option.Path, slot);
                    var chosen = CampaignBattles.Setup(world, battle, encounterSeed, technique: selection);
                    Assert.Equal(briefing.Weather, chosen.Weather);
                    var slots = chosen.Generals[0].Stats!.Skills;
                    Assert.Equal(option.Training.Signature, slots[slot]);
                    Assert.Equal(briefing.CultureSkills.Where((_, index) => index != slot),
                        slots.Where((_, index) => index != slot));
                }
            }
        }
        foe.Squads.Clear();
        foe.Squads.Add(new ArmySquad(ContentId.Parse("core:unit/cheonwon_archer"), 40));
        Assert.DoesNotContain(CampaignBattles.DeploymentStats(world, charge, army).Skills, skill => skill.Kind == GeneralSkillKind.BreakCharge);
        Assert.Contains(CampaignBattles.DeploymentStats(world, charge, army).Skills, skill => skill.Kind == GeneralSkillKind.Fog);
        Assert.Equal(TechniqueFit.NoCavalry, CampaignBattles.BriefTechniques(world, charge, army)!
            .Signatures.Single(option => option.Path == ChargeBreak).Fit);

        // Against both cavalry and archers, replace the attack boost and keep the anti-archer fog.
        foe.Squads.Clear();
        foe.Squads.Add(new ArmySquad(ContentId.Parse("core:unit/cheonwon_cavalry"), 20));
        foe.Squads.Add(new ArmySquad(ContentId.Parse("core:unit/cheonwon_archer"), 20));
        var clear = Enumerable.Range(1, 256).Select(id => charge with { Id = id })
            .First(battle => WeatherRules.Draw(CampaignBattles.SeedFor(world.Seed, battle), world.CurrentSeason?.Weather) == BattleWeather.Clear);
        Assert.Equal(new BattleTechniqueChoice(army.Id, true, ChargeBreak, 0),
            CampaignBattles.RecommendTechnique(world, clear, army));
        var mixed = CampaignBattles.DeploymentStats(world, clear, army).Skills;
        Assert.Equal(GeneralSkillKind.BreakCharge, mixed[0].Kind);
        Assert.Equal(GeneralSkillKind.Fog, mixed[1].Kind);
        TechniqueBriefing mixedBrief = CampaignBattles.BriefTechniques(world, clear, army)!;
        Assert.Equal(TechniquePairFit.CoverShotsAndCharges, mixedBrief.RecommendedPairFit);
        OpeningPressure twoThreats = OpeningPressure.EnemyFire | OpeningPressure.CavalryCharge;
        Assert.Equal(new TechniqueOpeningCoverage(twoThreats, twoThreats), mixedBrief.OpeningCoverageOf(mixed[0], mixed[1]));
        Assert.Equal(OpeningPressure.EnemyFire, mixedBrief.OpeningCoverageOf(mixed[0], null).Uncovered);
        GeneralSkill uncastable = mixed[0] with { Stamina = mixedBrief.MaxStamina + 1 };
        Assert.Equal(OpeningPressure.CavalryCharge, mixedBrief.OpeningCoverageOf(uncastable, mixed[1]).Uncovered);

        foe.Squads.Clear();
        foe.Squads.Add(new ArmySquad(ContentId.Parse("core:unit/karamsar_archer"), 40));
        TechniqueBriefing archers = CampaignBattles.BriefTechniques(world, clear, army)!;
        Assert.Equal(40, archers.Enemy.Ranged);
        Assert.Equal(0, archers.Enemy.Charging);
        Assert.Equal(TechniqueFit.NoCavalry, archers.Signatures.Single(option => option.Path == ChargeBreak).Fit);
        Assert.Equal(TechniquePairFit.Independent, archers.RecommendedPairFit);
    }

    [Theory]
    [InlineData(19)]
    [InlineData(31)]
    [InlineData(73)]
    public void AFlankingWingRetainsItsCounterEvenWhenMostOfTheEnemyIsInfantry(int seed)
    {
        var (world, army, foe, commander) = Fixture(seed);
        LearnThree(world, commander);
        Soul soul = world.SoulOf(commander.Id)!;
        soul.Facets[(int)Facet.Temperance] = 75;
        int smithing = world.SkillIndex(ContentId.Parse("core:skill/smithing"));
        world.LifeOrNew(commander).Practice[smithing] = LifeRecord.LevelPractice[2] - 1;
        world.PerformActivity(commander, world.ActivityList.Single(activity => activity.Id.Name == "forge_coat"));

        army.Squads.Clear();
        army.Squads.Add(new ArmySquad(ContentId.Parse("core:unit/hanmoe_infantry"), 60));
        foe.Squads.Clear();
        foe.Squads.Add(new ArmySquad(ContentId.Parse("core:unit/cheonwon_cavalry"), 20));
        foe.Squads.Add(new ArmySquad(ContentId.Parse("core:unit/cheonwon_archer"), 20));
        foe.Squads.Add(new ArmySquad(ContentId.Parse("core:unit/cheonwon_infantry"), 60));
        army.Node = foe.Node = -1;
        int open = world.LandRegions.First(region => world.RegionData(region).Terrain == Terrain.Plain);
        PendingBattle battle = BattleWithChargeDivisor(world, army, foe, open, divisor: 1);
        battle = Enumerable.Range(1, 256).Select(id => battle with { Id = id })
            .First(entry => WeatherRules.Draw(CampaignBattles.SeedFor(world.Seed, entry), world.CurrentSeason?.Weather) == BattleWeather.Clear);
        TechniqueBriefing briefing = CampaignBattles.BriefTechniques(world, battle, army)!;
        OpeningPressure threats = OpeningPressure.EnemyFire | OpeningPressure.CavalryCharge;
        var skills = CampaignBattles.DeploymentStats(world, battle, army, briefing.RallyRecommended).Skills;
        Assert.Equal(new TechniqueOpeningReadiness(threats, OpeningPressure.None, 2),
            briefing.OpeningReadinessOf(skills[0], skills[1], withRally: true));
        Assert.Contains(skills, skill => skill.Kind == GeneralSkillKind.BreakCharge);

        foe.Squads.RemoveAt(0);
        TechniqueBriefing afterScouts = CampaignBattles.BriefTechniques(world, battle, army)!;
        Assert.DoesNotContain(CampaignBattles.DeploymentStats(world, battle, army, afterScouts.RallyRecommended).Skills,
            skill => skill.Kind == GeneralSkillKind.BreakCharge);
    }

    [Theory]
    [InlineData(60, 1, OpeningPressure.CavalryCharge, OpeningPressure.EnemyFire, 1, 3)]
    [InlineData(69, 1, OpeningPressure.CavalryCharge | OpeningPressure.EnemyFire, OpeningPressure.None, 0, 3)]
    [InlineData(90, 2, OpeningPressure.CavalryCharge | OpeningPressure.EnemyFire, OpeningPressure.None, 0, 0)]
    public void ACommanderCanTellWhichThreatMustWaitAfterRally(int capacity, int immediate,
        OpeningPressure enemyAvailable, OpeningPressure delayed, int fireSeconds, int bothSeconds)
    {
        var (world, army, _, commander) = Fixture(19);
        LearnThree(world, commander);
        GeneralSkill counter = world.LearnedTechniquesOf(commander).Single(entry => entry.Path == ChargeBreak).Training.Signature
            with { Stamina = 24 };
        GeneralSkill fog = world.GeneralStatsFor(army, equipSignature: false).Skills.Single(skill => skill.Kind == GeneralSkillKind.Fog)
            with { Stamina = 36 };
        const OpeningPressure all = OpeningPressure.CavalryCharge | OpeningPressure.EnemyFire | OpeningPressure.ShakenAllies;
        var budget = new TechniqueOpeningBudget(counter.Stamina, fog.Stamina, capacity);

        Assert.Equal(new TechniqueOpeningReadiness(OpeningPressure.CavalryCharge | OpeningPressure.EnemyFire, OpeningPressure.None, 2),
            CampaignBattles.AssessOpeningReadiness(all, counter, fog, budget, withRally: false));
        Assert.Equal(new TechniqueOpeningReadiness(enemyAvailable | OpeningPressure.ShakenAllies, delayed, immediate),
            CampaignBattles.AssessOpeningReadiness(all, counter, fog, budget, withRally: true));
        Assert.Equal(new TechniqueOpeningRecovery(0, 0, null, 0),
            CampaignBattles.AssessOpeningRecovery(all, counter, fog, budget, withRally: false));
        Assert.Equal(new TechniqueOpeningRecovery(fireSeconds, 0, 0, bothSeconds),
            CampaignBattles.AssessOpeningRecovery(all, counter, fog, budget, withRally: true));
        Assert.Equal(new TechniqueOpeningRecovery(fireSeconds, null, null, null),
            CampaignBattles.AssessOpeningRecovery(OpeningPressure.EnemyFire, counter, fog, budget, withRally: true));

        GeneralSkill unaffordable = fog with { Stamina = capacity + 1 };
        var unaffordableBudget = budget with { SecondCost = unaffordable.Stamina };
        Assert.Equal(new TechniqueOpeningRecovery(null, 0, 0, null),
            CampaignBattles.AssessOpeningRecovery(all, counter, unaffordable, unaffordableBudget, withRally: true));
    }

    [Theory]
    [InlineData(19)]
    [InlineData(31)]
    [InlineData(73)]
    public void ProtectingAndTreatingTheLineIsRecommendedUnderSustainedEnemyFire(int seed)
    {
        var (world, army, foe, commander) = Fixture(seed);
        Soul soul = world.SoulOf(commander.Id)!;
        soul.Facets[(int)Facet.Courage] = 0;
        soul.Facets[(int)Facet.Compassion] = 95;
        soul.Facets[(int)Facet.Temperance] = 75;
        foreach ((string discipline, string lesson) in new[] { ("medicine", "herb_lore"), ("smithing", "forge_coat") })
        {
            int skill = world.SkillIndex(ContentId.Parse($"core:skill/{discipline}"));
            world.LifeOrNew(commander).Practice[skill] = LifeRecord.LevelPractice[2] - 1;
            world.PerformActivity(commander, world.ActivityList.Single(activity => activity.Id.Name == lesson));
        }
        army.Squads.Clear();
        army.Squads.Add(new ArmySquad(ContentId.Parse("core:unit/hanmoe_infantry"), 48));
        foe.Squads.Clear();
        foe.Squads.Add(new ArmySquad(ContentId.Parse("core:unit/cheonwon_infantry"), 72));
        foe.Squads.Add(new ArmySquad(ContentId.Parse("core:unit/cheonwon_archer"), 24));
        army.Node = foe.Node = -1;
        int open = world.LandRegions.First(region => world.RegionData(region).Terrain == Terrain.Plain);
        PendingBattle battle = BattleWithChargeDivisor(world, army, foe, open, divisor: 1);
        ulong encounterSeed = CampaignBattles.SeedFor(world.Seed, battle);
        TechniqueBriefing briefing = CampaignBattles.BriefTechniques(world, battle, army)!;
        Assert.Contains(briefing.Signatures, entry => entry.Training.Signature.Kind == GeneralSkillKind.FieldAid);
        Assert.Contains(briefing.Signatures, entry => entry.Training.Signature.Kind == GeneralSkillKind.Bulwark);
        Assert.True(world.FitsTechniqueChoice(army, briefing.Recommended));
        Assert.Equal(TechniquePairFit.ProtectAndTreat, briefing.RecommendedPairFit);
        BattleSetup full = CampaignBattles.Setup(world, battle, encounterSeed);
        BattleSetup scaled = CampaignBattles.ScaledSetup(world, battle, encounterSeed, 2);
        var skills = full.Generals[0].Stats!.Skills;
        Assert.Equal(skills, scaled.Generals[0].Stats!.Skills);
        Assert.Contains(skills, skill => skill.Kind == GeneralSkillKind.Bulwark);
        Assert.Contains(skills, skill => skill.Kind == GeneralSkillKind.FieldAid);

        var ordinaryBudget = briefing.OpeningBudgetOf(skills[0], skills[1]);
        Assert.Equal(0, ordinaryBudget.Shortfall(withRally: false));
        Assert.True(ordinaryBudget.Shortfall(withRally: true) > 0);
        Assert.Equal(2, ordinaryBudget.RecoverySeconds(withRally: true));
        Assert.NotEqual(briefing.Recommended, briefing.RallyRecommended);
        Assert.True(world.FitsTechniqueChoice(army, briefing.RallyRecommended));
        var rallyChoice = CampaignBattles.DeploymentStats(world, battle, army, briefing.RallyRecommended).Skills;
        Assert.Equal(0, briefing.OpeningBudgetOf(rallyChoice[0], rallyChoice[1]).Shortfall(withRally: true));
        Assert.Contains(rallyChoice, skill => skill.Kind == GeneralSkillKind.FieldAid);
        var field = BattleWorld.Create(CampaignBattles.Setup(world, battle, encounterSeed, technique: briefing.RallyRecommended));
        General captain = field.Generals[0];
        Assert.Equal(Fix64.FromInt(briefing.MaxStamina), captain.Stamina);
        OpenWithRally(field);
        Assert.True(captain.RallyCooldown > 0);
        Assert.Equal(1, captain.TechniqueTallyAt(0).Casts);
        Assert.Equal(1, captain.TechniqueTallyAt(1).Casts);
        BattleWorld standardField = BattleWorld.Create(full);
        OpenWithRally(standardField);
        Assert.Equal(1, standardField.Generals[0].TechniqueTallyAt(0).Casts);
        Assert.Equal(0, standardField.Generals[0].TechniqueTallyAt(1).Casts);
        Assert.Equal(briefing.RallyRecommended, CampaignBattles.BriefTechniques(world, battle, army)!.RallyRecommended);

        static void OpenWithRally(BattleWorld field) => field.Advance([new GeneralInputCommand
        {
            Tick = field.Tick, PlayerId = 0, Sequence = 0, GeneralId = field.Generals[0].Id,
            Buttons = GeneralButtons.Rally | GeneralButtons.Skill1 | GeneralButtons.Skill2, Aim = FixVec2.UnitX,
        }]);

        Fix64 spirit = army.Morale;
        ArmySquad originalLine = army.Squads[0];
        army.Squads[0] = new ArmySquad(ContentId.Parse("core:unit/dueok_fireisles_infantry"), originalLine.Count);
        army.Morale = Fix64.Zero;
        TechniqueBriefing shaken = CampaignBattles.BriefTechniques(world, battle, army)!;
        Assert.True(shaken.Context.Ally.BelowMoralePercent(BattleWorld.WaveringMorale) >= 20);
        Assert.NotEqual(shaken.Recommended, shaken.RallyRecommended);
        Assert.Equal(shaken.RallyRecommended, CampaignBattles.RecommendTechnique(world, battle, army));
        army.Morale = spirit;
        army.Squads[0] = originalLine;

        GeneralSkill ward = skills.Single(skill => skill.Kind == GeneralSkillKind.Bulwark);
        GeneralSkill fog = BattleSetup.GeneralStatsOf(Content.Value, Cheonwon).Skills.Single(skill => skill.Kind == GeneralSkillKind.Fog);
        Assert.Equal(TechniquePairFit.Independent, briefing.PairFitOf(ward, fog));
        foe.Squads.Add(new ArmySquad(ContentId.Parse("core:unit/cheonwon_archer"), 40));
        PendingBattle clear = Enumerable.Range(1, 256).Select(id => battle with { Id = id })
            .First(test => WeatherRules.Draw(CampaignBattles.SeedFor(world.Seed, test), world.CurrentSeason?.Weather) == BattleWeather.Clear);
        TechniqueBriefing archery = CampaignBattles.BriefTechniques(world, clear, army)!;
        Assert.Equal(TechniquePairFit.WardAndObscure, archery.PairFitOf(ward, fog));
        Assert.Equal(TechniquePairFit.WardAndObscure, archery.PairFitOf(fog, ward));

        foe.Squads.RemoveRange(1, 2);
        Assert.Equal(TechniquePairFit.Independent, CampaignBattles.BriefTechniques(world, battle, army)!.RecommendedPairFit);
    }

    [Theory]
    [InlineData(19)]
    [InlineData(31)]
    [InlineData(73)]
    public void ClearAndWetFieldsChangeChargeAdviceWhileSmallThreatsStayVisible(int seed)
    {
        var (world, army, foe, commander) = Fixture(seed);
        LearnThree(world, commander);
        army.Node = foe.Node = -1;
        army.Squads.Clear();
        army.Squads.Add(new ArmySquad(ContentId.Parse("core:unit/hanmoe_infantry"), 48));
        foe.Squads.Clear();
        foe.Squads.Add(new ArmySquad(ContentId.Parse("core:unit/cheonwon_cavalry"), 18));
        foe.Squads.Add(new ArmySquad(ContentId.Parse("core:unit/cheonwon_infantry"), 22));
        int open = world.LandRegions.First(region => world.RegionData(region).Terrain == Terrain.Plain);
        PendingBattle dry = BattleWithChargeDivisor(world, army, foe, open, divisor: 1);
        PendingBattle wet = BattleWithChargeDivisor(world, army, foe, open, divisor: 2);

        var dryBrief = CampaignBattles.BriefTechniques(world, dry, army)!;
        var wetBrief = CampaignBattles.BriefTechniques(world, wet, army)!;
        Assert.Equal(ChargeBreak, dryBrief.Recommended.SignaturePath);
        Assert.NotEqual(ChargeBreak, wetBrief.Recommended.SignaturePath);
        Assert.Equal(TechniqueFit.WeatherDampenedCharge, wetBrief.Signatures.Single(option => option.Path == ChargeBreak).Fit);
        Assert.Equal((40, 0, 18, 0), (wetBrief.Enemy.Total, wetBrief.Enemy.Ranged, wetBrief.Enemy.Charging, wetBrief.Enemy.Garrison));
        GeneralSkill chargeBreak = dryBrief.Signatures.Single(option => option.Path == ChargeBreak).Training.Signature;
        Assert.Equal(OpeningPressure.CavalryCharge, dryBrief.OpeningCoverageOf(chargeBreak, null).Covered);
        Assert.Equal(OpeningPressure.None, wetBrief.OpeningCoverageOf(chargeBreak, null).Pressures);
        Assert.Equal(0, dryBrief.OpeningRecoveryOf(chargeBreak, null).CavalryCharge);
        Assert.Null(wetBrief.OpeningRecoveryOf(chargeBreak, null, withRally: true).CavalryCharge);

        army.Squads.Add(new ArmySquad(ContentId.Parse("core:unit/hanmoe_archer"), 32));
        Assert.Equal(TechniqueFit.ProtectArchersFromCharge, CampaignBattles.BriefTechniques(world, dry, army)!
            .Signatures.Single(option => option.Path == ChargeBreak).Fit);

        foe.Squads.Clear();
        foe.Squads.Add(new ArmySquad(ContentId.Parse("core:unit/cheonwon_cavalry"), 1));
        foe.Squads.Add(new ArmySquad(ContentId.Parse("core:unit/cheonwon_archer"), 1));
        foe.Squads.Add(new ArmySquad(ContentId.Parse("core:unit/cheonwon_infantry"), 400));
        var sparse = CampaignBattles.BriefTechniques(world, dry, army)!;
        Assert.Equal((402, 1, 1), (sparse.Enemy.Total, sparse.Enemy.Ranged, sparse.Enemy.Charging));
        Assert.Equal(OpeningPressure.None, sparse.OpeningCoverageOf(null, null).Pressures);
        Assert.Equal(TechniqueFit.OpenGroundCavalry, sparse.Signatures.Single(option => option.Path == ChargeBreak).Fit);
        Assert.DoesNotContain(sparse.Signatures, option => option.Training.Signature.Kind == GeneralSkillKind.Fog && option.Fit == TechniqueFit.NoArchers);
        Assert.NotEqual(ChargeBreak, sparse.Recommended.SignaturePath);
    }

    [Theory]
    [InlineData(19)]
    [InlineData(31)]
    [InlineData(73)]
    public void OpeningMoraleFavorsEitherRallyingOrBreakingTheOtherLineAndShowsWhatItReplaces(int seed)
    {
        var (world, army, foe, commander) = Fixture(seed);
        Soul soul = world.SoulOf(commander.Id)!;
        soul.Facets[(int)Facet.Honor] = 99;
        soul.Facets[(int)Facet.Sociability] = 95;
        foreach ((string name, string lesson) in new[] { ("letters", "copy_scrolls"), ("performance", "busk") })
        {
            int skill = world.SkillIndex(ContentId.Parse($"core:skill/{name}"));
            world.LifeOrNew(commander).Practice[skill] = LifeRecord.LevelPractice[2];
            world.PerformActivity(commander, world.ActivityList.Single(activity => activity.Id.Name == lesson));
        }

        var infantry = ContentId.Parse("core:unit/dueok_fireisles_infantry");
        army.Squads.Clear();
        army.Squads.Add(new ArmySquad(infantry, 56));
        foe.Squads.Clear();
        foe.Squads.Add(new ArmySquad(infantry, 56));
        int region = world.LandRegions.First(where => world.RegionData(where).Terrain == Terrain.Plain);
        var battle = Enumerable.Range(1, 256).Select(id => new PendingBattle(id, army.Id, foe.Id, region, world.Tick))
            .First(pending => WeatherRules.Draw(CampaignBattles.SeedFor(world.Seed, pending), world.CurrentSeason?.Weather) == BattleWeather.Clear);
        ulong encounterSeed = CampaignBattles.SeedFor(world.Seed, battle);

        army.Morale = Fix64.FromInt(10);
        foe.Morale = Fix64.FromInt(95);
        TechniqueBriefing rally = CampaignBattles.BriefTechniques(world, battle, army)!;
        Assert.Equal(TechniqueFit.RallyShakenTroops, rally.Signatures.Single(entry => entry.Path == Banner).Fit);
        Assert.Equal(TechniqueFit.GeneralUse, rally.Signatures.Single(entry => entry.Path == Echo).Fit);
        GeneralSkill fervour = rally.CultureSkills.Single(skill => skill.Kind == GeneralSkillKind.Fervour);
        GeneralSkill banner = rally.Signatures.Single(entry => entry.Path == Banner).Training.Signature;
        Assert.Equal(TechniquePairFit.Independent, rally.PairFitOf(banner, fervour));
        Assert.Equal(Banner, rally.Recommended.SignaturePath);
        Assert.Equal(OpeningPressure.ShakenAllies, rally.OpeningCoverageOf(null, null).Uncovered);
        Assert.Equal(OpeningPressure.ShakenAllies, rally.OpeningCoverageOf(banner, null).Covered);
        Assert.Equal(OpeningPressure.ShakenAllies, rally.OpeningCoverageOf(null, null, withRally: true).Covered);
        BattleWorld rallyField = BattleWorld.Create(CampaignBattles.Setup(world, battle, encounterSeed));
        Assert.All(rallyField.Squads.Where(squad => squad.Side == 0), squad => Assert.True(squad.Morale.FloorToInt() < 50));
        Assert.Contains(rallyField.Generals[0].Stats.Skills, skill => skill.Kind == GeneralSkillKind.Bind);

        army.Morale = Fix64.FromInt(95);
        foe.Morale = Fix64.FromInt(10);
        TechniqueBriefing pressure = CampaignBattles.BriefTechniques(world, battle, army)!;
        Assert.Equal(TechniqueFit.GeneralUse, pressure.Signatures.Single(entry => entry.Path == Banner).Fit);
        SignatureDeployment echoOnFoot = pressure.Signatures.Single(entry => entry.Path == Echo);
        Assert.Equal(TechniqueFit.BreakUnsteadyLine, echoOnFoot.Fit);
        Assert.Equal(Echo, pressure.Recommended.SignaturePath);
        Assert.Equal(TechniquePairFit.BreakAndPress, pressure.RecommendedPairFit);
        Assert.Equal(TechniquePairFit.BreakAndPress, pressure.PairFitOf(fervour, echoOnFoot.Training.Signature));
        Assert.Equal(TechniquePairFit.BreakAndPress, pressure.PairFitOf(echoOnFoot.Training.Signature, fervour));
        // A manually selected pair can expose redundancy even while the recommendation favors another combination.
        Assert.Equal(TechniquePairFit.OverlappingRallies, pressure.PairFitOf(banner, fervour));
        Assert.Equal(TechniquePairFit.Independent, pressure.PairFitOf(banner, null));
        BattleSetup pressured = CampaignBattles.ScaledSetup(world, battle, encounterSeed, 2);
        Assert.Equal(pressure.MaxStamina, pressured.Generals[0].Stats!.MaxStamina);
        Assert.Collection(pressured.Generals[0].Stats!.Skills, skill => Assert.Equal(GeneralSkillKind.Fervour, skill.Kind),
            skill => Assert.Equal(GeneralSkillKind.Terror, skill.Kind));

        foe.Squads.Clear();
        foe.Squads.Add(new ArmySquad(ContentId.Parse("core:unit/dueok_fireisles_archer"), 56));
        TechniqueBriefing ranged = CampaignBattles.BriefTechniques(world, battle, army)!;
        SignatureDeployment echo = ranged.Signatures.Single(entry => entry.Path == Echo);
        Assert.Equal(GeneralSkillKind.Fog, echo.Training.Replaces?.Kind);
        Assert.Equal(TechniqueFit.ExposedArchers, echo.ReplacedFit);
        Assert.Equal(TechniquePairFit.Independent, ranged.PairFitOf(fervour, echo.Training.Signature));
        Assert.Equal(Echo, ranged.Recommended.SignaturePath);
        Assert.Equal(0, ranged.Recommended.SignatureSlot);
        var bows = CampaignBattles.DeploymentStats(world, battle, army).Skills;
        Assert.Equal(GeneralSkillKind.Terror, bows[0].Kind);
        Assert.Equal(GeneralSkillKind.Fog, bows[1].Kind);
    }

    [Fact]
    public void AnExistingTacticCannotBeDuplicatedAndAnEmptySlotFillsFirst()
    {
        var standard = BattleSetup.GeneralStatsOf(Content.Value, Hanmoe).Skills;
        GeneralSkill fog = standard[1];
        GeneralSkill aid = Content.Value.SkillPathList.Single(path => path.Id == Medic).Technique!.Skill;
        Assert.False(CampaignWorld.CanPlaceSignature(standard, fog, 0));
        Assert.True(CampaignWorld.CanPlaceSignature(standard, fog, 1));
        Assert.False(CampaignWorld.CanPlaceSignature([standard[0]], aid, 0));
        Assert.True(CampaignWorld.CanPlaceSignature([standard[0]], aid, 1));
    }

    private static PendingBattle BattleWithChargeDivisor(CampaignWorld world, Army army, Army foe, int region, int divisor) =>
        Enumerable.Range(1, 256).Select(id => new PendingBattle(id, army.Id, foe.Id, region, world.Tick))
            .First(battle => WeatherRules.ChargeDivisor(WeatherRules.Draw(CampaignBattles.SeedFor(world.Seed, battle),
                world.CurrentSeason?.Weather)) == divisor);

    [Theory]
    [InlineData(19, 0)]
    [InlineData(31, 1)]
    [InlineData(73, 0)]
    [InlineData(73, 1)]
    public void EnemyCommanderWaitsForAnApproachingMountedFormationBeforeDisruptingIt(int seed, int slot)
    {
        GeneralSkill skill = Content.Value.SkillPathList.Single(path => path.Id == ChargeBreak).Technique!.Skill;
        GeneralStats baseline = BattleSetup.GeneralStatsOf(Content.Value, Hanmoe);
        GeneralSkill fog = baseline.Skills[1];
        var stats = baseline with { Skills = slot == 0 ? [skill, fog] : [fog, skill] };
        GeneralButtons charge = slot == 0 ? GeneralButtons.Skill1 : GeneralButtons.Skill2;
        var setup = new BattleSetup(Content.Value, (ulong)seed,
            new ArmySetup(0, Cheonwon, [new SquadSetup(ContentId.Parse("core:unit/cheonwon_cavalry"), 16, FixVec2.FromInts(106, 101), Fix64.Pi)]),
            new ArmySetup(1, Hanmoe, [new SquadSetup(ContentId.Parse("core:unit/hanmoe_infantry"), 16, FixVec2.FromInts(100, 101), Fix64.Zero)]),
            [new GeneralSetup(1, 1, FixVec2.FromInts(100, 100), Fix64.Zero, stats)],
            field: Battlefield.Flat(200), weather: BattleWeather.Clear);
        var sim = new Simulation<BattleWorld>(BattleWorld.Create(setup));
        var ai = new BattleAi(1, 1, (ulong)seed);
        Squad cavalry = sim.World.Squads[0];
        General commander = sim.World.Generals.Single();
        CommanderTechniqueTests.StageCharge(sim.World, cavalry, commander, Fix64.Half);
        cavalry.Order = SquadOrderKind.Hold;
        Assert.False(ai.Think(sim.World).OfType<GeneralInputCommand>().Single().Buttons.HasFlag(charge));
        cavalry.Order = SquadOrderKind.MoveTo;
        Assert.Equal(new ChargeImpactForecast(0, true), sim.World.PreviewChargeImpact(commander, skill, cavalry));
        var cast = ai.Think(sim.World).OfType<GeneralInputCommand>().Single();
        Assert.True(cast.Buttons.HasFlag(charge));
        sim.Submit(cast);
        sim.Step();
        Assert.True(cavalry.ChargeBreakTicks > 0);
        Assert.Equal(0, sim.World.Squads[1].ChargeBreakTicks);
        Assert.Equal(1, commander.TechniqueTallyAt(slot).ChargeHitsWeakened);
        Assert.Equal(1, Assert.Single(CampaignBattles.TechniquePracticeOf(sim.World, false)).Points);
    }

    [Theory]
    [InlineData(19, 0)]
    [InlineData(31, 1)]
    [InlineData(73, 0)]
    public void ACommanderCanDisruptAChargeThenTreatTheWoundedUsingBothLearnedSkills(int seed, int chargeSlot)
    {
        var (world, army, foe, commander) = Fixture(seed);
        LearnThree(world, commander);
        int open = world.LandRegions.First(region => world.RegionData(region).Terrain == Terrain.Plain);
        PendingBattle battle = BattleWithChargeDivisor(world, army, foe, open, 1);
        foe.Squads.Clear();
        foe.Squads.Add(new ArmySquad(ContentId.Parse("core:unit/cheonwon_cavalry"), 96));
        BattleTechniqueChoice suggested = Assert.IsType<BattleTechniqueChoice>(CampaignBattles.RecommendTechnique(world, battle, army));
        Assert.Equal(ChargeBreak, suggested.SignaturePath);
        Assert.NotNull(suggested.SecondSignaturePath);
        var direct = CampaignBattles.Setup(world, battle, (ulong)seed);
        var scaled = CampaignBattles.ScaledSetup(world, battle, (ulong)seed, 2);
        Assert.Equal(direct.Generals[0].Stats!.Skills, scaled.Generals[0].Stats!.Skills);

        foe.Squads.Clear();
        foe.Squads.Add(new ArmySquad(ContentId.Parse("core:unit/cheonwon_archer"), 96));
        var archers = CampaignBattles.DeploymentStats(world, battle, army).Skills;
        Assert.Contains(archers, skill => skill.Kind == GeneralSkillKind.Fog);
        Assert.DoesNotContain(archers, skill => skill.Kind == GeneralSkillKind.BreakCharge);

        var reversed = new BattleTechniqueChoice(army.Id, true, Medic, chargeSlot, ChargeBreak);
        Assert.Equal(GeneralSkillKind.FieldAid, CampaignBattles.DeploymentStats(world, battle, army, reversed).Skills[chargeSlot].Kind);
        var choice = Assert.IsType<BattleTechniqueChoice>(world.ChooseDeploymentSlot(army, chargeSlot, ChargeBreak, Medic, ChargeBreak));
        Assert.Equal(new BattleTechniqueChoice(army.Id, true, ChargeBreak, chargeSlot, Medic), choice);
        Assert.True(world.FitsTechniqueChoice(army, choice));
        var moved = Assert.IsType<BattleTechniqueChoice>(world.ChooseDeploymentSlot(army, chargeSlot, Medic, null, Medic));
        Assert.Equal(chargeSlot, moved.SignatureSlot);
        Assert.Null(moved.SecondSignaturePath);
        Assert.Null(world.ChooseDeploymentSlot(army, 2, ChargeBreak, null, null));
        Assert.False(world.FitsTechniqueChoice(army, choice with { SecondSignaturePath = ChargeBreak }));
        Assert.False(world.FitsTechniqueChoice(army, choice with { SecondSignaturePath = Banner }));
        Assert.False(world.FitsTechniqueChoice(army, choice with { SignatureSlot = null }));
        GeneralStats stats = CampaignBattles.DeploymentStats(world, battle, army, choice);

        var setup = new BattleSetup(Content.Value, (ulong)seed,
            new ArmySetup(0, Cheonwon, [new SquadSetup(ContentId.Parse("core:unit/cheonwon_cavalry"), 16, FixVec2.FromInts(106, 101), Fix64.Pi)]),
            new ArmySetup(1, Hanmoe, [new SquadSetup(ContentId.Parse("core:unit/hanmoe_infantry"), 16, FixVec2.FromInts(100, 101), Fix64.Zero)]),
            [new GeneralSetup(1, 1, FixVec2.FromInts(100, 100), Fix64.Zero, stats)],
            field: Battlefield.Flat(200), weather: BattleWeather.Clear);
        var sim = new Simulation<BattleWorld>(BattleWorld.Create(setup));
        var ai = new BattleAi(1, 1, (ulong)seed);
        Squad cavalry = sim.World.Squads[0], infantry = sim.World.Squads[1];
        CommanderTechniqueTests.StageCharge(sim.World, cavalry, sim.World.Generals.Single(), Fix64.Half);
        var cast = ai.Think(sim.World).OfType<GeneralInputCommand>().Single();
        Assert.True(cast.Buttons.HasFlag(chargeSlot == 0 ? GeneralButtons.Skill1 : GeneralButtons.Skill2));
        sim.Submit(cast);
        sim.Step();
        Assert.True(cavalry.ChargeBreakTicks > 0);

        cavalry.Order = SquadOrderKind.Hold;
        int hp = sim.World.UnitTypeOf(infantry).Stats.Hp;
        sim.World.SetHpForTests(infantry.FirstSoldier, hp / 2);
        sim.World.SetHpForTests(infantry.FirstSoldier + 1, hp / 2);
        cast = ai.Think(sim.World).OfType<GeneralInputCommand>().Single();
        Assert.True(cast.Buttons.HasFlag(chargeSlot == 0 ? GeneralButtons.Skill2 : GeneralButtons.Skill1));
        sim.Submit(cast);
        sim.Step();
        Assert.Equal(2, sim.World.Generals.Single().TechniqueTallyAt(1 - chargeSlot).SevereWoundsCleared);
    }

    [Theory]
    [InlineData(19)]
    [InlineData(31)]
    [InlineData(73)]
    public void StationedNpcCommandersBuildTheirRepertoireThroughPractice(int seed)
    {
        var (world, army, _, commander) = Fixture(seed);
        army.Node = world.LandRegions.First(world.HasTown);
        commander.Region = army.Node;
        commander.Silver = 100;
        for (int visit = 0; visit < 20; visit++)
            world.PractiseNpcCommander(commander);
        Assert.True(world.LearnedTechniquesOf(commander).Count() >= 2);
    }

    [Theory]
    [InlineData(19UL)]
    [InlineData(73UL)]
    public void AReturningCommanderCanCompareAnActivityWithTheLocalSchool(ulong seed)
    {
        CampaignWorld world = CampaignWorld.Create(CampaignSetup.FromScenario(Content.Value, CampaignSetup.DefaultScenario, seed));
        Army army = world.Armies.First(item => item.Faction == 0 && item.General >= 0);
        Character hero = world.CharacterById(army.General)!;
        world.Advance([new ClaimHeroCommand
        {
            Tick = world.Tick, PlayerId = CampaignWorld.HeroPlayerId(hero.Id), Sequence = 0, CharacterId = hero.Id,
        }]);
        Soul soul = world.SoulOf(hero.Id)!;
        Array.Clear(soul.Facets);
        soul.Facets[(int)Facet.Compassion] = 95;
        var medicine = ContentId.Parse("core:skill/medicine");
        int skill = world.SkillIndex(medicine);
        ActivityDef herbs = world.ActivityList.Single(activity => activity.Id.Name == "herb_lore");
        world.LifeOrNew(hero).Practice[skill] = LifeRecord.LevelPractice[2] - 1;
        world.PerformActivity(hero, herbs);
        world.LifeOrNew(hero).BusyUntil = world.Tick;
        GeneralTraining training = world.LearnedTechniquesOf(hero).Single(entry => entry.Path == Medic).Training;
        hero.Silver = 500;
        int hallIndex = world.DojoIndexOf(ContentId.Parse("core:dojo/solbaram_grove_school"));
        int town = world.LandRegions.First(region => world.DojosAt(region).Contains(hallIndex)
            && world.ActivityOfferedAt(hero, herbs, region));
        hero.Region = town;
        army.Node = town;

        var choices = world.LocalPracticeOptions(hero, training);
        LocalTechniquePractice lesson = Assert.Single(choices, offer => offer.Lesson == herbs);
        LocalTechniquePractice school = Assert.Single(choices, offer => offer.Hall is not null);
        DojoDef hall = world.DojoDefs[hallIndex];
        Assert.Equal((herbs.Hours, herbs.Cost, training.PreviewPractice(herbs)), (lesson.Duration, lesson.Cost, lesson.Progress));
        Assert.Equal((hall, CampaignWorld.DojoDays(hero, hall), CampaignWorld.DojoFee(hero, hall), CampaignWorld.DojoGain(hero, hall)),
            (school.Hall, school.Duration, school.Cost, school.AbilityGain));
        Assert.Equal(world.DojoPracticeOf(hero, hall)!.Value.Points, school.Progress.MinimumGain);
        Assert.True(school.Progress.MinimumGain > lesson.Progress.MaximumGain);
        Assert.All(choices.Where(offer => offer.Lesson is not null), offer =>
        {
            Assert.Null(world.ActivityObstacle(hero, offer.Lesson!));
            if (offer.Lesson!.Check is { } check)
                Assert.Equal(world.CheckChance(hero, check), offer.CheckChance);
        });

        hero.Silver = school.Cost - 1;
        Assert.DoesNotContain(world.LocalPracticeOptions(hero, training), offer => offer.Hall is not null);
        hero.Silver = 500;
        world.Advance([new TrainAtDojoCommand
        {
            Tick = world.Tick, PlayerId = CampaignWorld.HeroPlayerId(hero.Id), Sequence = 1, Dojo = hallIndex,
        }]);
        DojoCourse course = Assert.IsType<DojoCourse>(world.CourseOf(hero.Id));
        Assert.Equal((hall.Id, town, school.Duration), (course.Dojo, course.Region, course.DueDay - course.StartDay));
        Assert.DoesNotContain(world.LocalPracticeOptions(hero, training), offer => offer.Hall is not null);
    }

    private static (CampaignWorld World, Army Mine, Army Enemy, Character Commander) Fixture(int seed)
    {
        CampaignWorld world = CampaignWorld.Create(CampaignSetup.BorderWar(Content.Value, (ulong)seed, Hanmoe, Cheonwon));
        Army army = world.Armies.First(army => army.Faction == 0 && army.General >= 0);
        Army foe = world.Armies.First(army => army.Faction == 1 && army.General >= 0);
        Character commander = world.CharacterById(army.General)!;
        Soul soul = world.SoulOf(commander.Id)!;
        Array.Fill(soul.Facets, (sbyte)0);
        soul.Tempered = true;
        soul.Facets[(int)Facet.Courage] = 95;
        soul.Facets[(int)Facet.Compassion] = 75;
        return (world, army, foe, commander);
    }

    private static void LearnThree(CampaignWorld world, Character commander)
    {
        foreach ((string skill, string lesson, int level) in new[]
        {
            ("arms", "drill_arms", 3), ("hunting", "hunt", 2), ("medicine", "herb_lore", 2),
        })
        {
            world.LifeOrNew(commander).Practice[world.SkillIndex(ContentId.Parse($"core:skill/{skill}"))] = LifeRecord.LevelPractice[level] - 1;
            world.PerformActivity(commander, world.ActivityList.Single(activity => activity.Id.Name == lesson));
        }
    }
}
