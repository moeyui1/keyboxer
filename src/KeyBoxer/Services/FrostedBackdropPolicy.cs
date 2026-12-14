using KeyBoxer.Interop;
using Microsoft.Win32;

namespace KeyBoxer.Services;

public readonly record struct BackdropEnvironmentSnapshot(
    int OsBuildNumber,
    bool IsDwmCompositionEnabled,
    bool IsSystemTransparencyEnabled,
    bool IsRemoteSession,
    bool IsRemoteControl);

public static class FrostedBackdropPolicy
{
    public const int Windows11MinimumBuild = 22000;
    private const string PersonalizeRegistryPath = @"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize";
    private const string EnableTransparencyValueName = "EnableTransparency";

    public static bool CanUseDwmAcrylic(BackdropEnvironmentSnapshot environment)
    {
        return environment.OsBuildNumber >= Windows11MinimumBuild
            && environment.IsDwmCompositionEnabled
            && environment.IsSystemTransparencyEnabled
            && !environment.IsRemoteSession
            && !environment.IsRemoteControl;
    }

    public static BackdropEnvironmentSnapshot CaptureCurrentEnvironment()
    {
        var osBuildNumber = Environment.OSVersion.Version.Build;
        var isDwmCompositionEnabled = true;
        try
        {
            var hresult = NativeMethods.DwmIsCompositionEnabled(out var dwmEnabled);
            isDwmCompositionEnabled = hresult == 0 && dwmEnabled;
        }
        catch
        {
            isDwmCompositionEnabled = false;
        }

        var isSystemTransparencyEnabled = ReadSystemTransparencyEnabled();
        var isRemoteSession = NativeMethods.GetSystemMetrics(NativeMethods.SmRemoteSession) != 0;
        var isRemoteControl = NativeMethods.GetSystemMetrics(NativeMethods.SmRemoteControl) != 0;

        return new BackdropEnvironmentSnapshot(
            osBuildNumber,
            isDwmCompositionEnabled,
            isSystemTransparencyEnabled,
            isRemoteSession,
            isRemoteControl);
    }

    private static bool ReadSystemTransparencyEnabled()
    {
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(PersonalizeRegistryPath, writable: false);
            var rawValue = key?.GetValue(EnableTransparencyValueName);
            if (rawValue is int intValue)
            {
                return intValue != 0;
            }

            return true;
        }
        catch
        {
            return true;
        }
    }
}
