using KeyBoxer.Models;
using KeyBoxer.Services;
using Xunit;

namespace KeyBoxer.Tests;

public sealed class ApmColorResolverTests
{
    [Theory]
    [InlineData(0, ApmSpeedTier.Normal, "#F8FAFC")]
    [InlineData(79, ApmSpeedTier.Normal, "#F8FAFC")]
    [InlineData(80, ApmSpeedTier.Active, ApmColorResolver.DarkActiveHex)]
    [InlineData(159, ApmSpeedTier.Active, ApmColorResolver.DarkActiveHex)]
    [InlineData(160, ApmSpeedTier.Fast, ApmColorResolver.DarkFastHex)]
    [InlineData(239, ApmSpeedTier.Fast, ApmColorResolver.DarkFastHex)]
    [InlineData(240, ApmSpeedTier.Blazing, ApmColorResolver.DarkBlazingHex)]
    [InlineData(360, ApmSpeedTier.Blazing, ApmColorResolver.DarkBlazingHex)]
    public void Resolve_UsesDarkPaletteAcrossThresholdsOnObsidianTheme(int apm, ApmSpeedTier expectedTier, string expectedHex)
    {
        var settings = AppSettings.CreateDefault();
        var theme = ThemeCatalog.GetByIdOrDefault(ThemeCatalog.ObsidianId);
        settings.ApplyThemeDefaults(theme);

        var result = ApmColorResolver.Resolve(apm, settings, theme);

        Assert.Equal(expectedTier, result.Tier);
        Assert.Equal(expectedHex, result.ForegroundHex);
    }

    [Theory]
    [InlineData(90, ApmSpeedTier.Active, ApmColorResolver.LightActiveHex)]
    [InlineData(180, ApmSpeedTier.Fast, ApmColorResolver.LightFastHex)]
    [InlineData(260, ApmSpeedTier.Blazing, ApmColorResolver.LightBlazingHex)]
    public void Resolve_UsesHighContrastLightPaletteOnFrostedLightTheme(int apm, ApmSpeedTier expectedTier, string expectedHex)
    {
        var theme = ThemeCatalog.GetByIdOrDefault(ThemeCatalog.FrostedLightId);
        var settings = AppSettings.CreateDefault();
        settings.ApplyThemeDefaults(theme);

        var result = ApmColorResolver.Resolve(apm, settings, theme);

        Assert.Equal(expectedTier, result.Tier);
        Assert.Equal(expectedHex, result.ForegroundHex);
    }

    [Fact]
    public void Resolve_WhenDisabledAlwaysReturnsThemeForeground()
    {
        var settings = AppSettings.CreateDefault();
        settings.EnableSpeedColoring = false;
        var theme = ThemeCatalog.GetByIdOrDefault(ThemeCatalog.CyberNeonId);
        settings.ApplyThemeDefaults(theme);

        var result = ApmColorResolver.Resolve(300, settings, theme);

        Assert.Equal(ApmSpeedTier.Normal, result.Tier);
        Assert.Equal(theme.ForegroundHex, result.ForegroundHex);
    }
}
