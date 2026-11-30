using Hanul.Sim.Battle;
using Hanul.Sim.Campaign;
using Hanul.Sim.Campaign.People;
using Hanul.Sim.Content;
using Hanul.Sim.Core;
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
        Assert.Equal(Content.Value.SkillPathList.Count, Content.Value.SkillPathList.Select(p => p.Facet).Distinct().Count());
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

    private static SkillPathDef Path(string name) => Content.Value.SkillPathList.Single(p => p.Id.Name == name);
}
