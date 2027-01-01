using System.IO.Compression;
using System.Net;
using System.Net.Http;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json.Nodes;
using QuickMinecraftDownloader.Services;

namespace QuickMinecraftDownloader.Tests;

internal static partial class Program
{
    private static async Task ForgeMetadataAndSourcesAsync()
    {
        Assert.Equal("https://maven.minecraftforge.net/net/minecraftforge/forge/1.20.1-47.2.0/forge-1.20.1-47.2.0-installer.jar",
            ForgeDownloads.GetInstallerUrl("1.20.1", "47.2.0"));
        Assert.Equal(ForgeDownloads.GetInstallerUrl("1.7.10", "10.13.4.1614-1.7.10"),
            ForgeDownloads.GetInstallerUrl("1.7.10", "1.7.10-10.13.4.1614-1.7.10"));
        string[] forgeUrls = ForgeDownloads.GetUrls("https://maven.minecraftforge.net/cpw/mods/test/1/test-1.jar");
        Assert.True(forgeUrls.SequenceEqual(new[]
        {
            "https://bmclapi2.bangbang93.com/maven/cpw/mods/test/1/test-1.jar",
            "https://maven.minecraftforge.net/cpw/mods/test/1/test-1.jar",
            "https://files.minecraftforge.net/maven/cpw/mods/test/1/test-1.jar"
        }));
        Assert.True(forgeUrls.SequenceEqual(ForgeDownloads.GetUrls("http://files.minecraftforge.net/maven/cpw/mods/test/1/test-1.jar")));
        Assert.True(ForgeDownloads.GetUrls("https://libraries.minecraft.net/org/test.jar").SequenceEqual(new[]
        { "https://bmclapi2.bangbang93.com/libraries/org/test.jar", "https://libraries.minecraft.net/org/test.jar" }));
        foreach (string unrelated in new[]
        {
            "https://maven.minecraftforge.net.evil.test/x.jar",
            "https://maven.minecraftforge.net:444/x.jar",
            "https://files.minecraftforge.net/x.jar",
            "https://example.test/maven/x.jar"
        }) Assert.True(ForgeDownloads.GetUrls(unrelated).SequenceEqual(new[] { unrelated }));

        foreach (string failure in new[] { "none", "http", "timeout", "html", "xml", "stale", "last-source" })
        {
            var requests = new List<string>();
            var handler = new FakeHttpMessageHandler();
            handler.SetFallback(request =>
            {
                requests.Add(request.RequestUri!.AbsoluteUri);
                string xml = "<metadata><versioning><versions><version>1.20.1-47.2.0</version>" +
                    "<version>1.20.1-47.10.0</version><version>1.20.10-99.0.0</version>" +
                    "<version>1.20.1-47.2.0</version></versions></versioning></metadata>";
                if (failure == "last-source" && request.RequestUri.Host != "files.minecraftforge.net")
                    return new(HttpStatusCode.ServiceUnavailable);
                if (request.RequestUri.Host == "bmclapi2.bangbang93.com")
                {
                    if (failure == "http") return new(HttpStatusCode.NotFound);
                    if (failure == "timeout") throw new TaskCanceledException("metadata timeout");
                    if (failure == "html") xml = "<html>error</html>";
                    if (failure == "xml") xml = "<metadata><truncated";
                    if (failure == "stale") xml = "<metadata><versioning><versions><version>1.12.2-14.23.5.2860</version></versions></versioning></metadata>";
                }
                return new(HttpStatusCode.OK) { Content = new StringContent(xml) };
            });
            using var http = new HttpClient(handler);
            Assert.True((await ForgeDownloads.GetVersionsAsync("1.20.1", http)).SequenceEqual(new[] { "1.20.1-47.10.0", "1.20.1-47.2.0" }));
            Assert.Equal(failure == "none" ? 1 : failure == "last-source" ? 3 : 2, requests.Count);
            Assert.True(requests[0].StartsWith("https://bmclapi2.bangbang93.com/"));
        }
    }

    private static async Task ForgeDownloadFallbackAsync()
    {
        using var work = TestWork.Create();
        string url = ForgeDownloads.GetInstallerUrl("1.20.1", "47.2.0");
        byte[] installer = NeoForgeInstallerBytes(new JsonArray(), new JsonArray());
        foreach (string failure in new[] { "none", "http", "timeout", "html", "last-source" })
        {
            var requests = new List<string>();
            var handler = new FakeHttpMessageHandler();
            handler.SetFallback(request =>
            {
                requests.Add(request.RequestUri!.AbsoluteUri);
                if (failure == "last-source" && request.RequestUri.Host != "files.minecraftforge.net")
                    return new(HttpStatusCode.ServiceUnavailable);
                if (request.RequestUri.Host == "bmclapi2.bangbang93.com")
                {
                    if (failure == "http") return new(HttpStatusCode.Forbidden);
                    if (failure == "timeout") throw new TaskCanceledException("download timeout");
                    if (failure == "html") return new(HttpStatusCode.OK) { Content = new StringContent("<html>error</html>") };
                }
                return new(HttpStatusCode.OK) { Content = new ByteArrayContent(installer) };
            });
            using var http = new HttpClient(handler);
            string target = work.Path("installer.jar");
            await ForgeDownloads.DownloadAsync(url, target, httpClient: http, installer: true);
            Assert.True(installer.SequenceEqual(await File.ReadAllBytesAsync(target)));
            int count = failure == "none" ? 1 : failure == "last-source" ? 3 : 2;
            Assert.True(requests.SequenceEqual(ForgeDownloads.GetUrls(url).Take(count)));
        }
    }

    private static JsonObject ForgeTestLibrary(string path, byte[] bytes, string? url = null) => new()
    {
        ["name"] = "test:library:1",
        ["downloads"] = new JsonObject
        {
            ["artifact"] = new JsonObject
            {
                ["path"] = path, ["url"] = url ?? "https://maven.minecraftforge.net/" + path,
                ["size"] = bytes.Length, ["sha1"] = Convert.ToHexString(SHA1.HashData(bytes)).ToLowerInvariant()
            }
        }
    };

    private static async Task ForgePrepareLibrariesAsync()
    {
        using var work = TestWork.Create();
        byte[] bytes = Encoding.UTF8.GetBytes("forge-dependency");
        var handler = new FakeHttpMessageHandler();
        var requests = new List<string>();
        handler.SetFallback(request =>
        {
            requests.Add(request.RequestUri!.AbsoluteUri);
            byte[] response = request.RequestUri.Host == "bmclapi2.bangbang93.com" && request.RequestUri.AbsolutePath.EndsWith("tool.jar")
                ? new byte[bytes.Length] : bytes;
            return new(HttpStatusCode.OK) { Content = new ByteArrayContent(response) };
        });
        using var http = new HttpClient(handler);
        string jar = work.Path("installer.jar");
        var generated = ForgeTestLibrary("generated.jar", bytes, "");
        var serverOnly = ForgeTestLibrary("server.jar", bytes);
        serverOnly["clientreq"] = false;
        await File.WriteAllBytesAsync(jar, NeoForgeInstallerBytes(
            new JsonArray(ForgeTestLibrary("test/tool.jar", bytes), ForgeTestLibrary("test/cached.jar", bytes),
                ForgeTestLibrary("test/bundled.jar", bytes), generated, serverOnly),
            new JsonArray(ForgeTestLibrary("test/tool.jar", bytes), ForgeTestLibrary("test/vanilla.jar", bytes,
                "https://libraries.minecraft.net/test/vanilla.jar")),
            new Dictionary<string, byte[]> { ["maven/test/bundled.jar"] = bytes }));
        string mcDir = work.Path("mc");
        Directory.CreateDirectory(work.Path("mc", "libraries", "test"));
        await File.WriteAllBytesAsync(work.Path("mc", "libraries", "test", "cached.jar"), bytes);
        await File.WriteAllTextAsync(work.Path("mc", "libraries", "test", "tool.jar"), "corrupt");
        await ForgeDownloads.PrepareLibrariesAsync(jar, mcDir, httpClient: http,
            settings: new DownloadSettings { ConcurrentFiles = 1 });
        Assert.True(requests.SequenceEqual(new[]
        {
            "https://bmclapi2.bangbang93.com/maven/test/tool.jar",
            "https://maven.minecraftforge.net/test/tool.jar",
            "https://bmclapi2.bangbang93.com/libraries/test/vanilla.jar"
        }), "须校验损坏文件后换源、下载两份清单中的依赖并复用缓存");
        Assert.True(bytes.SequenceEqual(await File.ReadAllBytesAsync(work.Path("mc", "libraries", "test", "tool.jar"))));
        requests.Clear();
        await ForgeDownloads.PrepareLibrariesAsync(jar, mcDir, httpClient: http);
        Assert.Equal(0, requests.Count);
        await File.WriteAllBytesAsync(jar, NeoForgeInstallerBytes(new JsonArray(ForgeTestLibrary("../escaped.jar", bytes)), new JsonArray()));
        await Assert.ThrowsAsync<InvalidDataException>(() => ForgeDownloads.PrepareLibrariesAsync(jar, mcDir, httpClient: http),
            "清单路径不能超出 libraries 目录");
        Assert.Equal(0, requests.Count);
    }

    private static byte[] ForgeParallelInstaller(byte[] bytes) => NeoForgeInstallerBytes(
        new JsonArray(Enumerable.Range(1, 6).Select(i => (JsonNode)ForgeTestLibrary($"test/{i}.jar", bytes)).ToArray()), new JsonArray());

    private static async Task ForgeParallelLibrariesAsync()
    {
        using var work = TestWork.Create();
        byte[] bytes = Encoding.UTF8.GetBytes("parallel-forge-dependency");
        string jar = work.Path("installer.jar");
        await File.WriteAllBytesAsync(jar, ForgeParallelInstaller(bytes));
        foreach (int concurrency in new[] { 1, 3 })
        {
            var handler = new ParallelPackHandler(bytes);
            using var http = new HttpClient(handler);
            var completed = new List<int>();
            int inside = 0;
            string mcDir = work.Path("mc-" + concurrency);
            await ForgeDownloads.PrepareLibrariesAsync(jar, mcDir, (done, total, _) =>
            {
                Assert.Equal(1, Interlocked.Increment(ref inside), "并行下载的 UI 回调必须串行");
                try { Assert.Equal(6, total); completed.Add(done); }
                finally { Interlocked.Decrement(ref inside); }
            }, new DownloadSettings { ConcurrentFiles = concurrency, ThreadsPerFile = 1 }, http);
            Assert.Equal(concurrency, handler.MaxActive);
            Assert.Equal(0, handler.Active);
            Assert.Equal(6, completed.Last());
            Assert.True(completed.Zip(completed.Skip(1)).All(pair => pair.First <= pair.Second));
            foreach (int i in Enumerable.Range(1, 6))
                Assert.True(bytes.SequenceEqual(await File.ReadAllBytesAsync(Path.Combine(mcDir, "libraries", "test", i + ".jar"))));
        }
    }

    private static async Task ForgeParallelFailureAndCancellationAsync()
    {
        using var work = TestWork.Create();
        byte[] bytes = Encoding.UTF8.GetBytes("cancel-forge-dependency");
        string jar = work.Path("installer.jar");
        await File.WriteAllBytesAsync(jar, ForgeParallelInstaller(bytes));
        foreach (bool cancel in new[] { false, true })
        {
            var handler = new ParallelPackHandler(bytes, fail: !cancel, block: cancel);
            using var http = new HttpClient(handler);
            using var cancellation = new CancellationTokenSource(TimeSpan.FromSeconds(10));
            string mcDir = work.Path("mc-" + cancel);
            Directory.CreateDirectory(Path.Combine(mcDir, "libraries", "test"));
            string target = Path.Combine(mcDir, "libraries", "test", "1.jar");
            await File.WriteAllTextAsync(target, "keep-old-target");
            Task prepare = ForgeDownloads.PrepareLibrariesAsync(jar, mcDir,
                settings: new DownloadSettings { ConcurrentFiles = 3, ThreadsPerFile = 1 },
                httpClient: http, cancellationToken: cancellation.Token);
            if (cancel)
            {
                await handler.Started.Task.WaitAsync(TimeSpan.FromSeconds(5));
                cancellation.Cancel();
                await Assert.ThrowsAsync<OperationCanceledException>(() => prepare, "主动取消不能换源重试");
            }
            else await Assert.ThrowsAsync<HttpRequestException>(() => prepare, "失败必须传播并停止其余下载");
            Assert.Equal(0, handler.Active);
            Assert.Equal("keep-old-target", await File.ReadAllTextAsync(target));
            Assert.False(Directory.EnumerateFiles(mcDir, "*.download", SearchOption.AllDirectories).Any());
            Assert.False(Directory.EnumerateFiles(mcDir, "*.candidate", SearchOption.AllDirectories).Any());
        }
    }

    private static async Task ForgeLegacyInstallerAsync()
    {
        using var work = TestWork.Create();
        string jar = work.Path("legacy-installer.jar");
        using (var archive = ZipFile.Open(jar, ZipArchiveMode.Create))
        using (var writer = new StreamWriter(archive.CreateEntry("install_profile.json").Open()))
            await writer.WriteAsync("{\"install\":{},\"versionInfo\":{\"libraries\":[{\"name\":\"net.minecraftforge:forge:1.7.10-test\",\"url\":\"https://maven.minecraftforge.net/\"}]}}");
        var handler = new FakeHttpMessageHandler();
        using var http = new HttpClient(handler);
        await ForgeDownloads.PrepareLibrariesAsync(jar, work.Path("mc"), httpClient: http);
        Assert.Equal(0, handler.Requests.Count, "缺少新版清单的旧安装器须兼容交由 Java 处理");
    }

    private static async Task ForgeSmallLibraryTransfersAsync()
    {
        using var work = TestWork.Create();
        byte[] bytes = new byte[1024 * 1024];
        string jar = work.Path("installer.jar");
        await File.WriteAllBytesAsync(jar, NeoForgeInstallerBytes(
            new JsonArray(ForgeTestLibrary("test/small.jar", bytes)), new JsonArray()));
        var handler = new FakeHttpMessageHandler();
        handler.SetFallback(request =>
        {
            Assert.True(request.Headers.Range is null, "小依赖应避免 Range 探测和分段连接");
            return new(HttpStatusCode.OK) { Content = new ByteArrayContent(bytes) };
        });
        using var http = new HttpClient(handler);
        await ForgeDownloads.PrepareLibrariesAsync(jar, work.Path("mc"), httpClient: http,
            settings: new DownloadSettings { ThreadsPerFile = 32, ConcurrentFiles = 3 });
        Assert.Equal(1, handler.Requests.Count);
    }

    private static async Task ForgeResponseTimeoutAsync()
    {
        using var work = TestWork.Create();
        byte[] bytes = Encoding.UTF8.GetBytes("timeout-library");
        string url = "https://maven.minecraftforge.net/test/timeout.jar";
        foreach (bool slowHeaders in new[] { false, true })
        {
            var handler = new ForgeHeaderDelayHandler(bytes, slowHeaders);
            using var http = new HttpClient(new HttpResponseTimeoutHandler(handler, TimeSpan.FromMilliseconds(40)));
            string target = work.Path("library-" + slowHeaders + ".jar");
            await ForgeDownloads.DownloadAsync(url, target, Convert.ToHexString(SHA1.HashData(bytes)), bytes.Length,
                settings: new DownloadSettings { ThreadsPerFile = 1 }, httpClient: http);
            Assert.True(bytes.SequenceEqual(await File.ReadAllBytesAsync(target)));
            Assert.Equal(slowHeaders ? 2 : 1, handler.Requests);
            Assert.Equal(0, handler.Active);
        }
    }

    private sealed class ForgeHeaderDelayHandler(byte[] bytes, bool slowHeaders) : TrackingHandler
    {
        public int Requests;
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken token)
        {
            Interlocked.Increment(ref Requests);
            if (slowHeaders && request.RequestUri!.Host == "bmclapi2.bangbang93.com")
                await Task.Delay(Timeout.Infinite, token);
            Enter();
            // 内容传输比响应头期限长，健康的流不应因此被中断。
            return Response(HttpStatusCode.OK, Track(bytes, delay: 75), bytes.Length);
        }
    }
}
