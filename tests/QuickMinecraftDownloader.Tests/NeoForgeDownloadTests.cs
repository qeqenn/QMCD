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
    private static async Task NeoForgeMetadataFallbackAsync()
    {
        foreach (string artifact in new[] { "forge", "neoforge" })
        foreach (string failure in new[] { "none", "http", "timeout", "html", "xml" })
        {
            var requests = new List<string>();
            var handler = new FakeHttpMessageHandler();
            handler.SetFallback(request =>
            {
                requests.Add(request.RequestUri!.AbsoluteUri);
                string xml = "<metadata><versioning><versions><version>21.1.172</version></versions></versioning></metadata>";
                if (request.RequestUri.Host != "maven.neoforged.net")
                {
                    if (failure == "http") return new(HttpStatusCode.NotFound);
                    if (failure == "timeout") throw new TaskCanceledException("metadata timed out");
                    if (failure == "html") xml = "<html>error</html>";
                    if (failure == "xml") xml = "<metadata><truncated";
                }
                return new(HttpStatusCode.OK) { Content = new StringContent(xml) };
            });
            using var http = new HttpClient(handler);
            var metadata = await NeoForgeDownloads.GetMetadataAsync(artifact, http);
            Assert.Equal("21.1.172", metadata.Descendants("version").Single().Value);
            Assert.True(requests.SequenceEqual(failure == "none"
                ? NeoForgeDownloads.GetMetadataUrls(artifact).Take(1) : NeoForgeDownloads.GetMetadataUrls(artifact)));
        }
    }

    private static async Task NeoForgeDownloadFallbackAsync()
    {
        using var work = TestWork.Create();
        string modern = NeoForgeDownloads.GetInstallerUrl("1.21.1", "21.1.172");
        Assert.Equal("https://maven.neoforged.net/releases/net/neoforged/neoforge/21.1.172/neoforge-21.1.172-installer.jar", modern);
        string legacy = NeoForgeDownloads.GetInstallerUrl("1.20.1", "47.1.106");
        Assert.Equal("https://maven.neoforged.net/releases/net/neoforged/forge/1.20.1-47.1.106/forge-1.20.1-47.1.106-installer.jar", legacy);
        Assert.Equal(legacy, NeoForgeDownloads.GetInstallerUrl("1.20.1", "1.20.1-47.1.106"));
        foreach (string artifact in new[] { "forge", "neoforge" })
        {
            string[] urls = NeoForgeDownloads.GetMetadataUrls(artifact);
            Assert.Equal($"https://bmclapi2.bangbang93.com/maven/net/neoforged/{artifact}/maven-metadata.xml", urls[0]);
            Assert.Equal($"https://maven.neoforged.net/releases/net/neoforged/{artifact}/maven-metadata.xml", urls[^1]);
        }
        foreach (string unrelated in new[]
        {
            "https://maven.neoforged.net.evil.test/releases/x.jar",
            "https://maven.neoforged.net/snapshots/x.jar",
            "https://maven.neoforged.net:444/releases/x.jar",
            "https://libraries.minecraft.net/x.jar"
        }) Assert.True(NeoForgeDownloads.GetUrls(unrelated).SequenceEqual(new[] { unrelated }));

        byte[] installer = NeoForgeInstallerBytes(new JsonArray(), new JsonArray());
        foreach (string url in new[] { modern, legacy })
        foreach (string failure in new[] { "none", "primary-only", "http", "connection", "timeout", "html" })
        {
            var requests = new List<string>();
            var handler = new FakeHttpMessageHandler();
            handler.SetFallback(request =>
            {
                string address = request.RequestUri!.AbsoluteUri;
                requests.Add(address);
                if (failure == "primary-only" && address == NeoForgeDownloads.GetUrls(url)[0])
                    return new(HttpStatusCode.Forbidden);
                if (address != url)
                {
                    if (failure == "http") return new(HttpStatusCode.ServiceUnavailable);
                    if (failure == "connection") throw new HttpRequestException("connection failed");
                    if (failure == "timeout") throw new TaskCanceledException("request timed out");
                    if (failure == "html") return new(HttpStatusCode.OK) { Content = new StringContent("<html>error</html>") };
                }
                return new(HttpStatusCode.OK) { Content = new ByteArrayContent(installer) };
            });
            using var http = new HttpClient(handler);
            string target = work.Path("installer.jar");
            await NeoForgeDownloads.DownloadAsync(url, target, httpClient: http, installer: true);
            Assert.True(installer.SequenceEqual(await File.ReadAllBytesAsync(target)));
            int expectedRequests = failure == "none" ? 1 : failure == "primary-only" ? 2 : 3;
            Assert.True(requests.SequenceEqual(NeoForgeDownloads.GetUrls(url).Take(expectedRequests)),
                "必须先用镜像，镜像失败才访问源站");
        }
    }

    private static async Task NeoForgeVerificationAndCancellationAsync()
    {
        using var work = TestWork.Create();
        const string url = "https://maven.neoforged.net/releases/cpw/mods/test/1/test-1.jar";
        byte[] good = Encoding.UTF8.GetBytes("valid-library");
        string sha1 = Convert.ToHexString(SHA1.HashData(good));
        foreach (bool wrongSize in new[] { false, true })
        {
            var requests = new List<string>();
            var handler = new FakeHttpMessageHandler();
            handler.SetFallback(request =>
            {
                requests.Add(request.RequestUri!.AbsoluteUri);
                byte[] bytes = request.RequestUri.Host == "maven.neoforged.net"
                    ? good : new byte[good.Length + (wrongSize ? 1 : 0)];
                return new(HttpStatusCode.OK) { Content = new ByteArrayContent(bytes) };
            });
            using var http = new HttpClient(handler);
            string target = work.Path("library.jar");
            await NeoForgeDownloads.DownloadAsync(url, target, sha1, good.Length, httpClient: http);
            Assert.True(requests.SequenceEqual(NeoForgeDownloads.GetUrls(url)), "镜像校验失败必须回退源站");
            Assert.True(good.SequenceEqual(await File.ReadAllBytesAsync(target)));
        }

        var failures = new FakeHttpMessageHandler();
        failures.SetFallback(_ => new(HttpStatusCode.OK) { Content = new ByteArrayContent(new byte[good.Length]) });
        using var failedHttp = new HttpClient(failures);
        string existing = work.Path("existing.jar");
        await File.WriteAllTextAsync(existing, "keep-old-target");
        await Assert.ThrowsAsync<HttpRequestException>(() => NeoForgeDownloads.DownloadAsync(
            url, existing, sha1, good.Length, httpClient: failedHttp), "所有源失败应报告错误");
        Assert.Equal("keep-old-target", await File.ReadAllTextAsync(existing));

        using var cancellation = new CancellationTokenSource();
        var cancelled = new FakeHttpMessageHandler();
        cancelled.SetFallback(_ =>
        {
            cancellation.Cancel();
            throw new OperationCanceledException(cancellation.Token);
        });
        using var cancelledHttp = new HttpClient(cancelled);
        await Assert.ThrowsAsync<OperationCanceledException>(() => NeoForgeDownloads.DownloadAsync(url, existing,
            httpClient: cancelledHttp, cancellationToken: cancellation.Token), "用户取消不能作为源失败重试");
        Assert.Equal(1, cancelled.Requests.Count);
        Assert.Equal("keep-old-target", await File.ReadAllTextAsync(existing));
        Assert.False(Directory.EnumerateFiles(work.Root, "*.candidate", SearchOption.AllDirectories).Any());
        Assert.False(Directory.EnumerateFiles(work.Root, "*.download", SearchOption.AllDirectories).Any());
    }

    private static async Task NeoForgePrepareLibrariesAsync()
    {
        using var work = TestWork.Create();
        byte[] content = Encoding.UTF8.GetBytes("neoforge-dependency");
        const string first = "net/neoforged/loader/1/loader-1.jar";
        const string runtime = "cpw/mods/runtime/1/runtime-1.jar";
        const string embedded = "net/neoforged/bundled/1/bundled-1.jar";
        const string cached = "net/neoforged/cache/1/cache-1.jar";
        JsonObject Library(string path, string? url = null) => new()
        {
            ["name"] = "test:library:1",
            ["downloads"] = new JsonObject
            {
                ["artifact"] = new JsonObject
                {
                    ["path"] = path, ["url"] = url ?? "https://maven.neoforged.net/releases/" + path,
                    ["size"] = content.Length, ["sha1"] = Convert.ToHexString(SHA1.HashData(content)).ToLowerInvariant()
                }
            }
        };
        string jar = work.Path("installer.jar");
        await File.WriteAllBytesAsync(jar, NeoForgeInstallerBytes(
            new JsonArray(Library(first), Library(cached), Library(embedded), Library("generated.jar", "")),
            new JsonArray(Library(first), Library(runtime), Library("vanilla.jar", "https://libraries.minecraft.net/vanilla.jar")),
            new Dictionary<string, byte[]> { ["maven/" + embedded] = content }));
        string mcDir = work.Path("mc");
        string cachePath = ModpackInstance.ResolvePath(Path.Combine(mcDir, "libraries"), cached);
        Directory.CreateDirectory(Path.GetDirectoryName(cachePath)!);
        await File.WriteAllBytesAsync(cachePath, content);
        string firstPath = ModpackInstance.ResolvePath(Path.Combine(mcDir, "libraries"), first);
        Directory.CreateDirectory(Path.GetDirectoryName(firstPath)!);
        await File.WriteAllBytesAsync(firstPath, new byte[content.Length]);
        var requests = new List<string>();
        var handler = new FakeHttpMessageHandler();
        handler.SetFallback(request =>
        {
            requests.Add(request.RequestUri!.AbsoluteUri);
            return new(HttpStatusCode.OK) { Content = new ByteArrayContent(content) };
        });
        using var http = new HttpClient(handler);
        await NeoForgeDownloads.PrepareLibrariesAsync(jar, mcDir, httpClient: http);
        Assert.True(requests.SequenceEqual(new[]
        {
            "https://bmclapi2.bangbang93.com/maven/" + first,
            "https://bmclapi2.bangbang93.com/maven/" + runtime
        }), "须合并两份依赖清单，跳过内置、生成和已校验文件，并镜像下载第三方 Maven 依赖");
        Assert.True(content.SequenceEqual(await File.ReadAllBytesAsync(firstPath)));
        requests.Clear();
        await NeoForgeDownloads.PrepareLibrariesAsync(jar, mcDir, httpClient: http);
        Assert.Equal(0, requests.Count, "再次安装应复用校验通过的缓存");

        await File.WriteAllBytesAsync(jar, NeoForgeInstallerBytes(new JsonArray(Library("../escaped.jar")), new JsonArray()));
        await Assert.ThrowsAsync<InvalidDataException>(() => NeoForgeDownloads.PrepareLibrariesAsync(jar, mcDir,
            httpClient: http), "不允许依赖清单写出 libraries 目录");
        Assert.Equal(0, requests.Count);
    }

    private static byte[] NeoForgeInstallerBytes(JsonArray installLibraries, JsonArray versionLibraries,
        Dictionary<string, byte[]>? embedded = null)
    {
        using var output = new MemoryStream();
        using (var archive = new ZipArchive(output, ZipArchiveMode.Create, leaveOpen: true))
        {
            using (var writer = new StreamWriter(archive.CreateEntry("install_profile.json").Open()))
                writer.Write(new JsonObject { ["json"] = "/version.json", ["libraries"] = installLibraries }.ToJsonString());
            using (var writer = new StreamWriter(archive.CreateEntry("version.json").Open()))
                writer.Write(new JsonObject { ["libraries"] = versionLibraries }.ToJsonString());
            foreach (var (path, bytes) in embedded ?? new())
            {
                using var stream = archive.CreateEntry(path).Open();
                stream.Write(bytes);
            }
        }
        return output.ToArray();
    }
}
