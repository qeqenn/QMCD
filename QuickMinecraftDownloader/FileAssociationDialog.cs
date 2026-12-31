using QuickMinecraftDownloader.Services;

namespace QuickMinecraftDownloader;

public sealed class FileAssociationDialog : Form
{
    private readonly CheckBox _associateCheckBox;

    public bool AssociateModrinthPack => _associateCheckBox.Checked;

    public FileAssociationDialog(bool associateModrinthPack, FileAssociationStatus status)
    {
        Text = "打开方式管理";
        Name = nameof(FileAssociationDialog);
        ClientSize = new Size(560, 292);
        FormBorderStyle = FormBorderStyle.FixedDialog;
        StartPosition = FormStartPosition.CenterParent;
        MaximizeBox = false;
        MinimizeBox = false;
        ShowInTaskbar = false;

        var introduction = new Label
        {
            Text = "选择是否让 Windows 使用 QuickMinecraftDownloader 打开 Modrinth 整合包（.mrpack）。",
            AutoSize = false,
            Location = new Point(16, 14),
            Size = new Size(528, 40)
        };
        _associateCheckBox = new CheckBox
        {
            Text = "关联 .mrpack 文件（推荐）",
            Location = new Point(16, 62),
            Size = new Size(528, 26),
            Checked = associateModrinthPack
        };
        var typeLabel = new Label
        {
            Text = $"资源管理器中的“类型”将显示为“{ModrinthFileAssociation.FriendlyTypeName}”，图标使用 QuickMinecraftDownloader.exe。",
            AutoSize = false,
            Location = new Point(16, 98),
            Size = new Size(528, 40)
        };
        var statusLabel = new Label
        {
            Text = status.IsAssociated
                ? $"当前状态：{status.Description}"
                : "当前状态：关联缺失或已失效。保存并启用后，QMCD 会自动修复。",
            AutoSize = false,
            Location = new Point(16, 144),
            Size = new Size(528, 40),
            ForeColor = status.IsAssociated ? SystemColors.ControlText : Color.DarkOrange
        };
        var pathLabel = new Label
        {
            Text = $"程序位置：{status.ExecutablePath}",
            AutoSize = false,
            Location = new Point(16, 190),
            Size = new Size(528, 40),
            AutoEllipsis = true
        };
        var save = new Button
        {
            Text = "保存",
            DialogResult = DialogResult.OK,
            Location = new Point(380, 244),
            Size = new Size(78, 28)
        };
        var cancel = new Button
        {
            Text = "取消",
            DialogResult = DialogResult.Cancel,
            Location = new Point(466, 244),
            Size = new Size(78, 28)
        };

        Controls.AddRange(new Control[]
        {
            introduction, _associateCheckBox, typeLabel, statusLabel, pathLabel, save, cancel
        });
        AcceptButton = save;
        CancelButton = cancel;
    }
}
