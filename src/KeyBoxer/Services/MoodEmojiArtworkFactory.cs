using System.Globalization;
using System.Windows;
using System.Windows.Media;

namespace KeyBoxer.Services;

public static class MoodEmojiArtworkFactory
{
    private static readonly Dictionary<MoodEmojiStage, ImageSource> Cache = new();
    private static readonly object CacheSync = new();

    public static ImageSource GetEmojiImage(MoodEmojiStage stage)
    {
        lock (CacheSync)
        {
            if (Cache.TryGetValue(stage, out var cached))
            {
                return cached;
            }

            var created = BuildEmojiImage(stage);
            Cache[stage] = created;
            return created;
        }
    }

    private static ImageSource BuildEmojiImage(MoodEmojiStage stage)
    {
        var rootGroup = new DrawingGroup();
        rootGroup.Children.Add(new GeometryDrawing(
            System.Windows.Media.Brushes.Transparent,
            null,
            new RectangleGeometry(new Rect(0, 0, 32, 32))));

        switch (stage)
        {
            case MoodEmojiStage.Idle:
                DrawIdleFace(rootGroup);
                break;
            case MoodEmojiStage.Relaxed:
                DrawRelaxedFace(rootGroup);
                break;
            case MoodEmojiStage.Focused:
                DrawFocusedFace(rootGroup);
                break;
            case MoodEmojiStage.Steaming:
                DrawSteamingFace(rootGroup);
                break;
            case MoodEmojiStage.Angry:
                DrawAngryFace(rootGroup);
                break;
            case MoodEmojiStage.Furious:
                DrawFuriousFace(rootGroup);
                break;
        }

        rootGroup.Freeze();
        var drawingImage = new DrawingImage(rootGroup);
        drawingImage.Freeze();
        return drawingImage;
    }

    private static void DrawFaceSphere(
        DrawingGroup group,
        System.Windows.Media.Color highlightColor,
        System.Windows.Media.Color midColor,
        System.Windows.Media.Color rimColor,
        System.Windows.Media.Color strokeColor)
    {
        var gradient = new RadialGradientBrush
        {
            Center = new System.Windows.Point(0.42, 0.34),
            GradientOrigin = new System.Windows.Point(0.36, 0.28),
            RadiusX = 0.68,
            RadiusY = 0.68
        };
        gradient.GradientStops.Add(new GradientStop(highlightColor, 0.0));
        gradient.GradientStops.Add(new GradientStop(midColor, 0.58));
        gradient.GradientStops.Add(new GradientStop(rimColor, 1.0));

        var rimPen = new System.Windows.Media.Pen(new SolidColorBrush(strokeColor), 1.0);
        group.Children.Add(new GeometryDrawing(gradient, rimPen, new EllipseGeometry(new System.Windows.Point(16, 16.5), 13.0, 13.0)));

        var sheenBrush = new RadialGradientBrush
        {
            Center = new System.Windows.Point(0.5, 0.5),
            GradientOrigin = new System.Windows.Point(0.5, 0.5),
            RadiusX = 0.5,
            RadiusY = 0.5
        };
        sheenBrush.GradientStops.Add(new GradientStop(System.Windows.Media.Color.FromArgb(115, 255, 255, 255), 0.0));
        sheenBrush.GradientStops.Add(new GradientStop(System.Windows.Media.Color.FromArgb(0, 255, 255, 255), 1.0));
        group.Children.Add(new GeometryDrawing(sheenBrush, null, new EllipseGeometry(new System.Windows.Point(12.2, 9.6), 5.6, 3.4)));
    }

    private static void DrawIdleFace(DrawingGroup group)
    {
        DrawFaceSphere(
            group,
            System.Windows.Media.Color.FromRgb(255, 241, 148),
            System.Windows.Media.Color.FromRgb(251, 207, 68),
            System.Windows.Media.Color.FromRgb(227, 159, 25),
            System.Windows.Media.Color.FromRgb(186, 125, 16));

        var inkPen = CreateInkPen(1.85);
        group.Children.Add(new GeometryDrawing(null, inkPen, Geometry.Parse("M 9.3,16.2 Q 11.7,18.7 14.1,16.2")));
        group.Children.Add(new GeometryDrawing(null, inkPen, Geometry.Parse("M 17.9,16.2 Q 20.3,18.7 22.7,16.2")));

        var mouthBrush = new SolidColorBrush(System.Windows.Media.Color.FromRgb(92, 46, 18));
        group.Children.Add(new GeometryDrawing(mouthBrush, null, new EllipseGeometry(new System.Windows.Point(16.0, 22.4), 2.1, 2.3)));

        DrawTinyLetter(group, "Z", 21.8, 1.4, 8.6, System.Windows.Media.Color.FromRgb(96, 165, 250));
        DrawTinyLetter(group, "z", 26.2, 6.2, 6.5, System.Windows.Media.Color.FromRgb(147, 197, 253));
    }

    private static void DrawRelaxedFace(DrawingGroup group)
    {
        DrawFaceSphere(
            group,
            System.Windows.Media.Color.FromRgb(255, 244, 150),
            System.Windows.Media.Color.FromRgb(253, 211, 65),
            System.Windows.Media.Color.FromRgb(234, 164, 24),
            System.Windows.Media.Color.FromRgb(191, 128, 16));

        var blushBrush = new RadialGradientBrush
        {
            Center = new System.Windows.Point(0.5, 0.5),
            GradientOrigin = new System.Windows.Point(0.5, 0.5),
            RadiusX = 0.5,
            RadiusY = 0.5
        };
        blushBrush.GradientStops.Add(new GradientStop(System.Windows.Media.Color.FromArgb(145, 251, 113, 133), 0.0));
        blushBrush.GradientStops.Add(new GradientStop(System.Windows.Media.Color.FromArgb(0, 251, 113, 133), 1.0));
        group.Children.Add(new GeometryDrawing(blushBrush, null, new EllipseGeometry(new System.Windows.Point(8.8, 19.6), 3.4, 2.3)));
        group.Children.Add(new GeometryDrawing(blushBrush, null, new EllipseGeometry(new System.Windows.Point(23.2, 19.6), 3.4, 2.3)));

        var browPen = CreateInkPen(1.4);
        group.Children.Add(new GeometryDrawing(null, browPen, Geometry.Parse("M 9.2,11.8 Q 11.6,10.3 14.0,11.6")));
        group.Children.Add(new GeometryDrawing(null, browPen, Geometry.Parse("M 18.0,11.6 Q 20.4,10.3 22.8,11.8")));

        var inkPen = CreateInkPen(1.9);
        group.Children.Add(new GeometryDrawing(null, inkPen, Geometry.Parse("M 9.3,16.4 Q 11.7,18.7 14.1,16.4")));
        group.Children.Add(new GeometryDrawing(null, inkPen, Geometry.Parse("M 17.9,16.4 Q 20.3,18.7 22.7,16.4")));
        group.Children.Add(new GeometryDrawing(null, inkPen, Geometry.Parse("M 12.2,21.5 Q 16.0,24.6 19.8,21.5")));
    }

    private static void DrawFocusedFace(DrawingGroup group)
    {
        DrawFaceSphere(
            group,
            System.Windows.Media.Color.FromRgb(255, 236, 130),
            System.Windows.Media.Color.FromRgb(250, 195, 48),
            System.Windows.Media.Color.FromRgb(226, 146, 20),
            System.Windows.Media.Color.FromRgb(186, 114, 14));

        var browPen = CreateInkPen(1.9);
        group.Children.Add(new GeometryDrawing(null, browPen, Geometry.Parse("M 8.6,12.8 Q 11.2,10.2 14.2,11.8")));
        group.Children.Add(new GeometryDrawing(null, browPen, Geometry.Parse("M 17.8,13.6 L 23.6,12.2")));

        var eyeInk = new SolidColorBrush(System.Windows.Media.Color.FromRgb(64, 30, 12));
        group.Children.Add(new GeometryDrawing(eyeInk, null, new EllipseGeometry(new System.Windows.Point(11.6, 16.4), 1.9, 2.2)));
        group.Children.Add(new GeometryDrawing(eyeInk, null, new EllipseGeometry(new System.Windows.Point(20.4, 16.8), 1.9, 1.9)));

        var glintBrush = System.Windows.Media.Brushes.White;
        group.Children.Add(new GeometryDrawing(glintBrush, null, new EllipseGeometry(new System.Windows.Point(11.0, 15.6), 0.55, 0.55)));
        group.Children.Add(new GeometryDrawing(glintBrush, null, new EllipseGeometry(new System.Windows.Point(19.8, 16.1), 0.55, 0.55)));

        var mouthPen = CreateInkPen(1.9);
        group.Children.Add(new GeometryDrawing(null, mouthPen, Geometry.Parse("M 12.2,22.8 Q 16.0,21.6 19.8,22.4")));
    }

    private static void DrawSteamingFace(DrawingGroup group)
    {
        DrawFaceSphere(
            group,
            System.Windows.Media.Color.FromRgb(255, 224, 112),
            System.Windows.Media.Color.FromRgb(251, 168, 42),
            System.Windows.Media.Color.FromRgb(232, 108, 22),
            System.Windows.Media.Color.FromRgb(186, 78, 16));

        var browPen = CreateInkPen(2.1);
        group.Children.Add(new GeometryDrawing(null, browPen, Geometry.Parse("M 8.6,11.6 L 14.4,14.2")));
        group.Children.Add(new GeometryDrawing(null, browPen, Geometry.Parse("M 23.4,11.6 L 17.6,14.2")));

        var eyePen = CreateInkPen(1.85);
        group.Children.Add(new GeometryDrawing(null, eyePen, Geometry.Parse("M 9.4,16.4 Q 11.7,14.6 14.0,16.4")));
        group.Children.Add(new GeometryDrawing(null, eyePen, Geometry.Parse("M 18.0,16.4 Q 20.3,14.6 22.6,16.4")));

        var mouthPen = CreateInkPen(1.9);
        group.Children.Add(new GeometryDrawing(null, mouthPen, Geometry.Parse("M 12.6,22.4 Q 16.0,20.2 19.4,22.4")));

        var steamBrush = new SolidColorBrush(System.Windows.Media.Color.FromArgb(245, 248, 250, 252));
        var steamOutline = new System.Windows.Media.Pen(new SolidColorBrush(System.Windows.Media.Color.FromArgb(140, 148, 163, 184)), 0.7);
        group.Children.Add(new GeometryDrawing(steamBrush, steamOutline, Geometry.Parse("M 13.6,19.4 C 10.6,20.2 7.4,22.2 6.8,24.8 C 6.4,26.8 8.8,27.8 10.6,26.6 C 12.0,25.6 13.0,23.2 14.0,20.4 Z")));
        group.Children.Add(new GeometryDrawing(steamBrush, steamOutline, Geometry.Parse("M 18.4,19.4 C 21.4,20.2 24.6,22.2 25.2,24.8 C 25.6,26.8 23.2,27.8 21.4,26.6 C 20.0,25.6 19.0,23.2 18.0,20.4 Z")));
    }

    private static void DrawAngryFace(DrawingGroup group)
    {
        DrawFaceSphere(
            group,
            System.Windows.Media.Color.FromRgb(255, 178, 96),
            System.Windows.Media.Color.FromRgb(249, 115, 48),
            System.Windows.Media.Color.FromRgb(220, 56, 36),
            System.Windows.Media.Color.FromRgb(166, 34, 24));

        var eyeInk = new SolidColorBrush(System.Windows.Media.Color.FromRgb(54, 18, 10));
        group.Children.Add(new GeometryDrawing(eyeInk, null, new EllipseGeometry(new System.Windows.Point(11.6, 16.8), 2.0, 2.1)));
        group.Children.Add(new GeometryDrawing(eyeInk, null, new EllipseGeometry(new System.Windows.Point(20.4, 16.8), 2.0, 2.1)));
        group.Children.Add(new GeometryDrawing(System.Windows.Media.Brushes.White, null, new EllipseGeometry(new System.Windows.Point(11.1, 16.0), 0.55, 0.55)));
        group.Children.Add(new GeometryDrawing(System.Windows.Media.Brushes.White, null, new EllipseGeometry(new System.Windows.Point(19.9, 16.0), 0.55, 0.55)));

        var browPen = CreateInkPen(2.25);
        group.Children.Add(new GeometryDrawing(null, browPen, Geometry.Parse("M 8.4,11.6 L 14.6,14.8")));
        group.Children.Add(new GeometryDrawing(null, browPen, Geometry.Parse("M 23.6,11.6 L 17.4,14.8")));

        var mouthPen = CreateInkPen(2.15);
        group.Children.Add(new GeometryDrawing(null, mouthPen, Geometry.Parse("M 11.4,23.8 Q 16.0,19.8 20.6,23.8")));
    }

    private static void DrawFuriousFace(DrawingGroup group)
    {
        DrawFaceSphere(
            group,
            System.Windows.Media.Color.FromRgb(255, 118, 96),
            System.Windows.Media.Color.FromRgb(239, 54, 54),
            System.Windows.Media.Color.FromRgb(178, 20, 32),
            System.Windows.Media.Color.FromRgb(127, 15, 24));

        var veinPen = new System.Windows.Media.Pen(new SolidColorBrush(System.Windows.Media.Color.FromRgb(254, 240, 138)), 1.35)
        {
            StartLineCap = PenLineCap.Round,
            EndLineCap = PenLineCap.Round,
            LineJoin = PenLineJoin.Round
        };
        group.Children.Add(new GeometryDrawing(null, veinPen, Geometry.Parse("M 21.8,5.2 Q 22.8,7.4 20.6,8.2 M 25.4,5.4 Q 24.4,7.4 26.4,8.4 M 21.2,10.2 Q 22.8,9.2 22.0,11.2 M 25.8,10.2 Q 24.2,9.2 25.0,11.2")));

        var eyeInk = new SolidColorBrush(System.Windows.Media.Color.FromRgb(46, 10, 10));
        group.Children.Add(new GeometryDrawing(System.Windows.Media.Brushes.White, null, new EllipseGeometry(new System.Windows.Point(11.4, 15.8), 2.5, 2.2)));
        group.Children.Add(new GeometryDrawing(System.Windows.Media.Brushes.White, null, new EllipseGeometry(new System.Windows.Point(20.6, 15.8), 2.5, 2.2)));
        group.Children.Add(new GeometryDrawing(eyeInk, null, new EllipseGeometry(new System.Windows.Point(11.8, 16.0), 1.35, 1.35)));
        group.Children.Add(new GeometryDrawing(eyeInk, null, new EllipseGeometry(new System.Windows.Point(20.2, 16.0), 1.35, 1.35)));

        var browPen = CreateInkPen(2.4);
        group.Children.Add(new GeometryDrawing(null, browPen, Geometry.Parse("M 8.0,10.6 L 14.8,14.4")));
        group.Children.Add(new GeometryDrawing(null, browPen, Geometry.Parse("M 24.0,10.6 L 17.2,14.4")));

        var barBrush = new SolidColorBrush(System.Windows.Media.Color.FromRgb(24, 24, 27));
        var barBorder = new System.Windows.Media.Pen(new SolidColorBrush(System.Windows.Media.Color.FromRgb(248, 250, 252)), 0.75);
        group.Children.Add(new GeometryDrawing(barBrush, barBorder, new RectangleGeometry(new Rect(7.2, 20.0, 17.6, 6.2), 2.0, 2.0)));

        DrawTinyLetter(group, "#@!", 9.0, 19.9, 6.0, System.Windows.Media.Color.FromRgb(255, 255, 255));
    }

    private static void DrawTinyLetter(
        DrawingGroup group,
        string text,
        double left,
        double top,
        double fontSize,
        System.Windows.Media.Color color)
    {
        var typeface = new Typeface(
            new System.Windows.Media.FontFamily("Segoe UI"),
            FontStyles.Normal,
            FontWeights.Black,
            FontStretches.Normal);

        var formattedText = new FormattedText(
            text,
            CultureInfo.InvariantCulture,
            System.Windows.FlowDirection.LeftToRight,
            typeface,
            fontSize,
            new SolidColorBrush(color),
            1.0);

        var textGeometry = formattedText.BuildGeometry(new System.Windows.Point(left, top));
        var outlinePen = new System.Windows.Media.Pen(new SolidColorBrush(System.Windows.Media.Color.FromArgb(140, 15, 23, 42)), 0.45);
        group.Children.Add(new GeometryDrawing(new SolidColorBrush(color), outlinePen, textGeometry));
    }

    private static System.Windows.Media.Pen CreateInkPen(double thickness)
    {
        return new System.Windows.Media.Pen(new SolidColorBrush(System.Windows.Media.Color.FromRgb(64, 28, 12)), thickness)
        {
            StartLineCap = PenLineCap.Round,
            EndLineCap = PenLineCap.Round,
            LineJoin = PenLineJoin.Round
        };
    }
}
