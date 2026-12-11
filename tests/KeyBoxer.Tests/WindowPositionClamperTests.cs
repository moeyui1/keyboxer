using KeyBoxer.Services;
using Xunit;

namespace KeyBoxer.Tests;

public sealed class WindowPositionClamperTests
{
    private static readonly ScreenRect PrimaryScreen = new(0, 0, 1920, 1040);
    private static readonly ScreenRect SecondaryScreen = new(1920, 0, 1920, 1080);

    [Fact]
    public void GetDefaultPosition_CentersHorizontallyAtTopMargin()
    {
        var point = WindowPositionClamper.GetDefaultPosition(PrimaryScreen, windowWidth: 100, windowHeight: 50);

        Assert.Equal(910.0, point.Left, precision: 5);
        Assert.Equal(24.0, point.Top, precision: 5);
    }

    [Fact]
    public void Clamp_KeepsPositionOnSecondaryMonitorWhenVisible()
    {
        var desired = new WindowPoint(2500, 120);
        var clamped = WindowPositionClamper.Clamp(
            desired,
            windowWidth: 100,
            windowHeight: 50,
            [PrimaryScreen, SecondaryScreen],
            PrimaryScreen);

        Assert.Equal(desired, clamped);
    }

    [Fact]
    public void Clamp_PullsPartiallyOffscreenWindowInsideMonitorBounds()
    {
        var desired = new WindowPoint(-40, 1010);
        var clamped = WindowPositionClamper.Clamp(
            desired,
            windowWidth: 100,
            windowHeight: 50,
            [PrimaryScreen],
            PrimaryScreen);

        Assert.Equal(0.0, clamped.Left, precision: 5);
        Assert.Equal(990.0, clamped.Top, precision: 5);
    }

    [Fact]
    public void Clamp_PullsDisconnectedMonitorPositionOntoPrimaryMonitor()
    {
        var desired = new WindowPoint(3200, 200);
        var clamped = WindowPositionClamper.Clamp(
            desired,
            windowWidth: 100,
            windowHeight: 50,
            [PrimaryScreen],
            PrimaryScreen);

        Assert.Equal(1820.0, clamped.Left, precision: 5);
        Assert.Equal(200.0, clamped.Top, precision: 5);
    }
}
