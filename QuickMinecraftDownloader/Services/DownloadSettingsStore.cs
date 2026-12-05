using System.Security;
using System.Text.Json;

namespace QuickMinecraftDownloader.Services;

public static class DownloadSettingsStore
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNameCaseInsensitive = true,
        WriteIndented = true
    };

    public static DownloadSettings Load(string? filePath = null)
    {
        try
        {
            using FileStream stream = File.OpenRead(filePath ?? GetDefaultFilePath());
            return (JsonSerializer.Deserialize<DownloadSettings>(stream, JsonOptions)
                ?? new DownloadSettings()).Normalize();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException
            or JsonException or ArgumentException or NotSupportedException or SecurityException)
        {
            return new DownloadSettings();
        }
    }

    public static void Save(DownloadSettings settings, string? filePath = null)
    {
        ArgumentNullException.ThrowIfNull(settings);

        string target = Path.GetFullPath(filePath ?? GetDefaultFilePath());
        string directory = Path.GetDirectoryName(target)!;
        Directory.CreateDirectory(directory);
        string temp = Path.Combine(directory, $".{Path.GetFileName(target)}.{Guid.NewGuid():N}.tmp");
        try
        {
            using (FileStream stream = new(temp, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            {
                JsonSerializer.Serialize(stream, settings.Normalize(), JsonOptions);
                stream.Flush(flushToDisk: true);
            }
            File.Move(temp, target, overwrite: true);
        }
        finally
        {
            // Preserve the original save error if cleanup is also denied.
            try { File.Delete(temp); }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
        }
    }

    private static string GetDefaultFilePath() => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
        "QuickMinecraftDownloader", "download-settings.json");
}
