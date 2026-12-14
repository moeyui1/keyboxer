using KeyBoxer.Services;
using Xunit;

namespace KeyBoxer.Tests;

public sealed class AutoStartServiceTests
{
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
    public void BuildRunRegistryValue_QuotesExecutableAndAppendsStartupFlag()
    {
        var command = AutoStartService.BuildRunRegistryValue(@"C:\Program Files\KeyBoxer\KeyBoxer.exe");

        Assert.Equal("\"C:\\Program Files\\KeyBoxer\\KeyBoxer.exe\" --startup", command);
    }
}
