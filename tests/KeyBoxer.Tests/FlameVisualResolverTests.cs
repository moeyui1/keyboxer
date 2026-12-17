using KeyBoxer.Services;
using Xunit;

namespace KeyBoxer.Tests;

public sealed class FlameVisualResolverTests
{
    [Theory]
    [InlineData(0.0, FlameTier.Ember)]
    [InlineData(29.0, FlameTier.Ember)]
    [InlineData(30.0, FlameTier.Calm)]
    [InlineData(179.0, FlameTier.Calm)]
    [InlineData(180.0, FlameTier.Blazing)]
    [InlineData(399.0, FlameTier.Blazing)]
    [InlineData(400.0, FlameTier.Inferno)]
    [InlineData(520.0, FlameTier.Inferno)]
    public void Resolve_SelectsExpectedFlameTierAcrossThresholds(double apm, FlameTier expectedTier)
    {
        var state = FlameVisualResolver.Resolve(apm);
        Assert.Equal(expectedTier, state.Tier);
    }

    [Fact]
    public void Resolve_ReturnsFullFrameSmokingEmberWhenIdleAndGrowsMonotonicallyWhenIgnited()
    {
        var idle = FlameVisualResolver.Resolve(0);
        var ignited = FlameVisualResolver.Resolve(40);
        var light = FlameVisualResolver.Resolve(120);
        var brisk = FlameVisualResolver.Resolve(280);
        var inferno = FlameVisualResolver.Resolve(440);

        Assert.Equal(FlameTier.Ember, idle.Tier);
        Assert.Equal(FlameVisualResolver.EmberScale, idle.Scale, precision: 5);
        Assert.Equal(0.0, idle.SwayAmplitude);

        Assert.True(ignited.Scale < light.Scale);
        Assert.True(light.Scale < brisk.Scale);
        Assert.True(brisk.Scale < inferno.Scale);

        Assert.True(ignited.Opacity < light.Opacity);
        Assert.True(light.Opacity < brisk.Opacity);
        Assert.True(brisk.Opacity <= inferno.Opacity);

        Assert.True(ignited.PlaybackSpeed < light.PlaybackSpeed);
        Assert.True(light.PlaybackSpeed < brisk.PlaybackSpeed);
        Assert.True(brisk.PlaybackSpeed < inferno.PlaybackSpeed);

        Assert.True(brisk.SwayAmplitude > 0.0);
        Assert.True(inferno.SwayAmplitude > brisk.SwayAmplitude);
    }

    [Fact]
    public void AnimatedFlameRepository_LoadsAllFourEmbeddedFlameStrips()
    {
        foreach (var tier in Enum.GetValues<FlameTier>())
        {
            var strip = AnimatedFlameRepository.GetStrip(tier);
            Assert.True(strip.Frames.Count >= 30, $"Expected >= 30 frames for {tier}, got {strip.Frames.Count}");
            Assert.True(strip.FrameDurationMs > 0);
            Assert.NotNull(strip.PreviewFrame);
        }
    }
}
