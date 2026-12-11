namespace KeyBoxer.Models;

public enum OverlaySizePreset
{
    Small,
    Medium,
    Large
}

public sealed record OverlaySizeMetrics(
    OverlaySizePreset Preset,
    string DisplayName,
    double FontSize,
    double HorizontalPadding,
    double VerticalPadding,
    double CornerRadius,
    double MinWidth);
