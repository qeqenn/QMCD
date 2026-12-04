using System;
using System.Diagnostics;
using System.IO;
using System.Net.Http;
using System.Security.Cryptography;
using System.Threading.Tasks;

namespace QuickMinecraftDownloader.Services
{
    public sealed record DownloadProgressInfo(
        string FileName,
        long BytesRead,
        long? TotalBytes,
        double BytesPerSecond,
        int CompletedFiles,
        int TotalFiles,
        bool IsComplete = false);

    public static class ModInstaller
    {
        private static readonly HttpClient _http = new HttpClient
        {
            Timeout = TimeSpan.FromMinutes(10)
        };

        /// <summary>
        /// 下载单个文件并校验 SHA-1 或 SHA-512。返回是否校验通过。
        /// </summary>
        /// <param name="downloadUrl">CDN 下载地址</param>
        /// <param name="targetPath">目标文件路径（如 .minecraft/mods/sodium.jar）</param>
        /// <param name="expectedHash">清单中的 SHA-1 或 SHA-512 哈希；为空则跳过校验</param>
        /// <param name="progress">进度回调（已下载字节数、总字节数，可选）</param>
        public static async Task<bool> DownloadAndVerifyAsync(
            string downloadUrl,
            string targetPath,
            string? expectedHash = null,
            Action<long, long?>? progress = null,
            long? expectedSize = null,
            HttpClient? httpClient = null,
            CancellationToken cancellationToken = default)
        {
            if (expectedHash is not null &&
                ((expectedHash.Length != 40 && expectedHash.Length != 128) || !expectedHash.All(Uri.IsHexDigit)))
                throw new ArgumentException("仅支持有效的 SHA-1 或 SHA-512 哈希。", nameof(expectedHash));
            if (expectedSize < 0)
                throw new ArgumentOutOfRangeException(nameof(expectedSize));
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            timeout.CancelAfter(TimeSpan.FromMinutes(10));
            var token = timeout.Token;
            if (!Uri.TryCreate(downloadUrl, UriKind.Absolute, out var downloadUri) ||
                (downloadUri.Scheme != Uri.UriSchemeHttps && downloadUri.Scheme != Uri.UriSchemeHttp))
            {
                throw new ArgumentException("下载地址必须是有效的 HTTP 或 HTTPS URL。", nameof(downloadUrl));
            }

            string? dir = Path.GetDirectoryName(targetPath);
            if (!string.IsNullOrEmpty(dir) && !Directory.Exists(dir))
                Directory.CreateDirectory(dir);

            string tempPath = targetPath + "." + Guid.NewGuid().ToString("N") + ".download";
            try
            {
                using (var response = await (httpClient ?? _http).GetAsync(downloadUri, HttpCompletionOption.ResponseHeadersRead, token))
                {
                    response.EnsureSuccessStatusCode();

                    await using var fs = new FileStream(tempPath, FileMode.CreateNew, FileAccess.Write, FileShare.None, 81920, true);
                    await using var stream = await response.Content.ReadAsStreamAsync(token);
                    long? contentLength = response.Content.Headers.ContentLength;
                    if (expectedSize.HasValue && contentLength.HasValue && contentLength.Value != expectedSize.Value)
                        return false;

                    var buffer = new byte[81920];
                    long totalRead = 0;
                    int read;
                    while ((read = await stream.ReadAsync(buffer.AsMemory(), token)) > 0)
                    {
                        totalRead += read;
                        if (expectedSize.HasValue && totalRead > expectedSize.Value)
                            return false;
                        await fs.WriteAsync(buffer.AsMemory(0, read), token);
                        progress?.Invoke(totalRead, expectedSize ?? contentLength);
                    }
                    if ((expectedSize.HasValue && totalRead != expectedSize.Value) ||
                        (contentLength.HasValue && totalRead != contentLength.Value))
                        return false;
                }

                if (!string.IsNullOrEmpty(expectedHash))
                {
                    string actualHash = await ComputeHashAsync(tempPath, expectedHash.Length);
                    if (!string.Equals(actualHash, expectedHash, StringComparison.OrdinalIgnoreCase))
                        return false;
                }

                File.Move(tempPath, targetPath, overwrite: true);
                return true;
            }
            finally
            {
                if (File.Exists(tempPath))
                {
                    try
                    {
                        File.Delete(tempPath);
                    }
                    catch (IOException ex)
                    {
                        Debug.WriteLine($"无法清理临时下载文件 {tempPath}: {ex.Message}");
                    }
                    catch (UnauthorizedAccessException ex)
                    {
                        Debug.WriteLine($"无法清理临时下载文件 {tempPath}: {ex.Message}");
                    }
                }
            }
        }

        private static async Task<string> ComputeHashAsync(string filePath, int hashLength)
        {
            await using var fs = File.OpenRead(filePath);
            using HashAlgorithm sha = hashLength switch
            {
                40 => SHA1.Create(),
                128 => SHA512.Create(),
                _ => throw new ArgumentException("仅支持 SHA-1 或 SHA-512 哈希。", nameof(hashLength))
            };
            byte[] hash = await sha.ComputeHashAsync(fs);
            return Convert.ToHexString(hash).ToLowerInvariant();
        }
    }
}