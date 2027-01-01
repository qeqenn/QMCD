using System.Diagnostics;
using System.IO.Compression;
using System.Text;
using QuickMinecraftDownloader.Services;

namespace QuickMinecraftDownloader.Tests;

internal static partial class Program
{
    private static async Task OptifineTemporaryFilesAsync()
    {
        using var work = TestWork.Create();
        string tempRoot = work.Path("temp");
        Directory.CreateDirectory(tempRoot);
        using var environment = new TestTempEnvironment(tempRoot);
        const string version = "OptiFine_1.20.1_HD_U_I6";
        string userJar = Path.Combine(tempRoot, version + ".jar");
        string otherJar = Path.Combine(tempRoot, "other-OptiFine-task.jar");
        await File.WriteAllTextAsync(userJar, "user");
        await File.WriteAllTextAsync(otherJar, "other-task");
        var directories = new List<string>();
        foreach (bool fail in new[] { false, true })
        {
            Task Install() => OptifineInstallation.RunIsolatedAsync("1.20.1", version, work.Path("游戏 & 目录"), async start =>
            {
                string temp = start.Environment["TMP"]!;
                Assert.True(Directory.Exists(temp));
                Assert.Equal(temp, start.Environment["TEMP"]);
                Assert.Equal(temp, start.Environment["TMPDIR"]);
                Assert.Equal(Path.GetFullPath(tempRoot), Path.TrimEndingDirectorySeparator(Path.GetTempPath()),
                    "子进程临时目录不能改动父进程环境");
                Assert.False(directories.Contains(temp), "每次任务必须使用不同的临时目录");
                directories.Add(temp);
                Assert.False(start.UseShellExecute);
                Assert.True(start.CreateNoWindow);
                Assert.True(start.ArgumentList.TakeLast(4).SequenceEqual(new[]
                {
                    OptifineInstallation.WorkerArgument, "1.20.1", version, work.Path("游戏 & 目录")
                }));
                await File.WriteAllTextAsync(Path.Combine(temp, version + ".jar"), "owned");
                Directory.CreateDirectory(Path.Combine(temp, "partial"));
                await File.WriteAllTextAsync(Path.Combine(temp, "partial", "download"), "partial");
                if (fail) throw new IOException("simulated installer failure");
            });
            if (fail)
                await Assert.ThrowsAsync<IOException>(Install, "安装失败必须保留异常");
            else
                await Install();
            Assert.False(Directory.Exists(directories[^1]), "成功或失败均必须清理本次任务的目录");
            Assert.Equal("user", await File.ReadAllTextAsync(userJar));
            Assert.Equal("other-task", await File.ReadAllTextAsync(otherJar));
            Assert.Equal(2, Directory.EnumerateFileSystemEntries(tempRoot).Count());
        }

        string assemblyPath = typeof(Form1).Assembly.Location;
        // 真正启动应用的工作进程入口；无效参数应直接返回错误，不能打开 GUI 或访问网络。
        foreach (string processPath in new[] { "dotnet", Path.ChangeExtension(assemblyPath, ".exe") })
        {
            var startInfo = OptifineInstallation.CreateStartInfo(processPath, assemblyPath,
                "1.20.1", version, work.Path("mc"), tempRoot);
            if (processPath == "dotnet")
                Assert.Equal(assemblyPath, startInfo.ArgumentList[0], "dotnet 启动时必须携带应用程序集");
            else
                Assert.Equal(OptifineInstallation.WorkerArgument, startInfo.ArgumentList[0]);
            startInfo.ArgumentList.Clear();
            if (processPath == "dotnet") startInfo.ArgumentList.Add(assemblyPath);
            startInfo.ArgumentList.Add(OptifineInstallation.WorkerArgument);
            using var process = Process.Start(startInfo)!;
            Task<string> stderr = process.StandardError.ReadToEndAsync();
            Task<string> stdout = process.StandardOutput.ReadToEndAsync();
            using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(20));
            try
            {
                await process.WaitForExitAsync(timeout.Token);
            }
            finally
            {
                if (!process.HasExited) process.Kill(entireProcessTree: true);
            }
            string error = await stderr;
            Assert.Equal(1, process.ExitCode, $"工作进程 {processPath} 退出码 {process.ExitCode}：{error}");
            Assert.True(error.Contains("OptiFine 安装参数无效"), $"工作进程应返回具体失败原因，实际：{error}");
            await stdout;
        }
    }

    private static async Task ReservedModpackFileTreesAsync()
    {
        using var work = TestWork.Create();
        byte[] content = Encoding.UTF8.GetBytes("replacement");
        const string name = "Reserved", version = "1";
        string id = GetInstanceId(name, version, new Dictionary<string, string> { ["minecraft"] = "1.20.1" });
        int testCase = 0;
        foreach (string format in new[] { "mrpack-download", "mrpack-overrides", "mrpack-client", "curseforge" })
        foreach (string reserved in new[] { "qmcd.modpack.json", id + ".json", id + ".jar" })
        foreach (bool uppercase in new[] { false, true })
        foreach (string suffix in new[] { "", "/child.txt", "/nested/child.txt" })
        {
            string path = (uppercase ? reserved.ToUpperInvariant() : reserved) + suffix;
            string label = (++testCase).ToString();
            string pack = work.Path(label + (format == "curseforge" ? ".zip" : ".mrpack"));
            var overrides = new Dictionary<string, byte[]>();
            if (format == "curseforge")
            {
                overrides["config/keep.txt"] = content;
                overrides[path] = content;
                await CreateCurseForgePackAsync(pack, name, version, "1.20.1", "",
                    Array.Empty<(long, long, bool)>(), overrides);
            }
            else
            {
                overrides["overrides/config/keep.txt"] = content;
                PackFile[] files = Array.Empty<PackFile>();
                if (format == "mrpack-download")
                    files = new[] { PackFile.For(path, content, "https://cdn.test/reserved") };
                else
                    overrides[(format == "mrpack-client" ? "client-overrides/" : "overrides/") + path] = content;
                await CreatePackAsync(pack, name, version, "1.20.1", "", "", files, overrides);
            }
            string mcDir = work.Path("mc-" + label);
            string instanceDir = Path.Combine(mcDir, "versions", id);
            Directory.CreateDirectory(Path.Combine(instanceDir, "config"));
            string keep = Path.Combine(instanceDir, "config", "keep.txt");
            await File.WriteAllTextAsync(keep, "original");
            var handler = new FakeHttpMessageHandler();
            handler.Add("https://cdn.test/reserved", content);
            using var http = new HttpClient(handler);
            int callbacks = 0;
            await Assert.ThrowsAsync<InvalidDataException>(() => ModpackInstaller.InstallAsync(pack, mcDir,
                (_, _) => { }, (mc, loader, loaderVersion, _) =>
                {
                    callbacks++;
                    WriteInstalled(mcDir, mc, loader, loaderVersion);
                    return Task.CompletedTask;
                }, httpClient: http, curseForgeApiKey: "test-key"), $"必须拒绝 {format}: {path}");
            Assert.Equal(0, callbacks, "保留路径冲突必须在游戏安装前拒绝");
            Assert.Equal(0, handler.Requests.Count);
            Assert.Equal("original", await File.ReadAllTextAsync(keep));
            Assert.Equal(1, Directory.EnumerateFileSystemEntries(instanceDir).Count());
            Assert.False(File.Exists(Path.Combine(mcDir, "launcher_profiles.json")));
        }
    }

    private static async Task NestedZipStreamingAsync()
    {
        using var work = TestWork.Create();
        string tempRoot = work.Path("temp");
        Directory.CreateDirectory(tempRoot);
        using var environment = new TestTempEnvironment(tempRoot);
        string inner = work.Path("large.zip");
        using (var archive = ZipFile.Open(inner, ZipArchiveMode.Create))
        {
            await AddEntry(archive, "modrinth.index.json", Encoding.UTF8.GetBytes(
                """{"formatVersion":1,"game":"minecraft","name":"Large nested","versionId":"1","dependencies":{"minecraft":"1.20.1"},"files":[]}"""));
            await AddEntry(archive, "overrides/config/streamed.txt", Encoding.UTF8.GetBytes("streamed"));
            var padding = archive.CreateEntry("padding.bin", CompressionLevel.NoCompression);
            await using Stream output = padding.Open();
            byte[] buffer = new byte[81920];
            for (int i = 0; i < 410; i++) await output.WriteAsync(buffer);
        }
        Assert.True(new FileInfo(inner).Length > 32 * 1024 * 1024);
        for (int layer = 0; layer < 2; layer++)
        {
            string outer = work.Path($"outer-{layer}.zip");
            using (var archive = ZipFile.Open(outer, ZipArchiveMode.Create))
                archive.CreateEntryFromFile(inner, "nested.zip", CompressionLevel.Optimal);
            inner = outer;
        }
        string mcDir = work.Path("mc");
        long before = GC.GetTotalAllocatedBytes(precise: true);
        var result = await ModpackInstaller.InstallAsync(inner, mcDir, (_, _) => { },
            (mc, loader, version, _) =>
            {
                Assert.False(Directory.EnumerateFiles(tempRoot, "qmcd-nested-probe-*.zip").Any(),
                    "进入安装时识别暂存文件应已清理");
                WriteInstalled(mcDir, mc, loader, version);
                return Task.CompletedTask;
            });
        long allocated = GC.GetTotalAllocatedBytes(precise: true) - before;
        Assert.True(allocated < 16 * 1024 * 1024,
            $"32 MB 嵌套 ZIP 不应被完整缓冲到内存，实际分配 {allocated} 字节");
        Assert.Equal("streamed", await File.ReadAllTextAsync(Path.Combine(result.GameDirectory, "config", "streamed.txt")));
        await AssertTemporaryDirectoryEmptyAsync(tempRoot);
    }

    private static async Task NestedZipProbeFailuresAsync()
    {
        using var work = TestWork.Create();
        string inner = work.Path("inner.zip");
        await CreatePackAsync(inner, "Probe", "1", "1.20.1", "", "", Array.Empty<PackFile>());
        string outer = work.Path("outer.zip");
        await CreateOuterZipAsync(outer, ("inner.zip", await File.ReadAllBytesAsync(inner)));
        string tempRoot = work.Path("temp");
        Directory.CreateDirectory(tempRoot);
        using (var environment = new TestTempEnvironment(tempRoot))
        {
            await Assert.ThrowsAsync<IOException>(() => ModpackInstaller.InstallAsync(outer, work.Path("mc"),
                (_, _) => { }, (_, _, _, _) => throw new IOException("installation failure")),
                "安装失败应保留原因");
            await AssertTemporaryDirectoryEmptyAsync(tempRoot);
            string broken = work.Path("broken.zip");
            await CreateOuterZipAsync(broken, ("corrupt.zip", Encoding.UTF8.GetBytes("broken")));
            await Assert.ThrowsAsync<InvalidDataException>(() => ModpackInstaller.InstallAsync(broken, work.Path("mc"),
                (_, _) => { }, (_, _, _, _) => throw new Exception("不应安装损坏的包")), "损坏 ZIP 应被拒绝");
            await AssertTemporaryDirectoryEmptyAsync(tempRoot);
        }
        string blocked = work.Path("blocked-temp");
        await File.WriteAllTextAsync(blocked, "keep");
        using (var environment = new TestTempEnvironment(blocked))
        {
            try
            {
                await ModpackInstaller.InstallAsync(outer, work.Path("blocked-mc"), (_, _) => { },
                    (_, _, _, _) => throw new Exception("暂存失败不应开始安装"));
                throw new Exception("暂存失败必须报告读取或写入错误");
            }
            catch (IOException ex)
            {
                Assert.True(ex.Message.Contains("inner.zip") && ex.InnerException is not null,
                    "必须保留候选路径及底层异常，不能误报为无法识别格式");
            }
        }
        Assert.Equal("keep", await File.ReadAllTextAsync(blocked));
        Assert.False(Directory.Exists(work.Path("blocked-mc")));
        using var cancelled = new CancellationTokenSource();
        cancelled.Cancel();
        await Assert.ThrowsAsync<OperationCanceledException>(() => ModpackInstaller.InstallAsync(outer, work.Path("cancelled-mc"),
            (_, _) => { }, (_, _, _, _) => throw new Exception("取消后不应安装"), cancellationToken: cancelled.Token),
            "嵌套 ZIP 识别必须响应取消");
    }

    private static async Task StagingOnlyDeclaredFilesAsync()
    {
        using var work = TestWork.Create();
        string tempRoot = work.Path("temp");
        Directory.CreateDirectory(tempRoot);
        using var environment = new TestTempEnvironment(tempRoot);
        foreach (bool curseForge in new[] { false, true })
        {
            string pack = work.Path(curseForge ? "pack.zip" : "pack.mrpack");
            var overrides = new Dictionary<string, byte[]>
            {
                [curseForge ? "config/declared.txt" : "overrides/config/declared.txt"] = Encoding.UTF8.GetBytes("declared")
            };
            if (curseForge)
                await CreateCurseForgePackAsync(pack, "Declared", "1", "1.20.1", "", Array.Empty<(long, long, bool)>(), overrides);
            else
                await CreatePackAsync(pack, "Declared", "1", "1.20.1", "", "", Array.Empty<PackFile>(), overrides);
            string mcDir = work.Path(curseForge ? "mc-cf" : "mc-mr");
            var result = await ModpackInstaller.InstallAsync(pack, mcDir, (percent, _) =>
            {
                if (percent != (curseForge ? 95 : 96)) return;
                string stage = Directory.EnumerateDirectories(tempRoot, curseForge ? "qmcd-curseforge-*" : "qmcd-mrpack-*").Single();
                File.WriteAllText(Path.Combine(stage, ".WRITE-TEST.tmp"), "transient");
            }, (mc, loader, version, _) =>
            {
                WriteInstalled(mcDir, mc, loader, version);
                return Task.CompletedTask;
            }, curseForgeApiKey: "test-key");
            Assert.Equal("declared", await File.ReadAllTextAsync(Path.Combine(result.GameDirectory, "config", "declared.txt")));
            Assert.False(File.Exists(Path.Combine(result.GameDirectory, ".WRITE-TEST.tmp")),
                "暂存目录中的探测文件或临时别名不能作为包内容发布");
        }
    }

    private static async Task AssertTemporaryDirectoryEmptyAsync(string path)
    {
        // Windows 的删除关闭操作可能短暂保留正在删除的目录项。
        for (int attempt = 0; attempt < 10; attempt++)
        {
            if (!Directory.EnumerateFileSystemEntries(path).Any()) return;
            await Task.Delay(20);
        }
        Assert.False(Directory.EnumerateFileSystemEntries(path).Any(),
            "暂存文件未清理：" + string.Join(", ", Directory.EnumerateFileSystemEntries(path)));
    }

    private sealed class TestTempEnvironment : IDisposable
    {
        private readonly string? _tmp = Environment.GetEnvironmentVariable("TMP");
        private readonly string? _temp = Environment.GetEnvironmentVariable("TEMP");

        internal TestTempEnvironment(string path)
        {
            Environment.SetEnvironmentVariable("TMP", path);
            Environment.SetEnvironmentVariable("TEMP", path);
        }

        public void Dispose()
        {
            Environment.SetEnvironmentVariable("TMP", _tmp);
            Environment.SetEnvironmentVariable("TEMP", _temp);
        }
    }
}
