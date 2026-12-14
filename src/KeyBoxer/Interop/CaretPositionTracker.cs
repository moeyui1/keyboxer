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

internal sealed class CaretPositionTracker : IDisposable
{
    private static readonly uint CurrentProcessId = unchecked((uint)Environment.ProcessId);
    private static readonly TimeSpan MinimumProbeInterval = TimeSpan.FromMilliseconds(90);
    private static readonly TimeSpan ActiveCaretVerifyInterval = TimeSpan.FromMilliseconds(180);
    private static readonly TimeSpan MinimumUiaProbeInterval = TimeSpan.FromMilliseconds(320);
    private static readonly TimeSpan ActiveTypingWindow = TimeSpan.FromMilliseconds(2000);
    private static readonly TimeSpan BlinkHoldWindow = TimeSpan.FromMilliseconds(1200);
    private static readonly Guid AccessibleInterfaceId = typeof(IAccessible).GUID;

    private readonly Action<CaretPixelRect?> _onCaretMeasured;
    private readonly AutoResetEvent _wakeSignal = new(false);
    private readonly StringBuilder _classNameBuffer = new(64);
    private readonly Thread _workerThread;
    private readonly NativeMethods.WinEventDelegate _caretLocationCallback;
    private readonly NativeMethods.WinEventDelegate _caretHideCallback;
    private readonly NativeMethods.WinEventDelegate _focusChangedCallback;

    private IntPtr _caretEventHook;
    private IntPtr _caretHideEventHook;
    private IntPtr _focusEventHook;
    private volatile bool _isDisposed;
    private volatile bool _isTrackingActive;
    private int _pendingSingleProbe;
    private long _lastProbeTickMs;
    private long _lastUiaProbeTickMs;
    private long _lastTypingTickMs;
    private IntPtr _lastBlinkingCaretWindow;
    private long _lastBlinkingTickMs;

    public CaretPositionTracker(Action<CaretPixelRect?> onCaretMeasured)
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
            var caretRect = ProbeForegroundCaret();
            if (!_isDisposed)
            {
                _onCaretMeasured(caretRect);
            }
        }
    }

    private CaretPixelRect? ProbeForegroundCaret()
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

            var guiInfo = new NativeMethods.GuiThreadInfo
            {
                Size = Marshal.SizeOf<NativeMethods.GuiThreadInfo>()
            };
            var hasGuiInfo = NativeMethods.GetGUIThreadInfo(threadId, ref guiInfo);
            var nowMs = Environment.TickCount64;
            var lastTypingMs = Volatile.Read(ref _lastTypingTickMs);
            var isUserTyping = lastTypingMs != 0 && (nowMs - lastTypingMs) <= (long)ActiveTypingWindow.TotalMilliseconds;

            if (hasGuiInfo && TryReadWin32Caret(guiInfo, nowMs, isUserTyping, out var win32Caret))
            {
                return win32Caret;
            }

            var focusHandle = hasGuiInfo && guiInfo.FocusWindow != IntPtr.Zero
                ? guiInfo.FocusWindow
                : foregroundHandle;

            if (TryReadMsaaCaret(focusHandle, isUserTyping, out var msaaCaret))
            {
                return msaaCaret;
            }

            if (focusHandle != foregroundHandle && TryReadMsaaCaret(foregroundHandle, isUserTyping, out msaaCaret))
            {
                return msaaCaret;
            }

            if (!ShouldSkipUiAutomationFallback(foregroundHandle) && TryReadUiAutomationCaretThrottled(isUserTyping, out var uiaCaret))
            {
                return uiaCaret;
            }

            return null;
        }
        catch
        {
            return null;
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

    private bool TryReadUiAutomationCaretThrottled(bool isUserTyping, out CaretPixelRect caretRect)
    {
        caretRect = default;
        var nowMs = Environment.TickCount64;
        if (nowMs - _lastUiaProbeTickMs < (long)MinimumUiaProbeInterval.TotalMilliseconds)
        {
            return false;
        }

        _lastUiaProbeTickMs = nowMs;
        return TryReadUiAutomationCaret(isUserTyping, out caretRect);
    }

    private bool TryReadWin32Caret(
        NativeMethods.GuiThreadInfo guiInfo,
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

        var topLeft = new NativeMethods.NativePoint { X = raw.Left, Y = raw.Top };
        if (!NativeMethods.ClientToScreen(guiInfo.CaretWindow, ref topLeft))
        {
            return false;
        }

        return TryBuildValidCaretRect(topLeft.X, topLeft.Y, Math.Max(0, width), Math.Max(0, height), out caretRect);
    }

    private static bool TryReadMsaaCaret(IntPtr windowHandle, bool isUserTyping, out CaretPixelRect caretRect)
    {
        caretRect = default;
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
                return false;
            }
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

    private static bool TryReadUiAutomationCaret(bool isUserTyping, out CaretPixelRect caretRect)
    {
        caretRect = default;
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

            var selection = textPattern.GetSelection();
            if (selection is null || selection.Length == 0)
            {
                return false;
            }

            var range = selection[0];
            var rects = range.GetBoundingRectangles();
            if (rects.Length > 0)
            {
                var first = rects[0];
                if (!TryBuildValidCaretRect(
                    (int)Math.Round(first.Left),
                    (int)Math.Round(first.Top),
                    (int)Math.Round(first.Width),
                    (int)Math.Round(first.Height),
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
                            containerBounds))
                    {
                        caretRect = candidate;
                        return true;
                    }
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
