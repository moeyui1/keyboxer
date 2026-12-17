using System.Net;
using System.Net.Http;
using System.Text;
using KeyBoxer.Models;
using KeyBoxer.Services;
using Xunit;

namespace KeyBoxer.Tests;

public sealed class GitHubReleaseClientTests
{
    private const string SampleReleaseJson = """
        {
          "tag_name": "v1.4.0",
          "html_url": "https://github.com/moeyui1/keyboxer/releases/tag/v1.4.0",
          "draft": false,
          "prerelease": false,
          "body": "## Downloads / 下载说明\n- standalone\n\n## What's Changed\n* feat: add auto-update by @moeyui1",
          "assets": [
            {
              "name": "KeyBoxer-v1.4.0-win-x64-standalone.zip",
              "browser_download_url": "https://github.com/moeyui1/keyboxer/releases/download/v1.4.0/KeyBoxer-v1.4.0-win-x64-standalone.zip",
              "size": 71234567
            },
            {
              "name": "KeyBoxer-v1.4.0-win-x64-portable.zip",
              "browser_download_url": "https://github.com/moeyui1/keyboxer/releases/download/v1.4.0/KeyBoxer-v1.4.0-win-x64-portable.zip",
              "size": 4123456
            },
            {
              "name": "SHA256SUMS.txt",
              "browser_download_url": "https://github.com/moeyui1/keyboxer/releases/download/v1.4.0/SHA256SUMS.txt",
              "size": 210
            }
          ]
        }
        """;

    [Fact]
    public void SelectPackageAsset_PicksMatchingChannelAndChecksum()
    {
        var release = GitHubReleaseClient.ParseReleaseJson(SampleReleaseJson);
        Assert.NotNull(release);

        var portable = GitHubReleaseClient.SelectPackageAsset(release!, AppDistributionChannel.Portable);
        var standalone = GitHubReleaseClient.SelectPackageAsset(release!, AppDistributionChannel.Standalone);
        var checksum = GitHubReleaseClient.SelectChecksumAsset(release!);

        Assert.Equal("KeyBoxer-v1.4.0-win-x64-portable.zip", portable?.Name);
        Assert.Equal("KeyBoxer-v1.4.0-win-x64-standalone.zip", standalone?.Name);
        Assert.Equal("SHA256SUMS.txt", checksum?.Name);
    }

    [Fact]
    public async Task FetchLatestReleaseAsync_FallsBackToWebRedirectWhenApiRateLimited()
    {
        const string sampleAtomXml = """
            <?xml version="1.0" encoding="UTF-8"?>
            <feed xmlns="http://www.w3.org/2005/Atom">
              <entry>
                <id>tag:github.com,2008:Repository/123/v1.4.2</id>
                <link rel="alternate" type="text/html" href="https://github.com/moeyui1/keyboxer/releases/tag/v1.4.2"/>
                <content type="html">&lt;h2&gt;What's Changed&lt;/h2&gt;&lt;ul&gt;&lt;li&gt;feat: add milk frog sticker&lt;/li&gt;&lt;/ul&gt;&lt;h2&gt;Downloads / 下载说明&lt;/h2&gt;&lt;ul&gt;&lt;li&gt;standalone.zip&lt;/li&gt;&lt;/ul&gt;</content>
              </entry>
            </feed>
            """;

        var client = new GitHubReleaseClient(handlerFactory: () => new StubHttpMessageHandler(request =>
        {
            if (request.RequestUri!.AbsoluteUri.Contains("api.github.com", StringComparison.OrdinalIgnoreCase))
            {
                return new HttpResponseMessage(HttpStatusCode.Forbidden);
            }

            if (request.RequestUri!.AbsoluteUri.EndsWith("releases.atom", StringComparison.OrdinalIgnoreCase))
            {
                return new HttpResponseMessage(HttpStatusCode.OK)
                {
                    Content = new StringContent(sampleAtomXml, Encoding.UTF8, "application/atom+xml")
                };
            }

            var redirect = new HttpResponseMessage(HttpStatusCode.Redirect);
            redirect.Headers.Location = new Uri("https://github.com/moeyui1/keyboxer/releases/tag/v1.4.2");
            return redirect;
        }));

        var release = await client.FetchLatestReleaseAsync(new SemanticVersion(1, 3, 0));

        Assert.NotNull(release);
        Assert.Equal("v1.4.2", release!.TagName);
        Assert.Equal(new SemanticVersion(1, 4, 2), release.Version);
        Assert.NotNull(GitHubReleaseClient.SelectPackageAsset(release, AppDistributionChannel.Standalone));
        Assert.NotNull(GitHubReleaseClient.SelectChecksumAsset(release));

        var formatted = GitHubReleaseClient.FormatReleaseNotesForDisplay(release.ReleaseNotes);
        Assert.Contains("feat: add milk frog sticker", formatted);
        Assert.DoesNotContain("Downloads", formatted);
    }

    [Theory]
    [InlineData("https://github.com/moeyui1/keyboxer/releases/download/v1.3.0/KeyBoxer.zip", true)]
    [InlineData("https://objects.githubusercontent.com/github-production-release-asset/123", true)]
    [InlineData("http://github.com/moeyui1/keyboxer/releases/download/v1.3.0/KeyBoxer.zip", false)]
    [InlineData("https://evilgithub.com/KeyBoxer.zip", false)]
    [InlineData("https://example.com/KeyBoxer.zip", false)]
    public void IsTrustedDownloadUrl_OnlyAllowsHttpsGitHubHosts(string url, bool expected)
    {
        Assert.Equal(expected, GitHubReleaseClient.IsTrustedDownloadUrl(url));
    }

    [Fact]
    public void FormatReleaseNotesForDisplay_ExtractsWhatsChangedSectionCleanly()
    {
        var formatted = GitHubReleaseClient.FormatReleaseNotesForDisplay(
            "## Downloads\n- zip\n\n## What's Changed\n* **feat**: add `auto-update` ([PR #1](https://github.com/moeyui1/keyboxer))\n\n## Downloads / 下载说明\n- standalone.zip");

        Assert.StartsWith("What's Changed", formatted);
        Assert.Contains("• feat: add auto-update (PR #1)", formatted);
        Assert.DoesNotContain("Downloads", formatted);
        Assert.DoesNotContain("standalone.zip", formatted);
    }

    [Fact]
    public async Task Coordinator_DetectsNewerVersionAndRespectsSkippedVersionOnAutoCheck()
    {
        var releaseClient = new GitHubReleaseClient(handlerFactory: () => new StubHttpMessageHandler(_ =>
            new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent(SampleReleaseJson, Encoding.UTF8, "application/json")
            }));

        using var coordinator = new AppUpdateCoordinator(
            releaseClient,
            currentVersion: new SemanticVersion(1, 3, 0),
            channel: AppDistributionChannel.Portable);

        var autoNotifications = 0;
        coordinator.AutomaticUpdateDiscovered += (_, _) => autoNotifications++;

        var skippedResult = await coordinator.CheckForUpdatesAsync(isManual: false, skippedVersionTag: "v1.4.0");
        Assert.Equal(UpdateCheckStatus.UpdateAvailable, skippedResult.Status);
        Assert.Equal(0, autoNotifications);

        var unskippedResult = await coordinator.CheckForUpdatesAsync(isManual: false, skippedVersionTag: null);
        Assert.Equal(UpdateCheckStatus.UpdateAvailable, unskippedResult.Status);
        Assert.Equal("KeyBoxer-v1.4.0-win-x64-portable.zip", unskippedResult.PackageAsset?.Name);
        Assert.Equal(1, autoNotifications);

        await coordinator.CheckForUpdatesAsync(isManual: false, skippedVersionTag: null);
        Assert.Equal(1, autoNotifications);
    }

    [Fact]
    public async Task Coordinator_ReturnsUpToDateWhenAlreadyOnLatestVersion()
    {
        var releaseClient = new GitHubReleaseClient(handlerFactory: () => new StubHttpMessageHandler(_ =>
            new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent(SampleReleaseJson, Encoding.UTF8, "application/json")
            }));

        using var coordinator = new AppUpdateCoordinator(
            releaseClient,
            currentVersion: new SemanticVersion(1, 4, 0),
            channel: AppDistributionChannel.Standalone);

        var result = await coordinator.CheckForUpdatesAsync(isManual: true);

        Assert.Equal(UpdateCheckStatus.UpToDate, result.Status);
        Assert.False(result.IsUpdateAvailable);
    }

    private sealed class StubHttpMessageHandler(Func<HttpRequestMessage, HttpResponseMessage> responder)
        : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request,
            CancellationToken cancellationToken)
        {
            return Task.FromResult(responder(request));
        }
    }
}
