using Hanul.Sim.Battle;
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
        sim.World.SetHpForTests(near.FirstSoldier, full - skill.Power - 2);
        sim.World.SetHpForTests(near.FirstSoldier + 1, full - 1);
        sim.World.SetHpForTests(far.FirstSoldier, full - skill.Power);
        int enemyHp = sim.World.UnitTypeOf(enemy).Stats.Hp - skill.Power;
        sim.World.SetHpForTests(enemy.FirstSoldier, enemyHp);
        Assert.Equal((true, false, true), sim.World.PreviewFormationSkill(general, skill, near));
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
        Assert.Equal(new BattleTechniqueTally(2, 1, 1, 0, 0, skill.Power + 1), general.TechniqueTallyAt(0));
        Assert.Equal(new BattleTechniquePractice(0, skill.Id, 1), Assert.Single(CampaignBattles.TechniquePracticeOf(sim.World, false)));
        Assert.Equal(new BattleTechniquePractice(1, skill.Id, 1), Assert.Single(CampaignBattles.TechniquePracticeOf(sim.World, true)));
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

    private static BattleSetup Setup(GeneralSkill skill, ulong seed, BattleWeather weather, ContentDatabase? content = null)
    {
        content ??= Content.Value;
        GeneralStats stats = BattleSetup.GeneralStatsOf(content, Hanmoe) with { Skills = [skill] };
        return new BattleSetup(content, seed,
            new ArmySetup(0, Hanmoe, [new SquadSetup(Infantry, 8, FixVec2.FromInts(100, 101), Fix64.Zero),
                new SquadSetup(Infantry, 8, FixVec2.FromInts(50, 50), Fix64.Zero)]),
            new ArmySetup(1, Cheonwon, [new SquadSetup(Cavalry, 8, FixVec2.FromInts(108, 101), Fix64.Pi),
                new SquadSetup(Infantry, 8, FixVec2.FromInts(104, 97), Fix64.Pi)]),
            [new GeneralSetup(0, 0, FixVec2.FromInts(100, 100), Fix64.Zero, stats)], weather: weather);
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
