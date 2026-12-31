using System.Reflection;
using System.Windows.Forms;
using Optifine.Installer;
using QuickMinecraftDownloader.Services;

namespace QuickMinecraftDownloader.Tests;

internal static partial class Program
{
    private static async Task OptifineVersionMatchingAsync()
    {
        var versions = new[]
        {
            new OptifineVersion("1.20", "HD_U_I5", "", false, DateTime.UnixEpoch),
            new OptifineVersion("1.20", "HD_U_I5_pre5", "", true, DateTime.UnixEpoch),
            new OptifineVersion("1.20.1", "HD_U_I6", "", false, DateTime.UnixEpoch),
            new OptifineVersion("1.20.1", "HD_U_I6_pre1", "", true, DateTime.UnixEpoch),
            new OptifineVersion("1.20.4", "HD_U_I7", "", false, DateTime.UnixEpoch),
            new OptifineVersion("1.20.10", "HD_U_I7", "", false, DateTime.UnixEpoch)
        };
        foreach (string mc in new[] { "1.20", "1.20.1" })
        {
            var matched = LoaderVersionChecker.FilterOptifineVersions(versions, mc);
            Assert.Equal(2, matched.Count, "只应接受目标游戏版本的正式版和预览版");
            foreach (var v in versions)
                Assert.Equal(v.MinecraftVersion == mc, matched.Contains(v.Version));
            foreach (var name in matched)
                Assert.Equal(mc, LoaderVersionChecker.SelectOptifineVersion(versions, mc, name).MinecraftVersion);
        }
        Assert.True(versions[0].Version.StartsWith("OptiFine_"), "实际库模型为正式版添加 OptiFine_ 前缀");
        Assert.True(versions[1].Version.StartsWith("preview_OptiFine_"), "实际库模型为预览版添加 preview_OptiFine_ 前缀");
        Assert.Equal(0, LoaderVersionChecker.FilterOptifineVersions(versions, "1.19").Count);
        try
        {
            LoaderVersionChecker.SelectOptifineVersion(versions, "1.20", versions[2].Version);
            throw new Exception("安装入口必须拒绝不匹配的版本");
        }
        catch (InvalidOperationException ex)
        {
            Assert.True(ex.Message.Contains("不匹配") && ex.Message.Contains("1.20.1"));
        }
        await Assert.ThrowsAsync<InvalidOperationException>(() =>
        {
            LoaderVersionChecker.SelectOptifineVersion(versions, "1.20", "missing");
            return Task.CompletedTask;
        }, "安装入口必须拒绝不存在的版本");
    }

    private static Task LoaderDropdownStateAsync()
    {
        var completion = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var thread = new Thread(() =>
        {
            try
            {
                using var form = new Form1();
                const BindingFlags flags = BindingFlags.NonPublic | BindingFlags.Instance;
                T Field<T>(string name) => (T)typeof(Form1).GetField(name, flags)!.GetValue(form)!;
                void Call(string name, params object[] args) => typeof(Form1).GetMethod(name, flags)!.Invoke(form, args);
                var dropdown = Field<ComboBox>("加载器版本");
                var vanilla = Field<RadioButton>("无加载器");
                var cache = Field<Dictionary<string, List<string>>>("_loaderVersionsCache");

                Call("ResetLoaderRadios");
                Assert.False(dropdown.Enabled);
                // 成功和失败均通过同一 finally 恢复状态；重复覆盖该恢复流程。
                for (int recovery = 0; recovery < 2; recovery++)
                {
                    vanilla.Checked = true;
                    Call("SetInstallationState", true);
                    Call("SetInstallationState", false);
                    Assert.False(dropdown.Enabled);
                    foreach (string loader in new[] { "Forge", "Fabric", "NeoForge", "Optifine" })
                    {
                        cache[loader] = new List<string> { "latest", "older" };
                        var radio = Field<RadioButton>(loader);
                        radio.Enabled = true;
                        radio.Checked = true;
                        Assert.True(dropdown.Enabled, loader + " 应恢复版本选择");
                        dropdown.SelectedIndex = 1;
                        Assert.Equal("older", dropdown.SelectedItem as string);
                        Call("SetInstallationState", true);
                        Call("FillLoaderVersions"); // 查询回调或切换事件在安装中刷新列表
                        Assert.False(dropdown.Enabled);
                        Call("SetInstallationState", false);
                        Assert.True(dropdown.Enabled);
                        vanilla.Checked = true;
                        Assert.False(dropdown.Enabled);
                    }
                }
                cache["Forge"] = new List<string>();
                Field<RadioButton>("Forge").Checked = true;
                Assert.False(dropdown.Enabled);
                Assert.Equal(-1, dropdown.SelectedIndex, "无可用版本占位项不能成为默认选择");
                Call("SetInstallationState", false);
                Assert.False(dropdown.Enabled);
                Call("ResetLoaderRadios");
                Assert.False(dropdown.Enabled);
                Assert.Equal(0, cache.Count);
                completion.SetResult();
            }
            catch (Exception ex) { completion.SetException(ex); }
        }) { IsBackground = true };
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        return completion.Task;
    }
}
