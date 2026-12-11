using System.Globalization;
using KeyBoxer.Models;

namespace KeyBoxer.Services;

public sealed record LocalizedStrings(
    bool IsChinese,
    string TrayTooltip,
    string MenuOpenSettings,
    string MenuSticker,
    string MenuOff,
    string MenuMoodEmoji,
    string MenuDynamicFlame,
    string MenuShowApmNumber,
    string MenuChartSparkline,
    string MenuLockClickThrough,
    string MenuResetPosition,
    string MenuAutoStart,
    string MenuExit,
    string SettingsWindowTitle,
    string SettingsHeader,
    string SettingsSubtitle,
    string SectionThemes,
    string SectionBackgroundAndSize,
    string ButtonColorPicker,
    string LabelBackgroundOpacity,
    string LabelOverallSize,
    string SizeSmall,
    string SizeMedium,
    string SizeLarge,
    string SectionStickerModule,
    string StickerOff,
    string StickerMoodEmoji,
    string StickerDynamicFlame,
    string StickerHint,
    string SectionNumberModule,
    string CheckShowApmNumber,
    string CheckShowApmUnit,
    string CheckSpeedColoring,
    string CheckIgnoreRepeatedKey,
    string LabelHudFont,
    string FontOutfit,
    string FontJetBrains,
    string FontChakra,
    string LabelSlidingWindow,
    string SecondsUnitSuffix,
    string SectionChartModule,
    string ChartOff,
    string ChartSparkline3h,
    string SectionWindowAndSystem,
    string LabelLanguage,
    string LanguageAuto,
    string LanguageChinese,
    string LanguageEnglish,
    string CheckSnapToEdges,
    string CheckHideInFullscreen,
    string CheckLockClickThrough,
    string CheckAutoStart,
    string ButtonResetAppearance,
    string ButtonResetPosition,
    string ButtonDone);

public static class LocalizationService
{
    private static readonly LocalizedStrings ChineseStrings = new(
        IsChinese: true,
        TrayTooltip: "KeyBoxer - 极简键盘 APM",
        MenuOpenSettings: "外观与设置...",
        MenuSticker: "贴图",
        MenuOff: "关闭",
        MenuMoodEmoji: "动态情绪 Emoji",
        MenuDynamicFlame: "动态火焰（越快火越大）",
        MenuShowApmNumber: "显示 APM 数字",
        MenuChartSparkline: "统计图：3h 峰值折线图",
        MenuLockClickThrough: "锁定并鼠标穿透",
        MenuResetPosition: "重置窗口位置",
        MenuAutoStart: "开机自动启动",
        MenuExit: "退出",
        SettingsWindowTitle: "KeyBoxer 外观与设置",
        SettingsHeader: "KeyBoxer 外观与设置",
        SettingsSubtitle: "修改实时生效于悬浮窗 · 仅统计按键频率，不记录任何输入内容",
        SectionThemes: "内置配色主题",
        SectionBackgroundAndSize: "背景色、透明度与整体尺寸",
        ButtonColorPicker: "取色器...",
        LabelBackgroundOpacity: "背景透明度",
        LabelOverallSize: "整体尺寸",
        SizeSmall: "小",
        SizeMedium: "中",
        SizeLarge: "大",
        SectionStickerModule: "1. 贴图模块（独立开关与动图主题）",
        StickerOff: "关闭",
        StickerMoodEmoji: "情绪 Emoji",
        StickerDynamicFlame: "动态火焰",
        StickerHint: "情绪 Emoji 越快越愤怒 · 动态火焰待机余烬冒烟，越快火越大",
        SectionNumberModule: "2. APM 数字模块",
        CheckShowApmNumber: "显示 APM 数字",
        CheckShowApmUnit: "显示 “APM” 单位",
        CheckSpeedColoring: "按 APM 阈值自动变色（80 / 160 / 240+）",
        CheckIgnoreRepeatedKey: "忽略连续重复按键输入（如连按空格不计入）",
        LabelHudFont: "数字字体",
        FontOutfit: "Outfit",
        FontJetBrains: "JetBrains",
        FontChakra: "Chakra",
        LabelSlidingWindow: "滑动窗口",
        SecondsUnitSuffix: " 秒",
        SectionChartModule: "3. 统计图模块",
        ChartOff: "关闭",
        ChartSparkline3h: "3h 峰值折线图",
        SectionWindowAndSystem: "窗口交互与系统",
        LabelLanguage: "界面语言",
        LanguageAuto: "跟随系统",
        LanguageChinese: "简体中文",
        LanguageEnglish: "English",
        CheckSnapToEdges: "拖动到屏幕边缘时自动吸附",
        CheckHideInFullscreen: "全屏游戏/独占全屏时自动隐藏（后台继续统计）",
        CheckLockClickThrough: "锁定位置并开启鼠标穿透（开启后可从系统托盘解除）",
        CheckAutoStart: "开机自动启动 KeyBoxer",
        ButtonResetAppearance: "恢复默认外观",
        ButtonResetPosition: "重置窗口位置",
        ButtonDone: "完成");

    private static readonly LocalizedStrings EnglishStrings = new(
        IsChinese: false,
        TrayTooltip: "KeyBoxer - Keyboard APM Overlay",
        MenuOpenSettings: "Appearance & Settings...",
        MenuSticker: "Sticker",
        MenuOff: "Off",
        MenuMoodEmoji: "Animated Mood Emoji",
        MenuDynamicFlame: "Dynamic Flame (Grows with APM)",
        MenuShowApmNumber: "Show APM Number",
        MenuChartSparkline: "Chart: 3h Peak Sparkline",
        MenuLockClickThrough: "Lock & Click-Through",
        MenuResetPosition: "Reset Window Position",
        MenuAutoStart: "Start with Windows",
        MenuExit: "Exit",
        SettingsWindowTitle: "KeyBoxer Appearance & Settings",
        SettingsHeader: "KeyBoxer Settings",
        SettingsSubtitle: "Changes apply live · Counts key rhythm only, never logs typed text",
        SectionThemes: "Built-in Themes",
        SectionBackgroundAndSize: "Background, Opacity & Size",
        ButtonColorPicker: "Picker...",
        LabelBackgroundOpacity: "Opacity",
        LabelOverallSize: "Size",
        SizeSmall: "Small",
        SizeMedium: "Medium",
        SizeLarge: "Large",
        SectionStickerModule: "1. Sticker Module (Animated)",
        StickerOff: "Off",
        StickerMoodEmoji: "Mood Emoji",
        StickerDynamicFlame: "Flame",
        StickerHint: "Emoji escalates to fury · Flame smolders on idle and roars as you type",
        SectionNumberModule: "2. APM Number Module",
        CheckShowApmNumber: "Show APM number",
        CheckShowApmUnit: "Show \"APM\" unit",
        CheckSpeedColoring: "Auto color by APM tier (80 / 160 / 240+)",
        CheckIgnoreRepeatedKey: "Ignore consecutive repeated keys (e.g. Space spam)",
        LabelHudFont: "HUD Font",
        FontOutfit: "Outfit",
        FontJetBrains: "JetBrains",
        FontChakra: "Chakra",
        LabelSlidingWindow: "Window",
        SecondsUnitSuffix: "s",
        SectionChartModule: "3. Chart Module",
        ChartOff: "Off",
        ChartSparkline3h: "3h Peak Sparkline",
        SectionWindowAndSystem: "Window & System",
        LabelLanguage: "Language",
        LanguageAuto: "System",
        LanguageChinese: "简体中文",
        LanguageEnglish: "English",
        CheckSnapToEdges: "Snap to screen edges while dragging",
        CheckHideInFullscreen: "Auto-hide during fullscreen games & exclusive fullscreen",
        CheckLockClickThrough: "Lock position & click-through (unlock via tray)",
        CheckAutoStart: "Start KeyBoxer with Windows",
        ButtonResetAppearance: "Reset Style",
        ButtonResetPosition: "Reset Position",
        ButtonDone: "Done");

    public static AppLanguage ResolveEffectiveLanguage(AppLanguage configured, CultureInfo? systemCulture = null)
    {
        if (configured == AppLanguage.Chinese || configured == AppLanguage.English)
        {
            return configured;
        }

        var culture = systemCulture ?? CultureInfo.CurrentUICulture;
        return string.Equals(culture.TwoLetterISOLanguageName, "zh", StringComparison.OrdinalIgnoreCase)
            ? AppLanguage.Chinese
            : AppLanguage.English;
    }

    public static LocalizedStrings GetStrings(AppLanguage configured, CultureInfo? systemCulture = null)
    {
        return ResolveEffectiveLanguage(configured, systemCulture) == AppLanguage.Chinese
            ? ChineseStrings
            : EnglishStrings;
    }

    public static (string DisplayName, string Description) GetThemeText(string themeId, LocalizedStrings strings)
    {
        if (strings.IsChinese)
        {
            return themeId switch
            {
                ThemeCatalog.MinimalTransparentId => ("Transparent 纯净透明", "纯透明底 · 高对比柔和阴影白字"),
                ThemeCatalog.FrostedLightId => ("Frosted Light 雾面浅白", "浅白半透底 · 深灰数字 · 轻盈边界"),
                ThemeCatalog.CyberNeonId => ("Cyber Neon 赛博霓虹", "深墨底 · 青绿荧光 · 霓虹描边"),
                _ => ("Obsidian 曜石暗黑", "暗黑半透底 · 亮白数字 · 细微描边")
            };
        }

        return themeId switch
        {
            ThemeCatalog.MinimalTransparentId => ("Transparent", "Clear bg · Crisp halo white"),
            ThemeCatalog.FrostedLightId => ("Frosted Light", "Light glass · Slate digits"),
            ThemeCatalog.CyberNeonId => ("Cyber Neon", "Deep ink · Neon mint rim"),
            _ => ("Obsidian", "Dark glass · Crisp white")
        };
    }

    public static string GetSizeLabel(OverlaySizePreset preset, LocalizedStrings strings)
    {
        return preset switch
        {
            OverlaySizePreset.Small => strings.SizeSmall,
            OverlaySizePreset.Large => strings.SizeLarge,
            _ => strings.SizeMedium
        };
    }

    public static string GetFontLabel(OverlayFontPreset preset, LocalizedStrings strings)
    {
        return preset switch
        {
            OverlayFontPreset.JetBrainsMono => strings.FontJetBrains,
            OverlayFontPreset.ChakraPetch => strings.FontChakra,
            _ => strings.FontOutfit
        };
    }
}
