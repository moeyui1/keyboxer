using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Windows.Automation;
using System.Windows.Automation.Text;
using Accessibility;
using KeyBoxer.Services;

namespace KeyBoxer.Interop;

public readonly record struct CaretPixelRect(int Left, int Top, int Width, int Height)
{
    public int Right => Left + Width;
    public int Bottom => Top + Height;
}

public readonly record struct CaretProbeResult(
    CaretPixelRect CaretRect,
    PixelRect FocusedInputBoxPx = default,
    PixelRect ImeCandidateRectPx = default,
    bool IsNativeCjkImeActive = false);

internal sealed class CaretPositionTracker : IDisposable
{
    private static readonly uint CurrentProcessId = unchecked((uint)Environment.ProcessId);
    private static readonly TimeSpan MinimumProbeInterval = TimeSpan.FromMilliseconds(90);
    private static readonly TimeSpan ActiveCaretVerifyInterval = TimeSpan.FromMilliseconds(180);
    private static readonly TimeSpan MinimumUiaProbeInterval = TimeSpan.FromMilliseconds(320);
    private static readonly TimeSpan MinimumInputBoxUiaHydrateInterval = TimeSpan.FromMilliseconds(650);
    private static readonly TimeSpan ActiveTypingWindow = TimeSpan.FromMilliseconds(2000);
    private static readonly TimeSpan BlinkHoldWindow = TimeSpan.FromMilliseconds(1200);
    private static readonly Guid AccessibleInterfaceId = typeof(IAccessible).GUID;

    private readonly Action<CaretProbeResult?> _onCaretMeasured;
    private readonly AutoResetEvent _wakeSignal = new(false);
    private readonly StringBuilder _classNameBuffer = new(64);
    private readonly ImeCandidateWindowDetector _imeDetector = new();
    private readonly Thread _workerThread;
    private readonly NativeMethods.WinEventDelegate _caretLocationCallback;
    private readonly NativeMethods.WinEventDelegate _caretHideCallback;
    private readonly NativeMethods.WinEventDelegate _focusChangedCallback;

    private IntPtr _caretEventHook;
    private IntPtr _caretHideEventHook;
    private IntPtr _focusEventHook;
    private volatile bool _isDisposed;
    private volatile bool _isTrackingActive;
    private volatile bool _preferInputBoxBounds = true;
    private int _pendingSingleProbe;
    private long _lastProbeTickMs;
    private long _lastUiaProbeTickMs;
    private long _lastInputBoxUiaTickMs;
    private long _lastTypingTickMs;
    private IntPtr _lastBlinkingCaretWindow;
    private long _lastBlinkingTickMs;
    private IntPtr _lastHydratedUiaWindowHandle;
    private PixelRect _lastHydratedUiaInputBoxPx;

    public CaretPositionTracker(Action<CaretProbeResult?> onCaretMeasured)
    {
        _onCaretMeasured = onCaretMeasured;
        _caretLocationCallback = HandleCaretWinEvent;
        _caretHideCallback = HandleCaretHideWinEvent;
        _focusChangedCallback = HandleFocusWinEvent;

        _caretEventHook = NativeMethods.SetWinEventHook(
            NativeMethods.EventObjectLocationChange,
            NativeMethods.EventObjectLocationChange,
            IntPtr.Zero,
            _caretLocationCallback,
            0,
            0,
            NativeMethods.WinEventOutOfContext | NativeMethods.WinEventSkipOwnProcess);

        _caretHideEventHook = NativeMethods.SetWinEventHook(
            NativeMethods.EventObjectDestroy,
            NativeMethods.EventObjectHide,
            IntPtr.Zero,
            _caretHideCallback,
            0,
            0,
            NativeMethods.WinEventOutOfContext | NativeMethods.WinEventSkipOwnProcess);

        _focusEventHook = NativeMethods.SetWinEventHook(
            NativeMethods.EventObjectFocus,
            NativeMethods.EventObjectFocus,
            IntPtr.Zero,
            _focusChangedCallback,
            0,
            0,
            NativeMethods.WinEventOutOfContext | NativeMethods.WinEventSkipOwnProcess);

        _workerThread = new Thread(WorkerLoop)
        {
            IsBackground = true,
            Name = "KeyBoxer.CaretTracker"
        };
        _workerThread.SetApartmentState(ApartmentState.STA);
        _workerThread.Start();
    }

    public void SetTrackingActive(bool active)
    {
        _isTrackingActive = active;
    }

    public void SetPreferInputBoxBounds(bool preferInputBoxBounds)
    {
        _preferInputBoxBounds = preferInputBoxBounds;
    }

    public void RequestSingleProbe()
    {
        if (_isDisposed)
        {
            return;
        }

        Interlocked.Exchange(ref _pendingSingleProbe, 1);
        try
        {
            _wakeSignal.Set();
        }
        catch (ObjectDisposedException)
        {
        }
    }

    public void RequestProbe()
    {
        if (_isDisposed)
        {
            return;
        }

        _isTrackingActive = true;
        try
        {
            _wakeSignal.Set();
        }
        catch (ObjectDisposedException)
        {
        }
    }

    public void NotifyTypingActivityAndRequestProbe()
    {
        if (_isDisposed)
        {
            return;
        }

        Volatile.Write(ref _lastTypingTickMs, Environment.TickCount64);
        RequestProbe();
    }

    private void HandleCaretWinEvent(
        IntPtr hWinEventHook,
        uint eventType,
        IntPtr hwnd,
        int idObject,
        int idChild,
        uint dwEventThread,
        uint dwmsEventTime)
    {
        if (_isDisposed
            || !_isTrackingActive
            || eventType != NativeMethods.EventObjectLocationChange
            || idObject != NativeMethods.ObjIdCaretSigned)
        {
            return;
        }

        RequestProbe();
    }

    private void HandleCaretHideWinEvent(
        IntPtr hWinEventHook,
        uint eventType,
        IntPtr hwnd,
        int idObject,
        int idChild,
        uint dwEventThread,
        uint dwmsEventTime)
    {
        if (_isDisposed
            || !_isTrackingActive
            || idObject != NativeMethods.ObjIdCaretSigned
            || (eventType != NativeMethods.EventObjectHide && eventType != NativeMethods.EventObjectDestroy))
        {
            return;
        }

        RequestProbe();
    }

    private void HandleFocusWinEvent(
        IntPtr hWinEventHook,
        uint eventType,
        IntPtr hwnd,
        int idObject,
        int idChild,
        uint dwEventThread,
        uint dwmsEventTime)
    {
        if (_isDisposed
            || !_isTrackingActive
            || eventType != NativeMethods.EventObjectFocus)
        {
            return;
        }

        RequestProbe();
    }

    private void WorkerLoop()
    {
        while (!_isDisposed)
        {
            try
            {
                var waitTimeoutMs = _isTrackingActive
                    ? (int)ActiveCaretVerifyInterval.TotalMilliseconds
                    : Timeout.Infinite;
                _wakeSignal.WaitOne(waitTimeoutMs);
            }
            catch (ObjectDisposedException)
            {
                break;
            }

            if (_isDisposed)
            {
                break;
            }

            if (!_isTrackingActive && Volatile.Read(ref _pendingSingleProbe) == 0)
            {
                continue;
            }

            var nowMs = Environment.TickCount64;
            var elapsedMs = nowMs - _lastProbeTickMs;
            if (elapsedMs < (long)MinimumProbeInterval.TotalMilliseconds)
            {
                var waitMs = (int)((long)MinimumProbeInterval.TotalMilliseconds - elapsedMs);
                if (waitMs > 0)
                {
                    Thread.Sleep(waitMs);
                }
            }

            if (_isDisposed)
            {
                break;
            }

            _lastProbeTickMs = Environment.TickCount64;
            var probeResult = ProbeForegroundCaret();
            if (!_isDisposed)
            {
                _onCaretMeasured(probeResult);
            }
        }
    }

    private CaretProbeResult? ProbeForegroundCaret()
    {
        try
        {
            var isSingleProbe = Interlocked.Exchange(ref _pendingSingleProbe, 0) == 1;
            if (!_isTrackingActive && !isSingleProbe)
            {
                return null;
            }

            var foregroundHandle = NativeMethods.GetForegroundWindow();
            if (foregroundHandle == IntPtr.Zero)
            {
                return null;
            }

            var threadId = NativeMethods.GetWindowThreadProcessId(foregroundHandle, out var processId);
            if (processId == CurrentProcessId || threadId == 0)
            {
                return null;
            }

            if (IsInElevatedWindowBand(foregroundHandle))
            {
                return null;
            }

            var foregroundPhysicalRect = TryGetPhysicalWindowRect(foregroundHandle);
            var hasGuiInfo = TryGetForegroundGuiThreadInfo(foregroundHandle, threadId, out var guiInfo);
            var nowMs = Environment.TickCount64;
            var lastTypingMs = Volatile.Read(ref _lastTypingTickMs);
            var isUserTyping = lastTypingMs != 0 && (nowMs - lastTypingMs) <= (long)ActiveTypingWindow.TotalMilliseconds;

            if (hasGuiInfo && TryReadWin32Caret(guiInfo, foregroundPhysicalRect, nowMs, isUserTyping, out var win32Caret))
            {
                var win32InputBox = ResolveValidatedInputBox(
                    TryGetPhysicalWindowRect(guiInfo.CaretWindow),
                    win32Caret,
                    foregroundPhysicalRect);
                return BuildProbeResult(win32Caret, win32InputBox, foregroundHandle, threadId);
            }

            var focusHandle = hasGuiInfo && guiInfo.FocusWindow != IntPtr.Zero
                ? guiInfo.FocusWindow
                : foregroundHandle;

            var skipUia = ShouldSkipUiAutomationFallback(foregroundHandle);
            CaretPixelRect? msaaCaretCandidate = null;
            PixelRect msaaInputBoxBounds = default;
            var msaaCaretFromChildWebView = false;
            var msaaCaretWasRejectedOutOfBounds = false;
            var msaaLeafWasEmpty = false;

            foreach (var candidateWindow in EnumerateCaretCandidateWindows(focusHandle, foregroundHandle))
            {
                if (TryReadMsaaCaret(
                    candidateWindow,
                    foregroundPhysicalRect,
                    isUserTyping,
                    out var msaaCaret,
                    out var leafBoundsPx,
                    out var leafRole,
                    out var leafWasEmpty,
                    out var rejectedOutOfBounds))
                {
                    msaaCaretCandidate = msaaCaret;
                    if (!leafBoundsPx.IsEmpty
                        && (leafRole == CaretFollowPositioner.MsaaRoleText
                            || leafRole == CaretFollowPositioner.MsaaRoleComboBox))
                    {
                        msaaInputBoxBounds = ResolveValidatedInputBox(leafBoundsPx, msaaCaret, foregroundPhysicalRect);
                    }

                    msaaLeafWasEmpty = leafWasEmpty;
                    msaaCaretFromChildWebView = candidateWindow != foregroundHandle;
                    break;
                }

                if (rejectedOutOfBounds)
                {
                    msaaCaretWasRejectedOutOfBounds = true;
                }
            }

            if (msaaCaretCandidate.HasValue)
            {
                if (!skipUia
                    && (msaaCaretFromChildWebView || msaaLeafWasEmpty)
                    && TryReadUiAutomationCaretThrottled(foregroundPhysicalRect, isUserTyping, out var uiaVerifiedCaret, out var uiaFocusedBounds))
                {
                    var msaaPixelBounds = new PixelRect(
                        msaaCaretCandidate.Value.Left,
                        msaaCaretCandidate.Value.Top,
                        msaaCaretCandidate.Value.Right,
                        msaaCaretCandidate.Value.Bottom);
                    if ((!uiaFocusedBounds.IsEmpty && !CaretFollowPositioner.IsCaretInsideBounds(msaaPixelBounds, uiaFocusedBounds, tolerancePx: 32))
                        || Math.Abs(msaaCaretCandidate.Value.Top - uiaVerifiedCaret.Top) > 72)
                    {
                        var uiaBox = ResolveValidatedInputBox(uiaFocusedBounds, uiaVerifiedCaret, foregroundPhysicalRect);
                        if (!uiaBox.IsEmpty)
                        {
                            _lastHydratedUiaWindowHandle = foregroundHandle;
                            _lastHydratedUiaInputBoxPx = uiaBox;
                        }

                        return BuildProbeResult(uiaVerifiedCaret, uiaBox, foregroundHandle, threadId);
                    }

                    if (msaaInputBoxBounds.IsEmpty && !uiaFocusedBounds.IsEmpty)
                    {
                        msaaInputBoxBounds = ResolveValidatedInputBox(uiaFocusedBounds, msaaCaretCandidate.Value, foregroundPhysicalRect);
                        if (!msaaInputBoxBounds.IsEmpty)
                        {
                            _lastHydratedUiaWindowHandle = foregroundHandle;
                            _lastHydratedUiaInputBoxPx = msaaInputBoxBounds;
                        }
                    }
                }

                if (msaaInputBoxBounds.IsEmpty && _preferInputBoxBounds)
                {
                    var hydratedBox = TryReadFocusedInputBoxFromUiaThrottled(
                        foregroundHandle,
                        msaaCaretCandidate.Value,
                        foregroundPhysicalRect,
                        isUserTyping);
                    if (!hydratedBox.IsEmpty)
                    {
                        msaaInputBoxBounds = hydratedBox;
                    }
                }

                return BuildProbeResult(msaaCaretCandidate.Value, msaaInputBoxBounds, foregroundHandle, threadId);
            }

            if ((!skipUia || msaaCaretWasRejectedOutOfBounds)
                && TryReadUiAutomationCaretThrottled(foregroundPhysicalRect, isUserTyping, out var uiaCaret, out var uiaContainerBounds))
            {
                var uiaBox = ResolveValidatedInputBox(uiaContainerBounds, uiaCaret, foregroundPhysicalRect);
                if (!uiaBox.IsEmpty)
                {
                    _lastHydratedUiaWindowHandle = foregroundHandle;
                    _lastHydratedUiaInputBoxPx = uiaBox;
                }

                return BuildProbeResult(uiaCaret, uiaBox, foregroundHandle, threadId);
            }

            _lastHydratedUiaWindowHandle = IntPtr.Zero;
            _lastHydratedUiaInputBoxPx = default;
            return null;
        }
        catch
        {
            return null;
        }
    }

    private CaretProbeResult BuildProbeResult(
        CaretPixelRect caretRect,
        PixelRect focusedInputBoxPx,
        IntPtr foregroundHandle,
        uint foregroundThreadId)
    {
        var (scaleX, scaleY) = ResolveMonitorScaleAtCaret(caretRect);
        var imeCandidateRect = _imeDetector.DetectVisibleCandidateRectNearCaret(
            caretRect,
            foregroundThreadId,
            scaleX,
            scaleY);
        var isNativeCjkImeActive = imeCandidateRect.IsEmpty
            && ImeCandidateWindowDetector.IsNativeCjkImeActive(foregroundHandle, foregroundThreadId);
        return new CaretProbeResult(caretRect, focusedInputBoxPx, imeCandidateRect, isNativeCjkImeActive);
    }

    private static PixelRect ResolveValidatedInputBox(
        PixelRect candidateBoxPx,
        CaretPixelRect caretRect,
        PixelRect foregroundPhysicalRect)
    {
        if (candidateBoxPx.IsEmpty)
        {
            return default;
        }

        var caretBounds = new PixelRect(caretRect.Left, caretRect.Top, caretRect.Right, caretRect.Bottom);
        if (!CaretFollowPositioner.IsCaretInsideBounds(caretBounds, candidateBoxPx, tolerancePx: 48))
        {
            return default;
        }

        if (!foregroundPhysicalRect.IsEmpty
            && candidateBoxPx.Width >= foregroundPhysicalRect.Width - 8
            && candidateBoxPx.Height >= foregroundPhysicalRect.Height - 40)
        {
            return default;
        }

        return candidateBoxPx;
    }

    private PixelRect TryReadFocusedInputBoxFromUiaThrottled(
        IntPtr foregroundHandle,
        CaretPixelRect caretRect,
        PixelRect foregroundPhysicalRect,
        bool isUserTyping)
    {
        var cachedBox = foregroundHandle == _lastHydratedUiaWindowHandle
            ? ResolveValidatedInputBox(_lastHydratedUiaInputBoxPx, caretRect, foregroundPhysicalRect)
            : default;

        if (!isUserTyping)
        {
            return cachedBox;
        }

        var nowMs = Environment.TickCount64;
        if (foregroundHandle == _lastHydratedUiaWindowHandle
            && nowMs - _lastInputBoxUiaTickMs < (long)MinimumInputBoxUiaHydrateInterval.TotalMilliseconds)
        {
            return cachedBox;
        }

        _lastInputBoxUiaTickMs = nowMs;
        _lastHydratedUiaWindowHandle = foregroundHandle;
        _lastHydratedUiaInputBoxPx = default;
        try
        {
            var focused = AutomationElement.FocusedElement;
            if (focused is null)
            {
                return default;
            }

            var info = focused.Current;
            var controlType = info.ControlType;
            if (controlType != ControlType.Edit && controlType != ControlType.ComboBox)
            {
                return default;
            }

            var rect = info.BoundingRectangle;
            if (rect.IsEmpty || rect.Width <= 0 || rect.Height <= 0)
            {
                return default;
            }

            var boxPx = new PixelRect(
                (int)Math.Round(rect.Left),
                (int)Math.Round(rect.Top),
                (int)Math.Round(rect.Right),
                (int)Math.Round(rect.Bottom));
            var validatedBox = ResolveValidatedInputBox(boxPx, caretRect, foregroundPhysicalRect);
            _lastHydratedUiaInputBoxPx = validatedBox;
            return validatedBox;
        }
        catch
        {
            return default;
        }
    }

    private static (double ScaleX, double ScaleY) ResolveMonitorScaleAtCaret(CaretPixelRect caretRect)
    {
        var anchor = new NativeMethods.NativePoint
        {
            X = caretRect.Left + caretRect.Width / 2,
            Y = caretRect.Top + caretRect.Height / 2
        };
        var monitor = NativeMethods.MonitorFromPoint(anchor, NativeMethods.MonitorDefaultToNearest);
        if (monitor != IntPtr.Zero
            && NativeMethods.GetDpiForMonitor(monitor, NativeMethods.MdtEffectiveDpi, out var dpiX, out var dpiY) == 0
            && dpiX >= 48
            && dpiY >= 48)
        {
            return (dpiX / 96.0, dpiY / 96.0);
        }

        return (1.0, 1.0);
    }

    private static bool IsInElevatedWindowBand(IntPtr foregroundHandle)
    {
        try
        {
            return NativeMethods.GetWindowBand(foregroundHandle, out var band)
                && CaretFollowPositioner.ShouldSuppressForWindowBand(band);
        }
        catch
        {
            return false;
        }
    }

    private static bool TryGetForegroundGuiThreadInfo(
        IntPtr foregroundHandle,
        uint foregroundThreadId,
        out NativeMethods.GuiThreadInfo guiInfo)
    {
        var globalInfo = new NativeMethods.GuiThreadInfo
        {
            Size = Marshal.SizeOf<NativeMethods.GuiThreadInfo>()
        };
        if (NativeMethods.GetGUIThreadInfo(0, ref globalInfo))
        {
            var matchesForeground = globalInfo.ActiveWindow == foregroundHandle
                || globalInfo.FocusWindow == foregroundHandle
                || (globalInfo.FocusWindow != IntPtr.Zero && NativeMethods.IsChild(foregroundHandle, globalInfo.FocusWindow))
                || (globalInfo.CaretWindow != IntPtr.Zero && NativeMethods.IsChild(foregroundHandle, globalInfo.CaretWindow));
            if (matchesForeground)
            {
                guiInfo = globalInfo;
                return true;
            }
        }

        var threadInfo = new NativeMethods.GuiThreadInfo
        {
            Size = Marshal.SizeOf<NativeMethods.GuiThreadInfo>()
        };
        if (NativeMethods.GetGUIThreadInfo(foregroundThreadId, ref threadInfo))
        {
            guiInfo = threadInfo;
            return true;
        }

        guiInfo = default;
        return false;
    }

    private static IEnumerable<IntPtr> EnumerateCaretCandidateWindows(IntPtr focusHandle, IntPtr foregroundHandle)
    {
        var yielded = new List<IntPtr>(6);
        var current = focusHandle;
        for (var depth = 0; depth < 5 && current != IntPtr.Zero; depth++)
        {
            if (!yielded.Contains(current))
            {
                yielded.Add(current);
                yield return current;
            }

            if (current == foregroundHandle)
            {
                break;
            }

            current = NativeMethods.GetParent(current);
        }

        if (foregroundHandle != IntPtr.Zero && !yielded.Contains(foregroundHandle))
        {
            yield return foregroundHandle;
        }
    }

    private static PixelRect TryGetPhysicalWindowRect(IntPtr windowHandle)
    {
        if (windowHandle == IntPtr.Zero || !NativeMethods.GetWindowRect(windowHandle, out var nativeRect))
        {
            return default;
        }

        return nativeRect.Right > nativeRect.Left && nativeRect.Bottom > nativeRect.Top
            ? new PixelRect(nativeRect.Left, nativeRect.Top, nativeRect.Right, nativeRect.Bottom)
            : default;
    }

    private static bool TryGetLogicalToPhysicalMapping(
        IntPtr windowHandle,
        out PixelRect logicalWindowRect,
        out PixelRect physicalWindowRect)
    {
        logicalWindowRect = default;
        physicalWindowRect = TryGetPhysicalWindowRect(windowHandle);
        if (physicalWindowRect.IsEmpty)
        {
            return false;
        }

        var windowDpiContext = NativeMethods.GetWindowDpiAwarenessContext(windowHandle);
        if (windowDpiContext == IntPtr.Zero)
        {
            return false;
        }

        var awareness = NativeMethods.GetAwarenessFromDpiAwarenessContext(windowDpiContext);
        if (awareness == NativeMethods.DpiAwarenessPerMonitorAware)
        {
            return false;
        }

        var previousContext = NativeMethods.SetThreadDpiAwarenessContext(windowDpiContext);
        if (previousContext == IntPtr.Zero)
        {
            return false;
        }

        try
        {
            if (!NativeMethods.GetWindowRect(windowHandle, out var rawLogicalRect))
            {
                return false;
            }

            if (rawLogicalRect.Right <= rawLogicalRect.Left || rawLogicalRect.Bottom <= rawLogicalRect.Top)
            {
                return false;
            }

            logicalWindowRect = new PixelRect(
                rawLogicalRect.Left,
                rawLogicalRect.Top,
                rawLogicalRect.Right,
                rawLogicalRect.Bottom);
            return logicalWindowRect != physicalWindowRect;
        }
        finally
        {
            NativeMethods.SetThreadDpiAwarenessContext(previousContext);
        }
    }

    private bool ShouldSkipUiAutomationFallback(IntPtr foregroundHandle)
    {
        _classNameBuffer.Clear();
        var length = NativeMethods.GetClassName(foregroundHandle, _classNameBuffer, _classNameBuffer.Capacity);
        if (length <= 0)
        {
            return false;
        }

        var className = _classNameBuffer.ToString(0, length);
        return string.Equals(className, "Chrome_WidgetWin_1", StringComparison.OrdinalIgnoreCase)
            || string.Equals(className, "Chrome_WidgetWin_0", StringComparison.OrdinalIgnoreCase)
            || FullscreenAppDetector.IsIgnoredShellClass(className);
    }

    private bool TryReadUiAutomationCaretThrottled(
        PixelRect foregroundPhysicalRect,
        bool isUserTyping,
        out CaretPixelRect caretRect,
        out PixelRect focusedContainerBounds)
    {
        caretRect = default;
        focusedContainerBounds = default;
        var nowMs = Environment.TickCount64;
        if (nowMs - _lastUiaProbeTickMs < (long)MinimumUiaProbeInterval.TotalMilliseconds)
        {
            return false;
        }

        _lastUiaProbeTickMs = nowMs;
        return TryReadUiAutomationCaret(foregroundPhysicalRect, isUserTyping, out caretRect, out focusedContainerBounds);
    }

    private bool TryReadWin32Caret(
        NativeMethods.GuiThreadInfo guiInfo,
        PixelRect foregroundPhysicalRect,
        long nowMs,
        bool isUserTyping,
        out CaretPixelRect caretRect)
    {
        caretRect = default;
        if (guiInfo.CaretWindow == IntPtr.Zero)
        {
            return false;
        }

        if (guiInfo.FocusWindow != IntPtr.Zero && guiInfo.CaretWindow != guiInfo.FocusWindow)
        {
            return false;
        }

        if (!NativeMethods.IsWindowVisible(guiInfo.CaretWindow))
        {
            return false;
        }

        var isBlinking = (guiInfo.Flags & NativeMethods.GuiCaretBlinking) != 0;
        if (isBlinking)
        {
            _lastBlinkingCaretWindow = guiInfo.CaretWindow;
            _lastBlinkingTickMs = nowMs;
        }
        else
        {
            var isContinuousCaret = NativeMethods.GetCaretBlinkTime() == uint.MaxValue;
            var recentlyBlinked = guiInfo.CaretWindow == _lastBlinkingCaretWindow
                && _lastBlinkingTickMs != 0
                && (nowMs - _lastBlinkingTickMs) <= (long)BlinkHoldWindow.TotalMilliseconds;
            if (!isContinuousCaret && !isUserTyping && !recentlyBlinked)
            {
                return false;
            }
        }

        var raw = guiInfo.CaretRect;
        var width = raw.Right - raw.Left;
        var height = raw.Bottom - raw.Top;
        if (height <= 0 && width <= 0)
        {
            return false;
        }

        var clientOrigin = new NativeMethods.NativePoint { X = 0, Y = 0 };
        if (!NativeMethods.ClientToScreen(guiInfo.CaretWindow, ref clientOrigin))
        {
            return false;
        }

        var scaleX = 1.0;
        var scaleY = 1.0;
        if (TryGetLogicalToPhysicalMapping(guiInfo.CaretWindow, out var logicalWinRect, out var physicalWinRect))
        {
            scaleX = (double)physicalWinRect.Width / logicalWinRect.Width;
            scaleY = (double)physicalWinRect.Height / logicalWinRect.Height;
        }

        var screenLeft = clientOrigin.X + (int)Math.Round(raw.Left * scaleX);
        var screenTop = clientOrigin.Y + (int)Math.Round(raw.Top * scaleY);
        var scaledWidth = (int)Math.Round(Math.Max(0, width) * scaleX);
        var scaledHeight = (int)Math.Round(Math.Max(0, height) * scaleY);

        if (!TryBuildValidCaretRect(screenLeft, screenTop, scaledWidth, scaledHeight, out var candidate))
        {
            return false;
        }

        if (!foregroundPhysicalRect.IsEmpty
            && !CaretFollowPositioner.IsCaretInsideBounds(
                new PixelRect(candidate.Left, candidate.Top, candidate.Right, candidate.Bottom),
                foregroundPhysicalRect,
                tolerancePx: 48))
        {
            return false;
        }

        caretRect = candidate;
        return true;
    }

    private static bool TryReadMsaaCaret(
        IntPtr windowHandle,
        PixelRect foregroundPhysicalRect,
        bool isUserTyping,
        out CaretPixelRect caretRect,
        out PixelRect focusedLeafBounds,
        out int focusedLeafRole,
        out bool leafWasEmpty,
        out bool rejectedOutOfBounds)
    {
        caretRect = default;
        focusedLeafBounds = default;
        focusedLeafRole = 0;
        leafWasEmpty = true;
        rejectedOutOfBounds = false;
        if (windowHandle == IntPtr.Zero)
        {
            return false;
        }

        var iid = AccessibleInterfaceId;
        var hr = NativeMethods.AccessibleObjectFromWindow(
            windowHandle,
            NativeMethods.ObjIdCaret,
            ref iid,
            out var accessibleObject);

        if (hr != 0 || accessibleObject is null)
        {
            return false;
        }

        int caretState;
        CaretPixelRect candidateRect;
        var hasLogicalMapping = TryGetLogicalToPhysicalMapping(
            windowHandle,
            out var logicalWindowRect,
            out var physicalWindowRect);
        try
        {
            if (accessibleObject is not IAccessible accessible)
            {
                return false;
            }

            caretState = ReadAccessibleInt(accessible.get_accState, 0);
            if ((caretState & (CaretFollowPositioner.MsaaStateInvisible
                | CaretFollowPositioner.MsaaStateOffscreen
                | CaretFollowPositioner.MsaaStateUnavailable)) != 0)
            {
                return false;
            }

            accessible.accLocation(out var left, out var top, out var width, out var height, 0);
            if (hasLogicalMapping && width >= 0 && height > 0)
            {
                var mapped = CaretFollowPositioner.MapLogicalRectToPhysical(
                    new PixelRect(left, top, left + Math.Max(1, width), top + height),
                    logicalWindowRect,
                    physicalWindowRect);
                left = mapped.Left;
                top = mapped.Top;
                width = mapped.Width;
                height = mapped.Height;
            }

            if (!TryBuildValidCaretRect(left, top, width, height, out candidateRect))
            {
                return false;
            }
        }
        catch
        {
            return false;
        }
        finally
        {
            if (Marshal.IsComObject(accessibleObject))
            {
                Marshal.ReleaseComObject(accessibleObject);
            }
        }

        if (TryInspectFocusedMsaaLeaf(windowHandle, out var hasFocusedLeaf, out var leafRole, out var leafState, out var leafBounds))
        {
            if (hasLogicalMapping && !leafBounds.IsEmpty)
            {
                leafBounds = CaretFollowPositioner.MapLogicalRectToPhysical(
                    leafBounds,
                    logicalWindowRect,
                    physicalWindowRect);
            }

            focusedLeafBounds = leafBounds;
            focusedLeafRole = leafRole;
            leafWasEmpty = leafBounds.IsEmpty;
            var caretPixelBounds = new PixelRect(
                candidateRect.Left,
                candidateRect.Top,
                candidateRect.Right,
                candidateRect.Bottom);
            if (!CaretFollowPositioner.IsValidActiveMsaaCaret(
                caretState,
                caretPixelBounds,
                hasFocusedLeaf,
                leafRole,
                leafState,
                leafBounds,
                isUserTyping))
            {
                if (!leafBounds.IsEmpty && !CaretFollowPositioner.IsCaretInsideBounds(caretPixelBounds, leafBounds, tolerancePx: 24))
                {
                    rejectedOutOfBounds = true;
                }

                return false;
            }
        }

        if (!foregroundPhysicalRect.IsEmpty
            && !CaretFollowPositioner.IsCaretInsideBounds(
                new PixelRect(candidateRect.Left, candidateRect.Top, candidateRect.Right, candidateRect.Bottom),
                foregroundPhysicalRect,
                tolerancePx: 48))
        {
            rejectedOutOfBounds = true;
            return false;
        }

        caretRect = candidateRect;
        return true;
    }

    private static bool TryInspectFocusedMsaaLeaf(
        IntPtr windowHandle,
        out bool hasFocusedLeaf,
        out int leafRole,
        out int leafState,
        out PixelRect leafBounds)
    {
        hasFocusedLeaf = false;
        leafRole = 0;
        leafState = 0;
        leafBounds = default;

        var iid = AccessibleInterfaceId;
        var hr = NativeMethods.AccessibleObjectFromWindow(
            windowHandle,
            NativeMethods.ObjIdClient,
            ref iid,
            out var clientObject);
        if (hr != 0 || clientObject is not IAccessible clientAccessible)
        {
            if (clientObject is not null && Marshal.IsComObject(clientObject))
            {
                Marshal.ReleaseComObject(clientObject);
            }

            return false;
        }

        var current = clientAccessible;
        object childId = 0;
        try
        {
            for (var depth = 0; depth < 14; depth++)
            {
                object? nextFocus = null;
                try
                {
                    nextFocus = current.accFocus;
                }
                catch
                {
                    break;
                }

                if (nextFocus is IAccessible nextAccessible)
                {
                    if (!ReferenceEquals(current, clientAccessible) && Marshal.IsComObject(current))
                    {
                        Marshal.ReleaseComObject(current);
                    }

                    current = nextAccessible;
                    childId = 0;
                    hasFocusedLeaf = true;
                    continue;
                }

                if (nextFocus is int focusedChildId && focusedChildId != 0)
                {
                    childId = focusedChildId;
                    hasFocusedLeaf = true;
                }
                else if (nextFocus is int selfChildId && selfChildId == 0)
                {
                    hasFocusedLeaf = true;
                }

                break;
            }

            if (hasFocusedLeaf)
            {
                leafRole = ReadAccessibleInt(current.get_accRole, childId);
                leafState = ReadAccessibleInt(current.get_accState, childId);
                try
                {
                    current.accLocation(out var left, out var top, out var width, out var height, childId);
                    if (width > 0 && height > 0)
                    {
                        leafBounds = new PixelRect(left, top, left + width, top + height);
                    }
                }
                catch
                {
                }
            }

            return true;
        }
        catch
        {
            return false;
        }
        finally
        {
            if (!ReferenceEquals(current, clientAccessible) && Marshal.IsComObject(current))
            {
                Marshal.ReleaseComObject(current);
            }

            if (Marshal.IsComObject(clientObject))
            {
                Marshal.ReleaseComObject(clientObject);
            }
        }
    }

    private static int ReadAccessibleInt(Func<object, object?> getter, object childId)
    {
        try
        {
            var value = getter(childId);
            return value is null ? 0 : Convert.ToInt32(value);
        }
        catch
        {
            return 0;
        }
    }

    private static bool TryReadUiAutomationCaret(
        PixelRect foregroundPhysicalRect,
        bool isUserTyping,
        out CaretPixelRect caretRect,
        out PixelRect focusedContainerBounds)
    {
        caretRect = default;
        focusedContainerBounds = default;
        try
        {
            var focused = AutomationElement.FocusedElement;
            if (focused is null)
            {
                return false;
            }

            var currentInfo = focused.Current;
            if (!currentInfo.HasKeyboardFocus || !currentInfo.IsEnabled || currentInfo.IsOffscreen)
            {
                return false;
            }

            var controlType = currentInfo.ControlType;
            if (controlType != ControlType.Edit
                && controlType != ControlType.Document
                && controlType != ControlType.ComboBox
                && !(isUserTyping && controlType == ControlType.Custom))
            {
                return false;
            }

            if (focused.TryGetCurrentPattern(ValuePattern.Pattern, out var valuePatternObj)
                && valuePatternObj is ValuePattern valuePattern
                && valuePattern.Current.IsReadOnly)
            {
                return false;
            }

            if (!focused.TryGetCurrentPattern(TextPattern.Pattern, out var patternObj)
                || patternObj is not TextPattern textPattern)
            {
                return false;
            }

            var containerRect = currentInfo.BoundingRectangle;
            var containerBounds = !containerRect.IsEmpty && containerRect.Width > 0 && containerRect.Height > 0
                ? new PixelRect(
                    (int)Math.Round(containerRect.Left),
                    (int)Math.Round(containerRect.Top),
                    (int)Math.Round(containerRect.Right),
                    (int)Math.Round(containerRect.Bottom))
                : default;
            focusedContainerBounds = containerBounds;

            var selection = textPattern.GetSelection();
            if (selection is null || selection.Length == 0)
            {
                return false;
            }

            var range = selection[0];
            var rects = range.GetBoundingRectangles();
            if (rects.Length > 0)
            {
                var target = rects[^1];
                var targetLeft = rects.Length > 1 || target.Width > 8.0
                    ? (int)Math.Round(target.Right)
                    : (int)Math.Round(target.Left);
                var targetWidth = rects.Length > 1 || target.Width > 8.0
                    ? 2
                    : (int)Math.Round(target.Width);
                if (!TryBuildValidCaretRect(
                    targetLeft,
                    (int)Math.Round(target.Top),
                    targetWidth,
                    (int)Math.Round(target.Height),
                    out var candidate))
                {
                    return false;
                }

                if (!CaretFollowPositioner.IsCaretInsideBounds(
                    new PixelRect(candidate.Left, candidate.Top, candidate.Right, candidate.Bottom),
                    containerBounds))
                {
                    return false;
                }

                if (!foregroundPhysicalRect.IsEmpty
                    && !CaretFollowPositioner.IsCaretInsideBounds(
                        new PixelRect(candidate.Left, candidate.Top, candidate.Right, candidate.Bottom),
                        foregroundPhysicalRect,
                        tolerancePx: 48))
                {
                    return false;
                }

                caretRect = candidate;
                return true;
            }

            var expanded = range.Clone();
            if (expanded.MoveEndpointByUnit(TextPatternRangeEndpoint.Start, TextUnit.Character, -1) != 0)
            {
                rects = expanded.GetBoundingRectangles();
                if (rects.Length > 0)
                {
                    var last = rects[^1];
                    if (!TryBuildValidCaretRect(
                        (int)Math.Round(last.Right),
                        (int)Math.Round(last.Top),
                        2,
                        (int)Math.Round(last.Height),
                        out var candidate))
                    {
                        return false;
                    }

                    if (!CaretFollowPositioner.IsCaretInsideBounds(
                        new PixelRect(candidate.Left, candidate.Top, candidate.Right, candidate.Bottom),
                        containerBounds))
                    {
                        return false;
                    }

                    if (!foregroundPhysicalRect.IsEmpty
                        && !CaretFollowPositioner.IsCaretInsideBounds(
                            new PixelRect(candidate.Left, candidate.Top, candidate.Right, candidate.Bottom),
                            foregroundPhysicalRect,
                            tolerancePx: 48))
                    {
                        return false;
                    }

                    caretRect = candidate;
                    return true;
                }
            }

            var forwardExpanded = range.Clone();
            if (forwardExpanded.MoveEndpointByUnit(TextPatternRangeEndpoint.End, TextUnit.Character, 1) != 0)
            {
                rects = forwardExpanded.GetBoundingRectangles();
                if (rects.Length > 0)
                {
                    var first = rects[0];
                    if (TryBuildValidCaretRect(
                        (int)Math.Round(first.Left),
                        (int)Math.Round(first.Top),
                        2,
                        (int)Math.Round(first.Height),
                        out var candidate)
                        && CaretFollowPositioner.IsCaretInsideBounds(
                            new PixelRect(candidate.Left, candidate.Top, candidate.Right, candidate.Bottom),
                            containerBounds)
                        && (foregroundPhysicalRect.IsEmpty
                            || CaretFollowPositioner.IsCaretInsideBounds(
                                new PixelRect(candidate.Left, candidate.Top, candidate.Right, candidate.Bottom),
                                foregroundPhysicalRect,
                                tolerancePx: 48)))
                    {
                        caretRect = candidate;
                        return true;
                    }
                }
            }

            if (controlType == ControlType.Edit
                && !containerBounds.IsEmpty
                && containerBounds.Height >= 14
                && containerBounds.Height <= 180)
            {
                var fallbackHeight = Math.Clamp(containerBounds.Height - 12, 16, 36);
                var fallbackTop = containerBounds.Top + (containerBounds.Height - fallbackHeight) / 2;
                var fallbackLeft = containerBounds.Left + 10;
                if (TryBuildValidCaretRect(fallbackLeft, fallbackTop, 2, fallbackHeight, out var emptyBoxCaret)
                    && (foregroundPhysicalRect.IsEmpty
                        || CaretFollowPositioner.IsCaretInsideBounds(
                            new PixelRect(emptyBoxCaret.Left, emptyBoxCaret.Top, emptyBoxCaret.Right, emptyBoxCaret.Bottom),
                            foregroundPhysicalRect,
                            tolerancePx: 48)))
                {
                    caretRect = emptyBoxCaret;
                    return true;
                }
            }

            return false;
        }
        catch
        {
            return false;
        }
    }

    private static bool TryBuildValidCaretRect(
        int left,
        int top,
        int width,
        int height,
        out CaretPixelRect caretRect)
    {
        caretRect = default;
        if (height < 8 || height > 260 || width < 0 || width > 600)
        {
            return false;
        }

        if (left == 0 && top == 0 && width <= 2)
        {
            return false;
        }

        if (left < -16000 || top < -16000 || left > 32000 || top > 32000)
        {
            return false;
        }

        caretRect = new CaretPixelRect(left, top, width, height);
        return true;
    }

    public void Dispose()
    {
        if (_isDisposed)
        {
            return;
        }

        _isDisposed = true;
        if (_caretEventHook != IntPtr.Zero)
        {
            NativeMethods.UnhookWinEvent(_caretEventHook);
            _caretEventHook = IntPtr.Zero;
        }

        if (_caretHideEventHook != IntPtr.Zero)
        {
            NativeMethods.UnhookWinEvent(_caretHideEventHook);
            _caretHideEventHook = IntPtr.Zero;
        }

        if (_focusEventHook != IntPtr.Zero)
        {
            NativeMethods.UnhookWinEvent(_focusEventHook);
            _focusEventHook = IntPtr.Zero;
        }

        try
        {
            _wakeSignal.Set();
        }
        catch
        {
        }

        _workerThread.Join(300);
        _wakeSignal.Dispose();
    }
}
