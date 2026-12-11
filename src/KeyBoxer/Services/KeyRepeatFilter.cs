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
    private PhysicalKeyId? _lastCountedKeyId;

    public KeyRepeatFilter(TimeSpan? stuckKeyTimeout = null, bool ignoreRepeatedSameKey = true)
    {
        _stuckKeyTimeout = stuckKeyTimeout ?? TimeSpan.FromSeconds(1.5);
        IgnoreRepeatedSameKey = ignoreRepeatedSameKey;
    }

    public int ActivePressedCount => _pressedKeys.Count;
    public bool IgnoreRepeatedSameKey { get; set; }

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
            if (elapsed <= _stuckKeyTimeout)
            {
                return false;
            }

            return AcceptFreshKeyPress(keyId);
        }

        _pressedKeys[keyId] = timestamp;
        return AcceptFreshKeyPress(keyId);
    }

    public void Reset()
    {
        _pressedKeys.Clear();
        _lastCountedKeyId = null;
    }

    private bool AcceptFreshKeyPress(PhysicalKeyId keyId)
    {
        if (IgnoreRepeatedSameKey && _lastCountedKeyId.HasValue && _lastCountedKeyId.Value == keyId)
        {
            return false;
        }

        _lastCountedKeyId = keyId;
        return true;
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
