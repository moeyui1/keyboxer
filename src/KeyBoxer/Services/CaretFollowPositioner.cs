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
    public const double UpwardImeFlipBottomThresholdDip = 145.0;
    public const double UpwardImeClearanceHeightDip = 58.0;
    public const double ImeAvoidanceGapDip = 8.0;
    public const double MaxInputBoxEndHeightDip = 280.0;
    public const double InputBoxEndRightInsetDip = 6.0;
    public const double InputBoxEndTopInsetDip = 6.0;
    public const double InputBoxEndCaretClearanceDip = 20.0;
    public const double MinInlineInputBoxExtraWidthDip = 56.0;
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

    public static WindowPoint ComputeTargetCapsulePixelPositionForInputBoxEnd(
        PixelRect caretPx,
        PixelRect focusedInputBoxPx,
        double capsuleWidthDip,
        double capsuleHeightDip,
        PixelRect targetMonitorWorkAreaPx,
        double targetScaleX,
        double targetScaleY,
        WindowPoint? previousCapsulePixelPosition = null)
    {
        var safeScaleX = targetScaleX > 0.1 ? targetScaleX : 1.0;
        var safeScaleY = targetScaleY > 0.1 ? targetScaleY : 1.0;
        var inputBoxHeightDip = focusedInputBoxPx.Height / safeScaleY;
        if (focusedInputBoxPx.IsEmpty
            || inputBoxHeightDip < 14.0
            || inputBoxHeightDip > MaxInputBoxEndHeightDip)
        {
            return ComputeTargetCapsulePixelPosition(
                caretPx,
                capsuleWidthDip,
                capsuleHeightDip,
                targetMonitorWorkAreaPx,
                safeScaleX,
                safeScaleY,
                previousCapsulePixelPosition);
        }

        var capsuleWidthPx = Math.Max(1.0, capsuleWidthDip * safeScaleX);
        var capsuleHeightPx = Math.Max(1.0, capsuleHeightDip * safeScaleY);
        var rightInsetPx = InputBoxEndRightInsetDip * safeScaleX;
        var topInsetPx = InputBoxEndTopInsetDip * safeScaleY;
        var aboveGapPx = ImeAvoidanceGapDip * safeScaleY;
        var caretClearancePx = InputBoxEndCaretClearanceDip * safeScaleX;

        var maxLeft = Math.Max(targetMonitorWorkAreaPx.Left, targetMonitorWorkAreaPx.Right - capsuleWidthPx);
        var maxTop = Math.Max(targetMonitorWorkAreaPx.Top, targetMonitorWorkAreaPx.Bottom - capsuleHeightPx);

        var targetLeft = focusedInputBoxPx.Right - capsuleWidthPx - rightInsetPx;
        var clampedLeft = Math.Clamp(targetLeft, targetMonitorWorkAreaPx.Left, maxLeft);

        var isWideEnoughForInline = focusedInputBoxPx.Width >= capsuleWidthPx + MinInlineInputBoxExtraWidthDip * safeScaleX;
        if (isWideEnoughForInline)
        {
            var inlineTop = focusedInputBoxPx.Height <= capsuleHeightPx + 24.0 * safeScaleY
                ? focusedInputBoxPx.Top + (focusedInputBoxPx.Height - capsuleHeightPx) / 2.0
                : focusedInputBoxPx.Top + topInsetPx;
            var clampedInlineTop = Math.Clamp(inlineTop, targetMonitorWorkAreaPx.Top, maxTop);

            var caretOverlapsHorizontally = caretPx.Right >= clampedLeft - caretClearancePx
                && caretPx.Left <= clampedLeft + capsuleWidthPx + 8.0 * safeScaleX;
            var caretOverlapsVertically = caretPx.Top < clampedInlineTop + capsuleHeightPx + 4.0 * safeScaleY
                && caretPx.Bottom > clampedInlineTop - 4.0 * safeScaleY;

            if (!caretOverlapsHorizontally || !caretOverlapsVertically)
            {
                return new WindowPoint(Math.Round(clampedLeft), Math.Round(clampedInlineTop));
            }
        }

        var aboveBoxTop = focusedInputBoxPx.Top - capsuleHeightPx - aboveGapPx;
        var fallbackTop = aboveBoxTop >= targetMonitorWorkAreaPx.Top + 2.0 * safeScaleY
            ? aboveBoxTop
            : focusedInputBoxPx.Bottom + aboveGapPx;
        var clampedFallbackTop = Math.Clamp(fallbackTop, targetMonitorWorkAreaPx.Top, maxTop);
        return new WindowPoint(Math.Round(clampedLeft), Math.Round(clampedFallbackTop));
    }

    public static bool ShouldSuppressForWindowBand(uint windowBand)
    {
        return windowBand > 1;
    }

    public static PixelRect BuildUpwardImeClearanceRect(
        PixelRect caretPx,
        PixelRect targetMonitorWorkAreaPx,
        double targetScaleX,
        double targetScaleY)
    {
        if (caretPx.IsEmpty || targetMonitorWorkAreaPx.IsEmpty)
        {
            return default;
        }

        var safeScaleX = targetScaleX > 0.1 ? targetScaleX : 1.0;
        var safeScaleY = targetScaleY > 0.1 ? targetScaleY : 1.0;
        var spaceBelowCaretPx = targetMonitorWorkAreaPx.Bottom - caretPx.Bottom;
        if (spaceBelowCaretPx >= UpwardImeFlipBottomThresholdDip * safeScaleY)
        {
            return default;
        }

        var clearanceBottom = (int)Math.Round(caretPx.Top - 4.0 * safeScaleY);
        var clearanceTop = (int)Math.Round(caretPx.Top - UpwardImeClearanceHeightDip * safeScaleY);
        var clearanceLeft = (int)Math.Round(caretPx.Left - 24.0 * safeScaleX);
        var clearanceRight = (int)Math.Round(caretPx.Left + 360.0 * safeScaleX);
        if (clearanceBottom <= clearanceTop)
        {
            return default;
        }

        return new PixelRect(clearanceLeft, clearanceTop, clearanceRight, clearanceBottom);
    }

    public static WindowPoint AvoidImeCandidateRect(
        WindowPoint candidatePositionPx,
        PixelRect caretPx,
        double capsuleWidthDip,
        double capsuleHeightDip,
        PixelRect targetMonitorWorkAreaPx,
        PixelRect imeCandidateRectPx,
        double targetScaleX,
        double targetScaleY,
        WindowPoint? previousCapsulePixelPosition = null)
    {
        if (imeCandidateRectPx.IsEmpty)
        {
            return candidatePositionPx;
        }

        var safeScaleX = targetScaleX > 0.1 ? targetScaleX : 1.0;
        var safeScaleY = targetScaleY > 0.1 ? targetScaleY : 1.0;
        var capsuleWidthPx = Math.Max(1.0, capsuleWidthDip * safeScaleX);
        var capsuleHeightPx = Math.Max(1.0, capsuleHeightDip * safeScaleY);
        var padX = 4.0 * safeScaleX;
        var padY = 4.0 * safeScaleY;
        var gapX = ImeAvoidanceGapDip * safeScaleX;
        var gapY = ImeAvoidanceGapDip * safeScaleY;

        var paddedIme = new PixelRect(
            (int)Math.Floor(imeCandidateRectPx.Left - padX),
            (int)Math.Floor(imeCandidateRectPx.Top - padY),
            (int)Math.Ceiling(imeCandidateRectPx.Right + padX),
            (int)Math.Ceiling(imeCandidateRectPx.Bottom + padY));

        if (!RectsOverlap(
            candidatePositionPx.Left,
            candidatePositionPx.Top,
            capsuleWidthPx,
            capsuleHeightPx,
            paddedIme))
        {
            return candidatePositionPx;
        }

        var maxLeft = Math.Max(targetMonitorWorkAreaPx.Left, targetMonitorWorkAreaPx.Right - capsuleWidthPx);
        var maxTop = Math.Max(targetMonitorWorkAreaPx.Top, targetMonitorWorkAreaPx.Bottom - capsuleHeightPx);
        var baseLeft = Math.Clamp(candidatePositionPx.Left, targetMonitorWorkAreaPx.Left, maxLeft);

        var aboveImeTop = imeCandidateRectPx.Top - capsuleHeightPx - gapY;
        if (aboveImeTop >= targetMonitorWorkAreaPx.Top + 2.0 * safeScaleY)
        {
            var stabilizedLeft = ApplyHorizontalDeadZone(
                baseLeft,
                aboveImeTop,
                caretPx.Left,
                capsuleWidthPx,
                safeScaleX,
                safeScaleY,
                previousCapsulePixelPosition);
            return new WindowPoint(
                Math.Round(Math.Clamp(stabilizedLeft, targetMonitorWorkAreaPx.Left, maxLeft)),
                Math.Round(aboveImeTop));
        }

        var belowCaretTop = caretPx.Bottom + DefaultBelowGap * safeScaleY;
        if (belowCaretTop + capsuleHeightPx <= targetMonitorWorkAreaPx.Bottom - 2.0 * safeScaleY
            && !RectsOverlap(baseLeft, belowCaretTop, capsuleWidthPx, capsuleHeightPx, paddedIme))
        {
            return new WindowPoint(Math.Round(baseLeft), Math.Round(belowCaretTop));
        }

        var belowImeTop = imeCandidateRectPx.Bottom + gapY;
        if (belowImeTop + capsuleHeightPx <= targetMonitorWorkAreaPx.Bottom - 2.0 * safeScaleY)
        {
            return new WindowPoint(Math.Round(baseLeft), Math.Round(belowImeTop));
        }

        var rightLeft = imeCandidateRectPx.Right + gapX;
        if (rightLeft + capsuleWidthPx <= targetMonitorWorkAreaPx.Right - 2.0 * safeScaleX)
        {
            var clampedTop = Math.Clamp(candidatePositionPx.Top, targetMonitorWorkAreaPx.Top, maxTop);
            return new WindowPoint(Math.Round(rightLeft), Math.Round(clampedTop));
        }

        var leftLeft = imeCandidateRectPx.Left - capsuleWidthPx - gapX;
        if (leftLeft >= targetMonitorWorkAreaPx.Left + 2.0 * safeScaleX)
        {
            var clampedTop = Math.Clamp(candidatePositionPx.Top, targetMonitorWorkAreaPx.Top, maxTop);
            return new WindowPoint(Math.Round(leftLeft), Math.Round(clampedTop));
        }

        return candidatePositionPx;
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
