using Hanul.Sim.Campaign;
using Hanul.Sim.Content;
using Hanul.Sim.Core;
using Xunit;

namespace Hanul.Sim.Tests;

public sealed class CampaignManorHarmonyTests
{
    private static readonly Lazy<ContentDatabase> Content = new(() => ContentDatabase.LoadDirectory(RepoPaths.ContentRoot));
    private static readonly ContentId Hanmoe = ContentId.Parse("core:culture/hanmoe");
    private static readonly ContentId Cheonwon = ContentId.Parse("core:culture/cheonwon");

    private static Simulation<CampaignWorld> Border(ulong seed = 7) =>
        new(CampaignWorld.Create(CampaignSetup.BorderWar(Content.Value, seed, Hanmoe, Cheonwon)));

    [Fact]
    public void EveryBuildingButTheWallsNamesWhatItLikes()
    {
        foreach (EstateDef def in Content.Value.Estates)
        {
            if (def.Category == EstateCategory.Defense)
            {
                continue;
            }

            Assert.NotEmpty(def.Harmony);
            Assert.All(def.Harmony, rule => Assert.True(!rule.With.Contains(':') || Content.Value.Estates.Any(e => e.Id.Value == rule.With), rule.With));
        }
    }

    [Fact]
    public void AMillBesideTheFieldsIsHappierThanOneFarAway()
    {
        Simulation<CampaignWorld> sim = Border();
        CampaignWorld world = sim.World;
        Manor manor = world.ManorAt(world.CapitalOf(0))!;
        int mill = world.EstateIndexOf(ContentId.Parse("core:estate/mill"));
        int[] cells = world.ManorCells(manor);
        ManorBuilding field = manor.Buildings.First(b => world.EstateList[b.Estate].Id.Name == "grain_farm");
        int near = int.MinValue;
        int far = int.MaxValue;
        for (int y = 0; y < Manor.GridHeight; y++)
        {
            for (int x = 0; x < world.UsableWidth(manor); x++)
            {
                if (world.FitObstacle(manor, mill, x, y, cells) is not null)
                {
                    continue;
                }

                int delta = world.ManorHarmonyDelta(manor, cells, mill, x, y);
                bool besideField = world.ManorHarmonyAt(manor, cells, mill, x, y).Any(l => l.Lot == field.Id && !l.Theirs);
                if (besideField)
                {
                    near = Math.Max(near, delta);
                }
                else
                {
                    far = Math.Min(far, delta);
                }
            }
        }

        Assert.True(near > far, $"beside the field {near}, away {far}");
    }

    [Fact]
    public void TheStewardLaysOutAManorThatCheersItsPeople()
    {
        Simulation<CampaignWorld> sim = Border();
        CampaignWorld world = sim.World;
        for (int t = 0; t < 40 * CampaignWorld.TicksPerDay; t++)
        {
            sim.Step();
        }

        Manor manor = world.ManorAt(world.CapitalOf(0))!;
        TownHarmonyScore score = world.ManorHarmony(manor);
        Assert.True(score.Lots > 7);
        Assert.True(score.Average > CampaignWorld.ManorHarmonyBaseline, $"average {score.Average}");
        Assert.Equal(world.ManorHarmonyMood(manor), world.MoodOf(manor).Harmony);
        Assert.InRange(world.MoodOf(manor).Harmony, 1, 6);
        int[] cells = world.ManorCells(manor);
        ManorBuilding any = manor.Buildings.First(b => b.Standing && world.EstateList[b.Estate].Category != EstateCategory.Defense);
        List<HarmonyLink> links = world.ManorHarmonyAt(manor, cells, any.Estate, any.X, any.Y, any.Id);
        Assert.Equal(links.Where(l => !l.Theirs).Sum(l => l.Points), world.BuildingHarmony(manor, cells, any));
    }
}
