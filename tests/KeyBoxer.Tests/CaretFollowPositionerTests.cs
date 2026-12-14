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
}
