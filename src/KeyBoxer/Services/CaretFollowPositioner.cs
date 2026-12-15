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

    public static PixelRect MapLogicalRectToPhysical(
        PixelRect rawRect,
        PixelRect logicalWindowRect,
        PixelRect physicalWindowRect)
    {
        if (rawRect.IsEmpty
            || logicalWindowRect.IsEmpty
            || physicalWindowRect.IsEmpty
            || logicalWindowRect == physicalWindowRect)
        {
            return rawRect;
        }

        var scaleX = (double)physicalWindowRect.Width / logicalWindowRect.Width;
        var scaleY = (double)physicalWindowRect.Height / logicalWindowRect.Height;
        if (scaleX <= 0.1 || scaleX > 10.0 || scaleY <= 0.1 || scaleY > 10.0)
        {
            return rawRect;
        }

        var left = (int)Math.Round(physicalWindowRect.Left + (rawRect.Left - logicalWindowRect.Left) * scaleX);
        var top = (int)Math.Round(physicalWindowRect.Top + (rawRect.Top - logicalWindowRect.Top) * scaleY);
        var right = (int)Math.Round(physicalWindowRect.Left + (rawRect.Right - logicalWindowRect.Left) * scaleX);
        var bottom = (int)Math.Round(physicalWindowRect.Top + (rawRect.Bottom - logicalWindowRect.Top) * scaleY);
        return new PixelRect(left, top, Math.Max(left, right), Math.Max(top, bottom));
    }

    public static WindowPoint ComputeTargetCapsulePixelPosition(
        PixelRect caretPx,
        double capsuleWidthDip,
        double capsuleHeightDip,
        PixelRect targetMonitorWorkAreaPx,
        double targetScaleX,
        double targetScaleY,
        WindowPoint? previousCapsulePixelPosition = null)
    {
        var safeScaleX = targetScaleX > 0.1 ? targetScaleX : 1.0;
        var safeScaleY = targetScaleY > 0.1 ? targetScaleY : 1.0;

        var capsuleWidthPx = Math.Max(1.0, capsuleWidthDip * safeScaleX);
        var capsuleHeightPx = Math.Max(1.0, capsuleHeightDip * safeScaleY);
        var aboveGapPx = DefaultAboveGap * safeScaleY;
        var belowGapPx = DefaultBelowGap * safeScaleY;
        var horizontalOffsetPx = DefaultHorizontalOffset * safeScaleX;
        var sameLineTolerancePx = SameLineVerticalTolerance * safeScaleY;
        var deadZoneLeftInsetPx = HorizontalDeadZoneLeftInset * safeScaleX;
        var deadZoneRightInsetPx = HorizontalDeadZoneRightInset * safeScaleX;

        var preferredTop = caretPx.Top - capsuleHeightPx - aboveGapPx;
        var targetTop = preferredTop >= targetMonitorWorkAreaPx.Top + 2.0 * safeScaleY
            ? preferredTop
            : caretPx.Bottom + belowGapPx;

        var targetLeft = caretPx.Left + horizontalOffsetPx;

        if (previousCapsulePixelPosition.HasValue)
        {
            var previous = previousCapsulePixelPosition.Value;
            var isSameLine = Math.Abs(targetTop - previous.Top) <= sameLineTolerancePx;
            if (isSameLine)
            {
                var comfortLeft = previous.Left + deadZoneLeftInsetPx;
                var comfortRight = previous.Left + Math.Max(48.0 * safeScaleX, capsuleWidthPx) - deadZoneRightInsetPx;
                if (caretPx.Left >= comfortLeft && caretPx.Left <= comfortRight)
                {
                    targetLeft = previous.Left;
                }
            }
        }

        var maxLeft = Math.Max(targetMonitorWorkAreaPx.Left, targetMonitorWorkAreaPx.Right - capsuleWidthPx);
        var maxTop = Math.Max(targetMonitorWorkAreaPx.Top, targetMonitorWorkAreaPx.Bottom - capsuleHeightPx);
        var clampedLeft = Math.Clamp(targetLeft, targetMonitorWorkAreaPx.Left, maxLeft);
        var clampedTop = Math.Clamp(targetTop, targetMonitorWorkAreaPx.Top, maxTop);
        return new WindowPoint(Math.Round(clampedLeft), Math.Round(clampedTop));
    }

    public static bool TryAdjustForElevatedBandOccluder(
        WindowPoint candidatePositionPx,
        PixelRect caretPx,
        double capsuleWidthDip,
        double capsuleHeightDip,
        PixelRect targetMonitorWorkAreaPx,
        PixelRect elevatedOccluderPx,
        double targetScaleX,
        double targetScaleY,
        out WindowPoint adjustedPositionPx,
        WindowPoint? previousCapsulePixelPosition = null)
    {
        adjustedPositionPx = candidatePositionPx;
        if (elevatedOccluderPx.IsEmpty)
        {
            return true;
        }

        var safeScaleX = targetScaleX > 0.1 ? targetScaleX : 1.0;
        var safeScaleY = targetScaleY > 0.1 ? targetScaleY : 1.0;
        var capsuleWidthPx = Math.Max(1.0, capsuleWidthDip * safeScaleX);
        var capsuleHeightPx = Math.Max(1.0, capsuleHeightDip * safeScaleY);
        var edgeGapX = 10.0 * safeScaleX;
        var edgeGapY = DefaultAboveGap * safeScaleY;

        if (!RectsOverlap(
            candidatePositionPx.Left,
            candidatePositionPx.Top,
            capsuleWidthPx,
            capsuleHeightPx,
            elevatedOccluderPx))
        {
            return true;
        }

        var maxLeft = Math.Max(targetMonitorWorkAreaPx.Left, targetMonitorWorkAreaPx.Right - capsuleWidthPx);
        var maxTop = Math.Max(targetMonitorWorkAreaPx.Top, targetMonitorWorkAreaPx.Bottom - capsuleHeightPx);
        var clampedCaretLeft = Math.Clamp(candidatePositionPx.Left, targetMonitorWorkAreaPx.Left, maxLeft);
        var clampedCaretTop = Math.Clamp(caretPx.Top, targetMonitorWorkAreaPx.Top, maxTop);

        var aboveTop = elevatedOccluderPx.Top - capsuleHeightPx - edgeGapY;
        if (aboveTop >= targetMonitorWorkAreaPx.Top + 2.0 * safeScaleY)
        {
            var stabilizedLeft = ApplyHorizontalDeadZone(
                clampedCaretLeft,
                aboveTop,
                caretPx.Left,
                capsuleWidthPx,
                safeScaleX,
                safeScaleY,
                previousCapsulePixelPosition);
            adjustedPositionPx = new WindowPoint(Math.Round(Math.Clamp(stabilizedLeft, targetMonitorWorkAreaPx.Left, maxLeft)), Math.Round(aboveTop));
            return true;
        }

        var belowTop = elevatedOccluderPx.Bottom + edgeGapY;
        if (belowTop + capsuleHeightPx <= targetMonitorWorkAreaPx.Bottom - 2.0 * safeScaleY)
        {
            var stabilizedLeft = ApplyHorizontalDeadZone(
                clampedCaretLeft,
                belowTop,
                caretPx.Left,
                capsuleWidthPx,
                safeScaleX,
                safeScaleY,
                previousCapsulePixelPosition);
            adjustedPositionPx = new WindowPoint(Math.Round(Math.Clamp(stabilizedLeft, targetMonitorWorkAreaPx.Left, maxLeft)), Math.Round(belowTop));
            return true;
        }

        var rightLeft = elevatedOccluderPx.Right + edgeGapX;
        if (rightLeft + capsuleWidthPx <= targetMonitorWorkAreaPx.Right - 2.0 * safeScaleX)
        {
            adjustedPositionPx = new WindowPoint(Math.Round(rightLeft), Math.Round(clampedCaretTop));
            return true;
        }

        var leftLeft = elevatedOccluderPx.Left - capsuleWidthPx - edgeGapX;
        if (leftLeft >= targetMonitorWorkAreaPx.Left + 2.0 * safeScaleX)
        {
            adjustedPositionPx = new WindowPoint(Math.Round(leftLeft), Math.Round(clampedCaretTop));
            return true;
        }

        return false;
    }

    private static double ApplyHorizontalDeadZone(
        double targetLeft,
        double targetTop,
        int caretLeftPx,
        double capsuleWidthPx,
        double scaleX,
        double scaleY,
        WindowPoint? previousCapsulePixelPosition)
    {
        if (!previousCapsulePixelPosition.HasValue)
        {
            return targetLeft;
        }

        var previous = previousCapsulePixelPosition.Value;
        if (Math.Abs(targetTop - previous.Top) <= SameLineVerticalTolerance * scaleY)
        {
            var comfortLeft = previous.Left + HorizontalDeadZoneLeftInset * scaleX;
            var comfortRight = previous.Left + Math.Max(48.0 * scaleX, capsuleWidthPx) - HorizontalDeadZoneRightInset * scaleX;
            if (caretLeftPx >= comfortLeft && caretLeftPx <= comfortRight)
            {
                return previous.Left;
            }
        }

        return targetLeft;
    }

    private static bool RectsOverlap(
        double left,
        double top,
        double width,
        double height,
        PixelRect bounds)
    {
        var right = left + width;
        var bottom = top + height;
        return left < bounds.Right
            && right > bounds.Left
            && top < bounds.Bottom
            && bottom > bounds.Top;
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
