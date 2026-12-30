using System.Diagnostics;
using System.Net;
using System.Net.Http.Headers;
using RadeonClean.Core.Util;

namespace RadeonClean.Core.Download;

public sealed record DownloadProgress(long BytesReceived, long? TotalBytes, double? Fraction, double BytesPerSecond);

public sealed record DownloadResult(string FilePath, long Bytes, string Sha256);

public sealed class ChecksumMismatchException(string expected, string actual)
    : Exception($"SHA-256 mismatch: expected {expected}, got {actual}.")
{
    public string Expected { get; } = expected;
    public string Actual { get; } = actual;
}

/// <summary>
/// Resumable HTTP downloader with SHA-256 verification. Partial downloads are kept in
/// "&lt;file&gt;.part" and resumed with a Range request on the next attempt.
/// </summary>
public sealed class DriverDownloader(HttpClient httpClient)
{
    private readonly HttpClient _http = httpClient ?? throw new ArgumentNullException(nameof(httpClient));

    public async Task<DownloadResult> DownloadAsync(
        Uri uri,
        string destinationPath,
        string? expectedSha256 = null,
        IProgress<DownloadProgress>? progress = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(uri);
        ArgumentException.ThrowIfNullOrWhiteSpace(destinationPath);

        var destination = Path.GetFullPath(destinationPath);
        var directory = Path.GetDirectoryName(destination);
        if (!string.IsNullOrEmpty(directory))
        {
            Directory.CreateDirectory(directory);
        }

        var expected = string.IsNullOrWhiteSpace(expectedSha256) ? null : Hashing.NormalizeSha256(expectedSha256);
        if (expected is not null && File.Exists(destination))
        {
            var existingHash = await Hashing.ComputeSha256Async(destination, cancellationToken).ConfigureAwait(false);
            if (Hashing.DigestsEqual(existingHash, expected))
            {
                var info = new FileInfo(destination);
                progress?.Report(new DownloadProgress(info.Length, info.Length, 1.0, 0));
                return new DownloadResult(destination, info.Length, existingHash);
            }
        }

        var partPath = destination + ".part";
        for (var attempt = 0; attempt < 2; attempt++)
        {
            var resumeFrom = File.Exists(partPath) ? new FileInfo(partPath).Length : 0;
            using var request = new HttpRequestMessage(HttpMethod.Get, uri);
            if (resumeFrom > 0)
            {
                request.Headers.Range = new RangeHeaderValue(resumeFrom, null);
            }

            using var response = await _http
                .SendAsync(request, HttpCompletionOption.ResponseHeadersRead, cancellationToken)
                .ConfigureAwait(false);

            if (response.StatusCode == HttpStatusCode.RequestedRangeNotSatisfiable && resumeFrom > 0)
            {
                // The server rejected our resume offset: start over once.
                File.Delete(partPath);
                continue;
            }

            response.EnsureSuccessStatusCode();
            var append = resumeFrom > 0 && response.StatusCode == HttpStatusCode.PartialContent;
            var startOffset = append ? resumeFrom : 0L;
            var contentLength = response.Content.Headers.ContentLength;
            long? totalBytes = contentLength is null
                ? null
                : append ? startOffset + contentLength.Value : contentLength.Value;

            await using (var file = new FileStream(
                partPath,
                append ? FileMode.Append : FileMode.Create,
                FileAccess.Write,
                FileShare.None,
                1 << 16,
                useAsync: true))
            await using (var network = await response.Content.ReadAsStreamAsync(cancellationToken).ConfigureAwait(false))
            {
                var buffer = new byte[81920];
                var received = startOffset;
                var stopwatch = Stopwatch.StartNew();
                var lastReport = TimeSpan.Zero;
                while (true)
                {
                    var read = await network.ReadAsync(buffer, cancellationToken).ConfigureAwait(false);
                    if (read == 0)
                    {
                        break;
                    }

                    await file.WriteAsync(buffer.AsMemory(0, read), cancellationToken).ConfigureAwait(false);
                    received += read;
                    var finished = totalBytes.HasValue && received >= totalBytes.Value;
                    if (progress is not null && (finished || stopwatch.Elapsed - lastReport >= TimeSpan.FromMilliseconds(150)))
                    {
                        lastReport = stopwatch.Elapsed;
                        var speed = stopwatch.Elapsed.TotalSeconds > 0 ? received / stopwatch.Elapsed.TotalSeconds : 0;
                        progress.Report(new DownloadProgress(
                            received,
                            totalBytes,
                            totalBytes is > 0 ? Math.Clamp((double)received / totalBytes.Value, 0.0, 1.0) : null,
                            speed));
                    }
                }
            }

            File.Move(partPath, destination, overwrite: true);
            var sha256 = await Hashing.ComputeSha256Async(destination, cancellationToken).ConfigureAwait(false);
            if (expected is not null && !Hashing.DigestsEqual(sha256, expected))
            {
                File.Delete(destination);
                throw new ChecksumMismatchException(expected, sha256);
            }

            var finalInfo = new FileInfo(destination);
            progress?.Report(new DownloadProgress(finalInfo.Length, finalInfo.Length, 1.0, 0));
            return new DownloadResult(destination, finalInfo.Length, sha256);
        }

        throw new HttpRequestException("Download failed: the server rejected resume requests and the retry did not succeed.");
    }
}
