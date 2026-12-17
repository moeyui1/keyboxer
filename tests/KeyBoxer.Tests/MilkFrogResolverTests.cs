using KeyBoxer.Services;
using Xunit;

namespace KeyBoxer.Tests;

public sealed class MilkFrogResolverTests
{
    [Theory]
    [InlineData(0, MilkFrogStage.Shush, false)]
    [InlineData(99, MilkFrogStage.Shush, false)]
    [InlineData(100, MilkFrogStage.Calm, false)]
    [InlineData(199, MilkFrogStage.Calm, false)]
    [InlineData(200, MilkFrogStage.Thinking, false)]
    [InlineData(299, MilkFrogStage.Thinking, false)]
    [InlineData(300, MilkFrogStage.Shocked, true)]
    [InlineData(399, MilkFrogStage.Shocked, true)]
    [InlineData(400, MilkFrogStage.Laughing, true)]
    [InlineData(520, MilkFrogStage.Laughing, true)]
    public void Resolve_SwitchesMilkFrogStagesAcrossApmThresholds(
        int apm,
        MilkFrogStage expectedStage,
        bool expectedShake)
    {
        var state = MilkFrogResolver.Resolve(apm);

        Assert.Equal(expectedStage, state.Stage);
        Assert.Equal(expectedShake, state.ShakeAmplitude > 0.0);
    }

    [Fact]
    public void Resolve_AcceleratesLaughingPlaybackAndShakeAtHighApm()
    {
        var baseLaugh = MilkFrogResolver.Resolve(400);
        var turboLaugh = MilkFrogResolver.Resolve(560);

        Assert.Equal(MilkFrogStage.Laughing, baseLaugh.Stage);
        Assert.Equal(MilkFrogStage.Laughing, turboLaugh.Stage);
        Assert.True(turboLaugh.PlaybackSpeed > baseLaugh.PlaybackSpeed);
        Assert.True(turboLaugh.ShakeAmplitude > baseLaugh.ShakeAmplitude);
    }

    [Fact]
    public void AnimatedMilkFrogRepository_LoadsAllFiveStagesIncludingAnimatedLaughingGif()
    {
        foreach (var stage in Enum.GetValues<MilkFrogStage>())
        {
            var strip = AnimatedMilkFrogRepository.GetStrip(stage);
            Assert.NotNull(strip.PreviewFrame);
            Assert.True(strip.FrameDurationMs > 0);
            if (stage == MilkFrogStage.Laughing)
            {
                Assert.True(strip.Frames.Count >= 30, $"Expected animated laughing strip, got {strip.Frames.Count} frames");
            }
            else
            {
                Assert.Single(strip.Frames);
            }
        }

        Assert.NotNull(AnimatedMilkFrogRepository.GetSettingsPreviewIcon());
    }
}
