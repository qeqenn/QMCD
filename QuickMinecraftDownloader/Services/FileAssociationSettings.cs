namespace QuickMinecraftDownloader.Services;

/// <summary>
/// 文件关联的用户设置。null 表示尚未作出选择（首次使用）。
/// </summary>
public sealed record FileAssociationSettings
{
    public bool? AssociateModrinthPack { get; init; }
}
