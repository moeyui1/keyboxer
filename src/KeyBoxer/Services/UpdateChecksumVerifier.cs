using System.IO;
using System.Security.Cryptography;
using System.Text;

namespace KeyBoxer.Services;

public static class UpdateChecksumVerifier
{
    public static Dictionary<string, string> ParseSha256Sums(string content)
    {
        var result = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        if (string.IsNullOrWhiteSpace(content))
        {
            return result;
        }

        using var reader = new StringReader(content);
        while (reader.ReadLine() is { } line)
        {
            var trimmed = line.Trim();
            if (trimmed.Length == 0 || trimmed.StartsWith('#'))
            {
                continue;
            }

            var separatorIndex = trimmed.IndexOfAny([' ', '\t']);
            if (separatorIndex != 64)
            {
                continue;
            }

            var hashPart = trimmed[..64];
            if (!IsHexString(hashPart))
            {
                continue;
            }

            var filePart = trimmed[64..].Trim();
            if (filePart.StartsWith('*'))
            {
                filePart = filePart[1..].Trim();
            }

            if (filePart.StartsWith("./", StringComparison.Ordinal) || filePart.StartsWith(".\\", StringComparison.Ordinal))
            {
                filePart = filePart[2..];
            }

            if (filePart.Length == 0)
            {
                continue;
            }

            var fileName = Path.GetFileName(filePart);
            if (!string.IsNullOrWhiteSpace(fileName))
            {
                result[fileName] = hashPart.ToLowerInvariant();
            }
        }

        return result;
    }

    public static async Task<string> ComputeFileSha256Async(
        string filePath,
        CancellationToken cancellationToken = default)
    {
        await using var stream = new FileStream(
            filePath,
            FileMode.Open,
            FileAccess.Read,
            FileShare.Read,
            bufferSize: 64 * 1024,
            useAsync: true);

        var hashBytes = await SHA256.HashDataAsync(stream, cancellationToken).ConfigureAwait(false);
        return Convert.ToHexString(hashBytes).ToLowerInvariant();
    }

    public static async Task<bool> VerifyFileAsync(
        string filePath,
        string expectedSha256Hex,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(expectedSha256Hex))
        {
            return false;
        }

        var normalizedExpected = expectedSha256Hex.Trim().ToLowerInvariant();
        if (normalizedExpected.Length != 64 || !IsHexString(normalizedExpected))
        {
            return false;
        }

        var actualHash = await ComputeFileSha256Async(filePath, cancellationToken).ConfigureAwait(false);
        return CryptographicOperations.FixedTimeEquals(
            Encoding.ASCII.GetBytes(actualHash),
            Encoding.ASCII.GetBytes(normalizedExpected));
    }

    private static bool IsHexString(string value)
    {
        foreach (var ch in value)
        {
            var isHex = (ch >= '0' && ch <= '9')
                || (ch >= 'a' && ch <= 'f')
                || (ch >= 'A' && ch <= 'F');
            if (!isHex)
            {
                return false;
            }
        }

        return value.Length > 0;
    }
}
