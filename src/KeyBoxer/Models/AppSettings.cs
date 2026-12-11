using System.Globalization;
using KeyBoxer.Services;

namespace KeyBoxer.Models;

public sealed class AppSettings
{
    public static readonly int[] SupportedWindowSeconds = [5, 10, 30, 60];
    public const double DefaultBackgroundOpacity = 0.60;

    public string ThemeId { get; set; } = ThemeCatalog.ObsidianId;
    public string BackgroundColorHex { get; set; } = "#14161B";
    public double BackgroundOpacity { get; set; } = DefaultBackgroundOpacity;
    public OverlaySizePreset SizePreset { get; set; } = OverlaySizePreset.Medium;
    public OverlayDisplayMode DisplayMode { get; set; } = OverlayDisplayMode.Minimal;
    public int WindowSeconds { get; set; } = 10;
    public bool ShowMoodEmoji { get; set; }
    public bool EnableSpeedColoring { get; set; } = true;
    public bool IgnoreRepeatedSameKey { get; set; } = true;
    public bool SnapToScreenEdges { get; set; } = true;
    public bool IsClickThroughLocked { get; set; }
    public bool AutoStartEnabled { get; set; }
    public double? WindowLeft { get; set; }
    public double? WindowTop { get; set; }

    public static AppSettings CreateDefault()
    {
        var defaultTheme = ThemeCatalog.DefaultTheme;
        return new AppSettings
        {
            ThemeId = defaultTheme.Id,
            BackgroundColorHex = defaultTheme.BackgroundHex,
            BackgroundOpacity = defaultTheme.BackgroundOpacity,
            SizePreset = OverlaySizePreset.Medium,
            DisplayMode = OverlayDisplayMode.Minimal,
            WindowSeconds = 10,
            ShowMoodEmoji = false,
            EnableSpeedColoring = true,
            IgnoreRepeatedSameKey = true,
            SnapToScreenEdges = true,
            IsClickThroughLocked = false,
            AutoStartEnabled = false,
            WindowLeft = null,
            WindowTop = null
        };
    }

    public AppSettings Clone()
    {
        return new AppSettings
        {
            ThemeId = ThemeId,
            BackgroundColorHex = BackgroundColorHex,
            BackgroundOpacity = BackgroundOpacity,
            SizePreset = SizePreset,
            DisplayMode = DisplayMode,
            WindowSeconds = WindowSeconds,
            ShowMoodEmoji = ShowMoodEmoji,
            EnableSpeedColoring = EnableSpeedColoring,
            IgnoreRepeatedSameKey = IgnoreRepeatedSameKey,
            SnapToScreenEdges = SnapToScreenEdges,
            IsClickThroughLocked = IsClickThroughLocked,
            AutoStartEnabled = AutoStartEnabled,
            WindowLeft = WindowLeft,
            WindowTop = WindowTop
        };
    }

    public void ApplyThemeDefaults(ThemePreset theme)
    {
        ThemeId = theme.Id;
        BackgroundColorHex = theme.BackgroundHex;
        BackgroundOpacity = theme.BackgroundOpacity;
    }

    public void Normalize()
    {
        if (string.Equals(ThemeId, "EmojiFury", StringComparison.OrdinalIgnoreCase))
        {
            ThemeId = ThemeCatalog.ObsidianId;
            ShowMoodEmoji = true;
        }

        var resolvedTheme = ThemeCatalog.GetByIdOrDefault(ThemeId);
        ThemeId = resolvedTheme.Id;

        if (!TryNormalizeRgbHex(BackgroundColorHex, out var normalizedHex))
        {
            normalizedHex = resolvedTheme.BackgroundHex;
        }

        BackgroundColorHex = normalizedHex;

        if (double.IsNaN(BackgroundOpacity) || double.IsInfinity(BackgroundOpacity))
        {
            BackgroundOpacity = resolvedTheme.BackgroundOpacity;
        }
        else
        {
            BackgroundOpacity = Math.Clamp(BackgroundOpacity, 0.0, 1.0);
        }

        if (!Enum.IsDefined(SizePreset))
        {
            SizePreset = OverlaySizePreset.Medium;
        }

        if (!Enum.IsDefined(DisplayMode))
        {
            DisplayMode = OverlayDisplayMode.Minimal;
        }

        if (!SupportedWindowSeconds.Contains(WindowSeconds))
        {
            WindowSeconds = 10;
        }

        if (WindowLeft.HasValue && (double.IsNaN(WindowLeft.Value) || double.IsInfinity(WindowLeft.Value)))
        {
            WindowLeft = null;
        }

        if (WindowTop.HasValue && (double.IsNaN(WindowTop.Value) || double.IsInfinity(WindowTop.Value)))
        {
            WindowTop = null;
        }

        if (WindowLeft.HasValue != WindowTop.HasValue)
        {
            WindowLeft = null;
            WindowTop = null;
        }
    }

    public static bool TryNormalizeRgbHex(string? rawInput, out string normalizedHex)
    {
        normalizedHex = string.Empty;
        if (string.IsNullOrWhiteSpace(rawInput))
        {
            return false;
        }

        var trimmed = rawInput.Trim();
        if (trimmed.StartsWith('#'))
        {
            trimmed = trimmed[1..];
        }

        if (trimmed.Length == 3)
        {
            trimmed = string.Concat(
                trimmed[0], trimmed[0],
                trimmed[1], trimmed[1],
                trimmed[2], trimmed[2]);
        }

        if (trimmed.Length != 6)
        {
            return false;
        }

        if (!uint.TryParse(trimmed, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out _))
        {
            return false;
        }

        normalizedHex = $"#{trimmed.ToUpperInvariant()}";
        return true;
    }

    public static (byte Red, byte Green, byte Blue) ParseRgbHexOrFallback(string? rawInput, (byte Red, byte Green, byte Blue) fallback)
    {
        if (!TryNormalizeRgbHex(rawInput, out var normalized))
        {
            return fallback;
        }

        var red = byte.Parse(normalized.AsSpan(1, 2), NumberStyles.HexNumber, CultureInfo.InvariantCulture);
        var green = byte.Parse(normalized.AsSpan(3, 2), NumberStyles.HexNumber, CultureInfo.InvariantCulture);
        var blue = byte.Parse(normalized.AsSpan(5, 2), NumberStyles.HexNumber, CultureInfo.InvariantCulture);
        return (red, green, blue);
    }
}
