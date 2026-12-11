using KeyBoxer.Models;

namespace KeyBoxer.Services;

public static class ThemeCatalog
{
    public const string ObsidianId = "Obsidian";
    public const string MinimalTransparentId = "MinimalTransparent";
    public const string FrostedLightId = "FrostedLight";
    public const string CyberNeonId = "CyberNeon";
    public const string EmojiFuryId = "EmojiFury";

    public static readonly IReadOnlyList<ThemePreset> Themes =
    [
        new ThemePreset(
            Id: ObsidianId,
            DisplayName: "Obsidian 曜石暗黑",
            Description: "暗黑半透底 · 亮白数字 · 细微描边",
            BackgroundHex: "#14161B",
            BackgroundOpacity: 0.60,
            ForegroundHex: "#F8FAFC",
            BorderHex: "#FFFFFF",
            BorderOpacity: 0.14,
            BorderThickness: 1.0,
            TextShadowHex: "#000000",
            TextShadowOpacity: 0.25,
            TextShadowBlurRadius: 4.0),
        new ThemePreset(
            Id: MinimalTransparentId,
            DisplayName: "Transparent 纯净透明",
            Description: "纯透明底 · 高对比柔和阴影白字",
            BackgroundHex: "#000000",
            BackgroundOpacity: 0.0,
            ForegroundHex: "#FFFFFF",
            BorderHex: "#000000",
            BorderOpacity: 0.0,
            BorderThickness: 0.0,
            TextShadowHex: "#000000",
            TextShadowOpacity: 0.95,
            TextShadowBlurRadius: 5.0),
        new ThemePreset(
            Id: FrostedLightId,
            DisplayName: "Frosted Light 雾面浅白",
            Description: "浅白半透底 · 深灰数字 · 轻盈边界",
            BackgroundHex: "#F8FAFC",
            BackgroundOpacity: 0.60,
            ForegroundHex: "#1E293B",
            BorderHex: "#0F172A",
            BorderOpacity: 0.12,
            BorderThickness: 1.0,
            TextShadowHex: "#FFFFFF",
            TextShadowOpacity: 0.0,
            TextShadowBlurRadius: 0.0),
        new ThemePreset(
            Id: CyberNeonId,
            DisplayName: "Cyber Neon 赛博霓虹",
            Description: "深墨背景 · 青绿荧光数字 · 霓虹描边",
            BackgroundHex: "#0B111A",
            BackgroundOpacity: 0.60,
            ForegroundHex: "#22F5C8",
            BorderHex: "#22F5C8",
            BorderOpacity: 0.40,
            BorderThickness: 1.0,
            TextShadowHex: "#22F5C8",
            TextShadowOpacity: 0.45,
            TextShadowBlurRadius: 8.0),
        new ThemePreset(
            Id: EmojiFuryId,
            DisplayName: "Emoji Mood 动态情绪",
            Description: "空闲清闲 · 越敲越狂暴（6 阶表情 + 愤怒抖动与升温描边）",
            BackgroundHex: "#18141C",
            BackgroundOpacity: 0.60,
            ForegroundHex: "#FFF7ED",
            BorderHex: "#94A3B8",
            BorderOpacity: 0.42,
            BorderThickness: 1.2,
            TextShadowHex: "#000000",
            TextShadowOpacity: 0.35,
            TextShadowBlurRadius: 4.0,
            ShowMoodEmoji: true)
    ];

    public static readonly IReadOnlyList<OverlaySizeMetrics> SizePresets =
    [
        new OverlaySizeMetrics(OverlaySizePreset.Small, "小", 16.0, 8.5, 15.0, 9.0, 3.0, 8.0, 56.0, 66.0, 16.0, 8.5),
        new OverlaySizeMetrics(OverlaySizePreset.Medium, "中", 22.0, 10.0, 20.0, 12.0, 4.0, 10.0, 74.0, 82.0, 20.0, 9.5),
        new OverlaySizeMetrics(OverlaySizePreset.Large, "大", 30.0, 12.0, 27.0, 16.0, 6.0, 13.0, 96.0, 98.0, 26.0, 11.0)
    ];

    public static readonly IReadOnlyList<string> QuickColorSwatches =
    [
        "#14161B",
        "#000000",
        "#1E293B",
        "#0B111A",
        "#312E81",
        "#14532D",
        "#7C2D12",
        "#F8FAFC"
    ];

    public static ThemePreset DefaultTheme => Themes[0];

    public static ThemePreset GetByIdOrDefault(string? themeId)
    {
        if (string.IsNullOrWhiteSpace(themeId))
        {
            return DefaultTheme;
        }

        foreach (var theme in Themes)
        {
            if (string.Equals(theme.Id, themeId, StringComparison.OrdinalIgnoreCase))
            {
                return theme;
            }
        }

        return DefaultTheme;
    }

    public static OverlaySizeMetrics GetSizeMetrics(OverlaySizePreset preset)
    {
        foreach (var metrics in SizePresets)
        {
            if (metrics.Preset == preset)
            {
                return metrics;
            }
        }

        return SizePresets[1];
    }
}
