using System.Security;
using System.Text.Json;

namespace QuickMinecraftDownloader.Services;

/// <summary>保存文件关联及右键菜单开关。配置不存在时返回 null 属性，以便首次启动自动注册。</summary>
public static class FileAssociationSettingsStore
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNameCaseInsensitive = true,
        WriteIndented = true
    };

    public static FileAssociationSettings Load(string? filePath = null)
    {
        try
        {
            using FileStream stream = File.OpenRead(filePath ?? GetDefaultFilePath());
            return JsonSerializer.Deserialize<FileAssociationSettings>(stream, JsonOptions)
                ?? new FileAssociationSettings();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException
            or JsonException or ArgumentException or NotSupportedException or SecurityException)
        {
            return new FileAssociationSettings();
        }
    }

    public static void Save(FileAssociationSettings settings, string? filePath = null)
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
                JsonSerializer.Serialize(stream, settings, JsonOptions);
                stream.Flush(flushToDisk: true);
            }
            File.Move(temp, target, overwrite: true);
        }
        finally
        {
            try { File.Delete(temp); }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
        }
    }

    private static string GetDefaultFilePath() => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
        "QuickMinecraftDownloader", "file-association.json");
}
