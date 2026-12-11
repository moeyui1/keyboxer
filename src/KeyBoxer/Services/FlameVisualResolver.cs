namespace KeyBoxer.Services;

public enum FlameTier
{
    Calm,
    Blazing,
    Inferno
}

public readonly record struct FlameVisualState(
    FlameTier Tier,
    double Scale,
    double Opacity,
    double PlaybackSpeed,
    double SwayAmplitude);

public static class FlameVisualResolver
{
    public const int BlazingThreshold = 80;
    public const int InfernoThreshold = 200;
    public const double MaxIntensityApm = 260.0;
    public const double MinScale = 0.42;
    public const double MaxScale = 1.18;
    public const double MinOpacity = 0.62;
    public const double MinPlaybackSpeed = 0.55;
    public const double MaxPlaybackSpeed = 2.00;

    public static FlameVisualState Resolve(double apm)
    {
        var safeApm = Math.Max(0.0, apm);
        var normalized = Math.Clamp(safeApm / MaxIntensityApm, 0.0, 1.0);
        var eased = Math.Pow(normalized, 0.85);

        var scale = MinScale + eased * (MaxScale - MinScale);
        var opacity = MinOpacity + eased * (1.0 - MinOpacity);
        var playbackSpeed = MinPlaybackSpeed + eased * (MaxPlaybackSpeed - MinPlaybackSpeed);
        var swayAmplitude = safeApm >= 120.0
            ? Math.Clamp((safeApm - 120.0) / 140.0, 0.0, 1.0) * 0.95
            : 0.0;

        var tier = safeApm >= InfernoThreshold
            ? FlameTier.Inferno
            : safeApm >= BlazingThreshold
                ? FlameTier.Blazing
                : FlameTier.Calm;

        return new FlameVisualState(tier, scale, opacity, playbackSpeed, swayAmplitude);
    }
}
