using Microsoft.Win32;

namespace QuickMinecraftDownloader.Services;

/// <summary>为当前用户添加安装菜单，不修改文件类型的默认打开方式。</summary>
public static class ModpackContextMenu
{
    public const string MenuText = "安装整合包";
    private const string ClassesRoot = @"Software\Classes";
    private const string VerbName = "QuickMinecraftDownloader.InstallModpack";

    public static bool IsRegistered(string extension, string? executablePath = null)
    {
        string executable = Path.GetFullPath(executablePath ?? ModrinthFileAssociation.GetExecutablePath());
        using RegistryKey? classes = Registry.CurrentUser.OpenSubKey(ClassesRoot);
        return classes is not null && IsRegistered(classes, extension, executable);
    }

    internal static bool IsRegistered(RegistryKey classes, string extension, string executablePath)
    {
        using RegistryKey? menu = classes.OpenSubKey(GetMenuPath(extension));
        using RegistryKey? command = menu?.OpenSubKey("command");
        return string.Equals(menu?.GetValue("") as string, MenuText, StringComparison.Ordinal) &&
            string.Equals(menu?.GetValue("Icon") as string,
                ModrinthFileAssociation.BuildIconValue(executablePath), StringComparison.OrdinalIgnoreCase) &&
            string.Equals(menu?.GetValue("MultiSelectModel") as string, "Single", StringComparison.Ordinal) &&
            string.Equals(command?.GetValue("") as string,
                ModrinthFileAssociation.BuildOpenCommand(executablePath), StringComparison.OrdinalIgnoreCase);
    }

    public static void SetEnabled(string extension, bool enabled, string? executablePath = null)
    {
        string? executable = enabled
            ? Path.GetFullPath(executablePath ?? ModrinthFileAssociation.GetExecutablePath())
            : null;
        using RegistryKey classes = Registry.CurrentUser.CreateSubKey(ClassesRoot, writable: true);
        SetEnabled(classes, extension, enabled, executable);
        ModrinthFileAssociation.NotifyShell();
    }

    internal static void SetEnabled(RegistryKey classes, string extension, bool enabled, string? executablePath)
    {
        string menuPath = GetMenuPath(extension);
        if (!enabled)
        {
            // 只移除本程序拥有的菜单项，保留其他程序及文件关联。
            classes.DeleteSubKeyTree(menuPath, throwOnMissingSubKey: false);
            return;
        }

        if (!File.Exists(executablePath))
            throw new FileNotFoundException("找不到用于右键菜单的 QuickMinecraftDownloader.exe。", executablePath);

        using RegistryKey menu = classes.CreateSubKey(menuPath, writable: true);
        menu.SetValue("", MenuText, RegistryValueKind.String);
        menu.SetValue("Icon", ModrinthFileAssociation.BuildIconValue(executablePath), RegistryValueKind.String);
        menu.SetValue("MultiSelectModel", "Single", RegistryValueKind.String);
        using RegistryKey command = menu.CreateSubKey("command", writable: true);
        command.SetValue("", ModrinthFileAssociation.BuildOpenCommand(executablePath), RegistryValueKind.String);
    }

    private static string GetMenuPath(string extension)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(extension);
        string normalized = extension.ToLowerInvariant();
        if (normalized is not (".mrpack" or ".zip"))
            throw new ArgumentException("右键安装菜单仅支持 .mrpack 和 .zip 文件。", nameof(extension));
        return $@"SystemFileAssociations\{normalized}\shell\{VerbName}";
    }
}
