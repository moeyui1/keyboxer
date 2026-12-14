using System.IO;
using Microsoft.Win32;

namespace KeyBoxer.Services;

public sealed class AutoStartService
{
    private const string RunRegistryPath = @"Software\Microsoft\Windows\CurrentVersion\Run";
    private const string AppRegistryValueName = "KeyBoxer";
    public const string StartupArgument = "--startup";

    public static bool IsAutoStartLaunch(string[]? args)
    {
        if (args is null || args.Length == 0)
        {
            return false;
        }

        foreach (var arg in args)
        {
            if (string.Equals(arg, StartupArgument, StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }
        }

        return false;
    }

    public static string BuildRunRegistryValue(string processPath)
    {
        return $"\"{processPath}\" {StartupArgument}";
    }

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

            runKey.SetValue(AppRegistryValueName, BuildRunRegistryValue(processPath), RegistryValueKind.String);
            return true;
        }
        catch
        {
            return false;
        }
    }

    public void EnsureStartupArgumentIfPointingToCurrentProcess()
    {
        try
        {
            var processPath = Environment.ProcessPath;
            if (string.IsNullOrWhiteSpace(processPath) || !File.Exists(processPath))
            {
                return;
            }

            var fileName = Path.GetFileName(processPath);
            if (string.Equals(fileName, "dotnet.exe", StringComparison.OrdinalIgnoreCase))
            {
                return;
            }

            using var runKey = Registry.CurrentUser.OpenSubKey(RunRegistryPath, writable: true);
            var existingValue = runKey?.GetValue(AppRegistryValueName) as string;
            if (string.IsNullOrWhiteSpace(existingValue))
            {
                return;
            }

            var legacyQuotedPath = $"\"{processPath}\"";
            if (string.Equals(existingValue.Trim(), legacyQuotedPath, StringComparison.OrdinalIgnoreCase)
                || string.Equals(existingValue.Trim(), processPath, StringComparison.OrdinalIgnoreCase))
            {
                runKey!.SetValue(AppRegistryValueName, BuildRunRegistryValue(processPath), RegistryValueKind.String);
            }
        }
        catch
        {
        }
    }
}
