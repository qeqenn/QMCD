using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using QuickMinecraftDownloader.Models.ModrinthPack;

namespace QuickMinecraftDownloader.Services;

public sealed record ModpackInstallResult(
    string Name, string Version, string MinecraftVersion, string LoaderName,
    string LoaderVersion, string VersionId, string GameDirectory, int FileCount,
    string Kind = "modpack");

/// <summary>将整合包内容和启动器运行目录绑定，避免配置写到另一个版本的目录。</summary>
internal static class ModpackInstance
{
    internal const string MetadataFileName = "qmcd.modpack.json";
    private static readonly JsonSerializerOptions JsonOptions = new() { WriteIndented = true };

    internal static string GetId(ModrinthIndex index)
    {
        return GetId(index.Name, index.VersionId, index.Dependencies);
    }

    internal static string GetId(string name, string versionId, IReadOnlyDictionary<string, string> dependencies)
    {
        string identity = JsonSerializer.Serialize(new
        {
            Name = name, VersionId = versionId,
            Dependencies = dependencies.OrderBy(pair => pair.Key, StringComparer.Ordinal)
        });
        string hash = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(identity)))[..12].ToLowerInvariant();
        string safeName = new(name.Select(c => char.IsAsciiLetterOrDigit(c) || c == '-' ? c : '_').Take(40).ToArray());
        return $"qmcd-{safeName}-{hash}";
    }

    internal static string GetLauncherProfilesPath(string mcDir)
    {
        string standard = Path.Combine(mcDir, "launcher_profiles.json");
        string store = Path.Combine(mcDir, "launcher_profiles_microsoft_store.json");
        return !File.Exists(standard) && File.Exists(store) ? store : standard;
    }

    internal static async Task<JsonObject> ReadLauncherProfilesAsync(string mcDir)
    {
        string path = GetLauncherProfilesPath(mcDir);
        EnsureSafeTarget(mcDir, path);
        if (!File.Exists(path))
            return new JsonObject { ["profiles"] = new JsonObject() };
        try
        {
            var document = JsonNode.Parse(await File.ReadAllTextAsync(path)) as JsonObject
                ?? throw new InvalidDataException("启动器配置必须是 JSON 对象。");
            if (document["profiles"] is not null and not JsonObject)
                throw new InvalidDataException("启动器配置中的 profiles 格式无效。");
            return document;
        }
        catch (JsonException ex)
        {
            throw new InvalidDataException("launcher_profiles.json 损坏，请先修复或备份此文件，现有启动配置未被覆盖。", ex);
        }
    }

    internal static Task PublishAsync(
        string mcDir, string instanceId, ModrinthIndex index, string sourceVersionId,
        string minecraftVersion, string loaderName, string loaderVersion, IEnumerable<string> installedPaths)
        => PublishAsync(mcDir, instanceId, index.Name, index.VersionId, sourceVersionId,
            minecraftVersion, loaderName, loaderVersion, installedPaths);

    internal static async Task PublishAsync(
        string mcDir, string instanceId, string name, string packVersion, string sourceVersionId,
        string minecraftVersion, string loaderName, string loaderVersion, IEnumerable<string> installedPaths)
    {
        string instanceDir = Path.Combine(mcDir, "versions", instanceId);
        string sourceJson = Path.Combine(mcDir, "versions", sourceVersionId, sourceVersionId + ".json");
        EnsureSafeTarget(mcDir, sourceJson);
        var version = JsonNode.Parse(await File.ReadAllTextAsync(sourceJson)) as JsonObject
            ?? throw new InvalidDataException("安装后的版本配置无效。");
        version["id"] = instanceId;
        // 原版配置没有父版本时，明确复用已安装的原版客户端 JAR。
        if (version["inheritsFrom"] is null && version["jar"] is null)
            version["jar"] = sourceVersionId;

        var metadata = new JsonObject
        {
            ["name"] = name,
            ["versionId"] = packVersion,
            ["minecraft"] = minecraftVersion,
            ["loader"] = loaderName,
            ["loaderVersion"] = loaderVersion,
            ["sourceVersionId"] = sourceVersionId,
            ["files"] = new JsonArray(installedPaths.Order(StringComparer.Ordinal).Select(p => (JsonNode?)JsonValue.Create(p)).ToArray())
        };
        await WriteJsonAsync(mcDir, Path.Combine(instanceDir, MetadataFileName), metadata);
        await WriteJsonAsync(mcDir, Path.Combine(instanceDir, instanceId + ".json"), version);

        // 安装器可能更新过此文件，提交时重新读取，保留账号、其他实例及未知字段。
        var launcher = await ReadLauncherProfilesAsync(mcDir);
        var profiles = launcher["profiles"] as JsonObject;
        if (profiles is null)
        {
            profiles = new JsonObject();
            launcher["profiles"] = profiles;
        }
        var profile = profiles[instanceId] as JsonObject;
        if (profile is null)
        {
            profile = new JsonObject { ["created"] = DateTime.UtcNow.ToString("O") };
            profiles[instanceId] = profile;
        }
        profile["name"] = $"{name} {packVersion}";
        profile["type"] = "custom";
        profile["lastVersionId"] = instanceId;
        profile["gameDir"] = instanceDir;
        await WriteJsonAsync(mcDir, GetLauncherProfilesPath(mcDir), launcher);
    }

    internal static void ValidateFileTree(IEnumerable<string> paths, string instanceId)
    {
        var files = paths.ToHashSet(StringComparer.OrdinalIgnoreCase);
        var reserved = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            instanceId + ".json", instanceId + ".jar", MetadataFileName
        };
        foreach (string path in files)
        {
            if (reserved.Contains(path))
                throw new InvalidDataException($"整合包文件占用实例配置路径：{path}");
            int separator = path.LastIndexOf('/');
            while (separator >= 0)
            {
                string parent = path[..separator];
                if (reserved.Contains(parent))
                    throw new InvalidDataException($"整合包目录占用实例配置路径：{path}");
                if (files.Contains(parent))
                    throw new InvalidDataException($"整合包文件与目录路径冲突：{path}");
                separator = path.LastIndexOf('/', separator - 1);
            }
        }
    }

    internal static string NormalizeRelativePath(string path)
    {
        if (string.IsNullOrWhiteSpace(path))
            throw new InvalidDataException("整合包中存在空文件路径。");
        string normalized = path.Replace('\\', '/');
        string[] parts = normalized.Split('/');
        foreach (string part in parts)
        {
            string stem = part.Split('.')[0];
            if (part.Length == 0 || part is "." or ".." || part.EndsWith(' ') || part.EndsWith('.') ||
                part.Any(c => c < 32 || "<>:\"|?*".Contains(c)) ||
                stem.Equals("CON", StringComparison.OrdinalIgnoreCase) ||
                stem.Equals("PRN", StringComparison.OrdinalIgnoreCase) ||
                stem.Equals("AUX", StringComparison.OrdinalIgnoreCase) ||
                stem.Equals("NUL", StringComparison.OrdinalIgnoreCase) ||
                (stem.Length == 4 && (stem.StartsWith("COM", StringComparison.OrdinalIgnoreCase) ||
                                       stem.StartsWith("LPT", StringComparison.OrdinalIgnoreCase)) && char.IsDigit(stem[3])))
                throw new InvalidDataException($"整合包文件路径不安全：{path}");
        }
        return normalized;
    }

    internal static string ResolvePath(string root, string relativePath)
    {
        string path = Path.GetFullPath(Path.Combine(root, NormalizeRelativePath(relativePath).Replace('/', Path.DirectorySeparatorChar)));
        string prefix = Path.TrimEndingDirectorySeparator(Path.GetFullPath(root)) + Path.DirectorySeparatorChar;
        if (!path.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException($"文件路径超出实例目录：{relativePath}");
        return path;
    }

    internal static void EnsureSafeTarget(string root, string target)
    {
        string fullRoot = Path.GetFullPath(root);
        string fullTarget = Path.GetFullPath(target);
        string prefix = Path.TrimEndingDirectorySeparator(fullRoot) + Path.DirectorySeparatorChar;
        if (!fullTarget.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException($"文件路径超出游戏目录：{target}");
        if (Directory.Exists(fullTarget))
            throw new InvalidDataException($"安装目标文件已被目录占用：{target}");
        for (string? parent = Path.GetDirectoryName(fullTarget); parent is not null; parent = Path.GetDirectoryName(parent))
        {
            if (File.Exists(parent))
                throw new InvalidDataException($"安装目录已被文件占用：{parent}");
        }
        // 同时检查文件及其祖先，禁止通过目录联接/符号链接绕过实例边界。
        for (string? current = fullTarget; current is not null; current = Path.GetDirectoryName(current))
        {
            if ((File.Exists(current) || Directory.Exists(current)) &&
                (File.GetAttributes(current) & FileAttributes.ReparsePoint) != 0)
                throw new InvalidDataException($"安装路径包含符号链接或目录联接：{current}");
        }
    }

    internal static async Task WriteJsonAsync(string root, string path, JsonObject value)
    {
        EnsureSafeTarget(root, path);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        string temp = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            await File.WriteAllTextAsync(temp, value.ToJsonString(JsonOptions));
            File.Move(temp, path, overwrite: true);
        }
        finally
        {
            if (File.Exists(temp)) File.Delete(temp);
        }
    }
}
