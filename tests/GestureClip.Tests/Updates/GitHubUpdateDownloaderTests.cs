using System.Net;
using System.Net.Http.Headers;
using System.Security.Cryptography;
using System.Text;
using GestureClip.Infrastructure.Updates;
using Xunit;

namespace GestureClip.Tests.Updates;

public sealed class GitHubUpdateDownloaderTests : IDisposable
{
    private const int PrefixLength = 7;
    private readonly string _tempDirectory =
        Path.Combine(Path.GetTempPath(), "GestureClip.UpdateTests", Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        if (Directory.Exists(_tempDirectory))
        {
            Directory.Delete(_tempDirectory, recursive: true);
        }
    }

    [Fact]
    public async Task Download_verifies_package_and_reuses_cached_file()
    {
        var payload = Encoding.UTF8.GetBytes("verified update payload");
        var handler = new StubHandler((_, _) => Task.FromResult(Response(payload)));
        var downloader = CreateDownloader(handler);
        var destination = DestinationPath();

        await downloader.DownloadAsync(Request(destination, payload), CancellationToken.None);
        await downloader.DownloadAsync(Request(destination, payload), CancellationToken.None);

        Assert.Equal(1, handler.CallCount);
        Assert.Equal(payload, await File.ReadAllBytesAsync(destination));
    }

    [Fact]
    public async Task Download_resumes_existing_partial_file_with_range_request()
    {
        var payload = Encoding.UTF8.GetBytes("prefix-and-the-rest-of-update");
        var partialPath = DestinationPath() + ".part";
        Directory.CreateDirectory(Path.GetDirectoryName(partialPath)!);
        await File.WriteAllBytesAsync(partialPath, payload[..PrefixLength]);
        string? range = null;
        var handler = new StubHandler((request, _) =>
        {
            range = request.Headers.Range?.ToString();
            return Task.FromResult(RangeResponse(payload));
        });
        var downloader = CreateDownloader(handler);
        var destination = partialPath[..^".part".Length];

        await downloader.DownloadAsync(Request(destination, payload), CancellationToken.None);

        Assert.Equal($"bytes={PrefixLength}-", range);
        Assert.False(File.Exists(partialPath));
        Assert.Equal(payload, await File.ReadAllBytesAsync(destination));
    }

    [Fact]
    public async Task Download_accepts_completed_partial_file_when_server_returns_416()
    {
        var payload = Encoding.UTF8.GetBytes("already-complete-update-package");
        var destination = DestinationPath();
        var partialPath = destination + ".part";
        Directory.CreateDirectory(Path.GetDirectoryName(partialPath)!);
        await File.WriteAllBytesAsync(partialPath, payload);
        var handler = new StubHandler((_, _) =>
            Task.FromResult(new HttpResponseMessage(HttpStatusCode.RequestedRangeNotSatisfiable)));
        var downloader = CreateDownloader(handler);

        await downloader.DownloadAsync(Request(destination, payload), CancellationToken.None);

        Assert.False(File.Exists(partialPath));
        Assert.Equal(payload, await File.ReadAllBytesAsync(destination));
    }

    [Fact]
    public async Task Download_rejects_hash_mismatch_and_removes_download_artifacts()
    {
        var payload = Encoding.UTF8.GetBytes("unexpected package contents");
        var handler = new StubHandler((_, _) => Task.FromResult(Response(payload)));
        var downloader = CreateDownloader(handler);
        var destination = DestinationPath();
        var wrongHash = new string('0', 64);

        var exception = await Assert.ThrowsAsync<AggregateException>(() =>
            downloader.DownloadAsync(
                new UpdateDownloadRequest(destination, wrongHash, Routes()),
                CancellationToken.None));

        Assert.Contains(exception.Flatten().InnerExceptions, inner =>
            inner.InnerException is InvalidDataException ||
            inner is InvalidDataException);
        Assert.False(File.Exists(destination));
        Assert.False(File.Exists(destination + ".part"));
    }

    [Fact]
    public async Task Concurrent_downloads_share_one_serialized_transfer()
    {
        var payload = Encoding.UTF8.GetBytes("single transfer payload");
        var firstStarted = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var releaseResponse = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var handler = new StubHandler(async (_, _) =>
        {
            firstStarted.TrySetResult();
            await releaseResponse.Task;
            return Response(payload);
        });
        var downloader = CreateDownloader(handler);
        var destination = DestinationPath();
        var request = Request(destination, payload);

        var first = downloader.DownloadAsync(request, CancellationToken.None);
        await firstStarted.Task;
        var second = downloader.DownloadAsync(request, CancellationToken.None);
        await Task.Delay(50);
        Assert.Equal(1, handler.CallCount);

        releaseResponse.SetResult();
        await Task.WhenAll(first, second);

        Assert.Equal(1, handler.CallCount);
        Assert.Equal(payload, await File.ReadAllBytesAsync(destination));
    }

    private static UpdateDownloadRequest Request(string destination, byte[] payload) =>
        new(destination, Hash(payload), Routes());

    private static IReadOnlyList<UpdateHttpRoute> Routes() =>
        [new("测试线路", "https://updates.example/package.zip", UseProxy: true, TimeSpan.FromSeconds(5))];

    private static GitHubUpdateDownloader CreateDownloader(StubHandler handler) =>
        new(
            (_, timeout) => new HttpClient(handler, disposeHandler: false) { Timeout = timeout },
            _ => { });

    private string DestinationPath() => Path.Combine(_tempDirectory, Guid.NewGuid().ToString("N"), "package.zip");

    private static string Hash(byte[] payload) =>
        Convert.ToHexString(SHA256.HashData(payload));

    private static HttpResponseMessage Response(byte[] payload) =>
        new(HttpStatusCode.OK) { Content = new ByteArrayContent(payload) };

    private static HttpResponseMessage RangeResponse(byte[] payload)
    {
        var content = new ByteArrayContent(payload[PrefixLength..]);
        content.Headers.ContentRange = new ContentRangeHeaderValue(
            PrefixLength,
            payload.Length - 1,
            payload.Length);
        return new HttpResponseMessage(HttpStatusCode.PartialContent) { Content = content };
    }

    private sealed class StubHandler(
        Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>> responder)
        : HttpMessageHandler
    {
        private int _callCount;

        public int CallCount => Volatile.Read(ref _callCount);

        protected override Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request,
            CancellationToken cancellationToken)
        {
            Interlocked.Increment(ref _callCount);
            return responder(request, cancellationToken);
        }
    }
}
