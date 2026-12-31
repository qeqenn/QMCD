using System.IO.Compression;
using System.Text;
using System.Text.Json.Nodes;
using QuickMinecraftDownloader.Services;

namespace QuickMinecraftDownloader.Tests;

/// <summary>懒人包与嵌套包安装的回归测试。</summary>
internal static partial class Program
{
    private static async Task LazyPackInstallAsync()
    {
        using var work = TestWork.Create();
        string zip = work.Path("我的懒人包.zip");
        await CreateLazyPackAsync(zip, "游戏目录/.minecraft", "1.20.1");

        string mcDir = work.Path("mc");
        int callbacks = 0;
        var messages = new List<string>();
        ModpackInstallResult result = await ModpackInstaller.InstallAsync(
            zip, mcDir, (_, message) => messages.Add(message),
            (mc, loader, version, _) =>
            {
                callbacks++;
                return Task.CompletedTask;
            });

        Assert.Equal(0, callbacks, "懒人包不应触发游戏本体下载流程");
        Assert.Equal("lazy", result.Kind, "懒人包结果类型必须为 lazy");
        Assert.Equal("我的懒人包", result.Name, "懒人包名称应取自压缩包文件名");
        Assert.True(result.VersionId.Contains("1.20.1"), "懒人包应识别出内置版本");
        Assert.Equal(mcDir, result.GameDirectory, "懒人包应安装到目标游戏目录");

        string versionJson = Path.Combine(mcDir, "versions", "1.20.1", "1.20.1.json");
        Assert.True(File.Exists(versionJson), "懒人包应还原版本 JSON");
        string modFile = Path.Combine(mcDir, "mods", "example.jar");
        Assert.True(File.Exists(modFile), "懒人包应还原模组文件");
        Assert.Equal("hello", await File.ReadAllTextAsync(Path.Combine(mcDir, "config", "demo.txt")),
            "懒人包应还原配置目录");
        Assert.True(File.Exists(Path.Combine(mcDir, "assets", "pack.txt")), "懒人包应还原资源目录");
        Assert.False(Directory.Exists(Path.Combine(mcDir, "游戏目录")), "不应残留解压前缀目录");
        Assert.False(File.Exists(Path.Combine(mcDir, "README.txt")), "压缩包中 .minecraft 之外的文件不应被安装");
    }

    private static async Task LazyPackPreservesLauncherProfilesAsync()
    {
        using var work = TestWork.Create();
        string zip = work.Path("带配置.zip");
        await CreateLazyPackAsync(zip, ".minecraft", "1.20.1", includeLauncherProfiles: true);

        string mcDir = work.Path("mc");
        Directory.CreateDirectory(mcDir);
        string profilesPath = Path.Combine(mcDir, "launcher_profiles.json");
        await File.WriteAllTextAsync(profilesPath, "{\"profiles\":{\"keep-me\":{\"name\":\"保留\"}}}");

        await ModpackInstaller.InstallAsync(zip, mcDir, (_, _) => { }, (_, _, _, _) => Task.CompletedTask);

        string content = await File.ReadAllTextAsync(profilesPath);
        Assert.True(content.Contains("keep-me"), "懒人包不应覆盖已有的启动器配置");
        Assert.True(File.Exists(Path.Combine(mcDir, "versions", "1.20.1", "1.20.1.json")),
            "即使保留启动器配置，其余文件仍应安装");
    }

    private static async Task LazyPackRootLayoutAsync()
    {
        using var work = TestWork.Create();
        string zip = work.Path("根部布局.zip");
        // versions/ 直接位于压缩包根部（部分懒人包不做 .minecraft 目录层）
        await CreateLazyPackAsync(zip, "", "1.21.1");

        string mcDir = work.Path("mc");
        ModpackInstallResult result = await ModpackInstaller.InstallAsync(
            zip, mcDir, (_, _) => { }, (_, _, _, _) => Task.CompletedTask);

        Assert.Equal("lazy", result.Kind);
        Assert.True(File.Exists(Path.Combine(mcDir, "versions", "1.21.1", "1.21.1.json")),
            "根部布局的懒人包也应被识别并安装");
    }

    private static async Task LazyPackRejectsInvalidAsync()
    {
        using var work = TestWork.Create();
        string zip = work.Path("普通压缩包.zip");
        using (var stream = File.Create(zip))
        using (var archive = new ZipArchive(stream, ZipArchiveMode.Create))
        {
            var entry = archive.CreateEntry("readme.txt");
            await using var output = entry.Open();
            await output.WriteAsync(Encoding.UTF8.GetBytes("不是懒人包"));
        }

        string mcDir = work.Path("mc");
        await Assert.ThrowsAsync<InvalidDataException>(
            () => ModpackInstaller.InstallAsync(zip, mcDir, (_, _) => { }, (_, _, _, _) => Task.CompletedTask),
            "无法识别的 ZIP 必须给出明确错误");
    }

    private static async Task NestedMrpackAsync()
    {
        using var work = TestWork.Create();
        string innerPack = work.Path("inner.mrpack");
        await CreatePackAsync(innerPack, "Nested Pack", "1.0.0", "1.20.1", "fabric-loader", "0.16.10",
            Array.Empty<PackFile>(),
            new Dictionary<string, byte[]> { ["overrides/config/nested.txt"] = Encoding.UTF8.GetBytes("nested") });

        string outerZip = work.Path("外层.zip");
        await CreateOuterZipAsync(outerZip, ("packs/inner.mrpack", await File.ReadAllBytesAsync(innerPack)));

        string mcDir = work.Path("mc");
        var messages = new List<string>();
        ModpackInstallResult result = await ModpackInstaller.InstallAsync(
            outerZip, mcDir, (_, message) => messages.Add(message),
            (mc, loader, version, _) =>
            {
                Assert.Equal("1.20.1", mc);
                Assert.Equal("Fabric", loader);
                Assert.Equal("0.16.10", version);
                WriteInstalled(mcDir, mc, loader, version);
                return Task.CompletedTask;
            });

        Assert.Equal("Nested Pack", result.Name, "嵌套 mrpack 应走现成的 Modrinth 安装流程");
        Assert.Equal("1.0.0", result.Version);
        Assert.Equal("nested", await File.ReadAllTextAsync(Path.Combine(result.GameDirectory, "config", "nested.txt")),
            "嵌套整合包内容应被安装");
        Assert.True(messages.Any(m => m.Contains("嵌套")), "日志应提示检测到嵌套包");
    }

    private static async Task NestedCurseForgeAsync()
    {
        using var work = TestWork.Create();
        string innerZip = work.Path("inner.zip");
        await CreateCurseForgePackAsync(innerZip, "Nested CF", "3.0", "1.20.1", "fabric-0.16.10",
            Array.Empty<(long, long, bool)>(),
            new Dictionary<string, byte[]> { ["config/cf.txt"] = Encoding.UTF8.GetBytes("cf") });

        string outerZip = work.Path("外层.zip");
        await CreateOuterZipAsync(outerZip, ("inner.zip", await File.ReadAllBytesAsync(innerZip)));

        string mcDir = work.Path("mc");
        using var http = new HttpClient(new FakeHttpMessageHandler());
        ModpackInstallResult result = await ModpackInstaller.InstallAsync(
            outerZip, mcDir, (_, _) => { },
            (mc, loader, version, _) =>
            {
                WriteInstalled(mcDir, mc, loader, version);
                return Task.CompletedTask;
            }, httpClient: http, curseForgeApiKey: "test-api-key");

        Assert.Equal("Nested CF", result.Name, "嵌套 CurseForge ZIP 应走现成的 CurseForge 安装流程");
        Assert.Equal("3.0", result.Version);
        Assert.Equal("cf", await File.ReadAllTextAsync(Path.Combine(result.GameDirectory, "config", "cf.txt")));
    }

    private static async Task NestedLazyPackAsync()
    {
        using var work = TestWork.Create();
        string innerZip = work.Path("inner-lazy.zip");
        await CreateLazyPackAsync(innerZip, ".minecraft", "1.20.1");

        string outerZip = work.Path("外层.zip");
        await CreateOuterZipAsync(outerZip, ("packs/inner-lazy.zip", await File.ReadAllBytesAsync(innerZip)));

        string mcDir = work.Path("mc");
        ModpackInstallResult result = await ModpackInstaller.InstallAsync(
            outerZip, mcDir, (_, _) => { }, (_, _, _, _) => Task.CompletedTask);

        Assert.Equal("lazy", result.Kind, "嵌套懒人包应走懒人包安装流程");
        Assert.True(File.Exists(Path.Combine(mcDir, "versions", "1.20.1", "1.20.1.json")),
            "嵌套懒人包内容应被安装");
    }

    private static async Task NestedPrefersShallowestAsync()
    {
        using var work = TestWork.Create();
        string shallow = work.Path("shallow.zip");
        await CreateCurseForgePackAsync(shallow, "Shallow", "1", "1.20.1", "",
            Array.Empty<(long, long, bool)>());
        string deep = work.Path("deep.zip");
        await CreateCurseForgePackAsync(deep, "Deep", "1", "1.20.1", "",
            Array.Empty<(long, long, bool)>());

        string outerZip = work.Path("外层.zip");
        await CreateOuterZipAsync(outerZip,
            ("a/b/deep/deep.zip", await File.ReadAllBytesAsync(deep)),
            ("top.zip", await File.ReadAllBytesAsync(shallow)));

        string mcDir = work.Path("mc");
        using var http = new HttpClient(new FakeHttpMessageHandler());
        ModpackInstallResult result = await ModpackInstaller.InstallAsync(
            outerZip, mcDir, (_, _) => { },
            (mc, loader, version, _) =>
            {
                WriteInstalled(mcDir, mc, loader, version);
                return Task.CompletedTask;
            }, httpClient: http, curseForgeApiKey: "test-api-key");

        Assert.Equal("Shallow", result.Name, "应优先安装层级更浅的嵌套包");
    }

    private static async Task LazyPackPathConflictsAsync()
    {
        using var work = TestWork.Create();
        int testCase = 0;
        foreach (string parent in new[] { "a", "A", "a/b" })
        foreach (bool reverse in new[] { false, true })
        {
            string id = (++testCase).ToString();
            string zip = work.Path("conflict-" + id + ".zip");
            string mcDir = work.Path("mc-" + id);
            Directory.CreateDirectory(mcDir);
            string options = Path.Combine(mcDir, "options.txt");
            await File.WriteAllTextAsync(options, "original");
            string child = parent.Contains('/') ? "a/b/c.txt" : "a/b.txt";
            var paths = reverse ? new[] { child, parent } : new[] { parent, child };
            using (var archive = ZipFile.Open(zip, ZipArchiveMode.Create))
            {
                await AddEntry(archive, ".minecraft/versions/1.20.1/1.20.1.json",
                    Encoding.UTF8.GetBytes("{\"id\":\"1.20.1\",\"libraries\":[]}"));
                await AddEntry(archive, ".minecraft/versions/1.20.1/1.20.1.jar", Encoding.UTF8.GetBytes("jar"));
                await AddEntry(archive, ".minecraft/options.txt", Encoding.UTF8.GetBytes("replacement"));
                foreach (string path in paths)
                    await AddEntry(archive, ".minecraft/" + path, Encoding.UTF8.GetBytes("conflict"));
            }
            await Assert.ThrowsAsync<InvalidDataException>(() => ModpackInstaller.InstallAsync(
                zip, mcDir, (_, _) => { }, (_, _, _, _) => throw new Exception("不应触发游戏安装")),
                "包内父子路径冲突必须在写入前拒绝");
            Assert.Equal("original", await File.ReadAllTextAsync(options));
            Assert.False(Directory.Exists(Path.Combine(mcDir, "a")));
            Assert.False(File.Exists(Path.Combine(mcDir, "a")));
            Assert.False(Directory.Exists(Path.Combine(mcDir, "versions")));
            Assert.Equal(1, Directory.EnumerateFileSystemEntries(mcDir).Count(), "拒绝后应只留下用户原有文件");
        }
    }

    private static async Task LazyPackOverwritesFilesAsync()
    {
        using var work = TestWork.Create();
        string zip = work.Path("overwrite.zip");
        await CreateLazyPackAsync(zip, ".minecraft", "1.20.1");
        string mcDir = work.Path("mc");
        Directory.CreateDirectory(Path.Combine(mcDir, "config"));
        await File.WriteAllTextAsync(Path.Combine(mcDir, "config", "demo.txt"), "original");
        await ModpackInstaller.InstallAsync(zip, mcDir, (_, _) => { }, (_, _, _, _) => Task.CompletedTask);
        Assert.Equal("hello", await File.ReadAllTextAsync(Path.Combine(mcDir, "config", "demo.txt")));
    }

    private static async Task MultiLayerNestedPacksAsync()
    {
        using var work = TestWork.Create();
        using var http = new HttpClient(new FakeHttpMessageHandler());
        foreach (string kind in new[] { "mrpack", "modrinth-zip", "curseforge", "lazy" })
        foreach (int wrappers in new[] { 2, 3 })
        {
            string suffix = kind + "-" + wrappers;
            string inner = work.Path("pack-" + suffix + (kind == "mrpack" ? ".mrpack" : ".zip"));
            if (kind == "lazy")
                await CreateLazyPackAsync(inner, ".minecraft", "1.20.1");
            else if (kind == "curseforge")
                await CreateCurseForgePackAsync(inner, suffix, "1", "1.20.1", "", Array.Empty<(long, long, bool)>(),
                    new Dictionary<string, byte[]> { ["config/nested.txt"] = Encoding.UTF8.GetBytes(suffix) });
            else
                await CreatePackAsync(inner, suffix, "1", "1.20.1", "", "", Array.Empty<PackFile>(),
                    new Dictionary<string, byte[]> { ["overrides/config/nested.txt"] = Encoding.UTF8.GetBytes(suffix) });
            for (int layer = 0; layer < wrappers; layer++)
            {
                string outer = work.Path($"wrapper-{suffix}-{layer}.zip");
                await CreateOuterZipAsync(outer, ("packs/" + Path.GetFileName(inner), await File.ReadAllBytesAsync(inner)));
                inner = outer;
            }
            string mcDir = work.Path("mc-" + suffix);
            int calls = 0;
            var messages = new List<string>();
            var result = await ModpackInstaller.InstallAsync(inner, mcDir, (_, msg) => messages.Add(msg),
                (mc, loader, version, _) =>
                {
                    calls++;
                    WriteInstalled(mcDir, mc, loader, version);
                    return Task.CompletedTask;
                }, httpClient: http, curseForgeApiKey: "test-key");
            Assert.Equal(kind == "lazy" ? 0 : 1, calls);
            Assert.Equal(wrappers, messages.Count(m => m.Contains("检测到嵌套")));
            if (kind == "lazy")
                Assert.Equal("hello", await File.ReadAllTextAsync(Path.Combine(result.GameDirectory, "config", "demo.txt")));
            else
                Assert.Equal(suffix, await File.ReadAllTextAsync(Path.Combine(result.GameDirectory, "config", "nested.txt")));
        }
    }

    private static async Task NestedDepthLimitAsync()
    {
        using var work = TestWork.Create();
        foreach (string kind in new[] { "lazy", "mrpack" })
        {
            string inner = work.Path("inner." + (kind == "lazy" ? "zip" : "mrpack"));
            if (kind == "lazy") await CreateLazyPackAsync(inner, ".minecraft", "1.20.1");
            else await CreatePackAsync(inner, "Too deep", "1", "1.20.1", "", "", Array.Empty<PackFile>());
            for (int layer = 0; layer < 4; layer++)
            {
                string outer = work.Path($"too-deep-{kind}-{layer}.zip");
                await CreateOuterZipAsync(outer, (Path.GetFileName(inner), await File.ReadAllBytesAsync(inner)));
                inner = outer;
            }
            string mcDir = work.Path("mc-" + kind);
            try
            {
                await ModpackInstaller.InstallAsync(inner, mcDir, (_, _) => { },
                    (_, _, _, _) => throw new Exception("超限时不应调用安装器"));
                throw new Exception("四层包装必须被拒绝");
            }
            catch (InvalidDataException ex)
            {
                Assert.True(ex.Message.Contains("超过 3 层"), "超限应给出明确错误");
            }
            Assert.False(Directory.Exists(mcDir), "识别超限不应创建游戏目录");
        }
    }

    private static async Task NestedInvalidArchivesAsync()
    {
        using var work = TestWork.Create();
        string ordinary = work.Path("ordinary.zip");
        await CreateOuterZipAsync(ordinary, ("readme.txt", Encoding.UTF8.GetBytes("ordinary")));
        string outer = work.Path("invalid.zip");
        await CreateOuterZipAsync(outer, ("broken.zip", Encoding.UTF8.GetBytes("not a ZIP")),
            ("ordinary.zip", await File.ReadAllBytesAsync(ordinary)));
        string wrapped = work.Path("wrapped.zip");
        await CreateOuterZipAsync(wrapped, ("middle.zip", await File.ReadAllBytesAsync(outer)));
        string mcDir = work.Path("mc");
        await Assert.ThrowsAsync<InvalidDataException>(() => ModpackInstaller.InstallAsync(wrapped, mcDir,
            (_, _) => { }, (_, _, _, _) => throw new Exception("普通 ZIP 不应进入安装流程")), "损坏和普通 ZIP 必须被拒绝");
        Assert.False(Directory.Exists(mcDir));
    }

    private static async Task NestedCandidateLimitAsync()
    {
        using var work = TestWork.Create();
        string pack = work.Path("pack.zip");
        await CreateLazyPackAsync(pack, ".minecraft", "1.20.1");
        byte[] content = await File.ReadAllBytesAsync(pack);
        foreach (int position in new[] { 64, 65 })
        {
            string outer = work.Path($"candidates-{position}.zip");
            var entries = Enumerable.Range(1, position - 1)
                .Select(i => ($"broken-{i}.zip", Encoding.UTF8.GetBytes("broken")))
                .Append(("pack.zip", content)).ToArray();
            await CreateOuterZipAsync(outer, entries);
            string mcDir = work.Path("mc-" + position);
            if (position == 64)
                Assert.Equal("lazy", (await ModpackInstaller.InstallAsync(outer, mcDir, (_, _) => { },
                    (_, _, _, _) => Task.CompletedTask)).Kind);
            else
            {
                await Assert.ThrowsAsync<InvalidDataException>(() => ModpackInstaller.InstallAsync(outer, mcDir,
                    (_, _) => { }, (_, _, _, _) => throw new Exception("不应安装超出候选上限的包")), "仅应检查最多 64 个 ZIP 候选");
                Assert.False(Directory.Exists(mcDir));
            }
        }
    }

    private static async Task CreateLazyPackAsync(string path, string root, string versionId,
        bool includeLauncherProfiles = false)
    {
        using var stream = File.Create(path);
        using var archive = new ZipArchive(stream, ZipArchiveMode.Create);
        string prefix = root.Length == 0 ? "" : root.TrimEnd('/') + "/";

        var versionJson = new JsonObject
        {
            ["id"] = versionId,
            ["mainClass"] = "net.minecraft.client.main.Main",
            ["libraries"] = new JsonArray()
        };
        await AddEntry(archive, prefix + "versions/" + versionId + "/" + versionId + ".json",
            Encoding.UTF8.GetBytes(versionJson.ToJsonString()));
        await AddEntry(archive, prefix + "versions/" + versionId + "/" + versionId + ".jar",
            Encoding.UTF8.GetBytes("fake-jar"));
        await AddEntry(archive, prefix + "mods/example.jar", Encoding.UTF8.GetBytes("fake-mod"));
        await AddEntry(archive, prefix + "config/demo.txt", Encoding.UTF8.GetBytes("hello"));
        await AddEntry(archive, prefix + "assets/pack.txt", Encoding.UTF8.GetBytes("asset"));
        if (includeLauncherProfiles)
            await AddEntry(archive, prefix + "launcher_profiles.json",
                Encoding.UTF8.GetBytes("{\"profiles\":{\"from-pack\":{}}}"));
        if (prefix.Length > 0)
            await AddEntry(archive, "README.txt", Encoding.UTF8.GetBytes("说明文件"));
    }

    private static async Task CreateOuterZipAsync(string path, params (string Name, byte[] Content)[] entries)
    {
        using var stream = File.Create(path);
        using var archive = new ZipArchive(stream, ZipArchiveMode.Create);
        foreach ((string name, byte[] content) in entries)
            await AddEntry(archive, name, content);
    }

    private static async Task AddEntry(ZipArchive archive, string name, byte[] content)
    {
        var entry = archive.CreateEntry(name);
        await using var output = entry.Open();
        await output.WriteAsync(content);
    }
}
