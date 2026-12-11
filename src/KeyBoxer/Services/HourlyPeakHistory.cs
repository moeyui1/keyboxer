namespace KeyBoxer.Services;

public sealed record HourlyPeakEntry(DateTimeOffset HourUtc, int PeakApm);

public sealed record PeakHistorySnapshot(
    IReadOnlyList<int> HourlyPeaks,
    int MaxPeakApm,
    int PeakHourIndex,
    DateTimeOffset CurrentHourUtc);

public sealed class HourlyPeakHistory
{
    public const int WindowHours = 24;

    private readonly Dictionary<DateTimeOffset, int> _hourlyPeaks = new();
    private readonly object _syncRoot = new();

    public void LoadEntries(IEnumerable<HourlyPeakEntry> entries, DateTimeOffset nowUtc)
    {
        lock (_syncRoot)
        {
            _hourlyPeaks.Clear();
            var cutoffHour = GetWindowStartHour(nowUtc);
            var currentHour = TruncateToHour(nowUtc);

            foreach (var entry in entries)
            {
                var normalizedHour = TruncateToHour(entry.HourUtc);
                if (normalizedHour < cutoffHour || normalizedHour > currentHour || entry.PeakApm <= 0)
                {
                    continue;
                }

                if (!_hourlyPeaks.TryGetValue(normalizedHour, out var existing) || entry.PeakApm > existing)
                {
                    _hourlyPeaks[normalizedHour] = entry.PeakApm;
                }
            }
        }
    }

    public bool RecordApm(int apm, DateTimeOffset nowUtc)
    {
        lock (_syncRoot)
        {
            var currentHour = TruncateToHour(nowUtc);
            var prunedAny = PruneOlderThanWindowLocked(currentHour);

            if (apm <= 0)
            {
                return prunedAny;
            }

            if (!_hourlyPeaks.TryGetValue(currentHour, out var existingPeak) || apm > existingPeak)
            {
                _hourlyPeaks[currentHour] = apm;
                return true;
            }

            return prunedAny;
        }
    }

    public PeakHistorySnapshot GetSnapshot(DateTimeOffset nowUtc)
    {
        lock (_syncRoot)
        {
            var currentHour = TruncateToHour(nowUtc);
            PruneOlderThanWindowLocked(currentHour);

            var startHour = currentHour.AddHours(-(WindowHours - 1));
            var peaks = new int[WindowHours];
            var maxPeak = 0;
            var maxIndex = -1;

            for (var index = 0; index < WindowHours; index++)
            {
                var hourSlot = startHour.AddHours(index);
                var value = _hourlyPeaks.TryGetValue(hourSlot, out var peak) ? peak : 0;
                peaks[index] = value;
                if (value > 0 && value >= maxPeak)
                {
                    maxPeak = value;
                    maxIndex = index;
                }
            }

            return new PeakHistorySnapshot(peaks, maxPeak, maxIndex, currentHour);
        }
    }

    public IReadOnlyList<HourlyPeakEntry> ExportEntries(DateTimeOffset nowUtc)
    {
        lock (_syncRoot)
        {
            var currentHour = TruncateToHour(nowUtc);
            PruneOlderThanWindowLocked(currentHour);

            var result = new List<HourlyPeakEntry>(_hourlyPeaks.Count);
            foreach (var pair in _hourlyPeaks)
            {
                if (pair.Value > 0)
                {
                    result.Add(new HourlyPeakEntry(pair.Key, pair.Value));
                }
            }

            result.Sort((first, second) => first.HourUtc.CompareTo(second.HourUtc));
            return result;
        }
    }

    public static DateTimeOffset TruncateToHour(DateTimeOffset timestamp)
    {
        var utc = timestamp.ToUniversalTime();
        return new DateTimeOffset(utc.Year, utc.Month, utc.Day, utc.Hour, 0, 0, TimeSpan.Zero);
    }

    private static DateTimeOffset GetWindowStartHour(DateTimeOffset nowUtc)
    {
        return TruncateToHour(nowUtc).AddHours(-(WindowHours - 1));
    }

    private bool PruneOlderThanWindowLocked(DateTimeOffset currentHour)
    {
        var cutoffHour = currentHour.AddHours(-(WindowHours - 1));
        List<DateTimeOffset>? expiredHours = null;

        foreach (var hourKey in _hourlyPeaks.Keys)
        {
            if (hourKey < cutoffHour)
            {
                expiredHours ??= [];
                expiredHours.Add(hourKey);
            }
        }

        if (expiredHours is null)
        {
            return false;
        }

        foreach (var expired in expiredHours)
        {
            _hourlyPeaks.Remove(expired);
        }

        return true;
    }
}
