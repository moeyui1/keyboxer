using System.IO;
using KeyBoxer.Services;
using Xunit;

namespace KeyBoxer.Tests;

public sealed class AutoStartServiceTests : IDisposable
{
    private readonly string _tempDirectory;

    public AutoStartServiceTests()
    {
        _tempDirectory = Path.Combine(Path.GetTempPath(), "KeyBoxerAutoStartTests_" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_tempDirectory);
    }

    [Theory]
    [InlineData(null, false)]
    [InlineData(new string[0], false)]
    [InlineData(new[] { "--post-update", "v1.7.3" }, false)]
    [InlineData(new[] { "--startup" }, true)]
    [InlineData(new[] { "--STARTUP" }, true)]
    [InlineData(new[] { "--other", "--startup" }, true)]
    public void IsAutoStartLaunch_DetectsStartupArgumentCaseInsensitively(string[]? args, bool expected)
    {
        Assert.Equal(expected, AutoStartService.IsAutoStartLaunch(args));
    }

    [Fact]
    public void TrySetEnabled_CreatesReadsUpgradesAndRemovesStartupShortcut()
    {
        var fakeExecutable = Path.Combine(_tempDirectory, "KeyBoxer.exe");
        File.WriteAllBytes(fakeExecutable, [0x4D, 0x5A]);

        var startupDirectory = Path.Combine(_tempDirectory, "Startup");
        var service = new AutoStartService(startupDirectory);

        Assert.False(service.IsEnabled());
        Assert.True(service.TrySetEnabled(true, fakeExecutable));
        Assert.True(service.IsEnabled());

        var shortcutPath = service.GetShortcutPath();
        Assert.NotNull(shortcutPath);
        Assert.True(File.Exists(shortcutPath));

        var header = File.ReadAllBytes(shortcutPath);
        Assert.True(header.Length > 64);
        Assert.Equal(0x4C, header[0]);

        Assert.True(AutoStartService.TryReadShortcut(shortcutPath!, out var targetPath, out var arguments));
        Assert.Equal(fakeExecutable, targetPath, ignoreCase: true);
        Assert.Equal(AutoStartService.StartupArgument, arguments.Trim());

        AutoStartService.CreateShortcut(shortcutPath!, fakeExecutable, string.Empty);
        service.EnsureStartupArgumentIfPointingToCurrentProcess(fakeExecutable);
        Assert.True(AutoStartService.TryReadShortcut(shortcutPath!, out _, out var upgradedArguments));
        Assert.Equal(AutoStartService.StartupArgument, upgradedArguments.Trim());

        Assert.True(service.TrySetEnabled(false));
        Assert.False(service.IsEnabled());
        Assert.False(File.Exists(shortcutPath));
    }

    public void Dispose()
    {
        if (Directory.Exists(_tempDirectory))
        {
            Directory.Delete(_tempDirectory, recursive: true);
        }
    }
}
