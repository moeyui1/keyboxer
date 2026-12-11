using System.IO;
using KeyBoxer.Services;
using Xunit;

namespace KeyBoxer.Tests;

public sealed class HourlyPeakHistoryTests : IDisposable
{
    private readonly string _tempDirectory;

    public HourlyPeakHistoryTests()
    {
        _tempDirectory = Path.Combine(Path.GetTempPath(), "KeyBoxerPeakTests_" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_tempDirectory);
    }

    [Fact]
    public void RecordApm_RetainsPeakPer5MinuteBucketAndBuildsRolling3HourSnapshot()
    {
        var history = new HourlyPeakHistory();
        var nowUtc = new DateTimeOffset(2026, 12, 11, 20, 17, 30, TimeSpan.Zero);

        Assert.True(history.RecordApm(110, nowUtc.AddMinutes(-60)));
        Assert.True(history.RecordApm(185, nowUtc.AddMinutes(-20)));
        Assert.False(history.RecordApm(120, nowUtc.AddMinutes(-20).AddSeconds(30)));
        Assert.True(history.RecordApm(140, nowUtc));

        var snapshot = history.GetSnapshot(nowUtc);

        Assert.Equal(HourlyPeakHistory.BucketCount, snapshot.BucketPeaks.Count);
        Assert.Equal(185, snapshot.MaxPeakApm);
        Assert.Equal(31, snapshot.PeakBucketIndex);
        Assert.Equal(110, snapshot.BucketPeaks[23]);
        Assert.Equal(185, snapshot.BucketPeaks[31]);
        Assert.Equal(140, snapshot.BucketPeaks[35]);
    }

    [Fact]
    public void RecordApm_PrunesBucketsOlderThan3Hours()
    {
        var history = new HourlyPeakHistory();
        var startUtc = new DateTimeOffset(2026, 12, 11, 10, 0, 0, TimeSpan.Zero);

        history.RecordApm(250, startUtc);
        history.RecordApm(130, startUtc.AddHours(3));

        var snapshot = history.GetSnapshot(startUtc.AddHours(3));
        Assert.Equal(130, snapshot.MaxPeakApm);
        Assert.Equal(35, snapshot.PeakBucketIndex);
    }

    [Fact]
    public void PeakHistoryStore_RoundTripsAndHandlesCorruptFiles()
    {
        var filePath = Path.Combine(_tempDirectory, "peak-history.json");
        var store = new PeakHistoryStore(filePath);
        var nowUtc = new DateTimeOffset(2026, 12, 11, 20, 30, 0, TimeSpan.Zero);

        var history = new HourlyPeakHistory();
        history.RecordApm(95, nowUtc.AddMinutes(-45));
        history.RecordApm(210, nowUtc);
        store.Save(history, nowUtc);

        var loaded = store.Load(nowUtc);
        var snapshot = loaded.GetSnapshot(nowUtc);
        Assert.Equal(210, snapshot.MaxPeakApm);
        Assert.Equal(95, snapshot.BucketPeaks[26]);
        Assert.Equal(210, snapshot.BucketPeaks[35]);

        File.WriteAllText(filePath, "{ bad json");
        var fallback = store.Load(nowUtc);
        Assert.Equal(0, fallback.GetSnapshot(nowUtc).MaxPeakApm);
    }

    public void Dispose()
    {
        if (Directory.Exists(_tempDirectory))
        {
            Directory.Delete(_tempDirectory, recursive: true);
        }
    }
}
