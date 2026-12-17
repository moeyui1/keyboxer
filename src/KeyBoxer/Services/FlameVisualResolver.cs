namespace KeyBoxer.Services;

public enum FlameTier
{
    Ember,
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
    public const double IgniteThresholdApm = 30.0;
    public const int BlazingThreshold = 180;
    public const int InfernoThreshold = 400;
    public const double MaxIntensityApm = 450.0;
    public const double EmberScale = 1.0;
    public const double EmberOpacity = 0.96;
    public const double EmberPlaybackSpeed = 0.85;
    public const double MinActiveScale = 0.50;
    public const double MaxScale = 1.18;
    public const double MinActiveOpacity = 0.85;
    public const double MinActivePlaybackSpeed = 0.75;
    public const double MaxPlaybackSpeed = 2.05;

    public static FlameVisualState Resolve(double apm)
    {
        var safeApm = Math.Max(0.0, apm);
        if (safeApm < IgniteThresholdApm)
        {
            return new FlameVisualState(
                FlameTier.Ember,
                EmberScale,
                EmberOpacity,
                EmberPlaybackSpeed,
                0.0);
        }

        var normalized = Math.Clamp((safeApm - IgniteThresholdApm) / (MaxIntensityApm - IgniteThresholdApm), 0.0, 1.0);
        var eased = Math.Pow(normalized, 0.85);

        var scale = MinActiveScale + eased * (MaxScale - MinActiveScale);
        var opacity = MinActiveOpacity + eased * (1.0 - MinActiveOpacity);
        var playbackSpeed = MinActivePlaybackSpeed + eased * (MaxPlaybackSpeed - MinActivePlaybackSpeed);
        var swayAmplitude = safeApm >= 220.0
            ? Math.Clamp((safeApm - 220.0) / 230.0, 0.0, 1.0) * 0.95
            : 0.0;

        var tier = safeApm >= InfernoThreshold
            ? FlameTier.Inferno
            : safeApm >= BlazingThreshold
                ? FlameTier.Blazing
                : FlameTier.Calm;

        return new FlameVisualState(tier, scale, opacity, playbackSpeed, swayAmplitude);
    }
}
