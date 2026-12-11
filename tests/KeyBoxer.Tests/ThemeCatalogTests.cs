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
    public void GetByIdOrDefault_ResolvesCaseInsensitivelyAndFallsBackToObsidian()
    {
        var neon = ThemeCatalog.GetByIdOrDefault("cyberneon");
        var fallback = ThemeCatalog.GetByIdOrDefault("unknown");

        Assert.Equal(ThemeCatalog.CyberNeonId, neon.Id);
        Assert.Equal(ThemeCatalog.ObsidianId, fallback.Id);
    }
}
