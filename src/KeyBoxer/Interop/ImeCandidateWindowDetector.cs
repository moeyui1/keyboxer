using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows.Automation;
using KeyBoxer.Services;

namespace KeyBoxer.Interop;

internal sealed class ImeCandidateWindowDetector
{
    private static readonly TimeSpan TextInputHostCacheRefreshInterval = TimeSpan.FromSeconds(5);
    private static readonly TimeSpan MinimumTextInputUiaInterval = TimeSpan.FromMilliseconds(110);

    private readonly StringBuilder _classNameBuffer = new(128);
    private readonly List<IntPtr> _cachedTextInputCoreWindows = new(4);
    private long _lastTextInputHostScanTickMs;
    private long _lastTextInputUiaTickMs;
    private PixelRect _lastTextInputCandidateRect;

    public static bool IsCjkKeyboardLayout(IntPtr keyboardLayoutHandle)
    {
        var langId = unchecked((int)(keyboardLayoutHandle.ToInt64() & 0xFFFF));
        var primaryLang = langId & 0x3FF;
        return primaryLang is 0x04 or 0x11 or 0x12;
    }

    public static bool IsKnownImeCandidateClass(string className)
    {
        if (string.IsNullOrWhiteSpace(className))
        {
            return false;
        }

        return className.Equals("Microsoft.IME.UIManager.CandidateWindow.Host", StringComparison.OrdinalIgnoreCase)
            || className.Equals("CiceroUIWndFrame", StringComparison.OrdinalIgnoreCase)
            || className.Equals("MSCTFIME UI", StringComparison.OrdinalIgnoreCase)
            || className.Contains("CandidateWindow", StringComparison.OrdinalIgnoreCase)
            || className.Contains("CandidateWnd", StringComparison.OrdinalIgnoreCase)
            || className.Contains("CandidateView", StringComparison.OrdinalIgnoreCase)
            || className.Contains("CandidateList", StringComparison.OrdinalIgnoreCase)
            || className.Contains("IME_Candidate", StringComparison.OrdinalIgnoreCase)
            || className.StartsWith("SoPY_Comp", StringComparison.OrdinalIgnoreCase)
            || className.StartsWith("Sogou_Candidate", StringComparison.OrdinalIgnoreCase)
            || className.StartsWith("SG_Candidate", StringComparison.OrdinalIgnoreCase)
            || className.StartsWith("SogouPY", StringComparison.OrdinalIgnoreCase)
            || className.StartsWith("Weasel", StringComparison.OrdinalIgnoreCase)
            || className.StartsWith("WeType", StringComparison.OrdinalIgnoreCase)
            || className.StartsWith("WxIME", StringComparison.OrdinalIgnoreCase)
            || className.StartsWith("QQPinyin", StringComparison.OrdinalIgnoreCase)
            || className.StartsWith("QQPY", StringComparison.OrdinalIgnoreCase)
            || className.StartsWith("BaiduIME", StringComparison.OrdinalIgnoreCase)
            || className.StartsWith("BD_IME", StringComparison.OrdinalIgnoreCase);
    }

    public static bool IsNativeCjkImeActive(IntPtr foregroundHandle, uint foregroundThreadId)
    {
        if (foregroundHandle == IntPtr.Zero || foregroundThreadId == 0)
        {
            return false;
        }

        var layout = NativeMethods.GetKeyboardLayout(foregroundThreadId);
        if (!IsCjkKeyboardLayout(layout))
        {
            return false;
        }

        var imeWindow = NativeMethods.ImmGetDefaultIMEWnd(foregroundHandle);
        if (imeWindow == IntPtr.Zero)
        {
            return false;
        }

        var gotOpen = NativeMethods.SendMessageTimeout(
            imeWindow,
            NativeMethods.WmImeControl,
            new IntPtr(NativeMethods.ImcGetOpenStatus),
            IntPtr.Zero,
            NativeMethods.SmtoAbortIfHung,
            35,
            out var openStatus) != IntPtr.Zero;
        if (!gotOpen || openStatus == IntPtr.Zero)
        {
            return false;
        }

        var gotConversion = NativeMethods.SendMessageTimeout(
            imeWindow,
            NativeMethods.WmImeControl,
            new IntPtr(NativeMethods.ImcGetConversionMode),
            IntPtr.Zero,
            NativeMethods.SmtoAbortIfHung,
            35,
            out var conversionMode) != IntPtr.Zero;
        return gotConversion && (conversionMode.ToInt64() & NativeMethods.ImeCmodeNative) != 0;
    }

    public PixelRect DetectVisibleCandidateRectNearCaret(
        CaretPixelRect caretRect,
        uint foregroundThreadId,
        double monitorScaleX,
        double monitorScaleY)
    {
        var safeScaleX = monitorScaleX > 0.1 ? monitorScaleX : 1.0;
        var safeScaleY = monitorScaleY > 0.1 ? monitorScaleY : 1.0;

        var win32Candidate = FindVisibleWin32ImeCandidateWindow(caretRect, safeScaleX, safeScaleY);
        if (!win32Candidate.IsEmpty)
        {
            return win32Candidate;
        }

        var layout = foregroundThreadId != 0 ? NativeMethods.GetKeyboardLayout(foregroundThreadId) : IntPtr.Zero;
        if (!IsCjkKeyboardLayout(layout))
        {
            _lastTextInputCandidateRect = default;
            return default;
        }

        return FindVisibleTextInputHostCandidateRectThrottled(caretRect, safeScaleX, safeScaleY);
    }

    private PixelRect FindVisibleWin32ImeCandidateWindow(
        CaretPixelRect caretRect,
        double scaleX,
        double scaleY)
    {
        var current = IntPtr.Zero;
        var visited = 0;
        while (visited < 400 && (current = NativeMethods.FindWindowEx(IntPtr.Zero, current, null, null)) != IntPtr.Zero)
        {
            visited++;
            if (!NativeMethods.IsWindowVisible(current))
            {
                continue;
            }

            _classNameBuffer.Clear();
            var length = NativeMethods.GetClassName(current, _classNameBuffer, _classNameBuffer.Capacity);
            if (length <= 0)
            {
                continue;
            }

            var className = _classNameBuffer.ToString(0, length);
            if (!IsKnownImeCandidateClass(className))
            {
                continue;
            }

            if (NativeMethods.DwmGetWindowAttribute(current, NativeMethods.DwmwaCloaked, out int cloaked, sizeof(int)) == 0
                && cloaked != 0)
            {
                continue;
            }

            var rect = TryGetVisibleWindowFrame(current);
            if (IsPlausibleCandidateRectNearCaret(rect, caretRect, scaleX, scaleY))
            {
                return rect;
            }
        }

        return default;
    }

    private PixelRect FindVisibleTextInputHostCandidateRectThrottled(
        CaretPixelRect caretRect,
        double scaleX,
        double scaleY)
    {
        var nowMs = Environment.TickCount64;
        if (nowMs - _lastTextInputUiaTickMs < (long)MinimumTextInputUiaInterval.TotalMilliseconds)
        {
            return IsPlausibleCandidateRectNearCaret(_lastTextInputCandidateRect, caretRect, scaleX, scaleY)
                ? _lastTextInputCandidateRect
                : default;
        }

        _lastTextInputUiaTickMs = nowMs;
        RefreshTextInputHostCacheIfNeeded(nowMs);
        if (_cachedTextInputCoreWindows.Count == 0)
        {
            _lastTextInputCandidateRect = default;
            return default;
        }

        foreach (var coreWindow in _cachedTextInputCoreWindows)
        {
            if (!NativeMethods.IsWindowVisible(coreWindow))
            {
                continue;
            }

            var hostRect = TryGetVisibleWindowFrame(coreWindow);
            if (!hostRect.IsEmpty
                && !CaretFollowPositioner.IsCaretInsideBounds(
                    new PixelRect(caretRect.Left, caretRect.Top, caretRect.Right, caretRect.Bottom),
                    hostRect,
                    tolerancePx: 32))
            {
                continue;
            }

            var candidateRect = TryFindCandidateRectInCoreWindowUia(coreWindow, hostRect, caretRect, scaleX, scaleY);
            if (!candidateRect.IsEmpty)
            {
                _lastTextInputCandidateRect = candidateRect;
                return candidateRect;
            }
        }

        _lastTextInputCandidateRect = default;
        return default;
    }

    private void RefreshTextInputHostCacheIfNeeded(long nowMs)
    {
        if (_cachedTextInputCoreWindows.Count > 0
            && nowMs - _lastTextInputHostScanTickMs < (long)TextInputHostCacheRefreshInterval.TotalMilliseconds)
        {
            return;
        }

        _lastTextInputHostScanTickMs = nowMs;
        _cachedTextInputCoreWindows.Clear();

        var textInputPids = new HashSet<uint>();
        try
        {
            foreach (var process in Process.GetProcessesByName("TextInputHost"))
            {
                using (process)
                {
                    textInputPids.Add(unchecked((uint)process.Id));
                }
            }
        }
        catch
        {
            return;
        }

        if (textInputPids.Count == 0)
        {
            return;
        }

        var current = IntPtr.Zero;
        var visited = 0;
        while (visited < 500 && (current = NativeMethods.FindWindowEx(IntPtr.Zero, current, "Windows.UI.Core.CoreWindow", null)) != IntPtr.Zero)
        {
            visited++;
            NativeMethods.GetWindowThreadProcessId(current, out var pid);
            if (textInputPids.Contains(pid))
            {
                _cachedTextInputCoreWindows.Add(current);
            }
        }
    }

    private static PixelRect TryFindCandidateRectInCoreWindowUia(
        IntPtr coreWindowHandle,
        PixelRect hostRect,
        CaretPixelRect caretRect,
        double scaleX,
        double scaleY)
    {
        try
        {
            var root = AutomationElement.FromHandle(coreWindowHandle);
            if (root is null)
            {
                return default;
            }

            var firstChild = TreeWalker.RawViewWalker.GetFirstChild(root);
            if (firstChild is null)
            {
                return default;
            }

            var firstAutoId = firstChild.Current.AutomationId ?? string.Empty;
            if (firstAutoId.Contains("FloatingSuggestionUI", StringComparison.OrdinalIgnoreCase)
                || firstAutoId.Equals("SettingFlyout", StringComparison.OrdinalIgnoreCase)
                || firstAutoId.Equals("MicrophoneButton", StringComparison.OrdinalIgnoreCase))
            {
                return default;
            }

            return SearchSubtreeForCandidateRect(firstChild, hostRect, caretRect, scaleX, scaleY, depth: 0);
        }
        catch
        {
            return default;
        }
    }

    private static PixelRect SearchSubtreeForCandidateRect(
        AutomationElement? startElement,
        PixelRect hostRect,
        CaretPixelRect caretRect,
        double scaleX,
        double scaleY,
        int depth)
    {
        if (startElement is null || depth > 3)
        {
            return default;
        }

        var bestRect = default(PixelRect);
        var current = startElement;
        var siblingCount = 0;
        while (current is not null && siblingCount < 16)
        {
            siblingCount++;
            try
            {
                var info = current.Current;
                if (!info.IsOffscreen)
                {
                    var bounds = info.BoundingRectangle;
                    if (!bounds.IsEmpty && bounds.Width > 0 && bounds.Height > 0)
                    {
                        var candidateRect = new PixelRect(
                            (int)Math.Round(bounds.Left),
                            (int)Math.Round(bounds.Top),
                            (int)Math.Round(bounds.Right),
                            (int)Math.Round(bounds.Bottom));
                        var isFullHost = !hostRect.IsEmpty
                            && candidateRect.Width >= hostRect.Width - 20
                            && candidateRect.Height >= hostRect.Height - 20;
                        if (!isFullHost && IsPlausibleCandidateRectNearCaret(candidateRect, caretRect, scaleX, scaleY))
                        {
                            var autoId = info.AutomationId ?? string.Empty;
                            var className = info.ClassName ?? string.Empty;
                            var name = info.Name ?? string.Empty;
                            var looksLikeCandidate = info.ControlType == ControlType.List
                                || info.ControlType == ControlType.Window
                                || info.ControlType == ControlType.Pane
                                || info.ControlType == ControlType.Group
                                || autoId.Contains("Candidate", StringComparison.OrdinalIgnoreCase)
                                || className.Contains("Candidate", StringComparison.OrdinalIgnoreCase)
                                || name.Contains("Candidate", StringComparison.OrdinalIgnoreCase)
                                || name.Contains("候选", StringComparison.Ordinal);
                            if (looksLikeCandidate)
                            {
                                return candidateRect;
                            }

                            if (bestRect.IsEmpty)
                            {
                                bestRect = candidateRect;
                            }
                        }
                    }

                    if (depth < 3)
                    {
                        var nested = SearchSubtreeForCandidateRect(
                            TreeWalker.RawViewWalker.GetFirstChild(current),
                            hostRect,
                            caretRect,
                            scaleX,
                            scaleY,
                            depth + 1);
                        if (!nested.IsEmpty)
                        {
                            return nested;
                        }
                    }
                }
            }
            catch
            {
            }

            try
            {
                current = TreeWalker.RawViewWalker.GetNextSibling(current);
            }
            catch
            {
                break;
            }
        }

        return bestRect;
    }

    private static PixelRect TryGetVisibleWindowFrame(IntPtr windowHandle)
    {
        if (NativeMethods.DwmGetWindowAttribute(
            windowHandle,
            NativeMethods.DwmwaExtendedFrameBounds,
            out NativeMethods.NativeRect frameRect,
            Marshal.SizeOf<NativeMethods.NativeRect>()) == 0
            && frameRect.Right > frameRect.Left
            && frameRect.Bottom > frameRect.Top)
        {
            return new PixelRect(frameRect.Left, frameRect.Top, frameRect.Right, frameRect.Bottom);
        }

        if (NativeMethods.GetWindowRect(windowHandle, out var rawRect)
            && rawRect.Right > rawRect.Left
            && rawRect.Bottom > rawRect.Top)
        {
            return new PixelRect(rawRect.Left, rawRect.Top, rawRect.Right, rawRect.Bottom);
        }

        return default;
    }

    private static bool IsPlausibleCandidateRectNearCaret(
        PixelRect rect,
        CaretPixelRect caretRect,
        double scaleX,
        double scaleY)
    {
        if (rect.IsEmpty)
        {
            return false;
        }

        var widthDip = rect.Width / scaleX;
        var heightDip = rect.Height / scaleY;
        if (widthDip < 40.0 || widthDip > 1200.0 || heightDip < 18.0 || heightDip > 420.0)
        {
            return false;
        }

        var verticalGapPx = rect.Bottom <= caretRect.Top
            ? caretRect.Top - rect.Bottom
            : rect.Top >= caretRect.Bottom
                ? rect.Top - caretRect.Bottom
                : 0;
        if (verticalGapPx > 240.0 * scaleY)
        {
            return false;
        }

        var horizontalGapPx = rect.Right < caretRect.Left
            ? caretRect.Left - rect.Right
            : rect.Left > caretRect.Right
                ? rect.Left - caretRect.Right
                : 0;
        return horizontalGapPx <= 480.0 * scaleX;
    }
}
