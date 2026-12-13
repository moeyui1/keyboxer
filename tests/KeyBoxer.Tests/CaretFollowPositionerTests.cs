using KeyBoxer.Services;
using Xunit;

namespace KeyBoxer.Tests;

public sealed class CaretFollowPositionerTests
{
    private static readonly ScreenRect PrimaryScreen = new(0, 0, 1920, 1080);

    [Fact]
    public void ComputeTargetCapsulePosition_PlacesCapsuleAboveCaretToAvoidImeCandidateBox()
    {
        var caret = new CaretDipRect(Left: 500, Top: 400, Width: 2, Height: 22);

        var pos = CaretFollowPositioner.ComputeTargetCapsulePosition(
            caret,
            capsuleWidth: 140,
            capsuleHeight: 40,
            [PrimaryScreen],
            PrimaryScreen);

        Assert.Equal(492, pos.Left);
        Assert.Equal(350, pos.Top);
    }

    [Fact]
    public void ComputeTargetCapsulePosition_FlipsBelowCaretWhenNearTopOfScreen()
    {
        var caret = new CaretDipRect(Left: 500, Top: 18, Width: 2, Height: 22);

        var pos = CaretFollowPositioner.ComputeTargetCapsulePosition(
            caret,
            capsuleWidth: 140,
            capsuleHeight: 40,
            [PrimaryScreen],
            PrimaryScreen);

        Assert.Equal(54, pos.Top);
    }

    [Fact]
    public void ComputeTargetCapsulePosition_HoldsHorizontalPositionWithinSameLineDeadZone()
    {
        var firstCaret = new CaretDipRect(Left: 500, Top: 400, Width: 2, Height: 22);
        var firstPos = CaretFollowPositioner.ComputeTargetCapsulePosition(
            firstCaret,
            capsuleWidth: 150,
            capsuleHeight: 40,
            [PrimaryScreen],
            PrimaryScreen);

        var nextCaretSameLine = new CaretDipRect(Left: 545, Top: 400, Width: 2, Height: 22);
        var heldPos = CaretFollowPositioner.ComputeTargetCapsulePosition(
            nextCaretSameLine,
            capsuleWidth: 150,
            capsuleHeight: 40,
            [PrimaryScreen],
            PrimaryScreen,
            previousCapsulePosition: firstPos);

        Assert.Equal(firstPos.Left, heldPos.Left);
        Assert.Equal(firstPos.Top, heldPos.Top);

        var farCaretSameLine = new CaretDipRect(Left: 700, Top: 400, Width: 2, Height: 22);
        var movedPos = CaretFollowPositioner.ComputeTargetCapsulePosition(
            farCaretSameLine,
            capsuleWidth: 150,
            capsuleHeight: 40,
            [PrimaryScreen],
            PrimaryScreen,
            previousCapsulePosition: firstPos);

        Assert.Equal(692, movedPos.Left);
    }

    [Fact]
    public void ComputeTargetCapsulePosition_ClampsWithinMonitorBoundsNearRightEdge()
    {
        var caret = new CaretDipRect(Left: 1890, Top: 400, Width: 2, Height: 22);

        var pos = CaretFollowPositioner.ComputeTargetCapsulePosition(
            caret,
            capsuleWidth: 160,
            capsuleHeight: 40,
            [PrimaryScreen],
            PrimaryScreen);

        Assert.Equal(1760, pos.Left);
    }
}
