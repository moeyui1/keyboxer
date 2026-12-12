using System.IO;
using System.IO.Compression;
using KeyBoxer.Models;
using KeyBoxer.Services;
using KeyBoxer.Views;
using Xunit;

namespace KeyBoxer.Tests;

public sealed class UpdateApplierTests : IDisposable
{
    private readonly string _tempRoot;

    public UpdateApplierTests()
    {
        _tempRoot = Path.Combine(Path.GetTempPath(), "KeyBoxerUpdaterTests_" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_tempRoot);
    }

    [Fact]
    public void BuildAndParseApplyArgs_RoundTripsUnicodeAndSpaces()
    {
        var expected = new UpdateApplyOptions(
            SourceDirectory: @"C:\Users\测试 用户\AppData\Local\KeyBoxer\Updates\v1.4.0\extracted",
            TargetDirectory: @"D:\我的工具\KeyBoxer App",
            ParentProcessId: 4242,
            ExecutableName: "KeyBoxer.exe",
            StagingRootDirectory: @"C:\Users\测试 用户\AppData\Local\KeyBoxer\Updates\v1.4.0");

        var args = UpdateApplier.BuildApplyArguments(expected).ToArray();
        var parsed = UpdateApplier.TryParseApplyArgs(args, out var actual);

        Assert.True(parsed);
        Assert.Equal(expected, actual);
    }

    [Fact]
    public void EscapeWindowsArgument_HandlesSpacesQuotesAndTrailingBackslashes()
    {
        Assert.Equal("simple", UpdateApplier.EscapeWindowsArgument("simple"));
        Assert.Equal("\"C:\\My Apps\\KeyBoxer\\\\\"", UpdateApplier.EscapeWindowsArgument(@"C:\My Apps\KeyBoxer\"));
        Assert.Equal("\"has \\\"quote\\\"\"", UpdateApplier.EscapeWindowsArgument("has \"quote\""));
    }

    [Fact]
    public void ExtractZipSafely_RejectsPathTraversalEntries()
    {
        var zipPath = Path.Combine(_tempRoot, "evil.zip");
        using (var archive = ZipFile.Open(zipPath, ZipArchiveMode.Create))
        {
            var entry = archive.CreateEntry(@"..\escaped.txt");
            using var writer = new StreamWriter(entry.Open());
            writer.Write("malicious");
        }

        var extractDir = Path.Combine(_tempRoot, "out");
        Assert.Throws<InvalidDataException>(() => UpdateApplier.ExtractZipSafely(zipPath, extractDir));
    }

    [Fact]
    public async Task ApplyStagedUpdateAndCleanup_SwapsExecutablePreservesNameAndRemovesStaging()
    {
        var stagingRoot = Path.Combine(_tempRoot, "staging");
        var sourceDir = Path.Combine(stagingRoot, "extracted");
        var targetDir = Path.Combine(_tempRoot, "install dir");
        Directory.CreateDirectory(sourceDir);
        Directory.CreateDirectory(targetDir);

        await File.WriteAllTextAsync(Path.Combine(sourceDir, "KeyBoxer.exe"), "NEW_BINARY_V140");
        await File.WriteAllTextAsync(Path.Combine(sourceDir, "README.md"), "NEW_README");
        await File.WriteAllTextAsync(Path.Combine(targetDir, "MyKeyBoxer.exe"), "OLD_BINARY_V130");
        await File.WriteAllTextAsync(Path.Combine(targetDir, "README.md"), "OLD_README");

        string? launchedPath = null;
        IReadOnlyList<string>? launchedArgs = null;

        var options = new UpdateApplyOptions(
            SourceDirectory: sourceDir,
            TargetDirectory: targetDir,
            ParentProcessId: 0,
            ExecutableName: "MyKeyBoxer.exe",
            StagingRootDirectory: stagingRoot);

        var applied = UpdateApplier.ApplyStagedUpdateAndRelaunch(
            options,
            launchProcess: (path, args) =>
            {
                launchedPath = path;
                launchedArgs = args;
            });

        Assert.True(applied);
        Assert.Equal("NEW_BINARY_V140", await File.ReadAllTextAsync(Path.Combine(targetDir, "MyKeyBoxer.exe")));
        Assert.Equal("NEW_README", await File.ReadAllTextAsync(Path.Combine(targetDir, "README.md")));
        Assert.False(File.Exists(Path.Combine(targetDir, "KeyBoxer.exe")));
        Assert.True(File.Exists(Path.Combine(targetDir, "MyKeyBoxer.exe.old")));
        Assert.Equal(Path.Combine(targetDir, "MyKeyBoxer.exe"), launchedPath);
        Assert.NotNull(launchedArgs);
        Assert.True(UpdateApplier.TryParsePostUpdateArgs(launchedArgs!.ToArray(), out var cleanupOptions));
        Assert.Equal(stagingRoot, cleanupOptions!.StagingRootDirectory);

        var postCleanup = cleanupOptions with { UpdaterProcessId = 0 };
        await UpdateApplier.CleanupAfterUpdateAsync(postCleanup, Path.Combine(targetDir, "MyKeyBoxer.exe"));

        Assert.False(File.Exists(Path.Combine(targetDir, "MyKeyBoxer.exe.old")));
        Assert.False(Directory.Exists(stagingRoot));
    }

    [Theory]
    [InlineData(512, "512 B")]
    [InlineData(2048, "2 KB")]
    [InlineData(71_400_000, "68.1 MB")]
    public void FormatBytes_FormatsReadableSizesWithDecimalPlaces(long bytes, string expected)
    {
        Assert.Equal(expected, UpdateWindow.FormatBytes(bytes));
    }

    public void Dispose()
    {
        if (Directory.Exists(_tempRoot))
        {
            Directory.Delete(_tempRoot, recursive: true);
        }
    }
}
