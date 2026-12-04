using System.ComponentModel;
using System.Diagnostics;
using System.Reflection;
using System.Security.Principal;

namespace QuickMinecraftDownloader.Services;

/// <summary>只携带恢复安装所需的选项；路径在提权前转为绝对路径。</summary>
public sealed record InstallationRequest(
    string OutputFolder,
    string? ModpackPath = null,
    string? MinecraftVersion = null,
    string LoaderName = "",
    string LoaderVersion = "")
{
    public string[] ToArguments()
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(OutputFolder);
        string output = Path.GetFullPath(OutputFolder);
        if (ModpackPath is not null)
        {
            ArgumentException.ThrowIfNullOrWhiteSpace(ModpackPath);
            return ["--install-modpack", Path.GetFullPath(ModpackPath), output];
        }

        ArgumentException.ThrowIfNullOrWhiteSpace(MinecraftVersion);
        ValidateVersion(MinecraftVersion);
        if (LoaderName.Length > 0)
        {
            if (LoaderName is not ("Forge" or "NeoForge" or "Fabric" or "Quilt" or "Optifine"))
                throw new ArgumentException("未知的加载器。", nameof(LoaderName));
            ValidateVersion(LoaderVersion);
        }
        else if (LoaderVersion.Length > 0)
        {
            throw new ArgumentException("未指定加载器，不能指定加载器版本。", nameof(LoaderVersion));
        }
        return ["--install-game", MinecraftVersion, output, LoaderName, LoaderVersion];
    }

    public static InstallationRequest? ParseArguments(IReadOnlyList<string> args)
    {
        if (args.Count == 0) return null;
        InstallationRequest request = args.Count switch
        {
            3 when args[0] == "--install-modpack" => new(args[2], ModpackPath: args[1]),
            5 when args[0] == "--install-game" => new(args[2], MinecraftVersion: args[1],
                LoaderName: args[3], LoaderVersion: args[4]),
            _ => throw new ArgumentException("安装启动参数无效，请正常打开程序后重新选择安装。")
        };
        // 与生成命令行时使用相同的校验，并固定路径，避免工作目录变化。
        string[] normalized = request.ToArguments();
        return request with
        {
            OutputFolder = normalized[2],
            ModpackPath = request.ModpackPath is null ? null : normalized[1]
        };
    }

    private static void ValidateVersion(string version)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(version);
        if (version.Contains('/') || version.Contains('\\'))
            throw new ArgumentException("版本号不能包含目录分隔符。", nameof(version));
        try
        {
            ModpackInstance.NormalizeRelativePath(version);
        }
        catch (InvalidDataException ex)
        {
            throw new ArgumentException("版本号无效。", nameof(version), ex);
        }
    }
}

public static class InstallationElevation
{
    public static bool IsAdministrator()
    {
        using var identity = WindowsIdentity.GetCurrent();
        return new WindowsPrincipal(identity).IsInRole(WindowsBuiltInRole.Administrator);
    }

    public static ProcessStartInfo CreateStartInfo(
        InstallationRequest request, string processPath, string? entryAssemblyPath = null)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentException.ThrowIfNullOrWhiteSpace(processPath);
        var startInfo = new ProcessStartInfo
        {
            FileName = processPath,
            UseShellExecute = true,
            Verb = "runas",
            WorkingDirectory = AppContext.BaseDirectory
        };
        // 同时兼容发布后的 EXE 与 dotnet QuickMinecraftDownloader.dll 启动方式。
        if (Path.GetFileNameWithoutExtension(processPath).Equals("dotnet", StringComparison.OrdinalIgnoreCase))
        {
            ArgumentException.ThrowIfNullOrWhiteSpace(entryAssemblyPath);
            startInfo.ArgumentList.Add(entryAssemblyPath);
        }
        foreach (string argument in request.ToArguments())
            startInfo.ArgumentList.Add(argument);
        return startInfo;
    }

    /// <returns>成功启动提权进程时为 true，用户取消 UAC 时为 false。</returns>
    public static bool TryRestartAsAdministrator(InstallationRequest request)
    {
        string processPath = Environment.ProcessPath
            ?? throw new InvalidOperationException("无法确定当前程序路径，请手动以管理员身份运行。");
        var startInfo = CreateStartInfo(request, processPath, Assembly.GetEntryAssembly()?.Location);
        try
        {
            using var process = Process.Start(startInfo)
                ?? throw new InvalidOperationException("未能启动管理员安装窗口。");
            return true;
        }
        catch (Win32Exception ex) when (ex.NativeErrorCode == 1223) // ERROR_CANCELLED
        {
            return false;
        }
    }
}
