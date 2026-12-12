using System.Runtime.InteropServices;
using System.Text;
using KeyBoxer.Interop;

namespace KeyBoxer.Services;

public enum UserNotificationState
{
    Unknown = 0,
    NotPresent = 1,
    Busy = 2,
    RunningD3dFullScreen = 3,
    PresentationMode = 4,
    AcceptsNotifications = 5,
    QuietTime = 6,
    App = 7
}

public readonly record struct PixelRect(int Left, int Top, int Right, int Bottom)
{
    public int Width => Right - Left;
    public int Height => Bottom - Top;
    public bool IsEmpty => Width <= 0 || Height <= 0;

    public bool Covers(PixelRect target, int tolerancePx = 2)
    {
        if (IsEmpty || target.IsEmpty)
        {
            return false;
        }

        return Left <= target.Left + tolerancePx
            && Top <= target.Top + tolerancePx
            && Right >= target.Right - tolerancePx
            && Bottom >= target.Bottom - tolerancePx;
    }
}

public readonly record struct ForegroundFullscreenProbe(
    bool HasForegroundWindow,
    bool IsOwnProcess,
    bool IsDesktopOrShellWindow,
    string WindowClassName,
    bool IsVisible,
    bool IsMinimized,
    bool IsCloaked,
    bool IsZoomed,
    bool HasCaption,
    bool HasThickFrame,
    bool IsSameMonitorAsOverlay,
    PixelRect WindowBounds,
    PixelRect OverlayMonitorBounds,
    PixelRect OverlayWorkAreaBounds,
    UserNotificationState NotificationState,
    bool HasClientAreaFillingWindow = false);

public static class FullscreenAppDetector
{
    private const int CoverageTolerancePx = 2;
    private static readonly uint CurrentProcessId = unchecked((uint)Environment.ProcessId);

    private static readonly HashSet<string> IgnoredShellClasses = new(StringComparer.OrdinalIgnoreCase)
    {
        "Progman",
        "WorkerW",
        "Shell_TrayWnd",
        "Shell_SecondaryTrayWnd",
        "Shell_LightDismissOverlay",
        "DV2ControlHost",
        "NotifyIconOverflowWindow",
        "TaskListThumbnailWnd"
    };

    public static bool IsIgnoredShellClass(string? className)
    {
        return !string.IsNullOrWhiteSpace(className) && IgnoredShellClasses.Contains(className.Trim());
    }

    public static bool ShouldHideOverlay(ForegroundFullscreenProbe probe)
    {
        if (!probe.HasForegroundWindow
            || probe.IsOwnProcess
            || probe.IsDesktopOrShellWindow
            || !probe.IsVisible
            || probe.IsMinimized
            || probe.IsCloaked
            || IsIgnoredShellClass(probe.WindowClassName)
            || probe.OverlayMonitorBounds.IsEmpty)
        {
            return false;
        }

        var coversOverlayMonitor = probe.WindowBounds.Covers(probe.OverlayMonitorBounds, CoverageTolerancePx);

        if (probe.NotificationState == UserNotificationState.RunningD3dFullScreen
            && (probe.IsSameMonitorAsOverlay || coversOverlayMonitor))
        {
            return true;
        }

        if (!coversOverlayMonitor)
        {
            return false;
        }

        if (probe.NotificationState == UserNotificationState.PresentationMode)
        {
            return true;
        }

        if (probe.IsZoomed || probe.HasThickFrame)
        {
            return false;
        }

        if (!probe.HasCaption)
        {
            return true;
        }

        return probe.HasClientAreaFillingWindow;
    }

    public static bool IsFullscreenAppCoveringOverlay(IntPtr overlayHandle)
    {
        if (overlayHandle == IntPtr.Zero)
        {
            return false;
        }

        var probe = CaptureForegroundProbe(overlayHandle);
        return ShouldHideOverlay(probe);
    }

    private static ForegroundFullscreenProbe CaptureForegroundProbe(IntPtr overlayHandle)
    {
        var foregroundHandle = NativeMethods.GetForegroundWindow();
        if (foregroundHandle == IntPtr.Zero || foregroundHandle == overlayHandle)
        {
            return default;
        }

        NativeMethods.GetWindowThreadProcessId(foregroundHandle, out var foregroundProcessId);
        var isOwnProcess = foregroundProcessId == CurrentProcessId;
        if (isOwnProcess)
        {
            return new ForegroundFullscreenProbe(
                HasForegroundWindow: true,
                IsOwnProcess: true,
                IsDesktopOrShellWindow: false,
                WindowClassName: string.Empty,
                IsVisible: true,
                IsMinimized: false,
                IsCloaked: false,
                IsZoomed: false,
                HasCaption: false,
                HasThickFrame: false,
                IsSameMonitorAsOverlay: false,
                WindowBounds: default,
                OverlayMonitorBounds: default,
                OverlayWorkAreaBounds: default,
                NotificationState: UserNotificationState.Unknown);
        }

        var isDesktopOrShell =
            foregroundHandle == NativeMethods.GetDesktopWindow()
            || foregroundHandle == NativeMethods.GetShellWindow();

        var isVisible = NativeMethods.IsWindowVisible(foregroundHandle);
        var isMinimized = NativeMethods.IsIconic(foregroundHandle);

        var isCloaked = NativeMethods.DwmGetWindowAttribute(
                foregroundHandle,
                NativeMethods.DwmwaCloaked,
                out int cloakedValue,
                sizeof(int)) == 0
            && cloakedValue != 0;

        var classNameBuffer = new StringBuilder(128);
        var classNameLength = NativeMethods.GetClassName(foregroundHandle, classNameBuffer, classNameBuffer.Capacity);
        var className = classNameLength > 0 ? classNameBuffer.ToString(0, classNameLength) : string.Empty;

        var overlayMonitor = NativeMethods.MonitorFromWindow(overlayHandle, NativeMethods.MonitorDefaultToNearest);
        var foregroundMonitor = NativeMethods.MonitorFromWindow(foregroundHandle, NativeMethods.MonitorDefaultToNearest);
        var isSameMonitor = overlayMonitor != IntPtr.Zero && overlayMonitor == foregroundMonitor;

        var overlayMonitorInfo = new NativeMethods.MonitorInfo
        {
            Size = Marshal.SizeOf<NativeMethods.MonitorInfo>()
        };

        PixelRect overlayMonitorBounds = default;
        PixelRect overlayWorkAreaBounds = default;
        if (overlayMonitor != IntPtr.Zero && NativeMethods.GetMonitorInfo(overlayMonitor, ref overlayMonitorInfo))
        {
            overlayMonitorBounds = ToPixelRect(overlayMonitorInfo.Monitor);
            overlayWorkAreaBounds = ToPixelRect(overlayMonitorInfo.WorkArea);
        }

        PixelRect windowBounds = default;
        if (NativeMethods.DwmGetWindowAttribute(
                foregroundHandle,
                NativeMethods.DwmwaExtendedFrameBounds,
                out NativeMethods.NativeRect extendedBounds,
                Marshal.SizeOf<NativeMethods.NativeRect>()) == 0)
        {
            windowBounds = ToPixelRect(extendedBounds);
        }

        var hasRawBounds = NativeMethods.GetWindowRect(foregroundHandle, out var rawWindowBounds);
        if (windowBounds.IsEmpty && hasRawBounds)
        {
            windowBounds = ToPixelRect(rawWindowBounds);
        }

        var hasClientAreaFillingWindow = false;
        if (hasRawBounds && NativeMethods.GetClientRect(foregroundHandle, out var rawClientBounds))
        {
            var rawWidth = rawWindowBounds.Right - rawWindowBounds.Left;
            var rawHeight = rawWindowBounds.Bottom - rawWindowBounds.Top;
            var clientWidth = rawClientBounds.Right - rawClientBounds.Left;
            var clientHeight = rawClientBounds.Bottom - rawClientBounds.Top;
            hasClientAreaFillingWindow =
                rawWidth > 0
                && rawHeight > 0
                && Math.Abs(rawWidth - clientWidth) <= CoverageTolerancePx
                && Math.Abs(rawHeight - clientHeight) <= CoverageTolerancePx;
        }

        var style = NativeMethods.GetWindowLongPtr(foregroundHandle, NativeMethods.GwlStyle);
        var hasCaption = (style & NativeMethods.WsCaption) != 0;
        var hasThickFrame = (style & NativeMethods.WsThickFrame) != 0;
        var isZoomed = NativeMethods.IsZoomed(foregroundHandle);

        var notificationState = NativeMethods.SHQueryUserNotificationState(out var rawState) == 0
            && Enum.IsDefined(typeof(UserNotificationState), rawState)
                ? (UserNotificationState)rawState
                : UserNotificationState.Unknown;

        return new ForegroundFullscreenProbe(
            HasForegroundWindow: true,
            IsOwnProcess: false,
            IsDesktopOrShellWindow: isDesktopOrShell,
            WindowClassName: className,
            IsVisible: isVisible,
            IsMinimized: isMinimized,
            IsCloaked: isCloaked,
            IsZoomed: isZoomed,
            HasCaption: hasCaption,
            HasThickFrame: hasThickFrame,
            IsSameMonitorAsOverlay: isSameMonitor,
            WindowBounds: windowBounds,
            OverlayMonitorBounds: overlayMonitorBounds,
            OverlayWorkAreaBounds: overlayWorkAreaBounds,
            NotificationState: notificationState,
            HasClientAreaFillingWindow: hasClientAreaFillingWindow);
    }

    private static PixelRect ToPixelRect(NativeMethods.NativeRect rect)
    {
        return new PixelRect(rect.Left, rect.Top, rect.Right, rect.Bottom);
    }
}
