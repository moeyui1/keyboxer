using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using KeyBoxer.Interop;

namespace KeyBoxer.Services;

public static class TrayIconFactory
{
    public static Icon CreateTrayIcon(int size = 32)
    {
        using var bitmap = CreateIconBitmap(size);
        var iconHandle = bitmap.GetHicon();
        try
        {
            using var tempIcon = Icon.FromHandle(iconHandle);
            return (Icon)tempIcon.Clone();
        }
        finally
        {
            NativeMethods.DestroyIcon(iconHandle);
        }
    }

    public static ImageSource CreateWindowIconSource(int size = 64)
    {
        using var bitmap = CreateIconBitmap(size);
        var iconHandle = bitmap.GetHicon();
        try
        {
            var imageSource = Imaging.CreateBitmapSourceFromHIcon(
                iconHandle,
                Int32Rect.Empty,
                BitmapSizeOptions.FromWidthAndHeight(size, size));
            imageSource.Freeze();
            return imageSource;
        }
        finally
        {
            NativeMethods.DestroyIcon(iconHandle);
        }
    }

    private static Bitmap CreateIconBitmap(int size)
    {
        var bitmap = new Bitmap(size, size, System.Drawing.Imaging.PixelFormat.Format32bppArgb);
        using var graphics = Graphics.FromImage(bitmap);
        graphics.SmoothingMode = SmoothingMode.AntiAlias;
        graphics.PixelOffsetMode = PixelOffsetMode.HighQuality;
        graphics.Clear(System.Drawing.Color.Transparent);

        var margin = size * 0.08f;
        var badgeRect = new RectangleF(margin, margin, size - margin * 2f, size - margin * 2f);
        var cornerRadius = size * 0.24f;

        using var roundedPath = CreateRoundedRectanglePath(badgeRect, cornerRadius);
        using var backgroundBrush = new SolidBrush(System.Drawing.Color.FromArgb(245, 20, 22, 27));
        using var borderPen = new System.Drawing.Pen(System.Drawing.Color.FromArgb(220, 34, 245, 200), Math.Max(1.2f, size * 0.06f));
        graphics.FillPath(backgroundBrush, roundedPath);
        graphics.DrawPath(borderPen, roundedPath);

        var barWidth = size * 0.13f;
        var barGap = size * 0.09f;
        var totalWidth = barWidth * 3f + barGap * 2f;
        var startX = (size - totalWidth) / 2f;
        var baseY = size * 0.76f;

        float[] barHeights = [size * 0.24f, size * 0.46f, size * 0.34f];
        System.Drawing.Color[] barColors =
        [
            System.Drawing.Color.FromArgb(235, 148, 163, 184),
            System.Drawing.Color.FromArgb(255, 34, 245, 200),
            System.Drawing.Color.FromArgb(245, 248, 250, 252)
        ];

        for (var index = 0; index < barHeights.Length; index++)
        {
            var barLeft = startX + index * (barWidth + barGap);
            var barHeight = barHeights[index];
            var barRect = new RectangleF(barLeft, baseY - barHeight, barWidth, barHeight);
            using var barPath = CreateRoundedRectanglePath(barRect, barWidth * 0.45f);
            using var barBrush = new SolidBrush(barColors[index]);
            graphics.FillPath(barBrush, barPath);
        }

        return bitmap;
    }

    private static GraphicsPath CreateRoundedRectanglePath(RectangleF bounds, float radius)
    {
        var diameter = Math.Min(radius * 2f, Math.Min(bounds.Width, bounds.Height));
        var path = new GraphicsPath();
        path.AddArc(bounds.Left, bounds.Top, diameter, diameter, 180, 90);
        path.AddArc(bounds.Right - diameter, bounds.Top, diameter, diameter, 270, 90);
        path.AddArc(bounds.Right - diameter, bounds.Bottom - diameter, diameter, diameter, 0, 90);
        path.AddArc(bounds.Left, bounds.Bottom - diameter, diameter, diameter, 90, 90);
        path.CloseFigure();
        return path;
    }
}
