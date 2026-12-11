using System.Drawing;
using System.Windows.Forms;

namespace KeyBoxer.Services;

public sealed class TrayManager : IDisposable
{
    private readonly NotifyIcon _notifyIcon;
    private readonly ContextMenuStrip _contextMenu;
    private readonly Icon _trayIcon;
    private readonly ToolStripMenuItem _standardModeMenuItem;
    private readonly ToolStripMenuItem _moodEmojiMenuItem;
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

        _standardModeMenuItem = new ToolStripMenuItem("标准模式（3h 峰值图）");
        _standardModeMenuItem.Click += (_, _) => ToggleDisplayModeRequested?.Invoke(this, EventArgs.Empty);

        _moodEmojiMenuItem = new ToolStripMenuItem("动态情绪 Emoji");
        _moodEmojiMenuItem.Click += (_, _) => ToggleMoodEmojiRequested?.Invoke(this, EventArgs.Empty);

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
        _contextMenu.Items.Add(_standardModeMenuItem);
        _contextMenu.Items.Add(_moodEmojiMenuItem);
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
    public event EventHandler? ToggleDisplayModeRequested;
    public event EventHandler? ToggleMoodEmojiRequested;
    public event EventHandler? ToggleClickThroughRequested;
    public event EventHandler? ResetPositionRequested;
    public event EventHandler? ToggleAutoStartRequested;
    public event EventHandler? ExitRequested;

    public void UpdateState(
        bool isClickThroughLocked,
        bool isAutoStartEnabled,
        bool isStandardMode,
        bool showMoodEmoji)
    {
        if (_isDisposed)
        {
            return;
        }

        _standardModeMenuItem.Checked = isStandardMode;
        _moodEmojiMenuItem.Checked = showMoodEmoji;
        _lockMenuItem.Checked = isClickThroughLocked;
        _autoStartMenuItem.Checked = isAutoStartEnabled;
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
