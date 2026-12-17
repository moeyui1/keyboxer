using System.Drawing;
using System.Globalization;
using System.Windows.Forms;
using KeyBoxer.Models;

namespace KeyBoxer.Services;

public enum TrayBalloonClickAction
{
    None = 0,
    OpenUpdate = 1,
    OpenSettings = 2
}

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
    private readonly ToolStripMenuItem _stickerMilkFrogItem;
    private readonly ToolStripMenuItem _apmMeterMenu;
    private readonly ToolStripMenuItem _numberNoneItem;
    private readonly ToolStripMenuItem _numberDigitsItem;
    private readonly ToolStripMenuItem _numberBarItem;
    private readonly ToolStripMenuItem _numberBothItem;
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
    private TrayBalloonClickAction _balloonClickAction;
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
        _stickerMilkFrogItem = new ToolStripMenuItem();
        _stickerMilkFrogItem.Click += (_, _) => SelectStickerModeRequested?.Invoke(this, OverlayStickerMode.MilkFrog);
        _stickerMenu.DropDownItems.Add(_stickerNoneItem);
        _stickerMenu.DropDownItems.Add(_stickerEmojiItem);
        _stickerMenu.DropDownItems.Add(_stickerFlameItem);
        _stickerMenu.DropDownItems.Add(_stickerMilkFrogItem);

        _apmMeterMenu = new ToolStripMenuItem();
        _numberNoneItem = new ToolStripMenuItem();
        _numberNoneItem.Click += (_, _) => SelectNumberModeRequested?.Invoke(this, OverlayNumberMode.None);
        _numberDigitsItem = new ToolStripMenuItem();
        _numberDigitsItem.Click += (_, _) => SelectNumberModeRequested?.Invoke(this, OverlayNumberMode.Number);
        _numberBarItem = new ToolStripMenuItem();
        _numberBarItem.Click += (_, _) => SelectNumberModeRequested?.Invoke(this, OverlayNumberMode.ProgressBar);
        _numberBothItem = new ToolStripMenuItem();
        _numberBothItem.Click += (_, _) => SelectNumberModeRequested?.Invoke(this, OverlayNumberMode.NumberAndBar);
        _apmMeterMenu.DropDownItems.Add(_numberNoneItem);
        _apmMeterMenu.DropDownItems.Add(_numberDigitsItem);
        _apmMeterMenu.DropDownItems.Add(_numberBarItem);
        _apmMeterMenu.DropDownItems.Add(_numberBothItem);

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
        _contextMenu.Items.Add(_apmMeterMenu);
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
            if (_balloonClickAction == TrayBalloonClickAction.OpenUpdate)
            {
                BalloonUpdateClicked?.Invoke(this, EventArgs.Empty);
            }
            else if (_balloonClickAction == TrayBalloonClickAction.OpenSettings)
            {
                OpenSettingsRequested?.Invoke(this, EventArgs.Empty);
            }
        };
        ApplyLocalization(LocalizationService.GetStrings(AppLanguage.Auto));
    }

    public event EventHandler? OpenSettingsRequested;
    public event EventHandler<OverlayStickerMode>? SelectStickerModeRequested;
    public event EventHandler<OverlayNumberMode>? SelectNumberModeRequested;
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
        _stickerMilkFrogItem.Checked = settings.StickerMode == OverlayStickerMode.MilkFrog;
        _numberNoneItem.Checked = settings.NumberMode == OverlayNumberMode.None;
        _numberDigitsItem.Checked = settings.NumberMode == OverlayNumberMode.Number;
        _numberBarItem.Checked = settings.NumberMode == OverlayNumberMode.ProgressBar;
        _numberBothItem.Checked = settings.NumberMode == OverlayNumberMode.NumberAndBar;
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

    public void ShowBalloonNotification(
        string title,
        string body,
        TrayBalloonClickAction clickAction = TrayBalloonClickAction.None,
        ToolTipIcon icon = ToolTipIcon.Info)
    {
        if (_isDisposed)
        {
            return;
        }

        _balloonClickAction = clickAction;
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
        _stickerMilkFrogItem.Text = strings.MenuMilkFrog;
        _apmMeterMenu.Text = strings.MenuApmMeter;
        _numberNoneItem.Text = strings.MenuOff;
        _numberDigitsItem.Text = strings.MenuNumberOnly;
        _numberBarItem.Text = strings.MenuProgressBar;
        _numberBothItem.Text = strings.MenuNumberAndBar;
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
