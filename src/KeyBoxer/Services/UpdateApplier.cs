using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Text;
using KeyBoxer.Models;

namespace KeyBoxer.Services;

public static class UpdateApplier
{
    public const string ApplyUpdateFlag = "--apply-update";
    public const string UpdatedFromFlag = "--updated-from";
    public const string SourceArg = "--source";
    public const string TargetArg = "--target";
    public const string ParentPidArg = "--parent-pid";
    public const string ExeNameArg = "--exe-name";
    public const string StagingRootArg = "--staging-root";
    public const string UpdaterPidArg = "--updater-pid";
    public const string UpdatedVersionArg = "--updated-version";

    public static string GetDefaultUpdatesRootDirectory()
    {
        return Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "KeyBoxer",
            "Updates");
    }

    public static bool TryParseApplyArgs(string[] args, out UpdateApplyOptions? options)
    {
        options = null;
        if (args.Length == 0 || !args.Any(arg => string.Equals(arg, ApplyUpdateFlag, StringComparison.OrdinalIgnoreCase)))
        {
            return false;
        }

        var source = GetOptionValue(args, SourceArg);
        var target = GetOptionValue(args, TargetArg);
        var exeName = GetOptionValue(args, ExeNameArg) ?? "KeyBoxer.exe";
        var stagingRoot = GetOptionValue(args, StagingRootArg) ?? string.Empty;
        var parentPidText = GetOptionValue(args, ParentPidArg);
        _ = int.TryParse(parentPidText, NumberStyles.Integer, CultureInfo.InvariantCulture, out var parentPid);

        if (string.IsNullOrWhiteSpace(source) || string.IsNullOrWhiteSpace(target))
        {
            return false;
        }

        options = new UpdateApplyOptions(
            SourceDirectory: source,
            TargetDirectory: target,
            ParentProcessId: parentPid,
            ExecutableName: Path.GetFileName(exeName),
            StagingRootDirectory: stagingRoot);
        return true;
    }

    public static bool TryParsePostUpdateArgs(string[] args, out PostUpdateCleanupOptions? options)
    {
        options = null;
        var stagingRoot = GetOptionValue(args, UpdatedFromFlag);
        if (string.IsNullOrWhiteSpace(stagingRoot))
        {
            return false;
        }

        var updaterPidText = GetOptionValue(args, UpdaterPidArg);
        _ = int.TryParse(updaterPidText, NumberStyles.Integer, CultureInfo.InvariantCulture, out var updaterPid);
        var versionTag = GetOptionValue(args, UpdatedVersionArg);

        options = new PostUpdateCleanupOptions(
            StagingRootDirectory: stagingRoot,
            UpdaterProcessId: updaterPid,
            UpdatedVersionTag: string.IsNullOrWhiteSpace(versionTag) ? null : versionTag);
        return true;
    }

    public static IReadOnlyList<string> BuildApplyArguments(UpdateApplyOptions options)
    {
        var args = new List<string>
        {
            ApplyUpdateFlag,
            SourceArg, options.SourceDirectory,
            TargetArg, options.TargetDirectory,
            ParentPidArg, options.ParentProcessId.ToString(CultureInfo.InvariantCulture),
            ExeNameArg, options.ExecutableName
        };

        if (!string.IsNullOrWhiteSpace(options.StagingRootDirectory))
        {
            args.Add(StagingRootArg);
            args.Add(options.StagingRootDirectory);
        }

        return args;
    }

    public static string FormatWindowsCommandLine(IEnumerable<string> arguments)
    {
        return string.Join(" ", arguments.Select(EscapeWindowsArgument));
    }

    public static string EscapeWindowsArgument(string argument)
    {
        if (string.IsNullOrEmpty(argument))
        {
            return "\"\"";
        }

        var needsQuotes = false;
        foreach (var ch in argument)
        {
            if (char.IsWhiteSpace(ch) || ch == '"')
            {
                needsQuotes = true;
                break;
            }
        }

        if (!needsQuotes)
        {
            return argument;
        }

        var builder = new StringBuilder(argument.Length + 8);
        builder.Append('"');
        var backslashCount = 0;
        foreach (var ch in argument)
        {
            if (ch == '\\')
            {
                backslashCount++;
                continue;
            }

            if (ch == '"')
            {
                builder.Append('\\', backslashCount * 2 + 1);
                builder.Append('"');
                backslashCount = 0;
                continue;
            }

            if (backslashCount > 0)
            {
                builder.Append('\\', backslashCount);
                backslashCount = 0;
            }

            builder.Append(ch);
        }

        if (backslashCount > 0)
        {
            builder.Append('\\', backslashCount * 2);
        }

        builder.Append('"');
        return builder.ToString();
    }

    public static string ExtractZipSafely(string zipPath, string destinationDirectory, string expectedExecutableName = "KeyBoxer.exe")
    {
        if (Directory.Exists(destinationDirectory))
        {
            Directory.Delete(destinationDirectory, recursive: true);
        }

        Directory.CreateDirectory(destinationDirectory);

        var fullDestinationRoot = Path.GetFullPath(destinationDirectory)
            .TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar)
            + Path.DirectorySeparatorChar;

        using var archive = ZipFile.OpenRead(zipPath);
        foreach (var entry in archive.Entries)
        {
            if (string.IsNullOrEmpty(entry.FullName))
            {
                continue;
            }

            var destinationPath = Path.GetFullPath(Path.Combine(destinationDirectory, entry.FullName));
            if (!destinationPath.StartsWith(fullDestinationRoot, StringComparison.OrdinalIgnoreCase))
            {
                throw new InvalidDataException($"Archive entry escapes destination directory: {entry.FullName}");
            }

            if (entry.FullName.EndsWith('/') || entry.FullName.EndsWith('\\'))
            {
                Directory.CreateDirectory(destinationPath);
                continue;
            }

            var entryDir = Path.GetDirectoryName(destinationPath);
            if (!string.IsNullOrEmpty(entryDir))
            {
                Directory.CreateDirectory(entryDir);
            }

            entry.ExtractToFile(destinationPath, overwrite: true);
        }

        var exePath = Path.Combine(destinationDirectory, expectedExecutableName);
        if (!File.Exists(exePath) || new FileInfo(exePath).Length == 0)
        {
            throw new FileNotFoundException($"Update archive does not contain {expectedExecutableName}.", exePath);
        }

        return exePath;
    }

    public static bool IsDirectoryWritable(string directoryPath)
    {
        try
        {
            if (!Directory.Exists(directoryPath))
            {
                return false;
            }

            var probePath = Path.Combine(directoryPath, $".keyboxer-write-probe-{Guid.NewGuid():N}.tmp");
            using (File.Create(probePath))
            {
            }

            File.Delete(probePath);
            return true;
        }
        catch
        {
            return false;
        }
    }

    public static bool ApplyStagedUpdateAndRelaunch(
        UpdateApplyOptions options,
        Action<string, IReadOnlyList<string>>? launchProcess = null,
        TimeSpan? parentWaitTimeout = null,
        TimeSpan? fileLockRetryTimeout = null)
    {
        const string canonicalSourceExeName = "KeyBoxer.exe";
        var sourceExePath = Path.Combine(options.SourceDirectory, canonicalSourceExeName);
        var sourceExeName = canonicalSourceExeName;
        if (!File.Exists(sourceExePath))
        {
            sourceExeName = options.ExecutableName;
            sourceExePath = Path.Combine(options.SourceDirectory, sourceExeName);
        }

        var targetExePath = Path.Combine(options.TargetDirectory, options.ExecutableName);
        var backupExePath = $"{targetExePath}.old";

        if (!File.Exists(sourceExePath))
        {
            return false;
        }

        Directory.CreateDirectory(options.TargetDirectory);
        WaitForProcessExit(options.ParentProcessId, parentWaitTimeout ?? TimeSpan.FromSeconds(15));

        var backupCreated = false;
        if (File.Exists(targetExePath))
        {
            backupCreated = MoveWithRetry(
                targetExePath,
                backupExePath,
                fileLockRetryTimeout ?? TimeSpan.FromSeconds(10));
            if (!backupCreated)
            {
                return false;
            }
        }

        try
        {
            File.Copy(sourceExePath, targetExePath, overwrite: true);
        }
        catch
        {
            if (backupCreated && File.Exists(backupExePath) && !File.Exists(targetExePath))
            {
                try
                {
                    File.Move(backupExePath, targetExePath, overwrite: true);
                }
                catch
                {
                }
            }

            return false;
        }

        CopySupportingFilesBestEffort(options.SourceDirectory, options.TargetDirectory, sourceExeName);

        var updatedVersionTag = AppVersionInfo.GetCurrentVersion().TagString;
        var relaunchArgs = new List<string>();
        if (!string.IsNullOrWhiteSpace(options.StagingRootDirectory))
        {
            relaunchArgs.Add(UpdatedFromFlag);
            relaunchArgs.Add(options.StagingRootDirectory);
            relaunchArgs.Add(UpdaterPidArg);
            relaunchArgs.Add(Environment.ProcessId.ToString(CultureInfo.InvariantCulture));
            relaunchArgs.Add(UpdatedVersionArg);
            relaunchArgs.Add(updatedVersionTag);
        }

        if (launchProcess is not null)
        {
            launchProcess(targetExePath, relaunchArgs);
        }
        else
        {
            var startInfo = new ProcessStartInfo
            {
                FileName = targetExePath,
                WorkingDirectory = options.TargetDirectory,
                UseShellExecute = false
            };
            foreach (var arg in relaunchArgs)
            {
                startInfo.ArgumentList.Add(arg);
            }

            Process.Start(startInfo);
        }

        return true;
    }

    public static async Task CleanupAfterUpdateAsync(
        PostUpdateCleanupOptions? options,
        string? currentProcessPath = null)
    {
        if (options is not null && options.UpdaterProcessId > 0)
        {
            await Task.Run(() => WaitForProcessExit(options.UpdaterProcessId, TimeSpan.FromSeconds(10)))
                .ConfigureAwait(false);
        }

        var resolvedExePath = currentProcessPath ?? Environment.ProcessPath;
        if (!string.IsNullOrWhiteSpace(resolvedExePath))
        {
            var backupPath = $"{resolvedExePath}.old";
            await TryDeleteFileWithRetryAsync(backupPath).ConfigureAwait(false);
        }

        var stagingRoot = options?.StagingRootDirectory;
        if (!string.IsNullOrWhiteSpace(stagingRoot) && Directory.Exists(stagingRoot))
        {
            await TryDeleteDirectoryWithRetryAsync(stagingRoot).ConfigureAwait(false);
        }

        CleanupStaleStagingDirectories(GetDefaultUpdatesRootDirectory(), TimeSpan.FromHours(1));
    }

    public static void CleanupStaleStagingDirectories(string updatesRootDirectory, TimeSpan maxAge)
    {
        try
        {
            if (!Directory.Exists(updatesRootDirectory))
            {
                return;
            }

            var cutoffUtc = DateTime.UtcNow - maxAge;
            foreach (var directory in Directory.EnumerateDirectories(updatesRootDirectory))
            {
                try
                {
                    if (Directory.GetLastWriteTimeUtc(directory) < cutoffUtc)
                    {
                        Directory.Delete(directory, recursive: true);
                    }
                }
                catch
                {
                }
            }
        }
        catch
        {
        }
    }

    private static void CopySupportingFilesBestEffort(
        string sourceDirectory,
        string targetDirectory,
        string executableName)
    {
        try
        {
            foreach (var sourceFile in Directory.EnumerateFiles(sourceDirectory, "*", SearchOption.TopDirectoryOnly))
            {
                var fileName = Path.GetFileName(sourceFile);
                if (string.Equals(fileName, executableName, StringComparison.OrdinalIgnoreCase))
                {
                    continue;
                }

                try
                {
                    File.Copy(sourceFile, Path.Combine(targetDirectory, fileName), overwrite: true);
                }
                catch
                {
                }
            }
        }
        catch
        {
        }
    }

    private static void WaitForProcessExit(int processId, TimeSpan timeout)
    {
        if (processId <= 0 || processId == Environment.ProcessId)
        {
            return;
        }

        try
        {
            using var process = Process.GetProcessById(processId);
            if (!process.HasExited)
            {
                process.WaitForExit((int)Math.Clamp(timeout.TotalMilliseconds, 500, 60_000));
            }
        }
        catch (ArgumentException)
        {
        }
        catch (InvalidOperationException)
        {
        }
        catch
        {
        }
    }

    private static bool MoveWithRetry(string sourcePath, string destinationPath, TimeSpan timeout)
    {
        var deadline = Stopwatch.StartNew();
        while (true)
        {
            try
            {
                if (File.Exists(destinationPath))
                {
                    File.Delete(destinationPath);
                }

                File.Move(sourcePath, destinationPath);
                return true;
            }
            catch (IOException) when (deadline.Elapsed < timeout)
            {
                Thread.Sleep(150);
            }
            catch (UnauthorizedAccessException) when (deadline.Elapsed < timeout)
            {
                Thread.Sleep(150);
            }
            catch
            {
                return false;
            }
        }
    }

    private static async Task TryDeleteFileWithRetryAsync(string filePath)
    {
        for (var attempt = 0; attempt < 8; attempt++)
        {
            try
            {
                if (!File.Exists(filePath))
                {
                    return;
                }

                File.Delete(filePath);
                return;
            }
            catch
            {
                await Task.Delay(250).ConfigureAwait(false);
            }
        }
    }

    private static async Task TryDeleteDirectoryWithRetryAsync(string directoryPath)
    {
        for (var attempt = 0; attempt < 8; attempt++)
        {
            try
            {
                if (!Directory.Exists(directoryPath))
                {
                    return;
                }

                Directory.Delete(directoryPath, recursive: true);
                return;
            }
            catch
            {
                await Task.Delay(300).ConfigureAwait(false);
            }
        }
    }

    private static string? GetOptionValue(string[] args, string flagName)
    {
        for (var index = 0; index < args.Length - 1; index++)
        {
            if (string.Equals(args[index], flagName, StringComparison.OrdinalIgnoreCase))
            {
                return args[index + 1];
            }
        }

        return null;
    }
}
