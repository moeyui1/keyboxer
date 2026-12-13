using System.Drawing;
using System.Globalization;
using System.Windows.Forms;
using KeyBoxer.Models;

namespace KeyBoxer.Services;

public sealed class TrayManager : IDisposable
{
    private readonly NotifyIcon _notifyIcon;
    private readonly ContextMenuStrip _contextMenu;
    private readonly Icon _trayIcon;
    private readonly ToolStripMenuItem _openSettingsItem;
    private readonly ToolStripMenuItem _stickerMenu;
    private readonly ToolStripMenuItem _stickerNoneItem;
    private readonly ToolStripMenuItem _stickerEmojiItem;
    private readonly ToolStripMenuItem _stickerFlameItem;
    private readonly ToolStripMenuItem _showApmNumberItem;
    private readonly ToolStripMenuItem _chartSparklineItem;
    private readonly ToolStripMenuItem _lockMenuItem;
    private readonly ToolStripMenuItem _autoHideAtEdgeItem;
    private readonly ToolStripMenuItem _followCaretItem;
    private readonly ToolStripMenuItem _resetPositionItem;
    private readonly ToolStripMenuItem _autoStartMenuItem;
    private readonly ToolStripMenuItem _checkUpdatesItem;
    private readonly ToolStripMenuItem _exitItem;
    private AppLanguage _currentLanguage = AppLanguage.Auto;
    private string? _availableUpdateTag;
    private bool _balloonOpensUpdate;
    private bool _isDisposed;

    public TrayManager()
    {
        _trayIcon = TrayIconFactory.CreateTrayIcon();
        _contextMenu = new ContextMenuStrip();

        _openSettingsItem = new ToolStripMenuItem();
        _openSettingsItem.Font = new Font(_openSettingsItem.Font, System.Drawing.FontStyle.Bold);
        _openSettingsItem.Click += (_, _) => OpenSettingsRequested?.Invoke(this, EventArgs.Empty);

        _stickerMenu = new ToolStripMenuItem();
        _stickerNoneItem = new ToolStripMenuItem();
        _stickerNoneItem.Click += (_, _) => SelectStickerModeRequested?.Invoke(this, OverlayStickerMode.None);
        _stickerEmojiItem = new ToolStripMenuItem();
        _stickerEmojiItem.Click += (_, _) => SelectStickerModeRequested?.Invoke(this, OverlayStickerMode.MoodEmoji);
        _stickerFlameItem = new ToolStripMenuItem();
        _stickerFlameItem.Click += (_, _) => SelectStickerModeRequested?.Invoke(this, OverlayStickerMode.Flame);
        _stickerMenu.DropDownItems.Add(_stickerNoneItem);
        _stickerMenu.DropDownItems.Add(_stickerEmojiItem);
        _stickerMenu.DropDownItems.Add(_stickerFlameItem);

        _showApmNumberItem = new ToolStripMenuItem();
        _showApmNumberItem.Click += (_, _) => ToggleApmNumberRequested?.Invoke(this, EventArgs.Empty);

        _chartSparklineItem = new ToolStripMenuItem();
        _chartSparklineItem.Click += (_, _) => ToggleChartModeRequested?.Invoke(this, EventArgs.Empty);

        _lockMenuItem = new ToolStripMenuItem();
        _lockMenuItem.Click += (_, _) => ToggleClickThroughRequested?.Invoke(this, EventArgs.Empty);

        _autoHideAtEdgeItem = new ToolStripMenuItem();
        _autoHideAtEdgeItem.Click += (_, _) => ToggleAutoHideAtEdgeRequested?.Invoke(this, EventArgs.Empty);

        _followCaretItem = new ToolStripMenuItem();
        _followCaretItem.Click += (_, _) => ToggleFollowTypingCaretRequested?.Invoke(this, EventArgs.Empty);

        _resetPositionItem = new ToolStripMenuItem();
        _resetPositionItem.Click += (_, _) => ResetPositionRequested?.Invoke(this, EventArgs.Empty);

        _autoStartMenuItem = new ToolStripMenuItem();
        _autoStartMenuItem.Click += (_, _) => ToggleAutoStartRequested?.Invoke(this, EventArgs.Empty);

        _checkUpdatesItem = new ToolStripMenuItem();
        _checkUpdatesItem.Click += (_, _) => CheckForUpdatesRequested?.Invoke(this, EventArgs.Empty);

        _exitItem = new ToolStripMenuItem();
        _exitItem.Click += (_, _) => ExitRequested?.Invoke(this, EventArgs.Empty);

        _contextMenu.Items.Add(_openSettingsItem);
        _contextMenu.Items.Add(new ToolStripSeparator());
        _contextMenu.Items.Add(_stickerMenu);
        _contextMenu.Items.Add(_showApmNumberItem);
        _contextMenu.Items.Add(_chartSparklineItem);
        _contextMenu.Items.Add(new ToolStripSeparator());
        _contextMenu.Items.Add(_lockMenuItem);
        _contextMenu.Items.Add(_autoHideAtEdgeItem);
        _contextMenu.Items.Add(_followCaretItem);
        _contextMenu.Items.Add(_resetPositionItem);
        _contextMenu.Items.Add(_autoStartMenuItem);
        _contextMenu.Items.Add(_checkUpdatesItem);
        _contextMenu.Items.Add(new ToolStripSeparator());
        _contextMenu.Items.Add(_exitItem);

        _notifyIcon = new NotifyIcon
        {
            Icon = _trayIcon,
            ContextMenuStrip = _contextMenu,
            Visible = true
        };

        _notifyIcon.DoubleClick += (_, _) => OpenSettingsRequested?.Invoke(this, EventArgs.Empty);
        _notifyIcon.BalloonTipClicked += (_, _) =>
        {
            if (_balloonOpensUpdate)
            {
                BalloonUpdateClicked?.Invoke(this, EventArgs.Empty);
            }
        };
        ApplyLocalization(LocalizationService.GetStrings(AppLanguage.Auto));
    }

    public event EventHandler? OpenSettingsRequested;
    public event EventHandler<OverlayStickerMode>? SelectStickerModeRequested;
    public event EventHandler? ToggleApmNumberRequested;
    public event EventHandler? ToggleChartModeRequested;
    public event EventHandler? ToggleClickThroughRequested;
    public event EventHandler? ToggleAutoHideAtEdgeRequested;
    public event EventHandler? ToggleFollowTypingCaretRequested;
    public event EventHandler? ResetPositionRequested;
    public event EventHandler? ToggleAutoStartRequested;
    public event EventHandler? CheckForUpdatesRequested;
    public event EventHandler? BalloonUpdateClicked;
    public event EventHandler? ExitRequested;

    public void UpdateState(AppSettings settings)
    {
        if (_isDisposed)
        {
            return;
        }

        _currentLanguage = settings.Language;
        ApplyLocalization(LocalizationService.GetStrings(settings.Language));

        _stickerNoneItem.Checked = settings.StickerMode == OverlayStickerMode.None;
        _stickerEmojiItem.Checked = settings.StickerMode == OverlayStickerMode.MoodEmoji;
        _stickerFlameItem.Checked = settings.StickerMode == OverlayStickerMode.Flame;
        _showApmNumberItem.Checked = settings.ShowApmNumber;
        _chartSparklineItem.Checked = settings.ChartMode == OverlayChartMode.Sparkline3h;
        _lockMenuItem.Checked = settings.IsClickThroughLocked;
        _autoHideAtEdgeItem.Checked = settings.AutoHideAtScreenEdge;
        _followCaretItem.Checked = settings.FollowTypingCaret;
        _autoStartMenuItem.Checked = settings.AutoStartEnabled;
    }

    public void SetAvailableUpdate(string? versionTag)
    {
        if (_isDisposed)
        {
            return;
        }

        _availableUpdateTag = string.IsNullOrWhiteSpace(versionTag) ? null : versionTag;
        ApplyUpdateMenuLabel(LocalizationService.GetStrings(_currentLanguage));
    }

    public void ShowBalloonNotification(string title, string body, bool openUpdateOnClick = false, ToolTipIcon icon = ToolTipIcon.Info)
    {
        if (_isDisposed)
        {
            return;
        }

        _balloonOpensUpdate = openUpdateOnClick;
        _notifyIcon.BalloonTipTitle = title;
        _notifyIcon.BalloonTipText = body;
        _notifyIcon.BalloonTipIcon = icon;
        _notifyIcon.ShowBalloonTip(5000);
    }

    private void ApplyLocalization(LocalizedStrings strings)
    {
        _notifyIcon.Text = strings.TrayTooltip;
        _openSettingsItem.Text = strings.MenuOpenSettings;
        _stickerMenu.Text = strings.MenuSticker;
        _stickerNoneItem.Text = strings.MenuOff;
        _stickerEmojiItem.Text = strings.MenuMoodEmoji;
        _stickerFlameItem.Text = strings.MenuDynamicFlame;
        _showApmNumberItem.Text = strings.MenuShowApmNumber;
        _chartSparklineItem.Text = strings.MenuChartSparkline;
        _lockMenuItem.Text = strings.MenuLockClickThrough;
        _autoHideAtEdgeItem.Text = strings.MenuAutoHideAtEdge;
        _followCaretItem.Text = strings.MenuFollowTypingCaret;
        _resetPositionItem.Text = strings.MenuResetPosition;
        _autoStartMenuItem.Text = strings.MenuAutoStart;
        ApplyUpdateMenuLabel(strings);
        _exitItem.Text = strings.MenuExit;
    }

    private void ApplyUpdateMenuLabel(LocalizedStrings strings)
    {
        _checkUpdatesItem.Text = string.IsNullOrWhiteSpace(_availableUpdateTag)
            ? strings.MenuCheckForUpdates
            : string.Format(CultureInfo.CurrentUICulture, strings.MenuUpdateAvailableFormat, _availableUpdateTag);
    }

    public void Dispose()
    {
        if (_isDisposed)
        {
            return;
        }

        _isDisposed = true;
        _notifyIcon.Visible = false;
        _notifyIcon.Dispose();
        _contextMenu.Dispose();
        _trayIcon.Dispose();
    }
}
