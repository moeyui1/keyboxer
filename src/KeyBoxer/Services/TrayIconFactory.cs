using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.Windows;
using System.Windows.Forms;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using KeyBoxer.Interop;

namespace KeyBoxer.Services;

public static class TrayIconFactory
{
    public static Icon CreateTrayIcon(int size = 0)
    {
        var resolvedSize = size > 0
            ? size
            : Math.Clamp(SystemInformation.SmallIconSize.Width, 16, 64);
        using var bitmap = CreateIconBitmap(resolvedSize);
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

    public static byte[] BuildMultiSizeIcoBytes(IReadOnlyList<int>? sizes = null)
    {
        IReadOnlyList<int> targetSizes = sizes is { Count: > 0 }
            ? sizes
            : [16, 24, 32, 48, 64, 128, 256];

        var pngFrames = new List<(int Size, byte[] Data)>(targetSizes.Count);
        foreach (var frameSize in targetSizes)
        {
            using var bitmap = CreateIconBitmap(frameSize);
            using var pngStream = new MemoryStream();
            bitmap.Save(pngStream, System.Drawing.Imaging.ImageFormat.Png);
            pngFrames.Add((frameSize, pngStream.ToArray()));
        }

        using var output = new MemoryStream();
        using var writer = new BinaryWriter(output);

        writer.Write((ushort)0);
        writer.Write((ushort)1);
        writer.Write((ushort)pngFrames.Count);

        var dataOffset = 6 + pngFrames.Count * 16;
        foreach (var frame in pngFrames)
        {
            var dimensionByte = frame.Size >= 256 ? (byte)0 : (byte)frame.Size;
            writer.Write(dimensionByte);
            writer.Write(dimensionByte);
            writer.Write((byte)0);
            writer.Write((byte)0);
            writer.Write((ushort)1);
            writer.Write((ushort)32);
            writer.Write(frame.Data.Length);
            writer.Write(dataOffset);
            dataOffset += frame.Data.Length;
        }

        foreach (var frame in pngFrames)
        {
            writer.Write(frame.Data);
        }

        writer.Flush();
        return output.ToArray();
    }

    public static Bitmap CreateIconBitmap(int size)
    {
        var bitmap = new Bitmap(size, size, System.Drawing.Imaging.PixelFormat.Format32bppArgb);
        using var graphics = Graphics.FromImage(bitmap);
        graphics.SmoothingMode = SmoothingMode.AntiAlias;
        graphics.PixelOffsetMode = PixelOffsetMode.HighQuality;
        graphics.CompositingQuality = CompositingQuality.HighQuality;
        graphics.Clear(System.Drawing.Color.Transparent);

        if (size <= 16)
        {
            DrawPixelCrisp16Keyboard(graphics);
        }
        else if (size <= 24)
        {
            DrawCompactTrayKeyboard(graphics, size);
        }
        else
        {
            DrawDetailedMechanicalKeyboard(graphics, size);
        }

        return bitmap;
    }

    private static void DrawPixelCrisp16Keyboard(Graphics graphics)
    {
        graphics.SmoothingMode = SmoothingMode.None;
        graphics.PixelOffsetMode = PixelOffsetMode.None;

        using var bgBrush = new SolidBrush(System.Drawing.Color.FromArgb(255, 16, 21, 30));
        using var rimBrush = new SolidBrush(System.Drawing.Color.FromArgb(245, 45, 212, 191));
        using var mintBrush = new SolidBrush(System.Drawing.Color.FromArgb(255, 45, 246, 205));
        using var whiteBrush = new SolidBrush(System.Drawing.Color.FromArgb(255, 244, 247, 252));
        using var modBrush = new SolidBrush(System.Drawing.Color.FromArgb(255, 196, 208, 224));
        using var orangeBrush = new SolidBrush(System.Drawing.Color.FromArgb(255, 251, 146, 60));

        graphics.FillRectangle(rimBrush, 1, 2, 14, 12);
        graphics.FillRectangle(rimBrush, 0, 3, 16, 10);
        graphics.FillRectangle(bgBrush, 1, 3, 14, 10);

        graphics.FillRectangle(mintBrush, 2, 4, 2, 2);
        graphics.FillRectangle(whiteBrush, 5, 4, 2, 2);
        graphics.FillRectangle(whiteBrush, 8, 4, 2, 2);
        graphics.FillRectangle(orangeBrush, 11, 4, 3, 2);

        graphics.FillRectangle(modBrush, 2, 7, 3, 2);
        graphics.FillRectangle(whiteBrush, 6, 7, 2, 2);
        graphics.FillRectangle(whiteBrush, 9, 7, 2, 2);
        graphics.FillRectangle(mintBrush, 12, 7, 2, 2);

        graphics.FillRectangle(modBrush, 2, 10, 2, 2);
        graphics.FillRectangle(mintBrush, 5, 10, 6, 2);
        graphics.FillRectangle(modBrush, 12, 10, 2, 2);
    }

    private static void DrawCompactTrayKeyboard(Graphics graphics, int size)
    {
        var scale = size / 16f;
        var bodyRect = new RectangleF(0.6f * scale, 2.6f * scale, 14.8f * scale, 10.8f * scale);
        var bodyRadius = 2.4f * scale;

        using var bodyPath = CreateRoundedRectanglePath(bodyRect, bodyRadius);
        using var bodyBrush = new System.Drawing.Drawing2D.LinearGradientBrush(
            bodyRect,
            System.Drawing.Color.FromArgb(255, 30, 37, 50),
            System.Drawing.Color.FromArgb(255, 15, 19, 27),
            LinearGradientMode.Vertical);
        using var borderPen = new System.Drawing.Pen(
            System.Drawing.Color.FromArgb(235, 45, 212, 191),
            Math.Max(1.0f, 0.95f * scale));
        graphics.FillPath(bodyBrush, bodyPath);
        graphics.DrawPath(borderPen, bodyPath);

        var mintKey = System.Drawing.Color.FromArgb(255, 34, 245, 200);
        var brightKey = System.Drawing.Color.FromArgb(255, 241, 245, 249);
        var accentKey = System.Drawing.Color.FromArgb(255, 251, 146, 60);

        var keyRadius = Math.Max(0.7f, 0.55f * scale);
        var row1Y = 4.6f * scale;
        var row2Y = 7.3f * scale;
        var row3Y = 10.0f * scale;
        var keyH = 1.95f * scale;

        FillRoundedKey(graphics, new RectangleF(2.1f * scale, row1Y, 2.3f * scale, keyH), keyRadius, mintKey);
        FillRoundedKey(graphics, new RectangleF(5.2f * scale, row1Y, 2.3f * scale, keyH), keyRadius, brightKey);
        FillRoundedKey(graphics, new RectangleF(8.3f * scale, row1Y, 2.3f * scale, keyH), keyRadius, brightKey);
        FillRoundedKey(graphics, new RectangleF(11.4f * scale, row1Y, 2.5f * scale, keyH), keyRadius, accentKey);

        FillRoundedKey(graphics, new RectangleF(2.1f * scale, row2Y, 2.8f * scale, keyH), keyRadius, brightKey);
        FillRoundedKey(graphics, new RectangleF(5.7f * scale, row2Y, 2.4f * scale, keyH), keyRadius, brightKey);
        FillRoundedKey(graphics, new RectangleF(8.9f * scale, row2Y, 2.1f * scale, keyH), keyRadius, brightKey);
        FillRoundedKey(graphics, new RectangleF(11.8f * scale, row2Y, 2.1f * scale, keyH), keyRadius, mintKey);

        FillRoundedKey(graphics, new RectangleF(2.1f * scale, row3Y, 2.1f * scale, keyH), keyRadius, brightKey);
        FillRoundedKey(graphics, new RectangleF(4.9f * scale, row3Y, 6.2f * scale, keyH), keyRadius, mintKey);
        FillRoundedKey(graphics, new RectangleF(11.8f * scale, row3Y, 2.1f * scale, keyH), keyRadius, brightKey);
    }

    private static void DrawDetailedMechanicalKeyboard(Graphics graphics, int size)
    {
        var unit = size / 64f;

        var shadowRect = new RectangleF(3.5f * unit, 15.0f * unit, 57.0f * unit, 39.5f * unit);
        using (var shadowPath = CreateRoundedRectanglePath(shadowRect, 9.5f * unit))
        using (var shadowBrush = new SolidBrush(System.Drawing.Color.FromArgb(120, 4, 7, 12)))
        {
            graphics.FillPath(shadowBrush, shadowPath);
        }

        var chassisLowerRect = new RectangleF(3.5f * unit, 13.0f * unit, 57.0f * unit, 40.0f * unit);
        using (var chassisLowerPath = CreateRoundedRectanglePath(chassisLowerRect, 9.0f * unit))
        using (var chassisLowerBrush = new System.Drawing.Drawing2D.LinearGradientBrush(
            chassisLowerRect,
            System.Drawing.Color.FromArgb(255, 22, 28, 40),
            System.Drawing.Color.FromArgb(255, 10, 14, 21),
            LinearGradientMode.Vertical))
        {
            graphics.FillPath(chassisLowerBrush, chassisLowerPath);
        }

        var chassisTopRect = new RectangleF(3.5f * unit, 11.2f * unit, 57.0f * unit, 37.8f * unit);
        using var chassisTopPath = CreateRoundedRectanglePath(chassisTopRect, 8.8f * unit);
        using (var chassisTopBrush = new System.Drawing.Drawing2D.LinearGradientBrush(
            chassisTopRect,
            System.Drawing.Color.FromArgb(255, 40, 49, 66),
            System.Drawing.Color.FromArgb(255, 18, 23, 33),
            LinearGradientMode.Vertical))
        {
            graphics.FillPath(chassisTopBrush, chassisTopPath);
        }

        using (var rimPen = new System.Drawing.Pen(
            System.Drawing.Color.FromArgb(215, 45, 212, 191),
            Math.Max(1.25f, 1.45f * unit)))
        {
            graphics.DrawPath(rimPen, chassisTopPath);
        }

        var wellRect = new RectangleF(7.2f * unit, 16.0f * unit, 49.6f * unit, 29.4f * unit);
        using (var wellPath = CreateRoundedRectanglePath(wellRect, 4.6f * unit))
        using (var wellBrush = new SolidBrush(System.Drawing.Color.FromArgb(255, 10, 13, 20)))
        using (var wellPen = new System.Drawing.Pen(System.Drawing.Color.FromArgb(95, 148, 163, 184), Math.Max(0.75f, 0.75f * unit)))
        {
            graphics.FillPath(wellBrush, wellPath);
            graphics.DrawPath(wellPen, wellPath);
        }

        if (size >= 48)
        {
            var ledY = 13.0f * unit;
            var ledSize = 1.65f * unit;
            FillCircle(graphics, 47.4f * unit, ledY, ledSize, System.Drawing.Color.FromArgb(255, 34, 245, 200));
            FillCircle(graphics, 50.6f * unit, ledY, ledSize, System.Drawing.Color.FromArgb(255, 56, 189, 248));
            FillCircle(graphics, 53.8f * unit, ledY, ledSize, System.Drawing.Color.FromArgb(255, 251, 146, 60));
        }

        var keyGap = 1.9f * unit;
        var innerLeft = 9.0f * unit;
        var innerWidth = 46.0f * unit;
        var keyHeight = 7.4f * unit;
        var row1Y = 17.8f * unit;
        var row2Y = 27.0f * unit;
        var row3Y = 36.2f * unit;

        var mintTop = System.Drawing.Color.FromArgb(255, 45, 246, 205);
        var mintBase = System.Drawing.Color.FromArgb(255, 13, 148, 136);

        var orangeTop = System.Drawing.Color.FromArgb(255, 251, 146, 60);
        var orangeBase = System.Drawing.Color.FromArgb(255, 194, 65, 12);

        var lightTop = System.Drawing.Color.FromArgb(255, 244, 247, 252);
        var lightBase = System.Drawing.Color.FromArgb(255, 148, 163, 184);

        var modTop = System.Drawing.Color.FromArgb(255, 196, 208, 224);
        var modBase = System.Drawing.Color.FromArgb(255, 100, 116, 139);

        DrawKeyRow(
            graphics,
            innerLeft,
            row1Y,
            innerWidth,
            keyHeight,
            keyGap,
            unit,
            [
                (1.1f, mintTop, mintBase),
                (1.0f, lightTop, lightBase),
                (1.0f, lightTop, lightBase),
                (1.0f, lightTop, lightBase),
                (1.0f, lightTop, lightBase),
                (1.35f, orangeTop, orangeBase)
            ]);

        DrawKeyRow(
            graphics,
            innerLeft,
            row2Y,
            innerWidth,
            keyHeight,
            keyGap,
            unit,
            [
                (1.35f, modTop, modBase),
                (1.0f, lightTop, lightBase),
                (1.0f, lightTop, lightBase),
                (1.0f, lightTop, lightBase),
                (1.0f, lightTop, lightBase),
                (1.45f, mintTop, mintBase)
            ]);

        DrawKeyRow(
            graphics,
            innerLeft,
            row3Y,
            innerWidth,
            keyHeight,
            keyGap,
            unit,
            [
                (1.15f, modTop, modBase),
                (1.05f, modTop, modBase),
                (3.6f, lightTop, lightBase),
                (1.05f, modTop, modBase),
                (1.15f, modTop, modBase)
            ],
            spacebarIndex: 2);
    }

    private static void DrawKeyRow(
        Graphics graphics,
        float left,
        float top,
        float totalWidth,
        float height,
        float gap,
        float unit,
        (float Weight, System.Drawing.Color TopColor, System.Drawing.Color BaseColor)[] keys,
        int spacebarIndex = -1)
    {
        var totalWeight = 0f;
        foreach (var key in keys)
        {
            totalWeight += key.Weight;
        }

        var usableWidth = totalWidth - gap * (keys.Length - 1);
        var cursorX = left;

        for (var index = 0; index < keys.Length; index++)
        {
            var key = keys[index];
            var keyWidth = usableWidth * (key.Weight / totalWeight);
            var keyRect = new RectangleF(cursorX, top, keyWidth, height);
            DrawSculptedKeycap(graphics, keyRect, unit, key.TopColor, key.BaseColor, isSpacebar: index == spacebarIndex);
            cursorX += keyWidth + gap;
        }
    }

    private static void DrawSculptedKeycap(
        Graphics graphics,
        RectangleF rect,
        float unit,
        System.Drawing.Color topColor,
        System.Drawing.Color baseColor,
        bool isSpacebar)
    {
        var radius = Math.Max(1.0f, 1.8f * unit);
        using (var basePath = CreateRoundedRectanglePath(rect, radius))
        using (var baseBrush = new SolidBrush(baseColor))
        {
            graphics.FillPath(baseBrush, basePath);
        }

        var sideInset = Math.Max(0.45f, 0.55f * unit);
        var bottomBevel = Math.Max(0.95f, 1.45f * unit);
        var faceRect = new RectangleF(
            rect.Left + sideInset,
            rect.Top + sideInset * 0.45f,
            Math.Max(1.0f, rect.Width - sideInset * 2f),
            Math.Max(1.0f, rect.Height - bottomBevel));
        var faceRadius = Math.Max(0.8f, radius * 0.78f);

        using (var facePath = CreateRoundedRectanglePath(faceRect, faceRadius))
        using (var faceBrush = new SolidBrush(topColor))
        {
            graphics.FillPath(faceBrush, facePath);
        }

        if (isSpacebar && rect.Width >= 10f)
        {
            var barWidth = faceRect.Width * 0.48f;
            var barHeight = Math.Max(1.1f, 1.45f * unit);
            var barRect = new RectangleF(
                faceRect.Left + (faceRect.Width - barWidth) / 2f,
                faceRect.Top + (faceRect.Height - barHeight) / 2f,
                barWidth,
                barHeight);
            FillRoundedKey(graphics, barRect, barHeight * 0.5f, System.Drawing.Color.FromArgb(255, 20, 184, 166));
        }
    }

    private static void FillRoundedKey(Graphics graphics, RectangleF rect, float radius, System.Drawing.Color color)
    {
        using var path = CreateRoundedRectanglePath(rect, radius);
        using var brush = new SolidBrush(color);
        graphics.FillPath(brush, path);
    }

    private static void FillCircle(Graphics graphics, float x, float y, float diameter, System.Drawing.Color color)
    {
        using var brush = new SolidBrush(color);
        graphics.FillEllipse(brush, x, y, diameter, diameter);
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
