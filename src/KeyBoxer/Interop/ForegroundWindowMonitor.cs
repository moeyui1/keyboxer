namespace KeyBoxer.Interop;

internal sealed class ForegroundWindowMonitor : IDisposable
{
    private readonly Action _onForegroundChanged;
    private readonly NativeMethods.WinEventDelegate _eventCallback;
    private IntPtr _hookHandle;
    private bool _isDisposed;

    public ForegroundWindowMonitor(Action onForegroundChanged)
    {
        _onForegroundChanged = onForegroundChanged;
        _eventCallback = HandleWinEvent;
        _hookHandle = NativeMethods.SetWinEventHook(
            NativeMethods.EventSystemForeground,
            NativeMethods.EventSystemForeground,
            IntPtr.Zero,
            _eventCallback,
            0,
            0,
            NativeMethods.WinEventOutOfContext);
    }

    private void HandleWinEvent(
        IntPtr hWinEventHook,
        uint eventType,
        IntPtr hwnd,
        int idObject,
        int idChild,
        uint dwEventThread,
        uint dwmsEventTime)
    {
        if (_isDisposed || eventType != NativeMethods.EventSystemForeground)
        {
            return;
        }

        _onForegroundChanged();
    }

    public void Dispose()
    {
        if (_isDisposed)
        {
            return;
        }

        _isDisposed = true;
        if (_hookHandle != IntPtr.Zero)
        {
            NativeMethods.UnhookWinEvent(_hookHandle);
            _hookHandle = IntPtr.Zero;
        }
    }
}
