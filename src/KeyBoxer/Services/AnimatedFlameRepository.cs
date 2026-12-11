using System.IO;
using System.Reflection;
using System.Text.Json;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace KeyBoxer.Services;

public static class AnimatedFlameRepository
{
    private const string ResourcePrefix = "KeyBoxer.Assets.Flames.";

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNameCaseInsensitive = true
    };

    private static readonly object SyncRoot = new();
    private static readonly Dictionary<FlameTier, AnimatedEmojiStrip> StripCache = new();
    private static ImageSource? _cachedPreviewIcon;
    private static FlameManifest? _manifest;

    public static ImageSource? GetSettingsPreviewIcon()
    {
        lock (SyncRoot)
        {
            if (_cachedPreviewIcon is not null)
            {
                return _cachedPreviewIcon;
            }

            var strip = LoadStripLocked(FlameTier.Inferno);
            _cachedPreviewIcon = AnimatedEmojiRepository.DetachSingleFrame(strip.PreviewFrame);
            return _cachedPreviewIcon;
        }
    }

    public static AnimatedEmojiStrip GetStrip(FlameTier tier)
    {
        lock (SyncRoot)
        {
            if (StripCache.TryGetValue(tier, out var cached))
            {
                return cached;
            }

            var loaded = LoadStripLocked(tier);
            StripCache[tier] = loaded;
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

    private static AnimatedEmojiStrip LoadStripLocked(FlameTier tier)
    {
        var manifest = EnsureManifestLoadedLocked();
        if (manifest is null || !manifest.Tiers.TryGetValue(tier.ToString(), out var tierInfo))
        {
            return new AnimatedEmojiStrip([], 30);
        }

        var assembly = Assembly.GetExecutingAssembly();
        using var stream = assembly.GetManifestResourceStream(ResourcePrefix + tierInfo.File);
        if (stream is null)
        {
            return new AnimatedEmojiStrip([], tierInfo.FrameDurationMs);
        }

        var sheet = new BitmapImage();
        sheet.BeginInit();
        sheet.CacheOption = BitmapCacheOption.OnLoad;
        sheet.StreamSource = stream;
        sheet.EndInit();
        sheet.Freeze();

        var frameSize = manifest.FrameSize > 0 ? manifest.FrameSize : 96;
        var columns = manifest.Columns > 0 ? manifest.Columns : 8;
        var frames = new List<ImageSource>(tierInfo.FrameCount);

        for (var index = 0; index < tierInfo.FrameCount; index++)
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

        return new AnimatedEmojiStrip(frames, tierInfo.FrameDurationMs);
    }

    private static FlameManifest? EnsureManifestLoadedLocked()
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
        _manifest = JsonSerializer.Deserialize<FlameManifest>(reader.ReadToEnd(), JsonOptions);
        return _manifest;
    }

    private sealed class FlameManifest
    {
        public int FrameSize { get; set; } = 96;
        public int Columns { get; set; } = 8;
        public Dictionary<string, FlameTierManifest> Tiers { get; set; } = new(StringComparer.OrdinalIgnoreCase);
    }

    private sealed class FlameTierManifest
    {
        public string File { get; set; } = string.Empty;
        public int FrameCount { get; set; }
        public int FrameDurationMs { get; set; } = 30;
    }
}
