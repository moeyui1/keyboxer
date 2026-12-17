namespace KeyBoxer.Services;

public enum MilkFrogStage
{
    Shush,
    Calm,
    Thinking,
    Shocked,
    Laughing
}

public readonly record struct MilkFrogState(
    MilkFrogStage Stage,
    double ShakeAmplitude,
    double ShakeFrequencyHz,
    double PlaybackSpeed);

public static class MilkFrogResolver
{
    public const int CalmThreshold = 100;
    public const int ThinkingThreshold = 200;
    public const int ShockedThreshold = 300;
    public const int LaughingThreshold = 400;

    public static readonly MilkFrogState ShushState = new(MilkFrogStage.Shush, 0.0, 0.0, 1.0);
    public static readonly MilkFrogState CalmState = new(MilkFrogStage.Calm, 0.0, 0.0, 1.0);
    public static readonly MilkFrogState ThinkingState = new(MilkFrogStage.Thinking, 0.0, 0.0, 1.0);
    public static readonly MilkFrogState ShockedState = new(MilkFrogStage.Shocked, 0.70, 20.0, 1.0);

    public static MilkFrogState Resolve(int apm)
    {
        if (apm < CalmThreshold)
        {
            return ShushState;
        }

        if (apm < ThinkingThreshold)
        {
            return CalmState;
        }

        if (apm < ShockedThreshold)
        {
            return ThinkingState;
        }

        if (apm < LaughingThreshold)
        {
            return ShockedState;
        }

        var overdriveRatio = Math.Clamp((apm - LaughingThreshold) / 160.0, 0.0, 1.0);
        var playbackSpeed = 1.0 + overdriveRatio * 0.45;
        var shakeAmplitude = 0.75 + overdriveRatio * 0.65;
        return new MilkFrogState(MilkFrogStage.Laughing, shakeAmplitude, 18.0 + overdriveRatio * 8.0, playbackSpeed);
    }
}
