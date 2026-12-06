using Hanul.Shared.Presentation;
using Xunit;

namespace Hanul.Sim.Tests;

public sealed class CommandDockPolicyTests
{
    [Theory]
    [InlineData(null, false, false, true)]
    [InlineData(null, true, false, true)]
    [InlineData("map.halt", false, false, true)]
    [InlineData("map.halt", true, false, false)]
    [InlineData("map.halt", true, true, true)]
    public void VisibilityAndInvocationShareTheSameRule(string? id, bool hasFilter, bool allowed, bool expected)
    {
        Func<string, bool>? applies = hasFilter ? _ => allowed : null;
        int calls = 0;
        Assert.Equal(expected, CommandDockPolicy.IsAvailable(id, applies));
        Assert.Equal(expected, CommandDockPolicy.TryInvoke(id, applies, () => calls++));
        Assert.Equal(expected ? 1 : 0, calls);
    }

    [Fact]
    public void ACommandThatExpiredWhileVisibleDoesNotDispatch()
    {
        bool marching = true;
        Func<string, bool> applies = id => id == "map.halt" && marching;
        int calls = 0;
        Assert.True(CommandDockPolicy.IsAvailable("map.halt", applies));

        marching = false;
        Assert.False(CommandDockPolicy.TryInvoke("map.halt", applies, () => calls++));
        Assert.Equal(0, calls);

        marching = true;
        Assert.True(CommandDockPolicy.TryInvoke("map.halt", applies, () => calls++));
        Assert.Equal(1, calls);
    }

    [Fact]
    public void CustomCommandDoesNotConsultTheHotkeyFilter()
    {
        int calls = 0;
        Assert.True(CommandDockPolicy.TryInvoke(null, _ => throw new InvalidOperationException(), () => calls++));
        Assert.Equal(1, calls);
    }
}
