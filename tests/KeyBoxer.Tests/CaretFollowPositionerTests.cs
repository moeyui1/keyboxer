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

    [Theory]
    [InlineData(0u, false)]
    [InlineData(1u, false)]
    [InlineData(4u, true)]
    [InlineData(6u, true)]
    [InlineData(12u, true)]
    [InlineData(16u, true)]
    public void ShouldSuppressForWindowBand_SuppressesElevatedShellBandsOnly(uint windowBand, bool expectedSuppress)
    {
        Assert.Equal(expectedSuppress, CaretFollowPositioner.ShouldSuppressForWindowBand(windowBand));
    }

    [Fact]
    public void AvoidImeCandidateRect_LiftsCapsuleCleanlyAboveUpwardFlippedCandidateBar()
    {
        var workAreaPx = new PixelRect(0, 0, 1920, 1040);
        var caretPx = new PixelRect(420, 960, 422, 982);
        var upwardImeCandidatePx = new PixelRect(408, 902, 760, 952);

        var initialTarget = CaretFollowPositioner.ComputeTargetCapsulePixelPosition(
            caretPx,
            capsuleWidthDip: 95,
            capsuleHeightDip: 30,
            targetMonitorWorkAreaPx: workAreaPx,
            targetScaleX: 1.0,
            targetScaleY: 1.0);

        var adjusted = CaretFollowPositioner.AvoidImeCandidateRect(
            initialTarget,
            caretPx,
            capsuleWidthDip: 95,
            capsuleHeightDip: 30,
            targetMonitorWorkAreaPx: workAreaPx,
            imeCandidateRectPx: upwardImeCandidatePx,
            targetScaleX: 1.0,
            targetScaleY: 1.0);

        Assert.Equal(initialTarget.Left, adjusted.Left);
        Assert.True(adjusted.Top + 30 <= upwardImeCandidatePx.Top);
        Assert.Equal(864, adjusted.Top);

        var belowImeCandidatePx = new PixelRect(408, 990, 760, 1036);
        var untouched = CaretFollowPositioner.AvoidImeCandidateRect(
            initialTarget,
            caretPx,
            capsuleWidthDip: 95,
            capsuleHeightDip: 30,
            targetMonitorWorkAreaPx: workAreaPx,
            imeCandidateRectPx: belowImeCandidatePx,
            targetScaleX: 1.0,
            targetScaleY: 1.0);

        Assert.Equal(initialTarget, untouched);
    }

    [Fact]
    public void BuildUpwardImeClearanceRect_OnlyTriggersNearBottomOfMonitorWorkArea()
    {
        var workAreaPx = new PixelRect(0, 0, 2880, 1560);

        var midScreenCaret = new PixelRect(800, 600, 802, 636);
        var midClearance = CaretFollowPositioner.BuildUpwardImeClearanceRect(midScreenCaret, workAreaPx, 1.5, 1.5);
        Assert.True(midClearance.IsEmpty);

        var bottomScreenCaret = new PixelRect(800, 1460, 802, 1496);
        var bottomClearance = CaretFollowPositioner.BuildUpwardImeClearanceRect(bottomScreenCaret, workAreaPx, 1.5, 1.5);
        Assert.False(bottomClearance.IsEmpty);
        Assert.True(bottomClearance.Bottom < bottomScreenCaret.Top);
        Assert.True(bottomClearance.Top < bottomClearance.Bottom);
    }

    [Fact]
    public void ComputeTargetCapsulePixelPositionForInputBoxEnd_AnchorsAtRightEndAndLiftsWhenCaretApproaches()
    {
        var workAreaPx = new PixelRect(0, 0, 3840, 2064);
        var chatGptInputBoxPx = new PixelRect(1168, 1864, 2593, 1944);
        var leftSideCaretPx = new PixelRect(1500, 1866, 1502, 1902);

        var inlineTarget = CaretFollowPositioner.ComputeTargetCapsulePixelPositionForInputBoxEnd(
            leftSideCaretPx,
            chatGptInputBoxPx,
            capsuleWidthDip: 90,
            capsuleHeightDip: 29,
            targetMonitorWorkAreaPx: workAreaPx,
            targetScaleX: 2.0,
            targetScaleY: 2.0);

        Assert.Equal(2401, inlineTarget.Left);
        Assert.Equal(1875, inlineTarget.Top);

        var rightEndCaretPx = new PixelRect(2420, 1866, 2422, 1902);
        var liftedTarget = CaretFollowPositioner.ComputeTargetCapsulePixelPositionForInputBoxEnd(
            rightEndCaretPx,
            chatGptInputBoxPx,
            capsuleWidthDip: 90,
            capsuleHeightDip: 29,
            targetMonitorWorkAreaPx: workAreaPx,
            targetScaleX: 2.0,
            targetScaleY: 2.0);

        Assert.Equal(2401, liftedTarget.Left);
        Assert.True(liftedTarget.Top + 58 <= chatGptInputBoxPx.Top);

        var fullPageEditorPx = new PixelRect(0, 0, 3840, 1900);
        var fallbackTarget = CaretFollowPositioner.ComputeTargetCapsulePixelPositionForInputBoxEnd(
            leftSideCaretPx,
            fullPageEditorPx,
            capsuleWidthDip: 90,
            capsuleHeightDip: 29,
            targetMonitorWorkAreaPx: workAreaPx,
            targetScaleX: 2.0,
            targetScaleY: 2.0);

        var expectedCaretAbove = CaretFollowPositioner.ComputeTargetCapsulePixelPosition(
            leftSideCaretPx,
            capsuleWidthDip: 90,
            capsuleHeightDip: 29,
            targetMonitorWorkAreaPx: workAreaPx,
            targetScaleX: 2.0,
            targetScaleY: 2.0);

        Assert.Equal(expectedCaretAbove, fallbackTarget);
    }
}
