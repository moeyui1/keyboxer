using KeyBoxer.Models;
using KeyBoxer.Services;
using Xunit;

namespace KeyBoxer.Tests;

public sealed class ThemeCatalogTests
{
    [Fact]
    public void Themes_ContainsAllFourBuiltInPresetsWithValidColors()
    {
        Assert.Equal(4, ThemeCatalog.Themes.Count);

        foreach (var theme in ThemeCatalog.Themes)
        {
            Assert.True(AppSettings.TryNormalizeRgbHex(theme.BackgroundHex, out _));
            Assert.True(AppSettings.TryNormalizeRgbHex(theme.ForegroundHex, out _));
            Assert.True(AppSettings.TryNormalizeRgbHex(theme.BorderHex, out _));
            Assert.InRange(theme.BackgroundOpacity, 0.0, 1.0);
            Assert.InRange(theme.BorderOpacity, 0.0, 1.0);
        }

        Assert.Equal(0.60, ThemeCatalog.GetByIdOrDefault(ThemeCatalog.ObsidianId).BackgroundOpacity, precision: 5);
        Assert.Equal(0.60, ThemeCatalog.GetByIdOrDefault(ThemeCatalog.FrostedLightId).BackgroundOpacity, precision: 5);
        Assert.Equal(0.60, ThemeCatalog.GetByIdOrDefault(ThemeCatalog.CyberNeonId).BackgroundOpacity, precision: 5);
        Assert.Equal(0.0, ThemeCatalog.GetByIdOrDefault(ThemeCatalog.MinimalTransparentId).BackgroundOpacity, precision: 5);
    }

    [Fact]
    public void SizePresets_UseCompactSteppedDownFontSizes()
    {
        Assert.Equal(16.0, ThemeCatalog.GetSizeMetrics(OverlaySizePreset.Small).FontSize, precision: 5);
        Assert.Equal(22.0, ThemeCatalog.GetSizeMetrics(OverlaySizePreset.Medium).FontSize, precision: 5);
        Assert.Equal(30.0, ThemeCatalog.GetSizeMetrics(OverlaySizePreset.Large).FontSize, precision: 5);
        Assert.Equal(19.0, ThemeCatalog.GetSizeMetrics(OverlaySizePreset.Small).EmojiFontSize, precision: 5);
        Assert.Equal(25.0, ThemeCatalog.GetSizeMetrics(OverlaySizePreset.Medium).EmojiFontSize, precision: 5);
        Assert.Equal(33.0, ThemeCatalog.GetSizeMetrics(OverlaySizePreset.Large).EmojiFontSize, precision: 5);
    }

    [Theory]
    [InlineData("#abc", true, "#AABBCC")]
    [InlineData("14161b", true, "#14161B")]
    [InlineData(" #22f5c8 ", true, "#22F5C8")]
    [InlineData("#12345", false, "")]
    [InlineData("zzzzzz", false, "")]
    public void TryNormalizeRgbHex_ValidatesAndNormalizesInput(string raw, bool expectedSuccess, string expectedHex)
    {
        var actualSuccess = AppSettings.TryNormalizeRgbHex(raw, out var actualHex);

        Assert.Equal(expectedSuccess, actualSuccess);
        Assert.Equal(expectedHex, actualHex);
    }

    [Fact]
    public void GetByIdOrDefault_ResolvesCaseInsensitivelyAndFallsBackToFrostedLight()
    {
        var neon = ThemeCatalog.GetByIdOrDefault("cyberneon");
        var fallback = ThemeCatalog.GetByIdOrDefault("unknown");

        Assert.Equal(ThemeCatalog.CyberNeonId, neon.Id);
        Assert.Equal(ThemeCatalog.FrostedLightId, fallback.Id);
    }
}
