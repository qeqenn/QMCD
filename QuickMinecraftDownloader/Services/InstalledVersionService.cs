using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using System.Threading.Tasks;

namespace QuickMinecraftDownloader.Services
{
    /// <summary>
    /// Finds installed game profiles by their declared Minecraft and loader metadata,
    /// and installs the lightweight Fabric/Quilt profiles returned by their metadata APIs.
    /// </summary>
    public static class InstalledVersionService
    {
        private const string FabricProfileUrl = "https://meta.fabricmc.net/v2/versions/loader/{0}/{1}/profile/json";
        private const string QuiltProfileUrl = "https://meta.quiltmc.org/v3/versions/loader/{0}/{1}/profile/json";
        private const string UserAgent = "QuickMinecraftDownloader/1.0";
        private const string DefaultMavenRepository = "https://libraries.minecraft.net/";
        private static readonly HttpClient SharedHttpClient = new HttpClient();
        private static readonly Regex NumericMinecraftPrefix =
            new Regex(@"^(?<mc>[0-9]+(?:\.[0-9]+){1,2})-(?<loader>[0-9]+(?:\.[0-9A-Za-z_+-]+)*)$", RegexOptions.CultureInvariant);

        private static readonly HashSet<string> WindowsReservedNames = new HashSet<string>(
            new[] { "CON", "PRN", "AUX", "NUL" }
                .Concat(Enumerable.Range(1, 9).Select(i => "COM" + i))
                .Concat(Enumerable.Range(1, 9).Select(i => "LPT" + i)),
            StringComparer.OrdinalIgnoreCase);

        public static async Task<string> FindAsync(
            string mcDir,
            string minecraftVersion,
            string loaderName,
            string loaderVersion)
        {
            ValidateVersion(minecraftVersion, nameof(minecraftVersion));

            string normalizedLoader = NormalizeLoaderName(loaderName);
            bool vanilla = normalizedLoader.Length == 0;
            if (vanilla)
            {
                if (!string.IsNullOrEmpty(loaderVersion))
                    throw new ArgumentException("原版配置不应提供加载器版本。", nameof(loaderVersion));
            }
            else
            {
                ValidateVersion(loaderVersion, nameof(loaderVersion));
                if (normalizedLoader == "Forge")
                    _ = GetForgeArtifactVersion(minecraftVersion, loaderVersion);
            }

            string root = GetVersionsRoot(mcDir);
            if (!Directory.Exists(root))
                throw new DirectoryNotFoundException($"找不到 Minecraft 版本目录：{root}");

            var matches = new List<string>();
            foreach (string profileDirectory in Directory.EnumerateDirectories(root))
            {
                string directoryId = Path.GetFileName(profileDirectory);
                if (!IsSafeProfileId(directoryId) ||
                    directoryId.StartsWith("qmcd-", StringComparison.OrdinalIgnoreCase))
                {
                    continue;
                }

                string jsonPath = Path.Combine(profileDirectory, directoryId + ".json");
                if (!File.Exists(jsonPath))
                    continue;

                try
                {
                    ModpackInstance.EnsureSafeTarget(mcDir, jsonPath);
                    string jsonText = await File.ReadAllTextAsync(jsonPath).ConfigureAwait(false);
                    JsonNode? profile = JsonNode.Parse(jsonText);
                    if (profile is not JsonObject obj ||
                        !string.Equals(ReadString(obj["id"]), directoryId, StringComparison.Ordinal) ||
                        string.IsNullOrWhiteSpace(ReadString(obj["mainClass"])))
                    {
                        continue;
                    }

                    string? inheritsFrom = ReadString(obj["inheritsFrom"]);
                    if (vanilla)
                    {
                        if (string.Equals(directoryId, minecraftVersion, StringComparison.Ordinal) &&
                            string.IsNullOrEmpty(inheritsFrom) &&
                            IsVanillaMainClass(ReadString(obj["mainClass"])!))
                        {
                            var libraries = ReadLibraries(obj);
                            if (!HasAnyLoaderLibrary(libraries))
                                matches.Add(directoryId);
                        }

                        continue;
                    }

                    if (!string.Equals(inheritsFrom, minecraftVersion, StringComparison.Ordinal))
                        continue;

                    var profileLibraries = ReadLibraries(obj);
                    if (MatchesLoader(obj, profileLibraries, normalizedLoader, minecraftVersion, loaderVersion))
                        matches.Add(directoryId);
                }
                catch (JsonException)
                {
                    // A broken, unrelated profile must not prevent valid profiles from being found.
                }
                catch (InvalidDataException)
                {
                    // Ignore malformed profile metadata and continue examining other version directories.
                }
                catch (UnauthorizedAccessException)
                {
                    // Ignore unreadable unrelated profiles.
                }
                catch (IOException)
                {
                    // Ignore unreadable or concurrently changed unrelated profiles.
                }
            }

            if (matches.Count == 0)
            {
                string wanted = vanilla
                    ? $"原版 Minecraft {minecraftVersion}"
                    : $"{normalizedLoader} {loaderVersion}（Minecraft {minecraftVersion}）";
                throw new InvalidOperationException($"未找到精确匹配的已安装版本：{wanted}。");
            }

            string? canonicalId = GetCanonicalId(normalizedLoader, minecraftVersion, loaderVersion);
            if (canonicalId is not null &&
                matches.Contains(canonicalId, StringComparer.Ordinal))
            {
                return canonicalId;
            }

            return matches.OrderBy(id => id, StringComparer.Ordinal).First();
        }

        public static string GetForgeArtifactVersion(string minecraftVersion, string loaderVersion)
        {
            ValidateVersion(minecraftVersion, nameof(minecraftVersion));
            ValidateVersion(loaderVersion, nameof(loaderVersion));

            if (loaderVersion.StartsWith(minecraftVersion + "-", StringComparison.Ordinal))
                return loaderVersion;

            Match prefix = NumericMinecraftPrefix.Match(loaderVersion);
            if (prefix.Success)
            {
                string declaredMinecraftVersion = prefix.Groups["mc"].Value;
                if (!string.Equals(declaredMinecraftVersion, minecraftVersion, StringComparison.Ordinal))
                {
                    throw new ArgumentException(
                        $"Forge 版本“{loaderVersion}”属于 Minecraft {declaredMinecraftVersion}，而不是 {minecraftVersion}。",
                        nameof(loaderVersion));
                }

                return loaderVersion;
            }

            string artifactVersion = minecraftVersion + "-" + loaderVersion;
            ValidateVersion(artifactVersion, nameof(loaderVersion));
            return artifactVersion;
        }

        public static async Task InstallLightweightLoaderAsync(
            string mcDir,
            string minecraftVersion,
            string loaderName,
            string loaderVersion,
            HttpClient? httpClient = null)
        {
            ValidateVersion(minecraftVersion, nameof(minecraftVersion));
            ValidateVersion(loaderVersion, nameof(loaderVersion));
            string normalizedLoader = NormalizeLoaderName(loaderName);
            if (normalizedLoader is not ("Fabric" or "Quilt"))
                throw new ArgumentException("轻量 profile 安装仅支持 Fabric 或 Quilt。", nameof(loaderName));

            HttpClient client = httpClient ?? SharedHttpClient;
            string endpoint = normalizedLoader == "Fabric"
                ? string.Format(
                    CultureInfo.InvariantCulture,
                    FabricProfileUrl,
                    Uri.EscapeDataString(minecraftVersion),
                    Uri.EscapeDataString(loaderVersion))
                : string.Format(
                    CultureInfo.InvariantCulture,
                    QuiltProfileUrl,
                    Uri.EscapeDataString(minecraftVersion),
                    Uri.EscapeDataString(loaderVersion));

            using var request = new HttpRequestMessage(HttpMethod.Get, endpoint);
            request.Headers.UserAgent.ParseAdd(UserAgent);
            using HttpResponseMessage response = await client.SendAsync(request).ConfigureAwait(false);
            response.EnsureSuccessStatusCode();
            string profileText = await response.Content.ReadAsStringAsync().ConfigureAwait(false);

            JsonNode? profile;
            try
            {
                profile = JsonNode.Parse(profileText);
            }
            catch (JsonException ex)
            {
                throw new InvalidDataException("加载器元数据返回的 profile JSON 无效。", ex);
            }

            if (profile is not JsonObject obj)
                throw new InvalidDataException("加载器元数据 profile 必须是 JSON 对象。");

            string? profileId = ReadString(obj["id"]);
            if (!IsSafeProfileId(profileId))
                throw new InvalidDataException("加载器 profile 的 id 不是安全的 Windows 文件名。");

            if (!string.Equals(ReadString(obj["inheritsFrom"]), minecraftVersion, StringComparison.Ordinal))
                throw new InvalidDataException(
                    $"加载器 profile 的 inheritsFrom 与 Minecraft {minecraftVersion} 不一致。");

            if (string.IsNullOrWhiteSpace(ReadString(obj["mainClass"])))
                throw new InvalidDataException("加载器 profile 缺少 mainClass。");

            var libraries = ReadLibraries(obj);
            if (!MatchesLoader(obj, libraries, normalizedLoader, minecraftVersion, loaderVersion))
                throw new InvalidDataException("加载器 profile 未声明请求的精确加载器版本或包含冲突的加载器。");

            string versionsRoot = GetVersionsRoot(mcDir);
            string profileDirectory = GetSafeChildPath(versionsRoot, profileId!);
            string profilePath = GetSafeChildPath(profileDirectory, profileId! + ".json");
            ModpackInstance.EnsureSafeTarget(mcDir, profilePath);
            Directory.CreateDirectory(profileDirectory);

            foreach (LibraryArtifact artifact in GetLibraryArtifacts(obj))
                await InstallArtifactAsync(client, mcDir, versionsRoot, artifact).ConfigureAwait(false);

            string tempPath = Path.Combine(profileDirectory, "." + Guid.NewGuid().ToString("N") + ".tmp");
            ModpackInstance.EnsureSafeTarget(mcDir, tempPath);
            try
            {
                await File.WriteAllTextAsync(
                    tempPath,
                    obj.ToJsonString(new JsonSerializerOptions { WriteIndented = true }),
                    new UTF8Encoding(encoderShouldEmitUTF8Identifier: false)).ConfigureAwait(false);
                File.Move(tempPath, profilePath, overwrite: true);
            }
            finally
            {
                if (File.Exists(tempPath))
                    File.Delete(tempPath);
            }
        }

        private static bool MatchesLoader(
            JsonObject profile,
            IReadOnlyList<Coordinate> libraries,
            string loader,
            string minecraftVersion,
            string loaderVersion)
        {
            string mainClass = ReadString(profile["mainClass"]) ?? string.Empty;
            if (!IsExpectedMainClass(mainClass, loader))
                return false;

            bool hasFabric = libraries.Any(IsFabricCoordinate);
            bool hasQuilt = libraries.Any(IsQuiltCoordinate);
            bool hasForge = libraries.Any(IsForgeCoordinate);
            bool hasNeoForge = libraries.Any(IsNeoForgeCoordinate);

            if ((loader != "Fabric" && hasFabric) ||
                (loader != "Quilt" && hasQuilt) ||
                (loader != "Forge" && hasForge) ||
                (loader != "NeoForge" && hasNeoForge))
            {
                return false;
            }

            List<string> gameArguments = GetGameArguments(profile);
            List<string> mcArguments = GetArgumentValues(gameArguments, "--fml.mcVersion");
            if (mcArguments.Any(value => !string.Equals(value, minecraftVersion, StringComparison.Ordinal)))
                return false;

            if (loader == "Fabric")
            {
                var coordinates = libraries.Where(IsFabricCoordinate).ToList();
                return coordinates.Count > 0 && coordinates.All(c =>
                    c.Classifier.Length == 0 && c.Version == loaderVersion);
            }

            if (loader == "Quilt")
            {
                var coordinates = libraries.Where(IsQuiltCoordinate).ToList();
                return coordinates.Count > 0 && coordinates.All(c =>
                    c.Classifier.Length == 0 && c.Version == loaderVersion);
            }

            if (loader == "Forge")
            {
                string expected = GetForgeArtifactVersion(minecraftVersion, loaderVersion);
                List<string> argumentVersions = GetArgumentValues(gameArguments, "--fml.forgeVersion");
                if (argumentVersions.Any(value => !ForgeArgumentMatches(value, minecraftVersion, loaderVersion)))
                    return false;

                var coordinates = libraries.Where(c => c.Group == "net.minecraftforge" &&
                    (c.Artifact == "forge" || c.Artifact == "fmlloader")).ToList();
                // ForgeBootstrap profiles also declare the patched client JAR alongside universal.
                // It identifies the same exact Forge build, rather than a conflicting loader.
                return coordinates.Count > 0 && coordinates.All(c =>
                    (c.Classifier.Length == 0 || c.Classifier == "universal" ||
                     (c.Artifact == "forge" && c.Classifier == "client")) && c.Version == expected);
            }

            List<string> neoArguments = GetArgumentValues(gameArguments, "--fml.neoForgeVersion");
            if (neoArguments.Any(value => !NeoForgeArgumentMatches(value, minecraftVersion, loaderVersion)))
                return false;

            string acceptedVersion = loaderVersion;
            string? neoForgeArtifactVersion = null;
            try
            {
                neoForgeArtifactVersion = GetForgeArtifactVersion(minecraftVersion, loaderVersion);
            }
            catch (ArgumentException)
            {
                // A NeoForge version need not use Forge's Minecraft-prefixed coordinate convention.
            }

            var neoCoordinates = libraries.Where(c =>
                c.Group == "net.neoforged" &&
                (c.Artifact == "neoforge" || (minecraftVersion == "1.20.1" && c.Artifact == "forge"))).ToList();
            bool exactNeoLibrary = neoCoordinates.Count > 0 && neoCoordinates.All(c =>
                (c.Classifier.Length == 0 || c.Classifier == "universal") &&
                (c.Version == acceptedVersion || c.Version == neoForgeArtifactVersion));

            var splitNeoCoordinates = libraries.Where(IsNeoForgeSplitCoordinate).ToList();
            bool hasNoConflictingSplitVersions = splitNeoCoordinates
                .GroupBy(c => (c.Group, c.Artifact))
                .All(group => group.Select(c => c.Version).Distinct(StringComparer.Ordinal).Count() == 1);
            bool splitLibraryWithArgument = neoArguments.Count > 0 && splitNeoCoordinates.Count > 0 &&
                hasNoConflictingSplitVersions;

            return exactNeoLibrary || (!neoCoordinates.Any() && splitLibraryWithArgument);
        }

        private static bool ForgeArgumentMatches(string value, string minecraftVersion, string loaderVersion)
        {
            try
            {
                return string.Equals(
                    GetForgeArtifactVersion(minecraftVersion, value),
                    GetForgeArtifactVersion(minecraftVersion, loaderVersion),
                    StringComparison.Ordinal);
            }
            catch (ArgumentException)
            {
                return false;
            }
        }

        private static bool NeoForgeArgumentMatches(string value, string minecraftVersion, string loaderVersion)
        {
            if (string.Equals(value, loaderVersion, StringComparison.Ordinal))
                return true;

            try
            {
                return string.Equals(
                    GetForgeArtifactVersion(minecraftVersion, value),
                    GetForgeArtifactVersion(minecraftVersion, loaderVersion),
                    StringComparison.Ordinal);
            }
            catch (ArgumentException)
            {
                return false;
            }
        }

        private static bool IsExpectedMainClass(string mainClass, string loader)
        {
            if (IsVanillaMainClass(mainClass))
                return false;

            if (loader == "Fabric")
                return mainClass.StartsWith("net.fabricmc.loader.", StringComparison.Ordinal) &&
                    mainClass.Contains("KnotClient", StringComparison.Ordinal);
            if (loader == "Quilt")
                return mainClass.StartsWith("org.quiltmc.loader.", StringComparison.Ordinal) &&
                    mainClass.Contains("KnotClient", StringComparison.Ordinal);

            if (mainClass.StartsWith("net.fabricmc.loader.", StringComparison.Ordinal) ||
                mainClass.StartsWith("org.quiltmc.loader.", StringComparison.Ordinal))
            {
                return false;
            }

            // Exact library/argument evidence identifies Forge-family profiles. Keep this open to
            // supported historical and future entry points, but not vanilla or Fabric/Quilt ones.
            return true;
        }

        private static bool IsVanillaMainClass(string? mainClass) =>
            mainClass == "net.minecraft.client.main.Main" ||
            mainClass == "net.minecraft.client.Minecraft";

        private static bool HasAnyLoaderLibrary(IReadOnlyList<Coordinate> libraries) =>
            libraries.Any(c => IsFabricCoordinate(c) || IsQuiltCoordinate(c) ||
                IsForgeCoordinate(c) || IsNeoForgeCoordinate(c));

        private static bool IsFabricCoordinate(Coordinate c) =>
            c.Group == "net.fabricmc" && c.Artifact == "fabric-loader";

        private static bool IsQuiltCoordinate(Coordinate c) =>
            c.Group == "org.quiltmc" && c.Artifact == "quilt-loader";

        private static bool IsForgeCoordinate(Coordinate c) =>
            c.Group == "net.minecraftforge" &&
            (c.Artifact == "forge" || c.Artifact == "fmlloader" ||
             c.Artifact == "fmlcore" || c.Artifact == "javafmllanguage" ||
             c.Artifact == "lowcodelanguage" || c.Artifact == "mclanguage");

        private static bool IsNeoForgeCoordinate(Coordinate c) =>
            (c.Group == "net.neoforged" &&
             (c.Artifact == "neoforge" || c.Artifact == "forge" || IsNeoForgeSplitArtifact(c.Artifact))) ||
            IsNeoForgeSplitCoordinate(c);

        private static bool IsNeoForgeSplitCoordinate(Coordinate c) =>
            (c.Group == "net.neoforged" && IsNeoForgeSplitArtifact(c.Artifact)) ||
            (c.Group == "net.neoforged.fancymodloader" &&
             (c.Artifact == "loader" || c.Artifact == "earlydisplay"));

        private static bool IsNeoForgeSplitArtifact(string artifact) =>
            artifact == "fml_loader" || artifact == "fmlloader" || artifact == "loader" ||
            artifact == "earlydisplay" || artifact == "fmlcore" || artifact == "javafmllanguage" ||
            artifact == "lowcodelanguage" || artifact == "mclanguage";

        private static List<Coordinate> ReadLibraries(JsonObject profile)
        {
            var result = new List<Coordinate>();
            if (profile["libraries"] is not JsonArray libraries)
                return result;

            foreach (JsonNode? node in libraries)
            {
                if (node is not JsonObject library)
                    continue;

                string? name = ReadString(library["name"]);
                if (name is not null && TryParseCoordinate(name, out Coordinate coordinate))
                    result.Add(coordinate);
            }

            return result;
        }

        private static bool TryParseCoordinate(string name, out Coordinate coordinate)
        {
            coordinate = default;
            string coordinateText = name;
            string extension = "jar";
            int at = coordinateText.LastIndexOf('@');
            if (at >= 0)
            {
                extension = coordinateText.Substring(at + 1);
                coordinateText = coordinateText.Substring(0, at);
                if (!IsSafePathSegment(extension))
                    return false;
            }

            string[] pieces = coordinateText.Split(':');
            if (pieces.Length is < 3 or > 4 ||
                pieces.Any(piece => piece.Length == 0 || !IsSafePathSegment(piece)))
            {
                return false;
            }

            coordinate = new Coordinate(
                pieces[0],
                pieces[1],
                pieces[2],
                pieces.Length == 4 ? pieces[3] : string.Empty,
                extension);
            return true;
        }

        private static List<string> GetGameArguments(JsonObject profile)
        {
            var result = new List<string>();
            if (profile["arguments"] is not JsonObject arguments)
                return result;

            AddArgumentStrings(arguments["game"], result);
            return result;
        }

        private static void AddArgumentStrings(JsonNode? node, List<string> values)
        {
            if (node is JsonValue value)
            {
                if (value.TryGetValue<string>(out string? text) && text is not null)
                    values.Add(text);
                return;
            }

            if (node is JsonArray array)
            {
                foreach (JsonNode? child in array)
                    AddArgumentStrings(child, values);
                return;
            }

            if (node is JsonObject obj && obj.TryGetPropertyValue("value", out JsonNode? argumentValue))
                AddArgumentStrings(argumentValue, values);
        }

        private static List<string> GetArgumentValues(IReadOnlyList<string> args, string key)
        {
            var values = new List<string>();
            for (int i = 0; i < args.Count; i++)
            {
                string arg = args[i];
                if (arg.StartsWith(key + "=", StringComparison.Ordinal))
                    values.Add(arg.Substring(key.Length + 1));
                else if (arg == key && i + 1 < args.Count)
                    values.Add(args[++i]);
            }

            return values;
        }

        private static string? GetCanonicalId(string loader, string minecraftVersion, string loaderVersion)
        {
            try
            {
                return loader switch
                {
                    "Fabric" => $"fabric-loader-{loaderVersion}-{minecraftVersion}",
                    "Quilt" => $"quilt-loader-{loaderVersion}-{minecraftVersion}",
                    "Forge" => $"{minecraftVersion}-forge-{GetForgeArtifactVersion(minecraftVersion, loaderVersion)}",
                    "NeoForge" => $"{minecraftVersion}-neoforge-{loaderVersion}",
                    _ => null
                };
            }
            catch (ArgumentException)
            {
                return null;
            }
        }

        private static string NormalizeLoaderName(string loaderName)
        {
            if (string.IsNullOrWhiteSpace(loaderName) ||
                loaderName.Equals("Vanilla", StringComparison.OrdinalIgnoreCase) ||
                loaderName.Equals("None", StringComparison.OrdinalIgnoreCase) ||
                loaderName.Equals("Minecraft", StringComparison.OrdinalIgnoreCase))
            {
                return string.Empty;
            }

            if (loaderName.Equals("Fabric", StringComparison.OrdinalIgnoreCase))
                return "Fabric";
            if (loaderName.Equals("Quilt", StringComparison.OrdinalIgnoreCase))
                return "Quilt";
            if (loaderName.Equals("Forge", StringComparison.OrdinalIgnoreCase))
                return "Forge";
            if (loaderName.Equals("NeoForge", StringComparison.OrdinalIgnoreCase))
                return "NeoForge";

            throw new ArgumentException($"不支持的加载器名称：{loaderName}", nameof(loaderName));
        }

        private static void ValidateVersion(string? value, string parameterName)
        {
            if (!IsSafePathSegment(value))
                throw new ArgumentException("版本号必须是安全的单个 Windows 路径段。", parameterName);
        }

        private static bool IsSafeProfileId(string? value) =>
            IsSafePathSegment(value) && value!.Length <= 250;

        private static bool IsSafePathSegment(string? value)
        {
            if (string.IsNullOrWhiteSpace(value) || value.Length > 255 || value is "." or ".." ||
                value.EndsWith(' ') || value.EndsWith('.'))
            {
                return false;
            }

            foreach (char ch in value)
            {
                if (char.IsControl(ch) || ch is '<' or '>' or ':' or '"' or '/' or '\\' or '|' or '?' or '*')
                    return false;
            }

            string deviceName = value.Split('.')[0];
            return !WindowsReservedNames.Contains(deviceName);
        }

        private static string GetVersionsRoot(string mcDir)
        {
            if (string.IsNullOrWhiteSpace(mcDir))
                throw new ArgumentException("Minecraft 目录不能为空。", nameof(mcDir));

            string fullMcDir = Path.GetFullPath(mcDir);
            return Path.Combine(fullMcDir, "versions");
        }

        private static string GetSafeChildPath(string root, string relativePath)
        {
            if (string.IsNullOrWhiteSpace(relativePath) || relativePath.Contains('\\'))
                throw new InvalidDataException("profile 路径无效。");

            string normalizedRoot = Path.GetFullPath(root);
            string candidate = Path.GetFullPath(Path.Combine(normalizedRoot, relativePath.Replace('/', Path.DirectorySeparatorChar)));
            string prefix = normalizedRoot.EndsWith(Path.DirectorySeparatorChar)
                ? normalizedRoot
                : normalizedRoot + Path.DirectorySeparatorChar;
            if (!candidate.StartsWith(prefix, OperatingSystem.IsWindows()
                    ? StringComparison.OrdinalIgnoreCase
                    : StringComparison.Ordinal))
            {
                throw new InvalidDataException("profile 路径超出目标目录。");
            }

            return candidate;
        }

        private static string? ReadString(JsonNode? node)
        {
            if (node is JsonValue value && value.TryGetValue<string>(out string? result))
                return result;
            return null;
        }

        private static IEnumerable<LibraryArtifact> GetLibraryArtifacts(JsonObject profile)
        {
            if (profile["libraries"] is not JsonArray libraries)
                yield break;

            foreach (JsonNode? node in libraries)
            {
                if (node is not JsonObject library)
                    continue;

                JsonObject? artifact = library["downloads"] is JsonObject downloads
                    ? downloads["artifact"] as JsonObject
                    : null;
                string? name = ReadString(library["name"]);
                Coordinate? coordinate = null;
                if (name is not null && TryParseCoordinate(name, out Coordinate parsed))
                    coordinate = parsed;

                if (artifact is not null)
                {
                    string? path = ReadString(artifact["path"]);
                    string? url = ReadString(artifact["url"]);
                    if (path is null || !IsSafeRelativeMavenPath(path))
                        throw new InvalidDataException("加载器 library 的 artifact.path 无效。");

                    if (string.IsNullOrWhiteSpace(url))
                    {
                        string? repository = ReadString(library["url"]);
                        url = BuildMavenUrl(repository, path);
                    }

                    if (string.IsNullOrWhiteSpace(url))
                        throw new InvalidDataException($"加载器 library 缺少 artifact 下载地址：{name ?? path}");

                    yield return new LibraryArtifact(
                        path,
                        url,
                        ReadString(artifact["sha1"]) ?? ReadString(library["sha1"]),
                        ReadSize(artifact["size"]) ?? ReadSize(library["size"]));
                    continue;
                }

                if (coordinate is null)
                    throw new InvalidDataException($"加载器 library 缺少有效的 Maven 坐标：{name ?? "(unknown)"}");

                string coordinatePath = GetCoordinatePath(coordinate.Value);
                string? baseUrl = ReadString(library["url"]);
                yield return new LibraryArtifact(
                    coordinatePath,
                    BuildMavenUrl(baseUrl, coordinatePath),
                    ReadString(library["sha1"]),
                    ReadSize(library["size"]));
            }
        }

        private static async Task InstallArtifactAsync(HttpClient client, string mcDir, string versionsRoot, LibraryArtifact artifact)
        {
            if (!IsSafeRelativeMavenPath(artifact.Path))
                throw new InvalidDataException($"library artifact 路径无效：{artifact.Path}");

            Uri uri;
            if (!Uri.TryCreate(artifact.Url, UriKind.Absolute, out uri!) ||
                (uri.Scheme != Uri.UriSchemeHttps && uri.Scheme != Uri.UriSchemeHttp))
            {
                throw new InvalidDataException($"library artifact URL 无效：{artifact.Url}");
            }

            if (artifact.Sha1 is not null && !Regex.IsMatch(artifact.Sha1, "^[0-9a-fA-F]{40}$", RegexOptions.CultureInvariant))
                throw new InvalidDataException($"library artifact SHA-1 格式无效：{artifact.Path}");

            string destination = GetSafeChildPath(Path.Combine(Path.GetFullPath(versionsRoot), "..", "libraries"), artifact.Path);
            ModpackInstance.EnsureSafeTarget(mcDir, destination);
            Directory.CreateDirectory(Path.GetDirectoryName(destination)!);

            if (File.Exists(destination) && await ArtifactMatchesAsync(destination, artifact).ConfigureAwait(false))
                return;

            using HttpResponseMessage response = await client.GetAsync(uri).ConfigureAwait(false);
            response.EnsureSuccessStatusCode();
            byte[] bytes = await response.Content.ReadAsByteArrayAsync().ConfigureAwait(false);
            ValidateArtifactBytes(bytes, artifact);

            string tempPath = Path.Combine(Path.GetDirectoryName(destination)!, "." + Guid.NewGuid().ToString("N") + ".tmp");
            ModpackInstance.EnsureSafeTarget(mcDir, tempPath);
            try
            {
                await File.WriteAllBytesAsync(tempPath, bytes).ConfigureAwait(false);
                File.Move(tempPath, destination, overwrite: true);
            }
            finally
            {
                if (File.Exists(tempPath))
                    File.Delete(tempPath);
            }
        }

        private static async Task<bool> ArtifactMatchesAsync(string path, LibraryArtifact artifact)
        {
            var info = new FileInfo(path);
            if (artifact.Sha1 is null)
                return false;
            if (artifact.Size is long size && info.Length != size)
                return false;

            await using FileStream stream = File.OpenRead(path);
            byte[] digest = await SHA1.HashDataAsync(stream).ConfigureAwait(false);
            return string.Equals(Convert.ToHexString(digest), artifact.Sha1, StringComparison.OrdinalIgnoreCase);
        }

        private static void ValidateArtifactBytes(byte[] bytes, LibraryArtifact artifact)
        {
            if (artifact.Size is long size && bytes.LongLength != size)
                throw new InvalidDataException($"library artifact 大小不匹配：{artifact.Path}");

            if (artifact.Sha1 is not null)
            {
                byte[] digest = SHA1.HashData(bytes);
                if (!string.Equals(Convert.ToHexString(digest), artifact.Sha1, StringComparison.OrdinalIgnoreCase))
                    throw new InvalidDataException($"library artifact SHA-1 校验失败：{artifact.Path}");
            }
        }

        private static long? ReadSize(JsonNode? node)
        {
            if (node is not JsonValue value)
                return null;
            if (value.TryGetValue<long>(out long size) && size >= 0)
                return size;
            if (value.TryGetValue<int>(out int intSize) && intSize >= 0)
                return intSize;
            throw new InvalidDataException("library artifact.size 必须是非负整数。");
        }

        private static string BuildMavenUrl(string? repository, string path)
        {
            string baseUrl = repository ?? string.Empty;
            if (string.IsNullOrWhiteSpace(baseUrl))
            {
                baseUrl = path.StartsWith("net/fabricmc/", StringComparison.Ordinal)
                    ? "https://maven.fabricmc.net/"
                    : path.StartsWith("org/quiltmc/", StringComparison.Ordinal)
                        ? "https://maven.quiltmc.org/repository/release/"
                        : path.StartsWith("net/minecraftforge/", StringComparison.Ordinal)
                            ? "https://maven.minecraftforge.net/"
                            : path.StartsWith("net/neoforged/", StringComparison.Ordinal)
                                ? "https://maven.neoforged.net/releases/"
                                : path.StartsWith("com/mojang/", StringComparison.Ordinal) ||
                                  path.StartsWith("org/lwjgl/", StringComparison.Ordinal)
                                    ? DefaultMavenRepository
                                    : "https://repo.maven.apache.org/maven2/";
            }

            if (!baseUrl.EndsWith("/", StringComparison.Ordinal))
                baseUrl += "/";
            return baseUrl + path;
        }

        private static string GetCoordinatePath(Coordinate coordinate)
        {
            string groupPath = string.Join("/", coordinate.Group.Split('.'));
            if (!IsSafeRelativeMavenPath(groupPath + "/x"))
                throw new InvalidDataException("Maven group 无效。");

            string file = coordinate.Artifact + "-" + coordinate.Version +
                (coordinate.Classifier.Length == 0 ? string.Empty : "-" + coordinate.Classifier) +
                "." + coordinate.Extension;
            string path = groupPath + "/" + coordinate.Artifact + "/" + coordinate.Version + "/" + file;
            if (!IsSafeRelativeMavenPath(path))
                throw new InvalidDataException("Maven 坐标生成的路径无效。");
            return path;
        }

        private static bool IsSafeRelativeMavenPath(string path)
        {
            if (string.IsNullOrWhiteSpace(path) || path.StartsWith("/", StringComparison.Ordinal) ||
                path.Contains('\\') || path.Contains(':'))
            {
                return false;
            }

            string[] segments = path.Split('/');
            return segments.All(IsSafePathSegment);
        }

        private readonly record struct Coordinate(
            string Group,
            string Artifact,
            string Version,
            string Classifier,
            string Extension);

        private sealed record LibraryArtifact(string Path, string Url, string? Sha1, long? Size);
    }
}
