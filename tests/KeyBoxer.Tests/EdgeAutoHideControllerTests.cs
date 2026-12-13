using KeyBoxer.Models;
using KeyBoxer.Services;
using Xunit;

namespace KeyBoxer.Tests;

public sealed class EdgeAutoHideControllerTests
{
    private static readonly ScreenRect PrimaryScreen = new(0, 0, 1920, 1080);

    [Theory]
    [InlineData(0, 300, DockedScreenEdge.Left)]
    [InlineData(1780, 300, DockedScreenEdge.Right)]
    [InlineData(800, 0, DockedScreenEdge.Top)]
    [InlineData(800, 1040, DockedScreenEdge.Bottom)]
    [InlineData(800, 300, DockedScreenEdge.None)]
    [InlineData(1780, 0, DockedScreenEdge.Right)]
    [InlineData(0, 1040, DockedScreenEdge.Left)]
    public void DetectDockedEdge_IdentifiesAllEdgesCenterAndHorizontalPriorityInCorners(
        double left,
        double top,
        DockedScreenEdge expected)
    {
        var edge = EdgeAutoHideController.DetectDockedEdge(
            new WindowPoint(left, top),
            capsuleWidth: 140,
            capsuleHeight: 40,
            PrimaryScreen);

        Assert.Equal(expected, edge);
    }

    [Fact]
    public void FindOwningWorkArea_SelectsMonitorWithLargestOverlap()
    {
        var secondary = new ScreenRect(1920, 0, 1920, 1080);
        var owner = EdgeAutoHideController.FindOwningWorkArea(
            new WindowPoint(3700, 200),
            140,
            40,
            [PrimaryScreen, secondary],
            PrimaryScreen);

        Assert.Equal(secondary, owner);
    }

    [Fact]
    public void Evaluate_CollapsesWhenDockedAndIdleThenExpandsOnInput()
    {
        var controller = new EdgeAutoHideController(
            idleCollapseDelay: TimeSpan.FromSeconds(3.5),
            manualPeekDuration: TimeSpan.FromSeconds(5.0),
            wakeBurstWindow: TimeSpan.FromSeconds(3.0),
            autoExpandKeyThreshold: 6);

        Assert.False(controller.Evaluate(CreateInputs(DockedScreenEdge.Right, TimeSpan.FromSeconds(0))));
        Assert.False(controller.Evaluate(CreateInputs(DockedScreenEdge.Right, TimeSpan.FromSeconds(3.4))));
        Assert.True(controller.Evaluate(CreateInputs(DockedScreenEdge.Right, TimeSpan.FromSeconds(3.5))));
        Assert.True(controller.IsCollapsed);
        Assert.Equal(DockedScreenEdge.Right, controller.ActiveCollapsedEdge);

        for (var tap = 0; tap < 5; tap++)
        {
            var expanded = controller.RecordInput(TimeSpan.FromSeconds(4.0 + tap * 0.2));
            Assert.False(expanded);
            Assert.True(controller.IsCollapsed);
            Assert.True(controller.Evaluate(CreateInputs(DockedScreenEdge.Right, TimeSpan.FromSeconds(4.1 + tap * 0.2))));
        }

        Assert.True(controller.RecordInput(TimeSpan.FromSeconds(5.0)));
        Assert.False(controller.IsCollapsed);
        Assert.False(controller.Evaluate(CreateInputs(DockedScreenEdge.Right, TimeSpan.FromSeconds(8.4))));
        Assert.True(controller.Evaluate(CreateInputs(DockedScreenEdge.Right, TimeSpan.FromSeconds(8.5))));
    }

    [Fact]
    public void RecordInput_DoesNotAutoExpandWhenSparseTapsExpireOutsideBurstWindow()
    {
        var controller = new EdgeAutoHideController(
            idleCollapseDelay: TimeSpan.FromSeconds(2.0),
            wakeBurstWindow: TimeSpan.FromSeconds(3.0),
            autoExpandKeyThreshold: 6);

        controller.Evaluate(CreateInputs(DockedScreenEdge.Right, TimeSpan.FromSeconds(0)));
        Assert.True(controller.Evaluate(CreateInputs(DockedScreenEdge.Right, TimeSpan.FromSeconds(2.0))));

        for (var tap = 0; tap < 4; tap++)
        {
            Assert.False(controller.RecordInput(TimeSpan.FromSeconds(3.0 + tap * 0.2)));
        }

        for (var tap = 0; tap < 5; tap++)
        {
            Assert.False(controller.RecordInput(TimeSpan.FromSeconds(7.0 + tap * 0.2)));
            Assert.True(controller.IsCollapsed);
        }

        Assert.True(controller.RecordInput(TimeSpan.FromSeconds(8.0)));
        Assert.False(controller.IsCollapsed);
    }

    [Fact]
    public void Evaluate_DefaultIdleCollapseDelayIsTwentySeconds()
    {
        Assert.Equal(TimeSpan.FromSeconds(20.0), EdgeAutoHideController.DefaultIdleCollapseDelay);

        var controller = new EdgeAutoHideController();
        Assert.False(controller.Evaluate(CreateInputs(DockedScreenEdge.Right, TimeSpan.FromSeconds(0))));
        Assert.False(controller.Evaluate(CreateInputs(DockedScreenEdge.Right, TimeSpan.FromSeconds(19.9))));
        Assert.True(controller.Evaluate(CreateInputs(DockedScreenEdge.Right, TimeSpan.FromSeconds(20.0))));
    }

    [Fact]
    public void RequestQuickCollapse_CollapsesShortlyAfterReturningToEdge()
    {
        var controller = new EdgeAutoHideController();
        controller.Evaluate(CreateInputs(DockedScreenEdge.Right, TimeSpan.FromSeconds(0)));

        controller.RequestQuickCollapse(TimeSpan.FromSeconds(10.0), TimeSpan.FromMilliseconds(550));
        Assert.False(controller.Evaluate(CreateInputs(DockedScreenEdge.Right, TimeSpan.FromSeconds(10.3))));
        Assert.True(controller.Evaluate(CreateInputs(DockedScreenEdge.Right, TimeSpan.FromSeconds(10.6))));
    }

    [Fact]
    public void TriggerManualPeek_ExpandsTemporarilyThenCollapsesAgain()
    {
        var controller = new EdgeAutoHideController(
            idleCollapseDelay: TimeSpan.FromSeconds(3.0),
            manualPeekDuration: TimeSpan.FromSeconds(5.0));

        controller.Evaluate(CreateInputs(DockedScreenEdge.Left, TimeSpan.FromSeconds(0)));
        Assert.True(controller.Evaluate(CreateInputs(DockedScreenEdge.Left, TimeSpan.FromSeconds(4.0))));

        controller.TriggerManualPeek(TimeSpan.FromSeconds(10.0));
        Assert.False(controller.IsCollapsed);
        Assert.False(controller.Evaluate(CreateInputs(DockedScreenEdge.Left, TimeSpan.FromSeconds(14.9))));
        Assert.True(controller.Evaluate(CreateInputs(DockedScreenEdge.Left, TimeSpan.FromSeconds(15.0))));
    }

    [Fact]
    public void Evaluate_NeverCollapsesWhenDisabledNotDockedDraggingOrMenuOpen()
    {
        var controller = new EdgeAutoHideController(idleCollapseDelay: TimeSpan.FromSeconds(2.0));
        controller.Evaluate(CreateInputs(DockedScreenEdge.Top, TimeSpan.FromSeconds(0)));

        Assert.False(controller.Evaluate(CreateInputs(DockedScreenEdge.Top, TimeSpan.FromSeconds(10), enabled: false)));
        Assert.False(controller.Evaluate(CreateInputs(DockedScreenEdge.None, TimeSpan.FromSeconds(10))));
        Assert.False(controller.Evaluate(CreateInputs(DockedScreenEdge.Top, TimeSpan.FromSeconds(10), dragging: true)));
        Assert.False(controller.Evaluate(CreateInputs(DockedScreenEdge.Top, TimeSpan.FromSeconds(11), menuOpen: true)));
        Assert.False(controller.Evaluate(CreateInputs(DockedScreenEdge.Top, TimeSpan.FromSeconds(12.5))));
        Assert.True(controller.Evaluate(CreateInputs(DockedScreenEdge.Top, TimeSpan.FromSeconds(13.1))));
    }

    private static EdgeAutoHideInputs CreateInputs(
        DockedScreenEdge edge,
        TimeSpan now,
        bool enabled = true,
        bool dragging = false,
        bool menuOpen = false,
        bool fullscreenHidden = false)
    {
        return new EdgeAutoHideInputs(
            IsFeatureEnabled: enabled,
            DockedEdge: edge,
            IsDragging: dragging,
            IsContextMenuOpen: menuOpen,
            IsFullscreenHidden: fullscreenHidden,
            Now: now);
    }
}
