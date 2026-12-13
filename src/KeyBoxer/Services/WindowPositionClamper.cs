namespace KeyBoxer.Services;

public readonly record struct ScreenRect(double Left, double Top, double Width, double Height)
{
    public double Right => Left + Width;
    public double Bottom => Top + Height;
}

public readonly record struct WindowPoint(double Left, double Top);

public static class WindowPositionClamper
{
    public const double DefaultTopMargin = 24.0;
    public const double DefaultSnapThreshold = 18.0;

    public static WindowPoint GetDefaultPosition(
        ScreenRect primaryWorkArea,
        double windowWidth,
        double windowHeight,
        double topMargin = DefaultTopMargin)
    {
        var centeredLeft = primaryWorkArea.Left + (primaryWorkArea.Width - windowWidth) / 2.0;
        var desiredTop = primaryWorkArea.Top + topMargin;
        return ClampToSingleScreen(new WindowPoint(centeredLeft, desiredTop), windowWidth, windowHeight, primaryWorkArea);
    }

    public static WindowPoint GetDefaultDockedHomePosition(
        ScreenRect primaryWorkArea,
        double windowWidth,
        double windowHeight)
    {
        var rightAlignedLeft = primaryWorkArea.Right - windowWidth;
        var comfortableTop = primaryWorkArea.Top + Math.Round(primaryWorkArea.Height * 0.22);
        return ClampToSingleScreen(
            new WindowPoint(rightAlignedLeft, comfortableTop),
            windowWidth,
            windowHeight,
            primaryWorkArea);
    }

    public static WindowPoint Clamp(
        WindowPoint desiredPosition,
        double windowWidth,
        double windowHeight,
        IReadOnlyList<ScreenRect> screenWorkAreas,
        ScreenRect primaryWorkArea)
    {
        return SnapAndClamp(
            desiredPosition,
            windowWidth,
            windowHeight,
            screenWorkAreas,
            primaryWorkArea,
            snapToEdges: false);
    }

    public static WindowPoint SnapAndClamp(
        WindowPoint desiredPosition,
        double windowWidth,
        double windowHeight,
        IReadOnlyList<ScreenRect> screenWorkAreas,
        ScreenRect primaryWorkArea,
        bool snapToEdges = true,
        double snapThreshold = DefaultSnapThreshold)
    {
        var candidates = screenWorkAreas.Count > 0 ? screenWorkAreas : [primaryWorkArea];
        var windowRect = new ScreenRect(desiredPosition.Left, desiredPosition.Top, windowWidth, windowHeight);

        ScreenRect? bestOverlapScreen = null;
        var maxOverlapArea = 0.0;

        foreach (var screen in candidates)
        {
            var overlapArea = ComputeIntersectionArea(windowRect, screen);
            if (overlapArea > maxOverlapArea)
            {
                maxOverlapArea = overlapArea;
                bestOverlapScreen = screen;
            }
        }

        if (bestOverlapScreen.HasValue)
        {
            return SnapAndClampToSingleScreen(
                desiredPosition,
                windowWidth,
                windowHeight,
                bestOverlapScreen.Value,
                snapToEdges,
                snapThreshold);
        }

        var windowCenterX = desiredPosition.Left + windowWidth / 2.0;
        var windowCenterY = desiredPosition.Top + windowHeight / 2.0;

        var nearestScreen = candidates[0];
        var minDistanceSquared = double.MaxValue;

        foreach (var screen in candidates)
        {
            var nearestX = Math.Clamp(windowCenterX, screen.Left, screen.Right);
            var nearestY = Math.Clamp(windowCenterY, screen.Top, screen.Bottom);
            var deltaX = windowCenterX - nearestX;
            var deltaY = windowCenterY - nearestY;
            var distanceSquared = deltaX * deltaX + deltaY * deltaY;

            if (distanceSquared < minDistanceSquared)
            {
                minDistanceSquared = distanceSquared;
                nearestScreen = screen;
            }
        }

        return SnapAndClampToSingleScreen(
            desiredPosition,
            windowWidth,
            windowHeight,
            nearestScreen,
            snapToEdges,
            snapThreshold);
    }

    private static WindowPoint ClampToSingleScreen(
        WindowPoint desired,
        double windowWidth,
        double windowHeight,
        ScreenRect screen)
    {
        var maxLeft = Math.Max(screen.Left, screen.Right - windowWidth);
        var maxTop = Math.Max(screen.Top, screen.Bottom - windowHeight);

        var clampedLeft = Math.Clamp(desired.Left, screen.Left, maxLeft);
        var clampedTop = Math.Clamp(desired.Top, screen.Top, maxTop);
        return new WindowPoint(clampedLeft, clampedTop);
    }

    private static WindowPoint SnapAndClampToSingleScreen(
        WindowPoint desired,
        double windowWidth,
        double windowHeight,
        ScreenRect screen,
        bool snapToEdges,
        double snapThreshold)
    {
        var maxLeft = Math.Max(screen.Left, screen.Right - windowWidth);
        var maxTop = Math.Max(screen.Top, screen.Bottom - windowHeight);

        var left = Math.Clamp(desired.Left, screen.Left, maxLeft);
        var top = Math.Clamp(desired.Top, screen.Top, maxTop);

        if (snapToEdges && snapThreshold > 0.0)
        {
            if (Math.Abs(left - screen.Left) <= snapThreshold)
            {
                left = screen.Left;
            }
            else if (Math.Abs(left - maxLeft) <= snapThreshold)
            {
                left = maxLeft;
            }

            if (Math.Abs(top - screen.Top) <= snapThreshold)
            {
                top = screen.Top;
            }
            else if (Math.Abs(top - maxTop) <= snapThreshold)
            {
                top = maxTop;
            }
        }

        return new WindowPoint(left, top);
    }

    private static double ComputeIntersectionArea(ScreenRect first, ScreenRect second)
    {
        var overlapWidth = Math.Min(first.Right, second.Right) - Math.Max(first.Left, second.Left);
        var overlapHeight = Math.Min(first.Bottom, second.Bottom) - Math.Max(first.Top, second.Top);
        if (overlapWidth <= 0.0 || overlapHeight <= 0.0)
        {
            return 0.0;
        }

        return overlapWidth * overlapHeight;
    }
}
