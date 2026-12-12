using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
using System.Threading;
using System.Windows;
using System.Windows.Media;
using KeyBoxer.Models;
using KeyBoxer.Services;

namespace KeyBoxer.Views;

public partial class UpdateWindow : Window
{
    private readonly AppUpdateCoordinator _coordinator;
    private readonly bool? _canSelfUpdateOverride;
    private UpdateCheckResult _checkResult;
    private AppLanguage _language;
    private CancellationTokenSource? _installCts;
    private bool _isInstalling;

    public UpdateWindow(
        AppUpdateCoordinator coordinator,
        UpdateCheckResult checkResult,
        AppLanguage language,
        bool? canSelfUpdateOverride = null)
    {
        InitializeComponent();
        Icon = TrayIconFactory.CreateWindowIconSource();

        _coordinator = coordinator;
        _canSelfUpdateOverride = canSelfUpdateOverride;
        _checkResult = checkResult;
        _language = language;

        ApplyContent();
    }

    public event EventHandler<string>? SkipVersionRequested;
    public event EventHandler? RestartForUpdateRequested;

    public void RefreshState(UpdateCheckResult checkResult, AppLanguage language)
    {
        if (_isInstalling)
        {
            return;
        }

        _checkResult = checkResult;
        _language = language;
        ApplyContent();
    }

    private void ApplyContent()
    {
        var strings = LocalizationService.GetStrings(_language);
        var release = _checkResult.LatestRelease;
        var targetTag = release?.TagName ?? _checkResult.CurrentVersion.TagString;

        Title = strings.UpdateDialogTitle;
        HeaderTitleText.Text = strings.UpdateDialogHeader;
        VersionBadgeText.Text = targetTag;
        ReleaseNotesLabelText.Text = strings.UpdateDialogReleaseNotesLabel;
        SkipVersionButton.Content = strings.ButtonSkipVersion;
        ReleasePageButton.Content = strings.ButtonOpenReleasePage;
        LaterOrCancelButton.Content = _isInstalling ? strings.ButtonCancelDownload : strings.ButtonUpdateLater;
        InstallButton.Content = strings.ButtonInstallAndRestart;

        var versionMeta = string.Format(
            CultureInfo.CurrentUICulture,
            strings.UpdateDialogVersionMetaFormat,
            _checkResult.CurrentVersion.TagString,
            targetTag);

        if (_checkResult.PackageAsset is { } asset)
        {
            var channelName = asset.Name.Contains("portable", StringComparison.OrdinalIgnoreCase)
                ? "Portable"
                : "Standalone";
            var sizeText = asset.SizeBytes > 0 ? $" · {FormatBytes(asset.SizeBytes)}" : string.Empty;
            versionMeta = $"{versionMeta} · {channelName}{sizeText}";
        }

        VersionMetaText.Text = versionMeta;

        var formattedNotes = GitHubReleaseClient.FormatReleaseNotesForDisplay(release?.ReleaseNotes);
        ReleaseNotesTextBox.Text = string.IsNullOrWhiteSpace(formattedNotes)
            ? strings.UpdateDialogNoNotes
            : formattedNotes;

        var canSelfUpdate = _canSelfUpdateOverride ?? _coordinator.CanSelfUpdateInPlace;
        var hasVerifiedAssets = _checkResult.PackageAsset is not null && _checkResult.ChecksumAsset is not null;

        if (!canSelfUpdate)
        {
            NoticeBannerText.Text = strings.UpdateDialogDevBuildNotice;
            NoticeBanner.Visibility = Visibility.Visible;
            InstallButton.IsEnabled = false;
            InstallButton.Visibility = Visibility.Collapsed;
        }
        else if (!hasVerifiedAssets)
        {
            NoticeBannerText.Text = strings.UpdateDialogMissingAssetNotice;
            NoticeBanner.Visibility = Visibility.Visible;
            InstallButton.IsEnabled = false;
            InstallButton.Visibility = Visibility.Collapsed;
        }
        else
        {
            NoticeBanner.Visibility = Visibility.Collapsed;
            InstallButton.Visibility = Visibility.Visible;
            InstallButton.IsEnabled = !_isInstalling;
        }
    }

    private async void InstallButton_Click(object sender, RoutedEventArgs args)
    {
        if (_isInstalling)
        {
            return;
        }

        var strings = LocalizationService.GetStrings(_language);
        _isInstalling = true;
        _installCts = new CancellationTokenSource();

        InstallButton.IsEnabled = false;
        SkipVersionButton.IsEnabled = false;
        LaterOrCancelButton.Content = strings.ButtonCancelDownload;
        ProgressPanel.Visibility = Visibility.Visible;
        ProgressStatusText.Foreground = new SolidColorBrush(System.Windows.Media.Color.FromRgb(203, 213, 225));
        UpdateProgressBar.IsIndeterminate = true;
        UpdateProgressBar.Value = 0;
        ProgressStatusText.Text = string.Format(
            CultureInfo.CurrentUICulture,
            strings.UpdateDialogStageDownloadingFormat,
            "0%");

        var progress = new Progress<UpdateDownloadProgress>(UpdateProgressDisplay);

        try
        {
            var launched = await _coordinator.DownloadAndLaunchUpdateAsync(
                _checkResult,
                progress,
                _installCts.Token);

            if (launched)
            {
                RestartForUpdateRequested?.Invoke(this, EventArgs.Empty);
                Close();
                return;
            }

            ShowFailureStatus(strings.UpdateDialogCancelled);
        }
        catch (OperationCanceledException)
        {
            ShowFailureStatus(strings.UpdateDialogCancelled);
        }
        catch (Exception ex)
        {
            ShowFailureStatus(string.Format(
                CultureInfo.CurrentUICulture,
                strings.UpdateDialogErrorFormat,
                ex.Message));
        }
        finally
        {
            _isInstalling = false;
            _installCts?.Dispose();
            _installCts = null;
            SkipVersionButton.IsEnabled = true;
            LaterOrCancelButton.Content = strings.ButtonUpdateLater;
            InstallButton.IsEnabled = (_canSelfUpdateOverride ?? _coordinator.CanSelfUpdateInPlace)
                && _checkResult.PackageAsset is not null
                && _checkResult.ChecksumAsset is not null;
        }
    }

    private void UpdateProgressDisplay(UpdateDownloadProgress progress)
    {
        var strings = LocalizationService.GetStrings(_language);
        switch (progress.Stage)
        {
            case UpdateInstallStage.Downloading:
                if (progress.Percentage is { } pct && progress.TotalBytes is > 0)
                {
                    UpdateProgressBar.IsIndeterminate = false;
                    UpdateProgressBar.Value = pct;
                    var detail = $"{pct:0}% ({FormatBytes(progress.BytesReceived)} / {FormatBytes(progress.TotalBytes.Value)})";
                    ProgressStatusText.Text = string.Format(
                        CultureInfo.CurrentUICulture,
                        strings.UpdateDialogStageDownloadingFormat,
                        detail);
                }
                else
                {
                    UpdateProgressBar.IsIndeterminate = true;
                    ProgressStatusText.Text = string.Format(
                        CultureInfo.CurrentUICulture,
                        strings.UpdateDialogStageDownloadingFormat,
                        FormatBytes(progress.BytesReceived));
                }
                break;

            case UpdateInstallStage.Verifying:
                UpdateProgressBar.IsIndeterminate = true;
                ProgressStatusText.Text = strings.UpdateDialogStageVerifying;
                break;

            case UpdateInstallStage.Extracting:
                UpdateProgressBar.IsIndeterminate = true;
                ProgressStatusText.Text = strings.UpdateDialogStageExtracting;
                break;

            case UpdateInstallStage.LaunchingUpdater:
                UpdateProgressBar.IsIndeterminate = true;
                ProgressStatusText.Text = strings.UpdateDialogStageLaunching;
                break;
        }
    }

    private void ShowFailureStatus(string message)
    {
        UpdateProgressBar.IsIndeterminate = false;
        UpdateProgressBar.Value = 0;
        ProgressPanel.Visibility = Visibility.Visible;
        ProgressStatusText.Foreground = new SolidColorBrush(System.Windows.Media.Color.FromRgb(251, 191, 36));
        ProgressStatusText.Text = message;
    }

    private void SkipVersionButton_Click(object sender, RoutedEventArgs args)
    {
        if (_checkResult.LatestRelease is { } release)
        {
            SkipVersionRequested?.Invoke(this, release.TagName);
        }

        Close();
    }

    private void ReleasePageButton_Click(object sender, RoutedEventArgs args)
    {
        var url = _checkResult.LatestRelease?.HtmlUrl ?? GitHubReleaseClient.ReleasesPageUrl;
        if (!GitHubReleaseClient.IsTrustedDownloadUrl(url))
        {
            url = GitHubReleaseClient.ReleasesPageUrl;
        }

        try
        {
            Process.Start(new ProcessStartInfo
            {
                FileName = url,
                UseShellExecute = true
            });
        }
        catch
        {
        }
    }

    private void LaterOrCancelButton_Click(object sender, RoutedEventArgs args)
    {
        if (_isInstalling)
        {
            _installCts?.Cancel();
            return;
        }

        Close();
    }

    private void UpdateWindow_Closing(object? sender, CancelEventArgs args)
    {
        if (_isInstalling)
        {
            _installCts?.Cancel();
        }
    }

    public static string FormatBytes(long bytes)
    {
        if (bytes >= 1024L * 1024L)
        {
            return string.Format(CultureInfo.InvariantCulture, "{0:0.0} MB", bytes / (1024.0 * 1024.0));
        }

        if (bytes >= 1024L)
        {
            return string.Format(CultureInfo.InvariantCulture, "{0:0} KB", bytes / 1024.0);
        }

        return string.Format(CultureInfo.InvariantCulture, "{0} B", bytes);
    }
}
