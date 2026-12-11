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
    [InlineData(180, MoodEmojiStage.Angry, "😠", true)]
    [InlineData(239, MoodEmojiStage.Angry, "😠", true)]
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
}
