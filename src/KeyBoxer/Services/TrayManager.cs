using System.Drawing;
using System.Windows.Forms;
using KeyBoxer.Models;

namespace KeyBoxer.Services;

public sealed class TrayManager : IDisposable
{
    private readonly NotifyIcon _notifyIcon;
    private readonly ContextMenuStrip _contextMenu;
    private readonly Icon _trayIcon;
    private readonly ToolStripMenuItem _stickerNoneItem;
    private readonly ToolStripMenuItem _stickerEmojiItem;
    private readonly ToolStripMenuItem _stickerFlameItem;
    private readonly ToolStripMenuItem _showApmNumberItem;
    private readonly ToolStripMenuItem _chartSparklineItem;
    private readonly ToolStripMenuItem _lockMenuItem;
    private readonly ToolStripMenuItem _autoStartMenuItem;
    private bool _isDisposed;

    public TrayManager()
    {
        _trayIcon = TrayIconFactory.CreateTrayIcon();
        _contextMenu = new ContextMenuStrip();

        var openSettingsItem = new ToolStripMenuItem("外观与设置...");
        openSettingsItem.Font = new Font(openSettingsItem.Font, System.Drawing.FontStyle.Bold);
        openSettingsItem.Click += (_, _) => OpenSettingsRequested?.Invoke(this, EventArgs.Empty);

        var stickerMenu = new ToolStripMenuItem("贴图");
        _stickerNoneItem = new ToolStripMenuItem("关闭");
        _stickerNoneItem.Click += (_, _) => SelectStickerModeRequested?.Invoke(this, OverlayStickerMode.None);
        _stickerEmojiItem = new ToolStripMenuItem("动态情绪 Emoji");
        _stickerEmojiItem.Click += (_, _) => SelectStickerModeRequested?.Invoke(this, OverlayStickerMode.MoodEmoji);
        _stickerFlameItem = new ToolStripMenuItem("动态火焰（越快火越大）");
        _stickerFlameItem.Click += (_, _) => SelectStickerModeRequested?.Invoke(this, OverlayStickerMode.Flame);
        stickerMenu.DropDownItems.Add(_stickerNoneItem);
        stickerMenu.DropDownItems.Add(_stickerEmojiItem);
        stickerMenu.DropDownItems.Add(_stickerFlameItem);

        _showApmNumberItem = new ToolStripMenuItem("显示 APM 数字");
        _showApmNumberItem.Click += (_, _) => ToggleApmNumberRequested?.Invoke(this, EventArgs.Empty);

        _chartSparklineItem = new ToolStripMenuItem("统计图：3h 峰值折线图");
        _chartSparklineItem.Click += (_, _) => ToggleChartModeRequested?.Invoke(this, EventArgs.Empty);

        _lockMenuItem = new ToolStripMenuItem("锁定并鼠标穿透");
        _lockMenuItem.Click += (_, _) => ToggleClickThroughRequested?.Invoke(this, EventArgs.Empty);

        var resetPositionItem = new ToolStripMenuItem("重置窗口位置");
        resetPositionItem.Click += (_, _) => ResetPositionRequested?.Invoke(this, EventArgs.Empty);

        _autoStartMenuItem = new ToolStripMenuItem("开机自动启动");
        _autoStartMenuItem.Click += (_, _) => ToggleAutoStartRequested?.Invoke(this, EventArgs.Empty);

        var exitItem = new ToolStripMenuItem("退出");
        exitItem.Click += (_, _) => ExitRequested?.Invoke(this, EventArgs.Empty);

        _contextMenu.Items.Add(openSettingsItem);
        _contextMenu.Items.Add(new ToolStripSeparator());
        _contextMenu.Items.Add(stickerMenu);
        _contextMenu.Items.Add(_showApmNumberItem);
        _contextMenu.Items.Add(_chartSparklineItem);
        _contextMenu.Items.Add(new ToolStripSeparator());
        _contextMenu.Items.Add(_lockMenuItem);
        _contextMenu.Items.Add(resetPositionItem);
        _contextMenu.Items.Add(_autoStartMenuItem);
        _contextMenu.Items.Add(new ToolStripSeparator());
        _contextMenu.Items.Add(exitItem);

        _notifyIcon = new NotifyIcon
        {
            Icon = _trayIcon,
            Text = "KeyBoxer - 极简键盘 APM",
            ContextMenuStrip = _contextMenu,
            Visible = true
        };

        _notifyIcon.DoubleClick += (_, _) => OpenSettingsRequested?.Invoke(this, EventArgs.Empty);
    }

    public event EventHandler? OpenSettingsRequested;
    public event EventHandler<OverlayStickerMode>? SelectStickerModeRequested;
    public event EventHandler? ToggleApmNumberRequested;
    public event EventHandler? ToggleChartModeRequested;
    public event EventHandler? ToggleClickThroughRequested;
    public event EventHandler? ResetPositionRequested;
    public event EventHandler? ToggleAutoStartRequested;
    public event EventHandler? ExitRequested;

    public void UpdateState(AppSettings settings)
    {
        if (_isDisposed)
        {
            return;
        }

        _stickerNoneItem.Checked = settings.StickerMode == OverlayStickerMode.None;
        _stickerEmojiItem.Checked = settings.StickerMode == OverlayStickerMode.MoodEmoji;
        _stickerFlameItem.Checked = settings.StickerMode == OverlayStickerMode.Flame;
        _showApmNumberItem.Checked = settings.ShowApmNumber;
        _chartSparklineItem.Checked = settings.ChartMode == OverlayChartMode.Sparkline3h;
        _lockMenuItem.Checked = settings.IsClickThroughLocked;
        _autoStartMenuItem.Checked = settings.AutoStartEnabled;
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
