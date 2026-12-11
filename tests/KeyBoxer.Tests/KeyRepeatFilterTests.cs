using KeyBoxer.Services;
using Xunit;

namespace KeyBoxer.Tests;

public sealed class KeyRepeatFilterTests
{
    [Fact]
    public void ProcessEvent_ByDefaultIgnoresConsecutiveRepeatedSameKeySuchAsSpace()
    {
        var filter = new KeyRepeatFilter();
        var spaceDown = new RawKeyEvent(MakeCode: 0x39, VirtualKey: 0x20, IsKeyUp: false, IsE0: false, IsE1: false);
        var spaceUp = spaceDown with { IsKeyUp = true };
        var keyADown = new RawKeyEvent(MakeCode: 0x1E, VirtualKey: 0x41, IsKeyUp: false, IsE0: false, IsE1: false);
        var keyAUp = keyADown with { IsKeyUp = true };

        Assert.True(filter.ProcessEvent(spaceDown, TimeSpan.FromMilliseconds(100)));
        Assert.False(filter.ProcessEvent(spaceUp, TimeSpan.FromMilliseconds(140)));
        Assert.False(filter.ProcessEvent(spaceDown, TimeSpan.FromMilliseconds(200)));
        Assert.False(filter.ProcessEvent(spaceUp, TimeSpan.FromMilliseconds(240)));
        Assert.False(filter.ProcessEvent(spaceDown, TimeSpan.FromMilliseconds(300)));
        Assert.False(filter.ProcessEvent(spaceUp, TimeSpan.FromMilliseconds(340)));

        Assert.True(filter.ProcessEvent(keyADown, TimeSpan.FromMilliseconds(400)));
        Assert.False(filter.ProcessEvent(keyAUp, TimeSpan.FromMilliseconds(440)));
        Assert.True(filter.ProcessEvent(spaceDown, TimeSpan.FromMilliseconds(500)));
    }

    [Fact]
    public void ProcessEvent_WhenRepeatedSameKeyAllowed_CountsAfterReleaseButStillFiltersHoldAutoRepeat()
    {
        var filter = new KeyRepeatFilter(ignoreRepeatedSameKey: false);
        var spaceDown = new RawKeyEvent(MakeCode: 0x39, VirtualKey: 0x20, IsKeyUp: false, IsE0: false, IsE1: false);
        var spaceUp = spaceDown with { IsKeyUp = true };

        Assert.True(filter.ProcessEvent(spaceDown, TimeSpan.FromMilliseconds(100)));
        Assert.False(filter.ProcessEvent(spaceDown, TimeSpan.FromMilliseconds(400)));
        Assert.False(filter.ProcessEvent(spaceDown, TimeSpan.FromMilliseconds(430)));
        Assert.False(filter.ProcessEvent(spaceUp, TimeSpan.FromMilliseconds(500)));
        Assert.True(filter.ProcessEvent(spaceDown, TimeSpan.FromMilliseconds(600)));
    }

    [Fact]
    public void ProcessEvent_DistinguishesExtendedKeysWithSameMakeCode()
    {
        var filter = new KeyRepeatFilter();
        var leftCtrlDown = new RawKeyEvent(MakeCode: 0x1D, VirtualKey: 0x11, IsKeyUp: false, IsE0: false, IsE1: false);
        var rightCtrlDown = new RawKeyEvent(MakeCode: 0x1D, VirtualKey: 0x11, IsKeyUp: false, IsE0: true, IsE1: false);
        var pausePrefixDown = new RawKeyEvent(MakeCode: 0x1D, VirtualKey: 0x13, IsKeyUp: false, IsE0: false, IsE1: true);

        Assert.True(filter.ProcessEvent(leftCtrlDown, TimeSpan.FromMilliseconds(100)));
        Assert.True(filter.ProcessEvent(rightCtrlDown, TimeSpan.FromMilliseconds(120)));
        Assert.True(filter.ProcessEvent(pausePrefixDown, TimeSpan.FromMilliseconds(140)));
        Assert.Equal(3, filter.ActivePressedCount);
    }

    [Fact]
    public void ProcessEvent_RecoversWhenKeyUpIsLostPastTimeout()
    {
        var filter = new KeyRepeatFilter(TimeSpan.FromSeconds(1.5), ignoreRepeatedSameKey: false);
        var keyDown = new RawKeyEvent(MakeCode: 0x39, VirtualKey: 0x20, IsKeyUp: false, IsE0: false, IsE1: false);

        Assert.True(filter.ProcessEvent(keyDown, TimeSpan.FromSeconds(1.0)));
        Assert.False(filter.ProcessEvent(keyDown, TimeSpan.FromSeconds(2.0)));
        Assert.True(filter.ProcessEvent(keyDown, TimeSpan.FromSeconds(3.6)));
    }

    [Fact]
    public void ProcessEvent_FallsBackToVirtualKeyWhenMakeCodeIsZero()
    {
        var filter = new KeyRepeatFilter(ignoreRepeatedSameKey: false);
        var virtualDown = new RawKeyEvent(MakeCode: 0, VirtualKey: 0x42, IsKeyUp: false, IsE0: false, IsE1: false);
        var virtualUp = virtualDown with { IsKeyUp = true };

        Assert.True(filter.ProcessEvent(virtualDown, TimeSpan.FromMilliseconds(50)));
        Assert.False(filter.ProcessEvent(virtualDown, TimeSpan.FromMilliseconds(80)));
        Assert.False(filter.ProcessEvent(virtualUp, TimeSpan.FromMilliseconds(120)));
        Assert.True(filter.ProcessEvent(virtualDown, TimeSpan.FromMilliseconds(150)));
    }

    [Fact]
    public void ProcessEvent_IgnoresOverrunAndEmptyPackets()
    {
        var filter = new KeyRepeatFilter();
        var overrun = new RawKeyEvent(MakeCode: 0x2A, VirtualKey: KeyRepeatFilter.OverrunVirtualKey, IsKeyUp: false, IsE0: false, IsE1: false);
        var empty = new RawKeyEvent(MakeCode: 0, VirtualKey: 0, IsKeyUp: false, IsE0: false, IsE1: false);

        Assert.False(filter.ProcessEvent(overrun, TimeSpan.FromMilliseconds(10)));
        Assert.False(filter.ProcessEvent(empty, TimeSpan.FromMilliseconds(20)));
        Assert.Equal(0, filter.ActivePressedCount);
    }

    [Fact]
    public void Reset_ClearsHeldKeyState()
    {
        var filter = new KeyRepeatFilter();
        var keyDown = new RawKeyEvent(MakeCode: 0x1E, VirtualKey: 0x41, IsKeyUp: false, IsE0: false, IsE1: false);

        Assert.True(filter.ProcessEvent(keyDown, TimeSpan.FromMilliseconds(10)));
        Assert.Equal(1, filter.ActivePressedCount);

        filter.Reset();

        Assert.Equal(0, filter.ActivePressedCount);
        Assert.True(filter.ProcessEvent(keyDown, TimeSpan.FromMilliseconds(20)));
    }
}
