using System.IO;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Xml.Linq;
using KeyBoxer.Models;

namespace KeyBoxer.Services;

public sealed class GitHubReleaseClient
{
    public const string RepositoryOwner = "moeyui1";
    public const string RepositoryName = "keyboxer";
    public const string ReleasesPageUrl = $"https://github.com/{RepositoryOwner}/{RepositoryName}/releases";
    public const string LatestReleaseApiUrl = $"https://api.github.com/repos/{RepositoryOwner}/{RepositoryName}/releases/latest";
    public const string LatestReleaseWebUrl = $"https://github.com/{RepositoryOwner}/{RepositoryName}/releases/latest";
    public const string ReleasesAtomFeedUrl = $"https://github.com/{RepositoryOwner}/{RepositoryName}/releases.atom";

    private static readonly Regex MarkdownLinkRegex = new(@"\[([^\]]+)\]\(([^)]+)\)", RegexOptions.Compiled);
    private static readonly Regex HtmlTagRegex = new(@"<[^>]+>", RegexOptions.Compiled);

    private static readonly TimeSpan ApiTimeout = TimeSpan.FromSeconds(15);
    private static readonly TimeSpan DownloadTimeout = TimeSpan.FromMinutes(5);

    private readonly Func<HttpMessageHandler>? _handlerFactory;
    private readonly string _latestReleaseApiUrl;
    private readonly string _latestReleaseWebUrl;
    private readonly string _releasesAtomFeedUrl;

    public GitHubReleaseClient(
        Func<HttpMessageHandler>? handlerFactory = null,
        string? latestReleaseApiUrl = null,
        string? latestReleaseWebUrl = null,
        string? releasesAtomFeedUrl = null)
    {
        _handlerFactory = handlerFactory;
        _latestReleaseApiUrl = string.IsNullOrWhiteSpace(latestReleaseApiUrl)
            ? LatestReleaseApiUrl
            : latestReleaseApiUrl;
        _latestReleaseWebUrl = string.IsNullOrWhiteSpace(latestReleaseWebUrl)
            ? LatestReleaseWebUrl
            : latestReleaseWebUrl;
        _releasesAtomFeedUrl = string.IsNullOrWhiteSpace(releasesAtomFeedUrl)
            ? ReleasesAtomFeedUrl
            : releasesAtomFeedUrl;
    }

    public async Task<ReleaseInfo?> FetchLatestReleaseAsync(
        SemanticVersion currentVersion,
        CancellationToken cancellationToken = default)
    {
        using var client = CreateHttpClient(currentVersion, ApiTimeout, allowAutoRedirect: true);
        using var request = new HttpRequestMessage(HttpMethod.Get, _latestReleaseApiUrl);
        request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/vnd.github+json"));
        request.Headers.Add("X-GitHub-Api-Version", "2022-11-28");

        using var response = await client.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, cancellationToken)
            .ConfigureAwait(false);

        if (response.StatusCode is HttpStatusCode.Forbidden or HttpStatusCode.TooManyRequests)
        {
            return await FetchLatestViaWebRedirectAsync(currentVersion, cancellationToken).ConfigureAwait(false);
        }

        if (response.StatusCode == HttpStatusCode.NotFound)
        {
            return null;
        }

        response.EnsureSuccessStatusCode();

        var json = await response.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false);
        return ParseReleaseJson(json);
    }

    public async Task<string> DownloadTextAsync(
        string url,
        SemanticVersion currentVersion,
        CancellationToken cancellationToken = default)
    {
        EnsureTrustedDownloadUrl(url);

        using var client = CreateHttpClient(currentVersion, ApiTimeout, allowAutoRedirect: true);
        using var response = await client.GetAsync(url, HttpCompletionOption.ResponseHeadersRead, cancellationToken)
            .ConfigureAwait(false);
        response.EnsureSuccessStatusCode();
        return await response.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false);
    }

    public async Task DownloadFileAsync(
        string url,
        string destinationPath,
        SemanticVersion currentVersion,
        IProgress<UpdateDownloadProgress>? progress = null,
        CancellationToken cancellationToken = default)
    {
        EnsureTrustedDownloadUrl(url);

        var destinationDirectory = Path.GetDirectoryName(destinationPath);
        if (!string.IsNullOrEmpty(destinationDirectory))
        {
            Directory.CreateDirectory(destinationDirectory);
        }

        var tempPartPath = $"{destinationPath}.part";
        try
        {
            using var client = CreateHttpClient(currentVersion, DownloadTimeout, allowAutoRedirect: true);
            using var response = await client.GetAsync(url, HttpCompletionOption.ResponseHeadersRead, cancellationToken)
                .ConfigureAwait(false);
            response.EnsureSuccessStatusCode();

            var totalBytes = response.Content.Headers.ContentLength;
            await using (var remoteStream = await response.Content.ReadAsStreamAsync(cancellationToken).ConfigureAwait(false))
            await using (var localStream = new FileStream(
                tempPartPath,
                FileMode.Create,
                FileAccess.Write,
                FileShare.None,
                bufferSize: 64 * 1024,
                useAsync: true))
            {
                var buffer = new byte[64 * 1024];
                long received = 0;
                var lastReportTick = Environment.TickCount64;
                progress?.Report(new UpdateDownloadProgress(UpdateInstallStage.Downloading, 0, totalBytes));

                while (true)
                {
                    var bytesRead = await remoteStream.ReadAsync(buffer, cancellationToken).ConfigureAwait(false);
                    if (bytesRead <= 0)
                    {
                        break;
                    }

                    await localStream.WriteAsync(buffer.AsMemory(0, bytesRead), cancellationToken).ConfigureAwait(false);
                    received += bytesRead;

                    var nowTick = Environment.TickCount64;
                    if (nowTick - lastReportTick >= 60)
                    {
                        lastReportTick = nowTick;
                        progress?.Report(new UpdateDownloadProgress(UpdateInstallStage.Downloading, received, totalBytes));
                    }
                }

                progress?.Report(new UpdateDownloadProgress(UpdateInstallStage.Downloading, received, totalBytes));
            }

            File.Move(tempPartPath, destinationPath, overwrite: true);
        }
        finally
        {
            if (File.Exists(tempPartPath))
            {
                try
                {
                    File.Delete(tempPartPath);
                }
                catch
                {
                }
            }
        }
    }

    public static ReleaseInfo? ParseReleaseJson(string json)
    {
        using var document = JsonDocument.Parse(json);
        var root = document.RootElement;

        var isDraft = root.TryGetProperty("draft", out var draftElement) && draftElement.GetBoolean();
        var isPrerelease = root.TryGetProperty("prerelease", out var prereleaseElement) && prereleaseElement.GetBoolean();
        var tagName = root.TryGetProperty("tag_name", out var tagElement) ? tagElement.GetString() : null;
        if (string.IsNullOrWhiteSpace(tagName) || !SemanticVersion.TryParse(tagName, out var version) || version is null)
        {
            return null;
        }

        var htmlUrl = root.TryGetProperty("html_url", out var htmlUrlElement)
            ? htmlUrlElement.GetString()
            : null;
        if (string.IsNullOrWhiteSpace(htmlUrl))
        {
            htmlUrl = $"{ReleasesPageUrl}/tag/{tagName}";
        }

        var body = root.TryGetProperty("body", out var bodyElement)
            ? bodyElement.GetString() ?? string.Empty
            : string.Empty;

        var assets = new List<ReleaseAssetInfo>();
        if (root.TryGetProperty("assets", out var assetsElement) && assetsElement.ValueKind == JsonValueKind.Array)
        {
            foreach (var assetElement in assetsElement.EnumerateArray())
            {
                var name = assetElement.TryGetProperty("name", out var nameElement) ? nameElement.GetString() : null;
                var downloadUrl = assetElement.TryGetProperty("browser_download_url", out var urlElement)
                    ? urlElement.GetString()
                    : null;
                var size = assetElement.TryGetProperty("size", out var sizeElement) && sizeElement.TryGetInt64(out var parsedSize)
                    ? parsedSize
                    : 0L;

                if (!string.IsNullOrWhiteSpace(name) && !string.IsNullOrWhiteSpace(downloadUrl))
                {
                    assets.Add(new ReleaseAssetInfo(name, downloadUrl, size));
                }
            }
        }

        return new ReleaseInfo(
            TagName: tagName.Trim(),
            Version: version,
            HtmlUrl: htmlUrl,
            ReleaseNotes: body,
            IsPrerelease: isPrerelease,
            IsDraft: isDraft,
            Assets: assets);
    }

    public static ReleaseAssetInfo? SelectPackageAsset(ReleaseInfo release, AppDistributionChannel channel)
    {
        var preferredSuffix = channel == AppDistributionChannel.Portable
            ? "-win-x64-portable.zip"
            : "-win-x64-standalone.zip";
        var fallbackSuffix = channel == AppDistributionChannel.Portable
            ? "-win-x64-standalone.zip"
            : "-win-x64-portable.zip";

        return release.Assets.FirstOrDefault(asset =>
                asset.Name.EndsWith(preferredSuffix, StringComparison.OrdinalIgnoreCase))
            ?? release.Assets.FirstOrDefault(asset =>
                asset.Name.EndsWith(fallbackSuffix, StringComparison.OrdinalIgnoreCase))
            ?? release.Assets.FirstOrDefault(asset =>
                asset.Name.EndsWith(".zip", StringComparison.OrdinalIgnoreCase)
                && asset.Name.Contains("win-x64", StringComparison.OrdinalIgnoreCase));
    }

    public static ReleaseAssetInfo? SelectChecksumAsset(ReleaseInfo release)
    {
        return release.Assets.FirstOrDefault(asset =>
            string.Equals(asset.Name, "SHA256SUMS.txt", StringComparison.OrdinalIgnoreCase));
    }

    public static bool IsTrustedDownloadUrl(string? url)
    {
        if (string.IsNullOrWhiteSpace(url) || !Uri.TryCreate(url, UriKind.Absolute, out var uri))
        {
            return false;
        }

        if (!string.Equals(uri.Scheme, Uri.UriSchemeHttps, StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        var host = uri.Host;
        return host.Equals("github.com", StringComparison.OrdinalIgnoreCase)
            || host.Equals("api.github.com", StringComparison.OrdinalIgnoreCase)
            || host.EndsWith(".githubusercontent.com", StringComparison.OrdinalIgnoreCase);
    }

    public static string FormatReleaseNotesForDisplay(string? rawBody)
    {
        if (string.IsNullOrWhiteSpace(rawBody))
        {
            return string.Empty;
        }

        var normalized = rawBody.Replace("\r\n", "\n").Trim();
        var changesMarker = normalized.IndexOf("## What's Changed", StringComparison.OrdinalIgnoreCase);
        if (changesMarker >= 0)
        {
            normalized = normalized[changesMarker..];
        }

        var builder = new StringBuilder();
        var skippingDownloadsSection = false;
        foreach (var rawLine in normalized.Split('\n'))
        {
            var line = rawLine.Trim();
            if (line.StartsWith("## ", StringComparison.Ordinal))
            {
                var heading = line[3..].Trim();
                if (heading.StartsWith("Downloads", StringComparison.OrdinalIgnoreCase))
                {
                    skippingDownloadsSection = true;
                    continue;
                }

                skippingDownloadsSection = false;
                line = heading;
            }
            else if (skippingDownloadsSection)
            {
                continue;
            }

            if (line.Length == 0)
            {
                if (builder.Length > 0 && !builder.ToString().EndsWith("\n\n", StringComparison.Ordinal))
                {
                    builder.AppendLine();
                }

                continue;
            }

            if (line.StartsWith("### ", StringComparison.Ordinal))
            {
                line = line[4..].Trim();
            }
            else if (line.StartsWith("* ", StringComparison.Ordinal) || line.StartsWith("- ", StringComparison.Ordinal))
            {
                line = "• " + line[2..].Trim();
            }

            line = MarkdownLinkRegex.Replace(line, "$1");
            line = line.Replace("**", string.Empty).Replace("`", string.Empty);
            builder.AppendLine(line);
        }

        return builder.ToString().Trim();
    }

    public static string ParseReleaseNotesFromAtomFeed(string? atomXml, string tagName)
    {
        if (string.IsNullOrWhiteSpace(atomXml) || string.IsNullOrWhiteSpace(tagName))
        {
            return string.Empty;
        }

        try
        {
            var document = XDocument.Parse(atomXml);
            XNamespace atomNamespace = "http://www.w3.org/2005/Atom";
            var expectedTagSuffix = "/" + tagName.Trim();

            foreach (var entry in document.Descendants(atomNamespace + "entry"))
            {
                var entryId = entry.Element(atomNamespace + "id")?.Value ?? string.Empty;
                var entryLink = entry.Element(atomNamespace + "link")?.Attribute("href")?.Value ?? string.Empty;
                var matchesTag = entryId.EndsWith(expectedTagSuffix, StringComparison.OrdinalIgnoreCase)
                    || entryLink.EndsWith("/releases/tag/" + tagName.Trim(), StringComparison.OrdinalIgnoreCase);
                if (!matchesTag)
                {
                    continue;
                }

                var htmlContent = entry.Element(atomNamespace + "content")?.Value;
                return ConvertAtomHtmlToMarkdown(htmlContent);
            }
        }
        catch
        {
        }

        return string.Empty;
    }

    private static string ConvertAtomHtmlToMarkdown(string? html)
    {
        if (string.IsNullOrWhiteSpace(html))
        {
            return string.Empty;
        }

        var text = html.Replace("\r\n", "\n");
        text = Regex.Replace(text, @"<\s*h2[^>]*>", "\n## ", RegexOptions.IgnoreCase);
        text = Regex.Replace(text, @"<\s*/\s*h2\s*>", "\n", RegexOptions.IgnoreCase);
        text = Regex.Replace(text, @"<\s*h3[^>]*>", "\n### ", RegexOptions.IgnoreCase);
        text = Regex.Replace(text, @"<\s*/\s*h3\s*>", "\n", RegexOptions.IgnoreCase);
        text = Regex.Replace(text, @"<\s*li[^>]*>", "\n- ", RegexOptions.IgnoreCase);
        text = Regex.Replace(text, @"<\s*/\s*(li|p|div|ul|ol)\s*>", "\n", RegexOptions.IgnoreCase);
        text = Regex.Replace(text, @"<\s*br\s*/?\s*>", "\n", RegexOptions.IgnoreCase);
        text = HtmlTagRegex.Replace(text, string.Empty);
        return WebUtility.HtmlDecode(text).Trim();
    }

    private async Task<ReleaseInfo?> FetchLatestViaWebRedirectAsync(
        SemanticVersion currentVersion,
        CancellationToken cancellationToken)
    {
        using var client = CreateHttpClient(currentVersion, ApiTimeout, allowAutoRedirect: false);
        using var response = await client.GetAsync(_latestReleaseWebUrl, HttpCompletionOption.ResponseHeadersRead, cancellationToken)
            .ConfigureAwait(false);

        Uri? targetUri = null;
        if ((int)response.StatusCode is >= 300 and < 400 && response.Headers.Location is not null)
        {
            targetUri = response.Headers.Location.IsAbsoluteUri
                ? response.Headers.Location
                : new Uri(new Uri(_latestReleaseWebUrl), response.Headers.Location);
        }
        else if (response.IsSuccessStatusCode)
        {
            targetUri = response.RequestMessage?.RequestUri;
        }

        if (targetUri is null)
        {
            return null;
        }

        var path = targetUri.AbsolutePath;
        const string tagSegment = "/releases/tag/";
        var tagIndex = path.IndexOf(tagSegment, StringComparison.OrdinalIgnoreCase);
        if (tagIndex < 0)
        {
            return null;
        }

        var tagName = Uri.UnescapeDataString(path[(tagIndex + tagSegment.Length)..]).Trim('/');
        if (!SemanticVersion.TryParse(tagName, out var version) || version is null)
        {
            return null;
        }

        var downloadPrefix = $"https://github.com/{RepositoryOwner}/{RepositoryName}/releases/download/{tagName}";
        var assets = new List<ReleaseAssetInfo>
        {
            new($"KeyBoxer-{tagName}-win-x64-standalone.zip", $"{downloadPrefix}/KeyBoxer-{tagName}-win-x64-standalone.zip", 0),
            new($"KeyBoxer-{tagName}-win-x64-portable.zip", $"{downloadPrefix}/KeyBoxer-{tagName}-win-x64-portable.zip", 0),
            new("SHA256SUMS.txt", $"{downloadPrefix}/SHA256SUMS.txt", 0)
        };

        var releaseNotes = await TryFetchReleaseNotesFromAtomFeedAsync(tagName, currentVersion, cancellationToken)
            .ConfigureAwait(false);

        return new ReleaseInfo(
            TagName: tagName,
            Version: version,
            HtmlUrl: targetUri.ToString(),
            ReleaseNotes: releaseNotes,
            IsPrerelease: version.IsPrerelease,
            IsDraft: false,
            Assets: assets);
    }

    private async Task<string> TryFetchReleaseNotesFromAtomFeedAsync(
        string tagName,
        SemanticVersion currentVersion,
        CancellationToken cancellationToken)
    {
        try
        {
            using var client = CreateHttpClient(currentVersion, ApiTimeout, allowAutoRedirect: true);
            using var response = await client.GetAsync(_releasesAtomFeedUrl, cancellationToken).ConfigureAwait(false);
            if (!response.IsSuccessStatusCode)
            {
                return string.Empty;
            }

            var xml = await response.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false);
            return ParseReleaseNotesFromAtomFeed(xml, tagName);
        }
        catch
        {
            return string.Empty;
        }
    }
    private static void EnsureTrustedDownloadUrl(string url)
    {
        if (!IsTrustedDownloadUrl(url))
        {
            throw new InvalidOperationException($"Untrusted update URL rejected: {url}");
        }
    }

    private HttpClient CreateHttpClient(SemanticVersion currentVersion, TimeSpan timeout, bool allowAutoRedirect)
    {
        HttpMessageHandler handler;
        bool disposeHandler;
        if (_handlerFactory is not null)
        {
            handler = _handlerFactory();
            disposeHandler = true;
        }
        else
        {
            handler = new SocketsHttpHandler
            {
                AllowAutoRedirect = allowAutoRedirect,
                AutomaticDecompression = DecompressionMethods.GZip | DecompressionMethods.Deflate,
                PooledConnectionLifetime = TimeSpan.FromSeconds(15),
                ConnectTimeout = TimeSpan.FromSeconds(10)
            };
            disposeHandler = true;
        }

        var client = new HttpClient(handler, disposeHandler)
        {
            Timeout = timeout
        };
        client.DefaultRequestHeaders.UserAgent.ParseAdd($"KeyBoxer/{currentVersion.Major}.{currentVersion.Minor}.{currentVersion.Patch}");
        return client;
    }
}
