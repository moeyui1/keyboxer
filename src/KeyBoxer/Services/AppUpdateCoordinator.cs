using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Threading;
using KeyBoxer.Models;

namespace KeyBoxer.Services;

public sealed class AppUpdateCoordinator : IDisposable
{
    private static readonly TimeSpan InitialAutoCheckDelay = TimeSpan.FromSeconds(12);
    private static readonly TimeSpan PeriodicCheckInterval = TimeSpan.FromHours(6);

    private readonly GitHubReleaseClient _releaseClient;
    private readonly SemaphoreSlim _checkGate = new(1, 1);
    private readonly object _timerLock = new();
    private System.Threading.Timer? _autoCheckTimer;
    private bool _autoCheckEnabled;
    private bool _isDisposed;
    private string? _lastNotifiedTag;
    private UpdateCheckResult _latestResult;

    public AppUpdateCoordinator(
        GitHubReleaseClient? releaseClient = null,
        SemanticVersion? currentVersion = null,
        AppDistributionChannel? channel = null)
    {
        _releaseClient = releaseClient ?? new GitHubReleaseClient();
        CurrentVersion = currentVersion ?? AppVersionInfo.GetCurrentVersion();
        DistributionChannel = channel ?? AppVersionInfo.DetectDistributionChannel();
        _latestResult = new UpdateCheckResult(UpdateCheckStatus.Idle, CurrentVersion, DistributionChannel);
    }

    public SemanticVersion CurrentVersion { get; }
    public AppDistributionChannel DistributionChannel { get; }
    public bool CanSelfUpdateInPlace => AppVersionInfo.CanSelfUpdateInPlace();
    public UpdateCheckResult LatestResult => _latestResult;
    public Func<string?>? GetSkippedVersionTag { get; set; }

    public event EventHandler<UpdateCheckResult>? StatusChanged;
    public event EventHandler<UpdateCheckResult>? AutomaticUpdateDiscovered;

    public void ConfigureAutoCheck(bool enabled)
    {
        lock (_timerLock)
        {
            if (_isDisposed)
            {
                return;
            }

            if (_autoCheckEnabled == enabled)
            {
                return;
            }

            _autoCheckEnabled = enabled;
            if (enabled)
            {
                _autoCheckTimer ??= new System.Threading.Timer(
                    OnAutoCheckTimerElapsed,
                    state: null,
                    dueTime: InitialAutoCheckDelay,
                    period: PeriodicCheckInterval);
            }
            else
            {
                _autoCheckTimer?.Dispose();
                _autoCheckTimer = null;
            }
        }
    }

    public async Task<UpdateCheckResult> CheckForUpdatesAsync(
        bool isManual,
        string? skippedVersionTag = null,
        CancellationToken cancellationToken = default)
    {
        if (_isDisposed)
        {
            return _latestResult;
        }

        if (!await _checkGate.WaitAsync(0, cancellationToken).ConfigureAwait(false))
        {
            return _latestResult;
        }

        try
        {
            var checkingResult = new UpdateCheckResult(
                UpdateCheckStatus.Checking,
                CurrentVersion,
                DistributionChannel,
                _latestResult.LatestRelease,
                _latestResult.PackageAsset,
                _latestResult.ChecksumAsset);
            PublishResult(checkingResult);

            var release = await _releaseClient.FetchLatestReleaseAsync(CurrentVersion, cancellationToken)
                .ConfigureAwait(false);

            if (release is null || release.IsDraft || release.IsPrerelease || release.Version <= CurrentVersion)
            {
                var upToDateResult = new UpdateCheckResult(
                    UpdateCheckStatus.UpToDate,
                    CurrentVersion,
                    DistributionChannel,
                    LatestRelease: release);
                PublishResult(upToDateResult);
                return upToDateResult;
            }

            var packageAsset = GitHubReleaseClient.SelectPackageAsset(release, DistributionChannel);
            var checksumAsset = GitHubReleaseClient.SelectChecksumAsset(release);

            var updateAvailableResult = new UpdateCheckResult(
                UpdateCheckStatus.UpdateAvailable,
                CurrentVersion,
                DistributionChannel,
                LatestRelease: release,
                PackageAsset: packageAsset,
                ChecksumAsset: checksumAsset);
            PublishResult(updateAvailableResult);

            if (!isManual
                && !string.Equals(skippedVersionTag, release.TagName, StringComparison.OrdinalIgnoreCase)
                && !string.Equals(_lastNotifiedTag, release.TagName, StringComparison.OrdinalIgnoreCase))
            {
                _lastNotifiedTag = release.TagName;
                AutomaticUpdateDiscovered?.Invoke(this, updateAvailableResult);
            }

            return updateAvailableResult;
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception ex)
        {
            var failedResult = new UpdateCheckResult(
                UpdateCheckStatus.Failed,
                CurrentVersion,
                DistributionChannel,
                ErrorMessage: ex.Message);
            PublishResult(failedResult);
            return failedResult;
        }
        finally
        {
            _checkGate.Release();
        }
    }

    public async Task<bool> DownloadAndLaunchUpdateAsync(
        UpdateCheckResult checkResult,
        IProgress<UpdateDownloadProgress>? progress = null,
        CancellationToken cancellationToken = default)
    {
        if (checkResult.LatestRelease is null || checkResult.PackageAsset is null)
        {
            throw new InvalidOperationException("No downloadable release package was found.");
        }

        if (checkResult.ChecksumAsset is null)
        {
            throw new InvalidOperationException("Release SHA256SUMS.txt is missing; automatic install aborted for safety.");
        }

        var currentProcessPath = Environment.ProcessPath;
        if (!AppVersionInfo.CanSelfUpdateInPlace(currentProcessPath) || string.IsNullOrWhiteSpace(currentProcessPath))
        {
            throw new InvalidOperationException("In-place auto-update is only available for standalone or portable release builds.");
        }

        var targetDirectory = Path.GetDirectoryName(currentProcessPath)!;
        var executableName = Path.GetFileName(currentProcessPath);
        var stagingRoot = Path.Combine(
            UpdateApplier.GetDefaultUpdatesRootDirectory(),
            $"{SanitizePathSegment(checkResult.LatestRelease.TagName)}-{Guid.NewGuid():N}");
        var zipPath = Path.Combine(stagingRoot, checkResult.PackageAsset.Name);
        var extractedDir = Path.Combine(stagingRoot, "extracted");

        Directory.CreateDirectory(stagingRoot);

        try
        {
            var checksumText = await _releaseClient.DownloadTextAsync(
                checkResult.ChecksumAsset.DownloadUrl,
                CurrentVersion,
                cancellationToken).ConfigureAwait(false);

            var checksumMap = UpdateChecksumVerifier.ParseSha256Sums(checksumText);
            if (!checksumMap.TryGetValue(checkResult.PackageAsset.Name, out var expectedHash))
            {
                throw new InvalidOperationException($"SHA256SUMS.txt does not contain a checksum entry for {checkResult.PackageAsset.Name}.");
            }

            await _releaseClient.DownloadFileAsync(
                checkResult.PackageAsset.DownloadUrl,
                zipPath,
                CurrentVersion,
                progress,
                cancellationToken).ConfigureAwait(false);

            progress?.Report(new UpdateDownloadProgress(UpdateInstallStage.Verifying, 0, null));
            var hashMatches = await UpdateChecksumVerifier.VerifyFileAsync(zipPath, expectedHash, cancellationToken)
                .ConfigureAwait(false);
            if (!hashMatches)
            {
                throw new InvalidOperationException("Downloaded update package failed SHA-256 verification.");
            }

            progress?.Report(new UpdateDownloadProgress(UpdateInstallStage.Extracting, 0, null));
            var stagedExePath = await Task.Run(
                () => UpdateApplier.ExtractZipSafely(zipPath, extractedDir, expectedExecutableName: "KeyBoxer.exe"),
                cancellationToken).ConfigureAwait(false);

            progress?.Report(new UpdateDownloadProgress(UpdateInstallStage.LaunchingUpdater, 0, null));
            var applyOptions = new UpdateApplyOptions(
                SourceDirectory: extractedDir,
                TargetDirectory: targetDirectory,
                ParentProcessId: Environment.ProcessId,
                ExecutableName: executableName,
                StagingRootDirectory: stagingRoot);

            var applyArgs = UpdateApplier.BuildApplyArguments(applyOptions);
            var needsElevation = !UpdateApplier.IsDirectoryWritable(targetDirectory);

            ProcessStartInfo startInfo;
            if (needsElevation)
            {
                startInfo = new ProcessStartInfo
                {
                    FileName = stagedExePath,
                    WorkingDirectory = extractedDir,
                    Arguments = UpdateApplier.FormatWindowsCommandLine(applyArgs),
                    UseShellExecute = true,
                    Verb = "runas"
                };
            }
            else
            {
                startInfo = new ProcessStartInfo
                {
                    FileName = stagedExePath,
                    WorkingDirectory = extractedDir,
                    UseShellExecute = false
                };
                foreach (var arg in applyArgs)
                {
                    startInfo.ArgumentList.Add(arg);
                }
            }

            try
            {
                var started = Process.Start(startInfo);
                return started is not null;
            }
            catch (Win32Exception ex) when (ex.NativeErrorCode == 1223)
            {
                throw new OperationCanceledException("Administrator permission prompt was cancelled.", ex);
            }
        }
        catch
        {
            try
            {
                if (Directory.Exists(stagingRoot))
                {
                    Directory.Delete(stagingRoot, recursive: true);
                }
            }
            catch
            {
            }

            throw;
        }
    }

    private void OnAutoCheckTimerElapsed(object? state)
    {
        if (_isDisposed || !_autoCheckEnabled)
        {
            return;
        }

        _ = Task.Run(async () =>
        {
            try
            {
                var skippedTag = GetSkippedVersionTag?.Invoke();
                await CheckForUpdatesAsync(isManual: false, skippedVersionTag: skippedTag).ConfigureAwait(false);
            }
            catch
            {
            }
        });
    }

    private void PublishResult(UpdateCheckResult result)
    {
        _latestResult = result;
        StatusChanged?.Invoke(this, result);
    }

    private static string SanitizePathSegment(string input)
    {
        var invalidChars = Path.GetInvalidFileNameChars();
        var chars = input.Select(ch => invalidChars.Contains(ch) ? '_' : ch).ToArray();
        return new string(chars);
    }

    public void Dispose()
    {
        lock (_timerLock)
        {
            if (_isDisposed)
            {
                return;
            }

            _isDisposed = true;
            _autoCheckEnabled = false;
            _autoCheckTimer?.Dispose();
            _autoCheckTimer = null;
        }

        _checkGate.Dispose();
    }
}
