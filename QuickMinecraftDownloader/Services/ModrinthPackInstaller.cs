using System.Diagnostics;
using System.IO.Compression;
using System.Security.Cryptography;
using System.Text.Json;
using QuickMinecraftDownloader.Models.ModrinthPack;

namespace QuickMinecraftDownloader.Services;

public static class ModrinthPackInstaller
{
    private sealed record PackFile(ModrinthFileEntry Entry, string RelativePath, string ExpectedHash);
    private sealed record OverrideFile(ZipArchiveEntry Entry, string RelativePath, bool ClientOnly);

    public static async Task<ModpackInstallResult> InstallAsync(
        string mrpackPath,
        string mcDir,
        Action<int, string> reportProgress,
        Func<string, string, string, Action<int, string>, Task> installGameAndLoader,
        Action<DownloadProgressInfo>? reportFileProgress = null,
        HttpClient? httpClient = null)
    {
        if (!File.Exists(mrpackPath))
            throw new FileNotFoundException("找不到整合包文件", mrpackPath);
        if (string.IsNullOrWhiteSpace(mcDir))
            throw new ArgumentException("游戏目录不能为空。", nameof(mcDir));
        ArgumentNullException.ThrowIfNull(reportProgress);
        ArgumentNullException.ThrowIfNull(installGameAndLoader);
        mcDir = Path.GetFullPath(mcDir);

        // 不解压任意 ZIP 条目；仅暂存通过预检查的客户端文件，校验失败时不污染现有实例。
        string? stagingDir = null;
        try
        {
            using var archive = ZipFile.OpenRead(mrpackPath);
            reportProgress(0, "正在读取并检查整合包清单...");
            var indexes = archive.Entries.Where(e => string.Equals(e.FullName, "modrinth.index.json", StringComparison.OrdinalIgnoreCase)).ToList();
            if (indexes.Count != 1 || indexes[0].FullName != "modrinth.index.json")
                throw new InvalidDataException("无效的 Modrinth 整合包：必须有且仅有一个根目录 modrinth.index.json。");
            if (indexes[0].Length > 16 * 1024 * 1024)
                throw new InvalidDataException("整合包清单过大。");
            ModrinthIndex index;
            try
            {
                await using var stream = indexes[0].Open();
                index = await JsonSerializer.DeserializeAsync<ModrinthIndex>(stream)
                    ?? throw new InvalidDataException("modrinth.index.json 解析失败。");
            }
            catch (JsonException ex)
            {
                throw new InvalidDataException("modrinth.index.json 格式无效：" + ex.Message, ex);
            }

            var (mcVersion, loaderName, loaderVersion, files) = ValidateIndex(index);
            string instanceId = ModpackInstance.GetId(index);
            string instanceDir = Path.Combine(mcDir, "versions", instanceId);
            var overrides = ReadOverrides(archive);
            ValidateFileTree(files.Select(f => f.RelativePath).Concat(overrides.Select(f => f.RelativePath)), instanceId);
            // 安装前检查现有目标及启动配置，避免下载完才发现不能安全应用。
            foreach (string path in files.Select(f => f.RelativePath).Concat(overrides.Select(f => f.RelativePath)))
                ModpackInstance.EnsureSafeTarget(mcDir, ModpackInstance.ResolvePath(instanceDir, path));
            await ModpackInstance.ReadLauncherProfilesAsync(mcDir);

            stagingDir = CreateStagingDirectory(mcDir, reportProgress);
            reportProgress(5, $"整合包：{index.Name} {index.VersionId}；Minecraft {mcVersion}；{(loaderName.Length == 0 ? "原版" : loaderName + " " + loaderVersion)}");
            reportProgress(10, "正在安装整合包指定的游戏与加载器版本...");
            await installGameAndLoader(mcVersion, loaderName, loaderVersion,
                (percent, message) => reportProgress(10 + (int)(Math.Clamp(percent, 0, 100) * 0.3), message));
            string sourceVersionId = await InstalledVersionService.FindAsync(mcDir, mcVersion, loaderName, loaderVersion);

            reportProgress(40, "正在下载并校验整合包模组与资源...");
            int completed = 0;
            foreach (var file in files)
            {
                string existingPath = ModpackInstance.ResolvePath(instanceDir, file.RelativePath);
                string stagePath = ModpackInstance.ResolvePath(stagingDir, file.RelativePath);
                // 只有大小、哈希都匹配的已安装文件才能复用。
                if (await MatchesAsync(existingPath, file))
                {
                    completed++;
                    reportFileProgress?.Invoke(new DownloadProgressInfo(file.RelativePath, file.Entry.FileSize,
                        file.Entry.FileSize, 0, completed, files.Count, IsComplete: true));
                    reportProgress(FilePercent(completed, files.Count), $"({completed}/{files.Count}) 已校验，跳过：{file.RelativePath}");
                    continue;
                }

                Exception? lastError = null;
                bool success = false;
                foreach (string url in file.Entry.Downloads)
                {
                    try
                    {
                        var timer = Stopwatch.StartNew();
                        long lastBytes = 0;
                        long lastTime = 0;
                        reportFileProgress?.Invoke(new DownloadProgressInfo(file.RelativePath, 0,
                            file.Entry.FileSize, 0, completed, files.Count));
                        success = await ModInstaller.DownloadAndVerifyAsync(url, stagePath, file.ExpectedHash,
                            (bytes, _) =>
                            {
                                long now = timer.ElapsedMilliseconds;
                                if (now - lastTime < 250 && bytes < file.Entry.FileSize) return;
                                double fraction = file.Entry.FileSize > 0 ? Math.Min(1d, (double)bytes / file.Entry.FileSize) : 0;
                                reportProgress(40 + (int)((completed + fraction) / Math.Max(1, files.Count) * 55),
                                    $"({completed + 1}/{files.Count}) 正在下载：{file.RelativePath}");
                                reportFileProgress?.Invoke(new DownloadProgressInfo(file.RelativePath, bytes,
                                    file.Entry.FileSize, now > lastTime ? (bytes - lastBytes) * 1000d / (now - lastTime) : 0,
                                    completed, files.Count));
                                lastBytes = bytes;
                                lastTime = now;
                            }, expectedSize: file.Entry.FileSize, httpClient: httpClient);
                        if (success && await MatchesAsync(stagePath, file)) break;
                        success = false;
                        lastError = new InvalidDataException($"文件大小或哈希校验失败：{file.RelativePath}");
                    }
                    catch (Exception ex) when (ex is HttpRequestException or IOException or TaskCanceledException)
                    {
                        lastError = ex;
                    }
                }
                if (!success)
                    throw new IOException($"文件下载失败或校验未通过：{file.RelativePath}。{lastError?.Message}", lastError);

                completed++;
                reportFileProgress?.Invoke(new DownloadProgressInfo(file.RelativePath, file.Entry.FileSize,
                    file.Entry.FileSize, 0, completed, files.Count, IsComplete: true));
                reportProgress(FilePercent(completed, files.Count), $"({completed}/{files.Count}) 下载并校验完成：{file.RelativePath}");
            }

            reportProgress(96, "正在应用整合包配置、资源包与客户端覆盖文件...");
            // 公共覆盖先应用，客户端覆盖具有更高优先级；不解压 server-overrides。
            foreach (var file in overrides.OrderBy(f => f.ClientOnly))
            {
                string path = ModpackInstance.ResolvePath(stagingDir, file.RelativePath);
                Directory.CreateDirectory(Path.GetDirectoryName(path)!);
                await using var source = file.Entry.Open();
                await using var target = File.Create(path);
                await source.CopyToAsync(target);
            }

            var installedPaths = files.Select(f => f.RelativePath).Concat(overrides.Select(f => f.RelativePath))
                .Distinct(StringComparer.OrdinalIgnoreCase).ToList();
            foreach (string stagedFile in Directory.EnumerateFiles(stagingDir, "*", SearchOption.AllDirectories))
            {
                string relative = Path.GetRelativePath(stagingDir, stagedFile);
                string target = ModpackInstance.ResolvePath(instanceDir, relative);
                ModpackInstance.EnsureSafeTarget(mcDir, target);
                Directory.CreateDirectory(Path.GetDirectoryName(target)!);
                File.Copy(stagedFile, target, overwrite: true);
            }
            await ModpackInstance.PublishAsync(mcDir, instanceId, index, sourceVersionId,
                mcVersion, loaderName, loaderVersion, installedPaths);
            reportProgress(100, $"整合包安装完成：{instanceDir}");
            return new ModpackInstallResult(index.Name, index.VersionId, mcVersion, loaderName,
                loaderVersion, instanceId, instanceDir, files.Count);
        }
        finally
        {
            if (stagingDir is not null) TryDeleteStagingDirectory(stagingDir);
        }
    }

    private static string CreateStagingDirectory(string mcDir, Action<int, string> reportProgress)
    {
        string? tempDir = null;
        Exception tempError;
        try
        {
            tempDir = Path.Combine(Path.GetTempPath(), "qmcd-mrpack-" + Guid.NewGuid().ToString("N"));
            CreateAndProbeDirectory(tempDir);
            return tempDir;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            tempError = ex;
            if (tempDir is not null) TryDeleteStagingDirectory(tempDir);
        }

        reportProgress(0, "系统临时目录不可写，正在改用游戏目录暂存整合包...");
        string fallbackDir = Path.Combine(mcDir, ".qmcd-mrpack-" + Guid.NewGuid().ToString("N"));
        try
        {
            CreateAndProbeDirectory(fallbackDir);
            return fallbackDir;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            TryDeleteStagingDirectory(fallbackDir);
            throw new IOException($"无法创建整合包暂存目录。系统临时目录：{tempError.Message} " +
                $"游戏目录 {mcDir}：{ex.Message} 请确认目录可写，并检查安全软件是否拦截了文件写入。", ex);
        }
    }

    private static void CreateAndProbeDirectory(string path)
    {
        Directory.CreateDirectory(path);
        // 有些目录允许创建子目录，但不允许写文件，必须在开始下载前一并检查。
        using var probe = new FileStream(Path.Combine(path, ".write-test"), FileMode.CreateNew,
            FileAccess.Write, FileShare.None, 1, FileOptions.DeleteOnClose);
        probe.WriteByte(0);
    }

    private static void TryDeleteStagingDirectory(string path)
    {
        try
        {
            if (Directory.Exists(path)) Directory.Delete(path, recursive: true);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Debug.WriteLine($"无法清理整合包暂存目录 {path}: {ex.Message}");
        }
    }

    private static (string MinecraftVersion, string LoaderName, string LoaderVersion, List<PackFile> Files)
        ValidateIndex(ModrinthIndex index)
    {
        if (index.FormatVersion != 1)
            throw new InvalidDataException($"不支持的 Modrinth 整合包格式版本：{index.FormatVersion}");
        if (index.Game != "minecraft")
            throw new InvalidDataException($"不支持的游戏类型：{index.Game}");
        if (string.IsNullOrWhiteSpace(index.Name) || string.IsNullOrWhiteSpace(index.VersionId))
            throw new InvalidDataException("整合包必须指定名称和版本标识。");
        if (index.Dependencies is null || index.Files is null)
            throw new InvalidDataException("整合包清单缺少依赖或文件列表。");
        if (!index.Dependencies.TryGetValue("minecraft", out string? mcVersion) || string.IsNullOrWhiteSpace(mcVersion))
            throw new InvalidDataException("整合包未指定 Minecraft 版本。");
        ValidateVersion(mcVersion);
        var loaders = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["forge"] = "Forge", ["neoforge"] = "NeoForge", ["fabric-loader"] = "Fabric", ["quilt-loader"] = "Quilt"
        };
        var unsupported = index.Dependencies.Keys.Where(k => k != "minecraft" && !loaders.ContainsKey(k)).ToList();
        if (unsupported.Count > 0)
            throw new NotSupportedException($"不支持的整合包依赖：{string.Join(", ", unsupported)}");
        var declared = index.Dependencies.Where(p => loaders.ContainsKey(p.Key)).ToList();
        if (declared.Count > 1)
            throw new InvalidDataException("整合包同时指定了多个加载器，无法确定安装方式。");
        string loaderName = "", loaderVersion = "";
        if (declared.Count == 1)
        {
            loaderName = loaders[declared[0].Key];
            loaderVersion = declared[0].Value;
            ValidateVersion(loaderVersion);
            if (loaderName == "Forge")
                InstalledVersionService.GetForgeArtifactVersion(mcVersion, loaderVersion);
        }

        var paths = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var files = new List<PackFile>();
        foreach (var entry in index.Files)
        {
            if (entry is null) throw new InvalidDataException("整合包文件列表包含空条目。");
            string path = ModpackInstance.NormalizeRelativePath(entry.Path);
            if (!paths.Add(path)) throw new InvalidDataException($"整合包中存在重复文件路径：{entry.Path}");
            if (entry.Env is not null &&
                (!IsEnvironment(entry.Env.Client) || !IsEnvironment(entry.Env.Server)))
                throw new InvalidDataException($"文件的客户端/服务端环境标识无效：{entry.Path}");
            if (entry.Env?.Client == "unsupported") continue;
            if (entry.FileSize < 0) throw new InvalidDataException($"文件缺少有效的 fileSize：{entry.Path}");
            if ((entry.Sha512 is not null && !IsHash(entry.Sha512, 128)) ||
                (entry.Sha1 is not null && !IsHash(entry.Sha1, 40)) ||
                (entry.Sha512 is null && entry.Sha1 is null))
                throw new InvalidDataException($"文件缺少有效的 SHA-1 / SHA-512 哈希：{entry.Path}");
            if (entry.Downloads is null || entry.Downloads.Count == 0 ||
                entry.Downloads.Any(url => !Uri.TryCreate(url, UriKind.Absolute, out var uri) ||
                    (uri.Scheme != Uri.UriSchemeHttps && uri.Scheme != Uri.UriSchemeHttp)))
                throw new InvalidDataException($"文件缺少有效的 HTTP/HTTPS 下载地址：{entry.Path}");
            files.Add(new PackFile(entry, path, entry.Sha512 ?? entry.Sha1!));
        }
        return (mcVersion, loaderName, loaderVersion, files);
    }

    private static void ValidateVersion(string version)
    {
        if (string.IsNullOrWhiteSpace(version) || version.Contains('/') || version.Contains('\\'))
            throw new InvalidDataException($"整合包指定的版本号无效：{version}");
        ModpackInstance.NormalizeRelativePath(version);
    }

    private static bool IsEnvironment(string value) => value is "required" or "optional" or "unsupported";
    private static bool IsHash(string hash, int length) => hash.Length == length && hash.All(Uri.IsHexDigit);
    private static int FilePercent(int completed, int total) => total == 0 ? 95 : 40 + (int)((double)completed / total * 55);

    private static List<OverrideFile> ReadOverrides(ZipArchive archive)
    {
        var files = new List<OverrideFile>();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var entry in archive.Entries)
        {
            string path = entry.FullName.Replace('\\', '/');
            bool client = path.StartsWith("client-overrides/", StringComparison.Ordinal);
            if (!client && !path.StartsWith("overrides/", StringComparison.Ordinal)) continue;
            string prefix = client ? "client-overrides/" : "overrides/";
            string relative = path[prefix.Length..];
            if (relative.Length == 0) continue;
            bool directory = path.EndsWith('/');
            relative = ModpackInstance.NormalizeRelativePath(directory ? relative[..^1] : relative);
            if (((entry.ExternalAttributes >> 16) & 0xF000) == 0xA000 ||
                (entry.ExternalAttributes & (int)FileAttributes.ReparsePoint) != 0)
                throw new InvalidDataException($"整合包覆盖文件不能是符号链接：{path}");
            if (directory) continue;
            if (!seen.Add(prefix + relative))
                throw new InvalidDataException($"整合包覆盖文件路径重复：{path}");
            files.Add(new OverrideFile(entry, relative, client));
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

    private static async Task<bool> MatchesAsync(string path, PackFile file)
    {
        if (!File.Exists(path) || new FileInfo(path).Length != file.Entry.FileSize) return false;
        foreach (var (hash, algorithm) in new[] { (file.Entry.Sha512, HashAlgorithmName.SHA512), (file.Entry.Sha1, HashAlgorithmName.SHA1) })
        {
            if (hash is null) continue;
            await using var stream = File.OpenRead(path);
            using var hasher = IncrementalHash.CreateHash(algorithm);
            var buffer = new byte[81920];
            int count;
            while ((count = await stream.ReadAsync(buffer)) > 0) hasher.AppendData(buffer, 0, count);
            if (!Convert.ToHexString(hasher.GetHashAndReset()).Equals(hash, StringComparison.OrdinalIgnoreCase)) return false;
        }
        return true;
    }
}
