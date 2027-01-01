using System;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Threading.Tasks;

namespace QuickMinecraftDownloader.Services
{
    public static class ModpackInstaller
    {
        private const int MaxNestingDepth = 3;
        private const long MaxNestedPackBytes = 16L * 1024 * 1024 * 1024; // 单个嵌套包上限 16 GB
        private const int MaxNestedCandidates = 64;

        private sealed record NestedCandidate(ZipArchiveEntry Entry, string Kind, int Depth);

        private sealed class NestedSearchState
        {
            public int RemainingCandidates { get; set; } = MaxNestedCandidates;
            public bool DepthLimitReached { get; set; }
        }

        /// <summary>
        /// 安装整合包的总入口。
        /// 支持：Modrinth .mrpack、CurseForge ZIP（根目录 manifest.json）、
        /// 懒人包（含 .minecraft 的 ZIP）、以及内嵌上述包的嵌套 ZIP。
        /// </summary>
        /// <param name="modpackFilePath">整合包文件路径（如 .mrpack）</param>
        /// <param name="mcDir">目标 .minecraft 目录</param>
        /// <param name="reportProgress">进度回调 (百分比, 提示文本)</param>
        /// <param name="installGameAndLoader">用于安装游戏本体和加载器的委托（需传入具体的 MC 版本和加载器信息）</param>
        public static async Task<ModpackInstallResult> InstallAsync(
            string modpackFilePath,
            string mcDir,
            Action<int, string> reportProgress,
            Func<string, string, string, Action<int, string>, Task> installGameAndLoader,
            Action<DownloadProgressInfo>? reportFileProgress = null,
            HttpClient? httpClient = null,
            string? curseForgeApiKey = null,
            DownloadSettings? downloadSettings = null,
            CancellationToken cancellationToken = default,
            int nestingDepth = 0)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (!File.Exists(modpackFilePath))
                throw new FileNotFoundException("找不到整合包文件", modpackFilePath);

            string extension = Path.GetExtension(modpackFilePath).ToLowerInvariant();

            switch (extension)
            {
                case ".mrpack":
                    return await ModrinthPackInstaller.InstallAsync(
                        modpackFilePath, mcDir, reportProgress, installGameAndLoader, reportFileProgress, httpClient,
                        downloadSettings, cancellationToken);

                case ".zip":
                    return await InstallZipAsync(
                        modpackFilePath, mcDir, reportProgress, installGameAndLoader, reportFileProgress,
                        httpClient, curseForgeApiKey, downloadSettings, cancellationToken, nestingDepth);

                default:
                    throw new NotSupportedException($"暂不支持该整合包格式：{extension}");
            }
        }

        /// <summary>识别 ZIP 的真实类型（CurseForge / Modrinth / 懒人包 / 嵌套包）并分发安装。</summary>
        private static async Task<ModpackInstallResult> InstallZipAsync(
            string zipPath, string mcDir, Action<int, string> reportProgress,
            Func<string, string, string, Action<int, string>, Task> installGameAndLoader,
            Action<DownloadProgressInfo>? reportFileProgress, HttpClient? httpClient,
            string? curseForgeApiKey, DownloadSettings? downloadSettings,
            CancellationToken cancellationToken, int nestingDepth)
        {
            ZipArchive archive;
            try
            {
                archive = ZipFile.OpenRead(zipPath);
            }
            catch (InvalidDataException ex)
            {
                throw new InvalidDataException("无法打开 ZIP 文件，文件可能已损坏或不是有效的 ZIP 压缩包。", ex);
            }

            using (archive)
            {
                if (HasRootFile(archive, "manifest.json"))
                {
                    return await CurseForgePackInstaller.InstallAsync(
                        zipPath, mcDir, curseForgeApiKey ?? "", reportProgress,
                        installGameAndLoader, reportFileProgress, httpClient, downloadSettings, cancellationToken);
                }

                if (HasRootFile(archive, "modrinth.index.json"))
                {
                    return await ModrinthPackInstaller.InstallAsync(
                        zipPath, mcDir, reportProgress, installGameAndLoader, reportFileProgress, httpClient,
                        downloadSettings, cancellationToken);
                }

                if (LazyPackInstaller.Detect(archive) is not null)
                {
                    reportProgress(0, "识别为懒人包（内置 .minecraft 游戏目录），开始安装...");
                    return await LazyPackInstaller.InstallAsync(zipPath, mcDir, reportProgress, cancellationToken);
                }

                var search = new NestedSearchState();
                NestedCandidate? nested = await FindNestedPackAsync(archive, nestingDepth,
                    search, cancellationToken);
                if (nested is not null)
                {
                    return await InstallNestedAsync(nested, zipPath, mcDir, reportProgress,
                        installGameAndLoader, reportFileProgress, httpClient, curseForgeApiKey,
                        downloadSettings, cancellationToken, nestingDepth);
                }

                if (search.DepthLimitReached)
                    throw new InvalidDataException($"嵌套层级过多（超过 {MaxNestingDepth} 层），已停止安装。");

                throw new InvalidDataException(
                    "无法识别该 ZIP：它既不是 CurseForge 整合包（缺少根目录 manifest.json），" +
                    "也不是 Modrinth 整合包（缺少根目录 modrinth.index.json），" +
                    "也不是包含 .minecraft 游戏目录的懒人包，且其中未找到可安装的 .mrpack / CurseForge ZIP 嵌套包。");
            }
        }

        private static bool HasRootFile(ZipArchive archive, string fileName) =>
            archive.Entries.Any(e =>
                string.Equals(e.FullName.Replace('\\', '/'), fileName, StringComparison.OrdinalIgnoreCase));

        /// <summary>在 ZIP 中查找作为整合包的内嵌文件（.mrpack，或内容像 CurseForge/Modrinth/懒人包 的 .zip）。</summary>
        private static async Task<NestedCandidate?> FindNestedPackAsync(ZipArchive archive, int nestingDepth,
            NestedSearchState search, CancellationToken cancellationToken)
        {
            var candidates = new List<NestedCandidate>();
            foreach (ZipArchiveEntry entry in archive.Entries)
            {
                cancellationToken.ThrowIfCancellationRequested();
                string name = entry.FullName.Replace('\\', '/');
                if (name.EndsWith('/')) continue;
                string lower = name.ToLowerInvariant();
                int depth = name.Count(c => c == '/');
                bool isMrpack = lower.EndsWith(".mrpack", StringComparison.Ordinal);
                bool isZip = lower.EndsWith(".zip", StringComparison.Ordinal);
                if ((!isMrpack && !isZip) || entry.Length > MaxNestedPackBytes) continue;
                if (nestingDepth >= MaxNestingDepth)
                {
                    search.DepthLimitReached = true;
                    continue;
                }

                if (isMrpack)
                {
                    candidates.Add(new NestedCandidate(entry, "mrpack", depth));
                }
                else
                {
                    // 整次识别共享候选预算，避免多层容器将探测次数成倍放大。
                    if (search.RemainingCandidates <= 0) break;
                    search.RemainingCandidates--;
                    string? kind = await SniffNestedZipAsync(entry, nestingDepth + 1,
                        search, cancellationToken);
                    if (kind is not null)
                        candidates.Add(new NestedCandidate(entry, kind, depth));
                }
            }

            return candidates
                .OrderBy(c => c.Depth)
                .ThenBy(c => c.Entry.FullName.Length)
                .FirstOrDefault();
        }

        /// <summary>打开内嵌 ZIP 判断其是否为可安装的包，返回类型标识；无法识别时返回 null。</summary>
        private static async Task<string?> SniffNestedZipAsync(ZipArchiveEntry entry, int nestingDepth,
            NestedSearchState search, CancellationToken cancellationToken)
        {
            try
            {
                string tempPath = Path.Combine(Path.GetTempPath(), "qmcd-nested-probe-" + Guid.NewGuid().ToString("N") + ".zip");
                // ZipArchive 会完整缓冲不可定位流；使用磁盘暂存，并在所有退出路径上自动删除。
                await using var staged = new FileStream(tempPath, FileMode.CreateNew, FileAccess.ReadWrite,
                    FileShare.None, 81920, FileOptions.Asynchronous | FileOptions.DeleteOnClose);
                await CopyNestedEntryAsync(entry, staged, cancellationToken);
                staged.Position = 0;
                using var inner = new ZipArchive(staged, ZipArchiveMode.Read, leaveOpen: true);
                if (HasRootFile(inner, "manifest.json")) return "curseforge";
                if (HasRootFile(inner, "modrinth.index.json")) return "mrpack";
                if (LazyPackInstaller.Detect(inner) is not null) return "lazy";
                return await FindNestedPackAsync(inner, nestingDepth, search, cancellationToken)
                    is not null ? "nested" : null;
            }
            catch (InvalidDataException)
            {
                // 内嵌 ZIP 损坏或无法解析时视为普通文件，不作为整合包处理。
                return null;
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                throw new IOException($"无法读取或暂存嵌套 ZIP「{entry.FullName}」：{ex.Message}", ex);
            }
        }

        private static async Task CopyNestedEntryAsync(ZipArchiveEntry entry, Stream destination,
            CancellationToken cancellationToken)
        {
            await using Stream source = entry.Open();
            byte[] buffer = new byte[81920];
            long copied = 0;
            int count;
            while ((count = await source.ReadAsync(buffer, cancellationToken)) > 0)
            {
                copied += count;
                if (copied > MaxNestedPackBytes)
                    throw new InvalidDataException($"嵌套包文件过大：{entry.FullName}");
                await destination.WriteAsync(buffer.AsMemory(0, count), cancellationToken);
            }
        }

        private static async Task<ModpackInstallResult> InstallNestedAsync(
            NestedCandidate candidate, string outerZipPath, string mcDir,
            Action<int, string> reportProgress,
            Func<string, string, string, Action<int, string>, Task> installGameAndLoader,
            Action<DownloadProgressInfo>? reportFileProgress, HttpClient? httpClient,
            string? curseForgeApiKey, DownloadSettings? downloadSettings,
            CancellationToken cancellationToken, int nestingDepth)
        {
            if (nestingDepth >= MaxNestingDepth)
                throw new InvalidDataException($"嵌套层级过多（超过 {MaxNestingDepth} 层），已停止安装。");

            string innerName = Path.GetFileName(candidate.Entry.FullName.Replace('\\', '/'));
            if (string.IsNullOrWhiteSpace(innerName))
                innerName = candidate.Kind == "mrpack" ? "nested.mrpack" : "nested.zip";
            innerName = string.Concat(innerName.Select(c => Path.GetInvalidFileNameChars().Contains(c) ? '_' : c));
            if (!innerName.EndsWith(".mrpack", StringComparison.OrdinalIgnoreCase) &&
                !innerName.EndsWith(".zip", StringComparison.OrdinalIgnoreCase))
            {
                innerName += candidate.Kind == "mrpack" ? ".mrpack" : ".zip";
            }

            string kindLabel = candidate.Kind switch
            {
                "mrpack" => "Modrinth 整合包",
                "curseforge" => "CurseForge 整合包",
                "nested" => "ZIP 整合包容器",
                _ => "懒人包"
            };
            string outerName = Path.GetFileName(outerZipPath);
            string tempDir = Path.Combine(Path.GetTempPath(), "qmcd-nested-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(tempDir);
            string tempPath = Path.Combine(tempDir, innerName);
            try
            {
                reportProgress(1, $"检测到嵌套{kindLabel}：{innerName}（位于 {outerName}），正在解压...");
                await using (var destination = new FileStream(tempPath, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                {
                    await CopyNestedEntryAsync(candidate.Entry, destination, cancellationToken);
                }
                reportProgress(3, $"嵌套{kindLabel}解压完成，开始安装...");

                return await InstallAsync(tempPath, mcDir, reportProgress, installGameAndLoader,
                    reportFileProgress, httpClient, curseForgeApiKey, downloadSettings,
                    cancellationToken, nestingDepth + 1);
            }
            finally
            {
                try
                {
                    if (Directory.Exists(tempDir)) Directory.Delete(tempDir, recursive: true);
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
                {
                    System.Diagnostics.Debug.WriteLine($"无法清理嵌套包暂存目录 {tempDir}: {ex.Message}");
                }
            }
        }
    }
}
