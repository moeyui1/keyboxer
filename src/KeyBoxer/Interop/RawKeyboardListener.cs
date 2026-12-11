using System.Runtime.InteropServices;
using System.Windows.Interop;
using KeyBoxer.Services;

namespace KeyBoxer.Interop;

public sealed class RawKeyboardListener : IDisposable
{
    private static readonly int HeaderSize = Marshal.SizeOf<NativeMethods.RawInputHeader>();
    private static readonly int KeyboardSize = Marshal.SizeOf<NativeMethods.RawKeyboard>();

    private readonly HwndSource _hwndSource;
    private readonly Action<RawKeyEvent> _onKeyEvent;
    private byte[] _buffer = new byte[128];
    private bool _isRegistered;
    private bool _isDisposed;

    public RawKeyboardListener(HwndSource hwndSource, Action<RawKeyEvent> onKeyEvent)
    {
        _hwndSource = hwndSource;
        _onKeyEvent = onKeyEvent;

        _hwndSource.AddHook(WindowProc);
        RegisterDevice(_hwndSource.Handle);
    }

    private void RegisterDevice(IntPtr windowHandle)
    {
        var devices = new[]
        {
            new NativeMethods.RawInputDevice
            {
                UsagePage = NativeMethods.HidUsagePageGeneric,
                Usage = NativeMethods.HidUsageGenericKeyboard,
                Flags = NativeMethods.RidevInputSink,
                TargetHandle = windowHandle
            }
        };

        _isRegistered = NativeMethods.RegisterRawInputDevices(
            devices,
            (uint)devices.Length,
            (uint)Marshal.SizeOf<NativeMethods.RawInputDevice>());
    }

    private IntPtr WindowProc(IntPtr hwnd, int message, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        if (message == NativeMethods.WmInput && !_isDisposed)
        {
            ProcessRawInput(lParam);
        }

        return IntPtr.Zero;
    }

    private void ProcessRawInput(IntPtr rawInputHandle)
    {
        uint requiredSize = 0;
        var sizeResult = NativeMethods.GetRawInputData(
            rawInputHandle,
            NativeMethods.RidInput,
            null,
            ref requiredSize,
            (uint)HeaderSize);

        if (sizeResult != 0 || requiredSize < HeaderSize + KeyboardSize)
        {
            return;
        }

        if (_buffer.Length < requiredSize)
        {
            _buffer = new byte[requiredSize];
        }

        var bytesRead = NativeMethods.GetRawInputData(
            rawInputHandle,
            NativeMethods.RidInput,
            _buffer,
            ref requiredSize,
            (uint)HeaderSize);

        if (bytesRead == unchecked((uint)-1) || bytesRead < HeaderSize + KeyboardSize)
        {
            return;
        }

        var span = _buffer.AsSpan(0, (int)bytesRead);
        var header = MemoryMarshal.Read<NativeMethods.RawInputHeader>(span);
        if (header.DeviceType != NativeMethods.RimTypeKeyboard)
        {
            return;
        }

        var keyboard = MemoryMarshal.Read<NativeMethods.RawKeyboard>(span[HeaderSize..]);
        var isKeyUp = (keyboard.Flags & NativeMethods.RiKeyBreak) != 0;
        var isE0 = (keyboard.Flags & NativeMethods.RiKeyE0) != 0;
        var isE1 = (keyboard.Flags & NativeMethods.RiKeyE1) != 0;

        _onKeyEvent(new RawKeyEvent(
            MakeCode: keyboard.MakeCode,
            VirtualKey: keyboard.VirtualKey,
            IsKeyUp: isKeyUp,
            IsE0: isE0,
            IsE1: isE1));
    }

    public void Dispose()
    {
        if (_isDisposed)
        {
            return;
        }

        _isDisposed = true;
        _hwndSource.RemoveHook(WindowProc);

        if (_isRegistered)
        {
            var devices = new[]
            {
                new NativeMethods.RawInputDevice
                {
                    UsagePage = NativeMethods.HidUsagePageGeneric,
                    Usage = NativeMethods.HidUsageGenericKeyboard,
                    Flags = NativeMethods.RidevRemove,
                    TargetHandle = IntPtr.Zero
                }
            };

            NativeMethods.RegisterRawInputDevices(
                devices,
                (uint)devices.Length,
                (uint)Marshal.SizeOf<NativeMethods.RawInputDevice>());
            _isRegistered = false;
        }
    }
}
