using System.IO;
using System.Reflection;
using System.Text.Json;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace KeyBoxer.Services;

public static class AnimatedMilkFrogRepository
{
    private const string ResourcePrefix = "KeyBoxer.Assets.MilkFrogs.";

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNameCaseInsensitive = true
    };

    private static readonly object SyncRoot = new();
    private static readonly Dictionary<MilkFrogStage, AnimatedEmojiStrip> StripCache = new();
    private static ImageSource? _cachedPreviewIcon;
    private static MilkFrogManifest? _manifest;

    public static ImageSource? GetSettingsPreviewIcon()
    {
        lock (SyncRoot)
        {
            if (_cachedPreviewIcon is not null)
            {
                return _cachedPreviewIcon;
            }

            var strip = LoadStripLocked(MilkFrogStage.Shush);
            _cachedPreviewIcon = AnimatedEmojiRepository.DetachSingleFrame(strip.PreviewFrame);
            return _cachedPreviewIcon;
        }
    }

    public static AnimatedEmojiStrip GetStrip(MilkFrogStage stage)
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

    private static AnimatedEmojiStrip LoadStripLocked(MilkFrogStage stage)
    {
        var manifest = EnsureManifestLoadedLocked();
        if (manifest is null || !manifest.Stages.TryGetValue(stage.ToString(), out var stageInfo))
        {
            return new AnimatedEmojiStrip([], 55);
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

        if (stageInfo.FrameCount <= 1)
        {
            return new AnimatedEmojiStrip([sheet], stageInfo.FrameDurationMs);
        }

        var frameSize = manifest.FrameSize > 0 ? manifest.FrameSize : 72;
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

    private static MilkFrogManifest? EnsureManifestLoadedLocked()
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
        _manifest = JsonSerializer.Deserialize<MilkFrogManifest>(reader.ReadToEnd(), JsonOptions);
        return _manifest;
    }

    private sealed class MilkFrogManifest
    {
        public int FrameSize { get; set; } = 72;
        public int Columns { get; set; } = 8;
        public Dictionary<string, MilkFrogStageManifest> Stages { get; set; } = new(StringComparer.OrdinalIgnoreCase);
    }

    private sealed class MilkFrogStageManifest
    {
        public string File { get; set; } = string.Empty;
        public int FrameCount { get; set; } = 1;
        public int FrameDurationMs { get; set; } = 55;
    }
}
