using KeyBoxer.Models;

namespace KeyBoxer.Services;

public enum ApmSpeedTier
{
    Normal,
    Active,
    Fast,
    Blazing
}

public readonly record struct ApmColorResult(string ForegroundHex, ApmSpeedTier Tier);

public static class ApmColorResolver
{
    public const int ActiveThreshold = 120;
    public const int FastThreshold = 260;
    public const int BlazingThreshold = 400;

    public const string DarkActiveHex = "#38BDF8";
    public const string DarkFastHex = "#F59E0B";
    public const string DarkBlazingHex = "#FB7185";

    public const string LightActiveHex = "#0284C7";
    public const string LightFastHex = "#D97706";
    public const string LightBlazingHex = "#E11D48";

    public static ApmColorResult Resolve(int apm, AppSettings settings, ThemePreset theme)
    {
        if (!settings.EnableSpeedColoring || apm < ActiveThreshold)
        {
            return new ApmColorResult(theme.ForegroundHex, ApmSpeedTier.Normal);
        }

        var isLightSurface = IsLightSurface(settings.BackgroundColorHex, settings.BackgroundOpacity, theme.ForegroundHex);

        if (apm >= BlazingThreshold)
        {
            return new ApmColorResult(isLightSurface ? LightBlazingHex : DarkBlazingHex, ApmSpeedTier.Blazing);
        }

        if (apm >= FastThreshold)
        {
            return new ApmColorResult(isLightSurface ? LightFastHex : DarkFastHex, ApmSpeedTier.Fast);
        }

        return new ApmColorResult(isLightSurface ? LightActiveHex : DarkActiveHex, ApmSpeedTier.Active);
    }

    public static bool IsLightSurface(string backgroundHex, double backgroundOpacity, string themeForegroundHex)
    {
        if (backgroundOpacity >= 0.35)
        {
            var backgroundRgb = AppSettings.ParseRgbHexOrFallback(backgroundHex, (20, 22, 27));
            var luminance = ComputeLuminance(backgroundRgb.Red, backgroundRgb.Green, backgroundRgb.Blue);
            return luminance > 150.0;
        }

        var foregroundRgb = AppSettings.ParseRgbHexOrFallback(themeForegroundHex, (248, 250, 252));
        var foregroundLuminance = ComputeLuminance(foregroundRgb.Red, foregroundRgb.Green, foregroundRgb.Blue);
        return foregroundLuminance < 110.0;
    }

    public static bool IsLightSurface(AppSettings settings, ThemePreset theme)
    {
        return IsLightSurface(settings.BackgroundColorHex, settings.BackgroundOpacity, theme.ForegroundHex);
    }

    private static double ComputeLuminance(byte red, byte green, byte blue)
    {
        return 0.2126 * red + 0.7152 * green + 0.0722 * blue;
    }
}
