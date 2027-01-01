using System.Net.Http;
using System.Xml;
using System.Xml.Linq;

namespace QuickMinecraftDownloader.Services;

internal static class NeoForgeDownloads
{
    private const string Repository = "https://maven.neoforged.net/releases/";
    private const string Mirror = "https://bmclapi2.bangbang93.com/maven/";
    private static readonly HttpClient Http = new(new SocketsHttpHandler
    {
        ConnectTimeout = TimeSpan.FromSeconds(8)
    });

    internal static string[] GetUrls(string url)
    {
        if (Uri.TryCreate(url, UriKind.Absolute, out var uri) &&
            uri.Scheme == Uri.UriSchemeHttps && uri.IsDefaultPort &&
            uri.Host.Equals("maven.neoforged.net", StringComparison.OrdinalIgnoreCase) &&
            uri.AbsolutePath.StartsWith("/releases/", StringComparison.Ordinal))
        {
            return new[]
            {
                Mirror + uri.AbsolutePath["/releases/".Length..] + uri.Query,
                "https://neoforged.forgecdn.net" + uri.PathAndQuery,
                url
            };
        }
        return new[] { url };
    }

    internal static string[] GetMetadataUrls(string artifact) =>
        GetUrls($"{Repository}net/neoforged/{artifact}/maven-metadata.xml");

    internal static async Task<XDocument> GetMetadataAsync(
        string artifact, HttpClient? httpClient = null, CancellationToken cancellationToken = default)
    {
        var errors = new List<string>();
        foreach (string url in GetMetadataUrls(artifact))
        {
            cancellationToken.ThrowIfCancellationRequested();
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            timeout.CancelAfter(TimeSpan.FromSeconds(8));
            try
            {
                string xml = await (httpClient ?? Http).GetStringAsync(url, timeout.Token).ConfigureAwait(false);
                var document = XDocument.Parse(xml);
                if (document.Root?.Name != "metadata")
                    throw new InvalidDataException("返回内容不是 Maven 版本元数据。");
                return document;
            }
            catch (Exception ex) when (!cancellationToken.IsCancellationRequested &&
                                       ex is HttpRequestException or OperationCanceledException or XmlException or InvalidDataException)
            {
                errors.Add($"{url} → {ex.Message}");
            }
        }
        throw new HttpRequestException("NeoForge 所有元数据源均不可用：\n" + string.Join("\n", errors));
    }

    internal static string GetInstallerUrl(string minecraftVersion, string loaderVersion)
    {
        // 1.20.1 使用 forge artifact 和带 Minecraft 前缀的版本号。
        string artifact = minecraftVersion == "1.20.1" ? "forge" : "neoforge";
        string version = minecraftVersion == "1.20.1"
            ? InstalledVersionService.GetForgeArtifactVersion(minecraftVersion, loaderVersion) : loaderVersion;
        return $"{Repository}net/neoforged/{artifact}/{Uri.EscapeDataString(version)}/" +
               Uri.EscapeDataString($"{artifact}-{version}-installer.jar");
    }

    internal static Task DownloadAsync(
        string url, string destination, string? sha1 = null, long? size = null,
        Action<long, long?>? progress = null, DownloadSettings? settings = null,
        HttpClient? httpClient = null, CancellationToken cancellationToken = default,
        bool installer = false) =>
        ForgeInstallerDownloads.DownloadAsync("NeoForge", GetUrls, url, destination, sha1, size,
            progress, settings, httpClient, cancellationToken, installer);

    internal static Task PrepareLibrariesAsync(
        string installerPath, string mcDir, Action<int, int, string>? progress = null,
        DownloadSettings? settings = null, HttpClient? httpClient = null,
        CancellationToken cancellationToken = default) =>
        ForgeInstallerDownloads.PrepareLibrariesAsync("NeoForge", GetUrls, installerPath, mcDir,
            progress, settings, httpClient, cancellationToken);
}
