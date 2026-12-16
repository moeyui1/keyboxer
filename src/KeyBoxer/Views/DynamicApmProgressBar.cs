using System.Windows;
using System.Windows.Media;
using KeyBoxer.Models;
using KeyBoxer.Services;

namespace KeyBoxer.Views;

public sealed class DynamicApmProgressBar : FrameworkElement
{
    private double _smoothApm;
    private double _phaseSeconds;
    private double _elapsedSeconds;
    private bool _isLightSurface;
    private bool _enableSpeedColoring = true;
    private bool _useHighContrastOutline;
    private double _trackWidth = 96.0;
    private double _trackHeight = 12.0;

    public void ConfigureMetrics(
        OverlaySizePreset sizePreset,
        bool isLightSurface,
        bool enableSpeedColoring,
        bool useHighContrastOutline)
    {
        (_trackWidth, _trackHeight) = sizePreset switch
        {
            OverlaySizePreset.Small => (74.0, 9.5),
            OverlaySizePreset.Large => (124.0, 14.5),
            _ => (96.0, 11.5)
        };

        _isLightSurface = isLightSurface;
        _enableSpeedColoring = enableSpeedColoring;
        _useHighContrastOutline = useHighContrastOutline;
        InvalidateMeasure();
        InvalidateVisual();
    }

    public void UpdateState(double smoothApm, double deltaSeconds)
    {
        var clampedApm = Math.Max(0.0, smoothApm);
        var state = ApmProgressBarResolver.Resolve(clampedApm, _isLightSurface, _enableSpeedColoring);
        var changed = Math.Abs(clampedApm - _smoothApm) > 0.05 || (clampedApm > 0.05 && deltaSeconds > 0.0);

        _smoothApm = clampedApm;
        if (deltaSeconds > 0.0)
        {
            _elapsedSeconds = (_elapsedSeconds + deltaSeconds) % 1000.0;
        }

        if (state.ShimmerSpeed > 0.0 && deltaSeconds > 0.0)
        {
            _phaseSeconds = (_phaseSeconds + deltaSeconds * state.ShimmerSpeed) % 1000.0;
        }

        if (changed)
        {
            InvalidateVisual();
        }
    }

    protected override System.Windows.Size MeasureOverride(System.Windows.Size availableSize)
    {
        var horizontalOverflowPad = 8.0;
        var verticalOverflowPad = 6.0;
        return new System.Windows.Size(
            Math.Ceiling(_trackWidth + horizontalOverflowPad * 2.0),
            Math.Ceiling(_trackHeight + verticalOverflowPad * 2.0));
    }

    protected override void OnRender(DrawingContext drawingContext)
    {
        var state = ApmProgressBarResolver.Resolve(_smoothApm, _isLightSurface, _enableSpeedColoring);
        var startColor = ParseColor(state.StartHex);
        var endColor = ParseColor(state.EndHex);
        var glowColor = ParseColor(state.GlowHex);

        var shake = ApmProgressBarResolver.ComputeOverdriveShake(
            _smoothApm,
            _elapsedSeconds,
            intensityScale: 1.15,
            phaseOffsetRadians: 0.55);
        var trembleX = shake.OffsetX;
        var trembleY = shake.OffsetY;
        var pulse = 0.0;
        if (state.IsOverflowing)
        {
            pulse = 0.5 + 0.5 * Math.Sin(_phaseSeconds * 7.5);
        }

        var trackLeft = (ActualWidth - _trackWidth) / 2.0 + trembleX;
        var trackTop = (ActualHeight - _trackHeight) / 2.0 + trembleY;
        var trackRect = new Rect(trackLeft, trackTop, _trackWidth, _trackHeight);
        var radius = _trackHeight / 2.0;

        if (state.IsOverflowing)
        {
            DrawOverflowHalo(drawingContext, trackRect, radius, glowColor, state.OverflowIntensity, pulse);
        }

        var trackBgColor = _useHighContrastOutline
            ? System.Windows.Media.Color.FromArgb(148, 12, 16, 24)
            : (_isLightSurface
                ? System.Windows.Media.Color.FromArgb(46, 15, 23, 42)
                : System.Windows.Media.Color.FromArgb(62, 255, 255, 255));
        var trackBorderColor = state.IsOverflowing
            ? System.Windows.Media.Color.FromArgb((byte)(175 + pulse * 70), glowColor.R, glowColor.G, glowColor.B)
            : (_useHighContrastOutline
                ? System.Windows.Media.Color.FromArgb(190, 0, 0, 0)
                : (_isLightSurface
                    ? System.Windows.Media.Color.FromArgb(64, 15, 23, 42)
                    : System.Windows.Media.Color.FromArgb(72, 255, 255, 255)));

        var trackBrush = new SolidColorBrush(trackBgColor);
        var trackPen = new System.Windows.Media.Pen(new SolidColorBrush(trackBorderColor), state.IsOverflowing ? 1.25 : 1.0);
        drawingContext.DrawRoundedRectangle(trackBrush, trackPen, trackRect, radius, radius);

        DrawTrackNotches(drawingContext, trackRect);

        if (state.FillRatio > 0.002)
        {
            var bulge = state.IsOverflowing ? (1.0 + state.OverflowIntensity * 1.4) * (0.65 + 0.35 * pulse) : 0.0;
            var rightBulge = state.IsOverflowing ? bulge * 2.1 : 0.0;
            var rawFillWidth = Math.Max(_trackHeight * 0.72, _trackWidth * state.FillRatio);
            var fillRect = new Rect(
                trackRect.Left - bulge * 0.35,
                trackRect.Top - bulge * 0.65,
                Math.Min(_trackWidth + rightBulge, rawFillWidth + rightBulge),
                _trackHeight + bulge * 1.3);
            var fillRadius = fillRect.Height / 2.0;

            var fillGradient = new System.Windows.Media.LinearGradientBrush
            {
                StartPoint = new System.Windows.Point(0, 0.5),
                EndPoint = new System.Windows.Point(1, 0.5)
            };
            fillGradient.GradientStops.Add(new GradientStop(startColor, 0.0));
            fillGradient.GradientStops.Add(new GradientStop(endColor, state.IsOverflowing ? 0.78 : 1.0));
            if (state.IsOverflowing)
            {
                fillGradient.GradientStops.Add(new GradientStop(System.Windows.Media.Color.FromRgb(255, 252, 235), 1.0));
            }

            var clipGeometry = new RectangleGeometry(fillRect, fillRadius, fillRadius);
            drawingContext.DrawGeometry(fillGradient, null, clipGeometry);

            drawingContext.PushClip(clipGeometry);
            DrawEnergyShimmer(drawingContext, fillRect, state.IsOverflowing, pulse);
            DrawTopSpecularHighlight(drawingContext, fillRect);
            drawingContext.Pop();

            DrawLeadingTipFlare(drawingContext, fillRect, glowColor, state.IsOverflowing, pulse);
        }

        if (state.IsOverflowing)
        {
            DrawOverflowSparks(drawingContext, trackRect, glowColor, endColor, state.OverflowIntensity);
        }
    }

    private void DrawTrackNotches(DrawingContext drawingContext, Rect trackRect)
    {
        var notchColor = _isLightSurface
            ? System.Windows.Media.Color.FromArgb(44, 15, 23, 42)
            : System.Windows.Media.Color.FromArgb(46, 255, 255, 255);
        var notchPen = new System.Windows.Media.Pen(new SolidColorBrush(notchColor), 0.9);
        for (var step = 1; step <= 3; step++)
        {
            var notchX = trackRect.Left + trackRect.Width * (step * 0.25);
            drawingContext.DrawLine(
                notchPen,
                new System.Windows.Point(notchX, trackRect.Top + 2.0),
                new System.Windows.Point(notchX, trackRect.Bottom - 2.0));
        }
    }

    private void DrawEnergyShimmer(DrawingContext drawingContext, Rect fillRect, bool isOverflowing, double pulse)
    {
        var stripeSpacing = Math.Max(11.0, fillRect.Height * 1.15);
        var stripeWidth = stripeSpacing * 0.36;
        var shift = (_phaseSeconds * 28.0) % stripeSpacing;
        var skew = fillRect.Height * 0.65;
        var stripeAlpha = (byte)(isOverflowing ? (90 + pulse * 55) : 64);
        var stripeBrush = new SolidColorBrush(System.Windows.Media.Color.FromArgb(stripeAlpha, 255, 255, 255));

        for (var x = fillRect.Left - stripeSpacing * 2.0 + shift; x < fillRect.Right + stripeSpacing; x += stripeSpacing)
        {
            var figure = new PathFigure(
                new System.Windows.Point(x, fillRect.Bottom + 1.0),
                [
                    new LineSegment(new System.Windows.Point(x + skew, fillRect.Top - 1.0), true),
                    new LineSegment(new System.Windows.Point(x + skew + stripeWidth, fillRect.Top - 1.0), true),
                    new LineSegment(new System.Windows.Point(x + stripeWidth, fillRect.Bottom + 1.0), true)
                ],
                closed: true);
            var geometry = new PathGeometry([figure]);
            drawingContext.DrawGeometry(stripeBrush, null, geometry);
        }
    }

    private static void DrawTopSpecularHighlight(DrawingContext drawingContext, Rect fillRect)
    {
        var highlightRect = new Rect(
            fillRect.Left + 1.5,
            fillRect.Top + 1.0,
            Math.Max(0.0, fillRect.Width - 3.0),
            Math.Max(1.5, fillRect.Height * 0.34));
        var highlightBrush = new System.Windows.Media.LinearGradientBrush(
            System.Windows.Media.Color.FromArgb(115, 255, 255, 255),
            System.Windows.Media.Color.FromArgb(0, 255, 255, 255),
            90.0);
        drawingContext.DrawRoundedRectangle(highlightBrush, null, highlightRect, highlightRect.Height / 2.0, highlightRect.Height / 2.0);
    }

    private static void DrawLeadingTipFlare(
        DrawingContext drawingContext,
        Rect fillRect,
        System.Windows.Media.Color glowColor,
        bool isOverflowing,
        double pulse)
    {
        var centerX = fillRect.Right - Math.Min(fillRect.Height * 0.35, fillRect.Width * 0.3);
        var centerY = fillRect.Top + fillRect.Height / 2.0;
        var flareRadius = isOverflowing
            ? fillRect.Height * (0.68 + pulse * 0.24)
            : fillRect.Height * 0.48;

        var radial = new RadialGradientBrush(
            System.Windows.Media.Color.FromArgb((byte)(isOverflowing ? 235 : 185), 255, 255, 255),
            System.Windows.Media.Color.FromArgb(0, glowColor.R, glowColor.G, glowColor.B));
        drawingContext.DrawEllipse(radial, null, new System.Windows.Point(centerX, centerY), flareRadius, flareRadius * 0.82);
    }

    private static void DrawOverflowHalo(
        DrawingContext drawingContext,
        Rect trackRect,
        double radius,
        System.Windows.Media.Color glowColor,
        double overflowIntensity,
        double pulse)
    {
        var outerExpand = 3.2 + overflowIntensity * 2.6 + pulse * 1.4;
        var outerRect = new Rect(
            trackRect.Left - outerExpand * 0.6,
            trackRect.Top - outerExpand,
            trackRect.Width + outerExpand * 1.9,
            trackRect.Height + outerExpand * 2.0);
        var outerBrush = new SolidColorBrush(System.Windows.Media.Color.FromArgb(
            (byte)(46 + overflowIntensity * 34 + pulse * 26),
            glowColor.R,
            glowColor.G,
            glowColor.B));
        drawingContext.DrawRoundedRectangle(outerBrush, null, outerRect, radius + outerExpand, radius + outerExpand);

        var midExpand = outerExpand * 0.55;
        var midRect = new Rect(
            trackRect.Left - midExpand * 0.5,
            trackRect.Top - midExpand,
            trackRect.Width + midExpand * 1.6,
            trackRect.Height + midExpand * 2.0);
        var midBrush = new SolidColorBrush(System.Windows.Media.Color.FromArgb(
            (byte)(76 + overflowIntensity * 45 + pulse * 30),
            255,
            196,
            72));
        drawingContext.DrawRoundedRectangle(midBrush, null, midRect, radius + midExpand, radius + midExpand);
    }

    private void DrawOverflowSparks(
        DrawingContext drawingContext,
        Rect trackRect,
        System.Windows.Media.Color glowColor,
        System.Windows.Media.Color hotColor,
        double overflowIntensity)
    {
        const int sparkCount = 9;
        for (var index = 0; index < sparkCount; index++)
        {
            var seed = index * 0.371;
            var life = (_phaseSeconds * (1.35 + (index % 3) * 0.35) + seed) % 1.0;
            var alpha = (byte)Math.Clamp((1.0 - life) * (190.0 + overflowIntensity * 65.0), 0.0, 255.0);
            if (alpha < 12)
            {
                continue;
            }

            var isRightBurst = index < 5;
            double sparkX;
            double sparkY;
            if (isRightBurst)
            {
                var spreadAngle = ((index - 2.0) / 2.2) * 0.95;
                var distance = 2.0 + life * (6.5 + overflowIntensity * 4.5);
                sparkX = trackRect.Right - 1.0 + Math.Cos(spreadAngle) * distance;
                sparkY = trackRect.Top + trackRect.Height / 2.0 + Math.Sin(spreadAngle) * distance * 1.15;
            }
            else
            {
                var edgeRatio = 0.25 + ((index - 5) / 3.5) * 0.7;
                var goUp = (index % 2) == 0;
                sparkX = trackRect.Left + trackRect.Width * edgeRatio + life * 3.5;
                sparkY = (goUp ? trackRect.Top : trackRect.Bottom) + (goUp ? -1.0 : 1.0) * (1.0 + life * (4.0 + overflowIntensity * 2.5));
            }

            var sparkRadius = Math.Max(0.8, (1.0 - life * 0.55) * (1.6 + overflowIntensity * 0.9));
            var color = (index % 2 == 0) ? hotColor : glowColor;
            var brush = new SolidColorBrush(System.Windows.Media.Color.FromArgb(alpha, color.R, color.G, color.B));
            drawingContext.DrawEllipse(brush, null, new System.Windows.Point(sparkX, sparkY), sparkRadius, sparkRadius);
        }
    }

    private static System.Windows.Media.Color ParseColor(string hex)
    {
        var rgb = AppSettings.ParseRgbHexOrFallback(hex, (34, 245, 200));
        return System.Windows.Media.Color.FromRgb(rgb.Red, rgb.Green, rgb.Blue);
    }
}
