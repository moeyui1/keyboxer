namespace KeyBoxer.Models;

public sealed record ThemePreset(
    string Id,
    string DisplayName,
    string Description,
    string BackgroundHex,
    double BackgroundOpacity,
    string ForegroundHex,
    string BorderHex,
    double BorderOpacity,
    double BorderThickness,
    string TextShadowHex,
    double TextShadowOpacity,
    double TextShadowBlurRadius,
    bool ShowMoodEmoji = false);
