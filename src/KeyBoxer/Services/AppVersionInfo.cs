using System.IO;
using System.Reflection;
using KeyBoxer.Models;

namespace KeyBoxer.Services;

public static class AppVersionInfo
{
    private const long StandaloneSizeHeuristicBytes = 25L * 1024L * 1024L;

    public static SemanticVersion GetCurrentVersion(Assembly? assembly = null)
    {
        var targetAssembly = assembly ?? typeof(AppVersionInfo).Assembly;

        var informational = targetAssembly
            .GetCustomAttribute<AssemblyInformationalVersionAttribute>()
            ?.InformationalVersion;
        if (SemanticVersion.TryParse(informational, out var parsedInfo) && parsedInfo is not null)
        {
            return parsedInfo;
        }

        var assemblyVersion = targetAssembly.GetName().Version;
        if (assemblyVersion is not null)
        {
            return new SemanticVersion(
                Math.Max(0, assemblyVersion.Major),
                Math.Max(0, assemblyVersion.Minor),
                Math.Max(0, assemblyVersion.Build));
        }

        return new SemanticVersion(1, 0, 0);
    }

    public static AppDistributionChannel DetectDistributionChannel(
        Assembly? assembly = null,
        string? processPath = null)
    {
        var resolvedProcessPath = processPath ?? Environment.ProcessPath;
        if (string.IsNullOrWhiteSpace(resolvedProcessPath) || !File.Exists(resolvedProcessPath))
        {
            return AppDistributionChannel.Dev;
        }

        var fileName = Path.GetFileName(resolvedProcessPath);
        if (string.Equals(fileName, "dotnet.exe", StringComparison.OrdinalIgnoreCase))
        {
            return AppDistributionChannel.Dev;
        }

        var directory = Path.GetDirectoryName(resolvedProcessPath);
        if (!string.IsNullOrEmpty(directory))
        {
            var companionDll = Path.Combine(directory, $"{Path.GetFileNameWithoutExtension(fileName)}.dll");
            if (File.Exists(companionDll))
            {
                return AppDistributionChannel.Dev;
            }
        }

        var targetAssembly = assembly ?? typeof(AppVersionInfo).Assembly;
        var metadataChannel = targetAssembly
            .GetCustomAttributes<AssemblyMetadataAttribute>()
            .FirstOrDefault(attr => string.Equals(attr.Key, "DistributionChannel", StringComparison.OrdinalIgnoreCase))
            ?.Value;

        if (string.Equals(metadataChannel, "standalone", StringComparison.OrdinalIgnoreCase))
        {
            return AppDistributionChannel.Standalone;
        }

        if (string.Equals(metadataChannel, "portable", StringComparison.OrdinalIgnoreCase))
        {
            return AppDistributionChannel.Portable;
        }

        try
        {
            var fileLength = new FileInfo(resolvedProcessPath).Length;
            return fileLength >= StandaloneSizeHeuristicBytes
                ? AppDistributionChannel.Standalone
                : AppDistributionChannel.Portable;
        }
        catch
        {
            return AppDistributionChannel.Portable;
        }
    }

    public static bool CanSelfUpdateInPlace(
        string? processPath = null,
        Assembly? assembly = null)
    {
        var resolvedProcessPath = processPath ?? Environment.ProcessPath;
        if (string.IsNullOrWhiteSpace(resolvedProcessPath)
            || !File.Exists(resolvedProcessPath)
            || !resolvedProcessPath.EndsWith(".exe", StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        return DetectDistributionChannel(assembly, resolvedProcessPath) != AppDistributionChannel.Dev;
    }
}
