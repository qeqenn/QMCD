using QuickMinecraftDownloader.Services;

namespace QuickMinecraftDownloader.Tests;

internal static partial class Program
{
    private static async Task FileAssociationSettingsAsync()
    {
        using var work = TestWork.Create();
        string path = work.Path("config", "file-association.json");

        FileAssociationSettings missing = FileAssociationSettingsStore.Load(path);
        Assert.True(missing.AssociateModrinthPack is null, "配置不存在时应视为首次使用（null）");
        Assert.True(missing.MrpackContextMenu is null && missing.ZipContextMenu is null,
            "新菜单开关在首次使用时应为 null");

        FileAssociationSettingsStore.Save(new FileAssociationSettings { AssociateModrinthPack = false }, path);
        Assert.Equal(false, FileAssociationSettingsStore.Load(path).AssociateModrinthPack);
        FileAssociationSettingsStore.Save(new FileAssociationSettings { AssociateModrinthPack = true }, path);
        Assert.Equal(true, FileAssociationSettingsStore.Load(path).AssociateModrinthPack);
        Assert.True(FileAssociationSettingsStore.Load(path).MrpackContextMenu is null,
            "旧设置缺少右键菜单开关时应自动兼容");

        var menus = new FileAssociationSettings
        {
            AssociateModrinthPack = false, MrpackContextMenu = true, ZipContextMenu = false
        };
        FileAssociationSettingsStore.Save(menus, path);
        Assert.Equal(menus, FileAssociationSettingsStore.Load(path));
        menus = menus with { MrpackContextMenu = false, ZipContextMenu = true };
        FileAssociationSettingsStore.Save(menus, path);
        Assert.Equal(menus, FileAssociationSettingsStore.Load(path));

        await File.WriteAllTextAsync(path, "{broken json");
        Assert.True(FileAssociationSettingsStore.Load(path).AssociateModrinthPack is null,
            "损坏的配置应按首次使用处理而不是崩溃");
    }

    private static async Task FileAssociationCommandLineAsync()
    {
        string exe = Path.GetFullPath(Path.Combine("程序 目录", "QuickMinecraftDownloader.exe"));
        Assert.Equal($"\"{Path.GetFullPath(exe)}\" \"%1\"", ModrinthFileAssociation.BuildOpenCommand(exe));
        Assert.Equal($"\"{Path.GetFullPath(exe)}\",0", ModrinthFileAssociation.BuildIconValue(exe));
        Assert.Equal(".mrpack", ModrinthFileAssociation.Extension);
        Assert.Equal("Modrinth整合包", ModrinthFileAssociation.FriendlyTypeName);
        await Task.CompletedTask;
    }
}
