using System.IO;
using KeyBoxer.Models;
using KeyBoxer.Services;
using Xunit;

namespace KeyBoxer.Tests;

public sealed class SettingsStoreTests : IDisposable
{
    private readonly string _tempDirectory;

    public SettingsStoreTests()
    {
        _tempDirectory = Path.Combine(Path.GetTempPath(), "KeyBoxerTests_" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_tempDirectory);
    }

    [Fact]
    public void Load_ReturnsDefaultsWhenFileDoesNotExist()
    {
        var store = new SettingsStore(Path.Combine(_tempDirectory, "missing.json"));
        var settings = store.Load();

        Assert.Equal(ThemeCatalog.FrostedLightId, settings.ThemeId);
        Assert.Equal("#F8FAFC", settings.BackgroundColorHex);
        Assert.Equal(0.60, settings.BackgroundOpacity, precision: 5);
        Assert.True(settings.EnableFrostedGlass);
        Assert.Equal(10, settings.WindowSeconds);
        Assert.Equal(OverlaySizePreset.Small, settings.SizePreset);
        Assert.Equal(OverlayFontPreset.Outfit, settings.FontPreset);
        Assert.Equal(AppLanguage.Auto, settings.Language);
        Assert.Equal(OverlayStickerMode.MoodEmoji, settings.StickerMode);
        Assert.Equal(OverlayNumberMode.Number, settings.NumberMode);
        Assert.True(settings.ShowApmNumber);
        Assert.True(settings.ShowApmUnit);
        Assert.Equal(OverlayChartMode.None, settings.ChartMode);
        Assert.True(settings.EnableSpeedColoring);
        Assert.True(settings.IgnoreRepeatedSameKey);
        Assert.True(settings.SnapToScreenEdges);
        Assert.True(settings.AutoHideAtScreenEdge);
        Assert.True(settings.FollowTypingCaret);
        Assert.Equal(CompanionAnchorMode.InputBoxEnd, settings.CompanionAnchor);
        Assert.True(settings.HideInFullscreen);
        Assert.False(settings.IsClickThroughLocked);
        Assert.True(settings.AutoCheckUpdates);
        Assert.Null(settings.SkippedUpdateVersion);
        Assert.Null(settings.WindowLeft);
        Assert.Null(settings.WindowTop);
    }

    [Fact]
    public void SaveAndLoad_RoundTripsCustomizedSettingsWithoutLeavingTempFiles()
    {
        var filePath = Path.Combine(_tempDirectory, "settings.json");
        var store = new SettingsStore(filePath);

        var expected = new AppSettings
        {
            ThemeId = ThemeCatalog.CyberNeonId,
            BackgroundColorHex = "1e293b",
            BackgroundOpacity = 0.65,
            EnableFrostedGlass = false,
            SizePreset = OverlaySizePreset.Large,
            FontPreset = OverlayFontPreset.ChakraPetch,
            Language = AppLanguage.English,
            StickerMode = OverlayStickerMode.Flame,
            NumberMode = OverlayNumberMode.ProgressBar,
            ShowApmUnit = false,
            ChartMode = OverlayChartMode.Sparkline3h,
            WindowSeconds = 30,
            EnableSpeedColoring = false,
            IgnoreRepeatedSameKey = false,
            SnapToScreenEdges = false,
            AutoHideAtScreenEdge = false,
            FollowTypingCaret = false,
            CompanionAnchor = CompanionAnchorMode.AboveCaret,
            HideInFullscreen = false,
            IsClickThroughLocked = true,
            AutoStartEnabled = true,
            AutoCheckUpdates = false,
            SkippedUpdateVersion = " v1.3.1 ",
            WindowLeft = 420.5,
            WindowTop = 36.0
        };

        store.Save(expected);
        var loaded = store.Load();

        Assert.Equal(ThemeCatalog.CyberNeonId, loaded.ThemeId);
        Assert.Equal("#1E293B", loaded.BackgroundColorHex);
        Assert.Equal(0.65, loaded.BackgroundOpacity, precision: 5);
        Assert.False(loaded.EnableFrostedGlass);
        Assert.Equal(OverlaySizePreset.Large, loaded.SizePreset);
        Assert.Equal(OverlayFontPreset.ChakraPetch, loaded.FontPreset);
        Assert.Equal(AppLanguage.English, loaded.Language);
        Assert.Equal(OverlayStickerMode.Flame, loaded.StickerMode);
        Assert.Equal(OverlayNumberMode.ProgressBar, loaded.NumberMode);
        Assert.False(loaded.ShowApmNumber);
        Assert.False(loaded.ShowApmUnit);
        Assert.Equal(OverlayChartMode.Sparkline3h, loaded.ChartMode);
        Assert.Equal(30, loaded.WindowSeconds);
        Assert.False(loaded.EnableSpeedColoring);
        Assert.False(loaded.IgnoreRepeatedSameKey);
        Assert.False(loaded.SnapToScreenEdges);
        Assert.False(loaded.AutoHideAtScreenEdge);
        Assert.False(loaded.FollowTypingCaret);
        Assert.Equal(CompanionAnchorMode.AboveCaret, loaded.CompanionAnchor);
        Assert.False(loaded.HideInFullscreen);
        Assert.True(loaded.IsClickThroughLocked);
        Assert.True(loaded.AutoStartEnabled);
        Assert.False(loaded.AutoCheckUpdates);
        Assert.Equal("v1.3.1", loaded.SkippedUpdateVersion);
        Assert.Equal(420.5, loaded.WindowLeft);
        Assert.Equal(36.0, loaded.WindowTop);

        var remainingFiles = Directory.GetFiles(_tempDirectory);
        Assert.Single(remainingFiles);
    }

    [Fact]
    public void Load_FallsBackToDefaultsWhenJsonIsCorrupted()
    {
        var filePath = Path.Combine(_tempDirectory, "corrupt.json");
        File.WriteAllText(filePath, "{ invalid json :::");

        var store = new SettingsStore(filePath);
        var loaded = store.Load();

        Assert.Equal(ThemeCatalog.FrostedLightId, loaded.ThemeId);
        Assert.Equal(10, loaded.WindowSeconds);
    }

    [Fact]
    public void Load_NormalizesInvalidFields()
    {
        var filePath = Path.Combine(_tempDirectory, "bad-fields.json");
        File.WriteAllText(
            filePath,
            """
            {
              "ThemeId": "NonExistentTheme",
              "BackgroundColorHex": "not-a-color",
              "BackgroundOpacity": 2.5,
              "WindowSeconds": 999,
              "WindowLeft": 100
            }
            """);

        var store = new SettingsStore(filePath);
        var loaded = store.Load();

        Assert.Equal(ThemeCatalog.FrostedLightId, loaded.ThemeId);
        Assert.Equal(ThemeCatalog.DefaultTheme.BackgroundHex, loaded.BackgroundColorHex);
        Assert.Equal(1.0, loaded.BackgroundOpacity);
        Assert.Equal(10, loaded.WindowSeconds);
        Assert.Null(loaded.WindowLeft);
        Assert.Null(loaded.WindowTop);
    }

    [Fact]
    public void Load_AppliesNewDefaultsForLegacyV1SettingsJson()
    {
        var filePath = Path.Combine(_tempDirectory, "legacy-v1.json");
        File.WriteAllText(
            filePath,
            """
            {
              "ThemeId": "CyberNeon",
              "BackgroundColorHex": "#0B111A",
              "BackgroundOpacity": 0.55,
              "SizePreset": "Small",
              "WindowSeconds": 10
            }
            """);

        var store = new SettingsStore(filePath);
        var loaded = store.Load();

        Assert.Equal(ThemeCatalog.CyberNeonId, loaded.ThemeId);
        Assert.Equal(0.55, loaded.BackgroundOpacity, precision: 5);
        Assert.Equal(OverlaySizePreset.Small, loaded.SizePreset);
        Assert.Equal(OverlayStickerMode.MoodEmoji, loaded.StickerMode);
        Assert.True(loaded.EnableFrostedGlass);
        Assert.Equal(OverlayNumberMode.Number, loaded.NumberMode);
        Assert.True(loaded.ShowApmNumber);
        Assert.Equal(OverlayChartMode.None, loaded.ChartMode);
        Assert.True(loaded.EnableSpeedColoring);
        Assert.True(loaded.IgnoreRepeatedSameKey);
        Assert.True(loaded.SnapToScreenEdges);
        Assert.True(loaded.AutoHideAtScreenEdge);
        Assert.True(loaded.FollowTypingCaret);
        Assert.True(loaded.HideInFullscreen);
        Assert.True(loaded.AutoCheckUpdates);
        Assert.Null(loaded.SkippedUpdateVersion);
    }

    [Fact]
    public void Load_MigratesLegacyV1DisplayModeAndShowMoodEmojiIntoThreePartSettings()
    {
        var filePath = Path.Combine(_tempDirectory, "legacy-emoji-theme.json");
        File.WriteAllText(
            filePath,
            """
            {
              "ThemeId": "Obsidian",
              "DisplayMode": "Standard",
              "ShowMoodEmoji": true,
              "BackgroundOpacity": 0.6
            }
            """);

        var store = new SettingsStore(filePath);
        var loaded = store.Load();

        Assert.Equal(ThemeCatalog.ObsidianId, loaded.ThemeId);
        Assert.Equal(OverlayStickerMode.MoodEmoji, loaded.StickerMode);
        Assert.Equal(OverlayChartMode.Sparkline3h, loaded.ChartMode);
        Assert.True(loaded.ShowApmNumber);
    }

    [Fact]
    public void Normalize_KeepsApmNumberVisibleWhenAllThreePartsAreDisabled()
    {
        var settings = AppSettings.CreateDefault();
        settings.StickerMode = OverlayStickerMode.None;
        settings.ShowApmNumber = false;
        settings.ChartMode = OverlayChartMode.None;

        settings.Normalize();

        Assert.True(settings.ShowApmNumber);
    }

    public void Dispose()
    {
        if (Directory.Exists(_tempDirectory))
        {
            Directory.Delete(_tempDirectory, recursive: true);
        }
    }
}
