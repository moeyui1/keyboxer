using KeyBoxer.Services;
using Xunit;

namespace KeyBoxer.Tests;

public sealed class ApmProgressBarResolverTests
{
    [Theory]
    [InlineData(0, 0.0, false)]
    [InlineData(100, 0.25, false)]
    [InlineData(200, 0.50, false)]
    [InlineData(400, 1.0, false)]
    [InlineData(420, 1.0, true)]
    [InlineData(650, 1.0, true)]
    public void Resolve_CapsFillAt400AndTriggersOverflowAbove400(
        double apm,
        double expectedFill,
        bool expectedOverflow)
    {
        var state = ApmProgressBarResolver.Resolve(apm, isLightSurface: false, enableSpeedColoring: true);

        Assert.Equal(expectedFill, state.FillRatio, precision: 5);
        Assert.Equal(expectedOverflow, state.IsOverflowing);
        if (expectedOverflow)
        {
            Assert.InRange(state.OverflowIntensity, 0.15, 1.0);
        }
        else
        {
            Assert.Equal(0.0, state.OverflowIntensity, precision: 5);
        }
    }

    [Fact]
    public void Resolve_ProgressesAcrossDistinctColorTiersAndAcceleratesShimmer()
    {
        var idle = ApmProgressBarResolver.Resolve(0, isLightSurface: false, enableSpeedColoring: true);
        var calm = ApmProgressBarResolver.Resolve(45, isLightSurface: false, enableSpeedColoring: true);
        var brisk = ApmProgressBarResolver.Resolve(120, isLightSurface: false, enableSpeedColoring: true);
        var fast = ApmProgressBarResolver.Resolve(195, isLightSurface: false, enableSpeedColoring: true);
        var blazing = ApmProgressBarResolver.Resolve(310, isLightSurface: false, enableSpeedColoring: true);
        var overdrive = ApmProgressBarResolver.Resolve(480, isLightSurface: false, enableSpeedColoring: true);

        Assert.Equal(0.0, idle.ShimmerSpeed, precision: 5);
        Assert.True(calm.ShimmerSpeed < brisk.ShimmerSpeed);
        Assert.True(brisk.ShimmerSpeed < fast.ShimmerSpeed);
        Assert.True(fast.ShimmerSpeed < blazing.ShimmerSpeed);
        Assert.True(blazing.ShimmerSpeed < overdrive.ShimmerSpeed);

        Assert.NotEqual(calm.StartHex, brisk.StartHex);
        Assert.NotEqual(brisk.StartHex, fast.StartHex);
        Assert.NotEqual(fast.StartHex, blazing.StartHex);
        Assert.NotEqual(blazing.StartHex, overdrive.StartHex);
        Assert.True(overdrive.IsOverflowing);
    }
}
