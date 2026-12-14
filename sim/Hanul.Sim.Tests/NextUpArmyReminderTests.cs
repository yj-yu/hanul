using Hanul.Shared.Presentation;
using Hanul.Sim.Campaign;
using Hanul.Sim.Content;
using Hanul.Sim.Numerics;
using Xunit;

namespace Hanul.Sim.Tests;

public sealed class NextUpArmyReminderTests
{
    private static Army MakeArmy(int id = 7, int food = 4) =>
        new(id, 0, ContentId.Parse("core:culture/hanmoe"), new())
        {
            State = ArmyState.Idle, Node = 4, Food = Fix64.FromInt(food),
        };

    [Theory]
    [InlineData(ArmyState.Idle, 2, true, true, 4, false, true, true)]
    [InlineData(ArmyState.Idle, 3, true, true, 4, false, true, false)]
    [InlineData(ArmyState.Idle, 4, true, true, 4, false, true, false)]
    [InlineData(ArmyState.Idle, 4, true, false, 4, false, false, false)]
    [InlineData(ArmyState.Idle, 2, true, false, 4, false, true, true)]
    [InlineData(ArmyState.Marching, 2, true, true, -1, false, true, true)]
    [InlineData(ArmyState.Marching, 4, true, true, -1, false, false, false)]
    [InlineData(ArmyState.Idle, 4, true, true, -1, false, false, false)]
    [InlineData(ArmyState.Idle, 4, true, true, 4, true, false, false)]
    [InlineData(ArmyState.Idle, 2, true, true, 4, true, true, true)]
    [InlineData(ArmyState.InBattle, 2, true, true, 4, false, false, false)]
    [InlineData(ArmyState.Destroyed, 2, true, true, 4, false, false, false)]
    [InlineData(ArmyState.Idle, 2, false, true, 4, false, false, false)]
    public void ResolvePreservesReminderEligibility(ArmyState state, int food, bool commanded, bool court,
        int node, bool raiding, bool offered, bool shortFood)
    {
        Army army = MakeArmy(food: food);
        army.State = state;
        army.Node = node;
        army.Raiding = raiding;
        var reminder = NextUpArmyReminder.Resolve(army, commanded, court);
        Assert.Equal(offered, reminder.HasValue);
        if (reminder is { } shown)
        {
            Assert.Equal(shortFood, shown.ShortFood);
            Assert.Equal(shortFood ? -1 : node, shown.IdleNode);
        }
    }

    [Fact]
    public void MilitiaIsNeverRecommended()
    {
        Army army = MakeArmy(food: 1);
        army.Militia = true;
        Assert.Null(NextUpArmyReminder.Resolve(army, true, true));
    }

    [Theory]
    [InlineData("permission", true)]
    [InlineData("battle", true)]
    [InlineData("destroyed", true)]
    [InlineData("militia", true)]
    [InlineData("replenished", true)]
    [InlineData("replenished-marching", true)]
    [InlineData("permission", false)]
    [InlineData("battle", false)]
    [InlineData("moving", false)]
    [InlineData("raiding", false)]
    [InlineData("town", false)]
    [InlineData("court", false)]
    [InlineData("shortage", false)]
    [InlineData("other-army", false)]
    public void DelayedRowDoesNotSelectADifferentOrObsoleteTarget(string change, bool hungry)
    {
        Army army = MakeArmy(food: hungry ? 2 : 4);
        bool commanded = true, court = true;
        var shown = NextUpArmyReminder.Resolve(army, commanded, court)!.Value;
        var queue = new NextUpQueue();
        int selected = -1;
        NextUpItem Row(NextUpArmyReminder target) => new("army", "sword", "Same caption", () =>
        {
            if (NextUpArmyReminder.Resolve(army, commanded, court) == target)
                selected = target.ArmyId;
        }, Identity: target.Identity);
        Assert.True(queue.Refresh(new[] { Row(shown) }));
        long revision = queue.Revision;

        switch (change)
        {
            case "permission": commanded = false; break;
            case "battle": army.State = ArmyState.InBattle; break;
            case "destroyed": army.State = ArmyState.Destroyed; break;
            case "militia": army.Militia = true; break;
            case "replenished": army.Food = Fix64.FromInt(3); break;
            case "replenished-marching":
                army.Food = Fix64.FromInt(3);
                army.State = ArmyState.Marching;
                break;
            case "moving": army.State = ArmyState.Marching; break;
            case "raiding": army.Raiding = true; break;
            case "town": army.Node = 5; break;
            case "court": court = false; break;
            case "shortage": army.Food = Fix64.FromInt(2); break;
            case "other-army": army = MakeArmy(8); break;
        }

        Assert.True(queue.GoAt(0, revision));
        Assert.Equal(-1, selected);
        if (NextUpArmyReminder.Resolve(army, commanded, court) is { } current)
        {
            Assert.NotEqual(shown.Identity, current.Identity);
            Assert.True(queue.Refresh(new[] { Row(current) }));
            Assert.False(queue.GoAt(0, revision));
            Assert.True(queue.GoAt(0, queue.Revision));
            Assert.Equal(current.ArmyId, selected);
        }
        else
        {
            Assert.True(queue.Refresh(System.Array.Empty<NextUpItem>()));
            Assert.False(queue.GoAt(0, revision));
        }
    }

    [Fact]
    public void AContinuingShortageKeepsItsTargetEvenWhileMarching()
    {
        Army army = MakeArmy(food: 2);
        var shown = NextUpArmyReminder.Resolve(army, true, true)!.Value;
        army.Food = Fix64.FromInt(1);
        army.State = ArmyState.Marching;
        army.Node = -1;
        Assert.Equal<NextUpArmyReminder?>(shown, NextUpArmyReminder.Resolve(army, true, false));
    }

    [Fact]
    public void IdleReminderKeepsItsTargetWhenFoodChangesAboveThreshold()
    {
        Army army = MakeArmy();
        var shown = NextUpArmyReminder.Resolve(army, true, true)!.Value;
        army.Food = Fix64.FromInt(3);
        Assert.Equal<NextUpArmyReminder?>(shown, NextUpArmyReminder.Resolve(army, true, true));
    }
}
