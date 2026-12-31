using System.Collections.Concurrent;
using System.Net;
using System.Net.Http.Headers;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json.Nodes;
using QuickMinecraftDownloader.Services;

namespace QuickMinecraftDownloader.Tests;

internal static partial class Program
{
    private static readonly byte[] LargeDownload = Enumerable.Range(0, 2 * 1024 * 1024 + 17)
        .Select(i => (byte)(i * 31 + i / 255)).ToArray();

    private static async Task RangeDownloadAsync()
    {
        using var work = TestWork.Create();
        foreach (int threads in new[] { 1, 3, 32, 512 })
        {
            var handler = new RangeHandler(LargeDownload);
            using var client = new HttpClient(handler);
            string target = work.Path($"range-{threads}.jar");
            long last = 0;
            bool success = await ModInstaller.DownloadAndVerifyAsync("https://cdn.test/large", target,
                Convert.ToHexString(SHA512.HashData(LargeDownload)),
                (bytes, total) =>
                {
                    Assert.True(bytes >= last, "分段进度不能乱序");
                    Assert.Equal((long?)LargeDownload.Length, total);
                    last = bytes;
                }, expectedSize: LargeDownload.Length, httpClient: client,
                requestHeaders: new Dictionary<string, string> { ["x-api-key"] = "range-secret" },
                downloadSettings: new DownloadSettings { ThreadsPerFile = threads });
            Assert.True(success);
            Assert.True(LargeDownload.SequenceEqual(await File.ReadAllBytesAsync(target)), "合并后的字节必须精确匹配");
            Assert.True(handler.Keys.All(key => key == "range-secret"), "探测与分段请求必须保留认证头");
            int segments = threads == 1 ? 1 : Math.Min(threads, LargeDownload.Length / (256 * 1024));
            Assert.Equal(segments, handler.MaxActive, "必须同时传输实际可用数量的分段");
            Assert.Equal(threads == 1 ? 0 : segments + 1, handler.Ranges.Count);
        }
    }

    private static async Task RangeFallbackAsync()
    {
        using var work = TestWork.Create();
        foreach (string mode in new[] { "ignored", "malformed", "truncated", "rejected", "changed" })
        {
            var handler = new RangeHandler(LargeDownload, mode);
            using var client = new HttpClient(handler);
            string target = work.Path(mode + ".jar");
            Assert.True(await ModInstaller.DownloadAndVerifyAsync("https://cdn.test/fallback", target,
                Convert.ToHexString(SHA1.HashData(LargeDownload)), expectedSize: LargeDownload.Length,
                httpClient: client, downloadSettings: new DownloadSettings { ThreadsPerFile = 4 }));
            Assert.True(LargeDownload.SequenceEqual(await File.ReadAllBytesAsync(target)), mode);
            Assert.Equal(1, handler.FullRequests, "回退只应执行一次完整下载");
            Assert.Equal(0, handler.Active, "返回前必须释放所有分段响应");
        }
        var unversioned = new RangeHandler(LargeDownload, "no-validator");
        using (var client = new HttpClient(unversioned))
        {
            Assert.True(await ModInstaller.DownloadAndVerifyAsync("https://cdn.test/unversioned", work.Path("unversioned.jar"),
                httpClient: client, downloadSettings: new DownloadSettings { ThreadsPerFile = 4 }));
            Assert.Equal(1, unversioned.FullRequests);
            Assert.Equal(1, unversioned.Ranges.Count, "无哈希且无资源版本标识时只能探测后回退完整下载");
        }
        Assert.False(Directory.EnumerateFiles(work.Root, "*.download").Any());
    }

    private static async Task CancelRangeDownloadAsync()
    {
        using var work = TestWork.Create();
        var handler = new RangeHandler(LargeDownload, "cancel");
        using var client = new HttpClient(handler);
        using var cancellation = new CancellationTokenSource();
        string target = work.Path("preserve.jar");
        await File.WriteAllTextAsync(target, "old-target");
        Task task = ModInstaller.DownloadAndVerifyAsync("https://cdn.test/cancel", target,
            httpClient: client, cancellationToken: cancellation.Token,
            downloadSettings: new DownloadSettings { ThreadsPerFile = 3 });
        try
        {
            await handler.Started.Task.WaitAsync(TimeSpan.FromSeconds(5));
            cancellation.Cancel();
            await Assert.ThrowsAsync<OperationCanceledException>(() => task, "取消必须传播");
        }
        finally
        {
            cancellation.Cancel();
            try { await task; } catch (OperationCanceledException) { }
        }
        Assert.Equal("old-target", await File.ReadAllTextAsync(target));
        Assert.Equal(0, handler.Active);
        Assert.Equal(0, handler.FullRequests, "取消后不能回退或重试");
        Assert.False(Directory.EnumerateFiles(work.Root, "*.download").Any());
    }

    private static async Task ParallelPackDownloadsAsync()
    {
        using var work = TestWork.Create();
        byte[] bytes = Encoding.UTF8.GetBytes("parallel-small-mod");
        foreach (bool curseforge in new[] { false, true })
        foreach (int concurrency in new[] { 1, 3 })
        {
            string mcDir = work.Path($"mc-{curseforge}-{concurrency}");
            string pack = work.Path($"parallel-{curseforge}-{concurrency}" + (curseforge ? ".zip" : ".mrpack"));
            if (curseforge)
                await CreateCurseForgePackAsync(pack, "Parallel", "1", "1.20.1", "",
                    Enumerable.Range(1, 6).Select(i => (123L, (long)i, true)));
            else
                await CreatePackAsync(pack, "Parallel", "1", "1.20.1", "", "",
                    Enumerable.Range(1, 6).Select(i => PackFile.For($"mods/{i}.jar", bytes, $"https://cdn.test/{i}")));
            var handler = new ParallelPackHandler(bytes);
            using var http = new HttpClient(handler);
            var percentages = new List<int>();
            var reports = new List<DownloadProgressInfo>();
            int inside = 0;
            ModpackInstallResult result = await ModpackInstaller.InstallAsync(pack, mcDir,
                (percent, _) =>
                {
                    Assert.Equal(1, Interlocked.Increment(ref inside), "并发进度回调必须串行");
                    try { percentages.Add(percent); }
                    finally { Interlocked.Decrement(ref inside); }
                }, (mc, loader, version, _) =>
                {
                    WriteInstalled(mcDir, mc, loader, version);
                    return Task.CompletedTask;
                }, p => reports.Add(p), http, curseforge ? "pack-key" : null,
                downloadSettings: new DownloadSettings { ThreadsPerFile = 1, ConcurrentFiles = concurrency });
            Assert.Equal(6, result.FileCount);
            Assert.Equal(concurrency, handler.MaxActive, "整合包必须按设置并发传输文件");
            Assert.Equal(0, handler.Active);
            Assert.True(percentages.Zip(percentages.Skip(1)).All(pair => pair.First <= pair.Second), "总体进度不能后退");
            Assert.True(reports.Any(p => p.IsAggregate && p.ActiveFiles == concurrency), "应报告实际并行数");
            Assert.Equal(6, reports.Last().CompletedFiles);
            Assert.True(reports.Last().IsComplete);
            foreach (int i in Enumerable.Range(1, 6))
                Assert.True(bytes.SequenceEqual(await File.ReadAllBytesAsync(Path.Combine(result.GameDirectory, "mods", i + ".jar"))));
        }
    }

    private static async Task ParallelPackFailureAsync()
    {
        using var work = TestWork.Create();
        foreach (bool curseforge in new[] { false, true })
        {
            byte[] bytes = Encoding.UTF8.GetBytes("pack-failure-test");
            string pack = work.Path("failure-" + curseforge + (curseforge ? ".zip" : ".mrpack"));
            if (curseforge)
                await CreateCurseForgePackAsync(pack, "Failure", "1", "1.20.1", "",
                    Enumerable.Range(1, 6).Select(i => (123L, (long)i, true)));
            else
                await CreatePackAsync(pack, "Failure", "1", "1.20.1", "", "",
                    Enumerable.Range(1, 6).Select(i => PackFile.For($"mods/{i}.jar", bytes, $"https://cdn.test/{i}")));
            var handler = new ParallelPackHandler(bytes, fail: true);
            using var http = new HttpClient(handler);
            using var cancellation = new CancellationTokenSource(TimeSpan.FromSeconds(10));
            string mcDir = work.Path("failure-mc-" + curseforge);
            await Assert.ThrowsAsync<IOException>(() => ModpackInstaller.InstallAsync(pack, mcDir, (_, _) => { },
                (mc, loader, version, _) =>
                {
                    WriteInstalled(mcDir, mc, loader, version);
                    return Task.CompletedTask;
                }, httpClient: http, curseForgeApiKey: "key", cancellationToken: cancellation.Token,
                downloadSettings: new DownloadSettings { ThreadsPerFile = 1, ConcurrentFiles = 3 }), "失败应传播原始错误");
            Assert.Equal(0, handler.Active, "清理暂存目录前应停止所有下载");
            Assert.False(File.Exists(Path.Combine(mcDir, "launcher_profiles.json")), "下载失败不能发布实例");
            Assert.False(Directory.EnumerateFiles(mcDir, "*.download", SearchOption.AllDirectories).Any());
        }
    }

    private static async Task CancelParallelPackAsync()
    {
        using var work = TestWork.Create();
        foreach (bool curseforge in new[] { false, true })
        {
            byte[] bytes = Encoding.UTF8.GetBytes("cancel-pack");
            string pack = work.Path("cancel-" + curseforge + (curseforge ? ".zip" : ".mrpack"));
            if (curseforge)
                await CreateCurseForgePackAsync(pack, "Cancel", "1", "1.20.1", "",
                    Enumerable.Range(1, 6).Select(i => (123L, (long)i, true)));
            else
                await CreatePackAsync(pack, "Cancel", "1", "1.20.1", "", "",
                    Enumerable.Range(1, 6).Select(i => PackFile.For($"mods/{i}.jar", bytes, $"https://cdn.test/{i}")));
            var handler = new ParallelPackHandler(bytes, block: true);
            using var http = new HttpClient(handler);
            using var cancellation = new CancellationTokenSource();
            string mcDir = work.Path("cancel-mc-" + curseforge);
            Task task = ModpackInstaller.InstallAsync(pack, mcDir, (_, _) => { }, (mc, loader, version, _) =>
            {
                WriteInstalled(mcDir, mc, loader, version);
                return Task.CompletedTask;
            }, httpClient: http, curseForgeApiKey: "key", cancellationToken: cancellation.Token,
                downloadSettings: new DownloadSettings { ThreadsPerFile = 1, ConcurrentFiles = 3 });
            try
            {
                await handler.Started.Task.WaitAsync(TimeSpan.FromSeconds(5));
                cancellation.Cancel();
                await Assert.ThrowsAsync<OperationCanceledException>(() => task, "取消不能被CDN重试吞掉");
            }
            finally
            {
                cancellation.Cancel();
                try { await task; } catch (OperationCanceledException) { }
            }
            Assert.Equal(0, handler.Active);
            Assert.False(File.Exists(Path.Combine(mcDir, "launcher_profiles.json")));
        }
    }

    private static async Task ParallelCurseForgeConflictAsync()
    {
        using var work = TestWork.Create();
        string pack = work.Path("conflict.zip"), mcDir = work.Path("mc");
        await CreateCurseForgePackAsync(pack, "Conflict", "1", "1.20.1", "",
            Enumerable.Range(1, 4).Select(i => (123L, (long)i, true)));
        var handler = new ParallelPackHandler(Encoding.UTF8.GetBytes("conflict"), duplicateNames: true);
        using var http = new HttpClient(handler);
        await Assert.ThrowsAsync<InvalidDataException>(() => ModpackInstaller.InstallAsync(pack, mcDir, (_, _) => { },
            (mc, loader, version, _) =>
            {
                WriteInstalled(mcDir, mc, loader, version);
                return Task.CompletedTask;
            }, httpClient: http, curseForgeApiKey: "key",
            downloadSettings: new DownloadSettings { ThreadsPerFile = 1, ConcurrentFiles = 3 }), "并发下载不能覆盖同名目标");
        Assert.Equal(0, handler.Active);
        Assert.False(File.Exists(Path.Combine(mcDir, "launcher_profiles.json")));
    }

    private static async Task DownloadSettingsPersistenceAsync()
    {
        using var work = TestWork.Create();
        string path = work.Path("settings", "download-settings.json");
        Assert.Equal(new DownloadSettings(), DownloadSettingsStore.Load(path));
        Assert.False(Directory.Exists(Path.GetDirectoryName(path)), "首次读取不能创建配置");
        var expected = new DownloadSettings { ThreadsPerFile = 32, ConcurrentFiles = 512 };
        DownloadSettingsStore.Save(expected, path);
        Assert.Equal(expected, DownloadSettingsStore.Load(path));
        DownloadSettingsStore.Save(new DownloadSettings { ThreadsPerFile = -1, ConcurrentFiles = 999 }, path);
        var actual = DownloadSettingsStore.Load(path);
        Assert.Equal(1, actual.ThreadsPerFile);
        Assert.Equal(512, actual.ConcurrentFiles);
        await File.WriteAllTextAsync(path, "{broken");
        Assert.Equal(new DownloadSettings(), DownloadSettingsStore.Load(path));
        Assert.Equal("{broken", await File.ReadAllTextAsync(path), "损坏配置不能在读取时被覆盖");
        Assert.False(Directory.EnumerateFiles(Path.GetDirectoryName(path)!, "*.tmp").Any());
    }

    private abstract class TrackingHandler : HttpMessageHandler
    {
        private int active, maximum;
        public int Active => Volatile.Read(ref active);
        public int MaxActive => Volatile.Read(ref maximum);
        protected void Enter()
        {
            int now = Interlocked.Increment(ref active);
            int old;
            do { old = maximum; if (old >= now) break; }
            while (Interlocked.CompareExchange(ref maximum, now, old) != old);
        }
        protected void Exit() => Interlocked.Decrement(ref active);
        protected HttpContent Track(byte[] bytes, int delay = 35) => new StreamContent(new SlowReadStream(bytes, delay, Exit));
    }

    private sealed class RangeHandler(byte[] bytes, string mode = "normal") : TrackingHandler
    {
        public ConcurrentBag<(long Start, long End)> Ranges { get; } = new();
        public ConcurrentBag<string?> Keys { get; } = new();
        public TaskCompletionSource Started { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public int FullRequests;
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Keys.Add(request.Headers.TryGetValues("x-api-key", out var values) ? values.Single() : null);
            var range = request.Headers.Range?.Ranges.Single();
            if (range is null || mode == "ignored")
            {
                Interlocked.Increment(ref FullRequests);
                Enter();
                return Task.FromResult(Response(HttpStatusCode.OK, Track(bytes), bytes.Length));
            }
            long start = range.From!.Value, end = range.To!.Value;
            Ranges.Add((start, end));
            if (mode == "rejected") return Task.FromResult(new HttpResponseMessage(HttpStatusCode.RequestedRangeNotSatisfiable));
            bool probe = start == 0 && end == 0;
            byte[] part = bytes[(int)start..((int)end + 1)];
            HttpContent content;
            if (probe) content = new ByteArrayContent(part);
            else
            {
                if (mode == "truncated") part = part[..^1];
                Enter();
                content = Track(part, mode == "cancel" ? Timeout.Infinite : 35);
                Started.TrySetResult();
            }
            var response = Response(HttpStatusCode.PartialContent, content, end - start + 1);
            response.Content.Headers.ContentRange = new ContentRangeHeaderValue(
                mode == "malformed" && !probe ? start + 1 : start, end, bytes.Length);
            if (mode != "no-validator")
                response.Headers.ETag = new EntityTagHeaderValue(mode == "changed" && !probe ? "\"changed\"" : "\"stable\"");
            if (!probe && mode != "no-validator") Assert.True(request.Headers.IfRange is not null, "分段应固定资源版本");
            return Task.FromResult(response);
        }
    }

    private sealed class ParallelPackHandler(byte[] bytes, bool fail = false, bool block = false, bool duplicateNames = false) : TrackingHandler
    {
        public TaskCompletionSource Started { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            if (request.RequestUri!.Host == "api.curseforge.com")
            {
                string id = request.RequestUri.Segments.Last();
                string name = duplicateNames ? "same.jar" : id + ".jar";
                return JsonResponse(new JsonObject { ["data"] = CurseForgeFileMetadata(name, bytes,
                    $"https://edge.forgecdn.net/files/0/{id}/{name}") }.ToJsonString());
            }
            if (fail && (request.RequestUri.AbsolutePath == "/1" || request.RequestUri.AbsolutePath.EndsWith("/1.jar")))
            {
                // Let sibling workers begin so failure exercises cancellation of active streams.
                await Task.Delay(100, cancellationToken);
                return new HttpResponseMessage(HttpStatusCode.NotFound);
            }
            Enter();
            Started.TrySetResult();
            return Response(HttpStatusCode.OK, Track(bytes, fail || block ? Timeout.Infinite : 60), bytes.Length);
        }
    }

    private static HttpResponseMessage Response(HttpStatusCode status, HttpContent content, long length)
    {
        content.Headers.ContentLength = length;
        return new HttpResponseMessage(status) { Content = content };
    }

    private sealed class SlowReadStream(byte[] bytes, int delay, Action dispose) : MemoryStream(bytes, writable: false)
    {
        private bool disposed;
        public override bool CanSeek => false;
        public override async ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default)
        {
            await Task.Delay(delay, cancellationToken);
            return await base.ReadAsync(buffer[..Math.Min(buffer.Length, 128 * 1024)], cancellationToken);
        }
        protected override void Dispose(bool disposing)
        {
            if (!disposed) { disposed = true; dispose(); }
            base.Dispose(disposing);
        }
    }
}
