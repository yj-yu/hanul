using Hanul.Sim.Battle;
using Hanul.Sim.Battle.Ai;
using Hanul.Sim.Content;
using Hanul.Sim.Core;
using Hanul.Sim.Numerics;
using Hanul.Sim.Serialization;
using Xunit;

namespace Hanul.Sim.Tests;

/// <summary>Culture skills: five sim-implemented kinds that every culture names and tunes in content.</summary>
public class GeneralSkillTests
{
    private const ulong Seed = 23;
    private static readonly Lazy<ContentDatabase> Content = new(() => ContentDatabase.LoadDirectory(RepoPaths.ContentRoot));

    [Fact]
    public void EveryCultureGivesItsGeneralTwoSkillsFromTheSharedVocabulary()
    {
        foreach (Culture culture in Content.Value.Cultures)
        {
            Assert.NotNull(culture.General);
            Assert.Equal(GeneralArchetype.MaxSkills, culture.General!.Skills.Count);
            Assert.NotEqual(culture.General.Skills[0].Id, culture.General.Skills[1].Id);
            foreach (GeneralSkill skill in culture.General.Skills)
            {
                Assert.True(Enum.IsDefined(skill.Kind), $"{culture.Id}: {skill.Id} has kind {skill.Kind}");
                Assert.False(string.IsNullOrWhiteSpace(skill.Names.Ko));
                Assert.False(string.IsNullOrWhiteSpace(skill.Names.En));
            }
        }
    }

    [Fact]
    public void BindKeepsFriendlySquadsFromBreakingWhileItLasts()
    {
        // 천원 「진법」 is a bind: the friendly squad below the rout line holds while bound, and breaks without it.
        Simulation<BattleWorld> bound = Arena("core:culture/cheonwon", "core:unit/cheonwon_infantry", "core:unit/hanmoe_infantry", enemyX: 60);
        Simulation<BattleWorld> loose = Arena("core:culture/cheonwon", "core:unit/cheonwon_infantry", "core:unit/hanmoe_infantry", enemyX: 60);
        bound.World.Squads[0].Morale = Fix64.Zero;
        loose.World.Squads[0].Morale = Fix64.Zero;
        General caster = bound.World.Generals[0];
        GeneralSkill bind = caster.Stats.Skills[0];
        Assert.True(bound.World.IsGeneralSkillSquadTarget(caster, bind, bound.World.Squads[0]));
        Assert.False(bound.World.IsGeneralSkillSquadTarget(caster, bind, bound.World.Squads[1]));
        Cast(bound, GeneralButtons.Skill1);
        bound.Run(BattleWorld.MoraleCheckInterval * 2);
        loose.Run(BattleWorld.MoraleCheckInterval * 2);

        Assert.True(bound.World.Squads[0].BoundTicks > 0, "the bind did not land");
        Assert.NotEqual(SquadState.Routing, bound.World.Squads[0].State);
        Assert.Equal(SquadState.Routing, loose.World.Squads[0].State);
    }

    [Fact]
    public void FogStopsEnemyArchersFromShootingWhileItLasts()
    {
        // 천원 「천문관의 날읽기」 is fog: the enemy archers in front of the general stop loosing for its duration.
        Simulation<BattleWorld> sim = Arena("core:culture/cheonwon", "core:unit/cheonwon_infantry", "core:unit/hanmoe_archer", enemyX: 26);
        sim.Submit(new SquadOrderCommand { Tick = 1, PlayerId = 1, Sequence = 0, SquadId = 1, Order = SquadOrderKind.Attack });
        sim.Run(SimClock.BattleTicksPerSecond * 3);
        Squad archers = sim.World.Squads[1];
        int ammoBefore = Ammo(sim.World, archers);
        Assert.True(ammoBefore < 40 * Content.Value.GetUnit(ContentId.Parse("core:unit/hanmoe_archer")).Stats.Ammo, "the archers never started shooting");

        General caster = sim.World.Generals[0];
        GeneralSkill fog = caster.Stats.Skills[1];
        Assert.True(sim.World.IsGeneralSkillSquadTarget(caster, fog, archers));
        Assert.False(sim.World.IsGeneralSkillSquadTarget(caster, fog, sim.World.Squads[0]));
        Cast(sim, GeneralButtons.Skill2);
        sim.Run(SimClock.BattleTicksPerSecond * 4);

        Assert.True(archers.BlindTicks > 0, "the fog did not land");
        Assert.Equal(ammoBefore, Ammo(sim.World, archers));
        BattleAbilityTarget target = Assert.Single(Assert.IsType<BattleAbilityImpact>(caster.AbilityImpactAt(2)).Targets);
        Assert.Equal(BattleAbilityEffect.Disrupt, target.Effect);
        Assert.Equal(archers.Id, target.Subject);
    }

    [Fact]
    public void FogCanAffectAHiddenFormationWithoutRevealingItInTheResult()
    {
        var cells = new byte[200 * 200];
        for (int y = 98; y <= 104; y++)
            for (int x = 114; x <= 125; x++)
                cells[y * 200 + x] = (byte)Ground.Forest;

        ContentId cheonwon = ContentId.Parse("core:culture/cheonwon");
        ContentId hanmoe = ContentId.Parse("core:culture/hanmoe");
        ContentId bows = ContentId.Parse("core:unit/hanmoe_archer");
        var setup = new BattleSetup(Content.Value, Seed,
            new ArmySetup(0, cheonwon, [new SquadSetup(ContentId.Parse("core:unit/cheonwon_infantry"), 20, FixVec2.FromInts(100, 100), Fix64.Zero)]),
            new ArmySetup(1, hanmoe, [new SquadSetup(bows, 20, FixVec2.FromInts(120, 100), Fix64.Pi),
                new SquadSetup(bows, 20, FixVec2.FromInts(120, 95), Fix64.Pi)]),
            [new GeneralSetup(0, 0, FixVec2.FromInts(120, 97), Fix64.Zero, BattleSetup.GeneralStatsOf(Content.Value, cheonwon))],
            field: Battlefield.FromCells(200, Terrain.Forest, cells));
        var sim = new Simulation<BattleWorld>(BattleWorld.Create(setup));
        sim.Step();
        Squad hidden = sim.World.Squads[1];
        Squad visible = sim.World.Squads[2];
        Assert.True(hidden.Hidden);
        Assert.False(visible.Hidden);

        Cast(sim, GeneralButtons.Skill2);
        sim.Step();
        Assert.True(hidden.BlindTicks > 0);
        Assert.True(visible.BlindTicks > 0);
        BattleAbilityTarget receipt = Assert.Single(Assert.IsType<BattleAbilityImpact>(sim.World.Generals[0].AbilityImpactAt(2)).Targets);
        Assert.Equal(visible.Id, receipt.Subject);
        Assert.Equal(new BattleTechniqueTally(1, 1, 2, 0, 0, 0), sim.World.Generals[0].TechniqueTallyAt(1));
    }

    [Fact]
    public void SweepStrikesEveryEnemyAroundTheGeneral()
    {
        // 아마나기 「검무」 is a sweep: enemies all around the general are hit in one breath.
        Simulation<BattleWorld> sim = Arena("core:culture/amanagi", "core:unit/amanagi_infantry", "core:unit/cheonwon_infantry", enemyX: 21);
        General caster = sim.World.Generals[0];
        Fix64 reach = BattleWorld.GeneralSkillStrikeRadius(caster.Stats.Skills[0]);
        Assert.Contains(sim.World.Soldiers.ToArray(), s => BattleWorld.IsGeneralSkillSoldierTarget(caster, s, reach * reach));
        Assert.DoesNotContain(sim.World.Soldiers.ToArray().Where(s => s.Side == caster.Side),
            s => BattleWorld.IsGeneralSkillSoldierTarget(caster, s, reach * reach));
        Cast(sim, GeneralButtons.Skill1);
        sim.Run(2);

        int hurt = 0;
        int maxHp = Content.Value.GetUnit(ContentId.Parse("core:unit/cheonwon_infantry")).Stats.Hp;
        foreach (Soldier soldier in sim.World.Soldiers)
        {
            if (soldier.Side == 1 && soldier.Hp < maxHp)
            {
                hurt++;
            }
        }

        Assert.True(hurt >= 4, $"the sweep only hurt {hurt} soldiers");
        Assert.Equal(1, sim.World.Generals[0].SkillCasts);
    }

    [Fact]
    public void AStingingSweepCountsEachWoundedSoldierOnlyOnce()
    {
        Simulation<BattleWorld> sim = Arena("core:culture/amanagi", "core:unit/amanagi_infantry", "core:unit/cheonwon_infantry",
            enemyX: 21, flourish: SkillFlourish.Sting);
        General caster = sim.World.Generals[0];
        Assert.Null(caster.AbilityImpactAt(1));
        int tick = sim.World.Tick;
        var before = sim.World.Soldiers.ToArray();
        Cast(sim, GeneralButtons.Skill1);
        sim.Step();

        BattleAbilityImpact impact = Assert.IsType<BattleAbilityImpact>(caster.AbilityImpactAt(1));
        BattleAbilityTarget strike = Assert.Single(impact.Targets);
        Assert.Equal(tick, impact.Tick);
        Assert.Equal(BattleAbilityEffect.Strike, strike.Effect);
        Assert.Equal(sim.World.Squads[1].Id, strike.Subject);
        int wounded = 0;
        for (int i = 0; i < before.Length; i++)
        {
            if (before[i].Side != caster.Side && sim.World.Soldiers[i].Hp < before[i].Hp)
                wounded++;
        }
        Assert.True(wounded > 0);
        Assert.Equal(wounded, strike.Soldiers);
        var tally = new BattleTechniqueTally(1, 1, 0, wounded, 0, 0);
        Assert.Equal(tally, caster.TechniqueTallyAt(0));

        var writer = new SimWriter();
        sim.World.Save(writer);
        sim.World.Load(new SimReader(writer.WrittenMemory));
        Assert.Null(sim.World.Generals[0].AbilityImpactAt(1));
        Assert.Equal(tally, sim.World.Generals[0].TechniqueTallyAt(0));
    }

    [Theory]
    [InlineData(42, true, false)]
    [InlineData(21, false, true)]
    [InlineData(60, false, false)]
    public void TerrorShakesEnemySquadsInRange(int initialMorale, bool wavers, bool risksRout)
    {
        // 마하디파 「숨의 폭발」 is terror: the enemy squad in front loses its power in morale at once.
        Simulation<BattleWorld> sim = Arena("core:culture/mahadipa", "core:unit/mahadipa_infantry", "core:unit/hanmoe_spear", enemyX: 24);
        Squad enemy = sim.World.Squads[1];
        enemy.Morale = Fix64.FromInt(initialMorale);
        Fix64 before = enemy.Morale;
        General caster = sim.World.Generals[0];
        GeneralSkill terror = caster.Stats.Skills[0];
        Assert.Equal(GeneralSkillKind.Terror, terror.Kind);
        var expected = new FormationMoraleEffect(-terror.Power, false, wavers, risksRout);
        Assert.Equal(expected, sim.World.PreviewFormationMorale(caster, terror, enemy));
        Assert.Equal(default, sim.World.PreviewFormationMorale(caster, terror, sim.World.Squads[0]));

        Cast(sim, GeneralButtons.Skill1);
        sim.Run(1);

        Assert.Equal(before - Fix64.FromInt(terror.Power), enemy.Morale);
        Assert.Equal(expected, Assert.Single(caster.AbilityImpactAt(1)!.Targets).Morale);
    }

    [Fact]
    public void FervourLiftsNearbyFriendlyMorale()
    {
        // 한뫼 「신명 내림」 is fervour: the friendly squad beside the general takes heart.
        Simulation<BattleWorld> sim = Arena("core:culture/hanmoe", "core:unit/hanmoe_infantry", "core:unit/cheonwon_infantry", enemyX: 60);
        Squad friends = sim.World.Squads[0];
        friends.Morale = Fix64.FromInt(30);
        GeneralSkill fervour = sim.World.Generals[0].Stats.Skills[0];
        Assert.Equal(GeneralSkillKind.Fervour, fervour.Kind);
        Assert.Equal((true, false, true), sim.World.PreviewFormationSkill(sim.World.Generals[0], fervour, friends));
        Assert.True(sim.World.RallyShoutChangesFormation(friends));

        Cast(sim, GeneralButtons.Skill1);
        sim.Run(1);

        Assert.Equal(Fix64.FromInt(30 + fervour.Power), friends.Morale);
    }

    [Fact]
    public void SupportReportsActualMoraleIncludingMasteryAndNeverLowersAnOpeningBonus()
    {
        var sim = Arena("core:culture/hanmoe", "core:unit/hanmoe_infantry", "core:unit/cheonwon_infantry",
            enemyX: 60, flourish: SkillFlourish.Rally);
        Squad friends = sim.World.Squads[0];
        General general = sim.World.Generals[0];
        GeneralSkill fervour = general.Stats.Skills[0];
        friends.Morale = Fix64.FromInt(30);
        friends.State = SquadState.Wavering;

        var expected = new FormationMoraleEffect(fervour.Power + 6, true, false, false);
        Assert.Equal(expected, sim.World.PreviewFormationMorale(general, fervour, friends));
        Cast(sim, GeneralButtons.Skill1);
        sim.Step();
        BattleAbilityTarget target = Assert.Single(general.AbilityImpactAt(1)!.Targets);
        Assert.Equal(expected, target.Morale);
        Assert.Equal(BattleAbilityEffect.Support | BattleAbilityEffect.Mastery, target.Effect);

        Fix64 openingBonus = Fix64.FromInt(sim.World.UnitTypeOf(friends).Stats.Morale + 5);
        friends.Morale = openingBonus;
        general.SkillCooldowns[0] = 0;
        general.Stamina = Fix64.FromInt(general.Stats.MaxStamina);
        Assert.Equal(default, sim.World.PreviewFormationMorale(general, null, friends));
        Assert.Equal(default, sim.World.PreviewFormationMorale(general, fervour, friends));
        Cast(sim, GeneralButtons.Rally | GeneralButtons.Skill1);
        sim.Step();
        Assert.Equal(openingBonus, friends.Morale);
        Assert.Empty(general.AbilityImpactAt(0)!.Targets);
        Assert.All(general.AbilityImpactAt(1)!.Targets, effect => Assert.Equal(default, effect.Morale));
    }

    [Fact]
    public void FormationsAtFullMoraleAreInRangeWithoutGainingAnEffect()
    {
        Simulation<BattleWorld> sim = Arena("core:culture/hanmoe", "core:unit/hanmoe_infantry", "core:unit/cheonwon_infantry", enemyX: 60);
        Squad friends = sim.World.Squads[0];
        friends.Morale = Fix64.FromInt(sim.World.UnitTypeOf(friends).Stats.Morale);
        friends.State = SquadState.Steady;
        General general = sim.World.Generals[0];
        GeneralSkill fervour = general.Stats.Skills[0];

        Assert.True(sim.World.IsRallyShoutSquadTarget(general, friends));
        Assert.False(sim.World.RallyShoutChangesFormation(friends));
        Assert.Equal((true, false, true), sim.World.PreviewFormationSkill(general, fervour, friends));
        sim.Run(BattleWorld.MeleeCooldownTicks);
        friends.Morale = Fix64.FromInt(sim.World.UnitTypeOf(friends).Stats.Morale);
        friends.State = SquadState.Steady;
        Assert.Equal((false, false, true), sim.World.PreviewFormationSkill(general, fervour, friends));
        Assert.Equal((false, true, true), sim.World.PreviewFormationSkill(general, fervour with { Flourish = SkillFlourish.Ward }, friends));
        Assert.Equal((false, false, true), sim.World.PreviewFormationSkill(general, fervour with { Flourish = SkillFlourish.Rally }, friends));

        Cast(sim, GeneralButtons.Rally | GeneralButtons.Skill1);
        sim.Step();

        Assert.Empty(Assert.IsType<BattleAbilityImpact>(general.AbilityImpactAt(0)).Targets);
        Assert.Empty(Assert.IsType<BattleAbilityImpact>(general.AbilityImpactAt(1)).Targets);
    }

    [Fact]
    public void SkillsAreSpentOnlyWhenReadyAndPaidFor()
    {
        Simulation<BattleWorld> sim = Arena("core:culture/mahadipa", "core:unit/mahadipa_infantry", "core:unit/hanmoe_spear", enemyX: 24);
        General general = sim.World.Generals[0];
        GeneralSkill terror = general.Stats.Skills[0];
        Assert.True(general.SkillStatus(0).Ready);
        Assert.Equal(terror.Stamina, general.SkillStatus(0).StaminaCost);

        Cast(sim, GeneralButtons.Skill1);
        sim.Run(1);
        Cast(sim, GeneralButtons.Skill1);
        sim.Run(1);

        Assert.Equal(1, general.SkillCasts);
        Assert.Equal(terror.Cooldown * SimClock.BattleTicksPerSecond - 1, general.SkillCooldowns[0]);
        Assert.True(general.Stamina < Fix64.FromInt(general.Stats.MaxStamina), "no stamina was spent");
        Assert.Equal(GeneralAbilityBlocker.Cooldown, general.SkillStatus(0).Blocker);

        general.SkillCooldowns[0] = 0;
        general.Stamina = Fix64.Zero;
        Assert.Equal(GeneralAbilityBlocker.Stamina, general.SkillStatus(0).Blocker);
        Assert.Equal(GeneralAbilityBlocker.Stamina, general.RallyStatus.Blocker);
        Cast(sim, GeneralButtons.Skill1 | GeneralButtons.Rally);
        sim.Run(1);
        Assert.Equal(1, general.SkillCasts);
        Assert.Equal(0, general.RallyShouts);

        general.Stamina = Fix64.FromInt(terror.Stamina);
        Assert.True(general.SkillStatus(0).Ready);
        Assert.Equal(GeneralAbilityBlocker.Unavailable, general.SkillStatus(General.MaxSkills).Blocker);
    }

    [Fact]
    public void SkillStateSurvivesSaveAndLoad()
    {
        Simulation<BattleWorld> reference = AiSkirmish();
        Simulation<BattleWorld> resumed = AiSkirmish();
        var leftAi = new BattleAi(0, 0, Seed);
        var rightAi = new BattleAi(1, 1, Seed + 1);
        for (int tick = 0; tick < 1500; tick++)
        {
            foreach (SimCommand command in leftAi.Think(reference.World))
            {
                reference.Submit(command);
            }

            foreach (SimCommand command in rightAi.Think(reference.World))
            {
                reference.Submit(command);
            }

            reference.Step();
        }

        int casts = 0;
        foreach (General general in reference.World.Generals)
        {
            casts += general.SkillCasts;
        }

        Assert.True(casts > 0, "the AI generals never used a skill");

        var writer = new SimWriter();
        reference.World.Save(writer);
        resumed.World.Load(new SimReader(writer.WrittenMemory));
        Assert.Equal(reference.World.Generals[0].Stats.Skills[0].Id, resumed.World.Generals[0].Stats.Skills[0].Id);
        for (int tick = 0; tick < 200; tick++)
        {
            Assert.Equal(reference.Step(), resumed.Step());
        }
    }

    [Theory]
    [InlineData(0, false, 45, 15)]
    [InlineData(1, false, 45, 15)]
    [InlineData(1, true, 45, 30)]
    [InlineData(1, true, 100, 70)]
    public void StaminaForecastMatchesTheActualCast(int slot, bool secondWind, int stamina, int expected)
    {
        Simulation<BattleWorld> sim = Arena("core:culture/cheonwon", "core:unit/cheonwon_infantry",
            "core:unit/hanmoe_infantry", enemyX: 60, flourish: secondWind ? SkillFlourish.SecondWind : SkillFlourish.None);
        General caster = sim.World.Generals[0];
        caster.Stamina = Fix64.FromInt(29);
        Assert.Null(BattleWorld.PreviewAbilityStamina(caster, slot));
        caster.Stamina = Fix64.FromInt(stamina);
        Assert.Null(BattleWorld.PreviewAbilityStamina(caster, General.MaxSkills + 1));
        Assert.Equal(Fix64.FromInt(expected), BattleWorld.PreviewAbilityStamina(caster, slot));
        Assert.Equal(Fix64.FromInt(stamina), caster.Stamina);

        Cast(sim, slot == 0 ? GeneralButtons.Rally : GeneralButtons.Skill1);
        sim.Step();

        Assert.NotNull(caster.AbilityImpactAt(slot));
        Assert.Equal(expected, caster.Stamina.FloorToInt());
        Assert.Equal(expected >= General.RallyStaminaCost && slot != 0, caster.RallyStatus.Ready);
        Assert.Null(BattleWorld.PreviewAbilityStamina(caster, slot));
    }

    [Fact]
    public void SpendingStaminaOnlyDelaysTheFollowUpWhenRecoveryOutlastsItsCooldown()
    {
        var sim = Arena("core:culture/cheonwon", "core:unit/cheonwon_infantry", "core:unit/hanmoe_infantry", enemyX: 60);
        General caster = sim.World.Generals[0];
        caster.Stamina = Fix64.FromInt(45);
        Fix64 afterRally = Assert.IsType<Fix64>(BattleWorld.PreviewAbilityStamina(caster, 0));
        Assert.Equal(30, BattleWorld.PreviewDelayedAbilityTicks(caster, 1, afterRally));
        caster.SkillCooldowns[0] = 20;
        Assert.Equal(30, BattleWorld.PreviewDelayedAbilityTicks(caster, 1, afterRally));
        caster.SkillCooldowns[0] = 30;
        Assert.Equal(0, BattleWorld.PreviewDelayedAbilityTicks(caster, 1, afterRally));
        Assert.Equal(0, BattleWorld.PreviewDelayedAbilityTicks(caster, General.MaxSkills + 1, afterRally));
        Assert.Equal(Fix64.FromInt(45), caster.Stamina);
        Assert.Equal(30, caster.SkillCooldowns[0]);

        caster.SkillCooldowns[0] = 20;
        int wait = BattleWorld.PreviewDelayedAbilityTicks(caster, 1, afterRally);
        Cast(sim, GeneralButtons.Rally);
        sim.Run(wait - 1);
        Assert.Equal(GeneralAbilityBlocker.Stamina, caster.SkillStatus(0).Blocker);
        sim.Step();
        Assert.True(caster.SkillStatus(0).Ready);
    }

    private static Simulation<BattleWorld> AiSkirmish() =>
        new(BattleWorld.Create(BattleSetup.Skirmish(Content.Value, Seed, ContentId.Parse("core:culture/hanmoe"), ContentId.Parse("core:culture/cheonwon"))));

    /// <summary>The general of <paramref name="culture"/> at (20,20) with a friendly squad beside it and an enemy squad at <paramref name="enemyX"/>.</summary>
    private static Simulation<BattleWorld> Arena(string culture, string friendUnit, string enemyUnit, int enemyX, SkillFlourish? flourish = null)
    {
        ContentId cultureId = ContentId.Parse(culture);
        ContentId enemyCulture = Content.Value.GetUnit(ContentId.Parse(enemyUnit)).Culture;
        GeneralStats stats = BattleSetup.GeneralStatsOf(Content.Value, cultureId);
        if (flourish is { } extra)
            stats = stats with { Skills = [stats.Skills[0] with { Flourish = extra }, stats.Skills[1]] };
        var setup = new BattleSetup(
            Content.Value,
            Seed,
            new ArmySetup(0, cultureId, new[] { new SquadSetup(ContentId.Parse(friendUnit), 30, FixVec2.FromInts(18, 20), Fix64.Zero) }),
            new ArmySetup(1, enemyCulture, new[] { new SquadSetup(ContentId.Parse(enemyUnit), 30, FixVec2.FromInts(enemyX, 20), Fix64.Pi) }),
            new[] { new GeneralSetup(0, 0, FixVec2.FromInts(20, 20), Fix64.Zero, stats) });
        var sim = new Simulation<BattleWorld>(BattleWorld.Create(setup));
        sim.Run(1);
        return sim;
    }

    private static void Cast(Simulation<BattleWorld> sim, GeneralButtons button)
    {
        sim.Submit(new GeneralInputCommand
        {
            Tick = sim.World.Tick,
            PlayerId = 0,
            Sequence = sim.World.Tick,
            GeneralId = 0,
            Buttons = button,
        });
    }

    private static int Ammo(BattleWorld world, Squad squad)
    {
        int ammo = 0;
        for (int i = squad.FirstSoldier; i < squad.FirstSoldier + squad.SoldierCount; i++)
        {
            Soldier soldier = world.Soldiers[i];
            if (soldier.IsAlive)
            {
                ammo += soldier.Ammo;
            }
        }

        return ammo;
    }
}
