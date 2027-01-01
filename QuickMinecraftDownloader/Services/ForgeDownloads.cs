using System.Net.Http;
using System.Xml;
using System.Xml.Linq;

namespace QuickMinecraftDownloader.Services;

internal static class ForgeDownloads
{
    private const string Repository = "https://maven.minecraftforge.net/";
    private const string Mirror = "https://bmclapi2.bangbang93.com/";
    private static readonly HttpClient Http = new(new SocketsHttpHandler
    {
        ConnectTimeout = TimeSpan.FromSeconds(8)
    });

    internal static string[] GetUrls(string url)
    {
        if (!Uri.TryCreate(url, UriKind.Absolute, out var uri) || !uri.IsDefaultPort ||
            (uri.Scheme != Uri.UriSchemeHttps && uri.Scheme != Uri.UriSchemeHttp)) return new[] { url };

        if (uri.Host.Equals("maven.minecraftforge.net", StringComparison.OrdinalIgnoreCase) ||
            (uri.Host.Equals("files.minecraftforge.net", StringComparison.OrdinalIgnoreCase) &&
             uri.AbsolutePath.StartsWith("/maven/", StringComparison.Ordinal)))
        {
            string path = uri.Host.Equals("files.minecraftforge.net", StringComparison.OrdinalIgnoreCase)
                ? uri.AbsolutePath["/maven/".Length..] : uri.AbsolutePath.TrimStart('/');
            return new[]
            {
                Mirror + "maven/" + path + uri.Query,
                Repository + path + uri.Query,
                "https://files.minecraftforge.net/maven/" + path + uri.Query
            }.Distinct(StringComparer.Ordinal).ToArray();
        }
        if (uri.Host.Equals("libraries.minecraft.net", StringComparison.OrdinalIgnoreCase))
            return new[] { Mirror + "libraries" + uri.PathAndQuery, url };
        return new[] { url };
    }

    internal static string GetInstallerUrl(string minecraftVersion, string loaderVersion)
    {
        string version = InstalledVersionService.GetForgeArtifactVersion(minecraftVersion, loaderVersion);
        return $"{Repository}net/minecraftforge/forge/{Uri.EscapeDataString(version)}/" +
               Uri.EscapeDataString($"forge-{version}-installer.jar");
    }

    internal static async Task<List<string>> GetVersionsAsync(
        string minecraftVersion, HttpClient? httpClient = null, CancellationToken cancellationToken = default)
    {
        var errors = new List<string>();
        bool metadataAvailable = false;
        foreach (string url in GetUrls(Repository + "net/minecraftforge/forge/maven-metadata.xml"))
        {
            cancellationToken.ThrowIfCancellationRequested();
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            timeout.CancelAfter(TimeSpan.FromSeconds(8));
            try
            {
                string xml = await (httpClient ?? Http).GetStringAsync(url, timeout.Token).ConfigureAwait(false);
                var metadata = XDocument.Parse(xml);
                if (metadata.Root?.Name != "metadata")
                    throw new InvalidDataException("返回内容不是 Maven 版本元数据。");
                metadataAvailable = true;
                var versions = metadata.Descendants("version").Select(v => v.Value)
                    .Where(v => v.StartsWith(minecraftVersion + "-", StringComparison.Ordinal))
                    .Distinct(StringComparer.Ordinal).ToList();
                // 镜像可能还未同步目标游戏版本，继续查询官方源。
                if (versions.Count > 0) return LoaderVersionChecker.SortLoaderVersions(versions);
            }
            catch (Exception ex) when (!cancellationToken.IsCancellationRequested &&
                                       ex is HttpRequestException or OperationCanceledException or XmlException or InvalidDataException)
            {
                errors.Add($"{url} → {ex.Message}");
            }
        }
        if (metadataAvailable) return new();
        throw new HttpRequestException("Forge 所有元数据源均不可用：\n" + string.Join("\n", errors));
    }

    internal static Task DownloadAsync(
        string url, string destination, string? sha1 = null, long? size = null,
        Action<long, long?>? progress = null, DownloadSettings? settings = null,
        HttpClient? httpClient = null, CancellationToken cancellationToken = default,
        bool installer = false) =>
        ForgeInstallerDownloads.DownloadAsync("Forge", GetUrls, url, destination, sha1, size,
            progress, settings, httpClient, cancellationToken, installer);

    internal static Task PrepareLibrariesAsync(
        string installerPath, string mcDir, Action<int, int, string>? progress = null,
        DownloadSettings? settings = null, HttpClient? httpClient = null,
        CancellationToken cancellationToken = default) =>
        ForgeInstallerDownloads.PrepareLibrariesAsync("Forge", GetUrls, installerPath, mcDir,
            progress, settings, httpClient, cancellationToken, (settings ?? new DownloadSettings()).Normalize().ConcurrentFiles);
}
