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
        var brisk = ApmProgressBarResolver.Resolve(160, isLightSurface: false, enableSpeedColoring: true);
        var fast = ApmProgressBarResolver.Resolve(280, isLightSurface: false, enableSpeedColoring: true);
        var blazing = ApmProgressBarResolver.Resolve(360, isLightSurface: false, enableSpeedColoring: true);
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

    [Fact]
    public void ComputeOverdriveShake_IsInactiveBelow400AndScalesSubtlyFrom400Upward()
    {
        var below = ApmProgressBarResolver.ComputeOverdriveShake(399.9, elapsedSeconds: 1.25);
        Assert.False(below.IsActive);
        Assert.Equal(0.0, below.OffsetX, precision: 5);
        Assert.Equal(0.0, below.OffsetY, precision: 5);

        var at400 = ApmProgressBarResolver.ComputeOverdriveShake(400.0, elapsedSeconds: 0.0227);
        Assert.True(at400.IsActive);
        Assert.InRange(Math.Abs(at400.OffsetX), 0.1, 0.55);
        Assert.InRange(Math.Abs(at400.OffsetY), 0.0, 0.40);

        var maxX400 = 0.0;
        var maxX560 = 0.0;
        for (var step = 0; step < 200; step++)
        {
            var sampleSeconds = step * 0.005;
            maxX400 = Math.Max(maxX400, Math.Abs(ApmProgressBarResolver.ComputeOverdriveShake(400.0, sampleSeconds).OffsetX));
            maxX560 = Math.Max(maxX560, Math.Abs(ApmProgressBarResolver.ComputeOverdriveShake(560.0, sampleSeconds).OffsetX));
        }

        Assert.True(maxX400 > 0.35 && maxX400 <= 0.50);
        Assert.True(maxX560 > maxX400 && maxX560 <= 1.20);
    }
}
