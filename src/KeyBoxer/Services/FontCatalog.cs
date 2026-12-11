using System.Windows.Media;
using KeyBoxer.Models;

namespace KeyBoxer.Services;

public static class FontCatalog
{
    private const string EmbeddedFontBase = "pack://application:,,,/KeyBoxer;component/Assets/Fonts/";

    private static readonly Dictionary<OverlayFontPreset, System.Windows.Media.FontFamily> CachedFamilies = new();
    private static readonly object SyncRoot = new();

    public static readonly IReadOnlyList<OverlayFontPreset> Presets =
    [
        OverlayFontPreset.Outfit,
        OverlayFontPreset.JetBrainsMono,
        OverlayFontPreset.ChakraPetch
    ];

    public static string GetFontFamilyName(OverlayFontPreset preset)
    {
        return preset switch
        {
            OverlayFontPreset.JetBrainsMono => "JetBrains Mono",
            OverlayFontPreset.ChakraPetch => "Chakra Petch",
            _ => "Outfit"
        };
    }

    public static System.Windows.Media.FontFamily ResolveOverlayFontFamily(OverlayFontPreset preset)
    {
        lock (SyncRoot)
        {
            if (CachedFamilies.TryGetValue(preset, out var cached))
            {
                return cached;
            }

            var familyName = GetFontFamilyName(preset);
            var family = new System.Windows.Media.FontFamily(
                new Uri(EmbeddedFontBase, UriKind.Absolute),
                $"./#{familyName}, Segoe UI Variable Display, Microsoft YaHei UI");
            CachedFamilies[preset] = family;
            return family;
        }
    }
}
