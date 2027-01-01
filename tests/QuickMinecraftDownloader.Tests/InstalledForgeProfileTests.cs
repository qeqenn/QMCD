using System.Net.Http;
using System.Text.Json.Nodes;
using QuickMinecraftDownloader.Services;

namespace QuickMinecraftDownloader.Tests;

internal static partial class Program
{
    // Actual version JSON emitted by the Forge installers that triggered the failure.
    private static readonly (string Minecraft, string Forge)[] InstalledForgeFixtures =
    {
        ("26.1.2", "64.1.9"),
        ("26.4.1", "68.0.0")
    };

    private static async Task<JsonObject> ReadInstalledForgeFixtureAsync(string minecraft, string forge) =>
        JsonNode.Parse(await File.ReadAllTextAsync(Path.Combine(AppContext.BaseDirectory,
            "Fixtures", $"{minecraft}-forge-{forge}.json")))!.AsObject();

    private static async Task WriteInstalledForgeProfileAsync(string mcDir, JsonObject profile)
    {
        string id = profile["id"]!.GetValue<string>();
        string directory = Path.Combine(mcDir, "versions", id);
        Directory.CreateDirectory(directory);
        await File.WriteAllTextAsync(Path.Combine(directory, id + ".json"), profile.ToJsonString());
    }

    private static async Task InstalledForgeClientProfilesAsync()
    {
        using var work = TestWork.Create();
        foreach (var (minecraft, forge) in InstalledForgeFixtures)
        {
            JsonObject profile = await ReadInstalledForgeFixtureAsync(minecraft, forge);
            string id = profile["id"]!.GetValue<string>();
            string mcDir = work.Path(minecraft);
            await WriteInstalledForgeProfileAsync(mcDir, profile);
            foreach (string requestedVersion in new[] { forge, minecraft + "-" + forge })
                Assert.Equal(id, await InstalledVersionService.FindAsync(mcDir, minecraft, "Forge", requestedVersion),
                    "真实安装器同时声明 universal、client 和 fmlloader 时应识别成功");

            // The exact client coordinate also proves the loader version when no universal entry is present.
            profile["libraries"] = new JsonArray(new JsonObject
            {
                ["name"] = $"net.minecraftforge:forge:{minecraft}-{forge}:client"
            });
            await WriteInstalledForgeProfileAsync(mcDir, profile);
            Assert.Equal(id, await InstalledVersionService.FindAsync(mcDir, minecraft, "Forge", forge));
        }
    }

    private static async Task InstalledForgeRejectConflictsAsync()
    {
        using var work = TestWork.Create();
        var (minecraft, forge) = InstalledForgeFixtures[1];
        var mutations = new (string Name, Action<JsonObject> Change)[]
        {
            ("wrong-client-version", p => ForgeLibrary(p, "forge", "client")["name"] =
                $"net.minecraftforge:forge:{minecraft}-68.0.1:client"),
            ("wrong-universal-version", p => ForgeLibrary(p, "forge", "universal")["name"] =
                $"net.minecraftforge:forge:{minecraft}-68.0.1:universal"),
            ("wrong-fmlloader-version", p => ForgeLibrary(p, "fmlloader")["name"] =
                $"net.minecraftforge:fmlloader:{minecraft}-68.0.1"),
            ("unsupported-fmlloader-classifier", p => ForgeLibrary(p, "fmlloader")["name"] =
                $"net.minecraftforge:fmlloader:{minecraft}-{forge}:client"),
            ("server-classifier", p => ForgeLibrary(p, "forge", "client")["name"] =
                $"net.minecraftforge:forge:{minecraft}-{forge}:server"),
            ("sources-classifier", p => ForgeLibrary(p, "forge", "client")["name"] =
                $"net.minecraftforge:forge:{minecraft}-{forge}:sources"),
            ("missing-loader-evidence", p => p["libraries"] = new JsonArray()),
            ("wrong-minecraft", p => p["inheritsFrom"] = "26.1.2"),
            ("conflicting-argument", p => p["arguments"]!["game"]!.AsArray().Add("--fml.forgeVersion=68.0.1")),
            ("vanilla-entry-point", p => p["mainClass"] = "net.minecraft.client.main.Main"),
            ("fabric-conflict", p => p["libraries"]!.AsArray().Add(new JsonObject { ["name"] = "net.fabricmc:fabric-loader:0.16.10" })),
            ("neoforge-conflict", p => p["libraries"]!.AsArray().Add(new JsonObject { ["name"] = "net.neoforged:neoforge:26.4.1.1" }))
        };
        foreach (var (name, change) in mutations)
        {
            JsonObject profile = await ReadInstalledForgeFixtureAsync(minecraft, forge);
            change(profile);
            string mcDir = work.Path(name);
            await WriteInstalledForgeProfileAsync(mcDir, profile);
            await Assert.ThrowsAsync<InvalidOperationException>(() =>
                InstalledVersionService.FindAsync(mcDir, minecraft, "Forge", forge),
                "接受 client 分类后仍必须拒绝冲突配置：" + name);
        }

        static JsonObject ForgeLibrary(JsonObject profile, string artifact, string? classifier = null) =>
            profile["libraries"]!.AsArray().OfType<JsonObject>().Single(library =>
            {
                string[] parts = library["name"]!.GetValue<string>().Split(':');
                return parts[0] == "net.minecraftforge" && parts[1] == artifact &&
                    (classifier is null ? parts.Length == 3 : parts.Length == 4 && parts[3] == classifier);
            });
    }

    private static async Task InstalledForgePackPublishingAsync()
    {
        using var work = TestWork.Create();
        foreach (var (minecraft, forge) in InstalledForgeFixtures)
        foreach (bool curseforge in new[] { false, true })
        {
            string key = minecraft + "-" + curseforge;
            string mcDir = work.Path(key);
            string pack = work.Path(key + (curseforge ? ".zip" : ".mrpack"));
            if (curseforge)
                await CreateCurseForgePackAsync(pack, "Installed Forge", "1", minecraft, "forge-" + forge,
                    Array.Empty<(long, long, bool)>());
            else
                await CreatePackAsync(pack, "Installed Forge", "1", minecraft, "forge", forge, Array.Empty<PackFile>());

            JsonObject profile = await ReadInstalledForgeFixtureAsync(minecraft, forge);
            string id = profile["id"]!.GetValue<string>();
            using var http = new HttpClient(new FakeHttpMessageHandler());
            ModpackInstallResult result = await ModpackInstaller.InstallAsync(pack, mcDir, (_, _) => { },
                async (mc, loader, version, _) =>
                {
                    Assert.Equal(minecraft, mc);
                    Assert.Equal("Forge", loader);
                    Assert.Equal(forge, version);
                    WriteVersion(mcDir, mc, mc, "", "", includeLoader: false);
                    await WriteInstalledForgeProfileAsync(mcDir, profile);
                    // Main-window installation validates here; pack publishing validates a second time.
                    Assert.Equal(id, await InstalledVersionService.FindAsync(mcDir, mc, loader, version));
                }, httpClient: http, curseForgeApiKey: curseforge ? "test-key" : null);
            JsonObject published = JsonNode.Parse(await File.ReadAllTextAsync(
                Path.Combine(result.GameDirectory, result.VersionId + ".json")))!.AsObject();
            Assert.Equal(result.VersionId, published["id"]!.GetValue<string>());
            Assert.Equal(minecraft, published["inheritsFrom"]!.GetValue<string>());
            Assert.True(published["libraries"]!.AsArray().Any(l =>
                l!["name"]!.GetValue<string>() == $"net.minecraftforge:forge:{minecraft}-{forge}:client"));
        }
    }
}
