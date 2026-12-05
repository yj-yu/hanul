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
    public void TerrorShakesEnemySquadsInRange()
    {
        // 마하디파 「숨의 폭발」 is terror: the enemy squad in front loses its power in morale at once.
        Simulation<BattleWorld> sim = Arena("core:culture/mahadipa", "core:unit/mahadipa_infantry", "core:unit/hanmoe_spear", enemyX: 24);
        Squad enemy = sim.World.Squads[1];
        Fix64 before = enemy.Morale;
        GeneralSkill terror = sim.World.Generals[0].Stats.Skills[0];
        Assert.Equal(GeneralSkillKind.Terror, terror.Kind);

        Cast(sim, GeneralButtons.Skill1);
        sim.Run(1);

        Assert.Equal(before - Fix64.FromInt(terror.Power), enemy.Morale);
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

        Cast(sim, GeneralButtons.Skill1);
        sim.Run(1);

        Assert.Equal(Fix64.FromInt(30 + fervour.Power), friends.Morale);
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

    private static Simulation<BattleWorld> AiSkirmish() =>
        new(BattleWorld.Create(BattleSetup.Skirmish(Content.Value, Seed, ContentId.Parse("core:culture/hanmoe"), ContentId.Parse("core:culture/cheonwon"))));

    /// <summary>The general of <paramref name="culture"/> at (20,20) with a friendly squad beside it and an enemy squad at <paramref name="enemyX"/>.</summary>
    private static Simulation<BattleWorld> Arena(string culture, string friendUnit, string enemyUnit, int enemyX)
    {
        ContentId cultureId = ContentId.Parse(culture);
        ContentId enemyCulture = Content.Value.GetUnit(ContentId.Parse(enemyUnit)).Culture;
        var setup = new BattleSetup(
            Content.Value,
            Seed,
            new ArmySetup(0, cultureId, new[] { new SquadSetup(ContentId.Parse(friendUnit), 30, FixVec2.FromInts(18, 20), Fix64.Zero) }),
            new ArmySetup(1, enemyCulture, new[] { new SquadSetup(ContentId.Parse(enemyUnit), 30, FixVec2.FromInts(enemyX, 20), Fix64.Pi) }),
            new[] { new GeneralSetup(0, 0, FixVec2.FromInts(20, 20), Fix64.Zero, BattleSetup.GeneralStatsOf(Content.Value, cultureId)) });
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
