using KeyBoxer.Services;
using Xunit;

namespace KeyBoxer.Tests;

public sealed class MoodEmojiResolverTests
{
    [Theory]
    [InlineData(0, MoodEmojiStage.Idle, "😴", false)]
    [InlineData(1, MoodEmojiStage.Relaxed, "😌", false)]
    [InlineData(59, MoodEmojiStage.Relaxed, "😌", false)]
    [InlineData(60, MoodEmojiStage.Focused, "🤨", false)]
    [InlineData(119, MoodEmojiStage.Focused, "🤨", false)]
    [InlineData(120, MoodEmojiStage.Steaming, "😤", true)]
    [InlineData(179, MoodEmojiStage.Steaming, "😤", true)]
    [InlineData(180, MoodEmojiStage.Angry, "😡", true)]
    [InlineData(239, MoodEmojiStage.Angry, "😡", true)]
    [InlineData(240, MoodEmojiStage.Furious, "🤬", true)]
    [InlineData(380, MoodEmojiStage.Furious, "🤬", true)]
    public void Resolve_EscalatesEmojiAndShakeAcrossApmThresholds(
        int apm,
        MoodEmojiStage expectedStage,
        string expectedEmoji,
        bool expectedShake)
    {
        var state = MoodEmojiResolver.Resolve(apm);

        Assert.Equal(expectedStage, state.Stage);
        Assert.Equal(expectedEmoji, state.Emoji);
        Assert.Equal(expectedShake, state.ShakeAmplitude > 0.0);
    }

    [Fact]
    public void Resolve_IncreasesShakeIntensityAsAngerEscalates()
    {
        var steaming = MoodEmojiResolver.Resolve(140);
        var angry = MoodEmojiResolver.Resolve(200);
        var furious = MoodEmojiResolver.Resolve(280);

        Assert.True(steaming.ShakeAmplitude < angry.ShakeAmplitude);
        Assert.True(angry.ShakeAmplitude < furious.ShakeAmplitude);
        Assert.True(steaming.ShakeFrequencyHz < angry.ShakeFrequencyHz);
        Assert.True(angry.ShakeFrequencyHz < furious.ShakeFrequencyHz);
    }

    [Theory]
    [InlineData(0.0, 60, 30, 0)]
    [InlineData(45.0, 60, 30, 1)]
    [InlineData(1800.0, 60, 30, 0)]
    [InlineData(1835.0, 60, 30, 1)]
    [InlineData(-10.0, 60, 30, 0)]
    public void ComputeFrameIndex_LoopsSmoothlyWithinFrameCount(
        double elapsedMs,
        int frameCount,
        int frameDurationMs,
        int expectedIndex)
    {
        var actual = AnimatedEmojiStrip.ComputeFrameIndex(elapsedMs, frameCount, frameDurationMs);
        Assert.Equal(expectedIndex, actual);
    }

    [Fact]
    public void AnimatedEmojiRepository_LoadsAllSixEmbeddedAnimatedStrips()
    {
        foreach (var stage in Enum.GetValues<MoodEmojiStage>())
        {
            var strip = AnimatedEmojiRepository.GetStrip(stage);
            Assert.True(strip.Frames.Count >= 30, $"Expected >= 30 frames for {stage}, got {strip.Frames.Count}");
            Assert.True(strip.FrameDurationMs > 0);
            Assert.NotNull(strip.PreviewFrame);
        }
    }
}
