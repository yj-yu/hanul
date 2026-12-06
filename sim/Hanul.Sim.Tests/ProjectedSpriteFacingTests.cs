using Hanul.Shared.Presentation;
using Xunit;

namespace Hanul.Sim.Tests;

public sealed class ProjectedSpriteFacingTests
{
    [Fact]
    public void RearPoseSurvivesSidewaysTurnUntilHeadingFacesForward()
    {
        var facing = ProjectedSpriteFacing.Resolve(0.4f, -1f, true, false);
        Assert.Equal((false, true), facing);
        facing = ProjectedSpriteFacing.Resolve(1f, 0.05f, facing.Left, facing.Rear);
        Assert.Equal((false, true), facing);
        facing = ProjectedSpriteFacing.Resolve(1f, 0.35f, facing.Left, facing.Rear);
        Assert.Equal((false, false), facing);
    }

    [Fact]
    public void SlightHorizontalDriftDoesNotMirrorAnUpwardPose()
    {
        Assert.Equal((true, true), ProjectedSpriteFacing.Resolve(0.08f, -1f, true, false));
        Assert.Equal((false, true), ProjectedSpriteFacing.Resolve(0.35f, -1f, true, true));
        Assert.Equal((true, false), ProjectedSpriteFacing.Resolve(0f, 0f, true, false));
    }
}
