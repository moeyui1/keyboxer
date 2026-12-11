using KeyBoxer.Models;

namespace KeyBoxer.Services;

public sealed class ApmCalculator
{
    public const double DefaultSmoothingTauSeconds = 0.25;
    public const double ZeroSnapThreshold = 0.5;
    private const int MaxRetentionSeconds = 60;

    private readonly Queue<TimeSpan> _keyTimestamps = new();
    private readonly object _syncRoot = new();
    private readonly double _smoothingTauSeconds;

    private int _windowSeconds;
    private TimeSpan? _lastUpdateTime;
    private double _rawApm;
    private double _displayedApm;

    public ApmCalculator(int windowSeconds = 10, double smoothingTauSeconds = DefaultSmoothingTauSeconds)
    {
        _windowSeconds = ValidateWindowSeconds(windowSeconds);
        _smoothingTauSeconds = smoothingTauSeconds > 0 ? smoothingTauSeconds : DefaultSmoothingTauSeconds;
    }

    public int WindowSeconds
    {
        get
        {
            lock (_syncRoot)
            {
                return _windowSeconds;
            }
        }
        set
        {
            lock (_syncRoot)
            {
                _windowSeconds = ValidateWindowSeconds(value);
            }
        }
    }

    public double RawApm
    {
        get
        {
            lock (_syncRoot)
            {
                return _rawApm;
            }
        }
    }

    public double DisplayedApm
    {
        get
        {
            lock (_syncRoot)
            {
                return _displayedApm;
            }
        }
    }

    public int DisplayedRoundedApm
    {
        get
        {
            lock (_syncRoot)
            {
                return (int)Math.Round(_displayedApm, MidpointRounding.AwayFromZero);
            }
        }
    }

    public void RecordKeyPress(TimeSpan timestamp)
    {
        lock (_syncRoot)
        {
            PruneExpiredLocked(timestamp);
            _keyTimestamps.Enqueue(timestamp);
        }
    }

    public double ComputeRawApm(TimeSpan now)
    {
        lock (_syncRoot)
        {
            return ComputeRawApmLocked(now);
        }
    }

    public int Update(TimeSpan now)
    {
        lock (_syncRoot)
        {
            var targetApm = ComputeRawApmLocked(now);
            _rawApm = targetApm;

            if (_lastUpdateTime is null)
            {
                _lastUpdateTime = now;
                _displayedApm = targetApm;
            }
            else
            {
                var deltaSeconds = (now - _lastUpdateTime.Value).TotalSeconds;
                _lastUpdateTime = now;

                if (deltaSeconds > 0.0)
                {
                    var clampedDelta = Math.Clamp(deltaSeconds, 0.0, 2.0);
                    var alpha = 1.0 - Math.Exp(-clampedDelta / _smoothingTauSeconds);
                    _displayedApm += (targetApm - _displayedApm) * alpha;
                }
            }

            if (targetApm <= 0.0 && _displayedApm < ZeroSnapThreshold)
            {
                _displayedApm = 0.0;
            }

            return (int)Math.Round(_displayedApm, MidpointRounding.AwayFromZero);
        }
    }

    public void Reset()
    {
        lock (_syncRoot)
        {
            _keyTimestamps.Clear();
            _lastUpdateTime = null;
            _rawApm = 0.0;
            _displayedApm = 0.0;
        }
    }

    private double ComputeRawApmLocked(TimeSpan now)
    {
        PruneExpiredLocked(now);

        var activeWindow = TimeSpan.FromSeconds(_windowSeconds);
        var cutoff = now - activeWindow;
        var activeCount = 0;

        foreach (var eventTime in _keyTimestamps)
        {
            if (eventTime > cutoff && eventTime <= now)
            {
                activeCount++;
            }
        }

        return activeCount * (60.0 / _windowSeconds);
    }

    private void PruneExpiredLocked(TimeSpan now)
    {
        var retentionCutoff = now - TimeSpan.FromSeconds(MaxRetentionSeconds);
        while (_keyTimestamps.Count > 0 && _keyTimestamps.Peek() <= retentionCutoff)
        {
            _keyTimestamps.Dequeue();
        }
    }

    private static int ValidateWindowSeconds(int seconds)
    {
        return AppSettings.SupportedWindowSeconds.Contains(seconds) ? seconds : 10;
    }
}
