using System.Net;
using System.Net.Http.Headers;
using System.Text;
using RadeonClean.Core.Download;
using RadeonClean.Core.Util;

namespace RadeonClean.Core.Tests;

public class HashingAndDownloadTests
{
    private const string AbcSha256 = "ba7816bf8f01cfea414140de5dae2223b00361a396177a9cb410ff61f20015ad";

    private sealed class StubHttpMessageHandler(Func<HttpRequestMessage, HttpResponseMessage> responder) : HttpMessageHandler
    {
        public int Calls { get; private set; }
        public List<HttpRequestMessage> Requests { get; } = [];

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Calls++;
            Requests.Add(request);
            return Task.FromResult(responder(request));
        }
    }

    private static HttpResponseMessage BytesResponse(byte[] bytes, HttpStatusCode status = HttpStatusCode.OK)
    {
        var content = new ByteArrayContent(bytes);
        content.Headers.ContentLength = bytes.Length;
        return new HttpResponseMessage(status) { Content = content };
    }

    [Fact]
    public async Task ComputesSha256AndNormalizesComparison()
    {
        using var temp = new TempDir();
        var path = temp.Write("abc.bin", "abc");
        var hash = await Hashing.ComputeSha256Async(path);
        Assert.Equal(AbcSha256, hash);
        Assert.True(Hashing.DigestsEqual(AbcSha256.ToUpperInvariant(), hash));
        Assert.False(Hashing.DigestsEqual("not-hex", hash));
        Assert.False(Hashing.DigestsEqual(new string('0', 64), hash));
    }

    [Fact]
    public async Task DownloadWritesFileReportsProgressAndVerifiesChecksum()
    {
        using var temp = new TempDir();
        var payload = Encoding.UTF8.GetBytes(new string('A', 250_000));
        var handler = new StubHttpMessageHandler(_ => BytesResponse(payload));
        var downloader = new DriverDownloader(new HttpClient(handler));
        var progress = new RecordingProgress<DownloadProgress>();
        var destination = temp.Combine(@"downloads\driver.exe");

        var result = await downloader.DownloadAsync(new Uri("https://example.invalid/driver.exe"), destination, null, progress);

        Assert.Equal(payload, await File.ReadAllBytesAsync(destination));
        Assert.Equal(payload.Length, result.Bytes);
        Assert.Equal(await Hashing.ComputeSha256Async(destination), result.Sha256);
        Assert.False(File.Exists(destination + ".part"));
        Assert.Equal(1, handler.Calls);
        Assert.NotEmpty(progress.Values);
        Assert.Equal(1.0, progress.Values[^1].Fraction);
    }

    [Fact]
    public async Task DownloadThrowsAndDeletesFileOnChecksumMismatch()
    {
        using var temp = new TempDir();
        var handler = new StubHttpMessageHandler(_ => BytesResponse([1, 2, 3]));
        var downloader = new DriverDownloader(new HttpClient(handler));
        var destination = temp.Combine("driver.exe");

        var ex = await Assert.ThrowsAsync<ChecksumMismatchException>(() =>
            downloader.DownloadAsync(new Uri("https://example.invalid/driver.exe"), destination, new string('0', 64)));

        Assert.Equal(new string('0', 64), ex.Expected);
        Assert.False(File.Exists(destination));
        Assert.False(File.Exists(destination + ".part"));
    }

    [Fact]
    public async Task DownloadResumesExistingPartFileWithRangeRequest()
    {
        using var temp = new TempDir();
        var payload = Encoding.UTF8.GetBytes("0123456789");
        var destination = temp.Combine("driver.exe");
        await File.WriteAllBytesAsync(destination + ".part", payload[..4]);
        var handler = new StubHttpMessageHandler(request =>
        {
            Assert.Equal(new RangeHeaderValue(4, null), request.Headers.Range);
            return BytesResponse(payload[4..], HttpStatusCode.PartialContent);
        });
        var downloader = new DriverDownloader(new HttpClient(handler));

        var result = await downloader.DownloadAsync(new Uri("https://example.invalid/driver.exe"), destination);

        Assert.Equal(payload, await File.ReadAllBytesAsync(destination));
        Assert.Equal(payload.Length, result.Bytes);
        Assert.Equal(1, handler.Calls);
    }

    [Fact]
    public async Task ExistingFileWithMatchingChecksumSkipsNetwork()
    {
        using var temp = new TempDir();
        var destination = temp.Write("driver.exe", "abc");
        var handler = new StubHttpMessageHandler(_ => throw new InvalidOperationException("network must not be used"));
        var downloader = new DriverDownloader(new HttpClient(handler));

        var result = await downloader.DownloadAsync(new Uri("https://example.invalid/driver.exe"), destination, AbcSha256);

        Assert.Equal(AbcSha256, result.Sha256);
        Assert.Equal(0, handler.Calls);
    }
}
