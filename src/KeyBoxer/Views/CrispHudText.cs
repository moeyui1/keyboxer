using System.Globalization;
using System.Windows;
using System.Windows.Media;

namespace KeyBoxer.Views;

public sealed class CrispHudText : FrameworkElement
{
    public static readonly DependencyProperty TextProperty = DependencyProperty.Register(
        nameof(Text),
        typeof(string),
        typeof(CrispHudText),
        new FrameworkPropertyMetadata(string.Empty, FrameworkPropertyMetadataOptions.AffectsMeasure | FrameworkPropertyMetadataOptions.AffectsRender));

    public static readonly DependencyProperty FontFamilyProperty = DependencyProperty.Register(
        nameof(FontFamily),
        typeof(System.Windows.Media.FontFamily),
        typeof(CrispHudText),
        new FrameworkPropertyMetadata(System.Windows.SystemFonts.MessageFontFamily, FrameworkPropertyMetadataOptions.AffectsMeasure | FrameworkPropertyMetadataOptions.AffectsRender));

    public static readonly DependencyProperty FontSizeProperty = DependencyProperty.Register(
        nameof(FontSize),
        typeof(double),
        typeof(CrispHudText),
        new FrameworkPropertyMetadata(16.0, FrameworkPropertyMetadataOptions.AffectsMeasure | FrameworkPropertyMetadataOptions.AffectsRender));

    public static readonly DependencyProperty FontWeightProperty = DependencyProperty.Register(
        nameof(FontWeight),
        typeof(FontWeight),
        typeof(CrispHudText),
        new FrameworkPropertyMetadata(FontWeights.SemiBold, FrameworkPropertyMetadataOptions.AffectsMeasure | FrameworkPropertyMetadataOptions.AffectsRender));

    public static readonly DependencyProperty ForegroundProperty = DependencyProperty.Register(
        nameof(Foreground),
        typeof(System.Windows.Media.Brush),
        typeof(CrispHudText),
        new FrameworkPropertyMetadata(System.Windows.Media.Brushes.White, FrameworkPropertyMetadataOptions.AffectsRender));

    public static readonly DependencyProperty OutlineBrushProperty = DependencyProperty.Register(
        nameof(OutlineBrush),
        typeof(System.Windows.Media.Brush),
        typeof(CrispHudText),
        new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsMeasure | FrameworkPropertyMetadataOptions.AffectsRender));

    public static readonly DependencyProperty OutlineThicknessProperty = DependencyProperty.Register(
        nameof(OutlineThickness),
        typeof(double),
        typeof(CrispHudText),
        new FrameworkPropertyMetadata(0.0, FrameworkPropertyMetadataOptions.AffectsMeasure | FrameworkPropertyMetadataOptions.AffectsRender));

    public static readonly DependencyProperty UseTabularDigitsProperty = DependencyProperty.Register(
        nameof(UseTabularDigits),
        typeof(bool),
        typeof(CrispHudText),
        new FrameworkPropertyMetadata(false, FrameworkPropertyMetadataOptions.AffectsMeasure | FrameworkPropertyMetadataOptions.AffectsRender));

    public string Text
    {
        get => (string)GetValue(TextProperty);
        set => SetValue(TextProperty, value);
    }

    public System.Windows.Media.FontFamily FontFamily
    {
        get => (System.Windows.Media.FontFamily)GetValue(FontFamilyProperty);
        set => SetValue(FontFamilyProperty, value);
    }

    public double FontSize
    {
        get => (double)GetValue(FontSizeProperty);
        set => SetValue(FontSizeProperty, value);
    }

    public FontWeight FontWeight
    {
        get => (FontWeight)GetValue(FontWeightProperty);
        set => SetValue(FontWeightProperty, value);
    }

    public System.Windows.Media.Brush Foreground
    {
        get => (System.Windows.Media.Brush)GetValue(ForegroundProperty);
        set => SetValue(ForegroundProperty, value);
    }

    public System.Windows.Media.Brush? OutlineBrush
    {
        get => (System.Windows.Media.Brush?)GetValue(OutlineBrushProperty);
        set => SetValue(OutlineBrushProperty, value);
    }

    public double OutlineThickness
    {
        get => (double)GetValue(OutlineThicknessProperty);
        set => SetValue(OutlineThicknessProperty, value);
    }

    public bool UseTabularDigits
    {
        get => (bool)GetValue(UseTabularDigitsProperty);
        set => SetValue(UseTabularDigitsProperty, value);
    }

    protected override System.Windows.Size MeasureOverride(System.Windows.Size availableSize)
    {
        var text = Text;
        if (string.IsNullOrEmpty(text))
        {
            return new System.Windows.Size(0, 0);
        }

        var pixelsPerDip = VisualTreeHelper.GetDpi(this).PixelsPerDip;
        var typeface = new Typeface(FontFamily, FontStyles.Normal, FontWeight, FontStretches.Normal);
        var pad = HasVisibleOutline() ? Math.Ceiling(OutlineThickness * 0.65) : 0.0;

        if (UseTabularDigits && IsAllAsciiDigits(text))
        {
            var sampleZero = CreateFormattedText("0", typeface, pixelsPerDip);
            return new System.Windows.Size(
                Math.Ceiling(sampleZero.WidthIncludingTrailingWhitespace * text.Length + pad * 2.0),
                Math.Ceiling(sampleZero.Height + pad * 2.0));
        }

        var formatted = CreateFormattedText(text, typeface, pixelsPerDip);
        return new System.Windows.Size(
            Math.Ceiling(formatted.WidthIncludingTrailingWhitespace + pad * 2.0),
            Math.Ceiling(formatted.Height + pad * 2.0));
    }

    protected override void OnRender(DrawingContext drawingContext)
    {
        var text = Text;
        if (string.IsNullOrEmpty(text))
        {
            return;
        }

        var pixelsPerDip = VisualTreeHelper.GetDpi(this).PixelsPerDip;
        var typeface = new Typeface(FontFamily, FontStyles.Normal, FontWeight, FontStretches.Normal);
        var hasOutline = HasVisibleOutline();
        var pad = hasOutline ? Math.Ceiling(OutlineThickness * 0.65) : 0.0;

        System.Windows.Media.Pen? outlinePen = null;
        if (hasOutline)
        {
            outlinePen = new System.Windows.Media.Pen(OutlineBrush, OutlineThickness)
            {
                LineJoin = PenLineJoin.Round,
                StartLineCap = PenLineCap.Round,
                EndLineCap = PenLineCap.Round
            };
            outlinePen.Freeze();
        }

        if (UseTabularDigits && IsAllAsciiDigits(text))
        {
            var zeroSample = CreateFormattedText("0", typeface, pixelsPerDip);
            var cellWidth = zeroSample.WidthIncludingTrailingWhitespace;
            var totalTextWidth = cellWidth * text.Length;
            var startX = Math.Max(pad, ActualWidth - pad - totalTextWidth);
            var originY = Math.Max(pad, (ActualHeight - zeroSample.Height) / 2.0);

            for (var index = 0; index < text.Length; index++)
            {
                var glyph = CreateFormattedText(text[index].ToString(), typeface, pixelsPerDip);
                var glyphX = startX + index * cellWidth + (cellWidth - glyph.WidthIncludingTrailingWhitespace) / 2.0;
                var origin = new System.Windows.Point(glyphX, originY);
                DrawGlyph(drawingContext, glyph, origin, outlinePen);
            }

            return;
        }

        var formatted = CreateFormattedText(text, typeface, pixelsPerDip);
        var singleOrigin = new System.Windows.Point(pad, Math.Max(pad, (ActualHeight - formatted.Height) / 2.0));
        DrawGlyph(drawingContext, formatted, singleOrigin, outlinePen);
    }

    private static void DrawGlyph(
        DrawingContext drawingContext,
        FormattedText formattedText,
        System.Windows.Point origin,
        System.Windows.Media.Pen? outlinePen)
    {
        if (outlinePen is not null)
        {
            var geometry = formattedText.BuildGeometry(origin);
            drawingContext.DrawGeometry(null, outlinePen, geometry);
        }

        drawingContext.DrawText(formattedText, origin);
    }

    private FormattedText CreateFormattedText(string value, Typeface typeface, double pixelsPerDip)
    {
        return new FormattedText(
            value,
            CultureInfo.InvariantCulture,
            System.Windows.FlowDirection.LeftToRight,
            typeface,
            FontSize,
            Foreground,
            pixelsPerDip);
    }

    private bool HasVisibleOutline()
    {
        return OutlineBrush is not null && OutlineThickness > 0.05;
    }

    private static bool IsAllAsciiDigits(string text)
    {
        foreach (var ch in text)
        {
            if (ch < '0' || ch > '9')
            {
                return false;
            }
        }

        return text.Length > 0;
    }
}
