using KeyBoxer.Models;
using Xunit;

namespace KeyBoxer.Tests;

public sealed class SemanticVersionTests
{
    [Theory]
    [InlineData("v1.2.3", 1, 2, 3, null)]
    [InlineData("1.2.3", 1, 2, 3, null)]
    [InlineData("V1.3.0+91b00a4deadbeef", 1, 3, 0, null)]
    [InlineData("1.4.0-beta.2+sha123", 1, 4, 0, "beta.2")]
    [InlineData("2.5", 2, 5, 0, null)]
    [InlineData("1.3.0.0", 1, 3, 0, null)]
    public void TryParse_ParsesValidVersionStrings(
        string input,
        int major,
        int minor,
        int patch,
        string? prerelease)
    {
        var parsed = SemanticVersion.TryParse(input, out var version);

        Assert.True(parsed);
        Assert.NotNull(version);
        Assert.Equal(major, version!.Major);
        Assert.Equal(minor, version.Minor);
        Assert.Equal(patch, version.Patch);
        Assert.Equal(prerelease, version.Prerelease);
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("abc")]
    [InlineData("v1")]
    [InlineData("1.2.3-")]
    [InlineData("1.a.3")]
    public void TryParse_RejectsInvalidStrings(string input)
    {
        Assert.False(SemanticVersion.TryParse(input, out var version));
        Assert.Null(version);
    }

    [Fact]
    public void CompareTo_OrdersStableAndPrereleaseVersionsCorrectly()
    {
        SemanticVersion[] ordered =
        [
            new(1, 2, 2),
            new(1, 2, 3),
            new(1, 3, 0, "alpha.1"),
            new(1, 3, 0, "beta.2"),
            new(1, 3, 0, "beta.10"),
            new(1, 3, 0),
            new(2, 0, 0)
        ];

        for (var index = 0; index < ordered.Length - 1; index++)
        {
            Assert.True(ordered[index] < ordered[index + 1], $"Expected {ordered[index]} < {ordered[index + 1]}");
            Assert.True(ordered[index + 1] > ordered[index]);
        }
    }
}
