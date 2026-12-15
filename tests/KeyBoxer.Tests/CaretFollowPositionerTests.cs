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

    [Fact]
    public void IsValidActiveMsaaCaret_AcceptsVisibleCaretInsideFocusedEditableTextBox()
    {
        var caret = new PixelRect(1342, 1734, 1343, 1770);
        var leaf = new PixelRect(1342, 1732, 2767, 1812);

        Assert.True(CaretFollowPositioner.IsValidActiveMsaaCaret(
            caretState: 0,
            caretBounds: caret,
            hasFocusedLeaf: true,
            leafRole: CaretFollowPositioner.MsaaRoleText,
            leafState: CaretFollowPositioner.MsaaStateFocused,
            leafBounds: leaf));

        Assert.True(CaretFollowPositioner.IsValidActiveMsaaCaret(
            caretState: 0,
            caretBounds: caret,
            hasFocusedLeaf: true,
            leafRole: CaretFollowPositioner.MsaaRoleComboBox,
            leafState: CaretFollowPositioner.MsaaStateFocused,
            leafBounds: leaf));
    }

    [Fact]
    public void IsValidActiveMsaaCaret_RejectsInvisibleUnfocusedReadOnlyOrNonEditableBrowserNodes()
    {
        var caret = new PixelRect(500, 200, 501, 224);
        var leaf = new PixelRect(480, 190, 900, 240);

        Assert.False(CaretFollowPositioner.IsValidActiveMsaaCaret(
            caretState: CaretFollowPositioner.MsaaStateInvisible,
            caretBounds: caret,
            hasFocusedLeaf: true,
            leafRole: CaretFollowPositioner.MsaaRoleText,
            leafState: CaretFollowPositioner.MsaaStateFocused,
            leafBounds: leaf));

        Assert.False(CaretFollowPositioner.IsValidActiveMsaaCaret(
            caretState: 0,
            caretBounds: caret,
            hasFocusedLeaf: true,
            leafRole: CaretFollowPositioner.MsaaRoleDocument,
            leafState: CaretFollowPositioner.MsaaStateFocused | CaretFollowPositioner.MsaaStateReadOnly,
            leafBounds: new PixelRect(0, 0, 1920, 1080)));

        Assert.False(CaretFollowPositioner.IsValidActiveMsaaCaret(
            caretState: 0,
            caretBounds: caret,
            hasFocusedLeaf: true,
            leafRole: CaretFollowPositioner.MsaaRoleText,
            leafState: 0,
            leafBounds: leaf));

        Assert.False(CaretFollowPositioner.IsValidActiveMsaaCaret(
            caretState: 0,
            caretBounds: caret,
            hasFocusedLeaf: true,
            leafRole: 0x1E,
            leafState: CaretFollowPositioner.MsaaStateFocused,
            leafBounds: leaf));

        Assert.False(CaretFollowPositioner.IsValidActiveMsaaCaret(
            caretState: 0,
            caretBounds: new PixelRect(1200, 800, 1201, 824),
            hasFocusedLeaf: true,
            leafRole: CaretFollowPositioner.MsaaRoleText,
            leafState: CaretFollowPositioner.MsaaStateFocused,
            leafBounds: leaf));
    }

    [Fact]
    public void IsValidActiveMsaaCaret_AcceptsChromiumUnhydratedDocumentStubAndActiveTypingEditors()
    {
        var caret = new PixelRect(1548, 1866, 1549, 1902);

        Assert.True(CaretFollowPositioner.IsValidActiveMsaaCaret(
            caretState: 0,
            caretBounds: caret,
            hasFocusedLeaf: true,
            leafRole: CaretFollowPositioner.MsaaRoleDocument,
            leafState: 0x00000844,
            leafBounds: default,
            isUserTyping: false));

        Assert.True(CaretFollowPositioner.IsValidActiveMsaaCaret(
            caretState: 0,
            caretBounds: caret,
            hasFocusedLeaf: true,
            leafRole: CaretFollowPositioner.MsaaRoleDocument,
            leafState: CaretFollowPositioner.MsaaStateFocused | CaretFollowPositioner.MsaaStateReadOnly,
            leafBounds: new PixelRect(0, 0, 3840, 2064),
            isUserTyping: true));

        Assert.True(CaretFollowPositioner.IsValidActiveMsaaCaret(
            caretState: 0,
            caretBounds: caret,
            hasFocusedLeaf: false,
            leafRole: 0,
            leafState: 0,
            leafBounds: default,
            isUserTyping: true));

        Assert.False(CaretFollowPositioner.IsValidActiveMsaaCaret(
            caretState: 0,
            caretBounds: caret,
            hasFocusedLeaf: false,
            leafRole: 0,
            leafState: 0,
            leafBounds: default,
            isUserTyping: false));

        Assert.True(CaretFollowPositioner.IsValidActiveMsaaCaret(
            caretState: 0,
            caretBounds: caret,
            hasFocusedLeaf: true,
            leafRole: CaretFollowPositioner.MsaaRolePane,
            leafState: CaretFollowPositioner.MsaaStateFocused,
            leafBounds: new PixelRect(1000, 1800, 2600, 1960),
            isUserTyping: true));

        Assert.False(CaretFollowPositioner.IsValidActiveMsaaCaret(
            caretState: 0,
            caretBounds: caret,
            hasFocusedLeaf: true,
            leafRole: CaretFollowPositioner.MsaaRoleText,
            leafState: CaretFollowPositioner.MsaaStateFocused | CaretFollowPositioner.MsaaStateReadOnly,
            leafBounds: new PixelRect(1000, 1800, 2600, 1960),
            isUserTyping: true));
    }

    [Fact]
    public void MapLogicalRectToPhysical_ConvertsVirtualizedWindowCoordinatesToExactPhysicalPixels()
    {
        var rawLogicalCaret = new PixelRect(250, 273, 251, 292);
        var logicalWindow = new PixelRect(248, 271, 448, 294);
        var physicalWindow = new PixelRect(496, 542, 896, 588);

        var mapped = CaretFollowPositioner.MapLogicalRectToPhysical(
            rawLogicalCaret,
            logicalWindow,
            physicalWindow);

        Assert.Equal(new PixelRect(500, 546, 502, 584), mapped);

        var unchanged = CaretFollowPositioner.MapLogicalRectToPhysical(
            new PixelRect(810, 1300, 811, 1352),
            new PixelRect(600, 440, 1800, 1440),
            new PixelRect(600, 440, 1800, 1440));
        Assert.Equal(new PixelRect(810, 1300, 811, 1352), unchanged);
    }

    [Fact]
    public void ComputeTargetCapsulePixelPosition_TracksSecondaryMixedDpiMonitorInExactPhysicalPixels()
    {
        var secondaryWorkAreaPx = new PixelRect(1920, 0, 3840, 1040);
        var caretPx = new PixelRect(2240, 950, 2241, 972);

        var targetPx = CaretFollowPositioner.ComputeTargetCapsulePixelPosition(
            caretPx,
            capsuleWidthDip: 90,
            capsuleHeightDip: 30,
            targetMonitorWorkAreaPx: secondaryWorkAreaPx,
            targetScaleX: 1.0,
            targetScaleY: 1.0);

        Assert.Equal(2232, targetPx.Left);
        Assert.Equal(910, targetPx.Top);

        var hiDpiWorkAreaPx = new PixelRect(0, 0, 2880, 1560);
        var hiDpiCaretPx = new PixelRect(600, 1300, 602, 1333);
        var hiDpiTargetPx = CaretFollowPositioner.ComputeTargetCapsulePixelPosition(
            hiDpiCaretPx,
            capsuleWidthDip: 90,
            capsuleHeightDip: 30,
            targetMonitorWorkAreaPx: hiDpiWorkAreaPx,
            targetScaleX: 1.5,
            targetScaleY: 1.5);

        Assert.Equal(588, hiDpiTargetPx.Left);
        Assert.Equal(1240, hiDpiTargetPx.Top);

        var sameLineCaretPx = new PixelRect(650, 1300, 652, 1333);
        var heldPx = CaretFollowPositioner.ComputeTargetCapsulePixelPosition(
            sameLineCaretPx,
            capsuleWidthDip: 90,
            capsuleHeightDip: 30,
            targetMonitorWorkAreaPx: hiDpiWorkAreaPx,
            targetScaleX: 1.5,
            targetScaleY: 1.5,
            previousCapsulePixelPosition: hiDpiTargetPx);

        Assert.Equal(hiDpiTargetPx.Left, heldPx.Left);
        Assert.Equal(hiDpiTargetPx.Top, heldPx.Top);
    }

    [Fact]
    public void TryAdjustForElevatedBandOccluder_LiftsCapsuleCleanlyAboveWindowsSearchAndHidesWhenFullWorkArea()
    {
        var workAreaPx = new PixelRect(0, 0, 3840, 2064);
        var windowsSearchRect = new PixelRect(1062, 284, 2778, 2064);
        var caretPx = new PixelRect(1380, 340, 1382, 376);

        var candidatePx = CaretFollowPositioner.ComputeTargetCapsulePixelPosition(
            caretPx,
            capsuleWidthDip: 90,
            capsuleHeightDip: 30,
            targetMonitorWorkAreaPx: workAreaPx,
            targetScaleX: 2.0,
            targetScaleY: 2.0);

        var canPlace = CaretFollowPositioner.TryAdjustForElevatedBandOccluder(
            candidatePx,
            caretPx,
            capsuleWidthDip: 90,
            capsuleHeightDip: 30,
            targetMonitorWorkAreaPx: workAreaPx,
            elevatedOccluderPx: windowsSearchRect,
            targetScaleX: 2.0,
            targetScaleY: 2.0,
            out var adjustedPx);

        Assert.True(canPlace);
        Assert.Equal(candidatePx.Left, adjustedPx.Left);
        Assert.True(adjustedPx.Top + 60 <= windowsSearchRect.Top);
        Assert.Equal(204, adjustedPx.Top);

        var fullScreenElevatedRect = new PixelRect(0, 0, 3840, 2064);
        var canPlaceOnFullScreen = CaretFollowPositioner.TryAdjustForElevatedBandOccluder(
            candidatePx,
            caretPx,
            capsuleWidthDip: 90,
            capsuleHeightDip: 30,
            targetMonitorWorkAreaPx: workAreaPx,
            elevatedOccluderPx: fullScreenElevatedRect,
            targetScaleX: 2.0,
            targetScaleY: 2.0,
            out _);

        Assert.False(canPlaceOnFullScreen);
    }
}
