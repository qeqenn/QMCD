using System.Net;
using System.Net.Http.Headers;
using Microsoft.Win32.SafeHandles;

namespace QuickMinecraftDownloader.Services;

/// <summary>Transfers one file, using bounded HTTP byte ranges when the server supports them.</summary>
internal static class HttpFileDownloader
{
    private const int BufferSize = 81920;
    internal const long MinimumSegmentSize = 256 * 1024;

    private sealed class RangeNotSupportedException(string message) : IOException(message);

    internal static async Task<bool> DownloadAsync(
        HttpClient client, Uri uri, string tempPath, int threads, long? expectedSize,
        Action<long, long?>? progress, IReadOnlyDictionary<string, string>? headers,
        CancellationToken cancellationToken, bool hasContentHash)
    {
        // Known small files avoid an extra probe; a server ignoring Range can supply its full body directly.
        bool probeRanges = threads > 1 && (!expectedSize.HasValue || expectedSize >= MinimumSegmentSize * 2);
        using var request = CreateRequest(uri, headers);
        if (probeRanges) request.Headers.Range = new RangeHeaderValue(0, 0);
        using var response = await client.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, cancellationToken)
            .ConfigureAwait(false);

        if (!probeRanges || response.StatusCode == HttpStatusCode.OK)
            return await CopySingleAsync(response, tempPath, expectedSize, progress, cancellationToken).ConfigureAwait(false);

        if (response.StatusCode == HttpStatusCode.PartialContent)
        {
            var range = response.Content.Headers.ContentRange;
            long? length = range?.Length;
            if (length.HasValue && expectedSize.HasValue && length != expectedSize) return false;
            var etag = response.Headers.ETag is { IsWeak: false } tag ? tag : null;
            var modified = response.Content.Headers.LastModified;
            if (range?.Unit == "bytes" && range.From == 0 && range.To == 0 &&
                response.Content.Headers.ContentLength == 1 && length >= MinimumSegmentSize * 2 &&
                !response.Content.Headers.ContentEncoding.Any() &&
                (etag is not null || hasContentHash))
            {
                int segmentCount = (int)Math.Min(threads, length.Value / MinimumSegmentSize);
                response.Dispose();
                try
                {
                    await CopyRangesAsync(client, uri, tempPath, segmentCount, length.Value,
                        etag, modified, progress, headers, cancellationToken).ConfigureAwait(false);
                    return true;
                }
                catch (Exception ex) when (ex is IOException or HttpRequestException)
                {
                    // All segment workers have stopped before restarting the file with one connection.
                    cancellationToken.ThrowIfCancellationRequested();
                    System.Diagnostics.Debug.WriteLine($"分段下载失败，改用单连接：{ex.Message}");
                }
            }
        }
        else if (response.StatusCode is not (HttpStatusCode.BadRequest or HttpStatusCode.RequestedRangeNotSatisfiable
                     or HttpStatusCode.MethodNotAllowed or HttpStatusCode.NotImplemented))
        {
            response.EnsureSuccessStatusCode();
        }

        response.Dispose();
        progress?.Invoke(0, expectedSize);
        using var singleRequest = CreateRequest(uri, headers);
        using var singleResponse = await client.SendAsync(singleRequest, HttpCompletionOption.ResponseHeadersRead, cancellationToken)
            .ConfigureAwait(false);
        return await CopySingleAsync(singleResponse, tempPath, expectedSize, progress, cancellationToken).ConfigureAwait(false);
    }

    private static HttpRequestMessage CreateRequest(Uri uri, IReadOnlyDictionary<string, string>? headers)
    {
        var request = new HttpRequestMessage(HttpMethod.Get, uri);
        if (headers is not null)
            foreach (var (name, value) in headers)
                request.Headers.TryAddWithoutValidation(name, value);
        // Offsets refer to the original representation, never to compressed transfer bytes.
        request.Headers.AcceptEncoding.Clear();
        request.Headers.AcceptEncoding.Add(new StringWithQualityHeaderValue("identity"));
        return request;
    }

    private static async Task<bool> CopySingleAsync(HttpResponseMessage response, string tempPath,
        long? expectedSize, Action<long, long?>? progress, CancellationToken cancellationToken)
    {
        response.EnsureSuccessStatusCode();
        if (response.StatusCode != HttpStatusCode.OK)
            throw new InvalidDataException("服务器未在完整文件请求中返回完整内容。");
        long? contentLength = response.Content.Headers.ContentLength;
        if (expectedSize.HasValue && contentLength.HasValue && expectedSize != contentLength) return false;
        await using var destination = new FileStream(tempPath, FileMode.Create, FileAccess.Write, FileShare.None, BufferSize, true);
        await using var source = await response.Content.ReadAsStreamAsync(cancellationToken).ConfigureAwait(false);
        var buffer = new byte[BufferSize];
        long bytesRead = 0;
        int count;
        while ((count = await source.ReadAsync(buffer, cancellationToken).ConfigureAwait(false)) > 0)
        {
            bytesRead += count;
            if ((expectedSize.HasValue && bytesRead > expectedSize) || (contentLength.HasValue && bytesRead > contentLength))
                return false;
            await destination.WriteAsync(buffer.AsMemory(0, count), cancellationToken).ConfigureAwait(false);
            progress?.Invoke(bytesRead, expectedSize ?? contentLength);
        }
        return (!expectedSize.HasValue || bytesRead == expectedSize) &&
               (!contentLength.HasValue || bytesRead == contentLength);
    }

    private static async Task CopyRangesAsync(HttpClient client, Uri uri, string tempPath, int segmentCount,
        long length, EntityTagHeaderValue? etag, DateTimeOffset? modified, Action<long, long?>? progress,
        IReadOnlyDictionary<string, string>? headers, CancellationToken cancellationToken)
    {
        using SafeFileHandle destination = File.OpenHandle(tempPath, FileMode.Create, FileAccess.Write,
            FileShare.None, FileOptions.Asynchronous | FileOptions.RandomAccess);
        RandomAccess.SetLength(destination, length);
        long bytesRead = 0;
        var progressGate = new object();
        await Parallel.ForEachAsync(Enumerable.Range(0, segmentCount), new ParallelOptions
        {
            MaxDegreeOfParallelism = segmentCount,
            CancellationToken = cancellationToken
        }, async (index, token) =>
        {
            long partSize = length / segmentCount;
            long start = index * partSize;
            long end = index == segmentCount - 1 ? length - 1 : start + partSize - 1;
            using var request = CreateRequest(uri, headers);
            request.Headers.Range = new RangeHeaderValue(start, end);
            if (etag is not null) request.Headers.IfRange = new RangeConditionHeaderValue(etag);
            else if (modified.HasValue) request.Headers.IfRange = new RangeConditionHeaderValue(modified.Value);
            using var response = await client.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, token).ConfigureAwait(false);
            if (response.StatusCode is HttpStatusCode.OK or HttpStatusCode.RequestedRangeNotSatisfiable)
                throw new RangeNotSupportedException("服务器未接受分段请求。");
            response.EnsureSuccessStatusCode();
            var range = response.Content.Headers.ContentRange;
            if (response.StatusCode != HttpStatusCode.PartialContent || range?.Unit != "bytes" ||
                range.From != start || range.To != end || range.Length != length ||
                (response.Content.Headers.ContentLength is long contentLength && contentLength != end - start + 1) ||
                response.Content.Headers.ContentEncoding.Any() ||
                (etag is not null && response.Headers.ETag is { } returnedTag && !etag.Equals(returnedTag)) ||
                (etag is null && modified.HasValue && response.Content.Headers.LastModified is { } returnedDate && modified != returnedDate))
                throw new RangeNotSupportedException("服务器返回了不一致的分段内容。");

            await using var source = await response.Content.ReadAsStreamAsync(token).ConfigureAwait(false);
            var buffer = new byte[BufferSize];
            long offset = start;
            int count;
            while ((count = await source.ReadAsync(buffer, token).ConfigureAwait(false)) > 0)
            {
                if (count > end - offset + 1) throw new RangeNotSupportedException("下载分段超出预期长度。");
                await RandomAccess.WriteAsync(destination, buffer.AsMemory(0, count), offset, token).ConfigureAwait(false);
                offset += count;
                // Serialize reports so consumers see ordered cumulative bytes, even with concurrent writes.
                lock (progressGate)
                {
                    bytesRead += count;
                    progress?.Invoke(bytesRead, length);
                }
            }
            if (offset != end + 1) throw new RangeNotSupportedException("下载分段不完整。");
        }).ConfigureAwait(false);
    }
}
