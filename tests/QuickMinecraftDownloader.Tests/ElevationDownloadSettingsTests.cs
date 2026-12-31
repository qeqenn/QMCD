using System.Globalization;
using QuickMinecraftDownloader.Services;

namespace QuickMinecraftDownloader.Tests;

internal static partial class Program
{
    private static async Task ElevationDownloadSettingsAsync()
    {
        using var work = TestWork.Create();
        string output = work.Path("游戏目录 & 空格", ".minecraft");
        var legacyRequests = new[]
        {
            new InstallationRequest(output, ModpackPath: work.Path("整合包 & 空格.mrpack")),
            new InstallationRequest(output, ModpackPath: work.Path("CurseForge.zip")),
            new InstallationRequest(output, MinecraftVersion: "1.20.1"),
            new InstallationRequest(output, MinecraftVersion: "1.20.1",
                LoaderName: "Forge", LoaderVersion: "47.2.0")
        };
        var settingsCases = new[]
        {
            new DownloadSettings { ThreadsPerFile = 7, ConcurrentFiles = 2 },
            new DownloadSettings(),
            new DownloadSettings { ThreadsPerFile = 1, ConcurrentFiles = 512 },
            new DownloadSettings { ThreadsPerFile = 512, ConcurrentFiles = 1 }
        };

        CultureInfo previousCulture = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("fr-FR");
            foreach (InstallationRequest legacy in legacyRequests)
            {
                string[] oldArguments = legacy.ToArguments();
                Assert.Equal(legacy.ModpackPath is null ? 5 : 3, oldArguments.Length);
                Assert.False(oldArguments.Contains("--download-settings"), "旧请求不能添加下载设置参数");
                Assert.Equal(legacy, InstallationRequest.ParseArguments(oldArguments));
                Assert.True(InstallationRequest.ParseArguments(oldArguments)!.Downloads is null);

                foreach (DownloadSettings settings in settingsCases)
                {
                    var request = legacy with { Downloads = settings };
                    string[] arguments = request.ToArguments();
                    Assert.Equal(oldArguments.Length + 3, arguments.Length);
                    Assert.True(arguments.Take(oldArguments.Length).SequenceEqual(oldArguments), "必须保留旧参数的位置");
                    Assert.True(arguments.TakeLast(3).SequenceEqual(new[]
                    {
                        "--download-settings",
                        settings.ThreadsPerFile.ToString(CultureInfo.InvariantCulture),
                        settings.ConcurrentFiles.ToString(CultureInfo.InvariantCulture)
                    }));
                    Assert.Equal(request, InstallationRequest.ParseArguments(arguments));
                    var start = InstallationElevation.CreateStartInfo(request, work.Path("QMCD.exe"));
                    Assert.True(start.ArgumentList.SequenceEqual(arguments), "提权启动必须逐项保留设置快照");
                }
            }
        }
        finally
        {
            CultureInfo.CurrentCulture = previousCulture;
        }

        string[] malformedNumbers =
        [
            "", "0", "513", "-1", "+4", " 4", "4 ", "4.0", "1,000", "NaN", "2147483648", "٤"
        ];
        foreach (InstallationRequest legacy in legacyRequests)
        {
            string[] original = legacy.ToArguments();
            foreach (string invalid in malformedNumbers)
            {
                foreach (bool invalidThreads in new[] { false, true })
                {
                    string[] arguments = [.. original, "--download-settings",
                        invalidThreads ? invalid : "4", invalidThreads ? "4" : invalid];
                    await Assert.ThrowsAsync<ArgumentException>(() =>
                    {
                        InstallationRequest.ParseArguments(arguments);
                        return Task.CompletedTask;
                    }, "畸形或越界下载设置必须拒绝");
                }
            }

            string[][] malformedArguments =
            [
                [.. original, "--downloads", "4", "4"],
                [.. original, "--download-settings"],
                [.. original, "--download-settings", "4"],
                [.. original, "--download-settings", "4", "4", "extra"],
                [.. original, "--download-settings", "4", "4", "--download-settings", "4", "4"]
            ];
            foreach (string[] arguments in malformedArguments)
            {
                await Assert.ThrowsAsync<ArgumentException>(() =>
                {
                    InstallationRequest.ParseArguments(arguments);
                    return Task.CompletedTask;
                }, "标记错误、参数缺失、额外参数必须拒绝");
            }

            foreach (DownloadSettings invalid in new[]
            {
                new DownloadSettings { ThreadsPerFile = 0 },
                new DownloadSettings { ThreadsPerFile = 513 },
                new DownloadSettings { ConcurrentFiles = 0 },
                new DownloadSettings { ConcurrentFiles = 513 },
                new DownloadSettings { ThreadsPerFile = int.MinValue, ConcurrentFiles = int.MaxValue }
            })
            {
                await Assert.ThrowsAsync<ArgumentException>(() =>
                {
                    (legacy with { Downloads = invalid }).ToArguments();
                    return Task.CompletedTask;
                }, "生成命令行时也必须拒绝越界设置");
            }
        }
        Assert.True(InstallationRequest.ParseArguments(Array.Empty<string>()) is null);
    }
}
