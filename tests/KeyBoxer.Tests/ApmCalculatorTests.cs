using KeyBoxer.Services;
using Xunit;

namespace KeyBoxer.Tests;

public sealed class ApmCalculatorTests
{
    [Theory]
    [InlineData(5, 10, 120.0)]
    [InlineData(10, 10, 60.0)]
    [InlineData(30, 10, 20.0)]
    [InlineData(60, 10, 10.0)]
    public void ComputeRawApm_ScalesCountByWindowLength(int windowSeconds, int pressCount, double expectedApm)
    {
        var calculator = new ApmCalculator(windowSeconds);
        for (var index = 0; index < pressCount; index++)
        {
            calculator.RecordKeyPress(TimeSpan.FromMilliseconds(1000 + index * 100));
        }

        var actualApm = calculator.ComputeRawApm(TimeSpan.FromSeconds(4));
        Assert.Equal(expectedApm, actualApm, precision: 5);
    }

    [Fact]
    public void ComputeRawApm_ExcludesEventsOlderThanWindow()
    {
        var calculator = new ApmCalculator(windowSeconds: 10);
        calculator.RecordKeyPress(TimeSpan.FromSeconds(1));
        calculator.RecordKeyPress(TimeSpan.FromSeconds(5));
        calculator.RecordKeyPress(TimeSpan.FromSeconds(9));

        Assert.Equal(18.0, calculator.ComputeRawApm(TimeSpan.FromSeconds(10)), precision: 5);
        Assert.Equal(12.0, calculator.ComputeRawApm(TimeSpan.FromSeconds(11)), precision: 5);
        Assert.Equal(6.0, calculator.ComputeRawApm(TimeSpan.FromSeconds(16)), precision: 5);
        Assert.Equal(0.0, calculator.ComputeRawApm(TimeSpan.FromSeconds(20)), precision: 5);
    }

    [Fact]
    public void Update_SmoothlyConvergesAndSnapsToZero()
    {
        var calculator = new ApmCalculator(windowSeconds: 10, smoothingTauSeconds: 0.25);
        calculator.Update(TimeSpan.FromSeconds(0));

        for (var index = 0; index < 20; index++)
        {
            calculator.RecordKeyPress(TimeSpan.FromMilliseconds(50 + index * 10));
        }

        var firstStep = calculator.Update(TimeSpan.FromMilliseconds(350));
        var secondStep = calculator.Update(TimeSpan.FromMilliseconds(600));
        var settledStep = calculator.Update(TimeSpan.FromMilliseconds(2600));

        Assert.True(firstStep > 0 && firstStep < 120);
        Assert.True(secondStep > firstStep && secondStep <= 120);
        Assert.Equal(120, settledStep);

        var currentTime = TimeSpan.FromSeconds(12.0);
        var displayedAfterStop = calculator.Update(currentTime);
        for (var step = 0; step < 80; step++)
        {
            currentTime += TimeSpan.FromMilliseconds(50);
            displayedAfterStop = calculator.Update(currentTime);
        }

        Assert.Equal(0, displayedAfterStop);
        Assert.Equal(0.0, calculator.DisplayedApm);
    }

    [Fact]
    public void SwitchingWindowSeconds_UsesRetainedEventsWithinSixtySeconds()
    {
        var calculator = new ApmCalculator(windowSeconds: 10);
        calculator.RecordKeyPress(TimeSpan.FromSeconds(10));
        calculator.RecordKeyPress(TimeSpan.FromSeconds(25));
        calculator.RecordKeyPress(TimeSpan.FromSeconds(35));

        Assert.Equal(6.0, calculator.ComputeRawApm(TimeSpan.FromSeconds(40)), precision: 5);

        calculator.WindowSeconds = 60;
        Assert.Equal(3.0, calculator.ComputeRawApm(TimeSpan.FromSeconds(40)), precision: 5);
    }
}
