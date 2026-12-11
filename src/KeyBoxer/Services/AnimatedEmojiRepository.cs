using System.IO;
using System.Reflection;
using System.Text.Json;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace KeyBoxer.Services;

public sealed class AnimatedEmojiStrip
{
    public AnimatedEmojiStrip(IReadOnlyList<ImageSource> frames, int frameDurationMs)
    {
        Frames = frames;
        FrameDurationMs = frameDurationMs > 0 ? frameDurationMs : 33;
        PreviewFrame = frames.Count > 0 ? frames[frames.Count / 2] : null;
    }

    public IReadOnlyList<ImageSource> Frames { get; }
    public int FrameDurationMs { get; }
    public ImageSource? PreviewFrame { get; }

    public ImageSource? GetFrameAt(double elapsedMilliseconds)
    {
        if (Frames.Count == 0)
        {
            return null;
        }

        var frameIndex = ComputeFrameIndex(elapsedMilliseconds, Frames.Count, FrameDurationMs);
        return Frames[frameIndex];
    }

    public static int ComputeFrameIndex(double elapsedMilliseconds, int frameCount, int frameDurationMs)
    {
        if (frameCount <= 1 || frameDurationMs <= 0)
        {
            return 0;
        }

        var safeElapsed = elapsedMilliseconds < 0.0 ? 0.0 : elapsedMilliseconds;
        var totalStep = (long)Math.Floor(safeElapsed / frameDurationMs);
        return (int)(totalStep % frameCount);
    }
}

public static class AnimatedEmojiRepository
{
    private const string ResourcePrefix = "KeyBoxer.Assets.Emojis.";

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNameCaseInsensitive = true
    };

    private static readonly object SyncRoot = new();
    private static readonly Dictionary<MoodEmojiStage, AnimatedEmojiStrip> StripCache = new();
    private static ImageSource? _cachedPreviewIcon;
    private static EmojiManifest? _manifest;

    public static ImageSource? GetSettingsPreviewIcon()
    {
        lock (SyncRoot)
        {
            if (_cachedPreviewIcon is not null)
            {
                return _cachedPreviewIcon;
            }

            var strip = LoadStripLocked(MoodEmojiStage.Furious);
            _cachedPreviewIcon = DetachSingleFrame(strip.PreviewFrame);
            return _cachedPreviewIcon;
        }
    }

    internal static ImageSource? DetachSingleFrame(ImageSource? source)
    {
        if (source is not BitmapSource bitmapSource)
        {
            return source;
        }

        var stride = bitmapSource.PixelWidth * ((bitmapSource.Format.BitsPerPixel + 7) / 8);
        var pixels = new byte[stride * bitmapSource.PixelHeight];
        bitmapSource.CopyPixels(pixels, stride, 0);
        var detached = BitmapSource.Create(
            bitmapSource.PixelWidth,
            bitmapSource.PixelHeight,
            bitmapSource.DpiX,
            bitmapSource.DpiY,
            bitmapSource.Format,
            bitmapSource.Palette,
            pixels,
            stride);
        detached.Freeze();
        return detached;
    }

    public static AnimatedEmojiStrip GetStrip(MoodEmojiStage stage)
    {
        lock (SyncRoot)
        {
            if (StripCache.TryGetValue(stage, out var cached))
            {
                return cached;
            }

            var loaded = LoadStripLocked(stage);
            StripCache[stage] = loaded;
            return loaded;
        }
    }

    public static void ReleaseAll()
    {
        lock (SyncRoot)
        {
            StripCache.Clear();
        }
    }

    private static AnimatedEmojiStrip LoadStripLocked(MoodEmojiStage stage)
    {
        var manifest = EnsureManifestLoadedLocked();
        if (manifest is null || !manifest.Stages.TryGetValue(stage.ToString(), out var stageInfo))
        {
            return new AnimatedEmojiStrip([], 33);
        }

        var assembly = Assembly.GetExecutingAssembly();
        using var stream = assembly.GetManifestResourceStream(ResourcePrefix + stageInfo.File);
        if (stream is null)
        {
            return new AnimatedEmojiStrip([], stageInfo.FrameDurationMs);
        }

        var sheet = new BitmapImage();
        sheet.BeginInit();
        sheet.CacheOption = BitmapCacheOption.OnLoad;
        sheet.StreamSource = stream;
        sheet.EndInit();
        sheet.Freeze();

        var frameSize = manifest.FrameSize > 0 ? manifest.FrameSize : 96;
        var columns = manifest.Columns > 0 ? manifest.Columns : 8;
        var frames = new List<ImageSource>(stageInfo.FrameCount);

        for (var index = 0; index < stageInfo.FrameCount; index++)
        {
            var column = index % columns;
            var row = index / columns;
            var cropX = column * frameSize;
            var cropY = row * frameSize;
            if (cropX + frameSize > sheet.PixelWidth || cropY + frameSize > sheet.PixelHeight)
            {
                break;
            }

            var frame = new CroppedBitmap(sheet, new Int32Rect(cropX, cropY, frameSize, frameSize));
            frame.Freeze();
            frames.Add(frame);
        }

        return new AnimatedEmojiStrip(frames, stageInfo.FrameDurationMs);
    }

    private static EmojiManifest? EnsureManifestLoadedLocked()
    {
        if (_manifest is not null)
        {
            return _manifest;
        }

        var assembly = Assembly.GetExecutingAssembly();
        using var stream = assembly.GetManifestResourceStream(ResourcePrefix + "manifest.json");
        if (stream is null)
        {
            return null;
        }

        using var reader = new StreamReader(stream);
        _manifest = JsonSerializer.Deserialize<EmojiManifest>(reader.ReadToEnd(), JsonOptions);
        return _manifest;
    }

    private sealed class EmojiManifest
    {
        public int FrameSize { get; set; } = 96;
        public int Columns { get; set; } = 8;
        public Dictionary<string, EmojiStageManifest> Stages { get; set; } = new(StringComparer.OrdinalIgnoreCase);
    }

    private sealed class EmojiStageManifest
    {
        public string File { get; set; } = string.Empty;
        public int FrameCount { get; set; }
        public int FrameDurationMs { get; set; } = 33;
    }
}
