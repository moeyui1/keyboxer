using System.Globalization;
using KeyBoxer.Models;
using KeyBoxer.Services;
using Xunit;

namespace KeyBoxer.Tests;

public sealed class LocalizationServiceTests
{
    [Theory]
    [InlineData(AppLanguage.Chinese, "en-US", AppLanguage.Chinese)]
    [InlineData(AppLanguage.English, "zh-CN", AppLanguage.English)]
    [InlineData(AppLanguage.Auto, "zh-CN", AppLanguage.Chinese)]
    [InlineData(AppLanguage.Auto, "zh-TW", AppLanguage.Chinese)]
    [InlineData(AppLanguage.Auto, "en-US", AppLanguage.English)]
    [InlineData(AppLanguage.Auto, "ja-JP", AppLanguage.English)]
    public void ResolveEffectiveLanguage_RespectsExplicitChoiceAndSystemFallback(
        AppLanguage configured,
        string cultureName,
        AppLanguage expected)
    {
        var actual = LocalizationService.ResolveEffectiveLanguage(configured, new CultureInfo(cultureName));
        Assert.Equal(expected, actual);
    }

    [Fact]
    public void GetStrings_ProvidesCompleteDistinctChineseAndEnglishCopy()
    {
        var zh = LocalizationService.GetStrings(AppLanguage.Chinese);
        var en = LocalizationService.GetStrings(AppLanguage.English);

        Assert.True(zh.IsChinese);
        Assert.False(en.IsChinese);
        Assert.NotEqual(zh.SettingsHeader, en.SettingsHeader);
        Assert.NotEqual(zh.MenuOpenSettings, en.MenuOpenSettings);
        Assert.NotEqual(zh.AutoSavedStatus, en.AutoSavedStatus);
        Assert.False(string.IsNullOrWhiteSpace(en.CheckIgnoreRepeatedKey));
        Assert.False(string.IsNullOrWhiteSpace(zh.CheckIgnoreRepeatedKey));
        Assert.NotEqual(zh.MenuCheckForUpdates, en.MenuCheckForUpdates);
        Assert.NotEqual(zh.ButtonInstallAndRestart, en.ButtonInstallAndRestart);
        Assert.NotEqual(zh.MenuAutoHideAtEdge, en.MenuAutoHideAtEdge);
        Assert.NotEqual(zh.CheckAutoHideAtEdge, en.CheckAutoHideAtEdge);
        Assert.NotEqual(zh.MenuFollowTypingCaret, en.MenuFollowTypingCaret);
        Assert.NotEqual(zh.CheckFollowTypingCaret, en.CheckFollowTypingCaret);
        Assert.NotEqual(zh.CheckEnableFrostedGlass, en.CheckEnableFrostedGlass);
        Assert.NotEqual(zh.NumberModeProgressBar, en.NumberModeProgressBar);
        Assert.NotEqual(zh.EdgeHandleTooltip, en.EdgeHandleTooltip);
        Assert.NotEqual(zh.TrayStartedTitle, en.TrayStartedTitle);
        Assert.NotEqual(zh.TrayStartedCompanionBody, en.TrayStartedCompanionBody);
        Assert.NotEqual(zh.TrayStartedOverlayBody, en.TrayStartedOverlayBody);
        Assert.NotEqual(zh.MenuMilkFrog, en.MenuMilkFrog);
        Assert.NotEqual(zh.StickerMilkFrog, en.StickerMilkFrog);
        Assert.NotEqual(zh.LabelCompanionAnchor, en.LabelCompanionAnchor);
        Assert.NotEqual(zh.CompanionAnchorInputBoxEnd, en.CompanionAnchorInputBoxEnd);
        Assert.NotEqual(zh.CompanionAnchorAboveCaret, en.CompanionAnchorAboveCaret);
        Assert.Contains("{0}", zh.MenuUpdateAvailableFormat);
        Assert.Contains("{0}", en.MenuUpdateAvailableFormat);
    }

    [Fact]
    public void FontCatalog_ProvidesDistinctNamesForAllThreeEmbeddedPresets()
    {
        Assert.Equal(3, FontCatalog.Presets.Count);
        Assert.Equal("Outfit", FontCatalog.GetFontFamilyName(OverlayFontPreset.Outfit));
        Assert.Equal("JetBrains Mono", FontCatalog.GetFontFamilyName(OverlayFontPreset.JetBrainsMono));
        Assert.Equal("Chakra Petch", FontCatalog.GetFontFamilyName(OverlayFontPreset.ChakraPetch));
    }
}
