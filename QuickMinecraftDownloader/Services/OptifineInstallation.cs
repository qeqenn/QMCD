using System.Diagnostics;
using System.Text;
using Optifine.Installer;

namespace QuickMinecraftDownloader.Services;

internal static class OptifineInstallation
{
    internal const string WorkerArgument = "--install-optifine-worker";

    internal static Task InstallAsync(string mcVersion, string optifineVersion, string mcDir) =>
        RunIsolatedAsync(mcVersion, optifineVersion, mcDir, RunProcessAsync);

    internal static async Task RunIsolatedAsync(string mcVersion, string optifineVersion, string mcDir,
        Func<ProcessStartInfo, Task> runProcess)
    {
        string tempDir = Directory.CreateTempSubdirectory("qmcd-optifine-").FullName;
        try
        {
            string processPath = Environment.ProcessPath
                ?? throw new InvalidOperationException("无法确定 OptiFine 安装进程路径。");
            string assemblyPath = Path.Combine(AppContext.BaseDirectory,
                typeof(OptifineInstallation).Assembly.GetName().Name + ".dll");
            var startInfo = CreateStartInfo(processPath, assemblyPath,
                mcVersion, optifineVersion, mcDir, tempDir);
            await runProcess(startInfo);
        }
        finally
        {
            try
            {
                Directory.Delete(tempDir, recursive: true);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                Debug.WriteLine($"无法清理 OptiFine 暂存目录 {tempDir}: {ex.Message}");
            }
        }
    }

    internal static ProcessStartInfo CreateStartInfo(string processPath, string assemblyPath,
        string mcVersion, string optifineVersion, string mcDir, string tempDir)
    {
        var startInfo = new ProcessStartInfo
        {
            FileName = processPath,
            WorkingDirectory = AppContext.BaseDirectory,
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            StandardOutputEncoding = Encoding.UTF8,
            StandardErrorEncoding = Encoding.UTF8
        };
        if (Path.GetFileNameWithoutExtension(processPath).Equals("dotnet", StringComparison.OrdinalIgnoreCase))
            startInfo.ArgumentList.Add(assemblyPath);
        startInfo.ArgumentList.Add(WorkerArgument);
        startInfo.ArgumentList.Add(mcVersion);
        startInfo.ArgumentList.Add(optifineVersion);
        startInfo.ArgumentList.Add(Path.GetFullPath(mcDir));
        // 依赖库固定使用 Path.GetTempPath()；仅对子进程重定向，避免影响其他安装任务。
        startInfo.Environment["TMP"] = tempDir;
        startInfo.Environment["TEMP"] = tempDir;
        startInfo.Environment["TMPDIR"] = tempDir;
        return startInfo;
    }

    private static async Task RunProcessAsync(ProcessStartInfo startInfo)
    {
        using var process = Process.Start(startInfo)
            ?? throw new InvalidOperationException("无法启动 OptiFine 安装进程。");
        Task<string> stdout = process.StandardOutput.ReadToEndAsync();
        Task<string> stderr = process.StandardError.ReadToEndAsync();
        await process.WaitForExitAsync();
        string output = await stdout;
        string error = await stderr;
        if (process.ExitCode != 0)
            throw new InvalidOperationException($"OptiFine 安装器退出码 {process.ExitCode}：{error}\n{output}");
    }

    internal static async Task<int> RunWorkerAsync(string[] args)
    {
        try
        {
            if (args.Length != 4 || args[0] != WorkerArgument)
                throw new ArgumentException("OptiFine 安装参数无效。");
            using var client = new HttpClient();
            var installer = new OptifineInstaller(client);
            var versions = await installer.GetOptifineVersionsAsync();
            var selected = LoaderVersionChecker.SelectOptifineVersion(versions, args[1], args[2]);
            await installer.InstallOptifineAsync(args[3], selected);
            return 0;
        }
        catch (Exception ex)
        {
            await using var error = new StreamWriter(Console.OpenStandardError(),
                new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
            await error.WriteLineAsync(ex.ToString());
            return 1;
        }
    }
}
