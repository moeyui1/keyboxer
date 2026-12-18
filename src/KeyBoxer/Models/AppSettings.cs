using System.Globalization;
using System.Text.Json.Serialization;
using KeyBoxer.Services;

namespace KeyBoxer.Models;

public sealed class AppSettings
{
    public static readonly int[] SupportedWindowSeconds = [5, 10, 30, 60];
    public const double DefaultBackgroundOpacity = 0.60;

    private OverlayNumberMode _numberMode = OverlayNumberMode.Number;

    public string ThemeId { get; set; } = ThemeCatalog.FrostedLightId;
    public string BackgroundColorHex { get; set; } = "#F8FAFC";
    public double BackgroundOpacity { get; set; } = DefaultBackgroundOpacity;
    public bool EnableFrostedGlass { get; set; } = true;
    public OverlaySizePreset SizePreset { get; set; } = OverlaySizePreset.Small;
    public OverlayFontPreset FontPreset { get; set; } = OverlayFontPreset.Outfit;
    public AppLanguage Language { get; set; } = AppLanguage.Auto;
    public OverlayStickerMode StickerMode { get; set; } = OverlayStickerMode.MoodEmoji;
    public OverlayNumberMode NumberMode
    {
        get => _numberMode;
        set => _numberMode = value;
    }

    public bool ShowApmNumber
    {
        get => _numberMode is OverlayNumberMode.Number or OverlayNumberMode.NumberAndBar;
        set
        {
            if (_numberMode is OverlayNumberMode.ProgressBar or OverlayNumberMode.NumberAndBar)
            {
                return;
            }

            _numberMode = value ? OverlayNumberMode.Number : OverlayNumberMode.None;
        }
    }

    public bool ShowApmUnit { get; set; } = true;
    public OverlayChartMode ChartMode { get; set; } = OverlayChartMode.None;
    public int WindowSeconds { get; set; } = 10;
    public bool EnableSpeedColoring { get; set; } = true;
    public bool IgnoreRepeatedSameKey { get; set; } = true;
    public bool SnapToScreenEdges { get; set; } = true;
    public bool AutoHideAtScreenEdge { get; set; } = true;
    public bool FollowTypingCaret { get; set; } = true;
    public CompanionAnchorMode CompanionAnchor { get; set; } = CompanionAnchorMode.InputBoxEnd;
    public bool HideInFullscreen { get; set; } = true;
    public bool IsClickThroughLocked { get; set; }
    public bool AutoStartEnabled { get; set; }
    public bool AutoCheckUpdates { get; set; } = true;
    public string? SkippedUpdateVersion { get; set; }
    public double? WindowLeft { get; set; }
    public double? WindowTop { get; set; }

    [JsonPropertyName("DisplayMode")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public OverlayDisplayMode? LegacyDisplayMode { get; set; }

    [JsonPropertyName("ShowMoodEmoji")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public bool? LegacyShowMoodEmoji { get; set; }

    public static AppSettings CreateDefault()
    {
        var defaultTheme = ThemeCatalog.DefaultTheme;
        return new AppSettings
        {
            ThemeId = defaultTheme.Id,
            BackgroundColorHex = defaultTheme.BackgroundHex,
            BackgroundOpacity = defaultTheme.BackgroundOpacity,
            EnableFrostedGlass = true,
            SizePreset = OverlaySizePreset.Small,
            FontPreset = OverlayFontPreset.Outfit,
            Language = AppLanguage.Auto,
            StickerMode = OverlayStickerMode.MoodEmoji,
            NumberMode = OverlayNumberMode.Number,
            ShowApmUnit = true,
            ChartMode = OverlayChartMode.None,
            WindowSeconds = 10,
            EnableSpeedColoring = true,
            IgnoreRepeatedSameKey = true,
            SnapToScreenEdges = true,
            AutoHideAtScreenEdge = true,
            FollowTypingCaret = true,
            CompanionAnchor = CompanionAnchorMode.InputBoxEnd,
            HideInFullscreen = true,
            IsClickThroughLocked = false,
            AutoStartEnabled = false,
            AutoCheckUpdates = true,
            SkippedUpdateVersion = null,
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
            EnableFrostedGlass = EnableFrostedGlass,
            SizePreset = SizePreset,
            FontPreset = FontPreset,
            Language = Language,
            StickerMode = StickerMode,
            NumberMode = NumberMode,
            ShowApmUnit = ShowApmUnit,
            ChartMode = ChartMode,
            WindowSeconds = WindowSeconds,
            EnableSpeedColoring = EnableSpeedColoring,
            IgnoreRepeatedSameKey = IgnoreRepeatedSameKey,
            SnapToScreenEdges = SnapToScreenEdges,
            AutoHideAtScreenEdge = AutoHideAtScreenEdge,
            FollowTypingCaret = FollowTypingCaret,
            CompanionAnchor = CompanionAnchor,
            HideInFullscreen = HideInFullscreen,
            IsClickThroughLocked = IsClickThroughLocked,
            AutoStartEnabled = AutoStartEnabled,
            AutoCheckUpdates = AutoCheckUpdates,
            SkippedUpdateVersion = SkippedUpdateVersion,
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
            StickerMode = OverlayStickerMode.MoodEmoji;
        }

        if (LegacyShowMoodEmoji == true && StickerMode == OverlayStickerMode.None)
        {
            StickerMode = OverlayStickerMode.MoodEmoji;
        }

        if (LegacyDisplayMode == OverlayDisplayMode.Standard && ChartMode == OverlayChartMode.None)
        {
            ChartMode = OverlayChartMode.Sparkline3h;
        }

        LegacyShowMoodEmoji = null;
        LegacyDisplayMode = null;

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
            SizePreset = OverlaySizePreset.Small;
        }

        if (!Enum.IsDefined(FontPreset))
        {
            FontPreset = OverlayFontPreset.Outfit;
        }

        if (!Enum.IsDefined(Language))
        {
            Language = AppLanguage.Auto;
        }

        if (!Enum.IsDefined(StickerMode))
        {
            StickerMode = OverlayStickerMode.MoodEmoji;
        }

        if (!Enum.IsDefined(NumberMode))
        {
            NumberMode = OverlayNumberMode.Number;
        }

        if (!Enum.IsDefined(ChartMode))
        {
            ChartMode = OverlayChartMode.None;
        }

        if (!Enum.IsDefined(CompanionAnchor))
        {
            CompanionAnchor = CompanionAnchorMode.InputBoxEnd;
        }

        if (StickerMode == OverlayStickerMode.None && NumberMode == OverlayNumberMode.None && ChartMode == OverlayChartMode.None)
        {
            NumberMode = OverlayNumberMode.Number;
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

        SkippedUpdateVersion = string.IsNullOrWhiteSpace(SkippedUpdateVersion)
            ? null
            : SkippedUpdateVersion.Trim();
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
