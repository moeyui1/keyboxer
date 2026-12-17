namespace KeyBoxer.Services;

public readonly record struct ApmProgressBarState(
    double FillRatio,
    bool IsOverflowing,
    double OverflowIntensity,
    double ShimmerSpeed,
    string StartHex,
    string EndHex,
    string GlowHex);

public readonly record struct OverdriveShakeOffset(
    double OffsetX,
    double OffsetY,
    bool IsActive);

public static class ApmProgressBarResolver
{
    public const double MaxApm = 400.0;
    public const double FullOverflowApm = 560.0;
    public const double OverdriveShakeThresholdApm = MaxApm;

    public static OverdriveShakeOffset ComputeOverdriveShake(
        double apm,
        double elapsedSeconds,
        double intensityScale = 1.0,
        double phaseOffsetRadians = 0.0)
    {
        if (apm < OverdriveShakeThresholdApm)
        {
            return new OverdriveShakeOffset(0.0, 0.0, false);
        }

        var normalizedIntensity = Math.Clamp(
            (apm - OverdriveShakeThresholdApm) / (FullOverflowApm - OverdriveShakeThresholdApm),
            0.0,
            1.0);
        var safeScale = Math.Clamp(intensityScale, 0.25, 2.0);
        var amplitude = (0.45 + normalizedIntensity * 0.70) * safeScale;
        var frequencyHz = 11.0 + normalizedIntensity * 4.5;
        var angle = elapsedSeconds * frequencyHz * Math.PI * 2.0 + phaseOffsetRadians;

        return new OverdriveShakeOffset(
            OffsetX: Math.Sin(angle) * amplitude,
            OffsetY: Math.Cos(angle * 1.37) * (amplitude * 0.62),
            IsActive: true);
    }

    public static ApmProgressBarState Resolve(double smoothApm, bool isLightSurface, bool enableSpeedColoring)
    {
        var clampedApm = Math.Max(0.0, smoothApm);
        var fillRatio = Math.Clamp(clampedApm / MaxApm, 0.0, 1.0);
        var isOverflowing = clampedApm > MaxApm;
        var overflowIntensity = isOverflowing
            ? Math.Clamp((clampedApm - MaxApm) / (FullOverflowApm - MaxApm), 0.15, 1.0)
            : 0.0;
        var shimmerSpeed = clampedApm <= 0.1
            ? 0.0
            : Math.Clamp(0.65 + (clampedApm / MaxApm) * 2.4 + overflowIntensity * 1.6, 0.65, 4.6);

        if (!enableSpeedColoring)
        {
            return isLightSurface
                ? new ApmProgressBarState(fillRatio, isOverflowing, overflowIntensity, shimmerSpeed, "#0F766E", "#14B8A6", "#2DD4BF")
                : new ApmProgressBarState(fillRatio, isOverflowing, overflowIntensity, shimmerSpeed, "#14B8A6", "#22F5C8", "#5EEAD4");
        }

        if (isOverflowing)
        {
            return new ApmProgressBarState(
                FillRatio: 1.0,
                IsOverflowing: true,
                OverflowIntensity: overflowIntensity,
                ShimmerSpeed: shimmerSpeed,
                StartHex: "#EF4444",
                EndHex: "#FDE047",
                GlowHex: "#FB923C");
        }

        if (clampedApm >= 330.0)
        {
            return isLightSurface
                ? new ApmProgressBarState(fillRatio, false, 0.0, shimmerSpeed, "#EA580C", "#E11D48", "#FB7185")
                : new ApmProgressBarState(fillRatio, false, 0.0, shimmerSpeed, "#F97316", "#FB7185", "#FDA4AF");
        }

        if (clampedApm >= 260.0)
        {
            return isLightSurface
                ? new ApmProgressBarState(fillRatio, false, 0.0, shimmerSpeed, "#D97706", "#EA580C", "#F59E0B")
                : new ApmProgressBarState(fillRatio, false, 0.0, shimmerSpeed, "#F59E0B", "#FB923C", "#FCD34D");
        }

        if (clampedApm >= 120.0)
        {
            return isLightSurface
                ? new ApmProgressBarState(fillRatio, false, 0.0, shimmerSpeed, "#0284C7", "#2563EB", "#38BDF8")
                : new ApmProgressBarState(fillRatio, false, 0.0, shimmerSpeed, "#0EA5E9", "#38BDF8", "#7DD3FC");
        }

        return isLightSurface
            ? new ApmProgressBarState(fillRatio, false, 0.0, shimmerSpeed, "#0D9488", "#10B981", "#34D399")
            : new ApmProgressBarState(fillRatio, false, 0.0, shimmerSpeed, "#10B981", "#22F5C8", "#5EEAD4");
    }
}
