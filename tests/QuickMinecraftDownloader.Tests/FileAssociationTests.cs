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

        FileAssociationSettingsStore.Save(new FileAssociationSettings { AssociateModrinthPack = false }, path);
        Assert.Equal(false, FileAssociationSettingsStore.Load(path).AssociateModrinthPack);
        FileAssociationSettingsStore.Save(new FileAssociationSettings { AssociateModrinthPack = true }, path);
        Assert.Equal(true, FileAssociationSettingsStore.Load(path).AssociateModrinthPack);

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
