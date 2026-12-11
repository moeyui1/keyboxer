using System.Threading;
using System.Windows;
using KeyBoxer.Models;
using KeyBoxer.Services;
using KeyBoxer.Views;

namespace KeyBoxer;

public partial class App : System.Windows.Application
{
    private const string SingleInstanceMutexName = @"Local\KeyBoxer.SingleInstance";

    private Mutex? _singleInstanceMutex;
    private bool _ownsMutex;
    private SettingsStore _settingsStore = null!;
    private AutoStartService _autoStartService = null!;
    private AppSettings _settings = null!;
    private OverlayWindow? _overlayWindow;
    private SettingsWindow? _settingsWindow;
    private TrayManager? _trayManager;
    private bool _isShuttingDown;

    protected override void OnStartup(StartupEventArgs args)
    {
        base.OnStartup(args);

        _singleInstanceMutex = new Mutex(initiallyOwned: true, SingleInstanceMutexName, out var createdNew);
        _ownsMutex = createdNew;
        if (!createdNew)
        {
            _singleInstanceMutex.Dispose();
            _singleInstanceMutex = null;
            Shutdown(0);
            return;
        }

        _settingsStore = new SettingsStore();
        _autoStartService = new AutoStartService();
        _settings = _settingsStore.Load();
        _settings.AutoStartEnabled = _autoStartService.IsEnabled();

        _overlayWindow = new OverlayWindow(_settings);
        _overlayWindow.OpenSettingsRequested += (_, _) => OpenSettingsWindow();
        _overlayWindow.ToggleDisplayModeRequested += (_, _) => ToggleDisplayMode();
        _overlayWindow.ToggleMoodEmojiRequested += (_, _) => ToggleMoodEmoji();
        _overlayWindow.ToggleClickThroughRequested += (_, _) => ToggleClickThroughLocked();
        _overlayWindow.ResetPositionRequested += (_, _) => ResetOverlayPosition();
        _overlayWindow.ToggleAutoStartRequested += (_, _) => SetAutoStartEnabled(!_settings.AutoStartEnabled);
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
        _trayManager.ToggleDisplayModeRequested += (_, _) => ToggleDisplayMode();
        _trayManager.ToggleMoodEmojiRequested += (_, _) => ToggleMoodEmoji();
        _trayManager.ToggleClickThroughRequested += (_, _) => ToggleClickThroughLocked();
        _trayManager.ResetPositionRequested += (_, _) => ResetOverlayPosition();
        _trayManager.ToggleAutoStartRequested += (_, _) => SetAutoStartEnabled(!_settings.AutoStartEnabled);
        _trayManager.ExitRequested += (_, _) => Shutdown();
        _trayManager.UpdateState(
            _settings.IsClickThroughLocked,
            _settings.AutoStartEnabled,
            _settings.DisplayMode == OverlayDisplayMode.Standard,
            _settings.ShowMoodEmoji);

        _overlayWindow.Show();
    }

    protected override void OnExit(ExitEventArgs args)
    {
        _isShuttingDown = true;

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

    private void OpenSettingsWindow()
    {
        if (_settingsWindow is not null)
        {
            if (_settingsWindow.WindowState == WindowState.Minimized)
            {
                _settingsWindow.WindowState = WindowState.Normal;
            }

            _settingsWindow.Activate();
            return;
        }

        _settingsWindow = new SettingsWindow(_settings);
        _settingsWindow.SettingsChanged += (_, payload) => ApplyAndOptionallyPersistSettings(payload.Settings, payload.Persist);
        _settingsWindow.AutoStartToggled += (_, desiredEnabled) => SetAutoStartEnabled(desiredEnabled);
        _settingsWindow.ResetPositionRequested += (_, _) => ResetOverlayPosition();
        _settingsWindow.Closed += (_, _) =>
        {
            _settingsStore.Save(_settings);
            _settingsWindow = null;
        };

        _settingsWindow.Show();
        _settingsWindow.Activate();
    }

    private void ApplyAndOptionallyPersistSettings(AppSettings updatedSettings, bool persist)
    {
        updatedSettings.WindowLeft = _settings.WindowLeft;
        updatedSettings.WindowTop = _settings.WindowTop;
        updatedSettings.AutoStartEnabled = _settings.AutoStartEnabled;
        updatedSettings.Normalize();

        _settings = updatedSettings;
        _overlayWindow?.ApplySettings(_settings);
        _trayManager?.UpdateState(
            _settings.IsClickThroughLocked,
            _settings.AutoStartEnabled,
            _settings.DisplayMode == OverlayDisplayMode.Standard,
            _settings.ShowMoodEmoji);

        if (persist)
        {
            _settingsStore.Save(_settings);
        }
    }

    private void ToggleDisplayMode()
    {
        _settings.DisplayMode = _settings.DisplayMode == OverlayDisplayMode.Standard
            ? OverlayDisplayMode.Minimal
            : OverlayDisplayMode.Standard;
        _overlayWindow?.ApplySettings(_settings);
        _trayManager?.UpdateState(
            _settings.IsClickThroughLocked,
            _settings.AutoStartEnabled,
            _settings.DisplayMode == OverlayDisplayMode.Standard,
            _settings.ShowMoodEmoji);
        _settingsWindow?.SyncExternalSettings(_settings);
        _settingsStore.Save(_settings);
    }

    private void ToggleMoodEmoji()
    {
        _settings.ShowMoodEmoji = !_settings.ShowMoodEmoji;
        _overlayWindow?.ApplySettings(_settings);
        _trayManager?.UpdateState(
            _settings.IsClickThroughLocked,
            _settings.AutoStartEnabled,
            _settings.DisplayMode == OverlayDisplayMode.Standard,
            _settings.ShowMoodEmoji);
        _settingsWindow?.SyncExternalSettings(_settings);
        _settingsStore.Save(_settings);
    }

    private void ToggleClickThroughLocked()
    {
        _settings.IsClickThroughLocked = !_settings.IsClickThroughLocked;
        _overlayWindow?.ApplySettings(_settings);
        _trayManager?.UpdateState(
            _settings.IsClickThroughLocked,
            _settings.AutoStartEnabled,
            _settings.DisplayMode == OverlayDisplayMode.Standard,
            _settings.ShowMoodEmoji);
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
        _trayManager?.UpdateState(
            _settings.IsClickThroughLocked,
            _settings.AutoStartEnabled,
            _settings.DisplayMode == OverlayDisplayMode.Standard,
            _settings.ShowMoodEmoji);
        _settingsWindow?.SyncExternalSettings(_settings);
        _settingsStore.Save(_settings);
    }
}
