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
    public void RecordApm_RetainsPeakPerHourAndBuildsRolling24HourSnapshot()
    {
        var history = new HourlyPeakHistory();
        var baseHour = new DateTimeOffset(2026, 12, 11, 20, 15, 0, TimeSpan.Zero);

        Assert.True(history.RecordApm(110, baseHour.AddHours(-5)));
        Assert.True(history.RecordApm(185, baseHour.AddHours(-2)));
        Assert.False(history.RecordApm(120, baseHour.AddHours(-2).AddMinutes(10)));
        Assert.True(history.RecordApm(140, baseHour));

        var snapshot = history.GetSnapshot(baseHour);

        Assert.Equal(HourlyPeakHistory.WindowHours, snapshot.HourlyPeaks.Count);
        Assert.Equal(185, snapshot.MaxPeakApm);
        Assert.Equal(21, snapshot.PeakHourIndex);
        Assert.Equal(110, snapshot.HourlyPeaks[18]);
        Assert.Equal(185, snapshot.HourlyPeaks[21]);
        Assert.Equal(140, snapshot.HourlyPeaks[23]);
    }

    [Fact]
    public void RecordApm_PrunesBucketsOlderThan24Hours()
    {
        var history = new HourlyPeakHistory();
        var startHour = new DateTimeOffset(2026, 12, 10, 10, 0, 0, TimeSpan.Zero);

        history.RecordApm(250, startHour);
        history.RecordApm(130, startHour.AddHours(24));

        var snapshot = history.GetSnapshot(startHour.AddHours(24));
        Assert.Equal(130, snapshot.MaxPeakApm);
        Assert.Equal(23, snapshot.PeakHourIndex);
    }

    [Fact]
    public void PeakHistoryStore_RoundTripsAndHandlesCorruptFiles()
    {
        var filePath = Path.Combine(_tempDirectory, "peak-history.json");
        var store = new PeakHistoryStore(filePath);
        var nowUtc = new DateTimeOffset(2026, 12, 11, 20, 30, 0, TimeSpan.Zero);

        var history = new HourlyPeakHistory();
        history.RecordApm(95, nowUtc.AddHours(-3));
        history.RecordApm(210, nowUtc);
        store.Save(history, nowUtc);

        var loaded = store.Load(nowUtc);
        var snapshot = loaded.GetSnapshot(nowUtc);
        Assert.Equal(210, snapshot.MaxPeakApm);
        Assert.Equal(95, snapshot.HourlyPeaks[20]);
        Assert.Equal(210, snapshot.HourlyPeaks[23]);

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
