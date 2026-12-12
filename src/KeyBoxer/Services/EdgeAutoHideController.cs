using KeyBoxer.Models;

namespace KeyBoxer.Services;

public readonly record struct EdgeAutoHideInputs(
    bool IsFeatureEnabled,
    DockedScreenEdge DockedEdge,
    bool IsDragging,
    bool IsContextMenuOpen,
    bool IsFullscreenHidden,
    TimeSpan Now);

public sealed class EdgeAutoHideController
{
    public static readonly TimeSpan DefaultIdleCollapseDelay = TimeSpan.FromSeconds(3.5);
    public static readonly TimeSpan DefaultManualPeekDuration = TimeSpan.FromSeconds(5.0);
    public const double DefaultEdgeDockTolerance = 3.0;

    private readonly TimeSpan _idleCollapseDelay;
    private readonly TimeSpan _manualPeekDuration;

    private DockedScreenEdge _lastDockedEdge = DockedScreenEdge.None;
    private TimeSpan _lastActivityTime;
    private TimeSpan _manualPeekUntil = TimeSpan.MinValue;
    private bool _hasActivityTimestamp;

    public EdgeAutoHideController(
        TimeSpan? idleCollapseDelay = null,
        TimeSpan? manualPeekDuration = null)
    {
        _idleCollapseDelay = idleCollapseDelay ?? DefaultIdleCollapseDelay;
        _manualPeekDuration = manualPeekDuration ?? DefaultManualPeekDuration;
    }

    public bool IsCollapsed { get; private set; }
    public DockedScreenEdge ActiveCollapsedEdge { get; private set; } = DockedScreenEdge.None;

    public static ScreenRect FindOwningWorkArea(
        WindowPoint capsulePosition,
        double capsuleWidth,
        double capsuleHeight,
        IReadOnlyList<ScreenRect> screenWorkAreas,
        ScreenRect primaryWorkArea)
    {
        var candidates = screenWorkAreas.Count > 0 ? screenWorkAreas : [primaryWorkArea];
        var windowRect = new ScreenRect(capsulePosition.Left, capsulePosition.Top, capsuleWidth, capsuleHeight);

        ScreenRect? bestOverlap = null;
        var maxOverlapArea = 0.0;
        foreach (var screen in candidates)
        {
            var overlapWidth = Math.Min(windowRect.Right, screen.Right) - Math.Max(windowRect.Left, screen.Left);
            var overlapHeight = Math.Min(windowRect.Bottom, screen.Bottom) - Math.Max(windowRect.Top, screen.Top);
            if (overlapWidth > 0.0 && overlapHeight > 0.0)
            {
                var area = overlapWidth * overlapHeight;
                if (area > maxOverlapArea)
                {
                    maxOverlapArea = area;
                    bestOverlap = screen;
                }
            }
        }

        if (bestOverlap.HasValue)
        {
            return bestOverlap.Value;
        }

        var centerX = capsulePosition.Left + capsuleWidth / 2.0;
        var centerY = capsulePosition.Top + capsuleHeight / 2.0;
        var nearest = candidates[0];
        var minDistanceSquared = double.MaxValue;

        foreach (var screen in candidates)
        {
            var nearestX = Math.Clamp(centerX, screen.Left, screen.Right);
            var nearestY = Math.Clamp(centerY, screen.Top, screen.Bottom);
            var deltaX = centerX - nearestX;
            var deltaY = centerY - nearestY;
            var distanceSquared = deltaX * deltaX + deltaY * deltaY;
            if (distanceSquared < minDistanceSquared)
            {
                minDistanceSquared = distanceSquared;
                nearest = screen;
            }
        }

        return nearest;
    }

    public static DockedScreenEdge DetectDockedEdge(
        WindowPoint capsulePosition,
        double capsuleWidth,
        double capsuleHeight,
        ScreenRect screenWorkArea,
        double tolerance = DefaultEdgeDockTolerance)
    {
        if (capsuleWidth <= 0.0 || capsuleHeight <= 0.0 || screenWorkArea.Width <= 0.0 || screenWorkArea.Height <= 0.0)
        {
            return DockedScreenEdge.None;
        }

        var leftDistance = Math.Abs(capsulePosition.Left - screenWorkArea.Left);
        var rightDistance = Math.Abs((capsulePosition.Left + capsuleWidth) - screenWorkArea.Right);
        var topDistance = Math.Abs(capsulePosition.Top - screenWorkArea.Top);
        var bottomDistance = Math.Abs((capsulePosition.Top + capsuleHeight) - screenWorkArea.Bottom);

        var nearLeft = leftDistance <= tolerance;
        var nearRight = rightDistance <= tolerance;
        var nearTop = topDistance <= tolerance;
        var nearBottom = bottomDistance <= tolerance;

        if (nearLeft || nearRight)
        {
            if (nearLeft && nearRight)
            {
                return leftDistance <= rightDistance ? DockedScreenEdge.Left : DockedScreenEdge.Right;
            }

            return nearLeft ? DockedScreenEdge.Left : DockedScreenEdge.Right;
        }

        if (nearTop || nearBottom)
        {
            if (nearTop && nearBottom)
            {
                return topDistance <= bottomDistance ? DockedScreenEdge.Top : DockedScreenEdge.Bottom;
            }

            return nearTop ? DockedScreenEdge.Top : DockedScreenEdge.Bottom;
        }

        return DockedScreenEdge.None;
    }

    public void RecordInput(TimeSpan now)
    {
        _lastActivityTime = now;
        _hasActivityTimestamp = true;
        IsCollapsed = false;
        ActiveCollapsedEdge = DockedScreenEdge.None;
    }

    public void TriggerManualPeek(TimeSpan now, TimeSpan? customDuration = null)
    {
        var duration = customDuration ?? _manualPeekDuration;
        var peekUntil = now + duration;
        if (peekUntil > _manualPeekUntil)
        {
            _manualPeekUntil = peekUntil;
        }

        if (!_hasActivityTimestamp)
        {
            _lastActivityTime = now;
            _hasActivityTimestamp = true;
        }

        IsCollapsed = false;
        ActiveCollapsedEdge = DockedScreenEdge.None;
    }

    public void ResetIdleTimer(TimeSpan now)
    {
        _lastActivityTime = now;
        _hasActivityTimestamp = true;
    }

    public bool Evaluate(EdgeAutoHideInputs inputs)
    {
        if (!_hasActivityTimestamp)
        {
            _lastActivityTime = inputs.Now;
            _hasActivityTimestamp = true;
        }

        if (inputs.DockedEdge != _lastDockedEdge)
        {
            _lastDockedEdge = inputs.DockedEdge;
            if (inputs.DockedEdge != DockedScreenEdge.None)
            {
                _lastActivityTime = inputs.Now;
            }
        }

        if (!inputs.IsFeatureEnabled
            || inputs.DockedEdge == DockedScreenEdge.None
            || inputs.IsDragging
            || inputs.IsContextMenuOpen
            || inputs.IsFullscreenHidden)
        {
            if (inputs.IsDragging || inputs.IsContextMenuOpen)
            {
                _lastActivityTime = inputs.Now;
            }

            IsCollapsed = false;
            ActiveCollapsedEdge = DockedScreenEdge.None;
            return false;
        }

        if (inputs.Now < _manualPeekUntil)
        {
            IsCollapsed = false;
            ActiveCollapsedEdge = DockedScreenEdge.None;
            return false;
        }

        var idleElapsed = inputs.Now - _lastActivityTime;
        if (idleElapsed >= _idleCollapseDelay)
        {
            IsCollapsed = true;
            ActiveCollapsedEdge = inputs.DockedEdge;
            return true;
        }

        IsCollapsed = false;
        ActiveCollapsedEdge = DockedScreenEdge.None;
        return false;
    }
}
