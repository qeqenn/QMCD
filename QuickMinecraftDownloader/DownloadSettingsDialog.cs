using QuickMinecraftDownloader.Services;

namespace QuickMinecraftDownloader;

public sealed class DownloadSettingsDialog : Form
{
    private readonly NumericUpDown threadsPerFileInput;
    private readonly NumericUpDown concurrentFilesInput;

    public DownloadSettings Settings => new DownloadSettings
    {
        ThreadsPerFile = (int)threadsPerFileInput.Value,
        ConcurrentFiles = (int)concurrentFilesInput.Value
    }.Normalize();

    public DownloadSettingsDialog(DownloadSettings settings)
    {
        ArgumentNullException.ThrowIfNull(settings);
        DownloadSettings normalized = settings.Normalize();

        Text = "下载设置";
        Name = nameof(DownloadSettingsDialog);
        FormBorderStyle = FormBorderStyle.FixedDialog;
        StartPosition = FormStartPosition.CenterParent;
        MaximizeBox = false;
        MinimizeBox = false;
        ShowInTaskbar = false;
        AutoScaleDimensions = new SizeF(7F, 17F);
        AutoScaleMode = AutoScaleMode.Font;
        ClientSize = new Size(520, 274);

        threadsPerFileInput = CreateInput("threadsPerFileInput", normalized.ThreadsPerFile, 0);
        concurrentFilesInput = CreateInput("concurrentFilesInput", normalized.ConcurrentFiles, 1);

        var layout = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            Padding = new Padding(16),
            ColumnCount = 2,
            RowCount = 6
        };
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 150F));
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 40F));
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 32F));
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 38F));
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 32F));
        layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100F));
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 34F));

        var introduction = CreateLabel("设置下载并行度，两项均可设置为 1–512，默认均为 32。");
        layout.Controls.Add(introduction, 0, 0);
        layout.SetColumnSpan(introduction, 2);
        layout.Controls.Add(CreateLabel("单文件下载线程数："), 0, 1);
        layout.Controls.Add(threadsPerFileInput, 1, 1);
        var threadsDescription = CreateLabel("单个文件使用的并行下载连接数。服务器不支持分段时使用单连接。");
        layout.Controls.Add(threadsDescription, 0, 2);
        layout.SetColumnSpan(threadsDescription, 2);
        layout.Controls.Add(CreateLabel("同时下载文件数："), 0, 3);
        layout.Controls.Add(concurrentFilesInput, 1, 3);
        var filesDescription = CreateLabel("同时下载的文件数量。较大的数值会增加网络和磁盘负载。");
        layout.Controls.Add(filesDescription, 0, 4);
        layout.SetColumnSpan(filesDescription, 2);

        var restoreButton = new Button
        {
            Name = "restoreDefaultsButton",
            Text = "恢复默认",
            AutoSize = true,
            TabIndex = 2,
            UseVisualStyleBackColor = true
        };
        restoreButton.Click += (_, _) =>
        {
            var defaults = new DownloadSettings();
            threadsPerFileInput.Value = defaults.ThreadsPerFile;
            concurrentFilesInput.Value = defaults.ConcurrentFiles;
        };
        var saveButton = new Button
        {
            Name = "saveButton",
            Text = "保存",
            DialogResult = DialogResult.OK,
            AutoSize = true,
            TabIndex = 3,
            UseVisualStyleBackColor = true
        };
        var cancelButton = new Button
        {
            Name = "cancelButton",
            Text = "取消",
            DialogResult = DialogResult.Cancel,
            AutoSize = true,
            TabIndex = 4,
            UseVisualStyleBackColor = true
        };
        var buttons = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 3,
            RowCount = 1,
            Margin = Padding.Empty,
            TabIndex = 2
        };
        buttons.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));
        buttons.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        buttons.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        buttons.Controls.Add(restoreButton, 0, 0);
        buttons.Controls.Add(saveButton, 1, 0);
        buttons.Controls.Add(cancelButton, 2, 0);
        layout.Controls.Add(buttons, 0, 5);
        layout.SetColumnSpan(buttons, 2);

        Controls.Add(layout);
        AcceptButton = saveButton;
        CancelButton = cancelButton;
    }

    private static NumericUpDown CreateInput(string name, int value, int tabIndex) => new()
    {
        Name = name,
        Minimum = DownloadSettings.MinimumConcurrency,
        Maximum = DownloadSettings.MaximumConcurrency,
        DecimalPlaces = 0,
        Value = value,
        Width = 96,
        TabIndex = tabIndex
    };

    private static Label CreateLabel(string text) => new()
    {
        Text = text,
        Dock = DockStyle.Fill,
        TextAlign = ContentAlignment.MiddleLeft,
        AutoSize = false,
        TabStop = false
    };
}
