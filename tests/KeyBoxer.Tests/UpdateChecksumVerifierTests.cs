using System.IO;
using System.Text;
using KeyBoxer.Services;
using Xunit;

namespace KeyBoxer.Tests;

public sealed class UpdateChecksumVerifierTests : IDisposable
{
    private readonly string _tempDir;

    public UpdateChecksumVerifierTests()
    {
        _tempDir = Path.Combine(Path.GetTempPath(), "KeyBoxerChecksumTests_" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_tempDir);
    }

    [Fact]
    public void ParseSha256Sums_HandlesStandardBinaryAndRelativeFormats()
    {
        var hashA = new string('a', 64);
        var hashB = new string('B', 64);
        var content = $"""
            # KeyBoxer checksums
            {hashA}  KeyBoxer-v1.3.0-win-x64-standalone.zip
            {hashB} *./KeyBoxer-v1.3.0-win-x64-portable.zip
            malformed line here
            """;

        var map = UpdateChecksumVerifier.ParseSha256Sums(content);

        Assert.Equal(2, map.Count);
        Assert.Equal(hashA, map["keyboxer-v1.3.0-win-x64-standalone.zip"]);
        Assert.Equal(hashB.ToLowerInvariant(), map["KeyBoxer-v1.3.0-win-x64-portable.zip"]);
    }

    [Fact]
    public async Task VerifyFileAsync_MatchesValidHashAndRejectsTamperedFile()
    {
        var filePath = Path.Combine(_tempDir, "payload.bin");
        await File.WriteAllBytesAsync(filePath, Encoding.UTF8.GetBytes("KeyBoxer release archive"));

        var actualHash = await UpdateChecksumVerifier.ComputeFileSha256Async(filePath);

        Assert.Equal(64, actualHash.Length);
        Assert.True(await UpdateChecksumVerifier.VerifyFileAsync(filePath, actualHash.ToUpperInvariant()));
        Assert.False(await UpdateChecksumVerifier.VerifyFileAsync(filePath, new string('0', 64)));
        Assert.False(await UpdateChecksumVerifier.VerifyFileAsync(filePath, "short-hash"));
    }

    public void Dispose()
    {
        if (Directory.Exists(_tempDir))
        {
            Directory.Delete(_tempDir, recursive: true);
        }
    }
}
