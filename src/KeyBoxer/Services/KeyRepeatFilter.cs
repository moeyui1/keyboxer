namespace KeyBoxer.Services;

public readonly record struct RawKeyEvent(
    ushort MakeCode,
    ushort VirtualKey,
    bool IsKeyUp,
    bool IsE0,
    bool IsE1);

public sealed class KeyRepeatFilter
{
    public const ushort OverrunVirtualKey = 0xFF;

    private readonly record struct PhysicalKeyId(
        ushort MakeCode,
        bool IsE0,
        bool IsE1,
        ushort FallbackVirtualKey);

    private readonly Dictionary<PhysicalKeyId, TimeSpan> _pressedKeys = new();
    private readonly TimeSpan _stuckKeyTimeout;

    public KeyRepeatFilter(TimeSpan? stuckKeyTimeout = null)
    {
        _stuckKeyTimeout = stuckKeyTimeout ?? TimeSpan.FromSeconds(1.5);
    }

    public int ActivePressedCount => _pressedKeys.Count;

    public bool ProcessEvent(RawKeyEvent keyEvent, TimeSpan timestamp)
    {
        if (keyEvent.VirtualKey == OverrunVirtualKey)
        {
            return false;
        }

        if (keyEvent.MakeCode == 0 && keyEvent.VirtualKey == 0)
        {
            return false;
        }

        var keyId = CreatePhysicalKeyId(keyEvent);

        if (keyEvent.IsKeyUp)
        {
            _pressedKeys.Remove(keyId);
            return false;
        }

        if (_pressedKeys.TryGetValue(keyId, out var lastEventTime))
        {
            var elapsed = timestamp - lastEventTime;
            _pressedKeys[keyId] = timestamp;
            return elapsed > _stuckKeyTimeout;
        }

        _pressedKeys[keyId] = timestamp;
        return true;
    }

    public void Reset()
    {
        _pressedKeys.Clear();
    }

    private static PhysicalKeyId CreatePhysicalKeyId(RawKeyEvent keyEvent)
    {
        if (keyEvent.MakeCode != 0)
        {
            return new PhysicalKeyId(keyEvent.MakeCode, keyEvent.IsE0, keyEvent.IsE1, 0);
        }

        return new PhysicalKeyId(0, false, false, keyEvent.VirtualKey);
    }
}
