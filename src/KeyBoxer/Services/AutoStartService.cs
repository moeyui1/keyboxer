using System.IO;
using Microsoft.Win32;

namespace KeyBoxer.Services;

public sealed class AutoStartService
{
    private const string RunRegistryPath = @"Software\Microsoft\Windows\CurrentVersion\Run";
    private const string AppRegistryValueName = "KeyBoxer";

    public bool IsEnabled()
    {
        try
        {
            using var runKey = Registry.CurrentUser.OpenSubKey(RunRegistryPath, writable: false);
            var existingValue = runKey?.GetValue(AppRegistryValueName) as string;
            return !string.IsNullOrWhiteSpace(existingValue);
        }
        catch
        {
            return false;
        }
    }

    public bool TrySetEnabled(bool enabled)
    {
        try
        {
            using var runKey = Registry.CurrentUser.OpenSubKey(RunRegistryPath, writable: true)
                ?? Registry.CurrentUser.CreateSubKey(RunRegistryPath);

            if (runKey is null)
            {
                return false;
            }

            if (!enabled)
            {
                if (runKey.GetValue(AppRegistryValueName) is not null)
                {
                    runKey.DeleteValue(AppRegistryValueName, throwOnMissingValue: false);
                }

                return true;
            }

            var processPath = Environment.ProcessPath;
            if (string.IsNullOrWhiteSpace(processPath) || !File.Exists(processPath))
            {
                return false;
            }

            var fileName = Path.GetFileName(processPath);
            if (string.Equals(fileName, "dotnet.exe", StringComparison.OrdinalIgnoreCase))
            {
                return false;
            }

            runKey.SetValue(AppRegistryValueName, $"\"{processPath}\"", RegistryValueKind.String);
            return true;
        }
        catch
        {
            return false;
        }
    }
}
