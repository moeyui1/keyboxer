using KeyBoxer.Services;
using Xunit;

namespace KeyBoxer.Tests;

public sealed class FullscreenAppDetectorTests
{
    private static readonly PixelRect PrimaryMonitor = new(0, 0, 3840, 2160);
    private static readonly PixelRect PrimaryWorkAreaWithTaskbar = new(0, 0, 3840, 2064);
    private static readonly PixelRect SecondaryMonitor = new(3840, 0, 5760, 1080);

    private static ForegroundFullscreenProbe CreateBaseProbe() => new(
        HasForegroundWindow: true,
        IsOwnProcess: false,
        IsDesktopOrShellWindow: false,
        WindowClassName: "Chrome_WidgetWin_1",
        IsVisible: true,
        IsMinimized: false,
        IsCloaked: false,
        IsZoomed: false,
        HasCaption: false,
        HasThickFrame: false,
        IsSameMonitorAsOverlay: true,
        WindowBounds: PrimaryMonitor,
        OverlayMonitorBounds: PrimaryMonitor,
        OverlayWorkAreaBounds: PrimaryWorkAreaWithTaskbar,
        NotificationState: UserNotificationState.AcceptsNotifications);

    [Fact]
    public void ShouldHideOverlay_ReturnsFalse_ForMaximizedWindowOnNormalTaskbar()
    {
        var probe = CreateBaseProbe() with
        {
            IsZoomed = true,
            HasCaption = true,
            HasThickFrame = true,
            WindowBounds = PrimaryWorkAreaWithTaskbar,
            OverlayWorkAreaBounds = PrimaryWorkAreaWithTaskbar,
            NotificationState = UserNotificationState.AcceptsNotifications
        };

        Assert.False(FullscreenAppDetector.ShouldHideOverlay(probe));
    }

    [Fact]
    public void ShouldHideOverlay_ReturnsFalse_ForMaximizedWindowOnAutoHideTaskbar()
    {
        var probe = CreateBaseProbe() with
        {
            IsZoomed = true,
            HasCaption = true,
            HasThickFrame = true,
            WindowBounds = PrimaryMonitor,
            OverlayWorkAreaBounds = PrimaryMonitor,
            NotificationState = UserNotificationState.AcceptsNotifications
        };

        Assert.False(FullscreenAppDetector.ShouldHideOverlay(probe));
    }

    [Fact]
    public void ShouldHideOverlay_ReturnsFalse_ForMaximizedElectronAppWhenShellReportsBusyOnAutoHideTaskbar()
    {
        var probe = CreateBaseProbe() with
        {
            WindowClassName = "Chrome_WidgetWin_1",
            IsZoomed = true,
            HasCaption = true,
            HasThickFrame = true,
            WindowBounds = PrimaryMonitor,
            OverlayWorkAreaBounds = PrimaryMonitor,
            NotificationState = UserNotificationState.Busy
        };

        Assert.False(FullscreenAppDetector.ShouldHideOverlay(probe));
    }

    [Fact]
    public void ShouldHideOverlay_ReturnsFalse_ForMaximizedFramelessThickFrameWindowOnAutoHideTaskbar()
    {
        var probe = CreateBaseProbe() with
        {
            IsZoomed = true,
            HasCaption = false,
            HasThickFrame = true,
            WindowBounds = PrimaryMonitor,
            OverlayWorkAreaBounds = PrimaryMonitor,
            NotificationState = UserNotificationState.AcceptsNotifications
        };

        Assert.False(FullscreenAppDetector.ShouldHideOverlay(probe));
    }

    [Fact]
    public void ShouldHideOverlay_ReturnsTrue_ForBorderlessBrowserF11OrVideoFullscreen()
    {
        var probe = CreateBaseProbe() with
        {
            IsZoomed = false,
            HasCaption = false,
            HasThickFrame = false,
            WindowBounds = PrimaryMonitor,
            OverlayWorkAreaBounds = PrimaryMonitor,
            NotificationState = UserNotificationState.Busy
        };

        Assert.True(FullscreenAppDetector.ShouldHideOverlay(probe));
    }

    [Fact]
    public void ShouldHideOverlay_ReturnsTrue_ForBorderlessGameEvenWhenShellReportsAcceptsNotifications()
    {
        var probe = CreateBaseProbe() with
        {
            WindowClassName = "UnrealWindow",
            IsZoomed = false,
            HasCaption = false,
            HasThickFrame = false,
            WindowBounds = SecondaryMonitor,
            OverlayMonitorBounds = SecondaryMonitor,
            OverlayWorkAreaBounds = SecondaryMonitor,
            NotificationState = UserNotificationState.AcceptsNotifications
        };

        Assert.True(FullscreenAppDetector.ShouldHideOverlay(probe));
    }

    [Fact]
    public void ShouldHideOverlay_ReturnsTrue_ForSdl2BorderlessFullscreenGameWithCaptionFlagAndZeroTitlebar()
    {
        var probe = CreateBaseProbe() with
        {
            WindowClassName = "SDL_app",
            IsZoomed = false,
            HasCaption = true,
            HasThickFrame = false,
            WindowBounds = PrimaryMonitor,
            OverlayWorkAreaBounds = PrimaryMonitor,
            NotificationState = UserNotificationState.Busy,
            HasClientAreaFillingWindow = true
        };

        Assert.True(FullscreenAppDetector.ShouldHideOverlay(probe));
    }

    [Fact]
    public void ShouldHideOverlay_ReturnsFalse_ForNonResizableFramedDesktopWindowWithRealTitlebar()
    {
        var probe = CreateBaseProbe() with
        {
            WindowClassName = "SomeDesktopWindow",
            IsZoomed = false,
            HasCaption = true,
            HasThickFrame = false,
            WindowBounds = PrimaryMonitor,
            OverlayWorkAreaBounds = PrimaryMonitor,
            NotificationState = UserNotificationState.AcceptsNotifications,
            HasClientAreaFillingWindow = false
        };

        Assert.False(FullscreenAppDetector.ShouldHideOverlay(probe));
    }

    [Fact]
    public void ShouldHideOverlay_ReturnsTrue_ForExclusiveDirect3dFullscreenOnSameMonitor()
    {
        var probe = CreateBaseProbe() with
        {
            WindowClassName = "GameWindowClass",
            IsSameMonitorAsOverlay = true,
            WindowBounds = new PixelRect(0, 0, 1920, 1080),
            NotificationState = UserNotificationState.RunningD3dFullScreen
        };

        Assert.True(FullscreenAppDetector.ShouldHideOverlay(probe));
    }

    [Fact]
    public void ShouldHideOverlay_ReturnsFalse_ForFramedMaximizedUwpWindowReportingShellBusy()
    {
        var probe = CreateBaseProbe() with
        {
            WindowClassName = "ApplicationFrameWindow",
            IsZoomed = true,
            HasCaption = true,
            HasThickFrame = true,
            WindowBounds = PrimaryMonitor,
            OverlayWorkAreaBounds = PrimaryMonitor,
            NotificationState = UserNotificationState.Busy
        };

        Assert.False(FullscreenAppDetector.ShouldHideOverlay(probe));
    }

    [Fact]
    public void ShouldHideOverlay_ReturnsTrue_ForPresentationModeCoveringOverlayMonitor()
    {
        var probe = CreateBaseProbe() with
        {
            WindowClassName = "screenClass",
            HasCaption = true,
            HasThickFrame = true,
            WindowBounds = PrimaryMonitor,
            NotificationState = UserNotificationState.PresentationMode
        };

        Assert.True(FullscreenAppDetector.ShouldHideOverlay(probe));
    }

    [Fact]
    public void ShouldHideOverlay_ReturnsFalse_WhenFullscreenAppIsOnAnotherMonitor()
    {
        var probe = CreateBaseProbe() with
        {
            IsSameMonitorAsOverlay = false,
            WindowBounds = PrimaryMonitor,
            OverlayMonitorBounds = SecondaryMonitor,
            OverlayWorkAreaBounds = SecondaryMonitor,
            NotificationState = UserNotificationState.Busy
        };

        Assert.False(FullscreenAppDetector.ShouldHideOverlay(probe));
    }

    [Fact]
    public void ShouldHideOverlay_ReturnsTrue_WhenMultiMonitorSpanningFullscreenCoversOverlayMonitor()
    {
        var probe = CreateBaseProbe() with
        {
            IsSameMonitorAsOverlay = false,
            WindowBounds = new PixelRect(0, 0, 5760, 2160),
            OverlayMonitorBounds = SecondaryMonitor,
            OverlayWorkAreaBounds = SecondaryMonitor,
            NotificationState = UserNotificationState.AcceptsNotifications
        };

        Assert.True(FullscreenAppDetector.ShouldHideOverlay(probe));
    }

    [Theory]
    [InlineData("Progman")]
    [InlineData("WorkerW")]
    [InlineData("Shell_TrayWnd")]
    [InlineData("Shell_SecondaryTrayWnd")]
    public void ShouldHideOverlay_ReturnsFalse_ForDesktopAndTaskbarShellClasses(string shellClass)
    {
        var probe = CreateBaseProbe() with
        {
            WindowClassName = shellClass,
            WindowBounds = PrimaryMonitor
        };

        Assert.False(FullscreenAppDetector.ShouldHideOverlay(probe));
    }

    [Fact]
    public void ShouldHideOverlay_ReturnsFalse_ForOwnProcessOrCloakedOrMinimizedWindows()
    {
        Assert.False(FullscreenAppDetector.ShouldHideOverlay(CreateBaseProbe() with { IsOwnProcess = true }));
        Assert.False(FullscreenAppDetector.ShouldHideOverlay(CreateBaseProbe() with { IsDesktopOrShellWindow = true }));
        Assert.False(FullscreenAppDetector.ShouldHideOverlay(CreateBaseProbe() with { IsVisible = false }));
        Assert.False(FullscreenAppDetector.ShouldHideOverlay(CreateBaseProbe() with { IsMinimized = true }));
        Assert.False(FullscreenAppDetector.ShouldHideOverlay(CreateBaseProbe() with { IsCloaked = true }));
        Assert.False(FullscreenAppDetector.ShouldHideOverlay(CreateBaseProbe() with { HasForegroundWindow = false }));
    }
}
