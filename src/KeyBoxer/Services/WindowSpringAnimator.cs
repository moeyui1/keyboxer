namespace KeyBoxer.Services;

public sealed class WindowSpringAnimator
{
    public const double CaretGlideSmoothTime = 0.068;
    public const double ReturnHomeSmoothTime = 0.092;
    public const double SettleDistanceThreshold = 0.35;
    public const double SettleVelocityThreshold = 3.0;

    private double _currentX;
    private double _currentY;
    private double _targetX;
    private double _targetY;
    private double _velocityX;
    private double _velocityY;
    private double _smoothTimeSeconds = CaretGlideSmoothTime;
    private bool _isInitialized;

    public bool IsRunning { get; private set; }
    public WindowPoint Current => new(_currentX, _currentY);
    public WindowPoint Target => new(_targetX, _targetY);

    public void SnapTo(WindowPoint position)
    {
        _currentX = position.Left;
        _currentY = position.Top;
        _targetX = position.Left;
        _targetY = position.Top;
        _velocityX = 0.0;
        _velocityY = 0.0;
        _isInitialized = true;
        IsRunning = false;
    }

    public void AnimateTo(
        WindowPoint currentPosition,
        WindowPoint targetPosition,
        double smoothTimeSeconds = CaretGlideSmoothTime)
    {
        if (!_isInitialized || !IsRunning)
        {
            _currentX = currentPosition.Left;
            _currentY = currentPosition.Top;
            _velocityX = 0.0;
            _velocityY = 0.0;
            _isInitialized = true;
        }

        _targetX = targetPosition.Left;
        _targetY = targetPosition.Top;
        _smoothTimeSeconds = Math.Clamp(smoothTimeSeconds, 0.02, 0.40);

        var dx = Math.Abs(_targetX - _currentX);
        var dy = Math.Abs(_targetY - _currentY);
        if (dx <= SettleDistanceThreshold
            && dy <= SettleDistanceThreshold
            && Math.Abs(_velocityX) <= SettleVelocityThreshold
            && Math.Abs(_velocityY) <= SettleVelocityThreshold)
        {
            SnapTo(targetPosition);
            return;
        }

        IsRunning = true;
    }

    public WindowPoint Step(double deltaSeconds)
    {
        if (!IsRunning)
        {
            return Current;
        }

        var dt = Math.Clamp(deltaSeconds, 0.001, 0.05);
        _currentX = SmoothDampAxis(_currentX, _targetX, ref _velocityX, _smoothTimeSeconds, dt);
        _currentY = SmoothDampAxis(_currentY, _targetY, ref _velocityY, _smoothTimeSeconds, dt);

        var dx = Math.Abs(_targetX - _currentX);
        var dy = Math.Abs(_targetY - _currentY);
        if (dx <= SettleDistanceThreshold
            && dy <= SettleDistanceThreshold
            && Math.Abs(_velocityX) <= SettleVelocityThreshold
            && Math.Abs(_velocityY) <= SettleVelocityThreshold)
        {
            _currentX = _targetX;
            _currentY = _targetY;
            _velocityX = 0.0;
            _velocityY = 0.0;
            IsRunning = false;
        }

        return Current;
    }

    private static double SmoothDampAxis(
        double current,
        double target,
        ref double velocity,
        double smoothTime,
        double dt)
    {
        var omega = 2.0 / smoothTime;
        var x = omega * dt;
        var exp = 1.0 / (1.0 + x + 0.48 * x * x + 0.235 * x * x * x);
        var change = current - target;
        var temp = (velocity + omega * change) * dt;
        velocity = (velocity - omega * temp) * exp;
        return target + (change + temp) * exp;
    }
}
