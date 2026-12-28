using System.IO;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Security.Cryptography;

namespace GestureClip.Infrastructure.Updates;

internal sealed class GitHubUpdateDownloader
{
    private const int CopyBufferSize = 131_072;
    private const int ErrorSnippetLength = 200;

    private readonly Func<bool, TimeSpan, HttpClient> _createClient;
    private readonly Action<UpdateHttpRoute> _rememberSuccess;
    private readonly SemaphoreSlim _downloadGate = new(1, 1);

    internal static GitHubUpdateDownloader Default { get; } = new(
        UpdateHttpClientFactory.CreateClient,
        GitHubUpdateTransport.RememberSuccess);

    internal GitHubUpdateDownloader(
        Func<bool, TimeSpan, HttpClient> createClient,
        Action<UpdateHttpRoute> rememberSuccess)
    {
        _createClient = createClient;
        _rememberSuccess = rememberSuccess;
    }

    internal async Task DownloadAsync(
        UpdateDownloadRequest request,
        CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(request.DestinationPath);
        ArgumentException.ThrowIfNullOrWhiteSpace(request.ExpectedSha256);

        await _downloadGate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            await DownloadUnderLockAsync(request, cancellationToken).ConfigureAwait(false);
        }
        finally
        {
            _downloadGate.Release();
        }
    }

    private async Task DownloadUnderLockAsync(
        UpdateDownloadRequest request,
        CancellationToken cancellationToken)
    {
        EnsureDestinationDirectory(request.DestinationPath);
        if (await HasValidCachedFileAsync(
                request.DestinationPath,
                request.ExpectedSha256,
                cancellationToken).ConfigureAwait(false))
        {
            return;
        }

        var errors = new List<Exception>();
        var partialPath = request.DestinationPath + ".part";
        foreach (var route in request.Routes)
        {
            cancellationToken.ThrowIfCancellationRequested();
            try
            {
                await DownloadRouteAsync(route, request, partialPath, cancellationToken)
                    .ConfigureAwait(false);
                return;
            }
            catch (Exception ex) when (IsRouteFailure(ex))
            {
                if (cancellationToken.IsCancellationRequested)
                {
                    throw;
                }

                errors.Add(new InvalidOperationException(
                    $"{route.Label} 失败：{Summarize(ex)}",
                    ex));
            }
        }

        throw new AggregateException(
            "已尝试系统代理、直连与镜像加速，仍无法下载完整且校验通过的更新包。",
            errors);
    }

    private async Task DownloadRouteAsync(
        UpdateHttpRoute route,
        UpdateDownloadRequest request,
        string partialPath,
        CancellationToken cancellationToken)
    {
        await DownloadToPartialAsync(
            route,
            partialPath,
            request.ExpectedSha256,
            cancellationToken).ConfigureAwait(false);

        if (!await HashMatchesAsync(
                partialPath,
                request.ExpectedSha256,
                cancellationToken).ConfigureAwait(false))
        {
            TryDelete(partialPath);
            throw new InvalidDataException(
                "下载的更新包未通过 SHA-256 校验，文件已删除，未启动安装程序。");
        }

        File.Move(partialPath, request.DestinationPath, overwrite: true);
        _rememberSuccess(route);
    }

    private async Task DownloadToPartialAsync(
        UpdateHttpRoute route,
        string partialPath,
        string expectedSha256,
        CancellationToken cancellationToken)
    {
        var offset = GetFileLength(partialPath);
        using var client = _createClient(route.UseProxy, route.Timeout);
        using var message = new HttpRequestMessage(HttpMethod.Get, route.Url);
        if (offset > 0)
        {
            message.Headers.Range = new RangeHeaderValue(offset, null);
        }

        using var response = await client
            .SendAsync(message, HttpCompletionOption.ResponseHeadersRead, cancellationToken)
            .ConfigureAwait(false);
        if (response.StatusCode == HttpStatusCode.RequestedRangeNotSatisfiable)
        {
            await HandleUnsatisfiedRangeAsync(
                partialPath,
                offset,
                expectedSha256,
                route,
                cancellationToken).ConfigureAwait(false);
            return;
        }

        if (!response.IsSuccessStatusCode)
        {
            throw await CreateResponseExceptionAsync(response, route, cancellationToken)
                .ConfigureAwait(false);
        }

        var append = CanAppend(response, offset);
        if (!append && response.StatusCode == HttpStatusCode.PartialContent)
        {
            TryDelete(partialPath);
            throw new HttpRequestException("镜像返回了不匹配的续传范围。");
        }

        await using var source = await response.Content
            .ReadAsStreamAsync(cancellationToken)
            .ConfigureAwait(false);
        await using var destination = new FileStream(
            partialPath,
            append ? FileMode.Append : FileMode.Create,
            FileAccess.Write,
            FileShare.None,
            CopyBufferSize,
            useAsync: true);
        await source.CopyToAsync(destination, CopyBufferSize, cancellationToken)
            .ConfigureAwait(false);
    }

    private async Task HandleUnsatisfiedRangeAsync(
        string partialPath,
        long offset,
        string expectedSha256,
        UpdateHttpRoute route,
        CancellationToken cancellationToken)
    {
        if (offset > 0 &&
            await HashMatchesAsync(partialPath, expectedSha256, cancellationToken).ConfigureAwait(false))
        {
            return;
        }

        TryDelete(partialPath);
        throw new HttpRequestException($"路径 {route.Label} 拒绝当前续传范围。");
    }

    private async Task<bool> HasValidCachedFileAsync(
        string destinationPath,
        string expectedSha256,
        CancellationToken cancellationToken)
    {
        if (!File.Exists(destinationPath))
        {
            return false;
        }

        if (await HashMatchesAsync(destinationPath, expectedSha256, cancellationToken).ConfigureAwait(false))
        {
            return true;
        }

        File.Delete(destinationPath);
        return false;
    }

    private static async Task<bool> HashMatchesAsync(
        string path,
        string expectedSha256,
        CancellationToken cancellationToken)
    {
        await using var stream = new FileStream(
            path,
            FileMode.Open,
            FileAccess.Read,
            FileShare.Read,
            CopyBufferSize,
            useAsync: true);
        var hash = await SHA256.HashDataAsync(stream, cancellationToken).ConfigureAwait(false);
        return Convert.ToHexString(hash).Equals(expectedSha256, StringComparison.OrdinalIgnoreCase);
    }

    private static async Task<HttpRequestException> CreateResponseExceptionAsync(
        HttpResponseMessage response,
        UpdateHttpRoute route,
        CancellationToken cancellationToken)
    {
        var body = await response.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false);
        var detail = string.IsNullOrWhiteSpace(body)
            ? response.ReasonPhrase
            : body.Length > ErrorSnippetLength ? body[..ErrorSnippetLength] : body;
        return new HttpRequestException(
            $"路径 {route.Label} 返回 {(int)response.StatusCode}：{detail}");
    }

    private static bool CanAppend(HttpResponseMessage response, long offset) =>
        offset > 0 &&
        response.StatusCode == HttpStatusCode.PartialContent &&
        response.Content.Headers.ContentRange?.From == offset;

    private static bool IsRouteFailure(Exception exception) =>
        exception is HttpRequestException or TaskCanceledException or IOException or
            InvalidDataException or InvalidOperationException;

    private static long GetFileLength(string path) =>
        File.Exists(path) ? new FileInfo(path).Length : 0;

    private static void EnsureDestinationDirectory(string destinationPath)
    {
        var directory = Path.GetDirectoryName(destinationPath);
        if (!string.IsNullOrWhiteSpace(directory))
        {
            Directory.CreateDirectory(directory);
        }
    }

    private static string Summarize(Exception exception)
    {
        var message = exception.Message;
        return string.IsNullOrWhiteSpace(message)
            ? exception.GetType().Name
            : message.Trim();
    }

    private static void TryDelete(string path)
    {
        try
        {
            File.Delete(path);
        }
        catch (IOException)
        {
            // The next route reports its own error; the caller still sees the original failure.
        }
        catch (UnauthorizedAccessException)
        {
            // Keep the original update failure visible when cleanup is denied.
        }
    }
}

internal sealed record UpdateDownloadRequest(
    string DestinationPath,
    string ExpectedSha256,
    IReadOnlyList<UpdateHttpRoute> Routes);
