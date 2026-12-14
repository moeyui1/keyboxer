namespace KeyBoxer.Services;

public readonly record struct CaretDipRect(double Left, double Top, double Width, double Height)
{
    public double Right => Left + Width;
    public double Bottom => Top + Height;
    public bool IsValid =>
        !double.IsNaN(Left)
        && !double.IsNaN(Top)
        && !double.IsNaN(Height)
        && Height >= 6.0
        && Height <= 160.0
        && Width >= 0.0
        && Width <= 400.0;
}

public static class CaretFollowPositioner
{
    public const double DefaultAboveGap = 10.0;
    public const double DefaultBelowGap = 14.0;
    public const double DefaultHorizontalOffset = -8.0;
    public const double SameLineVerticalTolerance = 12.0;
    public const double HorizontalDeadZoneLeftInset = 10.0;
    public const double HorizontalDeadZoneRightInset = 16.0;
    public const int MsaaStateUnavailable = 0x00000001;
    public const int MsaaStateFocused = 0x00000004;
    public const int MsaaStateReadOnly = 0x00000040;
    public const int MsaaStateInvisible = 0x00008000;
    public const int MsaaStateOffscreen = 0x00010000;
    public const int MsaaRoleClient = 0x0A;
    public const int MsaaRoleDocument = 0x0F;
    public const int MsaaRolePane = 0x10;
    public const int MsaaRoleGrouping = 0x14;
    public const int MsaaRoleText = 0x2A;
    public const int MsaaRoleComboBox = 0x2E;

    public static bool IsValidActiveMsaaCaret(
        int caretState,
        PixelRect caretBounds,
        bool hasFocusedLeaf,
        int leafRole,
        int leafState,
        PixelRect leafBounds,
        bool isUserTyping = false)
    {
        if ((caretState & (MsaaStateInvisible | MsaaStateOffscreen | MsaaStateUnavailable)) != 0)
        {
            return false;
        }

        if (!hasFocusedLeaf)
        {
            return isUserTyping;
        }

        if ((leafState & MsaaStateFocused) == 0)
        {
            return false;
        }

        if ((leafState & (MsaaStateUnavailable | MsaaStateInvisible | MsaaStateOffscreen)) != 0)
        {
            return false;
        }

        if (!leafBounds.IsEmpty && !IsCaretInsideBounds(caretBounds, leafBounds, tolerancePx: 24))
        {
            return false;
        }

        var isReadOnly = (leafState & MsaaStateReadOnly) != 0;

        if (leafRole == MsaaRoleText || leafRole == MsaaRoleComboBox)
        {
            return !isReadOnly;
        }

        if (leafRole == MsaaRoleDocument)
        {
            if (!isReadOnly)
            {
                return true;
            }

            return leafBounds.IsEmpty || isUserTyping;
        }

        if (leafRole == MsaaRoleClient || leafRole == MsaaRolePane || leafRole == MsaaRoleGrouping)
        {
            return isUserTyping;
        }

        return false;
    }

    public static bool IsCaretInsideBounds(PixelRect caretBounds, PixelRect containerBounds, int tolerancePx = 24)
    {
        if (containerBounds.IsEmpty)
        {
            return true;
        }

        var caretCenterX = caretBounds.Left + caretBounds.Width / 2;
        var caretCenterY = caretBounds.Top + caretBounds.Height / 2;
        return caretCenterX >= containerBounds.Left - tolerancePx
            && caretCenterX <= containerBounds.Right + tolerancePx
            && caretCenterY >= containerBounds.Top - tolerancePx
            && caretCenterY <= containerBounds.Bottom + tolerancePx;
    }

    public static WindowPoint ComputeTargetCapsulePosition(
        CaretDipRect caret,
        double capsuleWidth,
        double capsuleHeight,
        IReadOnlyList<ScreenRect> screenWorkAreas,
        ScreenRect primaryWorkArea,
        WindowPoint? previousCapsulePosition = null)
    {
        var caretAnchor = new WindowPoint(caret.Left, caret.Top);
        var owningScreen = EdgeAutoHideController.FindOwningWorkArea(
            caretAnchor,
            Math.Max(1.0, caret.Width),
            Math.Max(1.0, caret.Height),
            screenWorkAreas,
            primaryWorkArea);

        var preferredTop = caret.Top - capsuleHeight - DefaultAboveGap;
        var targetTop = preferredTop >= owningScreen.Top + 2.0
            ? preferredTop
            : caret.Bottom + DefaultBelowGap;

        var targetLeft = caret.Left + DefaultHorizontalOffset;

        if (previousCapsulePosition.HasValue)
        {
            var previous = previousCapsulePosition.Value;
            var isSameLine = Math.Abs(targetTop - previous.Top) <= SameLineVerticalTolerance;
            if (isSameLine)
            {
                var comfortLeft = previous.Left + HorizontalDeadZoneLeftInset;
                var comfortRight = previous.Left + Math.Max(48.0, capsuleWidth) - HorizontalDeadZoneRightInset;
                if (caret.Left >= comfortLeft && caret.Left <= comfortRight)
                {
                    targetLeft = previous.Left;
                }
            }
        }

        return WindowPositionClamper.Clamp(
            new WindowPoint(targetLeft, targetTop),
            capsuleWidth,
            capsuleHeight,
            screenWorkAreas,
            primaryWorkArea);
    }
}
