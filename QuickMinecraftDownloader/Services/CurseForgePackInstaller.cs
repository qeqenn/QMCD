using System.Diagnostics;
using System.IO.Compression;
using System.Net;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace QuickMinecraftDownloader.Services;

/// <summary>Installs CurseForge-exported Minecraft modpacks (manifest.json ZIP files).</summary>
public static class CurseForgePackInstaller
{
    private const string ApiBase = "https://api.curseforge.com/v1";
    private const int MaxManifestBytes = 16 * 1024 * 1024;
    private static readonly HttpClient SharedHttpClient = new() { Timeout = TimeSpan.FromMinutes(10) };
    private static readonly string[] DownloadHosts = ["edge.forgecdn.net", "mediafiles.forgecdn.net", "media.forgecdn.net"];
    private sealed record OverrideFile(ZipArchiveEntry Entry, string RelativePath);
    private sealed record RemoteFile(string FileName, IReadOnlyList<string> DownloadUrls, long Size, string? Sha1);
    private sealed record PackDetails(string MinecraftVersion, string LoaderName, string LoaderVersion,
        Dictionary<string, string> Dependencies);

    private sealed class Manifest
    {
        [JsonPropertyName("manifestType")] public string? ManifestType { get; set; }
        [JsonPropertyName("manifestVersion")] public int ManifestVersion { get; set; }
        [JsonPropertyName("name")] public string? Name { get; set; }
        [JsonPropertyName("version")] public string? Version { get; set; }
        [JsonPropertyName("minecraft")] public MinecraftManifest? Minecraft { get; set; }
        [JsonRequired, JsonPropertyName("files")] public List<ManifestFile>? Files { get; set; }
        [JsonPropertyName("overrides")] public string? Overrides { get; set; }
    }

    private sealed class MinecraftManifest
    {
        [JsonPropertyName("version")] public string? Version { get; set; }
        [JsonPropertyName("modLoaders")] public List<ManifestLoader>? ModLoaders { get; set; }
    }

    private sealed class ManifestLoader
    {
        [JsonPropertyName("id")] public string? Id { get; set; }
        [JsonPropertyName("primary")] public bool Primary { get; set; }
    }

    private sealed class ManifestFile
    {
        [JsonPropertyName("projectID")] public long ProjectId { get; set; }
        [JsonPropertyName("fileID")] public long FileId { get; set; }
        [JsonPropertyName("required")] public bool? Required { get; set; }
    }

    public static async Task<ModpackInstallResult> InstallAsync(
        string zipPath,
        string mcDir,
        string apiKey,
        Action<int, string> reportProgress,
        Func<string, string, string, Action<int, string>, Task> installGameAndLoader,
        Action<DownloadProgressInfo>? reportFileProgress = null,
        HttpClient? httpClient = null,
        DownloadSettings? downloadSettings = null,
        CancellationToken cancellationToken = default)
    {
        var settings = (downloadSettings ?? new DownloadSettings()).Normalize();
        cancellationToken.ThrowIfCancellationRequested();
        if (!File.Exists(zipPath)) throw new FileNotFoundException("找不到整合包文件", zipPath);
        if (string.IsNullOrWhiteSpace(mcDir)) throw new ArgumentException("游戏目录不能为空。", nameof(mcDir));
        if (string.IsNullOrWhiteSpace(apiKey))
            throw new InvalidOperationException("安装 CurseForge ZIP 整合包需要 CurseForge API 密钥，请先在「选项 > CurseForge API 密钥」中设置。");
        ArgumentNullException.ThrowIfNull(reportProgress);
        ArgumentNullException.ThrowIfNull(installGameAndLoader);
        mcDir = Path.GetFullPath(mcDir);
        HttpClient client = httpClient ?? SharedHttpClient;
        string? stagingDir = null;

        try
        {
            using var archive = ZipFile.OpenRead(zipPath);
            reportProgress(0, "正在读取并检查 CurseForge 整合包清单...");
            var manifests = archive.Entries.Where(e => string.Equals(e.FullName, "manifest.json", StringComparison.OrdinalIgnoreCase)).ToList();
            if (manifests.Count != 1 || manifests[0].FullName != "manifest.json")
                throw new InvalidDataException("无效的 CurseForge 整合包：必须有且仅有一个根目录 manifest.json。");
            if (manifests[0].Length > MaxManifestBytes)
                throw new InvalidDataException("整合包清单过大。");

            Manifest manifest;
            try
            {
                await using var stream = manifests[0].Open();
                manifest = await JsonSerializer.DeserializeAsync<Manifest>(stream)
                    ?? throw new InvalidDataException("manifest.json 解析失败。");
            }
            catch (JsonException ex)
            {
                throw new InvalidDataException("manifest.json 格式无效：" + ex.Message, ex);
            }

            PackDetails pack = ValidateManifest(manifest);
            var (name, packVersion) = await ResolvePackIdentityAsync(manifest, zipPath, reportProgress);
            string instanceId = ModpackInstance.GetId(name, packVersion, pack.Dependencies);
            string instanceDir = Path.Combine(mcDir, "versions", instanceId);
            string overridesRoot = NormalizeOverridesRoot(manifest.Overrides);
            List<OverrideFile> overrides = ReadOverrides(archive, overridesRoot);
            foreach (var file in manifest.Files!)
            {
                if (file is null || file.ProjectId <= 0 || file.FileId <= 0)
                    throw new InvalidDataException("CurseForge 清单中存在无效的 projectID/fileID。");
            }
            var manifestFiles = manifest.Files.Where(f => f.Required != false).ToList();
            if (manifestFiles.Select(f => (f.ProjectId, f.FileId)).Distinct().Count() != manifestFiles.Count)
                throw new InvalidDataException("CurseForge 清单中存在重复的模组文件。");

            var overridePaths = overrides.Select(f => f.RelativePath).ToList();
            ValidateFileTree(overridePaths, instanceId);
            foreach (string path in overridePaths)
                ModpackInstance.EnsureSafeTarget(mcDir, ModpackInstance.ResolvePath(instanceDir, path));
            await ModpackInstance.ReadLauncherProfilesAsync(mcDir);

            stagingDir = CreateStagingDirectory(mcDir, reportProgress);
            reportProgress(5, $"整合包：{name} {packVersion}；Minecraft {pack.MinecraftVersion}；" +
                (pack.LoaderName.Length == 0 ? "原版" : $"{pack.LoaderName} {pack.LoaderVersion}"));
            reportProgress(10, "正在安装整合包指定的游戏与加载器版本...");
            await installGameAndLoader(pack.MinecraftVersion, pack.LoaderName, pack.LoaderVersion,
                (percent, message) => reportProgress(10 + (int)(Math.Clamp(percent, 0, 100) * 0.3), message));
            string sourceVersionId = await InstalledVersionService.FindAsync(
                mcDir, pack.MinecraftVersion, pack.LoaderName, pack.LoaderVersion);

            var requestHeaders = new Dictionary<string, string> { ["x-api-key"] = apiKey.Trim() };
            var installedPaths = new List<string>();
            var pathsGate = new object();
            var progress = new PackDownloadProgress(manifestFiles.Select(_ => (long?)null), 93,
                reportProgress, reportFileProgress);
            reportProgress(40, "正在查询并下载 CurseForge 模组...");
            await PackDownloadProgress.RunAsync(Enumerable.Range(0, manifestFiles.Count), settings.ConcurrentFiles,
                cancellationToken, async (fileIndex, token) =>
            {
                ManifestFile item = manifestFiles[fileIndex];
                progress.Start(fileIndex);
                try
                {
                    // 元数据与下载占用同一个 worker，查询也不能超过 ConcurrentFiles。
                    RemoteFile remote = await GetRemoteFileAsync(client, item.ProjectId, item.FileId, apiKey, token);
                    progress.SetSize(fileIndex, remote.Size);
                    string fileName = ModpackInstance.NormalizeRelativePath(remote.FileName);
                    if (fileName.Contains('/'))
                        throw new InvalidDataException($"CurseForge 返回的文件名包含目录路径：{remote.FileName}");
                    string relative = "mods/" + fileName;
                    lock (pathsGate)
                    {
                        // 先检查再预留必须原子执行；同时检查覆盖文件的父子路径冲突。
                        if (installedPaths.Contains(relative, StringComparer.OrdinalIgnoreCase) ||
                            overridePaths.Contains(relative, StringComparer.OrdinalIgnoreCase))
                            throw new InvalidDataException($"CurseForge 文件路径冲突：{relative}");
                        ValidateFileTree(installedPaths.Concat(overridePaths).Append(relative), instanceId);
                        ModpackInstance.EnsureSafeTarget(mcDir, ModpackInstance.ResolvePath(instanceDir, relative));
                        installedPaths.Add(relative);
                    }
                    string targetPath = ModpackInstance.ResolvePath(stagingDir, relative);
                    Exception? lastError = null;
                    HttpRequestException? authorizationError = null;
                    bool downloaded = false;
                    foreach (string downloadUrl in remote.DownloadUrls)
                    {
                        token.ThrowIfCancellationRequested();
                        progress.Reset(fileIndex);
                        progress.Message($"正在尝试官方 CDN：{new Uri(downloadUrl).Host}（{fileName}）");
                        try
                        {
                            downloaded = await ModInstaller.DownloadAndVerifyAsync(downloadUrl, targetPath, remote.Sha1,
                                (bytes, _) => progress.Update(fileIndex, bytes),
                                expectedSize: remote.Size, httpClient: client, cancellationToken: token,
                                requestHeaders: requestHeaders, downloadSettings: settings);
                            token.ThrowIfCancellationRequested();
                            if (downloaded) break;
                            lastError = new InvalidDataException("下载文件的 SHA-1 或文件大小校验未通过。");
                        }
                        catch (OperationCanceledException) when (token.IsCancellationRequested)
                        {
                            throw;
                        }
                        catch (Exception ex) when (ex is HttpRequestException or IOException or OperationCanceledException)
                        {
                            lastError = ex;
                            if (ex is HttpRequestException { StatusCode: HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden } authError)
                            {
                                // 保留鉴权失败，避免被后续候选返回的 404 覆盖。
                                if (authorizationError?.StatusCode != HttpStatusCode.Unauthorized)
                                    authorizationError = authError;
                            }
                        }
                    }
                    token.ThrowIfCancellationRequested();
                    if (!downloaded)
                    {
                        if (authorizationError is not null)
                            throw new InvalidOperationException($"CurseForge 文件 {item.ProjectId}/{item.FileId}（{fileName}）官方下载被拒绝（HTTP {(int)authorizationError.StatusCode!.Value}）。" +
                                "请在「选项 > 设置 > CurseForge API 密钥」中确认密钥有效且具有下载权限；文件也可能已限制访问。", authorizationError);
                        throw new IOException($"CurseForge 文件 {item.ProjectId}/{item.FileId}（{fileName}）所有官方 CDN 下载均失败，或 SHA-1/文件大小校验未通过。{lastError?.Message}", lastError);
                    }

                    progress.Complete(fileIndex, $"下载并校验完成：{fileName}");
                }
                finally
                {
                    progress.Stop(fileIndex);
                }
            });
            cancellationToken.ThrowIfCancellationRequested();
            progress.Finish();

            reportProgress(95, "正在应用 CurseForge 覆盖文件...");
            foreach (OverrideFile file in overrides)
            {
                string target = ModpackInstance.ResolvePath(stagingDir, file.RelativePath);
                Directory.CreateDirectory(Path.GetDirectoryName(target)!);
                await using var source = file.Entry.Open();
                await using var destination = File.Create(target);
                await source.CopyToAsync(destination);
                installedPaths.Add(file.RelativePath);
            }

            ValidateFileTree(installedPaths, instanceId);
            foreach (string stagedFile in Directory.EnumerateFiles(stagingDir, "*", SearchOption.AllDirectories))
            {
                string relative = Path.GetRelativePath(stagingDir, stagedFile).Replace(Path.DirectorySeparatorChar, '/');
                string target = ModpackInstance.ResolvePath(instanceDir, relative);
                ModpackInstance.EnsureSafeTarget(mcDir, target);
                Directory.CreateDirectory(Path.GetDirectoryName(target)!);
                File.Copy(stagedFile, target, overwrite: true);
            }
            await ModpackInstance.PublishAsync(mcDir, instanceId, name, packVersion, sourceVersionId,
                pack.MinecraftVersion, pack.LoaderName, pack.LoaderVersion, installedPaths);
            reportProgress(100, $"CurseForge 整合包安装完成：{instanceDir}");
            return new ModpackInstallResult(name, packVersion, pack.MinecraftVersion, pack.LoaderName,
                pack.LoaderVersion, instanceId, instanceDir, manifestFiles.Count);
        }
        finally
        {
            if (stagingDir is not null) TryDeleteStagingDirectory(stagingDir);
        }
    }

    private static async Task<(string Name, string Version)> ResolvePackIdentityAsync(
        Manifest manifest, string zipPath, Action<int, string> reportProgress)
    {
        string name = manifest.Name?.Trim() ?? "";
        if (name.Length == 0)
        {
            name = Path.GetFileNameWithoutExtension(zipPath).Trim();
            if (name.Length == 0) name = "CurseForge 整合包";
            reportProgress(0, $"清单未指定整合包名称，使用：{name}");
        }

        string version = manifest.Version?.Trim() ?? "";
        if (version.Length == 0)
        {
            reportProgress(0, "清单未指定整合包版本，正在根据 ZIP 内容生成本地版本标识...");
            // 包含覆盖文件，避免清单相同、内容不同的无版本整合包使用同一实例。
            await using var stream = File.OpenRead(zipPath);
            byte[] hash = await SHA256.HashDataAsync(stream);
            version = "local-" + Convert.ToHexString(hash)[..12].ToLowerInvariant();
            reportProgress(0, $"已生成整合包本地版本：{version}");
        }
        return (name, version);
    }

    private static PackDetails ValidateManifest(Manifest manifest)
    {
        if (!string.Equals(manifest.ManifestType, "minecraftModpack", StringComparison.Ordinal))
            throw new InvalidDataException("不支持的 CurseForge 清单类型，必须是 minecraftModpack。");
        if (manifest.ManifestVersion != 1)
            throw new InvalidDataException($"不支持的 CurseForge 整合包格式版本：{manifest.ManifestVersion}");
        if (manifest.Files is null || manifest.Minecraft is null || string.IsNullOrWhiteSpace(manifest.Minecraft.Version))
            throw new InvalidDataException("CurseForge 清单缺少 Minecraft 版本或文件列表。");

        string minecraft = manifest.Minecraft.Version.Trim();
        ValidateVersion(minecraft);
        string loaderName = "", loaderVersion = "";
        var declaredLoaders = manifest.Minecraft.ModLoaders ?? [];
        if (declaredLoaders.Any(loader => loader is null))
            throw new InvalidDataException("CurseForge 清单中的加载器列表包含空条目。");
        var loaders = declaredLoaders.Where(loader => loader.Primary).ToList();
        if (loaders.Count == 0 && declaredLoaders.Count == 1)
            loaders.Add(declaredLoaders[0]);
        else if (loaders.Count == 0 && declaredLoaders.Count > 1)
            throw new InvalidDataException("CurseForge 整合包包含多个未标记主加载器的条目，无法确定安装方式。");
        if (loaders.Count > 1)
            throw new InvalidDataException("CurseForge 整合包同时指定了多个主加载器，无法确定安装方式。");
        if (loaders.Count == 1)
        {
            string id = loaders[0].Id?.Trim() ?? "";
            (loaderName, loaderVersion) = ParseLoader(id);
            ValidateVersion(loaderVersion);
            if (loaderName == "Forge")
                InstalledVersionService.GetForgeArtifactVersion(minecraft, loaderVersion);
        }

        var dependencies = new Dictionary<string, string>(StringComparer.Ordinal) { ["minecraft"] = minecraft };
        if (loaderName.Length > 0)
        {
            string dependency = loaderName switch
            {
                "Forge" => "forge", "NeoForge" => "neoforge", "Fabric" => "fabric-loader", "Quilt" => "quilt-loader",
                _ => throw new InvalidDataException("不支持的 CurseForge 加载器。")
            };
            dependencies[dependency] = loaderVersion;
        }
        return new PackDetails(minecraft, loaderName, loaderVersion, dependencies);
    }

    private static (string Name, string Version) ParseLoader(string id)
    {
        foreach (var (prefix, name) in new[]
        {
            ("neoforge-", "NeoForge"), ("forge-", "Forge"), ("fabric-", "Fabric"),
            ("quilt-loader-", "Quilt"), ("quilt-", "Quilt")
        })
        {
            if (id.StartsWith(prefix, StringComparison.OrdinalIgnoreCase) && id.Length > prefix.Length)
                return (name, id[prefix.Length..]);
        }
        throw new NotSupportedException($"不支持的 CurseForge 加载器：{id}");
    }

    private static async Task<RemoteFile> GetRemoteFileAsync(HttpClient client, long projectId, long fileId,
        string apiKey, CancellationToken cancellationToken)
    {
        string url = $"{ApiBase}/mods/{projectId}/files/{fileId}";
        using var request = new HttpRequestMessage(HttpMethod.Get, url);
        request.Headers.TryAddWithoutValidation("x-api-key", apiKey.Trim());
        request.Headers.Accept.ParseAdd("application/json");
        using var response = await client.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, cancellationToken);
        if (response.StatusCode is HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden)
            throw new InvalidOperationException($"CurseForge 文件 {projectId}/{fileId} 元数据请求被拒绝（HTTP {(int)response.StatusCode}）。请检查「选项 > 设置 > CurseForge API 密钥」中的密钥和访问权限。");
        if (response.StatusCode == HttpStatusCode.NotFound)
            throw new HttpRequestException($"CurseForge 文件 {projectId}/{fileId} 不存在或当前不可用（API HTTP 404）。", null, response.StatusCode);
        response.EnsureSuccessStatusCode();

        await using var metadataStream = await response.Content.ReadAsStreamAsync(cancellationToken);
        using JsonDocument document = await JsonDocument.ParseAsync(metadataStream, cancellationToken: cancellationToken);
        if (!document.RootElement.TryGetProperty("data", out JsonElement data) || data.ValueKind != JsonValueKind.Object)
            throw new InvalidDataException($"CurseForge API 未返回文件 {projectId}/{fileId} 的元数据。");
        string fileName = data.TryGetProperty("fileName", out var nameElement) && nameElement.ValueKind == JsonValueKind.String
            ? nameElement.GetString() ?? "" : "";
        long size = data.TryGetProperty("fileLength", out var sizeElement) && sizeElement.ValueKind == JsonValueKind.Number &&
            sizeElement.TryGetInt64(out long value) ? value : -1;
        if (string.IsNullOrWhiteSpace(fileName) || size < 0)
            throw new InvalidDataException($"CurseForge 文件 {projectId}/{fileId} 缺少有效的文件名或文件大小，无法安全下载。");
        fileName = ModpackInstance.NormalizeRelativePath(fileName);
        if (fileName.Contains('/'))
            throw new InvalidDataException($"CurseForge 返回的文件名包含目录路径：{fileName}");
        string? downloadUrl = null;
        if (data.TryGetProperty("downloadUrl", out var urlElement) && urlElement.ValueKind != JsonValueKind.Null)
        {
            if (urlElement.ValueKind != JsonValueKind.String)
                throw new InvalidDataException($"CurseForge 文件 {projectId}/{fileId} 的 downloadUrl 格式无效。");
            downloadUrl = urlElement.GetString();
        }

        string? sha1 = null;
        if (data.TryGetProperty("hashes", out JsonElement hashes) && hashes.ValueKind == JsonValueKind.Array)
        {
            foreach (JsonElement hash in hashes.EnumerateArray())
            {
                if (hash.TryGetProperty("algo", out var algo) && algo.TryGetInt32(out int algorithm) && algorithm == 1 &&
                    hash.TryGetProperty("value", out var hashValue))
                {
                    string? candidate = hashValue.GetString();
                    if (candidate is not null && candidate.Length == 40 && candidate.All(Uri.IsHexDigit))
                    {
                        sha1 = candidate;
                        break;
                    }
                }
            }
        }
        if (sha1 is null)
            throw new InvalidDataException($"CurseForge 文件 {fileName} 缺少有效 SHA-1，已停止安装以避免写入未校验文件。");
        return new RemoteFile(fileName, GetDownloadUrls(downloadUrl, fileId, fileName), size, sha1);
    }

    private static IReadOnlyList<string> GetDownloadUrls(string? downloadUrl, long fileId, string fileName)
    {
        var urls = new List<string>();
        if (!string.IsNullOrWhiteSpace(downloadUrl))
        {
            if (!Uri.TryCreate(downloadUrl, UriKind.Absolute, out Uri? parsedUrl) ||
                parsedUrl.Scheme != Uri.UriSchemeHttps || parsedUrl.Port != 443 || parsedUrl.UserInfo.Length != 0 ||
                (!DownloadHosts.Contains(parsedUrl.Host, StringComparer.OrdinalIgnoreCase) &&
                    !parsedUrl.Host.Equals("mediafilez.forgecdn.net", StringComparison.OrdinalIgnoreCase)))
                throw new InvalidDataException("CurseForge 返回了非官方或不安全的下载地址，仅支持官方 HTTPS CDN 地址。");
            urls.Add(parsedUrl.AbsoluteUri);
        }

        // fileID 最后三位作为第二级目录，不补零，也不固定截取前四位。
        string path = FormattableString.Invariant($"/files/{fileId / 1000}/{fileId % 1000}/{Uri.EscapeDataString(fileName)}");
        foreach (string host in DownloadHosts)
        {
            string url = "https://" + host + path;
            if (!urls.Contains(url, StringComparer.Ordinal)) urls.Add(url);
        }
        return urls;
    }

    private static string NormalizeOverridesRoot(string? overrides)
    {
        string root = string.IsNullOrWhiteSpace(overrides) ? "overrides" : overrides.Trim().Replace('\\', '/').TrimEnd('/');
        return ModpackInstance.NormalizeRelativePath(root);
    }

    private static List<OverrideFile> ReadOverrides(ZipArchive archive, string overridesRoot)
    {
        string prefix = overridesRoot + "/";
        var files = new List<OverrideFile>();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (ZipArchiveEntry entry in archive.Entries)
        {
            string path = entry.FullName.Replace('\\', '/');
            if (!path.StartsWith(prefix, StringComparison.Ordinal)) continue;
            string relative = path[prefix.Length..];
            if (relative.Length == 0) continue;
            bool directory = path.EndsWith('/');
            relative = ModpackInstance.NormalizeRelativePath(directory ? relative[..^1] : relative);
            if (((entry.ExternalAttributes >> 16) & 0xF000) == 0xA000 ||
                (entry.ExternalAttributes & (int)FileAttributes.ReparsePoint) != 0)
                throw new InvalidDataException($"整合包覆盖文件不能是符号链接：{path}");
            if (directory) continue;
            if (!seen.Add(relative)) throw new InvalidDataException($"整合包覆盖文件路径重复：{path}");
            files.Add(new OverrideFile(entry, relative));
        }
        return files;
    }

    private static void ValidateFileTree(IEnumerable<string> paths, string instanceId)
    {
        var files = paths.ToHashSet(StringComparer.OrdinalIgnoreCase);
        foreach (string path in files)
        {
            if (path.Equals(instanceId + ".json", StringComparison.OrdinalIgnoreCase) ||
                path.Equals(instanceId + ".jar", StringComparison.OrdinalIgnoreCase) ||
                path.Equals(ModpackInstance.MetadataFileName, StringComparison.OrdinalIgnoreCase))
                throw new InvalidDataException($"整合包文件占用实例配置路径：{path}");
            int separator = path.LastIndexOf('/');
            while (separator >= 0)
            {
                if (files.Contains(path[..separator]))
                    throw new InvalidDataException($"整合包文件与目录路径冲突：{path}");
                separator = path.LastIndexOf('/', separator - 1);
            }
        }
    }

    private static void ValidateVersion(string version)
    {
        if (string.IsNullOrWhiteSpace(version) || version.Contains('/') || version.Contains('\\'))
            throw new InvalidDataException($"整合包指定的版本号无效：{version}");
        ModpackInstance.NormalizeRelativePath(version);
    }

    private static string CreateStagingDirectory(string mcDir, Action<int, string> reportProgress)
    {
        string? tempDir = null;
        Exception tempError;
        try
        {
            tempDir = Path.Combine(Path.GetTempPath(), "qmcd-curseforge-" + Guid.NewGuid().ToString("N"));
            CreateAndProbeDirectory(tempDir);
            return tempDir;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            tempError = ex;
            if (tempDir is not null) TryDeleteStagingDirectory(tempDir);
        }

        reportProgress(0, "系统临时目录不可写，正在改用游戏目录暂存整合包...");
        string fallbackDir = Path.Combine(mcDir, ".qmcd-curseforge-" + Guid.NewGuid().ToString("N"));
        try
        {
            CreateAndProbeDirectory(fallbackDir);
            return fallbackDir;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            TryDeleteStagingDirectory(fallbackDir);
            throw new IOException($"无法创建整合包暂存目录。系统临时目录：{tempError.Message} 游戏目录 {mcDir}：{ex.Message}", ex);
        }
    }

    private static void CreateAndProbeDirectory(string path)
    {
        Directory.CreateDirectory(path);
        using var probe = new FileStream(Path.Combine(path, ".write-test"), FileMode.CreateNew,
            FileAccess.Write, FileShare.None, 1, FileOptions.DeleteOnClose);
        probe.WriteByte(0);
    }

    private static void TryDeleteStagingDirectory(string path)
    {
        try { if (Directory.Exists(path)) Directory.Delete(path, recursive: true); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Debug.WriteLine($"无法清理 CurseForge 暂存目录 {path}: {ex.Message}");
        }
    }
}
