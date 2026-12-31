using System.IO.Compression;
using System.Text.Json;

namespace QuickMinecraftDownloader.Services;

/// <summary>
/// 懒人包：自带 .minecraft（versions/ 目录中已有游戏本体版本）的 ZIP。
/// 识别后把 .minecraft 内容直接解压到目标游戏目录，不走整合包实例流程。
/// </summary>
public static class LazyPackInstaller
{
    private const long MaxTotalExtractBytes = 16L * 1024 * 1024 * 1024; // 16 GB 解压总量上限
    private static readonly string[] LauncherProfileNames =
    {
        "launcher_profiles.json",
        "launcher_profiles_microsoft_store.json"
    };

    public sealed record LazyPackLayout(string ContentRoot, IReadOnlyList<string> VersionIds);

    /// <summary>
    /// 识别懒人包布局。返回 null 表示不是懒人包。
    /// ContentRoot 为压缩包内对应 .minecraft 目录的前缀（"" 表示压缩包根部就是 .minecraft 内容）。
    /// </summary>
    public static LazyPackLayout? Detect(ZipArchive archive)
    {
        var entries = archive.Entries
            .Select(e => e.FullName.Replace('\\', '/'))
            .ToList();

        var prefixes = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        const string marker = ".minecraft/";
        foreach (var raw in entries)
        {
            int searchFrom = 0;
            while (true)
            {
                int index = raw.IndexOf(marker, searchFrom, StringComparison.OrdinalIgnoreCase);
                if (index < 0) break;
                // 必须位于路径分量边界上（根部或紧跟在 '/' 之后）。
                if (index == 0 || raw[index - 1] == '/')
                    prefixes.Add(raw[..(index + marker.Length)]);
                searchFrom = index + marker.Length;
            }
        }

        foreach (string prefix in prefixes.OrderBy(p => p.Length))
        {
            List<string> ids = FindVersionIds(entries, prefix);
            if (ids.Count > 0) return new LazyPackLayout(prefix, ids);
        }

        // 兼容把 .minecraft 内容直接放在压缩包根部的包（versions/... 直接位于根目录）。
        List<string> rootIds = FindVersionIds(entries, "");
        return rootIds.Count > 0 ? new LazyPackLayout("", rootIds) : null;
    }

    private static List<string> FindVersionIds(IReadOnlyList<string> entries, string prefix)
    {
        string versionsPrefix = prefix + "versions/";
        var ids = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (string entry in entries)
        {
            if (!entry.StartsWith(versionsPrefix, StringComparison.OrdinalIgnoreCase)) continue;
            string rest = entry[versionsPrefix.Length..];
            string[] parts = rest.Split('/');
            if (parts.Length != 2) continue;
            string id = parts[0];
            if (id.Length == 0 || id is "." or "..") continue;
            // 现成版本至少要有 <id>.json 或 <id>.jar 之一。
            bool isJson = parts[1].Equals(id + ".json", StringComparison.OrdinalIgnoreCase);
            bool isJar = parts[1].Equals(id + ".jar", StringComparison.OrdinalIgnoreCase);
            if (!isJson && !isJar) continue;
            try { id = ModpackInstance.NormalizeRelativePath(id); }
            catch (InvalidDataException) { continue; }
            ids.Add(id);
        }
        return ids.Order(StringComparer.OrdinalIgnoreCase).ToList();
    }

    public static Task<ModpackInstallResult> InstallAsync(
        string zipPath, string mcDir, Action<int, string> reportProgress,
        CancellationToken cancellationToken = default)
        => InstallCoreAsync(zipPath, mcDir, reportProgress, cancellationToken);

    private static async Task<ModpackInstallResult> InstallCoreAsync(
        string zipPath, string mcDir, Action<int, string> reportProgress,
        CancellationToken cancellationToken)
    {
        if (!File.Exists(zipPath))
            throw new FileNotFoundException("找不到懒人包文件", zipPath);
        if (string.IsNullOrWhiteSpace(mcDir))
            throw new ArgumentException("游戏目录不能为空。", nameof(mcDir));
        ArgumentNullException.ThrowIfNull(reportProgress);

        mcDir = Path.GetFullPath(mcDir);
        Directory.CreateDirectory(mcDir);

        using var archive = ZipFile.OpenRead(zipPath);
        LazyPackLayout layout = Detect(archive)
            ?? throw new InvalidDataException("未在压缩包中找到 .minecraft 游戏目录（缺少 versions/<版本>/<版本>.json 或 .jar），无法识别为懒人包。");

        reportProgress(2, $"识别到懒人包：内置游戏版本 {string.Join("、", layout.VersionIds)}");

        // 第一遍：收集并校验全部待解压文件，避免写了一半才发现问题。
        var work = new List<(ZipArchiveEntry Entry, string Relative)>();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        long totalBytes = 0;
        foreach (ZipArchiveEntry entry in archive.Entries)
        {
            cancellationToken.ThrowIfCancellationRequested();
            string name = entry.FullName.Replace('\\', '/');
            if (name.EndsWith('/')) continue;

            int attributes = entry.ExternalAttributes;
            bool unixSymlink = (attributes >> 16 & 0xF000) == 0xA000;
            if (unixSymlink || (attributes & (int)FileAttributes.ReparsePoint) != 0)
                throw new InvalidDataException($"懒人包包含符号链接/重解析点：{name}");

            string relative;
            if (layout.ContentRoot.Length == 0)
            {
                relative = name;
            }
            else
            {
                if (!name.StartsWith(layout.ContentRoot, StringComparison.OrdinalIgnoreCase))
                    continue; // 跳过压缩包内 .minecraft 之外的文件（如说明文件）
                relative = name[layout.ContentRoot.Length..];
            }
            if (relative.Length == 0) continue;
            relative = ModpackInstance.NormalizeRelativePath(relative);

            totalBytes += entry.Length;
            if (totalBytes > MaxTotalExtractBytes)
                throw new InvalidDataException("懒人包解压后体积超过 16 GB 上限，已停止安装。");
            if (!seen.Add(relative))
                throw new InvalidDataException($"懒人包中存在重复文件：{relative}");

            string target = ModpackInstance.ResolvePath(mcDir, relative);
            ModpackInstance.EnsureSafeTarget(mcDir, target);
            work.Add((entry, relative));
        }

        if (work.Count == 0)
            throw new InvalidDataException("懒人包中没有可安装的文件。");

        foreach (string relative in seen)
        {
            int separator = relative.LastIndexOf('/');
            while (separator >= 0)
            {
                if (seen.Contains(relative[..separator]))
                    throw new InvalidDataException($"懒人包文件与目录路径冲突：{relative}");
                separator = relative.LastIndexOf('/', separator - 1);
            }
        }

        // 第二遍：逐个解压。覆盖同名文件（懒人包本就是整体替换），
        // 但 launcher_profiles*.json 保留用户现有配置，不覆盖。
        int done = 0, overwritten = 0, skippedLauncherProfiles = 0;
        foreach ((ZipArchiveEntry entry, string relative) in work)
        {
            cancellationToken.ThrowIfCancellationRequested();

            string fileName = Path.GetFileName(relative);
            if (LauncherProfileNames.Contains(fileName, StringComparer.OrdinalIgnoreCase) &&
                relative.IndexOf('/') < 0)
            {
                skippedLauncherProfiles++;
                done++;
                continue;
            }

            string target = ModpackInstance.ResolvePath(mcDir, relative);
            Directory.CreateDirectory(Path.GetDirectoryName(target)!);
            if (File.Exists(target)) overwritten++;
            await using (Stream source = entry.Open())
            await using (var destination = new FileStream(target, FileMode.Create, FileAccess.Write, FileShare.None))
            {
                await source.CopyToAsync(destination, cancellationToken);
            }

            done++;
            int percent = 5 + (int)(90.0 * done / work.Count);
            reportProgress(percent, $"正在解压（{done}/{work.Count}）{relative}");
        }

        if (overwritten > 0)
            reportProgress(96, $"已覆盖 {overwritten} 个已存在的文件。");
        if (skippedLauncherProfiles > 0)
            reportProgress(96, "已保留现有的启动器配置（launcher_profiles.json），未被懒人包覆盖。");

        var (minecraft, loaderName, loaderVersion) = ReadVersionInfo(mcDir, layout.VersionIds);
        string versionId = string.Join("、", layout.VersionIds);
        string packName = Path.GetFileNameWithoutExtension(zipPath);
        if (string.IsNullOrWhiteSpace(packName)) packName = "懒人包";

        reportProgress(100, $"懒人包安装完成：{packName}");
        return new ModpackInstallResult(packName, "local", minecraft, loaderName, loaderVersion,
            versionId, mcDir, work.Count - skippedLauncherProfiles, "lazy");
    }

    private static (string Minecraft, string LoaderName, string LoaderVersion) ReadVersionInfo(
        string mcDir, IReadOnlyList<string> versionIds)
    {
        string? minecraft = null;
        string loaderName = "", loaderVersion = "";
        foreach (string id in versionIds)
        {
            string jsonPath = Path.Combine(mcDir, "versions", id, id + ".json");
            try
            {
                using JsonDocument document = JsonDocument.Parse(File.ReadAllText(jsonPath));
                JsonElement root = document.RootElement;

                if (root.TryGetProperty("inheritsFrom", out JsonElement inheritsFrom) &&
                    inheritsFrom.ValueKind == JsonValueKind.String &&
                    inheritsFrom.GetString() is { Length: > 0 } parent)
                {
                    minecraft ??= parent;
                }
                else
                {
                    minecraft ??= id;
                }

                if (loaderName.Length == 0 &&
                    root.TryGetProperty("libraries", out JsonElement libraries) &&
                    libraries.ValueKind == JsonValueKind.Array)
                {
                    foreach (JsonElement library in libraries.EnumerateArray())
                    {
                        if (!library.TryGetProperty("name", out JsonElement nameElement) ||
                            nameElement.GetString() is not { } coordinate) continue;
                        (string marker, string loader)[] markers =
                        {
                            ("net.neoforged:", "NeoForge"),
                            ("net.minecraftforge:", "Forge"),
                            ("net.fabricmc:fabric-loader:", "Fabric"),
                            ("org.quiltmc:quilt-loader:", "Quilt"),
                            ("optifine:", "Optifine")
                        };
                        foreach (var (marker, loader) in markers)
                        {
                            int index = coordinate.IndexOf(marker, StringComparison.OrdinalIgnoreCase);
                            if (index < 0) continue;
                            string[] parts = coordinate[(index + marker.Length)..].Split(':');
                            loaderName = loader;
                            loaderVersion = parts.Length > 0 ? parts[^1].Trim() : "";
                            break;
                        }
                        if (loaderName.Length > 0) break;
                    }
                }
            }
            catch (Exception ex) when (ex is IOException or JsonException or UnauthorizedAccessException)
            {
                // 版本信息仅用于展示，读取失败不影响安装结果。
            }
        }
        return (minecraft ?? "未知", loaderName, loaderVersion);
    }
}
