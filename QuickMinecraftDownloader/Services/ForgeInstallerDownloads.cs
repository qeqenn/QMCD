using System.IO.Compression;
using System.Net.Http;
using System.Security.Cryptography;
using System.Text.Json;

namespace QuickMinecraftDownloader.Services;

internal static class ForgeInstallerDownloads
{
    private const long MinimumParallelLibrarySize = 4 * 1024 * 1024;
    private static readonly HttpClient Http = new(new HttpResponseTimeoutHandler(
        new SocketsHttpHandler { ConnectTimeout = TimeSpan.FromSeconds(8) }, TimeSpan.FromSeconds(8)));

    internal static async Task DownloadAsync(
        string loaderName, Func<string, string[]> getUrls, string url, string destination, string? sha1 = null, long? size = null,
        Action<long, long?>? progress = null, DownloadSettings? settings = null,
        HttpClient? httpClient = null, CancellationToken cancellationToken = default,
        bool installer = false)
    {
        var errors = new List<string>();
        foreach (string source in getUrls(url))
        {
            cancellationToken.ThrowIfCancellationRequested();
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            timeout.CancelAfter(TimeSpan.FromMinutes(2));
            string candidate = destination + "." + Guid.NewGuid().ToString("N") + ".candidate";
            try
            {
                progress?.Invoke(0, size);
                bool verified = await ModInstaller.DownloadAndVerifyAsync(source, candidate, sha1, progress,
                    size, httpClient ?? Http, timeout.Token, downloadSettings: settings).ConfigureAwait(false);
                if (!verified) throw new InvalidDataException("文件大小或 SHA-1 校验失败。");
                if (installer)
                {
                    // 防止镜像返回 HTTP 200 的错误页，交给 Java 后才发现下载失败。
                    using var archive = ZipFile.OpenRead(candidate);
                    if (archive.GetEntry("install_profile.json") is null)
                        throw new InvalidDataException($"下载内容不是 {loaderName} 安装器。");
                }
                cancellationToken.ThrowIfCancellationRequested();
                File.Move(candidate, destination, overwrite: true);
                return;
            }
            catch (Exception ex) when (!cancellationToken.IsCancellationRequested &&
                                       ex is HttpRequestException or IOException or InvalidDataException or OperationCanceledException)
            {
                errors.Add($"{source} → {ex.Message}");
                System.Diagnostics.Debug.WriteLine($"[{loaderName}] 下载失败：{source} | {ex.Message}");
            }
            finally
            {
                if (File.Exists(candidate)) File.Delete(candidate);
            }
        }
        throw new HttpRequestException($"{loaderName} 所有下载源均不可用：\n" + string.Join("\n", errors));
    }

    internal static async Task PrepareLibrariesAsync(
        string loaderName, Func<string, string[]> getUrls, string installerPath, string mcDir, Action<int, int, string>? progress = null,
        DownloadSettings? settings = null, HttpClient? httpClient = null,
        CancellationToken cancellationToken = default, int concurrency = 1)
    {
        using var archive = ZipFile.OpenRead(installerPath);
        using JsonDocument install = await ReadProfileAsync(archive, "install_profile.json", cancellationToken);
        // 旧版 Forge 将 versionInfo 内嵌在安装清单中，不存在独立 version.json。
        using JsonDocument? version = install.RootElement.TryGetProperty("json", out var jsonPath)
            ? await ReadProfileAsync(archive, jsonPath.GetString()!.TrimStart('/'), cancellationToken)
            : null;
        var libraries = new Dictionary<string, Library>(StringComparer.OrdinalIgnoreCase);
        ReadLibraries(install.RootElement);
        if (version is not null) ReadLibraries(version.RootElement);
        else if (install.RootElement.TryGetProperty("versionInfo", out var versionInfo)) ReadLibraries(versionInfo);

        int completed = 0;
        var progressGate = new object();
        // 下载失败会取消并等待其余任务，返回后不再有后台任务写入 libraries。
        await PackDownloadProgress.RunAsync(libraries.Values, concurrency, cancellationToken, async (library, token) =>
        {
            string destination = ModpackInstance.ResolvePath(Path.Combine(mcDir, "libraries"), library.Path);
            ModpackInstance.EnsureSafeTarget(mcDir, destination);
            lock (progressGate) progress?.Invoke(completed, libraries.Count, Path.GetFileName(library.Path));
            if (!await MatchesAsync(destination, library, token).ConfigureAwait(false))
            {
                // 小依赖通过文件间并行加速，避免额外的 Range 探测和大量短连接。
                DownloadSettings transferSettings = settings ?? new DownloadSettings();
                if (library.Size is < MinimumParallelLibrarySize)
                    transferSettings = transferSettings with { ThreadsPerFile = 1 };
                await DownloadAsync(loaderName, getUrls, library.Url, destination, library.Sha1, library.Size,
                    settings: transferSettings, httpClient: httpClient, cancellationToken: token).ConfigureAwait(false);
            }
            lock (progressGate) progress?.Invoke(++completed, libraries.Count, Path.GetFileName(library.Path));
        }).ConfigureAwait(false);

        void ReadLibraries(JsonElement profile)
        {
            if (!profile.TryGetProperty("libraries", out var entries)) return;
            foreach (JsonElement entry in entries.EnumerateArray())
            {
                if (entry.TryGetProperty("clientreq", out var clientRequired) &&
                    clientRequired.ValueKind == JsonValueKind.False) continue;
                if (!entry.TryGetProperty("downloads", out var downloads) ||
                    !downloads.TryGetProperty("artifact", out var artifact) ||
                    !artifact.TryGetProperty("url", out var address)) continue;
                string path = artifact.GetProperty("path").GetString()!;
                if (path.Contains('\\')) throw new InvalidDataException($"{loaderName} library 路径无效。");
                path = ModpackInstance.NormalizeRelativePath(path);
                string? url = address.GetString();
                // 空 URL 是安装器内置或处理器生成的文件，不应访问 Maven。
                if (string.IsNullOrWhiteSpace(url) || getUrls(url).Length == 1) continue;
                if (archive.GetEntry("maven/" + path) is not null) continue;
                string sha1 = artifact.GetProperty("sha1").GetString()!;
                if (sha1 is null || sha1.Length != 40 || !sha1.All(Uri.IsHexDigit))
                    throw new InvalidDataException($"{loaderName} library 缺少有效 SHA-1：{path}");
                long? size = artifact.TryGetProperty("size", out var length) ? length.GetInt64() : null;
                if (size < 0) throw new InvalidDataException($"{loaderName} library 大小无效：{path}");
                var library = new Library(path, url, sha1.ToLowerInvariant(), size);
                if (libraries.TryGetValue(path, out var existing) && existing != library)
                    throw new InvalidDataException($"{loaderName} library 清单冲突：{path}");
                libraries[path] = library;
            }
        }
    }

    private static async Task<JsonDocument> ReadProfileAsync(
        ZipArchive archive, string path, CancellationToken token)
    {
        ZipArchiveEntry entry = archive.GetEntry(path)
            ?? throw new InvalidDataException($"加载器安装包缺少 {path}。");
        await using var stream = entry.Open();
        return await JsonDocument.ParseAsync(stream, cancellationToken: token).ConfigureAwait(false);
    }

    private static async Task<bool> MatchesAsync(string path, Library library, CancellationToken token)
    {
        if (!File.Exists(path) || (library.Size is long size && new FileInfo(path).Length != size)) return false;
        await using var stream = File.OpenRead(path);
        byte[] hash = await SHA1.HashDataAsync(stream, token).ConfigureAwait(false);
        return Convert.ToHexString(hash).Equals(library.Sha1, StringComparison.OrdinalIgnoreCase);
    }

    private sealed record Library(string Path, string Url, string Sha1, long? Size);
}
