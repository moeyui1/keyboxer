namespace KeyBoxer.Services;

public sealed record PeakBucketEntry(DateTimeOffset BucketStartUtc, int PeakApm);

public sealed record PeakHistorySnapshot(
    IReadOnlyList<int> BucketPeaks,
    int MaxPeakApm,
    int PeakBucketIndex,
    DateTimeOffset CurrentBucketUtc);

public sealed class HourlyPeakHistory
{
    public const int WindowHours = 3;
    public const int BucketMinutes = 5;
    public const int BucketCount = WindowHours * 60 / BucketMinutes;

    private readonly Dictionary<DateTimeOffset, int> _bucketPeaks = new();
    private readonly object _syncRoot = new();

    public void LoadEntries(IEnumerable<PeakBucketEntry> entries, DateTimeOffset nowUtc)
    {
        lock (_syncRoot)
        {
            _bucketPeaks.Clear();
            var currentBucket = TruncateToBucket(nowUtc);
            var cutoffBucket = GetWindowStartBucket(currentBucket);

            foreach (var entry in entries)
            {
                if (entry.BucketStartUtc == default || entry.PeakApm <= 0)
                {
                    continue;
                }

                var normalizedBucket = TruncateToBucket(entry.BucketStartUtc);
                if (normalizedBucket < cutoffBucket || normalizedBucket > currentBucket)
                {
                    continue;
                }

                if (!_bucketPeaks.TryGetValue(normalizedBucket, out var existing) || entry.PeakApm > existing)
                {
                    _bucketPeaks[normalizedBucket] = entry.PeakApm;
                }
            }
        }
    }

    public bool RecordApm(int apm, DateTimeOffset nowUtc)
    {
        lock (_syncRoot)
        {
            var currentBucket = TruncateToBucket(nowUtc);
            var prunedAny = PruneOlderThanWindowLocked(currentBucket);

            if (apm <= 0)
            {
                return prunedAny;
            }

            if (!_bucketPeaks.TryGetValue(currentBucket, out var existingPeak) || apm > existingPeak)
            {
                _bucketPeaks[currentBucket] = apm;
                return true;
            }

            return prunedAny;
        }
    }

    public PeakHistorySnapshot GetSnapshot(DateTimeOffset nowUtc)
    {
        lock (_syncRoot)
        {
            var currentBucket = TruncateToBucket(nowUtc);
            PruneOlderThanWindowLocked(currentBucket);

            var startBucket = GetWindowStartBucket(currentBucket);
            var peaks = new int[BucketCount];
            var maxPeak = 0;
            var maxIndex = -1;

            for (var index = 0; index < BucketCount; index++)
            {
                var bucketSlot = startBucket.AddMinutes(index * BucketMinutes);
                var value = _bucketPeaks.TryGetValue(bucketSlot, out var peak) ? peak : 0;
                peaks[index] = value;
                if (value > 0 && value >= maxPeak)
                {
                    maxPeak = value;
                    maxIndex = index;
                }
            }

            return new PeakHistorySnapshot(peaks, maxPeak, maxIndex, currentBucket);
        }
    }

    public IReadOnlyList<PeakBucketEntry> ExportEntries(DateTimeOffset nowUtc)
    {
        lock (_syncRoot)
        {
            var currentBucket = TruncateToBucket(nowUtc);
            PruneOlderThanWindowLocked(currentBucket);

            var result = new List<PeakBucketEntry>(_bucketPeaks.Count);
            foreach (var pair in _bucketPeaks)
            {
                if (pair.Value > 0)
                {
                    result.Add(new PeakBucketEntry(pair.Key, pair.Value));
                }
            }

            result.Sort((first, second) => first.BucketStartUtc.CompareTo(second.BucketStartUtc));
            return result;
        }
    }

    public static DateTimeOffset TruncateToBucket(DateTimeOffset timestamp)
    {
        var utc = timestamp.ToUniversalTime();
        var flooredMinute = (utc.Minute / BucketMinutes) * BucketMinutes;
        return new DateTimeOffset(utc.Year, utc.Month, utc.Day, utc.Hour, flooredMinute, 0, TimeSpan.Zero);
    }

    private static DateTimeOffset GetWindowStartBucket(DateTimeOffset currentBucket)
    {
        return currentBucket.AddMinutes(-((BucketCount - 1) * BucketMinutes));
    }

    private bool PruneOlderThanWindowLocked(DateTimeOffset currentBucket)
    {
        var cutoffBucket = GetWindowStartBucket(currentBucket);
        List<DateTimeOffset>? expiredBuckets = null;

        foreach (var bucketKey in _bucketPeaks.Keys)
        {
            if (bucketKey < cutoffBucket)
            {
                expiredBuckets ??= [];
                expiredBuckets.Add(bucketKey);
            }
        }

        if (expiredBuckets is null)
        {
            return false;
        }

        foreach (var expired in expiredBuckets)
        {
            _bucketPeaks.Remove(expired);
        }

        return true;
    }
}
