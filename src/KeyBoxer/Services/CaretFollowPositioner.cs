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
