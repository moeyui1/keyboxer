using KeyBoxer.Services;
using Xunit;

namespace KeyBoxer.Tests;

public sealed class WindowSpringAnimatorTests
{
    [Fact]
    public void AnimateTo_ConvergesMonotonicallyWithoutOvershootAndStops()
    {
        var animator = new WindowSpringAnimator();
        var start = new WindowPoint(1800, 180);
        var target = new WindowPoint(480, 720);

        animator.SnapTo(start);
        animator.AnimateTo(start, target, smoothTimeSeconds: 0.07);
        Assert.True(animator.IsRunning);

        var previous = start;
        for (var frame = 0; frame < 60 && animator.IsRunning; frame++)
        {
            var current = animator.Step(1.0 / 60.0);
            Assert.True(current.Left <= previous.Left + 0.01, "Expected monotonic X movement without overshoot");
            Assert.True(current.Left >= target.Left - 0.01, "Expected no X overshoot past target");
            Assert.True(current.Top >= previous.Top - 0.01, "Expected monotonic Y movement without overshoot");
            Assert.True(current.Top <= target.Top + 0.01, "Expected no Y overshoot past target");
            previous = current;
        }

        Assert.False(animator.IsRunning);
        Assert.Equal(target.Left, animator.Current.Left, precision: 3);
        Assert.Equal(target.Top, animator.Current.Top, precision: 3);
    }

    [Fact]
    public void AnimateTo_MidFlightRetargetKeepsContinuousPosition()
    {
        var animator = new WindowSpringAnimator();
        animator.SnapTo(new WindowPoint(100, 100));
        animator.AnimateTo(new WindowPoint(100, 100), new WindowPoint(900, 100), smoothTimeSeconds: 0.08);

        for (var frame = 0; frame < 5; frame++)
        {
            animator.Step(1.0 / 60.0);
        }

        var beforeRetarget = animator.Current;
        animator.AnimateTo(new WindowPoint(0, 0), new WindowPoint(900, 500), smoothTimeSeconds: 0.08);

        Assert.Equal(beforeRetarget.Left, animator.Current.Left, precision: 5);
        Assert.Equal(beforeRetarget.Top, animator.Current.Top, precision: 5);
        Assert.True(animator.IsRunning);
    }

    [Fact]
    public void PlanTransition_UsesDirectSpringForShortMovesAndDirectionalPortalForLargeSpans()
    {
        var shortPlan = WindowSpringAnimator.PlanTransition(
            new WindowPoint(500, 400),
            new WindowPoint(680, 440));
        Assert.False(shortPlan.UsePortal);

        var longPlan = WindowSpringAnimator.PlanTransition(
            new WindowPoint(1800, 200),
            new WindowPoint(400, 200));
        Assert.True(longPlan.UsePortal);
        Assert.Equal(1800 - WindowSpringAnimator.PortalDepartDistanceDip, longPlan.DepartTarget.Left, precision: 3);
        Assert.Equal(400 + WindowSpringAnimator.PortalArriveDistanceDip, longPlan.ArriveStart.Left, precision: 3);
        Assert.Equal(200, longPlan.DepartTarget.Top, precision: 3);
        Assert.Equal(200, longPlan.ArriveStart.Top, precision: 3);
    }

    [Fact]
    public void PlanTransition_ScalesThresholdsWhenAnimatingInPhysicalPixels()
    {
        var shortInPhysical = WindowSpringAnimator.PlanTransition(
            new WindowPoint(100, 100),
            new WindowPoint(600, 100),
            coordinateScale: 2.0);

        Assert.False(shortInPhysical.UsePortal);

        var longInPhysical = WindowSpringAnimator.PlanTransition(
            new WindowPoint(100, 100),
            new WindowPoint(1200, 100),
            coordinateScale: 2.0);

        Assert.True(longInPhysical.UsePortal);
        Assert.Equal(100 + WindowSpringAnimator.PortalDepartDistanceDip * 2.0, longInPhysical.DepartTarget.Left, precision: 3);
        Assert.Equal(1200 - WindowSpringAnimator.PortalArriveDistanceDip * 2.0, longInPhysical.ArriveStart.Left, precision: 3);
    }
}
