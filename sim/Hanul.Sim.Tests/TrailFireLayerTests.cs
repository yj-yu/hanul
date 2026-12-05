using Xunit;

namespace Hanul.Sim.Tests;

/// <summary>Guard the flat renderer's layering contract without requiring a Godot window.</summary>
public sealed class TrailFireLayerTests
{
    private static string Source(string name) => File.ReadAllText(
        Path.Combine(RepoPaths.RepoRoot, "client", "src", "Campaign", name));

    [Fact]
    public void FlatFireIsSortedWithPeopleButItsLightFollowsNightTint()
    {
        string source = Source("FieldView.Way.cs");
        int start = source.IndexOf("private void DrawWay()", StringComparison.Ordinal);
        int end = source.IndexOf("private void DrawFlatWay(", start, StringComparison.Ordinal);
        string draw = source[start..end];
        int prop = draw.IndexOf("order.Add((FieldDepth(fire), () => DrawFlatMealFire(FieldPoint(fire, o))))", StringComparison.Ordinal);
        int sort = draw.IndexOf("order.Sort(", StringComparison.Ordinal);
        int night = draw.IndexOf("DrawNight(o);", StringComparison.Ordinal);
        int glow = draw.IndexOf("DrawFlatMealFireGlow(FieldPoint(light, o));", StringComparison.Ordinal);
        Assert.True(prop >= 0 && prop < sort && sort < night && night < glow);
        Assert.Contains("Vector2? trailFire = !SpatialActive ? TrailFireAt(world) : null;", draw);
        Assert.Equal(1, draw.Split("TrailFireAt(world)", StringSplitOptions.None).Length - 1);
    }

    [Fact]
    public void FireGlowDoesNotRedrawTheSolidSpriteAndHonoursStillModes()
    {
        string source = Source("FieldView.MealFire.cs");
        int start = source.IndexOf("private void DrawFlatMealFire(", StringComparison.Ordinal);
        int glow = source.IndexOf("private void DrawFlatMealFireGlow(", start, StringComparison.Ordinal);
        Assert.Contains("DrawSitePiece(\"campfire\", at, Colors.White)", source[start..glow]);
        Assert.DoesNotContain("DrawSitePiece", source[glow..]);
        Assert.Contains("GameOptions.LowGraphics || Ui.UiFx.Still", source[glow..]);
        Assert.Contains("WorldLight.Draw", source[glow..]);
    }
}
