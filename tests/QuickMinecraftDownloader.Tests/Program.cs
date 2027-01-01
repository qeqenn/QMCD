using System.Collections.Concurrent;
using System.IO.Compression;
using System.Net;
using System.Net.Http;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using QuickMinecraftDownloader.Services;

namespace QuickMinecraftDownloader.Tests;

internal static partial class Program
{
    private static readonly List<(string Name, Func<Task> Test)> Tests = new()
    {
        ("mrpack installs downloads, environments, overrides and profile preservation", InstallPackAsync),
        ("CurseForge ZIP installs manifest files, API auth, loader and overrides", CurseForgeZipInstallAsync),
        ("CurseForge ZIP downloads missing URLs from official CDNs", CurseForgeMissingDownloadUrlAsync),
        ("CurseForge ZIP retries official CDNs after download and verification failures", CurseForgeCdnFallbackAsync),
        ("CurseForge ZIP rejects incomplete or unsafe file metadata", RejectCurseForgeFileMetadataAsync),
        ("CurseForge ZIP reports API and CDN authorization failures", CurseForgeDownloadErrorsAsync),
        ("CurseForge ZIP tolerates missing, null and blank display metadata", CurseForgeZipMetadataFallbackAsync),
        ("CurseForge ZIP local versions are stable and separate different contents", CurseForgeZipLocalIdentityAsync),
        ("CurseForge ZIP rejects missing API key and unsafe archives", RejectCurseForgeZipAsync),
        ("mrpack fallback URL and duplicate install reuse", FallbackAndReuseAsync),
        ("download SHA1/SHA512, bad hash and size keep old target", DownloadVerificationAsync),
        ("range downloads merge correct bytes, bound concurrency and preserve headers", RangeDownloadAsync),
        ("range downloads fall back for unsupported, malformed and truncated responses", RangeFallbackAsync),
        ("cancelled range downloads preserve target and clean temporary files", CancelRangeDownloadAsync),
        ("both pack formats honor parallel file limits and aggregate progress", ParallelPackDownloadsAsync),
        ("pack failures stop active downloads before staging cleanup", ParallelPackFailureAsync),
        ("pack cancellation stops active streams without publishing", CancelParallelPackAsync),
        ("parallel CurseForge metadata rejects conflicting target paths", ParallelCurseForgeConflictAsync),
        ("download settings persist, normalize and tolerate corrupt JSON", DownloadSettingsPersistenceAsync),
        ("file association settings persist and tolerate corrupt JSON", FileAssociationSettingsAsync),
        ("file association builds open command, icon value and friendly type", FileAssociationCommandLineAsync),
        ("context menus register, repair and remove without changing file associations", ModpackContextMenuRegistrationAsync),
        ("shell launch accepts mrpack and ZIP and preserves paths through elevation", OpenedModpackArgumentsAsync),
        ("invalid manifest, loaders, paths and conflicts reject before callback", RejectInvalidPacksAsync),
        ("missing or mismatched installed loader cannot publish profile", RejectBadInstallerAsync),
        ("lightweight loader endpoint metadata and Forge artifact normalization", LightweightLoaderAsync),
        ("missing files, zero-byte files and overrides-only packs", MissingFilesAndEmptyPacksAsync),
        ("Fabric Forge NeoForge Quilt exact loader coordinates", LoaderCoordinateMatrixAsync),
        ("real Forge installer profiles accept exact client classifier coordinates", InstalledForgeClientProfilesAsync),
        ("Forge client profile recognition still rejects version and loader conflicts", InstalledForgeRejectConflictsAsync),
        ("both pack formats publish real Forge client profiles after installation", InstalledForgePackPublishingAsync),
        ("Forge metadata prefers mirrors and falls back on stale metadata and network failures", ForgeMetadataAndSourcesAsync),
        ("Forge installers fall back from mirror failures and invalid downloads", ForgeDownloadFallbackAsync),
        ("Forge dependencies use mirrors, verify content and reuse valid cache", ForgePrepareLibrariesAsync),
        ("Forge dependency downloads honor concurrency and serialize progress", ForgeParallelLibrariesAsync),
        ("Forge dependency failure and cancellation drain workers and preserve existing files", ForgeParallelFailureAndCancellationAsync),
        ("Forge legacy versionInfo installers remain compatible", ForgeLegacyInstallerAsync),
        ("Forge small dependencies avoid extra range connections", ForgeSmallLibraryTransfersAsync),
        ("Forge response timeout changes stalled sources and allows healthy streams", ForgeResponseTimeoutAsync),
        ("NeoForge version prefix supports versions without a patch number", NeoForgePrefixAsync),
        ("NeoForge legacy 1.20.1 versions and numeric ordering", NeoForgeVersionOrderingAsync),
        ("NeoForge metadata prefers mirrors and falls back after timeouts and malformed XML", NeoForgeMetadataFallbackAsync),
        ("NeoForge installers prefer mirrors and fall back after network, timeout and invalid content failures", NeoForgeDownloadFallbackAsync),
        ("NeoForge downloads verify hashes and sizes, preserve targets and honor cancellation", NeoForgeVerificationAndCancellationAsync),
        ("NeoForge caches installer and runtime Maven dependencies before Java installation", NeoForgePrepareLibrariesAsync),
        ("OptiFine filters exact Minecraft versions and validates installation selection", OptifineVersionMatchingAsync),
        ("OptiFine isolates temporary files and cleans its own files on success and failure", OptifineTemporaryFilesAsync),
        ("both pack formats reject reserved file paths and descendants before installation", ReservedModpackFileTreesAsync),
        ("pack publishing copies only declared files and ignores temporary probes", StagingOnlyDeclaredFilesAsync),
        ("loader dropdown recovers after installation and stays disabled while installing", LoaderDropdownStateAsync),
        ("elevation preserves installation options and quotes paths without a shell", InstallationArgumentsAsync),
        ("elevation preserves download settings and rejects malformed settings arguments", ElevationDownloadSettingsAsync),
        ("unwritable temp falls back to game directory and cleans up on success and failure", StagingFallbackAsync),
        ("game directory layout recognizes XFMCL-style roots", GameDirectoryLayoutAsync),
        ("lazy pack installs its bundled .minecraft into the target directory", LazyPackInstallAsync),
        ("lazy pack keeps existing launcher profiles", LazyPackPreservesLauncherProfilesAsync),
        ("lazy pack with versions at archive root is recognized", LazyPackRootLayoutAsync),
        ("lazy pack rejects file-directory conflicts before overwriting user files", LazyPackPathConflictsAsync),
        ("lazy pack can overwrite existing ordinary files", LazyPackOverwritesFilesAsync),
        ("unrecognizable ZIP is rejected with a clear error", LazyPackRejectsInvalidAsync),
        ("nested mrpack inside ZIP uses the Modrinth installer", NestedMrpackAsync),
        ("nested CurseForge ZIP inside ZIP uses the CurseForge installer", NestedCurseForgeAsync),
        ("nested lazy pack inside ZIP uses the lazy installer", NestedLazyPackAsync),
        ("nested packs prefer the shallowest candidate", NestedPrefersShallowestAsync),
        ("nested pack formats install through two and three ZIP wrappers", MultiLayerNestedPacksAsync),
        ("nested packs stop at the depth limit before installation", NestedDepthLimitAsync),
        ("nested corrupt and ordinary ZIP files are rejected", NestedInvalidArchivesAsync),
        ("nested ZIP recognition honors its candidate limit", NestedCandidateLimitAsync),
        ("large nested ZIP recognition streams through disk with bounded memory", NestedZipStreamingAsync),
        ("nested ZIP probing cleans up and preserves I/O and cancellation failures", NestedZipProbeFailuresAsync)
    };

    public static async Task<int> Main()
    {
        int failures = 0;
        foreach (var (name, test) in Tests)
        {
            try
            {
                await test();
                Console.WriteLine($"PASS {name}");
            }
            catch (Exception ex)
            {
                failures++;
                Console.Error.WriteLine($"FAIL {name}: {ex.Message}");
                Console.Error.WriteLine(ex.ToString());
            }
        }
        Console.WriteLine($"{Tests.Count - failures}/{Tests.Count} regression tests passed.");
        return failures == 0 ? 0 : 1;
    }

    private static async Task InstallationArgumentsAsync()
    {
        using var work = TestWork.Create();
        string output = work.Path("游戏目录 & 空格", ".minecraft");
        string pack = work.Path("整合包 & 特殊字符 (1).mrpack");
        var requests = new[]
        {
            new InstallationRequest(output, ModpackPath: pack),
            new InstallationRequest(output, MinecraftVersion: "1.20.1"),
            new InstallationRequest(output, MinecraftVersion: "1.20.1", LoaderName: "Forge", LoaderVersion: "47.2.0"),
            new InstallationRequest(output, MinecraftVersion: "1.21.1", LoaderName: "NeoForge", LoaderVersion: "21.1.172")
        };
        foreach (var request in requests)
        {
            string[] args = request.ToArguments();
            Assert.Equal(request, InstallationRequest.ParseArguments(args));
            var start = InstallationElevation.CreateStartInfo(request, work.Path("程序目录", "QMCD.exe"));
            Assert.True(start.UseShellExecute);
            Assert.Equal("runas", start.Verb);
            Assert.True(start.ArgumentList.SequenceEqual(args), "每个路径必须作为独立参数保留");
            Assert.Equal("", start.Arguments, "不能把路径手工拼成 shell 命令");

            string dll = work.Path("程序 目录", "QMCD.dll");
            var dotnetStart = InstallationElevation.CreateStartInfo(request, "dotnet.exe", dll);
            Assert.Equal(dll, dotnetStart.ArgumentList[0]);
            Assert.True(dotnetStart.ArgumentList.Skip(1).SequenceEqual(args));
        }
        Assert.True(InstallationRequest.ParseArguments(Array.Empty<string>()) is null);
        await Assert.ThrowsAsync<ArgumentException>(() =>
        {
            InstallationRequest.ParseArguments(new[] { "--install-modpack", pack });
            return Task.CompletedTask;
        }, "参数缺失必须拒绝");
        await Assert.ThrowsAsync<ArgumentException>(() =>
        {
            new InstallationRequest(output, MinecraftVersion: "../bad").ToArguments();
            return Task.CompletedTask;
        }, "恢复参数不能把版本号用作路径");
    }

    private static async Task StagingFallbackAsync()
    {
        using var work = TestWork.Create();
        string blockedTemp = work.Path("temp-is-a-file");
        await File.WriteAllTextAsync(blockedTemp, "must-be-preserved");
        string pack = work.Path("fallback-temp.mrpack");
        byte[] content = Encoding.UTF8.GetBytes("download-with-fallback-temp");
        await CreatePackAsync(pack, "Temp Fallback", "1", "1.20.1", "", "",
            new[] { PackFile.For("mods/test.jar", content, "https://cdn.test/temp-fallback") },
            new Dictionary<string, byte[]> { ["overrides/config/test.txt"] = Encoding.UTF8.GetBytes("override") });
        var handler = new FakeHttpMessageHandler();
        handler.Add("https://cdn.test/temp-fallback", content);
        using var http = new HttpClient(handler);
        string mcDir = work.Path("mc");
        string? oldTmp = Environment.GetEnvironmentVariable("TMP");
        string? oldTemp = Environment.GetEnvironmentVariable("TEMP");
        try
        {
            Environment.SetEnvironmentVariable("TMP", blockedTemp);
            Environment.SetEnvironmentVariable("TEMP", blockedTemp);
            Assert.Equal(blockedTemp, Path.TrimEndingDirectorySeparator(Path.GetTempPath()), "测试必须使用不可写的临时路径");
            var messages = new List<string>();
            ModpackInstallResult result = await ModpackInstaller.InstallAsync(pack, mcDir,
                (_, message) => messages.Add(message), (mc, loader, version, _) =>
                {
                    WriteInstalled(mcDir, mc, loader, version);
                    return Task.CompletedTask;
                }, null, http);
            Assert.True(messages.Any(m => m.Contains("改用游戏目录")), "应报告备用暂存位置");
            Assert.Equal(Encoding.UTF8.GetString(content), await File.ReadAllTextAsync(Path.Combine(result.GameDirectory, "mods", "test.jar")));
            Assert.Equal("override", await File.ReadAllTextAsync(Path.Combine(result.GameDirectory, "config", "test.txt")));
            Assert.False(Directory.EnumerateDirectories(mcDir, ".qmcd-mrpack-*").Any(), "成功后应清理暂存目录");

            string failedMcDir = work.Path("failed-mc");
            await Assert.ThrowsAsync<InvalidOperationException>(() => ModpackInstaller.InstallAsync(pack, failedMcDir,
                (_, _) => { }, (_, _, _, _) => throw new InvalidOperationException("expected installer failure"), null, http),
                "安装异常必须保留");
            Assert.False(Directory.EnumerateDirectories(failedMcDir, ".qmcd-mrpack-*").Any(), "失败后也应清理暂存目录");
            Assert.Equal("must-be-preserved", await File.ReadAllTextAsync(blockedTemp));
        }
        finally
        {
            Environment.SetEnvironmentVariable("TMP", oldTmp);
            Environment.SetEnvironmentVariable("TEMP", oldTemp);
        }
    }

    private static async Task InstallPackAsync()
    {
        using var work = TestWork.Create();
        string mcDir = work.Path("mc");
        Directory.CreateDirectory(mcDir);
        await File.WriteAllTextAsync(Path.Combine(mcDir, "launcher_profiles.json"),
            "{\"settings\":{\"keep\":true},\"profiles\":{\"old\":{\"name\":\"Old\",\"lastVersionId\":\"old\"}},\"unknown\":\"preserve\"}");

        byte[] required = Encoding.UTF8.GetBytes("required-mod");
        byte[] optional = Encoding.UTF8.GetBytes("optional-resource");
        var files = new[]
        {
            PackFile.For("mods/required.jar", required, "https://cdn.test/required.jar", sha512: true),
            PackFile.For("resourcepacks/optional.zip", optional, "https://cdn.test/optional.zip", sha1: true),
            PackFile.For("mods/server-only.jar", Encoding.UTF8.GetBytes("server-only"), "https://cdn.test/server.jar", unsupported: true)
        };
        string pack = work.Path("pack.mrpack");
        await CreatePackAsync(pack, "Example Pack", "1.0.0", "1.20.1", "fabric-loader", "0.16.10", files,
            new Dictionary<string, byte[]>
            {
                ["overrides/config/common.txt"] = Encoding.UTF8.GetBytes("common"),
                ["client-overrides/config/common.txt"] = Encoding.UTF8.GetBytes("client-wins"),
                ["overrides/config/nested/public.txt"] = Encoding.UTF8.GetBytes("public"),
                ["client-overrides/config/nested/client.txt"] = Encoding.UTF8.GetBytes("client"),
                ["server-overrides/config/ignored.txt"] = Encoding.UTF8.GetBytes("must-not-install")
            });

        var handler = new FakeHttpMessageHandler();
        handler.Add("https://cdn.test/required.jar", required);
        handler.Add("https://cdn.test/optional.zip", optional);
        using var http = new HttpClient(handler);
        int callbackCount = 0;
        ModpackInstallResult result = await InstallAsync(pack, mcDir, http, (dir, mc, loader, version, report) =>
        {
            callbackCount++;
            return Task.CompletedTask;
        }, createInstalled: true);

        Assert.Equal("Example Pack", result.Name);
        Assert.Equal("1.0.0", result.Version);
        Assert.Equal("1.20.1", result.MinecraftVersion);
        Assert.Equal("Fabric", result.LoaderName);
        Assert.Equal("0.16.10", result.LoaderVersion);
        Assert.Equal(2, result.FileCount);
        Assert.Equal(1, callbackCount);
        Assert.True(Directory.Exists(result.GameDirectory), "独立实例目录应创建");
        Assert.True(File.Exists(Path.Combine(result.GameDirectory, "mods", "required.jar")), "required 文件缺失");
        Assert.True(File.Exists(Path.Combine(result.GameDirectory, "resourcepacks", "optional.zip")), "optional 文件缺失");
        Assert.Equal("client-wins", await File.ReadAllTextAsync(Path.Combine(result.GameDirectory, "config", "common.txt")));
        Assert.Equal("public", await File.ReadAllTextAsync(Path.Combine(result.GameDirectory, "config", "nested", "public.txt")));
        Assert.Equal("client", await File.ReadAllTextAsync(Path.Combine(result.GameDirectory, "config", "nested", "client.txt")));
        Assert.False(File.Exists(Path.Combine(result.GameDirectory, "config", "ignored.txt")), "server-overrides 不得写入");
        Assert.False(handler.Requests.Any(u => u.AbsoluteUri.Contains("server.jar", StringComparison.Ordinal)), "unsupported 文件不得下载");

        JsonObject launcher = JsonNode.Parse(await File.ReadAllTextAsync(Path.Combine(mcDir, "launcher_profiles.json")))!.AsObject();
        Assert.Equal(true, launcher["settings"]!["keep"]!.GetValue<bool>());
        Assert.Equal("preserve", launcher["unknown"]!.GetValue<string>());
        Assert.Equal("old", launcher["profiles"]!["old"]!["lastVersionId"]!.GetValue<string>());
        Assert.Equal(result.VersionId, launcher["profiles"]![result.VersionId]!["lastVersionId"]!.GetValue<string>());
        JsonObject version = JsonNode.Parse(await File.ReadAllTextAsync(Path.Combine(result.GameDirectory, result.VersionId + ".json")))!.AsObject();
        Assert.Equal(result.VersionId, version["id"]!.GetValue<string>());
        Assert.Equal("1.20.1", version["inheritsFrom"]!.GetValue<string>());
        Assert.Equal("net.fabricmc.loader.impl.launch.knot.KnotClient", version["mainClass"]!.GetValue<string>());
        Assert.True(version["libraries"]!.AsArray().Any(x => x!["name"]!.GetValue<string>() == "net.fabricmc:fabric-loader:0.16.10"), "loader library 不精确");
    }

    private static async Task CurseForgeZipInstallAsync()
    {
        using var work = TestWork.Create();
        string mcDir = work.Path("curseforge-mc");
        string packPath = work.Path("curseforge-pack.zip");
        byte[] modBytes = Encoding.UTF8.GetBytes("curseforge-mod-bytes");
        await CreateCurseForgePackAsync(packPath, "CurseForge Example", "2.0", "1.20.1", "fabric-0.16.10",
            new[] { (123L, 456L, true), (123L, 457L, false) },
            new Dictionary<string, byte[]> { ["config/example.txt"] = Encoding.UTF8.GetBytes("from-overrides") });

        var handler = new FakeHttpMessageHandler();
        string apiFileUrl = "https://api.curseforge.com/v1/mods/123/files/456";
        handler.AddSequence(apiFileUrl, () => JsonResponse(new JsonObject
        {
            ["data"] = new JsonObject
            {
                ["fileName"] = "example-mod.jar",
                ["fileLength"] = modBytes.Length,
                ["downloadUrl"] = "https://edge.forgecdn.net/files/1234/56/example-mod.jar",
                ["hashes"] = new JsonArray(new JsonObject
                {
                    ["algo"] = 1,
                    ["value"] = Convert.ToHexString(SHA1.HashData(modBytes)).ToLowerInvariant()
                })
            }
        }.ToJsonString()));
        handler.Add("https://edge.forgecdn.net/files/1234/56/example-mod.jar", modBytes);
        using var http = new HttpClient(handler);
        int callbackCount = 0;
        ModpackInstallResult result = await ModpackInstaller.InstallAsync(packPath, mcDir,
            (_, _) => { }, (mc, loader, version, _) =>
            {
                callbackCount++;
                Assert.Equal("1.20.1", mc);
                Assert.Equal("Fabric", loader);
                Assert.Equal("0.16.10", version);
                WriteInstalled(mcDir, mc, loader, version);
                return Task.CompletedTask;
            }, httpClient: http, curseForgeApiKey: "test-api-key");

        Assert.Equal(1, callbackCount);
        Assert.Equal("CurseForge Example", result.Name);
        Assert.Equal("2.0", result.Version);
        Assert.Equal("Fabric", result.LoaderName);
        Assert.Equal(1, result.FileCount);
        Assert.Equal("curseforge-mod-bytes", await File.ReadAllTextAsync(Path.Combine(result.GameDirectory, "mods", "example-mod.jar")));
        Assert.Equal("from-overrides", await File.ReadAllTextAsync(Path.Combine(result.GameDirectory, "config", "example.txt")));
        Assert.False(handler.Requests.Any(u => u.AbsoluteUri.EndsWith("/457", StringComparison.Ordinal)), "optional file must not download by default");
        Assert.True(handler.AuthenticatedRequests.All(item => item.ApiKey == "test-api-key"),
            "CurseForge API and CDN calls must carry the API key");
        Assert.Equal(2, handler.AuthenticatedRequests.Count, "API 元数据和官方 CDN 下载都应携带密钥");
    }

    private static async Task CurseForgeMissingDownloadUrlAsync()
    {
        var cases = new[]
        {
            (FileId: 7755708L, Parts: "7755/708", Url: (string?)null, OmitUrl: false),
            (FileId: 7755008L, Parts: "7755/8", Url: "", OmitUrl: false),
            (FileId: 10000001L, Parts: "10000/1", Url: " \t ", OmitUrl: false),
            (FileId: 7755000L, Parts: "7755/0", Url: (string?)null, OmitUrl: true)
        };
        foreach (var item in cases)
        {
            using var work = TestWork.Create();
            byte[] bytes = Encoding.UTF8.GetBytes("curseforge-fallback-content");
            string name = item.FileId == 7755708 ? "toms_storage_star_optimized-1.0.1.jar" : "模组 + test#1.jar";
            JsonObject metadata = CurseForgeFileMetadata(name, bytes, item.Url);
            if (item.OmitUrl) metadata.Remove("downloadUrl");
            var handler = new FakeHttpMessageHandler();
            handler.AddSequence($"https://api.curseforge.com/v1/mods/1472108/files/{item.FileId}",
                () => JsonResponse(new JsonObject { ["data"] = metadata.DeepClone() }.ToJsonString()));
            string downloadUrl = $"https://edge.forgecdn.net/files/{item.Parts}/{Uri.EscapeDataString(name)}";
            handler.Add(downloadUrl, bytes);
            using var http = new HttpClient(handler);
            var messages = new List<string>();
            ModpackInstallResult result = await InstallCurseForgeFileAsync(work, http, item.FileId, messages);
            Assert.Equal(1, result.FileCount);
            Assert.Equal(Encoding.UTF8.GetString(bytes), await File.ReadAllTextAsync(Path.Combine(result.GameDirectory, "mods", name)));
            Assert.True(handler.Requests.Any(uri => uri.AbsoluteUri == downloadUrl), "空下载地址应根据 fileID 和文件名生成官方 CDN URL");
            Assert.Equal(2, handler.Requests.Count);
            Assert.True(handler.AuthenticatedRequests.All(request => request.ApiKey == "test-api-key"), "API 和官方 CDN 都必须携带密钥");
            Assert.True(messages.Any(message => message.Contains("官方 CDN")), "回退应显示在安装日志中");
        }
    }

    private static async Task CurseForgeCdnFallbackAsync()
    {
        foreach (string failure in new[] { "404", "403", "timeout", "hash", "size", "explicit" })
        {
            using var work = TestWork.Create();
            byte[] bytes = Encoding.UTF8.GetBytes("valid-cdn-file");
            var handler = new FakeHttpMessageHandler();
            JsonObject metadata = CurseForgeFileMetadata("fallback.jar", bytes,
                failure == "explicit" ? "https://edge.forgecdn.net/files/7755/708/fallback.jar" : null);
            handler.AddSequence("https://api.curseforge.com/v1/mods/1472108/files/7755708",
                () => JsonResponse(new JsonObject { ["data"] = metadata.DeepClone() }.ToJsonString()));
            handler.AddSequence("https://edge.forgecdn.net/files/7755/708/fallback.jar", () => failure switch
            {
                "404" or "explicit" => new HttpResponseMessage(HttpStatusCode.NotFound),
                "403" => new HttpResponseMessage(HttpStatusCode.Forbidden),
                "timeout" => throw new TaskCanceledException("simulated timeout"),
                "hash" => new HttpResponseMessage(HttpStatusCode.OK) { Content = new ByteArrayContent(Encoding.UTF8.GetBytes("wrong-cdn-file")) },
                _ => new HttpResponseMessage(HttpStatusCode.OK) { Content = new ByteArrayContent(new byte[] { 1 }) }
            });
            handler.Add("https://mediafiles.forgecdn.net/files/7755/708/fallback.jar", bytes);
            using var http = new HttpClient(handler);
            ModpackInstallResult result = await InstallCurseForgeFileAsync(work, http);
            Assert.Equal("valid-cdn-file", await File.ReadAllTextAsync(Path.Combine(result.GameDirectory, "mods", "fallback.jar")), failure);
            Assert.Equal(3, handler.Requests.Count, "失败后应使用下一个官方 CDN");
            Assert.True(handler.AuthenticatedRequests.All(request => request.ApiKey == "test-api-key"));
        }
    }

    private static async Task RejectCurseForgeFileMetadataAsync()
    {
        byte[] bytes = Encoding.UTF8.GetBytes("expected-bytes");
        var mutations = new Action<JsonObject>[]
        {
            data => data.Remove("fileName"),
            data => data["fileName"] = "../escape.jar",
            data => data.Remove("fileLength"),
            data => data["fileLength"] = -1,
            data => data["hashes"] = new JsonArray(),
            data => data["downloadUrl"] = "https://example.test/file.jar",
            data => data["downloadUrl"] = "http://edge.forgecdn.net/files/file.jar",
            data => data["downloadUrl"] = "https://edge.forgecdn.net.example.test/file.jar",
            data => data["downloadUrl"] = "https://user@edge.forgecdn.net/file.jar",
            data => data["downloadUrl"] = "https://edge.forgecdn.net:444/file.jar"
        };
        foreach (var mutate in mutations)
        {
            using var work = TestWork.Create();
            JsonObject metadata = CurseForgeFileMetadata("test.jar", bytes, null);
            mutate(metadata);
            var handler = new FakeHttpMessageHandler();
            handler.SetFallback(_ => JsonResponse(new JsonObject { ["data"] = metadata.DeepClone() }.ToJsonString()));
            using var http = new HttpClient(handler);
            await Assert.ThrowsAsync<InvalidDataException>(() => InstallCurseForgeFileAsync(work, http), "信息不全或不安全的文件不得下载");
            Assert.Equal(1, handler.Requests.Count, "元数据无效时不得发送任何 CDN 请求");
            Assert.False(File.Exists(work.Path("mc", "launcher_profiles.json")), "失败时不得发布整合包实例");
        }
    }

    private static async Task CurseForgeDownloadErrorsAsync()
    {
        foreach (var status in new[] { HttpStatusCode.Unauthorized, HttpStatusCode.Forbidden, HttpStatusCode.NotFound })
        {
            using var work = TestWork.Create();
            var handler = new FakeHttpMessageHandler();
            handler.SetFallback(_ => new HttpResponseMessage(status));
            using var http = new HttpClient(handler);
            Exception? failure = null;
            try { await InstallCurseForgeFileAsync(work, http); }
            catch (Exception ex) { failure = ex; }
            Assert.True(failure is not null && failure.Message.Contains("1472108/7755708"), "API 错误应包含对应文件 ID");
            Assert.True(failure!.Message.Contains(status == HttpStatusCode.NotFound ? "404" : "密钥"), "API 错误应明确状态或密钥问题");
            Assert.Equal(1, handler.Requests.Count, "API 错误不得退回猜测下载");
        }
        foreach (string failureKind in new[] { "404", "403", "401", "hash" })
        {
            using var work = TestWork.Create();
            var handler = new FakeHttpMessageHandler();
            JsonObject metadata = CurseForgeFileMetadata("unavailable.jar", Encoding.UTF8.GetBytes("expected"), null);
            handler.AddSequence("https://api.curseforge.com/v1/mods/1472108/files/7755708",
                () => JsonResponse(new JsonObject { ["data"] = metadata.DeepClone() }.ToJsonString()));
            handler.SetFallback(request => failureKind == "hash"
                ? new HttpResponseMessage(HttpStatusCode.OK) { Content = new ByteArrayContent(Encoding.UTF8.GetBytes("bad-hash")) }
                : new HttpResponseMessage(request.RequestUri!.Host == "edge.forgecdn.net" ? failureKind switch
                {
                    "401" => HttpStatusCode.Unauthorized,
                    "403" => HttpStatusCode.Forbidden,
                    _ => HttpStatusCode.NotFound
                } : HttpStatusCode.NotFound));
            using var http = new HttpClient(handler);
            Exception? failure = null;
            try { await InstallCurseForgeFileAsync(work, http); }
            catch (Exception ex) { failure = ex; }
            Assert.True(failure is not null && failure.Message.Contains("1472108/7755708"));
            Assert.True(failure!.Message.Contains(failureKind is "401" or "403" ? failureKind : "下载"), "CDN 拒绝访问不得被后续 404 掩盖");
            Assert.Equal(4, handler.Requests.Count, "所有候选失败时应完整尝试官方 CDN");
            Assert.False(File.Exists(work.Path("mc", "launcher_profiles.json")), "未通过校验不得发布实例");
            Assert.False(Directory.EnumerateFiles(work.Path("mc"), "*.download", SearchOption.AllDirectories).Any());
        }
    }

    private static JsonObject CurseForgeFileMetadata(string name, byte[] bytes, string? downloadUrl) => new()
    {
        ["fileName"] = name,
        ["fileLength"] = bytes.Length,
        ["downloadUrl"] = downloadUrl,
        ["hashes"] = new JsonArray(new JsonObject
        {
            ["algo"] = 1,
            ["value"] = Convert.ToHexString(SHA1.HashData(bytes)).ToLowerInvariant()
        })
    };

    private static async Task<ModpackInstallResult> InstallCurseForgeFileAsync(TestWork work, HttpClient http,
        long fileId = 7755708, List<string>? messages = null)
    {
        string zip = work.Path("download.zip");
        string mcDir = work.Path("mc");
        await CreateCurseForgePackAsync(zip, "Download Test", "1", "1.20.1", "",
            new[] { (1472108L, fileId, true) });
        return await ModpackInstaller.InstallAsync(zip, mcDir, (_, message) => messages?.Add(message),
            (mc, loader, version, _) =>
            {
                WriteInstalled(mcDir, mc, loader, version);
                return Task.CompletedTask;
            }, httpClient: http, curseForgeApiKey: "test-api-key");
    }

    private static async Task CurseForgeZipMetadataFallbackAsync()
    {
        using var work = TestWork.Create();
        var cases = new[]
        {
            new JsonObject(),
            new JsonObject { ["name"] = null, ["version"] = null },
            new JsonObject { ["name"] = "", ["version"] = "" },
            new JsonObject { ["name"] = " \t ", ["version"] = " \r\n " },
            new JsonObject { ["name"] = "  Example Pack  " },
            new JsonObject { ["version"] = "  2.0  " },
            new JsonObject { ["name"] = "  Example Pack  ", ["version"] = "  2.0  " }
        };
        var handler = new FakeHttpMessageHandler();
        using var http = new HttpClient(handler);
        int callbacks = 0;
        for (int i = 0; i < cases.Length; i++)
        {
            string zip = work.Path($"本地整合包-{i}.ZIP");
            var manifest = new JsonObject
            {
                ["manifestType"] = "minecraftModpack",
                ["manifestVersion"] = 1,
                ["minecraft"] = new JsonObject
                {
                    ["version"] = "1.20.1",
                    ["modLoaders"] = new JsonArray(new JsonObject { ["id"] = "fabric-0.16.10", ["primary"] = true })
                },
                ["files"] = new JsonArray()
            };
            foreach (var (key, value) in cases[i]) manifest[key] = value?.DeepClone();
            await CreateRawPackAsync(zip, "manifest.json", Encoding.UTF8.GetBytes(manifest.ToJsonString()));
            string mcDir = work.Path($"mc-{i}");
            var messages = new List<string>();
            ModpackInstallResult result = await ModpackInstaller.InstallAsync(zip, mcDir,
                (_, message) => messages.Add(message), (mc, loader, version, _) =>
                {
                    callbacks++;
                    Assert.Equal("1.20.1", mc);
                    Assert.Equal("Fabric", loader);
                    Assert.Equal("0.16.10", version);
                    WriteInstalled(mcDir, mc, loader, version);
                    return Task.CompletedTask;
                }, httpClient: http, curseForgeApiKey: "test-api-key");

            string expectedName = i is 4 or 6 ? "Example Pack" : $"本地整合包-{i}";
            Assert.Equal(expectedName, result.Name);
            if (i is 5 or 6)
                Assert.Equal("2.0", result.Version, "显式整合包版本必须保留");
            else
                Assert.True(result.Version.StartsWith("local-", StringComparison.Ordinal) && result.Version.Length > 6,
                    "缺失版本必须生成本地内容标识");
            Assert.Equal(0, result.FileCount);
            Assert.True(messages.Any(m => m.Contains("清单未指定")) == (i != 6), "回退信息应写入安装日志");
            JsonObject metadata = JsonNode.Parse(await File.ReadAllTextAsync(Path.Combine(result.GameDirectory, "qmcd.modpack.json")))!.AsObject();
            Assert.Equal(result.Name, metadata["name"]!.GetValue<string>());
            Assert.Equal(result.Version, metadata["versionId"]!.GetValue<string>());
            JsonObject launcher = JsonNode.Parse(await File.ReadAllTextAsync(Path.Combine(mcDir, "launcher_profiles.json")))!.AsObject();
            JsonNode profile = launcher["profiles"]![result.VersionId]!;
            Assert.Equal($"{result.Name} {result.Version}", profile["name"]!.GetValue<string>());
            Assert.Equal(result.VersionId, profile["lastVersionId"]!.GetValue<string>());
            Assert.Equal(result.GameDirectory, profile["gameDir"]!.GetValue<string>());
        }
        Assert.Equal(cases.Length, callbacks);
        Assert.Equal(0, handler.Requests.Count, "空文件清单无需请求 CurseForge API");
    }

    private static async Task CurseForgeZipLocalIdentityAsync()
    {
        using var work = TestWork.Create();
        string firstZip = work.Path("first.zip");
        string secondZip = work.Path("second.zip");
        var overrides = new Dictionary<string, byte[]> { ["config/local.txt"] = Encoding.UTF8.GetBytes("first") };
        await CreateCurseForgePackAsync(firstZip, "Local Pack", "", "1.20.1", "",
            Array.Empty<(long, long, bool)>(), overrides);
        overrides["config/local.txt"] = Encoding.UTF8.GetBytes("second");
        await CreateCurseForgePackAsync(secondZip, "Local Pack", "", "1.20.1", "",
            Array.Empty<(long, long, bool)>(), overrides);
        string mcDir = work.Path("mc");
        using var http = new HttpClient(new FakeHttpMessageHandler());
        Task<ModpackInstallResult> InstallLocalAsync(string zip) => ModpackInstaller.InstallAsync(zip, mcDir,
            (_, _) => { }, (mc, loader, version, _) =>
            {
                WriteInstalled(mcDir, mc, loader, version);
                return Task.CompletedTask;
            }, httpClient: http, curseForgeApiKey: "test-api-key");

        ModpackInstallResult first = await InstallLocalAsync(firstZip);
        ModpackInstallResult repeat = await InstallLocalAsync(firstZip);
        ModpackInstallResult second = await InstallLocalAsync(secondZip);
        Assert.Equal(first.Version, repeat.Version, "重复导入同一 ZIP 应生成相同本地版本");
        Assert.Equal(first.VersionId, repeat.VersionId, "重复导入同一 ZIP 应复用实例");
        Assert.False(first.Version == second.Version, "即使清单相同，覆盖文件不同也应生成不同本地版本");
        Assert.False(first.VersionId == second.VersionId, "不同的无版本包不得覆盖同一实例");
        Assert.Equal("first", await File.ReadAllTextAsync(Path.Combine(first.GameDirectory, "config", "local.txt")));
        Assert.Equal("second", await File.ReadAllTextAsync(Path.Combine(second.GameDirectory, "config", "local.txt")));
    }

    private static async Task RejectCurseForgeZipAsync()
    {
        using var work = TestWork.Create();
        string zip = work.Path("curseforge-invalid.zip");
        await CreateCurseForgePackAsync(zip, "Invalid", "1", "1.20.1", "", Array.Empty<(long, long, bool)>(),
            new Dictionary<string, byte[]> { ["../escape.txt"] = Encoding.UTF8.GetBytes("must-not-escape") });
        string mcDir = work.Path("invalid-mc");
        var handler = new FakeHttpMessageHandler();
        using var http = new HttpClient(handler);
        int callbacks = 0;

        await Assert.ThrowsAsync<InvalidOperationException>(() => ModpackInstaller.InstallAsync(zip, mcDir,
            (_, _) => { }, (_, _, _, _) => { callbacks++; return Task.CompletedTask; },
            httpClient: http, curseForgeApiKey: ""), "missing key must be rejected");
        Assert.Equal(0, callbacks);
        Assert.Equal(0, handler.Requests.Count);

        await Assert.ThrowsAsync<InvalidDataException>(() => ModpackInstaller.InstallAsync(zip, mcDir,
            (_, _) => { }, (_, _, _, _) => { callbacks++; return Task.CompletedTask; },
            httpClient: http, curseForgeApiKey: "test-api-key"), "traversal override must be rejected");
        Assert.Equal(0, callbacks, "unsafe archive must be rejected before installing Minecraft");
        Assert.False(File.Exists(work.Path("escape.txt")), "override traversal must not write outside the instance");

        var invalidManifests = new[]
        {
            """{"manifestType":"minecraftModpack","manifestVersion":1,"minecraft":{"version":"1.20.1"}}""",
            """{"manifestType":"minecraftModpack","manifestVersion":1,"minecraft":{"version":" "},"files":[]}""",
            """{"manifestType":"minecraftModpack","manifestVersion":1,"minecraft":{"version":"1.20.1","modLoaders":[{"id":"unsupported-1","primary":true}]},"files":[]}""",
            """{"manifestType":"minecraftModpack","manifestVersion":1,"minecraft":{"version":"1.20.1"},"files":[{"projectID":0,"fileID":456}]}"""
        };
        for (int i = 0; i < invalidManifests.Length; i++)
        {
            string invalidZip = work.Path($"invalid-metadata-{i}.zip");
            await CreateRawPackAsync(invalidZip, "manifest.json", Encoding.UTF8.GetBytes(invalidManifests[i]));
            await Assert.ThrowsAsync<Exception>(() => ModpackInstaller.InstallAsync(invalidZip, mcDir,
                (_, _) => { }, (_, _, _, _) => { callbacks++; return Task.CompletedTask; },
                httpClient: http, curseForgeApiKey: "test-api-key"), "展示信息回退不能放过无效安装数据");
        }
        Assert.Equal(0, callbacks, "无效清单不得触发游戏或加载器安装");
        Assert.Equal(0, handler.Requests.Count, "无效清单不得访问 API");
    }

    private static async Task FallbackAndReuseAsync()
    {
        using var work = TestWork.Create();
        string mcDir = work.Path("mc");
        byte[] expected = Encoding.UTF8.GetBytes("fallback-good");
        byte[] wrong = Encoding.UTF8.GetBytes("fallback-bad");
        string pack = work.Path("fallback.mrpack");
        await CreatePackAsync(pack, "Fallback", "1", "1.20.1", "forge", "47.2.0",
            new[] { PackFile.For("mods/fallback.jar", expected, "https://cdn.test/bad.jar", "https://cdn.test/good.jar", sha1: true) });
        var handler = new FakeHttpMessageHandler();
        handler.Add("https://cdn.test/bad.jar", wrong);
        handler.Add("https://cdn.test/good.jar", expected);
        using var client = new HttpClient(handler);
        int callbackCount = 0;
        ModpackInstallResult first = await InstallAsync(pack, mcDir, client, (dir, mc, loader, version, report) =>
        {
            callbackCount++;
            return Task.CompletedTask;
        }, createInstalled: true);
        int requestCount = handler.Requests.Count;
        int instanceCount = Directory.Exists(Path.Combine(mcDir, "versions"))
            ? Directory.EnumerateDirectories(Path.Combine(mcDir, "versions"), "qmcd-*", SearchOption.TopDirectoryOnly).Count() : 0;
        ModpackInstallResult second = await InstallAsync(pack, mcDir, client, (dir, mc, loader, version, report) =>
        {
            callbackCount++;
            return Task.CompletedTask;
        }, createInstalled: true);
        Assert.Equal(first.VersionId, second.VersionId);
        Assert.Equal(requestCount, handler.Requests.Count);
        Assert.Equal(instanceCount, Directory.EnumerateDirectories(Path.Combine(mcDir, "versions"), "qmcd-*", SearchOption.TopDirectoryOnly).Count());
        Assert.Equal(2, callbackCount);
        Assert.Equal("fallback-good", await File.ReadAllTextAsync(Path.Combine(second.GameDirectory, "mods", "fallback.jar")));
    }

    private static async Task DownloadVerificationAsync()
    {
        using var work = TestWork.Create();
        var handler = new FakeHttpMessageHandler();
        using var client = new HttpClient(handler);
        string target = work.Path("download", "file.bin");
        Directory.CreateDirectory(Path.GetDirectoryName(target)!);
        await File.WriteAllTextAsync(target, "old-content");

        byte[] sha1Bytes = Encoding.UTF8.GetBytes("sha1-content");
        handler.Add("https://cdn.test/sha1", sha1Bytes);
        bool sha1 = await ModInstaller.DownloadAndVerifyAsync("https://cdn.test/sha1", target,
            Convert.ToHexString(SHA1.HashData(sha1Bytes)), httpClient: client, expectedSize: sha1Bytes.Length);
        Assert.True(sha1);
        Assert.Equal("sha1-content", await File.ReadAllTextAsync(target));

        byte[] sha512Bytes = Encoding.UTF8.GetBytes("sha512-content");
        handler.Add("https://cdn.test/sha512", sha512Bytes);
        bool sha512 = await ModInstaller.DownloadAndVerifyAsync("https://cdn.test/sha512", target,
            Convert.ToHexString(SHA512.HashData(sha512Bytes)), httpClient: client, expectedSize: sha512Bytes.Length);
        Assert.True(sha512);
        Assert.Equal("sha512-content", await File.ReadAllTextAsync(target));

        handler.Add("https://cdn.test/badhash", Encoding.UTF8.GetBytes("new-but-invalid"));
        bool badHash = await ModInstaller.DownloadAndVerifyAsync("https://cdn.test/badhash", target,
            Convert.ToHexString(SHA1.HashData(Encoding.UTF8.GetBytes("not-the-response"))), httpClient: client);
        Assert.False(badHash);
        Assert.Equal("sha512-content", await File.ReadAllTextAsync(target));

        handler.Add("https://cdn.test/badsize", Encoding.UTF8.GetBytes("short"));
        bool badSize = await ModInstaller.DownloadAndVerifyAsync("https://cdn.test/badsize", target,
            expectedHash: null, httpClient: client, expectedSize: 999);
        Assert.False(badSize);
        Assert.Equal("sha512-content", await File.ReadAllTextAsync(target));
    }

    private static async Task RejectInvalidPacksAsync()
    {
        using var work = TestWork.Create();
        string mcDir = work.Path("mc");
        var handler = new FakeHttpMessageHandler();
        using var http = new HttpClient(handler);
        int callbackCount = 0;
        async Task Reject(string path, string label)
        {
            await Assert.ThrowsAsync<Exception>(() => InstallAsync(path, mcDir, http, (dir, mc, loader, version, report) =>
            {
                callbackCount++;
                return Task.CompletedTask;
            }, createInstalled: true), label);
        }

        string badIndex = work.Path("bad-index.mrpack");
        await CreateRawPackAsync(badIndex, "MODRINTH.INDEX.JSON", Encoding.UTF8.GetBytes("{}"));
        await Reject(badIndex, "大小写/根清单必须拒绝");

        string traversal = work.Path("traversal.mrpack");
        await CreatePackAsync(traversal, "Traversal", "1", "1.20.1", "", "",
            new[] { PackFile.For("../escape.jar", Encoding.UTF8.GetBytes("x"), "https://cdn.test/x") });
        await Reject(traversal, "路径穿越必须拒绝");

        string multiple = work.Path("multiple.mrpack");
        await CreatePackAsync(multiple, "Multiple", "1", "1.20.1", "fabric-loader", "0.16.10",
            new[] { PackFile.For("mods/x.jar", Encoding.UTF8.GetBytes("x"), "https://cdn.test/x") },
            dependenciesOverride: new Dictionary<string, string> { ["minecraft"] = "1.20.1", ["fabric-loader"] = "0.16.10", ["forge"] = "47.2.0" });
        await Reject(multiple, "多 loader 必须拒绝");

        string unsupported = work.Path("unknown-loader.mrpack");
        await CreatePackAsync(unsupported, "Unknown", "1", "1.20.1", "", "",
            new[] { PackFile.For("mods/x.jar", Encoding.UTF8.GetBytes("x"), "https://cdn.test/x") },
            dependenciesOverride: new Dictionary<string, string> { ["minecraft"] = "1.20.1", ["mystery-loader"] = "1" });
        await Reject(unsupported, "未知 loader 必须拒绝");

        string alias = work.Path("alias-conflict.mrpack");
        string aliasName = "AliasConflict";
        string aliasVersion = "1";
        string id = GetInstanceId(aliasName, aliasVersion, new Dictionary<string, string> { ["minecraft"] = "1.20.1" });
        await CreatePackAsync(alias, aliasName, aliasVersion, "1.20.1", "", "",
            new[] { PackFile.For(id + ".json", Encoding.UTF8.GetBytes("x"), "https://cdn.test/x") });
        await Reject(alias, "实例配置路径冲突必须拒绝");
        Assert.Equal(0, callbackCount);
    }

    private static async Task RejectBadInstallerAsync()
    {
        using var work = TestWork.Create();
        var handler = new FakeHttpMessageHandler();
        using var http = new HttpClient(handler);
        string pack = work.Path("bad-installer.mrpack");
        await CreatePackAsync(pack, "Bad Installer", "1", "1.20.1", "fabric-loader", "0.16.10", Array.Empty<PackFile>());
        string mcDir = work.Path("mc");
        await Assert.ThrowsAsync<Exception>(() => InstallAsync(pack, mcDir, http,
            (dir, mc, loader, version, report) => Task.CompletedTask, createInstalled: false), "未生成版本应失败");
        Assert.False(Directory.Exists(Path.Combine(mcDir, "versions")), "失败发布不应创建实例");

        string wrongMcDir = work.Path("wrong-mc");
        await Assert.ThrowsAsync<Exception>(() => InstallAsync(pack, wrongMcDir, http,
            (dir, mc, loader, version, report) =>
            {
                WriteInstalled(wrongMcDir, "1.19.4", "Fabric", "0.16.10");
                return Task.CompletedTask;
            }, createInstalled: false), "错误 Minecraft 版本应失败");
        Assert.False(File.Exists(Path.Combine(wrongMcDir, "launcher_profiles.json")), "错误版本不得发布 profile");

        string wrongLoaderDir = work.Path("wrong-loader");
        await Assert.ThrowsAsync<Exception>(() => InstallAsync(pack, wrongLoaderDir, http,
            (dir, mc, loader, version, report) =>
            {
                WriteInstalled(wrongLoaderDir, "1.20.1", "Forge", "47.2.0");
                return Task.CompletedTask;
            }, createInstalled: false), "错误 loader 应失败");
    }

    private static async Task LightweightLoaderAsync()
    {
        using var work = TestWork.Create();
        string mcDir = work.Path("mc");
        var handler = new FakeHttpMessageHandler();
        handler.SetFallback(request =>
        {
            if (request.RequestUri?.AbsolutePath.EndsWith(".jar", StringComparison.OrdinalIgnoreCase) == true)
                return new HttpResponseMessage(HttpStatusCode.OK) { Content = new ByteArrayContent(Encoding.UTF8.GetBytes("fake-loader-library")) };
            if (request.RequestUri?.AbsoluteUri.Contains("fabric", StringComparison.OrdinalIgnoreCase) == true)
                return JsonResponse(ProfileJson("fabric-loader-0.16.10-1.20.1", "1.20.1", "Fabric", "0.16.10"));
            return JsonResponse(ProfileJson("fabric-loader-0.16.10-1.20.1", "1.20.1", "Fabric", "0.16.10"));
        });
        using var http = new HttpClient(handler);
        await InstalledVersionService.InstallLightweightLoaderAsync(mcDir, "1.20.1", "Fabric", "0.16.10", http);
        string[] jsons = Directory.GetFiles(Path.Combine(mcDir, "versions"), "*.json", SearchOption.AllDirectories);
        Assert.True(jsons.Any(path => File.ReadAllText(path).Contains("net.fabricmc:fabric-loader:0.16.10", StringComparison.Ordinal)), "Fabric profile 未保存");
        Assert.True(handler.Requests.Count > 0, "轻量 loader 未请求官方端点");

        Assert.Equal("1.20.1-47.2.0", InstalledVersionService.GetForgeArtifactVersion("1.20.1", "47.2.0"));
        Assert.Equal("1.20.1-47.2.0", InstalledVersionService.GetForgeArtifactVersion("1.20.1", "1.20.1-47.2.0"));

        string badDir = work.Path("bad");
        var badHandler = new FakeHttpMessageHandler();
        badHandler.SetFallback(_ => JsonResponse("{\"id\":\"wrong\",\"inheritsFrom\":\"9.9\",\"libraries\":[]}"));
        using var badHttp = new HttpClient(badHandler);
        await Assert.ThrowsAsync<Exception>(() => InstalledVersionService.InstallLightweightLoaderAsync(badDir, "1.20.1", "Fabric", "0.16.10", badHttp), "错误元数据应拒绝");
        Assert.False(Directory.Exists(Path.Combine(badDir, "versions")), "错误元数据不得写入版本目录");
    }

    private static async Task MissingFilesAndEmptyPacksAsync()
    {
        using var work = TestWork.Create();
        var handler = new FakeHttpMessageHandler();
        using var http = new HttpClient(handler);
        string mcDir = work.Path("mc");
        int callbackCount = 0;

        // files 字段缺失必须在安装器 callback 前拒绝，而不是把缺失当成空数组。
        string missingFiles = work.Path("missing-files.mrpack");
        await CreateRawPackAsync(missingFiles, "modrinth.index.json", Encoding.UTF8.GetBytes(
            "{\"formatVersion\":1,\"game\":\"minecraft\",\"versionId\":\"1\",\"name\":\"Missing Files\",\"dependencies\":{\"minecraft\":\"1.20.1\"}}"));
        await Assert.ThrowsAsync<Exception>(() => InstallAsync(missingFiles, mcDir, http,
            (dir, mc, loader, version, report) => { callbackCount++; return Task.CompletedTask; }, createInstalled: true), "缺少 files 字段应拒绝");
        Assert.Equal(0, callbackCount, "缺少 files 不得触发安装 callback");

        // fileSize=0 是合法的空文件；仍须下载、校验并发布到独立实例目录。
        string zeroPack = work.Path("zero.mrpack");
        await CreatePackAsync(zeroPack, "Zero", "1", "1.20.1", "", "",
            new[] { PackFile.For("mods/empty.jar", Array.Empty<byte>(), "https://cdn.test/empty") });
        handler.Add("https://cdn.test/empty", Array.Empty<byte>());
        ModpackInstallResult zero = await InstallAsync(zeroPack, work.Path("zero-mc"), http,
            (dir, mc, loader, version, report) => Task.CompletedTask, createInstalled: true);
        string emptyPath = Path.Combine(zero.GameDirectory, "mods", "empty.jar");
        Assert.True(File.Exists(emptyPath), "零字节文件应发布");
        Assert.Equal(0L, new FileInfo(emptyPath).Length);

        // 无下载文件、只有 overrides 的包也应成功，且覆盖内容写入独立 gameDir。
        string overridesPack = work.Path("overrides-only.mrpack");
        await CreatePackAsync(overridesPack, "Overrides Only", "1", "1.20.1", "", "", Array.Empty<PackFile>(),
            new Dictionary<string, byte[]> { ["overrides/config/only.txt"] = Encoding.UTF8.GetBytes("override-only") });
        ModpackInstallResult only = await InstallAsync(overridesPack, work.Path("overrides-mc"), http,
            (dir, mc, loader, version, report) => Task.CompletedTask, createInstalled: true);
        Assert.Equal(0, only.FileCount);
        Assert.Equal("override-only", await File.ReadAllTextAsync(Path.Combine(only.GameDirectory, "config", "only.txt")));

        // 旧 Forge 分支后缀应保留，Maven 坐标仍需要 Minecraft 前缀；完整坐标不得重复添加前缀。
        // 官方坐标示例：https://files.minecraftforge.net/net/minecraftforge/forge/index_1.7.10.html
        Assert.Equal("1.7.10-10.13.4.1614", InstalledVersionService.GetForgeArtifactVersion("1.7.10", "10.13.4.1614"));
        Assert.Equal("1.7.10-10.13.4.1614-1.7.10", InstalledVersionService.GetForgeArtifactVersion("1.7.10", "10.13.4.1614-1.7.10"));
        Assert.Equal("1.7.10-10.13.4.1614-1.7.10", InstalledVersionService.GetForgeArtifactVersion("1.7.10", "1.7.10-10.13.4.1614-1.7.10"));
        Assert.Equal("1.7.10-10.13.4.1614-1.7.10-beta", InstalledVersionService.GetForgeArtifactVersion("1.7.10", "10.13.4.1614-1.7.10-beta"));
    }

    private static async Task LoaderCoordinateMatrixAsync()
    {
        var cases = new[]
        {
            (Key: "fabric-loader", Name: "Fabric", Version: "0.16.10", Coordinate: "net.fabricmc:fabric-loader:0.16.10"),
            (Key: "forge", Name: "Forge", Version: "47.2.0", Coordinate: "net.minecraftforge:forge:1.20.1-47.2.0"),
            (Key: "neoforge", Name: "NeoForge", Version: "21.1.172", Coordinate: "net.neoforged:neoforge:21.1.172"),
            (Key: "quilt-loader", Name: "Quilt", Version: "0.28.1", Coordinate: "org.quiltmc:quilt-loader:0.28.1")
        };
        foreach (var item in cases)
        {
            using var work = TestWork.Create();
            string pack = work.Path(item.Name + ".mrpack");
            await CreatePackAsync(pack, item.Name + " Pack", "1", "1.20.1", item.Key, item.Version, Array.Empty<PackFile>());
            using var http = new HttpClient(new FakeHttpMessageHandler());
            ModpackInstallResult result = await InstallAsync(pack, work.Path("mc"), http,
                (dir, mc, loader, version, report) => Task.CompletedTask, createInstalled: true);
            JsonObject profile = JsonNode.Parse(await File.ReadAllTextAsync(Path.Combine(result.GameDirectory, result.VersionId + ".json")))!.AsObject();
            Assert.Equal(result.VersionId, profile["id"]!.GetValue<string>());
            Assert.True(profile["mainClass"] is not null && !string.IsNullOrWhiteSpace(profile["mainClass"]!.GetValue<string>()), item.Name + " mainClass 缺失");
            Assert.True(profile["libraries"]!.AsArray().Any(x => x!["name"]!.GetValue<string>() == item.Coordinate), item.Name + " loader library 坐标不精确");
        }
    }

    private static Task GameDirectoryLayoutAsync()
    {
        using var work = TestWork.Create();

        // 普通文件夹：在下面创建 .minecraft
        string plain = work.Path("Games");
        Directory.CreateDirectory(plain);
        Assert.Equal(Path.Combine(plain, ".minecraft"), GameDirectoryLayout.Resolve(plain));

        // 官方 .minecraft 目录：直接使用
        string dotMinecraft = work.Path(".minecraft");
        Assert.Equal(dotMinecraft, GameDirectoryLayout.Resolve(dotMinecraft));

        // XFMCL 默认游戏目录 ...\XFMCL\minecraft：直接使用，不再嵌套 .minecraft
        string xfmclRoot = work.Path("XFMCL", "minecraft");
        Assert.Equal(xfmclRoot, GameDirectoryLayout.Resolve(xfmclRoot));
        Assert.False(Directory.Exists(Path.Combine(xfmclRoot, ".minecraft")), "XFMCL 目录不应被再嵌套 .minecraft");

        // 名字不带 minecraft、但已包含 versions 的启动器根目录：直接使用
        string customRoot = work.Path("my-game");
        Directory.CreateDirectory(Path.Combine(customRoot, "versions"));
        Assert.Equal(customRoot, GameDirectoryLayout.Resolve(customRoot));
        Assert.True(GameDirectoryLayout.HasGameFiles(customRoot), "包含 versions 的目录应识别为游戏根目录");
        return Task.CompletedTask;
    }

    private static Task NeoForgePrefixAsync()
    {
        Assert.Equal("20.2.", LoaderVersionChecker.GetNeoForgeVersionPrefix("1.20.2"));
        Assert.Equal("21.0.", LoaderVersionChecker.GetNeoForgeVersionPrefix("1.21"));
        Assert.Equal("21.1.", LoaderVersionChecker.GetNeoForgeVersionPrefix("1.21.1"));
        Assert.Equal("26.1.", LoaderVersionChecker.GetNeoForgeVersionPrefix("26.1"));
        Assert.Equal("26.1.1.", LoaderVersionChecker.GetNeoForgeVersionPrefix("26.1.1"));
        Assert.Equal("", LoaderVersionChecker.GetNeoForgeVersionPrefix("25w14a"));
        return Task.CompletedTask;
    }

    private static Task NeoForgeVersionOrderingAsync()
    {
        Assert.True(LoaderVersionChecker.CompareLoaderVersions("21.1.99", "21.1.172") < 0, "版本号必须按数字比较");
        Assert.True(LoaderVersionChecker.CompareLoaderVersions("47.2.0", "47.10.0") < 0, "版本号必须按数字比较");
        Assert.True(LoaderVersionChecker.CompareLoaderVersions("21.0.99-beta", "21.0.99") < 0, "预发布版本应低于同号正式版");
        Assert.True(LoaderVersionChecker.CompareLoaderVersions("1.2.1", "1.2") > 0, "多出的数字段应视为更大的版本");
        Assert.Equal("47.10.0,47.2.0,47.1.9", string.Join(",", LoaderVersionChecker.SortLoaderVersions(new[] { "47.2.0", "47.10.0", "47.1.9" })));
        var legacy = LoaderVersionChecker.NormalizeNeoForge1201Versions(new[]
        {
            "1.20.1-47.1.7", "47.1.5", "1.20.1-47.1.106", "47.1.99", "1.20.1-47.1.99", "1.20.1-47.1.8"
        });
        Assert.Equal("47.1.106,47.1.99,47.1.8,47.1.7,47.1.5", string.Join(",", legacy));
        return Task.CompletedTask;
    }

    private static async Task<ModpackInstallResult> InstallAsync(string pack, string mcDir, HttpClient http,
        Func<string, string, string, string, Action<int, string>, Task> callback, bool createInstalled)
    {
        Func<string, string, string, Action<int, string>, Task> actual = async (mc, loader, version, report) =>
        {
            await callback(mcDir, mc, loader, version, report);
            if (createInstalled) WriteInstalled(mcDir, mc, loader, version);
        };
        return await ModpackInstaller.InstallAsync(pack, mcDir, (_, _) => { }, actual, null, http);
    }

    private static void WriteInstalled(string mcDir, string minecraft, string loader, string loaderVersion)
    {
        Directory.CreateDirectory(Path.Combine(mcDir, "versions"));
        string vanilla = minecraft;
        WriteVersion(mcDir, vanilla, minecraft, "", "", includeLoader: false);
        if (string.IsNullOrEmpty(loader)) return;
        string id = $"{minecraft}-{loader.ToLowerInvariant()}-{loaderVersion}";
        WriteVersion(mcDir, id, minecraft, loader, loaderVersion, includeLoader: true);
    }

    private static void WriteVersion(string mcDir, string id, string minecraft, string loader, string loaderVersion, bool includeLoader)
    {
        string dir = Path.Combine(mcDir, "versions", id);
        Directory.CreateDirectory(dir);
        var libraries = new JsonArray();
        if (includeLoader)
        {
            string coordinate = loader switch
            {
                "Fabric" => $"net.fabricmc:fabric-loader:{loaderVersion}",
                "Forge" => $"net.minecraftforge:forge:{InstalledVersionService.GetForgeArtifactVersion(minecraft, loaderVersion)}",
                "NeoForge" => $"net.neoforged:neoforge:{loaderVersion}",
                "Quilt" => $"org.quiltmc:quilt-loader:{loaderVersion}",
                _ => "unknown:loader:0"
            };
            libraries.Add(new JsonObject { ["name"] = coordinate });
        }
        var json = new JsonObject
        {
            ["id"] = id,
            ["inheritsFrom"] = includeLoader ? minecraft : null,
            ["mainClass"] = includeLoader ? LoaderMainClass(loader) : "net.minecraft.client.main.Main",
            ["libraries"] = libraries
        };
        File.WriteAllText(Path.Combine(dir, id + ".json"), json.ToJsonString());
    }

    private static string LoaderMainClass(string loader) => loader switch
    {
        "Fabric" => "net.fabricmc.loader.impl.launch.knot.KnotClient",
        "Forge" => "cpw.mods.bootstraplauncher.BootstrapLauncher",
        "NeoForge" => "net.neoforged.fml.loading.targets.CommonClientLaunchHandler",
        "Quilt" => "org.quiltmc.loader.impl.launch.knot.KnotClient",
        _ => "loader.Main"
    };

    private static string ProfileJson(string id, string minecraft, string loader, string version)
    {
        string coordinate = loader switch
        {
            "Fabric" => $"net.fabricmc:fabric-loader:{version}",
            "Forge" => $"net.minecraftforge:forge:{InstalledVersionService.GetForgeArtifactVersion(minecraft, version)}",
            "NeoForge" => $"net.neoforged:neoforge:{version}",
            "Quilt" => $"org.quiltmc:quilt-loader:{version}",
            _ => "unknown:loader:0"
        };
        return new JsonObject
        {
            ["id"] = id,
            ["inheritsFrom"] = minecraft,
            ["mainClass"] = LoaderMainClass(loader),
            ["libraries"] = new JsonArray(new JsonObject { ["name"] = coordinate })
        }.ToJsonString();
    }

    private static async Task CreateCurseForgePackAsync(string path, string name, string version, string minecraft,
        string loaderId, IEnumerable<(long ProjectId, long FileId, bool Required)> files,
        Dictionary<string, byte[]>? overrides = null)
    {
        var manifestFiles = files.Select(file => new
        {
            projectID = file.ProjectId,
            fileID = file.FileId,
            required = file.Required
        }).ToArray();
        object[] modLoaders = string.IsNullOrWhiteSpace(loaderId)
            ? Array.Empty<object>()
            : new object[] { new { id = loaderId, primary = true } };
        var manifest = new
        {
            manifestType = "minecraftModpack",
            manifestVersion = 1,
            name,
            version,
            author = "test",
            files = manifestFiles,
            minecraft = new { version = minecraft, modLoaders },
            overrides = "overrides"
        };
        using var stream = File.Create(path);
        using var archive = new ZipArchive(stream, ZipArchiveMode.Create);
        var manifestEntry = archive.CreateEntry("manifest.json");
        await using (var writer = new StreamWriter(manifestEntry.Open(), Encoding.UTF8))
            await writer.WriteAsync(JsonSerializer.Serialize(manifest));
        if (overrides is not null)
        {
            foreach (var (relative, content) in overrides)
            {
                var entry = archive.CreateEntry("overrides/" + relative.Replace('\\', '/'));
                await using var output = entry.Open();
                await output.WriteAsync(content);
            }
        }
    }

    private static async Task CreatePackAsync(string path, string name, string versionId, string minecraft,
        string loaderKey, string loaderVersion, IEnumerable<PackFile> files,
        Dictionary<string, byte[]>? overrides = null, Dictionary<string, string>? dependenciesOverride = null)
    {
        var deps = dependenciesOverride ?? new Dictionary<string, string> { ["minecraft"] = minecraft };
        if (dependenciesOverride is null && !string.IsNullOrWhiteSpace(loaderKey)) deps[loaderKey] = loaderVersion;
        var entries = files.Select(file => new
        {
            path = file.Path,
            hashes = file.Hashes,
            downloads = file.Downloads,
            fileSize = file.FileSize,
            env = file.Unsupported ? new { client = "unsupported", server = "required" } : null
        });
        var index = new { formatVersion = 1, game = "minecraft", versionId, name, dependencies = deps, files = entries };
        using var stream = File.Create(path);
        using var archive = new ZipArchive(stream, ZipArchiveMode.Create);
        var indexEntry = archive.CreateEntry("modrinth.index.json");
        await using (var writer = new StreamWriter(indexEntry.Open(), Encoding.UTF8))
            await writer.WriteAsync(JsonSerializer.Serialize(index));
        foreach (var file in files)
        {
            if (file.Content is null) continue;
            var marker = archive.CreateEntry("_payload/" + file.Path.Replace('\\', '/'));
            await using var output = marker.Open();
            await output.WriteAsync(file.Content);
        }
        if (overrides is not null)
        {
            foreach (var (relative, content) in overrides)
            {
                var entry = archive.CreateEntry(relative.Replace('\\', '/'));
                await using var output = entry.Open();
                await output.WriteAsync(content);
            }
        }
    }

    private static async Task CreateRawPackAsync(string path, string indexName, byte[] index)
    {
        using var stream = File.Create(path);
        using var archive = new ZipArchive(stream, ZipArchiveMode.Create);
        var entry = archive.CreateEntry(indexName);
        await using var output = entry.Open();
        await output.WriteAsync(index);
    }

    private static string GetInstanceId(string name, string version, Dictionary<string, string> deps)
    {
        string identity = JsonSerializer.Serialize(new
        {
            Name = name,
            VersionId = version,
            Dependencies = deps.OrderBy(pair => pair.Key, StringComparer.Ordinal)
        });
        string hash = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(identity)))[..12].ToLowerInvariant();
        string safe = new(name.Select(c => char.IsAsciiLetterOrDigit(c) || c == '-' ? c : '_').Take(40).ToArray());
        return $"qmcd-{safe}-{hash}";
    }

    private static HttpResponseMessage JsonResponse(string json) => new(HttpStatusCode.OK)
    {
        Content = new StringContent(json, Encoding.UTF8, "application/json")
    };

    private sealed record PackFile(string Path, byte[]? Content, Dictionary<string, string> Hashes, List<string> Downloads, long FileSize, bool Unsupported)
    {
        public static PackFile For(string path, byte[] bytes, string url, string? fallback = null, bool sha1 = false, bool sha512 = false, bool unsupported = false)
        {
            var hashes = new Dictionary<string, string>();
            if (sha512) hashes["sha512"] = Convert.ToHexString(SHA512.HashData(bytes)).ToLowerInvariant();
            else if (sha1 || !sha512) hashes["sha1"] = Convert.ToHexString(SHA1.HashData(bytes)).ToLowerInvariant();
            return new(path, bytes, hashes, new[] { url }.Concat(fallback is null ? Array.Empty<string>() : new[] { fallback }).ToList(), bytes.Length, unsupported);
        }
    }

    private sealed class FakeHttpMessageHandler : HttpMessageHandler
    {
        private readonly Dictionary<string, Queue<Func<HttpRequestMessage, HttpResponseMessage>>> _routes = new(StringComparer.OrdinalIgnoreCase);
        private Func<HttpRequestMessage, HttpResponseMessage>? _fallback;
        public ConcurrentBag<Uri> Requests { get; } = new();
        public ConcurrentBag<(Uri Uri, string? ApiKey)> AuthenticatedRequests { get; } = new();

        public void Add(string url, byte[] bytes) => AddSequence(url, () => new HttpResponseMessage(HttpStatusCode.OK) { Content = new ByteArrayContent(bytes) });
        public void AddSequence(string url, params Func<HttpResponseMessage>[] responses)
        {
            _routes[url] = new Queue<Func<HttpRequestMessage, HttpResponseMessage>>(responses.Select(factory => new Func<HttpRequestMessage, HttpResponseMessage>(_ => factory())));
        }
        public void SetFallback(Func<HttpRequestMessage, HttpResponseMessage> fallback) => _fallback = fallback;
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Requests.Add(request.RequestUri!);
            string? apiKey = request.Headers.TryGetValues("x-api-key", out var values) ? values.FirstOrDefault() : null;
            AuthenticatedRequests.Add((request.RequestUri!, apiKey));
            if (_routes.TryGetValue(request.RequestUri!.AbsoluteUri, out var route) && route.Count > 0)
                return Task.FromResult(route.Count == 1 ? route.Peek()(request) : route.Dequeue()(request));
            if (_fallback is not null) return Task.FromResult(_fallback(request));
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.NotFound));
        }
    }

    private sealed class TestWork : IDisposable
    {
        public string Root { get; }
        private TestWork(string root) => Root = root;
        public static TestWork Create()
        {
            string? root = FindWorkspace(Directory.GetCurrentDirectory()) ?? FindWorkspace(AppContext.BaseDirectory);
            if (root is null) throw new InvalidOperationException("无法定位工作区");
            string path = System.IO.Path.Combine(root, "tests", "QuickMinecraftDownloader.Tests", "artifacts", Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(path);
            return new TestWork(path);
        }
        public string Path(params string[] parts) => System.IO.Path.Combine(new[] { Root }.Concat(parts).ToArray());
        public void Dispose()
        {
            try { if (Directory.Exists(Root)) Directory.Delete(Root, true); }
            catch { }
        }
        private static string? FindWorkspace(string start)
        {
            var dir = new DirectoryInfo(start);
            while (dir is not null)
            {
                if (File.Exists(System.IO.Path.Combine(dir.FullName, "QuickMinecraftDownloader", "QuickMinecraftDownloader.csproj"))) return dir.FullName;
                dir = dir.Parent;
            }
            return null;
        }
    }

    private static class Assert
    {
        public static void True(bool value, string message = "断言失败") { if (!value) throw new InvalidOperationException(message); }
        public static void False(bool value, string message = "断言失败") => True(!value, message);
        public static void Equal<T>(T expected, T actual, string? message = null)
        {
            if (!EqualityComparer<T>.Default.Equals(expected, actual)) throw new InvalidOperationException(message ?? $"期望 {expected}，实际 {actual}");
        }
        public static async Task ThrowsAsync<T>(Func<Task> action, string message) where T : Exception
        {
            try { await action(); }
            catch (T) { return; }
            catch (Exception ex) { throw new InvalidOperationException($"{message}（异常类型 {ex.GetType().Name}）", ex); }
            throw new InvalidOperationException(message);
        }
    }
}
