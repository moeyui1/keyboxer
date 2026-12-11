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

        Assert.Equal(ThemeCatalog.ObsidianId, settings.ThemeId);
        Assert.Equal("#14161B", settings.BackgroundColorHex);
        Assert.Equal(0.60, settings.BackgroundOpacity, precision: 5);
        Assert.Equal(10, settings.WindowSeconds);
        Assert.Equal(OverlaySizePreset.Medium, settings.SizePreset);
        Assert.Equal(OverlayDisplayMode.Minimal, settings.DisplayMode);
        Assert.False(settings.ShowMoodEmoji);
        Assert.True(settings.EnableSpeedColoring);
        Assert.True(settings.IgnoreRepeatedSameKey);
        Assert.True(settings.SnapToScreenEdges);
        Assert.False(settings.IsClickThroughLocked);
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
            SizePreset = OverlaySizePreset.Large,
            DisplayMode = OverlayDisplayMode.Standard,
            WindowSeconds = 30,
            ShowMoodEmoji = true,
            EnableSpeedColoring = false,
            IgnoreRepeatedSameKey = false,
            SnapToScreenEdges = false,
            IsClickThroughLocked = true,
            AutoStartEnabled = true,
            WindowLeft = 420.5,
            WindowTop = 36.0
        };

        store.Save(expected);
        var loaded = store.Load();

        Assert.Equal(ThemeCatalog.CyberNeonId, loaded.ThemeId);
        Assert.Equal("#1E293B", loaded.BackgroundColorHex);
        Assert.Equal(0.65, loaded.BackgroundOpacity, precision: 5);
        Assert.Equal(OverlaySizePreset.Large, loaded.SizePreset);
        Assert.Equal(OverlayDisplayMode.Standard, loaded.DisplayMode);
        Assert.Equal(30, loaded.WindowSeconds);
        Assert.True(loaded.ShowMoodEmoji);
        Assert.False(loaded.EnableSpeedColoring);
        Assert.False(loaded.IgnoreRepeatedSameKey);
        Assert.False(loaded.SnapToScreenEdges);
        Assert.True(loaded.IsClickThroughLocked);
        Assert.True(loaded.AutoStartEnabled);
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

        Assert.Equal(ThemeCatalog.ObsidianId, loaded.ThemeId);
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

        Assert.Equal(ThemeCatalog.ObsidianId, loaded.ThemeId);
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
        Assert.Equal(OverlayDisplayMode.Minimal, loaded.DisplayMode);
        Assert.True(loaded.EnableSpeedColoring);
        Assert.True(loaded.IgnoreRepeatedSameKey);
        Assert.True(loaded.SnapToScreenEdges);
    }

    [Fact]
    public void Load_MigratesLegacyEmojiFuryThemeToMoodEmojiToggle()
    {
        var filePath = Path.Combine(_tempDirectory, "legacy-emoji-theme.json");
        File.WriteAllText(
            filePath,
            """
            {
              "ThemeId": "EmojiFury",
              "BackgroundOpacity": 0.6
            }
            """);

        var store = new SettingsStore(filePath);
        var loaded = store.Load();

        Assert.Equal(ThemeCatalog.ObsidianId, loaded.ThemeId);
        Assert.True(loaded.ShowMoodEmoji);
    }

    public void Dispose()
    {
        if (Directory.Exists(_tempDirectory))
        {
            Directory.Delete(_tempDirectory, recursive: true);
        }
    }
}
