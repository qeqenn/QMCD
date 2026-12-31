using Optifine.Installer;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Net.Http;
using System.Text.Json;
using System.Threading.Tasks;
using System.Xml.Linq;

namespace QuickMinecraftDownloader.Services
{
    public static class LoaderVersionChecker
    {
        private static readonly HttpClient _http = new HttpClient
        {
            Timeout = TimeSpan.FromSeconds(20)
        };

        private static async Task<string> GetStringWithRetryAsync(
    string url, int maxRetries = 2, CancellationToken token = default)
        {
            Exception? lastEx = null;

            for (int i = 0; i < maxRetries; i++)
            {
                // 单源 8 秒超时，快速失败换下一个
                using var cts = CancellationTokenSource.CreateLinkedTokenSource(token);
                cts.CancelAfter(TimeSpan.FromSeconds(8));

                try
                {
                    System.Diagnostics.Debug.WriteLine($"[Fallback] 尝试：{url}（第 {i + 1} 次）");
                    return await _http.GetStringAsync(url, cts.Token);
                }
                catch (TaskCanceledException) when (!token.IsCancellationRequested)
                {
                    // 超时：不重试，直接换下一个源
                    lastEx = new TimeoutException($"请求超时（8s）：{url}");
                    System.Diagnostics.Debug.WriteLine($"[Fallback] 超时：{url}");
                    break;
                }
                catch (HttpRequestException ex) when (i < maxRetries - 1)
                {
                    lastEx = ex;
                    System.Diagnostics.Debug.WriteLine($"[Fallback] 失败：{url} | {ex.Message}");
                    await Task.Delay(500 * (1 << i), token);
                }
            }

            throw lastEx ?? new HttpRequestException($"请求失败：{url}");
        }

        private static async Task<string> GetStringWithFallbackAsync(
    IEnumerable<string> urls, CancellationToken token = default)
        {
            var errors = new List<string>();
            var sw = System.Diagnostics.Stopwatch.StartNew();

            foreach (var url in urls)
            {
                try
                {
                    string result = await GetStringWithRetryAsync(url, maxRetries: 2, token);

                    // HTML 校验
                    string trimmed = result.TrimStart();
                    if (trimmed.StartsWith("<!DOCTYPE html", StringComparison.OrdinalIgnoreCase) ||
                        trimmed.StartsWith("<html", StringComparison.OrdinalIgnoreCase))
                    {
                        throw new InvalidDataException($"返回 HTML 而非数据：{url}");
                    }

                    System.Diagnostics.Debug.WriteLine(
                        $"[Fallback] 成功：{url}（总耗时 {sw.ElapsedMilliseconds}ms）");
                    return result;
                }
                catch (OperationCanceledException) when (token.IsCancellationRequested)
                {
                    throw;   // 用户主动取消，不当作失败
                }
                catch (Exception ex)
                {
                    errors.Add($"{url} → {ex.Message}");
                    System.Diagnostics.Debug.WriteLine(
                        $"[Fallback] 失败：{url} | {ex.Message}（累计 {sw.ElapsedMilliseconds}ms）");
                }
            }

            throw new HttpRequestException(
                "所有源均不可用：\n" + string.Join("\n", errors));
        }

        /// <summary>获取四个加载器针对指定 MC 版本的可用版本列表</summary>
        public static async Task<Dictionary<string, List<string>>> GetAllAsync(string mcVersion)
        {
            var results = new Dictionary<string, List<string>>
            {
                ["Forge"] = new(),
                ["NeoForge"] = new(),
                ["Fabric"] = new(),
                ["Optifine"] = new()
            };

            var tasks = new (string key, Task<List<string>> task)[]
            {
        ("Forge",    GetForgeVersionsAsync(mcVersion)),
        ("NeoForge", GetNeoForgeVersionsAsync(mcVersion)),   // ← 必须有这行
        ("Fabric",   GetFabricVersionsAsync(mcVersion)),
        ("Optifine", GetOptifineVersionsAsync(mcVersion))
            };

            foreach (var (key, task) in tasks)
            {
                try
                {
                    results[key] = await task;
                    System.Diagnostics.Debug.WriteLine($"[GetAll] {key} 查到 {results[key].Count} 个版本");
                }
                catch (Exception ex)
                {
                    System.Diagnostics.Debug.WriteLine($"[GetAll] {key} 失败：{ex.Message}");
                    results[key] = new List<string>();
                }
            }

            return results;
        }

        // ---------- Forge：精确前缀匹配 ----------
        private static async Task<List<string>> GetForgeVersionsAsync(string mcVersion)
        {
            var urls = new[]
            {
        "https://files.minecraftforge.net/net/minecraftforge/forge/maven-metadata.json",
        "https://bmclapi2.bangbang93.com/maven/net/minecraftforge/forge/maven-metadata.json",
        "https://bsmirror.hkmc.online/maven/net/minecraftforge/forge/maven-metadata.json"
    };

            string json = await GetStringWithFallbackAsync(urls);
            using var doc = JsonDocument.Parse(json);

            if (!doc.RootElement.TryGetProperty(mcVersion, out var arr))
                return new List<string>();

            return SortLoaderVersions(arr.EnumerateArray()
                .Select(x => x.GetString())
                .OfType<string>()
                .Where(v => !string.IsNullOrEmpty(v)));
        }

        /// <summary>
        /// 按版本号比较加载器版本：数字段按数值比较（21.1.172 &gt; 21.1.99），
        /// 同号时预发布后缀（如 -beta）低于正式版。
        /// </summary>
        public static int CompareLoaderVersions(string left, string right)
        {
            string[] a = left.Split('.', '-', '+', '_');
            string[] b = right.Split('.', '-', '+', '_');
            int shared = Math.Min(a.Length, b.Length);
            for (int i = 0; i < shared; i++)
            {
                bool aNumeric = long.TryParse(a[i], out long aValue);
                bool bNumeric = long.TryParse(b[i], out long bValue);
                if (aNumeric && bNumeric)
                {
                    int compared = aValue.CompareTo(bValue);
                    if (compared != 0) return compared;
                }
                else if (aNumeric != bNumeric)
                {
                    return aNumeric ? 1 : -1;
                }
                else
                {
                    int compared = string.Compare(a[i], b[i], StringComparison.OrdinalIgnoreCase);
                    if (compared != 0) return compared;
                }
            }
            if (a.Length == b.Length) return 0;
            bool leftLonger = a.Length > b.Length;
            string extra = (leftLonger ? a : b)[shared];
            // 多出的数字段表示更大的版本（1.2.1 > 1.2），多出的非数字后缀表示预发布（21.0.1-beta < 21.0.1）。
            bool extraNumeric = long.TryParse(extra, out _);
            return leftLonger == extraNumeric ? 1 : -1;
        }

        /// <summary>按版本号从新到旧排序，避免字符串排序把 21.1.99 排到 21.1.172 前面。</summary>
        public static List<string> SortLoaderVersions(IEnumerable<string> versions)
        {
            var list = versions.ToList();
            list.Sort((a, b) => CompareLoaderVersions(b, a));
            return list;
        }

        // ---------- NeoForge：按数字段精确匹配 ----------
        /// <summary>
        /// 计算 NeoForge 版本号前缀：MC 1.20.2 → "20.2."，MC 1.21（无补丁号）→ "21.0."，MC 26.1 → "26.1."；
        /// 无法识别的版本（如快照）返回空串。
        /// </summary>
        public static string GetNeoForgeVersionPrefix(string mcVersion)
        {
            var mcParts = mcVersion.Split('.');

            // 分支 A：处理 Minecraft 1.x 旧格式 (对应 NeoForge 旧版命名规则)
            if (mcParts.Length >= 2 && mcParts[0] == "1")
            {
                // 旧规则：MC 1.20.2 -> NeoForge 以 "20.2." 开头；MC 1.21 没有补丁号，对应 "21.0."
                return mcParts.Length >= 3
                    ? $"{mcParts[1]}.{mcParts[2]}."
                    : $"{mcParts[1]}.0.";
            }
            // 分支 B：处理 Minecraft 26.x+ 新格式 (对应 NeoForge 新版命名规则)
            if (mcParts.Length >= 2 && int.TryParse(mcParts[0], out _))
            {
                // 新规则：MC 26.1 -> NeoForge 以 "26.1." 开头
                // 前三位 (年.季.热修) 对应 MC 版本，因此我们用 "年.季." 作为前缀。
                // 如果 MC 版本自带热修号 (如 26.1.1)，则要求更精确的 "26.1.1." 前缀。
                return mcParts.Length >= 3
                    ? $"{mcParts[0]}.{mcParts[1]}.{mcParts[2]}."  // MC 26.1.1 -> 匹配 "26.1.1."
                    : $"{mcParts[0]}.{mcParts[1]}.";              // MC 26.1 -> 匹配 "26.1."
            }
            return "";
        }

        private static async Task<List<string>> GetNeoForgeVersionsAsync(string mcVersion)
        {
            try
            {
                if (mcVersion == "1.20.1")
                    return await GetNeoForge1201VersionsAsync();

                var urls = new[]
{
    "https://neoforged.forgecdn.net/releases/net/neoforged/neoforge/maven-metadata.xml",
    "https://maven.neoforged.net/releases/net/neoforged/neoforge/maven-metadata.xml",
    "https://bmclapi2.bangbang93.com/maven/net/neoforged/neoforge/maven-metadata.xml"
};

                string xml = await GetStringWithFallbackAsync(urls);
                var doc = XDocument.Parse(xml);
                var allVersions = doc.Descendants("version").Select(e => e.Value).ToList();
                string expectedPrefix = GetNeoForgeVersionPrefix(mcVersion);
                return string.IsNullOrEmpty(expectedPrefix)
                    ? new List<string>()
                    : SortLoaderVersions(allVersions
                        .Where(v => v.StartsWith(expectedPrefix, StringComparison.OrdinalIgnoreCase)));
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"[NeoForge] 查询失败：{ex.Message}");
                return new List<string>();
            }
        }

        // ---------- NeoForge 1.20.1：仍发布在 net.neoforged:forge 下 ----------
        private static async Task<List<string>> GetNeoForge1201VersionsAsync()
        {
            var urls = new[]
            {
                "https://maven.neoforged.net/releases/net/neoforged/forge/maven-metadata.xml",
                "https://bmclapi2.bangbang93.com/maven/net/neoforged/forge/maven-metadata.xml"
            };
            string xml = await GetStringWithFallbackAsync(urls);
            return NormalizeNeoForge1201Versions(XDocument.Parse(xml).Descendants("version").Select(e => e.Value));
        }

        /// <summary>
        /// 规范化 NeoForge 1.20.1 的 maven 版本：元数据中同时存在 "1.20.1-47.1.x" 和 "47.1.x" 两种写法，
        /// 统一去掉 Minecraft 前缀并按版本号从新到旧排序（与主界面“加载器版本”列表的取值格式一致）。
        /// </summary>
        public static List<string> NormalizeNeoForge1201Versions(IEnumerable<string> metadataVersions)
        {
            const string prefix = "1.20.1-";
            return SortLoaderVersions(metadataVersions
                .Where(v => v.StartsWith(prefix, StringComparison.Ordinal) || v.StartsWith("47.", StringComparison.Ordinal))
                .Select(v => v.StartsWith(prefix, StringComparison.Ordinal) ? v[prefix.Length..] : v)
                .Where(v => v.Length > 0)
                .Distinct(StringComparer.Ordinal));
        }

        // ---------- Fabric：官方 JSON API ----------
        private static async Task<List<string>> GetFabricVersionsAsync(string mcVersion)
        {
            try
            {
                string apiPath = $"v2/versions/loader/{Uri.EscapeDataString(mcVersion)}/";
                var urls = new[]
                {
        $"https://meta.fabricmc.net/{apiPath}",
        $"https://bmclapi2.bangbang93.com/fabric-meta/{apiPath}"
    };

                string json = await GetStringWithFallbackAsync(urls);
                using var doc = JsonDocument.Parse(json);

                // 返回数组，每项形如 { "loader": { "version": "0.15.7", ... } }
                var list = doc.RootElement.EnumerateArray()
                    .Select(x =>
                    {
                        if (x.TryGetProperty("loader", out var loader) &&
                            loader.TryGetProperty("version", out var ver))
                            return ver.GetString();
                        return null;
                    })
                    .OfType<string>()
                    .Where(v => !string.IsNullOrEmpty(v))
                    .ToList();

                return list;
            }
            catch { return new List<string>(); }
        }

        // ---------- OptiFine：BMCLAPI 镜像 ----------
        private static async Task<List<string>> GetOptifineVersionsAsync(string mcVersion)
        {
            try
            {
                var installer = new OptifineInstaller(new HttpClient());
                var allVersions = await installer.GetOptifineVersionsAsync();

                return FilterOptifineVersions(allVersions, mcVersion);
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"[Optifine] 查询失败: {ex.Message}");
                return new List<string>();
            }
        }

        // 使用库模型的游戏版本字段，避免显示名称中的前缀和预览版后缀影响匹配。
        internal static List<string> FilterOptifineVersions(IEnumerable<OptifineVersion> versions, string mcVersion) =>
            versions.Where(v => string.Equals(v.MinecraftVersion, mcVersion, StringComparison.OrdinalIgnoreCase))
                .Select(v => v.Version)
                .OrderByDescending(v => v)
                .ToList();

        internal static OptifineVersion SelectOptifineVersion(
            IEnumerable<OptifineVersion> versions, string mcVersion, string optifineVersion)
        {
            var selected = versions.FirstOrDefault(v =>
                string.Equals(v.Version, optifineVersion, StringComparison.OrdinalIgnoreCase))
                ?? throw new InvalidOperationException($"在 OptiFine 库中未找到版本: {optifineVersion}");
            if (!string.Equals(selected.MinecraftVersion, mcVersion, StringComparison.OrdinalIgnoreCase))
                throw new InvalidOperationException(
                    $"OptiFine 版本 {optifineVersion} 适用于 Minecraft {selected.MinecraftVersion}，与请求的 Minecraft {mcVersion} 不匹配。");
            return selected;
        }
    }
}
