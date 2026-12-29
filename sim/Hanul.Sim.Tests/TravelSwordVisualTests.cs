using Hanul.Shared.Presentation;
using Hanul.Sim.Campaign;
using Hanul.Sim.Content;
using Xunit;

namespace Hanul.Sim.Tests;

public sealed class TravelSwordVisualTests
{
    private static readonly Lazy<ContentDatabase> Content = new(() => ContentDatabase.LoadDirectory(RepoPaths.ContentRoot));

    [Theory]
    [InlineData("iron_sword", StowedSwordStyle.Iron)]
    [InlineData("sword_iron", StowedSwordStyle.Iron)]
    [InlineData("sword_gilt", StowedSwordStyle.Gilt)]
    [InlineData("sword_jade", StowedSwordStyle.Jade)]
    [InlineData("bow_blossom", StowedSwordStyle.None)]
    [InlineData("steel_spear", StowedSwordStyle.None)]
    [InlineData("crafted_ring_sword", StowedSwordStyle.None)]
    [InlineData("leather_coat", StowedSwordStyle.None)]
    public void OnlyExplicitSwordDefinitionsHaveVisuals(string name, StowedSwordStyle style)
    {
        ItemDef def = Content.Value.GetItem(ContentId.Parse("core:item/" + name));
        Assert.Equal(style, TravelSwordVisual.Of(def));
        Assert.Equal(StowedSwordStyle.None, TravelSwordVisual.Of(def with { Slot = ItemSlot.Armour }));
        Assert.Equal(StowedSwordStyle.None, TravelSwordVisual.Of(null));
    }

    [Fact]
    public void OnlyTheActualEquippedWeaponDeterminesTheVisual()
    {
        CampaignWorld world = CampaignWorld.Create(CampaignSetup.WorldWar(Content.Value, 7));
        var person = world.RulerOf(0)!;
        var other = world.RulerOf(1)!;
        foreach (var item in world.Items.Where(i => i.Owner == person.Id))
        {
            item.Equipped = false;
        }
        Assert.Equal(StowedSwordStyle.None, TravelSwordVisual.Resolve(world, person));

        var sword = world.Forge(Content.Value.GetItem(ContentId.Parse("core:item/iron_sword")), person);
        Assert.True(sword.Equipped);
        Assert.Equal(StowedSwordStyle.Iron, TravelSwordVisual.Resolve(world, person));
        sword.Equipped = false;
        Assert.Equal(StowedSwordStyle.None, TravelSwordVisual.Resolve(world, person));

        var jade = world.Forge(Content.Value.GetItem(ContentId.Parse("core:item/sword_jade")), person);
        Assert.Equal(StowedSwordStyle.Jade, TravelSwordVisual.Resolve(world, person));
        jade.Owner = other.Id;
        Assert.Equal(StowedSwordStyle.None, TravelSwordVisual.Resolve(world, person));
    }

    [Theory]
    [InlineData(40, 360, 40, true)]
    [InlineData(40, 160, 40, true)]
    [InlineData(40, 800, 40, false)]
    [InlineData(40, 360, 80, false)]
    [InlineData(40, 359, 40, false)]
    [InlineData(32, 288, 32, false)]
    [InlineData(0, 0, 0, false)]
    public void PilotRejectsOtherAtlasLayouts(int size, int width, int height, bool fits) =>
        Assert.Equal(fits, TravelSwordVisual.FitsPilotFrame(size, width, height));

    [Fact]
    public void AuthoredHandBandOccludesSheathButEmptyPixelsAndOtherRowsStayVisible()
    {
        for (int step = 0; step < 10; step++)
        {
            Assert.True(TravelSwordVisual.CanPaintSheathPixel(step, 0f));
            bool outsideHandBand = step != 2 && step != 3;
            Assert.Equal(outsideHandBand, TravelSwordVisual.CanPaintSheathPixel(step, 1f / 255f));
            Assert.Equal(outsideHandBand, TravelSwordVisual.CanPaintSheathPixel(step, 0.5f));
            Assert.Equal(outsideHandBand, TravelSwordVisual.CanPaintSheathPixel(step, 1f));
        }
    }

    [Fact]
    public void ScabbardTipTapersWithoutNarrowingTheShaft()
    {
        for (int step = 0; step < 9; step++)
        {
            Assert.Equal(1, TravelSwordVisual.SheathHalfWidth(step));
        }
        Assert.Equal(0, TravelSwordVisual.SheathHalfWidth(9));
        Assert.True(TravelSwordVisual.CanPaintSheathPixel(9, 0f));
    }

    [Theory]
    [InlineData(false, 28, 32)]
    [InlineData(true, 22, 18)]
    public void FemaleSheathUsesItsOwnAlignedHipAndTaper(bool rear, int hip, int tip)
    {
        Assert.Equal(hip, TravelSwordVisual.SheathX(rear, 0, female: true));
        Assert.Equal(tip, TravelSwordVisual.SheathX(rear, 9, female: true));
        Assert.NotEqual(TravelSwordVisual.SheathX(rear, 0), hip);
        for (int step = 0; step < 10; step++)
        {
            int x = TravelSwordVisual.SheathX(rear, step, female: true);
            Assert.Equal(hip + (rear ? -1 : 1) * (step / 2), x);
            Assert.InRange(x - TravelSwordVisual.SheathHalfWidth(step), 0, 39);
            Assert.InRange(x + TravelSwordVisual.SheathHalfWidth(step), 0, 39);
            if (!rear && step <= 3)
            {
                // In the last stride, the lantern sleeve runs down column 31 through y=27.
                Assert.True(x + TravelSwordVisual.SheathHalfWidth(step) < 31);
            }
        }
    }

    [Fact]
    public void FemaleShaftDoesNotAcquireTheMaleSleeveGap()
    {
        foreach (int step in new[] { 2, 3 })
        {
            Assert.True(TravelSwordVisual.CanPaintSheathPixel(step, 1f, female: true));
            Assert.False(TravelSwordVisual.CanPaintSheathPixel(step, 1f));
        }
    }

    [Fact]
    public void FrontAndRearSheathAnchorsMirrorAndStayInsideTheFrame()
    {
        for (int step = 0; step < 10; step++)
        {
            int front = TravelSwordVisual.SheathX(false, step);
            int rear = TravelSwordVisual.SheathX(true, step);
            Assert.Equal(39, front + rear);
            Assert.InRange(front, 1, 38);
            Assert.InRange(rear, 1, 38);
        }
    }
}
