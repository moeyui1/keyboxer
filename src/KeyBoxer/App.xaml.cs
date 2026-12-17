using System.Globalization;
using System.Threading;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using KeyBoxer.Models;
using KeyBoxer.Services;
using KeyBoxer.Views;

namespace KeyBoxer;

public partial class App : System.Windows.Application
{
    private const string SingleInstanceMutexName = @"Local\KeyBoxer.SingleInstance";
    private const string ActivateExistingEventName = @"Local\KeyBoxer.ActivateExisting";

    private Mutex? _singleInstanceMutex;
    private bool _ownsMutex;
    private EventWaitHandle? _activateExistingEvent;
    private RegisteredWaitHandle? _activateExistingWaitHandle;
    private SettingsStore _settingsStore = null!;
    private AutoStartService _autoStartService = null!;
    private AppUpdateCoordinator? _updateCoordinator;
    private AppSettings _settings = null!;
    private OverlayWindow? _overlayWindow;
    private SettingsWindow? _settingsWindow;
    private UpdateWindow? _updateWindow;
    private TrayManager? _trayManager;
    private bool _isShuttingDown;

    protected override void OnStartup(StartupEventArgs args)
    {
        RenderOptions.ProcessRenderMode = RenderMode.SoftwareOnly;
        base.OnStartup(args);

        if (UpdateApplier.TryParseApplyArgs(args.Args, out var applyOptions) && applyOptions is not null)
        {
            ShutdownMode = ShutdownMode.OnExplicitShutdown;
            var applied = UpdateApplier.ApplyStagedUpdateAndRelaunch(applyOptions);
            Shutdown(applied ? 0 : 1);
            return;
        }

        var isPostUpdateLaunch = UpdateApplier.TryParsePostUpdateArgs(args.Args, out var postUpdateOptions);
        var isAutoStartLaunch = AutoStartService.IsAutoStartLaunch(args.Args);
        if (!AcquireSingleInstanceMutex(waitForPreviousInstance: isPostUpdateLaunch))
        {
            if (!isAutoStartLaunch)
            {
                SignalExistingInstance();
            }

            Shutdown(0);
            return;
        }

        RegisterSingleInstanceActivationListener();

        _settingsStore = new SettingsStore();
        _autoStartService = new AutoStartService();
        _settings = _settingsStore.Load();
        _settings.AutoStartEnabled = _autoStartService.IsEnabled();
        if (_settings.AutoStartEnabled)
        {
            _autoStartService.EnsureStartupArgumentIfPointingToCurrentProcess();
        }

        _updateCoordinator = new AppUpdateCoordinator
        {
            GetSkippedVersionTag = () => _settings.SkippedUpdateVersion
        };
        _updateCoordinator.StatusChanged += (_, result) =>
            Dispatcher.BeginInvoke(() => HandleUpdateStatusChanged(result));
        _updateCoordinator.AutomaticUpdateDiscovered += (_, result) =>
            Dispatcher.BeginInvoke(() => HandleAutomaticUpdateDiscovered(result));

        _overlayWindow = new OverlayWindow(_settings);
        _overlayWindow.OpenSettingsRequested += (_, _) => OpenSettingsWindow();
        _overlayWindow.SelectStickerModeRequested += (_, mode) => SelectStickerMode(mode);
        _overlayWindow.SelectNumberModeRequested += (_, mode) => SelectNumberMode(mode);
        _overlayWindow.ToggleChartModeRequested += (_, _) => ToggleChartMode();
        _overlayWindow.ToggleClickThroughRequested += (_, _) => ToggleClickThroughLocked();
        _overlayWindow.ToggleAutoHideAtEdgeRequested += (_, _) => ToggleAutoHideAtEdge();
        _overlayWindow.ToggleFollowTypingCaretRequested += (_, _) => ToggleFollowTypingCaret();
        _overlayWindow.ResetPositionRequested += (_, _) => ResetOverlayPosition();
        _overlayWindow.ToggleAutoStartRequested += (_, _) => SetAutoStartEnabled(!_settings.AutoStartEnabled);
        _overlayWindow.CheckForUpdatesRequested += (_, _) => HandleManualUpdateCheckRequested(fromSettingsWindow: false);
        _overlayWindow.ExitRequested += (_, _) => Shutdown();
        _overlayWindow.PositionCommitted += (_, point) => CommitWindowPosition(point);
        _overlayWindow.Closed += (_, _) =>
        {
            if (!_isShuttingDown)
            {
                Shutdown();
            }
        };

        _trayManager = new TrayManager();
        _trayManager.OpenSettingsRequested += (_, _) => OpenSettingsWindow();
        _trayManager.SelectStickerModeRequested += (_, mode) => SelectStickerMode(mode);
        _trayManager.SelectNumberModeRequested += (_, mode) => SelectNumberMode(mode);
        _trayManager.ToggleChartModeRequested += (_, _) => ToggleChartMode();
        _trayManager.ToggleClickThroughRequested += (_, _) => ToggleClickThroughLocked();
        _trayManager.ToggleAutoHideAtEdgeRequested += (_, _) => ToggleAutoHideAtEdge();
        _trayManager.ToggleFollowTypingCaretRequested += (_, _) => ToggleFollowTypingCaret();
        _trayManager.ResetPositionRequested += (_, _) => ResetOverlayPosition();
        _trayManager.ToggleAutoStartRequested += (_, _) => SetAutoStartEnabled(!_settings.AutoStartEnabled);
        _trayManager.CheckForUpdatesRequested += (_, _) => HandleManualUpdateCheckRequested(fromSettingsWindow: false);
        _trayManager.BalloonUpdateClicked += (_, _) => OpenUpdateWindowIfAvailable();
        _trayManager.ExitRequested += (_, _) => Shutdown();
        _trayManager.UpdateState(_settings);

        _overlayWindow.Show();

        _ = Task.Run(() => UpdateApplier.CleanupAfterUpdateAsync(postUpdateOptions));
        if (isPostUpdateLaunch)
        {
            var strings = LocalizationService.GetStrings(_settings.Language);
            var versionTag = postUpdateOptions?.UpdatedVersionTag ?? _updateCoordinator.CurrentVersion.TagString;
            _trayManager.ShowBalloonNotification(
                strings.TrayUpdateAppliedTitle,
                string.Format(CultureInfo.CurrentUICulture, strings.TrayUpdateAppliedBodyFormat, versionTag));
        }
        else if (!isAutoStartLaunch)
        {
            var strings = LocalizationService.GetStrings(_settings.Language);
            var body = _settings.FollowTypingCaret
                ? strings.TrayStartedCompanionBody
                : strings.TrayStartedOverlayBody;
            _trayManager.ShowBalloonNotification(
                strings.TrayStartedTitle,
                body,
                clickAction: TrayBalloonClickAction.OpenSettings);
        }

        _updateCoordinator.ConfigureAutoCheck(_settings.AutoCheckUpdates);
    }

    protected override void OnExit(ExitEventArgs args)
    {
        _isShuttingDown = true;

        if (_updateWindow is not null)
        {
            _updateWindow.Close();
            _updateWindow = null;
        }

        if (_settingsWindow is not null)
        {
            _settingsWindow.Close();
            _settingsWindow = null;
        }

        if (_overlayWindow is not null)
        {
            _overlayWindow.Close();
            _overlayWindow = null;
        }

        _trayManager?.Dispose();
        _trayManager = null;

        _updateCoordinator?.Dispose();
        _updateCoordinator = null;

        if (_activateExistingWaitHandle is not null)
        {
            _activateExistingWaitHandle.Unregister(waitObject: null);
            _activateExistingWaitHandle = null;
        }

        if (_activateExistingEvent is not null)
        {
            _activateExistingEvent.Dispose();
            _activateExistingEvent = null;
        }

        if (_singleInstanceMutex is not null)
        {
            if (_ownsMutex)
            {
                try
                {
                    _singleInstanceMutex.ReleaseMutex();
                }
                catch (ApplicationException)
                {
                }
            }

            _singleInstanceMutex.Dispose();
            _singleInstanceMutex = null;
        }

        base.OnExit(args);
    }

    private bool AcquireSingleInstanceMutex(bool waitForPreviousInstance)
    {
        var maxAttempts = waitForPreviousInstance ? 25 : 1;
        for (var attempt = 0; attempt < maxAttempts; attempt++)
        {
            var mutex = new Mutex(initiallyOwned: true, SingleInstanceMutexName, out var createdNew);
            if (createdNew)
            {
                _singleInstanceMutex = mutex;
                _ownsMutex = true;
                return true;
            }

            mutex.Dispose();
            if (attempt < maxAttempts - 1)
            {
                Thread.Sleep(150);
            }
        }

        return false;
    }

    private void RegisterSingleInstanceActivationListener()
    {
        try
        {
            _activateExistingEvent = new EventWaitHandle(
                initialState: false,
                EventResetMode.AutoReset,
                ActivateExistingEventName);
            _activateExistingWaitHandle = ThreadPool.RegisterWaitForSingleObject(
                _activateExistingEvent,
                (_, timedOut) =>
                {
                    if (!timedOut && !_isShuttingDown)
                    {
                        Dispatcher.BeginInvoke(() => OpenSettingsWindow(bringToFront: true));
                    }
                },
                state: null,
                millisecondsTimeOutInterval: Timeout.Infinite,
                executeOnlyOnce: false);
        }
        catch
        {
        }
    }

    private static void SignalExistingInstance()
    {
        try
        {
            if (EventWaitHandle.TryOpenExisting(ActivateExistingEventName, out var existingEvent))
            {
                using (existingEvent)
                {
                    existingEvent.Set();
                }
            }
        }
        catch
        {
        }
    }

    private void OpenSettingsWindow(bool bringToFront = false)
    {
        if (_settingsWindow is not null)
        {
            if (_settingsWindow.WindowState == WindowState.Minimized)
            {
                _settingsWindow.WindowState = WindowState.Normal;
            }

            if (bringToFront)
            {
                PulseWindowToForeground(_settingsWindow);
            }
            else
            {
                _settingsWindow.Activate();
            }

            return;
        }

        _settingsWindow = new SettingsWindow(_settings, _updateCoordinator?.LatestResult);
        _settingsWindow.SettingsChanged += (_, payload) => ApplyAndOptionallyPersistSettings(payload.Settings, payload.Persist);
        _settingsWindow.AutoStartToggled += (_, desiredEnabled) => SetAutoStartEnabled(desiredEnabled);
        _settingsWindow.ResetPositionRequested += (_, _) => ResetOverlayPosition();
        _settingsWindow.CheckForUpdatesRequested += (_, _) => HandleManualUpdateCheckRequested(fromSettingsWindow: true);
        _settingsWindow.Closed += (_, _) =>
        {
            _settingsStore.Save(_settings);
            _settingsWindow = null;
            _overlayWindow?.SetSettingsPreviewActive(false);
            TrimInactiveStickerCaches();
        };

        _overlayWindow?.SetSettingsPreviewActive(true);
        _settingsWindow.Show();
        if (bringToFront)
        {
            PulseWindowToForeground(_settingsWindow);
        }
        else
        {
            _settingsWindow.Activate();
        }
    }

    private static void PulseWindowToForeground(Window window)
    {
        var previousTopmost = window.Topmost;
        window.Topmost = true;
        window.Activate();
        window.Topmost = previousTopmost;
        window.Focus();
    }

    private void TrimInactiveStickerCaches()
    {
        if (_settings.StickerMode != OverlayStickerMode.MoodEmoji)
        {
            AnimatedEmojiRepository.ReleaseAll();
        }

        if (_settings.StickerMode != OverlayStickerMode.Flame)
        {
            AnimatedFlameRepository.ReleaseAll();
        }

        if (_settings.StickerMode != OverlayStickerMode.MilkFrog)
        {
            AnimatedMilkFrogRepository.ReleaseAll();
        }
    }

    private void ApplyAndOptionallyPersistSettings(AppSettings updatedSettings, bool persist)
    {
        updatedSettings.WindowLeft = _settings.WindowLeft;
        updatedSettings.WindowTop = _settings.WindowTop;
        updatedSettings.AutoStartEnabled = _settings.AutoStartEnabled;
        updatedSettings.SkippedUpdateVersion = _settings.SkippedUpdateVersion;
        updatedSettings.Normalize();

        _settings = updatedSettings;
        _overlayWindow?.ApplySettings(_settings);
        _trayManager?.UpdateState(_settings);
        _updateCoordinator?.ConfigureAutoCheck(_settings.AutoCheckUpdates);
        if (_updateWindow is not null && _updateCoordinator is not null)
        {
            _updateWindow.RefreshState(_updateCoordinator.LatestResult, _settings.Language);
        }

        if (persist)
        {
            _settingsStore.Save(_settings);
        }
    }

    private void HandleUpdateStatusChanged(UpdateCheckResult result)
    {
        var availableTag = result.IsUpdateAvailable ? result.LatestRelease?.TagName : null;
        _trayManager?.SetAvailableUpdate(availableTag);
        _overlayWindow?.SetAvailableUpdate(availableTag);
        _settingsWindow?.SyncUpdateStatus(result);
    }

    private void HandleAutomaticUpdateDiscovered(UpdateCheckResult result)
    {
        if (_isShuttingDown || !result.IsUpdateAvailable || result.LatestRelease is null)
        {
            return;
        }

        var strings = LocalizationService.GetStrings(_settings.Language);
        _trayManager?.ShowBalloonNotification(
            strings.TrayUpdateAvailableTitle,
            string.Format(
                CultureInfo.CurrentUICulture,
                strings.TrayUpdateAvailableBodyFormat,
                result.LatestRelease.TagName,
                result.CurrentVersion.TagString),
            clickAction: TrayBalloonClickAction.OpenUpdate);
    }

    private async void HandleManualUpdateCheckRequested(bool fromSettingsWindow)
    {
        if (_updateCoordinator is null)
        {
            return;
        }

        if (_updateCoordinator.LatestResult.IsUpdateAvailable)
        {
            OpenUpdateWindow(_updateCoordinator.LatestResult);
            return;
        }

        try
        {
            var result = await _updateCoordinator.CheckForUpdatesAsync(isManual: true);
            if (_isShuttingDown)
            {
                return;
            }

            if (result.IsUpdateAvailable)
            {
                OpenUpdateWindow(result);
                return;
            }

            if (!fromSettingsWindow)
            {
                var strings = LocalizationService.GetStrings(_settings.Language);
                if (result.Status == UpdateCheckStatus.UpToDate)
                {
                    _trayManager?.ShowBalloonNotification(
                        strings.TrayUpToDateTitle,
                        string.Format(CultureInfo.CurrentUICulture, strings.TrayUpToDateBodyFormat, result.CurrentVersion.TagString));
                }
                else if (result.Status == UpdateCheckStatus.Failed)
                {
                    _trayManager?.ShowBalloonNotification(
                        strings.TrayUpdateCheckFailedTitle,
                        string.IsNullOrWhiteSpace(result.ErrorMessage) ? strings.UpdateStatusFailed : result.ErrorMessage,
                        icon: System.Windows.Forms.ToolTipIcon.Warning);
                }
            }
        }
        catch
        {
        }
    }

    private void OpenUpdateWindowIfAvailable()
    {
        if (_updateCoordinator?.LatestResult is { IsUpdateAvailable: true } result)
        {
            OpenUpdateWindow(result);
        }
    }

    private void OpenUpdateWindow(UpdateCheckResult result)
    {
        if (_updateCoordinator is null || !result.IsUpdateAvailable)
        {
            return;
        }

        if (_updateWindow is not null)
        {
            _updateWindow.RefreshState(result, _settings.Language);
            if (_updateWindow.WindowState == WindowState.Minimized)
            {
                _updateWindow.WindowState = WindowState.Normal;
            }

            _updateWindow.Activate();
            return;
        }

        _updateWindow = new UpdateWindow(_updateCoordinator, result, _settings.Language);
        _updateWindow.SkipVersionRequested += (_, tag) =>
        {
            _settings.SkippedUpdateVersion = tag;
            _settingsStore.Save(_settings);
        };
        _updateWindow.RestartForUpdateRequested += (_, _) => Shutdown(0);
        _updateWindow.Closed += (_, _) => _updateWindow = null;
        _updateWindow.Show();
        _updateWindow.Activate();
    }

    private void SelectStickerMode(OverlayStickerMode mode)
    {
        _settings.StickerMode = mode;
        _settings.Normalize();
        _overlayWindow?.ApplySettings(_settings);
        _trayManager?.UpdateState(_settings);
        _settingsWindow?.SyncExternalSettings(_settings);
        _settingsStore.Save(_settings);
    }

    private void SelectNumberMode(OverlayNumberMode mode)
    {
        _settings.NumberMode = mode;
        _settings.Normalize();
        _overlayWindow?.ApplySettings(_settings);
        _trayManager?.UpdateState(_settings);
        _settingsWindow?.SyncExternalSettings(_settings);
        _settingsStore.Save(_settings);
    }

    private void ToggleChartMode()
    {
        _settings.ChartMode = _settings.ChartMode == OverlayChartMode.Sparkline3h
            ? OverlayChartMode.None
            : OverlayChartMode.Sparkline3h;
        _settings.Normalize();
        _overlayWindow?.ApplySettings(_settings);
        _trayManager?.UpdateState(_settings);
        _settingsWindow?.SyncExternalSettings(_settings);
        _settingsStore.Save(_settings);
    }

    private void ToggleClickThroughLocked()
    {
        _settings.IsClickThroughLocked = !_settings.IsClickThroughLocked;
        _overlayWindow?.ApplySettings(_settings);
        _trayManager?.UpdateState(_settings);
        _settingsWindow?.SyncExternalSettings(_settings);
        _settingsStore.Save(_settings);
    }

    private void ToggleAutoHideAtEdge()
    {
        _settings.AutoHideAtScreenEdge = !_settings.AutoHideAtScreenEdge;
        _overlayWindow?.ApplySettings(_settings);
        _trayManager?.UpdateState(_settings);
        _settingsWindow?.SyncExternalSettings(_settings);
        _settingsStore.Save(_settings);
    }

    private void ToggleFollowTypingCaret()
    {
        _settings.FollowTypingCaret = !_settings.FollowTypingCaret;
        _overlayWindow?.ApplySettings(_settings);
        _trayManager?.UpdateState(_settings);
        _settingsWindow?.SyncExternalSettings(_settings);
        _settingsStore.Save(_settings);
    }

    private void ResetOverlayPosition()
    {
        _overlayWindow?.ResetToDefaultPosition();
    }

    private void CommitWindowPosition(WindowPoint point)
    {
        _settings.WindowLeft = point.Left;
        _settings.WindowTop = point.Top;
        _settingsStore.Save(_settings);
    }

    private void SetAutoStartEnabled(bool desiredEnabled)
    {
        var succeeded = _autoStartService.TrySetEnabled(desiredEnabled);
        _settings.AutoStartEnabled = succeeded ? desiredEnabled : _autoStartService.IsEnabled();
        _overlayWindow?.ApplySettings(_settings);
        _trayManager?.UpdateState(_settings);
        _settingsWindow?.SyncExternalSettings(_settings);
        _settingsStore.Save(_settings);
    }
}
