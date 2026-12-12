using System.Globalization;

namespace KeyBoxer.Models;

public sealed record SemanticVersion(int Major, int Minor, int Patch, string? Prerelease = null)
    : IComparable<SemanticVersion>
{
    public bool IsPrerelease => !string.IsNullOrWhiteSpace(Prerelease);

    public string TagString => IsPrerelease
        ? $"v{Major}.{Minor}.{Patch}-{Prerelease}"
        : $"v{Major}.{Minor}.{Patch}";

    public override string ToString() => TagString;

    public static bool TryParse(string? raw, out SemanticVersion? version)
    {
        version = null;
        if (string.IsNullOrWhiteSpace(raw))
        {
            return false;
        }

        var trimmed = raw.Trim();
        if (trimmed.StartsWith('v') || trimmed.StartsWith('V'))
        {
            trimmed = trimmed[1..];
        }

        var plusIndex = trimmed.IndexOf('+');
        if (plusIndex >= 0)
        {
            trimmed = trimmed[..plusIndex];
        }

        string? prerelease = null;
        var dashIndex = trimmed.IndexOf('-');
        if (dashIndex >= 0)
        {
            prerelease = trimmed[(dashIndex + 1)..].Trim();
            if (prerelease.Length == 0)
            {
                return false;
            }

            trimmed = trimmed[..dashIndex];
        }

        var parts = trimmed.Split('.');
        if (parts.Length < 2 || parts.Length > 4)
        {
            return false;
        }

        if (!int.TryParse(parts[0], NumberStyles.None, CultureInfo.InvariantCulture, out var major)
            || !int.TryParse(parts[1], NumberStyles.None, CultureInfo.InvariantCulture, out var minor))
        {
            return false;
        }

        var patch = 0;
        if (parts.Length >= 3
            && !int.TryParse(parts[2], NumberStyles.None, CultureInfo.InvariantCulture, out patch))
        {
            return false;
        }

        if (parts.Length == 4
            && !int.TryParse(parts[3], NumberStyles.None, CultureInfo.InvariantCulture, out _))
        {
            return false;
        }

        version = new SemanticVersion(major, minor, patch, prerelease);
        return true;
    }

    public int CompareTo(SemanticVersion? other)
    {
        if (other is null)
        {
            return 1;
        }

        var majorCompare = Major.CompareTo(other.Major);
        if (majorCompare != 0)
        {
            return majorCompare;
        }

        var minorCompare = Minor.CompareTo(other.Minor);
        if (minorCompare != 0)
        {
            return minorCompare;
        }

        var patchCompare = Patch.CompareTo(other.Patch);
        if (patchCompare != 0)
        {
            return patchCompare;
        }

        if (!IsPrerelease && !other.IsPrerelease)
        {
            return 0;
        }

        if (!IsPrerelease)
        {
            return 1;
        }

        if (!other.IsPrerelease)
        {
            return -1;
        }

        var leftParts = Prerelease!.Split('.');
        var rightParts = other.Prerelease!.Split('.');
        var minLength = Math.Min(leftParts.Length, rightParts.Length);

        for (var index = 0; index < minLength; index++)
        {
            var leftIsNumeric = int.TryParse(leftParts[index], NumberStyles.None, CultureInfo.InvariantCulture, out var leftNumber);
            var rightIsNumeric = int.TryParse(rightParts[index], NumberStyles.None, CultureInfo.InvariantCulture, out var rightNumber);

            int segmentCompare;
            if (leftIsNumeric && rightIsNumeric)
            {
                segmentCompare = leftNumber.CompareTo(rightNumber);
            }
            else if (leftIsNumeric)
            {
                segmentCompare = -1;
            }
            else if (rightIsNumeric)
            {
                segmentCompare = 1;
            }
            else
            {
                segmentCompare = string.CompareOrdinal(leftParts[index], rightParts[index]);
            }

            if (segmentCompare != 0)
            {
                return segmentCompare;
            }
        }

        return leftParts.Length.CompareTo(rightParts.Length);
    }

    public static bool operator >(SemanticVersion left, SemanticVersion right) => left.CompareTo(right) > 0;
    public static bool operator <(SemanticVersion left, SemanticVersion right) => left.CompareTo(right) < 0;
    public static bool operator >=(SemanticVersion left, SemanticVersion right) => left.CompareTo(right) >= 0;
    public static bool operator <=(SemanticVersion left, SemanticVersion right) => left.CompareTo(right) <= 0;
}

public sealed record ReleaseAssetInfo(string Name, string DownloadUrl, long SizeBytes);

public sealed record ReleaseInfo(
    string TagName,
    SemanticVersion Version,
    string HtmlUrl,
    string ReleaseNotes,
    bool IsPrerelease,
    bool IsDraft,
    IReadOnlyList<ReleaseAssetInfo> Assets);

public enum UpdateCheckStatus
{
    Idle,
    Checking,
    UpToDate,
    UpdateAvailable,
    Failed
}

public sealed record UpdateCheckResult(
    UpdateCheckStatus Status,
    SemanticVersion CurrentVersion,
    AppDistributionChannel Channel,
    ReleaseInfo? LatestRelease = null,
    ReleaseAssetInfo? PackageAsset = null,
    ReleaseAssetInfo? ChecksumAsset = null,
    string? ErrorMessage = null)
{
    public bool IsUpdateAvailable =>
        Status == UpdateCheckStatus.UpdateAvailable
        && LatestRelease is not null;
}

public enum UpdateInstallStage
{
    Downloading,
    Verifying,
    Extracting,
    LaunchingUpdater
}

public readonly record struct UpdateDownloadProgress(
    UpdateInstallStage Stage,
    long BytesReceived,
    long? TotalBytes)
{
    public double? Percentage => TotalBytes is > 0
        ? Math.Clamp(BytesReceived * 100.0 / TotalBytes.Value, 0.0, 100.0)
        : null;
}

public sealed record UpdateApplyOptions(
    string SourceDirectory,
    string TargetDirectory,
    int ParentProcessId,
    string ExecutableName,
    string StagingRootDirectory);

public sealed record PostUpdateCleanupOptions(
    string StagingRootDirectory,
    int UpdaterProcessId,
    string? UpdatedVersionTag);
