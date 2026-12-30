namespace QuickMinecraftDownloader.Services;

/// <summary>
/// 游戏根目录约定：兼容官方 .minecraft、XFMCL 默认的 %APPDATA%\XFMCL\minecraft，
/// 以及任何已经包含 versions / libraries 等游戏文件的启动器自定义根目录。
/// </summary>
public static class GameDirectoryLayout
{
    /// <summary>判断所选路径本身是否已经是游戏根目录。</summary>
    public static bool IsGameRoot(string path)
    {
        string trimmed = path.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
        string name = Path.GetFileName(trimmed);
        if (string.Equals(name, ".minecraft", StringComparison.OrdinalIgnoreCase) ||
            string.Equals(name, "minecraft", StringComparison.OrdinalIgnoreCase))
            return true;
        return HasGameFiles(trimmed);
    }

    /// <summary>目录是否已有游戏文件特征（versions / libraries / launcher_profiles.json）。</summary>
    public static bool HasGameFiles(string path) =>
        Directory.Exists(Path.Combine(path, "versions")) ||
        Directory.Exists(Path.Combine(path, "libraries")) ||
        File.Exists(Path.Combine(path, "launcher_profiles.json"));

    /// <summary>
    /// 返回真正要写入的游戏根目录：所选目录已是游戏根目录时直接使用，
    /// 否则在其下创建或使用 .minecraft。
    /// </summary>
    public static string Resolve(string selectedFolder)
    {
        if (!Directory.Exists(selectedFolder))
            Directory.CreateDirectory(selectedFolder);

        if (IsGameRoot(selectedFolder))
            return selectedFolder.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);

        string mcDir = Path.Combine(selectedFolder, ".minecraft");
        Directory.CreateDirectory(mcDir);
        return mcDir;
    }
}
