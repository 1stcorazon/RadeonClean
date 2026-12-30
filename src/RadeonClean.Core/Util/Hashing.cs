using System.Security.Cryptography;

namespace RadeonClean.Core.Util;

public static class Hashing
{
    public static async Task<string> ComputeSha256Async(string path, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        await using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read, 1 << 16, useAsync: true);
        var hash = await SHA256.HashDataAsync(stream, cancellationToken).ConfigureAwait(false);
        return Convert.ToHexStringLower(hash);
    }

    public static string NormalizeSha256(string hex)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(hex);
        return hex.Trim().ToLowerInvariant();
    }

    /// <summary>Compares two hex digests without short-circuiting on the first differing character.</summary>
    public static bool DigestsEqual(string leftHex, string rightHex)
    {
        try
        {
            var left = Convert.FromHexString(NormalizeSha256(leftHex));
            var right = Convert.FromHexString(NormalizeSha256(rightHex));
            return CryptographicOperations.FixedTimeEquals(left, right);
        }
        catch (FormatException)
        {
            return false;
        }
    }
}
