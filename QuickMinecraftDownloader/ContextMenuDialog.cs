using QuickMinecraftDownloader.Services;

namespace QuickMinecraftDownloader;

public sealed class ContextMenuDialog : Form
{
    private readonly CheckBox _mrpackMenuCheckBox;
    private readonly CheckBox _zipMenuCheckBox;

    public bool MrpackContextMenu => _mrpackMenuCheckBox.Checked;
    public bool ZipContextMenu => _zipMenuCheckBox.Checked;

    public ContextMenuDialog(FileAssociationSettings settings, string executablePath,
        bool mrpackMenuRegistered, bool zipMenuRegistered)
    {
        Text = "右键菜单管理";
        Name = nameof(ContextMenuDialog);
        ClientSize = new Size(560, 292);
        FormBorderStyle = FormBorderStyle.FixedDialog;
        StartPosition = FormStartPosition.CenterParent;
        MaximizeBox = false;
        MinimizeBox = false;
        ShowInTaskbar = false;

        var introduction = new Label
        {
            Text = "选择要添加“安装整合包”右键菜单的文件类型。安装时使用最近的游戏目录，没有可用目录时会提示选择。",
            Location = new Point(16, 14),
            Size = new Size(528, 40)
        };
        _mrpackMenuCheckBox = new CheckBox
        {
            Text = "在 .mrpack 文件右键菜单中添加“安装整合包”",
            Location = new Point(16, 62),
            Size = new Size(528, 26),
            Checked = settings.MrpackContextMenu ?? mrpackMenuRegistered
        };
        _zipMenuCheckBox = new CheckBox
        {
            Text = "在 .zip 文件右键菜单中添加“安装整合包”",
            Location = new Point(16, 94),
            Size = new Size(528, 26),
            Checked = settings.ZipContextMenu ?? zipMenuRegistered
        };
        var statusLabel = new Label
        {
            Text = $"当前右键菜单：.mrpack {(mrpackMenuRegistered ? "已启用" : "未注册或已失效")}；" +
                $".zip {(zipMenuRegistered ? "已启用" : "未注册或已失效")}。\n保存并启用可修复菜单。Windows 11 中可能需点击“显示更多选项”。",
            Location = new Point(16, 132),
            Size = new Size(528, 44)
        };
        var pathLabel = new Label
        {
            Text = $"程序位置：{executablePath}",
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
            introduction, _mrpackMenuCheckBox, _zipMenuCheckBox, statusLabel, pathLabel, save, cancel
        });
        AcceptButton = save;
        CancelButton = cancel;
    }
}
