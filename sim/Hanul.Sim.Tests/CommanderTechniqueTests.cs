using Hanul.Sim.Battle;
using Hanul.Sim.Battle.Ai;
using Hanul.Sim.Campaign;
using Hanul.Sim.Content;
using Hanul.Sim.Core;
using Hanul.Sim.Numerics;
using Hanul.Sim.Serialization;
using Xunit;

namespace Hanul.Sim.Tests;

public sealed class CommanderTechniqueTests
{
    private static readonly Lazy<ContentDatabase> Content = new(() => ContentDatabase.LoadDirectory(RepoPaths.ContentRoot));
    private static readonly ContentId Hanmoe = ContentId.Parse("core:culture/hanmoe");
    private static readonly ContentId Cheonwon = ContentId.Parse("core:culture/cheonwon");
    private static readonly ContentId Infantry = ContentId.Parse("core:unit/hanmoe_infantry");
    private static readonly ContentId Archer = ContentId.Parse("core:unit/cheonwon_archer");
    private static readonly ContentId Cavalry = ContentId.Parse("core:unit/cheonwon_cavalry");

    [Fact]
    public void OnlyWoundedFriendlyFightersInRangeReceiveFieldAid()
    {
        var sim = new Simulation<BattleWorld>(BattleWorld.Create(Setup(Skill(GeneralSkillKind.FieldAid), 31, BattleWeather.Clear)));
        Squad near = sim.World.Squads[0];
        Squad far = sim.World.Squads[1];
        Squad enemy = sim.World.Squads[2];
        General general = sim.World.Generals[0];
        int full = sim.World.UnitTypeOf(near).Stats.Hp;
        GeneralSkill skill = general.Stats.Skills[0];
        Assert.Equal((false, false, true), sim.World.PreviewFormationSkill(general, skill, near));
        Assert.Equal(default, sim.World.PreviewFieldAid(general, skill, near));
        sim.World.SetHpForTests(near.FirstSoldier, full - skill.Power - 2);
        sim.World.SetHpForTests(near.FirstSoldier + 1, full - 1);
        sim.World.SetHpForTests(far.FirstSoldier, full - skill.Power);
        int enemyHp = sim.World.UnitTypeOf(enemy).Stats.Hp - skill.Power;
        sim.World.SetHpForTests(enemy.FirstSoldier, enemyHp);
        Assert.Equal((true, false, true), sim.World.PreviewFormationSkill(general, skill, near));
        Assert.Equal(new FieldAidEffect(skill.Power + 1, 2, 0), sim.World.PreviewFieldAid(general, skill, near));
        Assert.Equal(default, sim.World.PreviewFieldAid(general, skill, far));
        Assert.Equal(default, sim.World.PreviewFieldAid(general, skill, enemy));
        Assert.Equal(full - skill.Power - 2, sim.World.Soldiers[near.FirstSoldier].Hp);
        Assert.Contains(new BattleTechniqueUse(0, skill.Id, skill.Names, 0, 0, 0) { Profile = BattleTechniqueProfile.Of(skill) },
            CampaignBattles.Outcome(sim.World, 2).TechniqueUses);
        Cast(sim);
        Assert.Equal(full - 2, sim.World.Soldiers[near.FirstSoldier].Hp);
        Assert.Equal(full, sim.World.Soldiers[near.FirstSoldier + 1].Hp);
        Assert.Equal(full - skill.Power, sim.World.Soldiers[far.FirstSoldier].Hp);
        Assert.Equal(enemyHp, sim.World.Soldiers[enemy.FirstSoldier].Hp);
        Assert.Equal(new BattleAbilityTarget(near.Id, BattleAbilityEffect.Support, near.Anchor),
            Assert.Single(general.AbilityImpactAt(1)!.Targets));

        // A second attempt after the remaining injury is removed still counts as a cast.
        sim.World.SetHpForTests(near.FirstSoldier, full);
        general.SkillCooldowns[0] = 0;
        general.Stamina = Fix64.FromInt(general.Stats.MaxStamina);
        Cast(sim);
        var tally = new BattleTechniqueTally(2, 1, 1, 0, 0, skill.Power + 1, SoldiersTreated: 2);
        Assert.Equal(tally, general.TechniqueTallyAt(0));
        var snapshot = new SimWriter();
        sim.World.Save(snapshot);
        BattleWorld restored = BattleWorld.Create(Setup(skill, 31, BattleWeather.Clear));
        restored.Load(new SimReader(snapshot.WrittenMemory));
        Assert.Equal(tally, restored.Generals[0].TechniqueTallyAt(0));
        Assert.Equal(1, CampaignBattles.TechniquePracticePoints(skill.Kind, restored.Generals[0].TechniqueTallyAt(0)));
        Assert.Equal(new BattleTechniquePractice(0, skill.Id, 1), Assert.Single(CampaignBattles.TechniquePracticeOf(sim.World, false)));
        Assert.Equal(new BattleTechniquePractice(1, skill.Id, 1), Assert.Single(CampaignBattles.TechniquePracticeOf(sim.World, true)));
        var used = new BattleTechniqueUse(0, skill.Id, skill.Names, 2, 1, 0)
        {
            Profile = BattleTechniqueProfile.Of(skill),
            Effects = new BattleTechniqueEffects(1, 0, 0, 2, 0, 0, 0, 0),
        };
        Assert.Contains(used, CampaignBattles.Outcome(sim.World, 2).TechniqueUses);
        Assert.Contains(used with { Army = 1 }, CampaignBattles.Outcome(sim.World, 2, armyBOnLeft: true).TechniqueUses);
        for (int treatment = 0; treatment < 3; treatment++)
        {
            sim.World.SetHpForTests(near.FirstSoldier, full - 1);
            general.SkillCooldowns[0] = 0;
            general.Stamina = Fix64.FromInt(general.Stats.MaxStamina);
            Cast(sim);
        }
        Assert.Equal(4, general.TechniqueTallyAt(0).EffectiveCasts);
        Assert.Equal(new BattleTechniquePractice(0, skill.Id, 2), Assert.Single(CampaignBattles.TechniquePracticeOf(sim.World, false)));
        general.State = GeneralState.Down;
        Assert.Empty(CampaignBattles.TechniquePracticeOf(sim.World, false));
    }

    [Theory]
    [InlineData(31, BattleWeather.Clear, 2)]
    [InlineData(47, BattleWeather.Rain, 1)]
    [InlineData(73, BattleWeather.Snow, 2)]
    public void FieldAidClearsSeriousWoundsAndEarnsPracticeOnlyForTheRecoveryItAchieved(ulong seed, BattleWeather weather, int cleared)
    {
        GeneralSkill skill = Skill(GeneralSkillKind.FieldAid);
        BattleSetup setup = Setup(skill, seed, weather);
        var sim = new Simulation<BattleWorld>(BattleWorld.Create(setup));
        Squad near = sim.World.Squads[0];
        Squad far = sim.World.Squads[1];
        int threshold = sim.World.UnitTypeOf(near).Stats.Hp / 2;
        int farThreshold = sim.World.UnitTypeOf(far).Stats.Hp / 2;
        sim.World.SetHpForTests(near.FirstSoldier, threshold);
        sim.World.SetHpForTests(near.FirstSoldier + 1, threshold - skill.Power + (cleared == 2 ? 1 : 0));
        sim.World.SetHpForTests(near.FirstSoldier + 2, threshold - skill.Power);
        sim.World.SetHpForTests(far.FirstSoldier, farThreshold);

        General general = sim.World.Generals[0];
        Assert.Equal(new FieldAidEffect(skill.Power * 3, 3, cleared), sim.World.PreviewFieldAid(general, skill, near));
        Assert.Equal(cleared >= BattleWorld.FieldAidWoundsForDecisiveCast, sim.World.CanTriageSevereWounds(general, skill));
        Assert.Equal(new[] { 3, 1 }, CampaignBattles.Outcome(sim.World, 2).SevereWoundsA);
        Cast(sim);

        Assert.Equal(cleared, general.AbilityImpactAt(1)!.SevereWoundsCleared);
        BattleOutcome outcome = CampaignBattles.Outcome(sim.World, 2, armyBOnLeft: true);
        Assert.Empty(outcome.SevereWoundsA);
        Assert.Equal(new[] { 3 - cleared, 1 }, outcome.SevereWoundsB);
        Assert.Equal(new BattleTechniquePractice(1, skill.Id, cleared), Assert.Single(outcome.TechniquePractice));
        Assert.Equal(new BattleTechniqueEffects(1, 0, 0, 3, cleared, 0, 0, 0), Assert.Single(outcome.TechniqueUses).Effects);

        var writer = new SimWriter();
        sim.World.Save(writer);
        BattleWorld restored = BattleWorld.Create(setup);
        var reader = new SimReader(writer.WrittenMemory);
        restored.Load(reader);
        Assert.True(reader.EndOfData);
        Assert.Equal(general.TechniqueTallyAt(0), restored.Generals[0].TechniqueTallyAt(0));
        Assert.Equal(cleared, Assert.Single(CampaignBattles.TechniquePracticeOf(restored, false)).Points);
    }

    [Fact]
    public void FormationMetricsDeduplicateTargetsWithoutShowingHiddenUnits()
    {
        BattleWorld world = BattleWorld.Create(Setup(Skill(GeneralSkillKind.BreakCharge), 19, BattleWeather.Clear));
        Squad squad = world.Squads[2];
        var impact = new BattleAbilityImpact(world.Tick, null);
        impact.AffectFormation(squad, BattleAbilityEffect.Disrupt, visible: false);
        impact.AffectFormation(squad, BattleAbilityEffect.Mastery, visible: false);
        Assert.Empty(impact.Targets);
        Assert.Equal(1, impact.FormationsAffected);
        impact.AffectFormation(squad, BattleAbilityEffect.Disrupt);
        Assert.Single(impact.Targets);
        Assert.Equal(1, impact.FormationsAffected);
    }

    [Theory]
    [InlineData(31, BattleWeather.Clear)]
    [InlineData(47, BattleWeather.Rain)]
    [InlineData(73, BattleWeather.Snow)]
    public void TimedFormationSkillsWearOffEvenAfterSaving(ulong seed, BattleWeather weather)
    {
        foreach (GeneralSkillKind kind in new[] { GeneralSkillKind.Bulwark, GeneralSkillKind.BreakCharge })
        {
            GeneralSkill skill = Skill(kind);
            BattleSetup setup = Setup(skill, seed, weather);
            var sim = new Simulation<BattleWorld>(BattleWorld.Create(setup));
            General caster = sim.World.Generals[0];
            Squad target = sim.World.Squads[kind == GeneralSkillKind.Bulwark ? 0 : 2];
            Assert.Equal((true, false, true), sim.World.PreviewFormationSkill(caster, skill, target));
            Assert.False(sim.World.PreviewFormationSkill(caster, skill, sim.World.Squads[1]).Eligible);
            Assert.False(sim.World.PreviewFormationSkill(caster, skill, sim.World.Squads[3]).Eligible);
            Cast(sim);
            Assert.Equal(skill.Duration * SimClock.BattleTicksPerSecond, Duration(target, kind));
            Assert.Equal(target.Id, Assert.Single(caster.AbilityImpactAt(1)!.Targets).Subject);

            var snapshot = new SimWriter();
            sim.World.Save(snapshot);
            var restored = new Simulation<BattleWorld>(BattleWorld.Create(setup));
            restored.World.Load(new SimReader(snapshot.WrittenMemory));
            Assert.Equal(Duration(target, kind), Duration(restored.World.Squads[target.Id], kind));
            Assert.Equal(new BattleTechniqueTally(1, 1, 1, 0, 0, 0), restored.World.Generals[0].TechniqueTallyAt(0));
            restored.Run(skill.Duration * SimClock.BattleTicksPerSecond - 1);
            Assert.Equal(1, Duration(restored.World.Squads[target.Id], kind));
            restored.Step();
            Assert.Equal(0, Duration(restored.World.Squads[target.Id], kind));
        }
    }

    [Theory]
    [InlineData(31UL, BattleWeather.Clear)]
    [InlineData(47UL, BattleWeather.Rain)]
    [InlineData(73UL, BattleWeather.Snow)]
    public void TheAiWaitsForAnExposedArcherOrAnIncomingCharge(ulong seed, BattleWeather weather)
    {
        GeneralSkill fog = BattleSetup.GeneralStatsOf(Content.Value, Cheonwon).Skills
            .First(skill => skill.Kind == GeneralSkillKind.Fog) with { Radius = Fix64.FromInt(36) };
        GeneralSkill counter = Skill(GeneralSkillKind.BreakCharge);
        var sim = new Simulation<BattleWorld>(BattleWorld.Create(
            Setup(fog, seed, weather, secondSkill: counter, archers: true, field: Battlefield.Flat(200))));
        BattleWorld world = sim.World;
        var ai = new BattleAi(0, 0, seed);
        Squad horse = world.Squads[2];
        Squad archer = world.Squads[3];
        General general = world.Generals[0];

        horse.Order = SquadOrderKind.MoveTo;
        horse.TargetPosition = horse.Anchor + FixVec2.FromInts(10, 0);
        archer.Anchor = FixVec2.FromInts(129, 100);
        Assert.True(world.PreviewFormationSkill(general, fog, archer).Primary);
        Assert.False(world.IsImmediateCounterTarget(general, fog, archer));
        Assert.False(world.IsImmediateCounterTarget(general, counter, horse));
        Assert.Equal(GeneralButtons.None, PlannedTechnique(ai, world));

        archer.Anchor = FixVec2.FromInts(105, 100);
        archer.Hidden = true;
        Assert.False(world.IsImmediateCounterTarget(general, fog, archer));
        Assert.Equal(GeneralButtons.None, PlannedTechnique(ai, world));
        archer.Hidden = false;
        Assert.True(world.IsImmediateCounterTarget(general, fog, archer));
        Assert.Equal(GeneralButtons.Skill1, PlannedTechnique(ai, world));

        archer.BlindTicks = SimClock.BattleTicksPerSecond * 2;
        Assert.False(world.IsImmediateCounterTarget(general, fog, archer));
        Assert.Equal(GeneralButtons.None, PlannedTechnique(ai, world));
        archer.BlindTicks = 0;
        horse.TargetPosition = general.Position;
        StageCharge(world, horse, general, Fix64.Half);
        general.Stamina = Fix64.FromInt(Math.Max(fog.Stamina, counter.Stamina));
        Assert.True(world.IsImmediateCounterTarget(general, counter, horse));
        Assert.Equal(GeneralButtons.Skill2, PlannedTechnique(ai, world));

        sim.Submit(ai.Think(world).OfType<GeneralInputCommand>().Single());
        sim.Step();
        Assert.True(horse.ChargeBreakTicks > 0);
        Assert.Equal(0, archer.BlindTicks);
        Assert.Equal(1, general.TechniqueTallyAt(1).EffectiveCasts);
    }

    [Theory]
    [InlineData(31UL, BattleWeather.Clear)]
    [InlineData(47UL, BattleWeather.Rain)]
    [InlineData(73UL, BattleWeather.Snow)]
    public void FogWaitsForArchersToReloadAndLeavesArrowsAlreadyInFlight(ulong seed, BattleWeather weather)
    {
        GeneralSkill fog = BattleSetup.GeneralStatsOf(Content.Value, Cheonwon).Skills
            .First(skill => skill.Kind == GeneralSkillKind.Fog) with { Radius = Fix64.FromInt(36) };
        var sim = new Simulation<BattleWorld>(BattleWorld.Create(Setup(fog, seed, weather, archers: true)));
        BattleWorld world = sim.World;
        General general = world.Generals[0];
        Squad archer = world.Squads[3];
        var ai = new BattleAi(0, 0, seed);
        var soldiers = (Soldier[])typeof(BattleWorld).GetField("_soldiers",
            System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!.GetValue(world)!;
        for (int i = archer.FirstSoldier; i < archer.FirstSoldier + archer.SoldierCount; i++)
            soldiers[i].Cooldown = BattleWorld.RangedCooldownTicks;

        Assert.Equal(new FogShotForecast(BattleWorld.RangedCooldownTicks - 1, false), world.PreviewFogShot(general, fog, archer));
        Assert.False(world.IsImmediateCounterTarget(general, fog, archer));
        Assert.Equal(GeneralButtons.None, PlannedTechnique(ai, world));

        ref Soldier first = ref soldiers[archer.FirstSoldier];
        first.Cooldown = SimClock.BattleTicksPerSecond + 1;
        var briefFog = fog with { Duration = 1 };
        Assert.Equal(new FogShotForecast(SimClock.BattleTicksPerSecond, false), world.PreviewFogShot(general, briefFog, archer));
        Assert.True(world.IsImmediateCounterTarget(general, fog, archer));
        first.Cooldown--;
        Assert.Equal(new FogShotForecast(SimClock.BattleTicksPerSecond - 1, true), world.PreviewFogShot(general, briefFog, archer));
        Assert.Equal(GeneralButtons.Skill1, PlannedTechnique(ai, world));

        Projectile flying = AtSoldier(world, world.Squads[0].FirstSoldier) with { TotalTicks = 3, TicksLeft = 3 };
        InFlight(world).Add(flying);
        Cast(sim);
        Assert.True(archer.BlindTicks > 0);
        Assert.Contains(InFlight(world), arrow => arrow.ShooterId == flying.ShooterId && arrow.TicksLeft == 2);
    }

    [Theory]
    [InlineData(31UL, BattleWeather.Clear)]
    [InlineData(47UL, BattleWeather.Rain)]
    [InlineData(73UL, BattleWeather.Snow)]
    public void WardTurnsAnImminentVolleyIntoAReasonToProtectInsteadOfObscuringFutureShots(ulong seed, BattleWeather weather)
    {
        GeneralSkill ward = Skill(GeneralSkillKind.Bulwark);
        GeneralSkill fog = BattleSetup.GeneralStatsOf(Content.Value, Cheonwon).Skills
            .First(skill => skill.Kind == GeneralSkillKind.Fog) with { Radius = Fix64.FromInt(36) };
        BattleSetup setup = Setup(ward, seed, weather, secondSkill: fog, archers: true);
        var sim = new Simulation<BattleWorld>(BattleWorld.Create(setup));
        BattleWorld world = sim.World;
        General caster = world.Generals[0];
        Squad target = world.Squads[0];
        Squad archer = world.Squads[3];
        var ai = new BattleAi(0, 0, seed);
        Assert.True(world.IsImmediateCounterTarget(caster, fog, archer));
        Assert.Equal(GeneralButtons.Skill2, PlannedTechnique(ai, world));

        List<Projectile> shots = InFlight(world);
        Projectile first = AtSoldier(world, target.FirstSoldier);
        shots.Add(first);
        shots.Add(first with { Side = target.Side });
        shots.Add(first with { TargetEngineId = 0 });
        shots.Add(first with { TicksLeft = SimClock.BattleTicksPerSecond + 1 });
        Assert.Null(world.WardVolleyTicks(caster, ward, target));
        shots.Add(AtSoldier(world, target.FirstSoldier + 1));
        Assert.Equal(0, world.WardVolleyTicks(caster, ward, target));
        Assert.False(world.WouldWardIncomingVolley(caster, ward, world.Squads[1]));
        target.WardTicks = 2;
        Assert.False(world.WouldWardIncomingVolley(caster, ward, target));
        target.WardTicks = 1;
        Assert.True(world.WouldWardIncomingVolley(caster, ward, target));
        target.WardTicks = 0;
        caster.Stamina = Fix64.FromInt(Math.Max(ward.Stamina, fog.Stamina));
        Assert.Equal(GeneralButtons.Skill1, PlannedTechnique(ai, world));

        // Compare the same arrows and random seed with and without the ward.
        shots.Clear();
        for (int index = target.FirstSoldier; index < target.FirstSoldier + target.SoldierCount; index++)
        {
            shots.Add(AtSoldier(world, index));
            shots.Add(AtSoldier(world, index));
        }

        var exposed = new Simulation<BattleWorld>(BattleWorld.Create(setup));
        InFlight(exposed.World).AddRange(shots);
        exposed.Step();
        Cast(sim);
        Assert.True(target.WardTicks > 0);
        Assert.True(TotalHp(world, target) > TotalHp(exposed.World, exposed.World.Squads[target.Id]));

        static int TotalHp(BattleWorld world, Squad squad)
        {
            int health = 0;
            for (int i = squad.FirstSoldier; i < squad.FirstSoldier + squad.SoldierCount; i++)
                health += world.Soldiers[i].Hp;
            return health;
        }

    }

    [Theory]
    [InlineData(31UL, BattleWeather.Clear)]
    [InlineData(47UL, BattleWeather.Rain)]
    [InlineData(73UL, BattleWeather.Snow)]
    public void WardDeadlineFollowsTheFirstExposedImpactRegardlessOfProjectileOrder(ulong seed, BattleWeather weather)
    {
        GeneralSkill ward = Skill(GeneralSkillKind.Bulwark);
        GeneralSkill fog = BattleSetup.GeneralStatsOf(Content.Value, Cheonwon).Skills
            .First(skill => skill.Kind == GeneralSkillKind.Fog);
        BattleWorld world = BattleWorld.Create(Setup(ward, seed, weather, secondSkill: fog, archers: true));
        General caster = world.Generals[0];
        Squad target = world.Squads[0];
        Projectile first = AtSoldier(world, target.FirstSoldier);
        Projectile second = AtSoldier(world, target.FirstSoldier + 1);
        List<Projectile> shots = InFlight(world);
        shots.Add(first with { TicksLeft = 8 });
        shots.Add(second with { TicksLeft = 5 });
        shots.Add(first with { TicksLeft = 3 });
        Assert.Equal(2, world.WardVolleyTicks(caster, ward, target));
        shots.Reverse();
        Assert.Equal(2, world.WardVolleyTicks(caster, ward, target));

        target.WardTicks = 4;
        Assert.Equal(4, world.WardVolleyTicks(caster, ward, target));
        target.WardTicks = 6;
        Assert.Null(world.WardVolleyTicks(caster, ward, target));

        // With spare stamina Fog does not postpone the ward. With exactly enough to cast both
        // one after the other, spending an extra point would cost the first impact.
        target.WardTicks = 0;
        caster.Stamina = Fix64.FromInt(fog.Stamina + ward.Stamina - 1);
        Fix64 afterFog = Assert.IsType<Fix64>(BattleWorld.PreviewAbilityStamina(caster, 2));
        Assert.Equal(world.WardVolleyTicks(caster, ward, target), BattleWorld.PreviewDelayedAbilityTicks(caster, 1, afterFog));
        caster.Stamina -= Fix64.One;
        afterFog = Assert.IsType<Fix64>(BattleWorld.PreviewAbilityStamina(caster, 2));
        Assert.True(BattleWorld.PreviewDelayedAbilityTicks(caster, 1, afterFog) > world.WardVolleyTicks(caster, ward, target));
    }

    [Theory]
    [InlineData(31UL, BattleWeather.Clear)]
    [InlineData(47UL, BattleWeather.Rain)]
    [InlineData(73UL, BattleWeather.Snow)]
    public void AnAiCommanderSequencesFogAndWardByImpactAndRecovery(ulong seed, BattleWeather weather)
    {
        const GeneralButtons skills = GeneralButtons.Skill1 | GeneralButtons.Skill2;
        foreach (bool wardFirst in new[] { true, false })
        {
            GeneralButtons wardButton = wardFirst ? GeneralButtons.Skill1 : GeneralButtons.Skill2;
            GeneralButtons fogButton = wardFirst ? GeneralButtons.Skill2 : GeneralButtons.Skill1;
            var (sim, ai) = CounterTest(wardFirst, shot: 0, impact: 8, shortfall: 0);
            Assert.Equal(fogButton, AdvanceWithAi(sim, ai));
            Assert.True(sim.World.Squads[3].BlindTicks > 0);
            Assert.Equal(0, sim.World.Squads[0].WardTicks);
            Assert.Equal(wardButton, AdvanceWithAi(sim, ai));
            Assert.True(sim.World.Squads[0].WardTicks > 0);

            (sim, ai) = CounterTest(wardFirst, shot: 0, impact: 1, shortfall: 1);
            Assert.Equal(wardButton, AdvanceWithAi(sim, ai));
            Assert.Equal(0, sim.World.Squads[3].BlindTicks);

            (sim, ai) = CounterTest(wardFirst, shot: 6, impact: 1, shortfall: 0);
            Assert.Equal(wardButton, AdvanceWithAi(sim, ai));
            Assert.Equal(0, sim.World.Squads[3].BlindTicks);

            (sim, ai) = CounterTest(wardFirst, shot: 0, impact: 0, shortfall: 0);
            Assert.Equal(skills, AdvanceWithAi(sim, ai));
            Assert.True(sim.World.Squads[0].WardTicks > 0);
            Assert.True(sim.World.Squads[3].BlindTicks > 0);

            (sim, ai) = CounterTest(wardFirst, shot: 0, impact: 2, shortfall: 1);
            Assert.Equal(fogButton, PlannedTechnique(ai, sim.World));
        }

        (Simulation<BattleWorld> Sim, BattleAi Ai) CounterTest(bool wardFirst, int shot, int impact, int shortfall)
        {
            GeneralSkill ward = Skill(GeneralSkillKind.Bulwark);
            GeneralSkill fog = BattleSetup.GeneralStatsOf(Content.Value, Cheonwon).Skills
                .First(skill => skill.Kind == GeneralSkillKind.Fog) with { Radius = Fix64.FromInt(36) };
            BattleSetup setup = Setup(wardFirst ? ward : fog, seed, weather, secondSkill: wardFirst ? fog : ward, archers: true);
            var sim = new Simulation<BattleWorld>(BattleWorld.Create(setup));
            BattleWorld world = sim.World;
            Squad archer = world.Squads[3], ally = world.Squads[0];
            General caster = world.Generals[0];
            caster.Stamina = Fix64.FromInt(ward.Stamina + fog.Stamina - shortfall);
            var soldiers = (Soldier[])typeof(BattleWorld).GetField("_soldiers",
                System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!.GetValue(world)!;
            for (int i = archer.FirstSoldier; i < archer.FirstSoldier + archer.SoldierCount; i++)
                soldiers[i].Cooldown = shot + 1;

            List<Projectile> shots = InFlight(world);
            shots.Add(AtSoldier(world, ally.FirstSoldier) with { TotalTicks = impact + 1, TicksLeft = impact + 1 });
            shots.Add(AtSoldier(world, ally.FirstSoldier + 1) with { TotalTicks = impact + 1, TicksLeft = impact + 1 });
            Assert.Equal(impact, world.WardVolleyTicks(caster, ward, ally));
            Assert.Equal(new FogShotForecast(shot, true), world.PreviewFogShot(caster, fog, archer));
            return (sim, new BattleAi(0, 0, seed));
        }

        static GeneralButtons AdvanceWithAi(Simulation<BattleWorld> run, BattleAi opponent)
        {
            GeneralInputCommand input = opponent.Think(run.World).OfType<GeneralInputCommand>().Single();
            run.Submit(input);
            run.Step();
            return input.Buttons & skills;
        }
    }

    private static Projectile AtSoldier(BattleWorld world, int target) => new()
    {
        ShooterId = world.Squads[3].FirstSoldier, Side = 1, Origin = world.Squads[3].Anchor,
        Target = world.Soldiers[target].Position, TotalTicks = 1, TicksLeft = 1, Attack = 18,
    };

    private static List<Projectile> InFlight(BattleWorld world) => (List<Projectile>)typeof(BattleWorld)
        .GetField("_projectiles", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!.GetValue(world)!;

    [Theory]
    [InlineData(31UL, BattleWeather.Clear)]
    [InlineData(47UL, BattleWeather.Rain)]
    [InlineData(73UL, BattleWeather.Snow)]
    public void TheAiReservesStaminaForACounterAndUsesOneRallyToRescueBothLines(ulong seed, BattleWeather weather)
    {
        GeneralSkill counter = Skill(GeneralSkillKind.BreakCharge);
        GeneralSkill bind = BattleSetup.GeneralStatsOf(Content.Value, Cheonwon).Skills.First(skill => skill.Kind == GeneralSkillKind.Bind);
        var sim = new Simulation<BattleWorld>(BattleWorld.Create(
            Setup(counter, seed, weather, secondSkill: bind, reservePosition: FixVec2.FromInts(94, 100), field: Battlefield.Flat(200))));
        BattleWorld world = sim.World;
        var ai = new BattleAi(0, 0, seed);
        General general = world.Generals[0];
        Squad line = world.Squads[0];
        Squad fleeing = world.Squads[1];
        Squad horse = world.Squads[2];
        horse.Anchor = FixVec2.FromInts(107, 101);
        horse.Order = SquadOrderKind.MoveTo;
        fleeing.State = SquadState.Routing;
        Assert.True(world.IsRallyShoutSquadTarget(general, fleeing));

        horse.TargetPosition = horse.Anchor + FixVec2.FromInts(10, 0);
        Assert.Equal(GeneralButtons.Rally, Pick());

        horse.TargetPosition = general.Position;
        StageCharge(world, horse, general, Fix64.Half);
        Assert.True(world.IsImmediateCounterTarget(general, counter, horse));
        general.Stamina = Fix64.FromInt(Math.Max(counter.Stamina, General.RallyStaminaCost));
        Assert.Equal(GeneralButtons.Skill1, Pick());

        StageCharge(world, horse, general, Fix64.FromInt(6));
        general.Stamina = Fix64.FromInt(general.Stats.MaxStamina);
        line.Morale = Fix64.FromInt(11);
        Assert.True(world.PreventsRoutAtNextCheck(general, null, line));
        Assert.True(world.PreventsRoutAtNextCheck(general, bind, line));
        Assert.Equal(GeneralButtons.Rally, Pick());

        sim.Submit(ai.Think(world).OfType<GeneralInputCommand>().Single());
        sim.Step();
        Assert.Equal(1, general.RallyShouts);
        Assert.Equal(0, general.SkillCasts);
        Assert.Equal(fleeing.Id, Assert.Single(general.AbilityImpactAt(0)!.Targets,
            target => target.Effect == BattleAbilityEffect.Recover).Subject);

        GeneralButtons Pick() => ai.Think(world).OfType<GeneralInputCommand>().Single().Buttons
            & (GeneralButtons.Rally | GeneralButtons.Skill1 | GeneralButtons.Skill2);
    }

    [Theory]
    [InlineData(41UL, BattleWeather.Clear)]
    [InlineData(53UL, BattleWeather.Rain)]
    [InlineData(79UL, BattleWeather.Snow)]
    public void TheAiCountsTreatableWoundsAcrossNearbyFormations(ulong seed, BattleWeather weather)
    {
        GeneralSkill aid = Skill(GeneralSkillKind.FieldAid);
        var sim = new Simulation<BattleWorld>(BattleWorld.Create(Setup(aid, seed, weather)));
        BattleWorld world = sim.World;
        var ai = new BattleAi(0, 0, seed);
        Squad near = world.Squads[0];
        Squad far = world.Squads[1];
        int full = world.UnitTypeOf(near).Stats.Hp;

        world.SetHpForTests(near.FirstSoldier, 1);
        world.SetHpForTests(far.FirstSoldier, full - aid.Power);
        Assert.Equal(GeneralButtons.None, PlannedTechnique(ai, world));

        far.Anchor = FixVec2.FromInts(98, 101);
        Assert.Equal(GeneralButtons.Skill1, PlannedTechnique(ai, world));
        sim.Submit(ai.Think(world).OfType<GeneralInputCommand>().Single());
        sim.Step();
        Assert.Equal(full, world.Soldiers[far.FirstSoldier].Hp);
        Assert.Equal(aid.Power + 1, world.Soldiers[near.FirstSoldier].Hp);
        Assert.Equal(aid.Power * 2, world.Generals[0].TechniqueTallyAt(0).HealthRestored);
    }

    [Theory]
    [InlineData(41UL, BattleWeather.Clear)]
    [InlineData(53UL, BattleWeather.Rain)]
    [InlineData(79UL, BattleWeather.Snow)]
    public void TheAiTreatsTwoSevereWoundsBeforeUsingFogButDoesNotSpendTheCastOnLightWounds(ulong seed, BattleWeather weather)
    {
        GeneralSkill aid = Skill(GeneralSkillKind.FieldAid);
        GeneralSkill fog = BattleSetup.GeneralStatsOf(Content.Value, Cheonwon).Skills.First(skill => skill.Kind == GeneralSkillKind.Fog);
        var sim = new Simulation<BattleWorld>(BattleWorld.Create(Setup(aid, seed, weather, secondSkill: fog, archers: true)));
        BattleWorld world = sim.World;
        var ai = new BattleAi(0, 0, seed);
        Squad ally = world.Squads[0];
        world.Squads[3].Anchor = FixVec2.FromInts(104, 100);
        int full = world.UnitTypeOf(ally).Stats.Hp;

        world.SetHpForTests(ally.FirstSoldier, full - aid.Power);
        world.SetHpForTests(ally.FirstSoldier + 1, full - aid.Power);
        Assert.Equal(GeneralButtons.Skill2, PlannedTechnique(ai, world));

        world.SetHpForTests(ally.FirstSoldier, full / 2);
        world.SetHpForTests(ally.FirstSoldier + 1, full / 2);
        Assert.Equal(GeneralButtons.Skill1, PlannedTechnique(ai, world));
        sim.Submit(ai.Think(world).OfType<GeneralInputCommand>().Single());
        sim.Step();
        Assert.Equal(2, world.Generals[0].TechniqueTallyAt(0).SevereWoundsCleared);
    }

    [Theory]
    [InlineData(41UL, BattleWeather.Clear)]
    [InlineData(53UL, BattleWeather.Rain)]
    [InlineData(79UL, BattleWeather.Snow)]
    public void TheAiUsesTerrorWhenItCanBreakAnExposedLineOrSupportNearbyTroops(ulong seed, BattleWeather weather)
    {
        GeneralSkill terror = Skill(GeneralSkillKind.Terror);
        var sim = new Simulation<BattleWorld>(BattleWorld.Create(Setup(terror, seed, weather)));
        BattleWorld world = sim.World;
        var ai = new BattleAi(0, 0, seed);
        Squad friend = world.Squads[0];
        Squad exposed = world.Squads[2];
        Squad otherEnemy = world.Squads[3];
        exposed.Anchor = FixVec2.FromInts(104, 101);
        otherEnemy.Anchor = FixVec2.FromInts(104, 97);
        friend.Anchor = FixVec2.FromInts(90, 101);
        exposed.Morale = otherEnemy.Morale = Fix64.FromInt(65);
        Assert.Equal(GeneralButtons.None, PlannedTechnique(ai, world));

        otherEnemy.Anchor = FixVec2.FromInts(140, 100);
        exposed.Morale = Fix64.FromInt(42);
        Assert.Equal(GeneralButtons.None, PlannedTechnique(ai, world));
        friend.Anchor = FixVec2.FromInts(99, 101);
        Assert.Equal(GeneralButtons.Skill1, PlannedTechnique(ai, world));

        exposed.Morale = Fix64.FromInt(30);
        Assert.True(world.PreviewFormationMorale(world.Generals[0], terror, exposed).CrossedRoutLine);
        Assert.Equal(GeneralButtons.None, PlannedTechnique(ai, world));

        otherEnemy.Anchor = FixVec2.FromInts(104, 97);
        exposed.Morale = Fix64.FromInt(10);
        Assert.Equal(GeneralButtons.None, PlannedTechnique(ai, world));
        exposed.Morale = Fix64.FromInt(65);
        Assert.Equal(GeneralButtons.Skill1, PlannedTechnique(ai, world));
        otherEnemy.Anchor = FixVec2.FromInts(140, 100);

        exposed.Morale = Fix64.FromInt(19);
        Assert.False(world.PreviewFormationMorale(world.Generals[0], terror, exposed).CrossedRoutLine);
        Assert.Equal(GeneralButtons.Skill1, PlannedTechnique(ai, world));

        exposed.Morale = Fix64.FromInt(24);
        exposed.BoundTicks = 2 * SimClock.BattleTicksPerSecond;
        Assert.Equal(GeneralButtons.None, PlannedTechnique(ai, world));
        exposed.BoundTicks = 0;
        exposed.Hidden = true;
        Assert.Equal(GeneralButtons.None, PlannedTechnique(ai, world));
        exposed.Hidden = false;
        exposed.Encirclement = Encirclement.Trapped;
        Assert.Equal(GeneralButtons.None, PlannedTechnique(ai, world));
        exposed.Encirclement = Encirclement.None;
        Assert.Equal(GeneralButtons.Skill1, PlannedTechnique(ai, world));

        sim.Submit(ai.Think(world).OfType<GeneralInputCommand>().Single());
        sim.Step();
        Assert.True(Assert.Single(world.Generals[0].AbilityImpactAt(1)!.Targets).Morale.CrossedRoutLine);
    }

    [Theory]
    [InlineData(41UL)]
    [InlineData(53UL)]
    [InlineData(79UL)]
    public void PreventingAnImminentFriendlyRoutTakesPriorityOverAnEnemyOpening(ulong seed)
    {
        GeneralSkill bind = BattleSetup.GeneralStatsOf(Content.Value, Cheonwon).Skills.First(skill => skill.Kind == GeneralSkillKind.Bind);
        GeneralSkill terror = Skill(GeneralSkillKind.Terror);
        var sim = new Simulation<BattleWorld>(BattleWorld.Create(Setup(bind, seed, BattleWeather.Clear, secondSkill: terror)));
        BattleWorld world = sim.World;
        var ai = new BattleAi(0, 0, seed);
        Squad friend = world.Squads[0];
        Squad enemy = world.Squads[2];
        enemy.Anchor = FixVec2.FromInts(104, 101);
        world.Squads[3].Anchor = FixVec2.FromInts(140, 100);
        enemy.Morale = Fix64.FromInt(24);
        friend.Morale = Fix64.FromInt(16);
        Assert.False(world.PreventsRoutAtNextCheck(world.Generals[0], bind, friend));
        Assert.Equal(GeneralButtons.Skill2, PlannedTechnique(ai, world));

        friend.Morale = Fix64.FromInt(11);
        Assert.True(world.PreventsRoutAtNextCheck(world.Generals[0], bind, friend));
        Assert.Equal(GeneralButtons.Skill1, PlannedTechnique(ai, world));
        friend.BoundTicks = 2 * SimClock.BattleTicksPerSecond;
        Assert.Equal(GeneralButtons.Skill2, PlannedTechnique(ai, world));

        friend.BoundTicks = 0;
        sim.Submit(ai.Think(world).OfType<GeneralInputCommand>().Single());
        sim.Step();
        Assert.True(friend.BoundTicks > 0);
        Assert.Null(world.Generals[0].AbilityImpactAt(2));
    }

    [Theory]
    [InlineData(41UL, false)]
    [InlineData(53UL, true)]
    public void RallyForecastSeparatesPreventionFromRecoveryAndMatchesTheNextCheck(ulong seed, bool cast)
    {
        GeneralSkill sweep = Skill(GeneralSkillKind.Sweep);
        var sim = new Simulation<BattleWorld>(BattleWorld.Create(Setup(sweep, seed, BattleWeather.Clear)));
        BattleWorld world = sim.World;
        General general = world.Generals[0];
        Squad ally = world.Squads[0];
        ally.Morale = Fix64.FromInt(28);
        Assert.False(world.PreventsRoutAtNextCheck(general, null, ally));
        ally.Morale = Fix64.FromInt(11);
        Assert.True(world.PreventsRoutAtNextCheck(general, null, ally));
        ally.BoundTicks = BattleWorld.MoraleCheckInterval + 1;
        Assert.False(world.PreventsRoutAtNextCheck(general, null, ally));
        ally.BoundTicks = BattleWorld.MoraleCheckInterval;
        Assert.True(world.PreventsRoutAtNextCheck(general, null, ally));
        ally.Encirclement = Encirclement.Trapped;
        Assert.False(world.PreventsRoutAtNextCheck(general, null, ally));
        ally.Encirclement = Encirclement.None;
        ally.BoundTicks = 0;

        var ai = new BattleAi(0, 0, seed);
        GeneralInputCommand order = ai.Think(world).OfType<GeneralInputCommand>().Single();
        Assert.True(order.Buttons.HasFlag(GeneralButtons.Rally));
        if (cast)
            sim.Submit(order);
        for (int tick = 0; tick < BattleWorld.MoraleCheckInterval; tick++)
            sim.Step();
        Assert.Equal(!cast, ally.State == SquadState.Routing);
        Assert.False(world.PreventsRoutAtNextCheck(general, null, ally));
    }

    [Theory]
    [InlineData(33UL, false)]
    [InlineData(61UL, true)]
    public void TerrorForecastIgnoresHiddenProtectedAndAlreadyBreakingEnemies(ulong seed, bool cast)
    {
        GeneralSkill terror = Skill(GeneralSkillKind.Terror);
        var sim = new Simulation<BattleWorld>(BattleWorld.Create(Setup(terror, seed, BattleWeather.Clear)));
        BattleWorld world = sim.World;
        General general = world.Generals[0];
        Squad foe = world.Squads[2];
        foe.Anchor = FixVec2.FromInts(104, 101);
        world.Squads[3].Anchor = FixVec2.FromInts(140, 100);

        foe.Morale = Fix64.FromInt(42);
        Assert.False(world.CanForceRoutAtNextCheck(general, terror, foe));
        foe.Morale = Fix64.FromInt(10);
        Assert.False(world.CanForceRoutAtNextCheck(general, terror, foe));
        foe.Morale = Fix64.FromInt(24);
        foe.Hidden = true;
        Assert.False(world.CanForceRoutAtNextCheck(general, terror, foe));
        foe.Hidden = false;
        foe.BoundTicks = BattleWorld.MoraleCheckInterval + 1;
        Assert.False(world.CanForceRoutAtNextCheck(general, terror, foe));
        foe.BoundTicks = 0;
        foe.Encirclement = Encirclement.Trapped;
        Assert.False(world.CanForceRoutAtNextCheck(general, terror, foe));
        foe.Encirclement = Encirclement.None;
        Assert.True(world.CanForceRoutAtNextCheck(general, terror, foe));
        Assert.False(world.CanForceRoutAtNextCheck(general, terror, world.Squads[0]));

        if (cast)
            Cast(sim);
        while (world.Tick < BattleWorld.MoraleCheckInterval)
            sim.Step();
        Assert.Equal(cast, foe.State == SquadState.Routing);
        if (cast)
            Assert.False(world.CanForceRoutAtNextCheck(general, terror, foe));
    }

    [Theory]
    [InlineData(41UL, 24, 0, true)]
    [InlineData(53UL, 24, 50, false)]
    [InlineData(79UL, 42, 0, false)]
    public void MoralePracticeRewardsAnExposedRoutThresholdAndKeepsItsEvidenceAfterReload(
        ulong seed, int morale, int boundTicks, bool decisive)
    {
        GeneralSkill terror = Skill(GeneralSkillKind.Terror);
        BattleSetup setup = Setup(terror, seed, BattleWeather.Clear);
        var sim = new Simulation<BattleWorld>(BattleWorld.Create(setup));
        Squad target = sim.World.Squads[2];
        target.Anchor = FixVec2.FromInts(104, 101);
        sim.World.Squads[3].Anchor = FixVec2.FromInts(140, 100);
        target.Morale = Fix64.FromInt(morale);
        target.BoundTicks = boundTicks;
        Cast(sim);

        var tally = new BattleTechniqueTally(1, 1, 1, 0, 0, 0,
            WaveringThresholdCrossings: morale >= 40 ? 1 : 0,
            RoutThresholdCrossings: morale < 40 ? 1 : 0, DecisiveCasts: decisive ? 1 : 0);
        Assert.Equal(tally, sim.World.Generals[0].TechniqueTallyAt(0));
        int expectedPoints = decisive ? 2 : 1;
        Assert.Equal(expectedPoints, Assert.Single(CampaignBattles.TechniquePracticeOf(sim.World, false)).Points);

        var snapshot = new SimWriter();
        sim.World.Save(snapshot);
        BattleWorld restored = BattleWorld.Create(setup);
        var reader = new SimReader(snapshot.WrittenMemory);
        restored.Load(reader);
        Assert.True(reader.EndOfData);
        Assert.Equal(tally, restored.Generals[0].TechniqueTallyAt(0));
        Assert.Equal(new BattleTechniquePractice(1, terror.Id, expectedPoints),
            Assert.Single(CampaignBattles.TechniquePracticeOf(restored, true)));
    }

    [Fact]
    public void OneCastThatSteadiesAnAllyEarnsFullPractice()
    {
        GeneralSkill bind = BattleSetup.GeneralStatsOf(Content.Value, Cheonwon).Skills.First(skill => skill.Kind == GeneralSkillKind.Bind);
        var sim = new Simulation<BattleWorld>(BattleWorld.Create(Setup(bind, 79, BattleWeather.Snow)));
        Squad ally = sim.World.Squads[0];
        ally.Morale = Fix64.FromInt(39);
        ally.State = SquadState.Wavering;
        Cast(sim);

        Assert.Equal(SquadState.Steady, ally.State);
        Assert.Equal(1, sim.World.Generals[0].TechniqueTallyAt(0).SteadiedFormations);
        Assert.Equal(1, Assert.Single(CampaignBattles.Outcome(sim.World, 2).TechniqueUses).Effects.Steadied);
        Assert.Equal(BattleTechniquePractice.MaxPoints, Assert.Single(CampaignBattles.TechniquePracticeOf(sim.World, false)).Points);
    }

    private static GeneralButtons PlannedTechnique(BattleAi ai, BattleWorld world) =>
        ai.Think(world).OfType<GeneralInputCommand>().Single().Buttons & (GeneralButtons.Skill1 | GeneralButtons.Skill2);

    [Theory]
    [InlineData(31UL, BattleWeather.Clear)]
    [InlineData(47UL, BattleWeather.Rain)]
    [InlineData(73UL, BattleWeather.Snow)]
    public void CounterForecastUsesTheRidersRunUpAndTheLaneTheyAreActuallyTaking(ulong seed, BattleWeather weather)
    {
        GeneralSkill counter = Skill(GeneralSkillKind.BreakCharge);
        BattleWorld world = BattleWorld.Create(Setup(counter, seed, weather, field: Battlefield.Flat(200)));
        General caster = world.Generals[0];
        Squad horse = world.Squads[2];
        var ai = new BattleAi(0, 0, seed);

        StageCharge(world, horse, caster, Fix64.Half, runUp: 0);
        Assert.Null(world.PreviewChargeImpact(caster, counter, horse));
        Assert.Equal(GeneralButtons.None, PlannedTechnique(ai, world));
        StageCharge(world, horse, caster, Fix64.Half);
        Assert.Equal(new ChargeImpactForecast(0, true), world.PreviewChargeImpact(caster, counter, horse));

        horse.ChargeBreakTicks = 2;
        Assert.Null(world.PreviewChargeImpact(caster, counter, horse));
        horse.ChargeBreakTicks = 1;
        Assert.Equal(new ChargeImpactForecast(0, true), world.PreviewChargeImpact(caster, counter, horse));
        horse.ChargeBreakTicks = 0;
        horse.Path.Add(horse.Anchor + FixVec2.FromInts(0, 8));
        Assert.Null(world.PreviewChargeImpact(caster, counter, horse));
        horse.Path.Clear();

        StageCharge(world, horse, caster, Fix64.FromInt(3));
        var approaching = Assert.IsType<ChargeImpactForecast>(world.PreviewChargeImpact(caster, counter, horse));
        Assert.True(approaching.Immediate);
        Assert.InRange(approaching.TicksUntilImpact, 1, SimClock.BattleTicksPerSecond);
        horse.Hidden = true;
        Assert.Null(world.PreviewChargeImpact(caster, counter, horse));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void AnAiCanWardArrowsFirstWhenThereIsStillTimeToCheckTheCharge(bool canAffordBoth)
    {
        GeneralSkill ward = Skill(GeneralSkillKind.Bulwark);
        GeneralSkill counter = Skill(GeneralSkillKind.BreakCharge);
        BattleWorld world = BattleWorld.Create(
            Setup(counter, 31, BattleWeather.Clear, secondSkill: ward, archers: true, field: Battlefield.Flat(200)));
        General general = world.Generals[0];
        var ai = new BattleAi(0, 0, 31);
        Squad horse = world.Squads[2];
        StageCharge(world, horse, general, Fix64.FromInt(3));
        var threat = Assert.IsType<ChargeImpactForecast>(world.PreviewChargeImpact(general, counter, horse));
        Assert.True(threat.Immediate && threat.TicksUntilImpact > 0);
        InFlight(world).Add(AtSoldier(world, world.Squads[0].FirstSoldier));
        InFlight(world).Add(AtSoldier(world, world.Squads[0].FirstSoldier + 1));
        general.Stamina = Fix64.FromInt(canAffordBoth ? ward.Stamina + counter.Stamina : Math.Max(ward.Stamina, counter.Stamina));
        Assert.Equal(canAffordBoth ? GeneralButtons.Skill2 : GeneralButtons.Skill1, PlannedTechnique(ai, world));
    }

    [Fact]
    public void TheCounterCanStillRemoveTheChargeBonusOnTheImpactTick()
    {
        GeneralSkill counter = Skill(GeneralSkillKind.BreakCharge);
        BattleSetup setup = Setup(counter, 31, BattleWeather.Clear, field: Battlefield.Flat(200));
        var unprotected = new Simulation<BattleWorld>(BattleWorld.Create(setup));
        var protectedRun = new Simulation<BattleWorld>(BattleWorld.Create(setup));
        foreach (BattleWorld world in new[] { unprotected.World, protectedRun.World })
        {
            StageCharge(world, world.Squads[2], world.Generals[0], Fix64.Half);
            Assert.Equal(new ChargeImpactForecast(0, true), world.PreviewChargeImpact(world.Generals[0], counter, world.Squads[2]));
        }
        unprotected.Step();
        Cast(protectedRun);
        int prevented = protectedRun.World.Generals[0].Hp - unprotected.World.Generals[0].Hp;
        Assert.True(prevented > 0);
        var use = Assert.Single(CampaignBattles.Outcome(protectedRun.World, 2).TechniqueUses);
        var effects = use.Effects;
        Assert.Equal(1, Assert.Single(CampaignBattles.TechniquePracticeOf(protectedRun.World, false)).Points);
        Assert.Equal(1, effects.ChargeHitsWeakened);
        Assert.Equal(prevented, effects.ChargeDamagePrevented);
        Assert.True(use.HasRecordedImpact(GeneralSkillKind.BreakCharge));
        var formationsOnly = use with { Effects = effects with { ChargeHitsWeakened = 0, ChargeDamagePrevented = 0 } };
        Assert.False(formationsOnly.HasRecordedImpact(GeneralSkillKind.BreakCharge));
        Assert.True(formationsOnly.HasRecordedImpact(GeneralSkillKind.Fog));

        var snapshot = new SimWriter();
        protectedRun.World.Save(snapshot);
        BattleWorld restored = BattleWorld.Create(setup);
        var reader = new SimReader(snapshot.WrittenMemory);
        restored.Load(reader);
        Assert.True(reader.EndOfData);
        Assert.Equal(effects, Assert.Single(CampaignBattles.Outcome(restored, 2).TechniqueUses).Effects);
    }

    [Fact]
    public void AnActiveCounterKeepsItsCasterAfterReloadBeforeAChargeHits()
    {
        GeneralSkill counter = Skill(GeneralSkillKind.BreakCharge);
        BattleSetup setup = Setup(counter, 31, BattleWeather.Clear, field: Battlefield.Flat(200));
        var original = new Simulation<BattleWorld>(BattleWorld.Create(setup));
        StageCharge(original.World, original.World.Squads[2], original.World.Generals[0], Fix64.FromInt(3));
        Cast(original);
        var beforeImpact = original.World.Generals[0].TechniqueTallyAt(0);
        Assert.True(beforeImpact.FormationsAffected > 0);
        Assert.Equal(0, beforeImpact.ChargeHitsWeakened);
        Assert.Empty(CampaignBattles.TechniquePracticeOf(original.World, false));

        var snapshot = new SimWriter();
        original.World.Save(snapshot);
        var restored = new Simulation<BattleWorld>(BattleWorld.Create(setup));
        var reader = new SimReader(snapshot.WrittenMemory);
        restored.World.Load(reader);
        Assert.True(reader.EndOfData);
        foreach (BattleWorld world in new[] { original.World, restored.World })
            StageCharge(world, world.Squads[2], world.Generals[0], Fix64.Half);

        Assert.Equal(original.Step(), restored.Step());
        var tally = restored.World.Generals[0].TechniqueTallyAt(0);
        Assert.Equal(1, tally.ChargeHitsWeakened);
        Assert.True(tally.ChargeDamagePrevented > 0);
        Assert.Equal(original.World.Generals[0].TechniqueTallyAt(0), tally);
    }

    [Theory]
    [InlineData(8, 0, 0)]
    [InlineData(1, 1, 1)]
    [InlineData(3, 2, 1)]
    [InlineData(1, 3, 2)]
    [InlineData(1, 7, 2)]
    public void ChargeCounterPracticeCountsActualImpactsInsteadOfRepeatedCasts(int casts, int hits, int points)
    {
        var tally = new BattleTechniqueTally(casts, casts, casts, 0, 0, 0,
            ChargeHitsWeakened: hits, ChargeDamagePrevented: hits * 4);
        Assert.Equal(points, CampaignBattles.TechniquePracticePoints(GeneralSkillKind.BreakCharge, tally));
    }

    internal static void StageCharge(BattleWorld world, Squad horse, General target, Fix64 leadDistance, int runUp = BattleWorld.ChargeTicks)
    {
        horse.Anchor = target.Position + FixVec2.FromInts(7, 1);
        horse.Order = SquadOrderKind.MoveTo;
        horse.TargetPosition = target.Position;
        var soldiers = (Soldier[])typeof(BattleWorld).GetField("_soldiers",
            System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!.GetValue(world)!;
        for (int i = horse.FirstSoldier; i < horse.FirstSoldier + horse.SoldierCount; i++)
        {
            soldiers[i].MovingTicks = 0;
            soldiers[i].Position = horse.Anchor + FixVec2.FromInts(0, 4);
        }
        soldiers[horse.FirstSoldier].Position = target.Position + new FixVec2(leadDistance, Fix64.Zero);
        soldiers[horse.FirstSoldier].MovingTicks = runUp;
        soldiers[horse.FirstSoldier].Cooldown = 0;
    }

    [Fact]
    public void AnExistingBattleSnapshotLoadsWithTheNewCampaignLessons()
    {
        var newFiles = Content.Value.SkillPathList.Where(path => path.PracticeAlternative)
            .Select(path => $"core/skillpaths/{path.Id.Name}.json").ToHashSet(StringComparer.Ordinal);
        var oldFiles = Directory.EnumerateDirectories(RepoPaths.ContentRoot)
            .Where(pack => File.Exists(Path.Combine(pack, "pack.json")))
            .SelectMany(pack => Directory.EnumerateFiles(pack, "*.json", SearchOption.AllDirectories))
            .Select(file => new ContentFile(Path.GetRelativePath(RepoPaths.ContentRoot, file).Replace('\\', '/'), File.ReadAllBytes(file)))
            .Where(file => !newFiles.Contains(file.RelativePath));
        ContentDatabase legacy = ContentDatabase.Load(oldFiles);
        Assert.NotEqual(legacy.Fingerprint, Content.Value.Fingerprint);

        GeneralSkill culture = BattleSetup.GeneralStatsOf(legacy, Hanmoe).Skills[0];
        BattleWorld before = BattleWorld.Create(Setup(culture, 23, BattleWeather.Clear, legacy));
        var snapshot = new SimWriter();
        before.Save(snapshot);
        BattleWorld after = BattleWorld.Create(Setup(culture, 23, BattleWeather.Clear));
        var reader = new SimReader(snapshot.WrittenMemory);
        after.Load(reader);
        Assert.True(reader.EndOfData);
        Assert.Equal(culture with { Description = null }, after.Generals[0].Stats.Skills[0]);
    }

    private static int Duration(Squad squad, GeneralSkillKind kind) =>
        kind == GeneralSkillKind.Bulwark ? squad.WardTicks : squad.ChargeBreakTicks;

    private static GeneralSkill Skill(GeneralSkillKind kind) =>
        Content.Value.SkillPathList.Single(path => path.Technique?.Skill.Kind == kind).Technique!.Skill;

    private static BattleSetup Setup(GeneralSkill skill, ulong seed, BattleWeather weather, ContentDatabase? content = null,
        GeneralSkill? secondSkill = null, bool archers = false, FixVec2? reservePosition = null, Battlefield? field = null)
    {
        content ??= Content.Value;
        GeneralStats stats = BattleSetup.GeneralStatsOf(content, Hanmoe) with
        {
            Skills = secondSkill is { } second ? [skill, second] : [skill],
        };
        return new BattleSetup(content, seed,
            new ArmySetup(0, Hanmoe, [new SquadSetup(Infantry, 8, FixVec2.FromInts(100, 101), Fix64.Zero),
                new SquadSetup(Infantry, 8, reservePosition ?? FixVec2.FromInts(50, 50), Fix64.Zero)]),
            new ArmySetup(1, Cheonwon, [new SquadSetup(Cavalry, 8, FixVec2.FromInts(108, 101), Fix64.Pi),
                new SquadSetup(archers ? Archer : Infantry, 8, FixVec2.FromInts(104, 97), Fix64.Pi)]),
            [new GeneralSetup(0, 0, FixVec2.FromInts(100, 100), Fix64.Zero, stats)], field: field, weather: weather);
    }

    private static void Cast(Simulation<BattleWorld> sim)
    {
        sim.Submit(new GeneralInputCommand
        {
            Tick = sim.World.Tick, GeneralId = 0, PlayerId = 0, Sequence = 0, Buttons = GeneralButtons.Skill1,
        });
        sim.Step();
    }
}
