namespace QuickMinecraftDownloader.Services;

/// <summary>
/// 文件关联和右键菜单的用户设置。null 表示尚未作出选择（首次使用）。
/// </summary>
public sealed record FileAssociationSettings
{
    public bool? AssociateModrinthPack { get; init; }
    public bool? MrpackContextMenu { get; init; }
    public bool? ZipContextMenu { get; init; }
}
