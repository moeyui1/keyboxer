using System.IO;
using System.Runtime.InteropServices;
using System.Runtime.InteropServices.ComTypes;
using System.Text;

namespace KeyBoxer.Services;

public sealed class AutoStartService
{
    public const string ShortcutFileName = "KeyBoxer.lnk";
    public const string StartupArgument = "--startup";
    private const string ShortcutDescription = "KeyBoxer - Keyboard APM Desktop Overlay";

    private readonly string? _startupDirectoryOverride;

    public AutoStartService(string? startupDirectory = null)
    {
        _startupDirectoryOverride = string.IsNullOrWhiteSpace(startupDirectory)
            ? null
            : startupDirectory;
    }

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

    public string? GetShortcutPath()
    {
        var startupDirectory = _startupDirectoryOverride;
        if (string.IsNullOrWhiteSpace(startupDirectory))
        {
            startupDirectory = Environment.GetFolderPath(Environment.SpecialFolder.Startup);
        }

        if (string.IsNullOrWhiteSpace(startupDirectory))
        {
            var appData = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
            if (!string.IsNullOrWhiteSpace(appData))
            {
                startupDirectory = Path.Combine(
                    appData,
                    "Microsoft",
                    "Windows",
                    "Start Menu",
                    "Programs",
                    "Startup");
            }
        }

        return string.IsNullOrWhiteSpace(startupDirectory)
            ? null
            : Path.Combine(startupDirectory, ShortcutFileName);
    }

    public bool IsEnabled()
    {
        try
        {
            var shortcutPath = GetShortcutPath();
            return !string.IsNullOrWhiteSpace(shortcutPath) && File.Exists(shortcutPath);
        }
        catch
        {
            return false;
        }
    }

    public bool TrySetEnabled(bool enabled, string? processPathOverride = null)
    {
        try
        {
            var shortcutPath = GetShortcutPath();
            if (string.IsNullOrWhiteSpace(shortcutPath))
            {
                return false;
            }

            if (!enabled)
            {
                if (File.Exists(shortcutPath))
                {
                    File.Delete(shortcutPath);
                }

                return true;
            }

            var processPath = processPathOverride ?? Environment.ProcessPath;
            if (string.IsNullOrWhiteSpace(processPath) || !File.Exists(processPath))
            {
                return false;
            }

            var fileName = Path.GetFileName(processPath);
            if (string.Equals(fileName, "dotnet.exe", StringComparison.OrdinalIgnoreCase))
            {
                return false;
            }

            var shortcutDirectory = Path.GetDirectoryName(shortcutPath);
            if (!string.IsNullOrWhiteSpace(shortcutDirectory))
            {
                Directory.CreateDirectory(shortcutDirectory);
            }

            CreateShortcut(shortcutPath, processPath, StartupArgument);
            return true;
        }
        catch
        {
            return false;
        }
    }

    public void EnsureStartupArgumentIfPointingToCurrentProcess(string? processPathOverride = null)
    {
        try
        {
            var processPath = processPathOverride ?? Environment.ProcessPath;
            if (string.IsNullOrWhiteSpace(processPath) || !File.Exists(processPath))
            {
                return;
            }

            var fileName = Path.GetFileName(processPath);
            if (string.Equals(fileName, "dotnet.exe", StringComparison.OrdinalIgnoreCase))
            {
                return;
            }

            var shortcutPath = GetShortcutPath();
            if (string.IsNullOrWhiteSpace(shortcutPath) || !File.Exists(shortcutPath))
            {
                return;
            }

            if (!TryReadShortcut(shortcutPath, out var existingTarget, out var existingArguments))
            {
                return;
            }

            if (string.Equals(existingTarget.Trim(), processPath.Trim(), StringComparison.OrdinalIgnoreCase)
                && !existingArguments.Contains(StartupArgument, StringComparison.OrdinalIgnoreCase))
            {
                CreateShortcut(shortcutPath, processPath, StartupArgument);
            }
        }
        catch
        {
        }
    }

    public static void CreateShortcut(string shortcutPath, string targetExecutablePath, string arguments)
    {
        var shellLink = (IShellLinkW)(object)new ShellLinkComObject();
        try
        {
            shellLink.SetPath(targetExecutablePath);
            shellLink.SetArguments(arguments);
            shellLink.SetDescription(ShortcutDescription);
            shellLink.SetIconLocation(targetExecutablePath, 0);

            var workingDirectory = Path.GetDirectoryName(targetExecutablePath);
            if (!string.IsNullOrWhiteSpace(workingDirectory))
            {
                shellLink.SetWorkingDirectory(workingDirectory);
            }

            var persistFile = (IPersistFile)shellLink;
            persistFile.Save(shortcutPath, fRemember: true);
        }
        finally
        {
            if (Marshal.IsComObject(shellLink))
            {
                Marshal.ReleaseComObject(shellLink);
            }
        }
    }

    public static bool TryReadShortcut(string shortcutPath, out string targetPath, out string arguments)
    {
        targetPath = string.Empty;
        arguments = string.Empty;

        if (!File.Exists(shortcutPath))
        {
            return false;
        }

        var shellLink = (IShellLinkW)(object)new ShellLinkComObject();
        try
        {
            var persistFile = (IPersistFile)shellLink;
            persistFile.Load(shortcutPath, 0);

            var pathBuffer = new StringBuilder(1024);
            shellLink.GetPath(pathBuffer, pathBuffer.Capacity, IntPtr.Zero, 0);

            var argumentsBuffer = new StringBuilder(1024);
            shellLink.GetArguments(argumentsBuffer, argumentsBuffer.Capacity);

            targetPath = pathBuffer.ToString();
            arguments = argumentsBuffer.ToString();
            return !string.IsNullOrWhiteSpace(targetPath);
        }
        catch
        {
            return false;
        }
        finally
        {
            if (Marshal.IsComObject(shellLink))
            {
                Marshal.ReleaseComObject(shellLink);
            }
        }
    }

    [ComImport]
    [Guid("00021401-0000-0000-C000-000000000046")]
    private sealed class ShellLinkComObject
    {
    }

    [ComImport]
    [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    [Guid("000214F9-0000-0000-C000-000000000046")]
    private interface IShellLinkW
    {
        void GetPath(
            [Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder fileBuffer,
            int maxPathLength,
            IntPtr findData,
            uint flags);

        void GetIDList(out IntPtr itemIdList);
        void SetIDList(IntPtr itemIdList);

        void GetDescription(
            [Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder descriptionBuffer,
            int maxDescriptionLength);

        void SetDescription([MarshalAs(UnmanagedType.LPWStr)] string description);

        void GetWorkingDirectory(
            [Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder directoryBuffer,
            int maxDirectoryLength);

        void SetWorkingDirectory([MarshalAs(UnmanagedType.LPWStr)] string directory);

        void GetArguments(
            [Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder argumentsBuffer,
            int maxArgumentsLength);

        void SetArguments([MarshalAs(UnmanagedType.LPWStr)] string arguments);
        void GetHotkey(out short hotkey);
        void SetHotkey(short hotkey);
        void GetShowCmd(out int showCommand);
        void SetShowCmd(int showCommand);

        void GetIconLocation(
            [Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder iconPathBuffer,
            int maxIconPathLength,
            out int iconIndex);

        void SetIconLocation([MarshalAs(UnmanagedType.LPWStr)] string iconPath, int iconIndex);
        void SetRelativePath([MarshalAs(UnmanagedType.LPWStr)] string relativePath, uint reserved);
        void Resolve(IntPtr windowHandle, uint flags);
        void SetPath([MarshalAs(UnmanagedType.LPWStr)] string targetPath);
    }
}
