using Microsoft.Win32;
using QuickMinecraftDownloader.Services;

namespace QuickMinecraftDownloader.Tests;

internal static partial class Program
{
    private static async Task ModpackContextMenuRegistrationAsync()
    {
        using var work = TestWork.Create();
        string executable = work.Path("程序 空格 & (1).exe");
        string movedExecutable = work.Path("移动后的程序.exe");
        await File.WriteAllTextAsync(executable, "test placeholder");
        await File.WriteAllTextAsync(movedExecutable, "test placeholder");

        // 在隔离注册表路径验证真实读写，不修改资源管理器菜单或用户的文件关联。
        string testRoot = @"Software\QuickMinecraftDownloader.Tests\ContextMenu-" + Guid.NewGuid().ToString("N");
        try
        {
            using RegistryKey classes = Registry.CurrentUser.CreateSubKey(testRoot, writable: true);
            using RegistryKey zip = classes.CreateSubKey(".zip", writable: true);
            zip.SetValue("", "Other.ZipApplication");
            using RegistryKey mrpack = classes.CreateSubKey(".mrpack", writable: true);
            mrpack.SetValue("", "Other.ModpackApplication");
            using RegistryKey otherMenu = classes.CreateSubKey(
                @"SystemFileAssociations\.zip\shell\OtherApplication", writable: true);
            otherMenu.SetValue("", "其他菜单");

            Assert.False(ModpackContextMenu.IsRegistered(classes, ".zip", executable));
            ModpackContextMenu.SetEnabled(classes, ".MRPACK", true, executable);
            ModpackContextMenu.SetEnabled(classes, ".zip", true, executable);
            Assert.True(ModpackContextMenu.IsRegistered(classes, ".mrpack", executable));
            Assert.True(ModpackContextMenu.IsRegistered(classes, ".zip", executable));
            Assert.Equal("Other.ZipApplication", zip.GetValue("") as string);
            Assert.Equal("Other.ModpackApplication", mrpack.GetValue("") as string);

            using (RegistryKey command = classes.OpenSubKey(
                @"SystemFileAssociations\.zip\shell\QuickMinecraftDownloader.InstallModpack\command", writable: true)!)
            {
                Assert.Equal(ModrinthFileAssociation.BuildOpenCommand(executable), command.GetValue("") as string);
                command.SetValue("", "stale command");
            }
            Assert.False(ModpackContextMenu.IsRegistered(classes, ".zip", executable));
            ModpackContextMenu.SetEnabled(classes, ".zip", true, executable);
            Assert.True(ModpackContextMenu.IsRegistered(classes, ".zip", executable));

            Assert.False(ModpackContextMenu.IsRegistered(classes, ".zip", movedExecutable));
            ModpackContextMenu.SetEnabled(classes, ".zip", true, movedExecutable);
            Assert.True(ModpackContextMenu.IsRegistered(classes, ".zip", movedExecutable));
            ModpackContextMenu.SetEnabled(classes, ".mrpack", false, null);
            ModpackContextMenu.SetEnabled(classes, ".mrpack", false, null);
            Assert.False(ModpackContextMenu.IsRegistered(classes, ".mrpack", executable));
            Assert.True(ModpackContextMenu.IsRegistered(classes, ".zip", movedExecutable));
            ModpackContextMenu.SetEnabled(classes, ".zip", false, null);
            Assert.False(ModpackContextMenu.IsRegistered(classes, ".zip", movedExecutable));
            Assert.Equal("Other.ZipApplication", zip.GetValue("") as string);
            Assert.Equal("Other.ModpackApplication", mrpack.GetValue("") as string);
            Assert.Equal("其他菜单", otherMenu.GetValue("") as string);
        }
        finally
        {
            Registry.CurrentUser.DeleteSubKeyTree(testRoot, throwOnMissingSubKey: false);
        }
    }

    private static async Task OpenedModpackArgumentsAsync()
    {
        using var work = TestWork.Create();
        foreach (string extension in new[] { ".mrpack", ".zip", ".MRPACK", ".ZIP" })
        {
            string path = work.Path("整合包 空格 & (1)" + extension);
            await File.WriteAllTextAsync(path, "test placeholder");
            string? opened = InstallationRequest.ParseOpenedModpackPath([path]);
            Assert.Equal(Path.GetFullPath(path), opened);
            var request = new InstallationRequest(work.Path("游戏目录"), ModpackPath: opened);
            Assert.Equal(opened, InstallationRequest.ParseArguments(request.ToArguments())!.ModpackPath);
        }

        Assert.True(InstallationRequest.ParseOpenedModpackPath([]) is null);
        Assert.True(InstallationRequest.ParseOpenedModpackPath(["notes.txt"]) is null);
        Assert.True(InstallationRequest.ParseOpenedModpackPath(["one.zip", "two.zip"]) is null);
        Assert.True(InstallationRequest.ParseOpenedModpackPath(["--install-modpack", "pack.zip", "output"]) is null);
        await Assert.ThrowsAsync<ArgumentException>(() => Task.FromResult(
            InstallationRequest.ParseOpenedModpackPath([work.Path("missing.zip")])),
            "缺失的整合包应在启动时给出错误");
    }
}
