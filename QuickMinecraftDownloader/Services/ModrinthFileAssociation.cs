using System.Runtime.InteropServices;
using Microsoft.Win32;

namespace QuickMinecraftDownloader.Services;

public sealed record FileAssociationStatus(
    bool IsAssociated,
    string ExecutablePath,
    string? CurrentOpenCommand,
    string? CurrentIcon)
{
    public string Description => IsAssociated
        ? $"已正确关联到 {ExecutablePath}"
        : CurrentOpenCommand is null
            ? "当前未关联 .mrpack 文件"
            : "当前关联缺失或指向其他程序";
}

/// <summary>
/// 管理当前用户的 .mrpack 文件关联。所有写入都位于 HKCU，不需要管理员权限。
/// </summary>
public static class ModrinthFileAssociation
{
    public const string Extension = ".mrpack";
    public const string ProgId = "ModrinthPack";
    public const string FriendlyTypeName = "Modrinth整合包";
    public const string RegisteredApplicationName = "QuickMinecraftDownloader";

    private const string ClassesRoot = @"Software\Classes";
    private const string RegisteredApplicationsPath = @"Software\RegisteredApplications";
    private const string RegisteredCapabilitiesReference = @"Software\Classes\" + ProgId + @"\Capabilities";

    public static string GetExecutablePath()
    {
        string? processPath = Environment.ProcessPath;
        if (!string.IsNullOrWhiteSpace(processPath) &&
            string.Equals(Path.GetFileName(processPath), "QuickMinecraftDownloader.exe", StringComparison.OrdinalIgnoreCase) &&
            File.Exists(processPath))
        {
            return Path.GetFullPath(processPath);
        }

        string appHost = Path.Combine(AppContext.BaseDirectory, "QuickMinecraftDownloader.exe");
        if (File.Exists(appHost)) return Path.GetFullPath(appHost);

        // 兼容发布后被用户重命名的 EXE；图标和命令仍应指向实际运行文件。
        // dotnet 宿主不是可关联的目标，必须排除。
        if (!string.IsNullOrWhiteSpace(processPath) &&
            string.Equals(Path.GetExtension(processPath), ".exe", StringComparison.OrdinalIgnoreCase) &&
            !string.Equals(Path.GetFileNameWithoutExtension(processPath), "dotnet", StringComparison.OrdinalIgnoreCase) &&
            File.Exists(processPath))
        {
            return Path.GetFullPath(processPath);
        }

        throw new FileNotFoundException("找不到 QuickMinecraftDownloader.exe，无法设置文件关联。", appHost);
    }

    public static FileAssociationStatus GetStatus(string? executablePath = null)
    {
        string executable = Path.GetFullPath(executablePath ?? GetExecutablePath());
        using RegistryKey classes = Registry.CurrentUser.OpenSubKey(ClassesRoot, writable: false)
            ?? throw new InvalidOperationException("无法读取当前用户的文件类型注册表。");

        using RegistryKey? extensionKey = classes.OpenSubKey(Extension);
        using RegistryKey? progIdKey = classes.OpenSubKey(ProgId);
        using RegistryKey? commandKey = progIdKey?.OpenSubKey(@"shell\open\command");
        using RegistryKey? iconKey = progIdKey?.OpenSubKey("DefaultIcon");

        string? currentCommand = commandKey?.GetValue("") as string;
        string? currentIcon = iconKey?.GetValue("") as string;
        string? extensionProgId = extensionKey?.GetValue("") as string;
        string? friendlyType = progIdKey?.GetValue("FriendlyTypeName") as string;
        string? registeredCapabilities = ReadRegisteredApplication();

        bool associated = string.Equals(extensionProgId, ProgId, StringComparison.OrdinalIgnoreCase) &&
            string.Equals(friendlyType, FriendlyTypeName, StringComparison.Ordinal) &&
            string.Equals(currentCommand, BuildOpenCommand(executable), StringComparison.OrdinalIgnoreCase) &&
            string.Equals(currentIcon, BuildIconValue(executable), StringComparison.OrdinalIgnoreCase) &&
            string.Equals(registeredCapabilities, RegisteredCapabilitiesReference, StringComparison.OrdinalIgnoreCase);

        return new FileAssociationStatus(associated, executable, currentCommand, currentIcon);
    }

    public static void Associate(string? executablePath = null)
    {
        string executable = Path.GetFullPath(executablePath ?? GetExecutablePath());
        if (!File.Exists(executable))
            throw new FileNotFoundException("找不到用于文件关联的 QuickMinecraftDownloader.exe。", executable);

        using RegistryKey classes = Registry.CurrentUser.CreateSubKey(ClassesRoot, writable: true)
            ?? throw new InvalidOperationException("无法创建当前用户的文件类型注册表项。");

        using (RegistryKey extensionKey = classes.CreateSubKey(Extension, writable: true))
        {
            extensionKey.SetValue("", ProgId, RegistryValueKind.String);
            using RegistryKey openWith = extensionKey.CreateSubKey("OpenWithProgids", writable: true);
            openWith.SetValue(ProgId, string.Empty, RegistryValueKind.String);
        }

        using (RegistryKey progIdKey = classes.CreateSubKey(ProgId, writable: true))
        {
            progIdKey.SetValue("", FriendlyTypeName, RegistryValueKind.String);
            progIdKey.SetValue("FriendlyTypeName", FriendlyTypeName, RegistryValueKind.String);

            using (RegistryKey iconKey = progIdKey.CreateSubKey("DefaultIcon", writable: true))
                iconKey.SetValue("", BuildIconValue(executable), RegistryValueKind.String);

            using (RegistryKey shellKey = progIdKey.CreateSubKey("shell", writable: true))
            using (RegistryKey openKey = shellKey.CreateSubKey("open", writable: true))
            using (RegistryKey commandKey = openKey.CreateSubKey("command", writable: true))
                commandKey.SetValue("", BuildOpenCommand(executable), RegistryValueKind.String);

            using (RegistryKey capabilities = progIdKey.CreateSubKey("Capabilities", writable: true))
            {
                capabilities.SetValue("ApplicationName", "QuickMinecraftDownloader", RegistryValueKind.String);
                capabilities.SetValue("ApplicationDescription", "Modrinth 整合包安装工具", RegistryValueKind.String);
                using RegistryKey fileAssociations = capabilities.CreateSubKey("FileAssociations", writable: true);
                fileAssociations.SetValue(Extension, ProgId, RegistryValueKind.String);
            }
        }

        using (RegistryKey applications = classes.CreateSubKey("Applications", writable: true))
        using (RegistryKey application = applications.CreateSubKey(RegisteredApplicationName, writable: true))
        {
            application.SetValue("", FriendlyTypeName, RegistryValueKind.String);
            using RegistryKey shell = application.CreateSubKey(@"shell\open\command", writable: true);
            shell.SetValue("", BuildOpenCommand(executable), RegistryValueKind.String);
        }

        using (RegistryKey registered = Registry.CurrentUser.CreateSubKey(RegisteredApplicationsPath, writable: true))
            registered.SetValue(RegisteredApplicationName, RegisteredCapabilitiesReference, RegistryValueKind.String);

        NotifyShell();
    }

    public static void Dissociate()
    {
        using (RegistryKey? classes = Registry.CurrentUser.OpenSubKey(ClassesRoot, writable: true))
        {
            using (RegistryKey? extensionKey = classes?.OpenSubKey(Extension, writable: true))
            {
                if (string.Equals(extensionKey?.GetValue("") as string, ProgId, StringComparison.OrdinalIgnoreCase))
                    extensionKey?.DeleteValue("", throwOnMissingValue: false);

                using RegistryKey? openWith = extensionKey?.OpenSubKey("OpenWithProgids", writable: true);
                openWith?.DeleteValue(ProgId, throwOnMissingValue: false);
            }

            classes?.DeleteSubKeyTree(ProgId, throwOnMissingSubKey: false);
            classes?.DeleteSubKeyTree(@"Applications\" + RegisteredApplicationName, throwOnMissingSubKey: false);
        }

        using (RegistryKey? registered = Registry.CurrentUser.OpenSubKey(RegisteredApplicationsPath, writable: true))
            registered?.DeleteValue(RegisteredApplicationName, throwOnMissingValue: false);

        NotifyShell();
    }

    public static string BuildOpenCommand(string executablePath)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(executablePath);
        return $"\"{Path.GetFullPath(executablePath)}\" \"%1\"";
    }

    public static string BuildIconValue(string executablePath)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(executablePath);
        return $"\"{Path.GetFullPath(executablePath)}\",0";
    }

    private static string? ReadRegisteredApplication()
    {
        using RegistryKey? registered = Registry.CurrentUser.OpenSubKey(RegisteredApplicationsPath, writable: false);
        return registered?.GetValue(RegisteredApplicationName) as string;
    }

    internal static void NotifyShell()
    {
        try
        {
            SHChangeNotify(0x08000000, 0x0000, IntPtr.Zero, IntPtr.Zero);
        }
        catch (DllNotFoundException) { }
        catch (EntryPointNotFoundException) { }
    }

    [DllImport("shell32.dll", CharSet = CharSet.Auto)]
    private static extern void SHChangeNotify(uint eventId, uint flags, IntPtr item1, IntPtr item2);
}

/// <summary>应用启动时执行文件关联和右键菜单的检查与修复。</summary>
public static class FileAssociationStartup
{
    public static bool EnsureConfiguredAssociation()
    {
        FileAssociationSettings settings = FileAssociationSettingsStore.Load();
        bool associate = settings.AssociateModrinthPack != false;
        bool mrpackMenu = settings.MrpackContextMenu != false;
        bool zipMenu = settings.ZipContextMenu != false;
        if (!associate && !mrpackMenu && !zipMenu) return false;

        string executable = ModrinthFileAssociation.GetExecutablePath();
        if (associate && !ModrinthFileAssociation.GetStatus(executable).IsAssociated)
            ModrinthFileAssociation.Associate(executable);
        if (mrpackMenu && !ModpackContextMenu.IsRegistered(".mrpack", executable))
            ModpackContextMenu.SetEnabled(".mrpack", true, executable);
        if (zipMenu && !ModpackContextMenu.IsRegistered(".zip", executable))
            ModpackContextMenu.SetEnabled(".zip", true, executable);

        var configured = settings with
        {
            AssociateModrinthPack = associate,
            MrpackContextMenu = mrpackMenu,
            ZipContextMenu = zipMenu
        };
        if (configured != settings)
            FileAssociationSettingsStore.Save(configured);

        return true;
    }
}
