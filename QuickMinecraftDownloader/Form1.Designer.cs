namespace QuickMinecraftDownloader
{
    partial class Form1
    {
        /// <summary>
        ///  Required designer variable.
        /// </summary>
        private System.ComponentModel.IContainer components = null;

        /// <summary>
        ///  Clean up any resources being used.
        /// </summary>
        /// <param name="disposing">true if managed resources should be disposed; otherwise, false.</param>
        protected override void Dispose(bool disposing)
        {
            if (disposing && (components != null))
            {
                components.Dispose();
            }
            base.Dispose(disposing);
        }

        #region Windows Form Designer generated code

        /// <summary>
        ///  Required method for Designer support - do not modify
        ///  the contents of this method with the code editor.
        /// </summary>
        private void InitializeComponent()
        {
            components = new System.ComponentModel.Container();
            System.ComponentModel.ComponentResourceManager resources = new System.ComponentModel.ComponentResourceManager(typeof(Form1));
            menuStrip1 = new MenuStrip();
            文件ToolStripMenuItem = new ToolStripMenuItem();
            退出ToolStripMenuItem = new ToolStripMenuItem();
            选项ToolStripMenuItem = new ToolStripMenuItem();
            清除ToolStripMenuItem = new ToolStripMenuItem();
            历史记录ToolStripMenuItem = new ToolStripMenuItem();
            缓存ToolStripMenuItem = new ToolStripMenuItem();
            设置ToolStripMenuItem = new ToolStripMenuItem();
            CurseForgeApiKeyToolStripMenuItem = new ToolStripMenuItem();
            下载设置ToolStripMenuItem = new ToolStripMenuItem();
            安装ToolStripMenuItem = new ToolStripMenuItem();
            java运行时ToolStripMenuItem = new ToolStripMenuItem();
            整合包ToolStripMenuItem = new ToolStripMenuItem();
            label1 = new Label();
            输出文件夹 = new ComboBox();
            选择文件夹 = new Button();
            label2 = new Label();
            GameVers = new ComboBox();
            正式版 = new RadioButton();
            GameVerPanel = new Panel();
            远古版 = new RadioButton();
            愚人节版 = new RadioButton();
            预览版 = new RadioButton();
            刷新GameVer = new Button();
            label3 = new Label();
            ModLoaderPanel = new Panel();
            Optifine = new RadioButton();
            Fabric = new RadioButton();
            NeoForge = new RadioButton();
            Forge = new RadioButton();
            无加载器 = new RadioButton();
            扫描文件夹 = new Button();
            开始安装 = new Button();
            folderBrowserDialog1 = new FolderBrowserDialog();
            安装进度 = new ProgressBar();
            加载器版本 = new ComboBox();
            堆肥桶 = new PictureBox();
            timer1 = new System.Windows.Forms.Timer(components);
            子进度 = new ProgressBar();
            日志 = new RichTextBox();
            menuStrip1.SuspendLayout();
            GameVerPanel.SuspendLayout();
            ModLoaderPanel.SuspendLayout();
            ((System.ComponentModel.ISupportInitialize)堆肥桶).BeginInit();
            SuspendLayout();
            // 
            // menuStrip1
            // 
            menuStrip1.BackColor = SystemColors.Control;
            menuStrip1.ImageScalingSize = new Size(32, 32);
            menuStrip1.Items.AddRange(new ToolStripItem[] { 文件ToolStripMenuItem, 选项ToolStripMenuItem, 安装ToolStripMenuItem });
            menuStrip1.Location = new Point(0, 0);
            menuStrip1.Name = "menuStrip1";
            menuStrip1.Padding = new Padding(12, 4, 0, 4);
            menuStrip1.Size = new Size(1600, 43);
            menuStrip1.TabIndex = 0;
            menuStrip1.Text = "menuStrip1";
            // 
            // 文件ToolStripMenuItem
            // 
            文件ToolStripMenuItem.DropDownItems.AddRange(new ToolStripItem[] { 退出ToolStripMenuItem });
            文件ToolStripMenuItem.Name = "文件ToolStripMenuItem";
            文件ToolStripMenuItem.Size = new Size(82, 35);
            文件ToolStripMenuItem.Text = "文件";
            // 
            // 退出ToolStripMenuItem
            // 
            退出ToolStripMenuItem.Name = "退出ToolStripMenuItem";
            退出ToolStripMenuItem.Size = new Size(195, 44);
            退出ToolStripMenuItem.Text = "退出";
            退出ToolStripMenuItem.Click += 退出ToolStripMenuItem_Click;
            // 
            // 选项ToolStripMenuItem
            // 
            选项ToolStripMenuItem.DropDownItems.AddRange(new ToolStripItem[] { 清除ToolStripMenuItem, 设置ToolStripMenuItem });
            选项ToolStripMenuItem.Name = "选项ToolStripMenuItem";
            选项ToolStripMenuItem.Size = new Size(82, 35);
            选项ToolStripMenuItem.Text = "选项";
            // 
            // 清除ToolStripMenuItem
            // 
            清除ToolStripMenuItem.DropDownItems.AddRange(new ToolStripItem[] { 历史记录ToolStripMenuItem, 缓存ToolStripMenuItem });
            清除ToolStripMenuItem.Name = "清除ToolStripMenuItem";
            清除ToolStripMenuItem.Size = new Size(195, 44);
            清除ToolStripMenuItem.Text = "清除";
            // 
            // 历史记录ToolStripMenuItem
            // 
            历史记录ToolStripMenuItem.Name = "历史记录ToolStripMenuItem";
            历史记录ToolStripMenuItem.Size = new Size(243, 44);
            历史记录ToolStripMenuItem.Text = "历史记录";
            历史记录ToolStripMenuItem.Click += 历史记录ToolStripMenuItem_Click;
            // 
            // 缓存ToolStripMenuItem
            // 
            缓存ToolStripMenuItem.Name = "缓存ToolStripMenuItem";
            缓存ToolStripMenuItem.Size = new Size(243, 44);
            缓存ToolStripMenuItem.Text = "缓存";
            缓存ToolStripMenuItem.Click += 缓存ToolStripMenuItem_Click;
            // 
            // 设置ToolStripMenuItem
            // 
            设置ToolStripMenuItem.DropDownItems.AddRange(new ToolStripItem[] { CurseForgeApiKeyToolStripMenuItem, 下载设置ToolStripMenuItem });
            设置ToolStripMenuItem.Name = "设置ToolStripMenuItem";
            设置ToolStripMenuItem.Size = new Size(195, 44);
            设置ToolStripMenuItem.Text = "设置";
            // 
            // CurseForgeApiKeyToolStripMenuItem
            // 
            CurseForgeApiKeyToolStripMenuItem.Name = "CurseForgeApiKeyToolStripMenuItem";
            CurseForgeApiKeyToolStripMenuItem.Size = new Size(397, 44);
            CurseForgeApiKeyToolStripMenuItem.Text = "CurseForge API 密钥...";
            CurseForgeApiKeyToolStripMenuItem.Click += CurseForgeApiKeyToolStripMenuItem_Click;
            // 
            // 下载设置ToolStripMenuItem
            // 
            下载设置ToolStripMenuItem.Name = "下载设置ToolStripMenuItem";
            下载设置ToolStripMenuItem.Size = new Size(397, 44);
            下载设置ToolStripMenuItem.Text = "下载设置...";
            下载设置ToolStripMenuItem.Click += DownloadSettingsToolStripMenuItem_Click;
            // 
            // 安装ToolStripMenuItem
            // 
            安装ToolStripMenuItem.DropDownItems.AddRange(new ToolStripItem[] { java运行时ToolStripMenuItem, 整合包ToolStripMenuItem });
            安装ToolStripMenuItem.Name = "安装ToolStripMenuItem";
            安装ToolStripMenuItem.Size = new Size(82, 35);
            安装ToolStripMenuItem.Text = "安装";
            // 
            // java运行时ToolStripMenuItem
            // 
            java运行时ToolStripMenuItem.Enabled = false;
            java运行时ToolStripMenuItem.Name = "java运行时ToolStripMenuItem";
            java运行时ToolStripMenuItem.Size = new Size(268, 44);
            java运行时ToolStripMenuItem.Text = "Java运行时";
            // 
            // 整合包ToolStripMenuItem
            // 
            整合包ToolStripMenuItem.Name = "整合包ToolStripMenuItem";
            整合包ToolStripMenuItem.Size = new Size(268, 44);
            整合包ToolStripMenuItem.Text = "整合包";
            整合包ToolStripMenuItem.Click += 整合包ToolStripMenuItem_Click;
            // 
            // label1
            // 
            label1.AutoSize = true;
            label1.Location = new Point(24, 57);
            label1.Margin = new Padding(6, 0, 6, 0);
            label1.Name = "label1";
            label1.Size = new Size(158, 31);
            label1.TabIndex = 1;
            label1.Text = "输出文件夹：";
            // 
            // 输出文件夹
            // 
            输出文件夹.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right;
            输出文件夹.FormattingEnabled = true;
            输出文件夹.Location = new Point(196, 51);
            输出文件夹.Margin = new Padding(6, 5, 6, 5);
            输出文件夹.Name = "输出文件夹";
            输出文件夹.Size = new Size(1048, 39);
            输出文件夹.TabIndex = 2;
            // 
            // 选择文件夹
            // 
            选择文件夹.Anchor = AnchorStyles.Top | AnchorStyles.Right;
            选择文件夹.Location = new Point(1260, 55);
            选择文件夹.Margin = new Padding(6, 5, 6, 5);
            选择文件夹.Name = "选择文件夹";
            选择文件夹.Size = new Size(166, 42);
            选择文件夹.TabIndex = 3;
            选择文件夹.Text = "选择文件夹";
            选择文件夹.UseVisualStyleBackColor = true;
            选择文件夹.Click += 选择文件夹_Click;
            // 
            // label2
            // 
            label2.AutoSize = true;
            label2.Location = new Point(24, 120);
            label2.Margin = new Padding(6, 0, 6, 0);
            label2.Name = "label2";
            label2.Size = new Size(134, 31);
            label2.TabIndex = 4;
            label2.Text = "选择版本：";
            // 
            // GameVers
            // 
            GameVers.DropDownStyle = ComboBoxStyle.DropDownList;
            GameVers.FormattingEnabled = true;
            GameVers.Location = new Point(196, 115);
            GameVers.Margin = new Padding(6, 5, 6, 5);
            GameVers.Name = "GameVers";
            GameVers.Size = new Size(308, 39);
            GameVers.TabIndex = 5;
            GameVers.SelectedIndexChanged += GameVers_SelectedIndexChanged;
            // 
            // 正式版
            // 
            正式版.AutoSize = true;
            正式版.Location = new Point(6, 5);
            正式版.Margin = new Padding(6, 5, 6, 5);
            正式版.Name = "正式版";
            正式版.Size = new Size(117, 35);
            正式版.TabIndex = 7;
            正式版.TabStop = true;
            正式版.Text = "正式版";
            正式版.UseVisualStyleBackColor = true;
            正式版.CheckedChanged += 正式版_CheckedChanged;
            // 
            // GameVerPanel
            // 
            GameVerPanel.Controls.Add(远古版);
            GameVerPanel.Controls.Add(愚人节版);
            GameVerPanel.Controls.Add(预览版);
            GameVerPanel.Controls.Add(正式版);
            GameVerPanel.Location = new Point(624, 115);
            GameVerPanel.Margin = new Padding(6, 5, 6, 5);
            GameVerPanel.Name = "GameVerPanel";
            GameVerPanel.Size = new Size(586, 46);
            GameVerPanel.TabIndex = 8;
            // 
            // 远古版
            // 
            远古版.AutoSize = true;
            远古版.Location = new Point(438, 5);
            远古版.Margin = new Padding(6, 5, 6, 5);
            远古版.Name = "远古版";
            远古版.Size = new Size(117, 35);
            远古版.TabIndex = 10;
            远古版.TabStop = true;
            远古版.Text = "远古版";
            远古版.UseVisualStyleBackColor = true;
            远古版.CheckedChanged += 远古版_CheckedChanged;
            // 
            // 愚人节版
            // 
            愚人节版.AutoSize = true;
            愚人节版.Location = new Point(278, 5);
            愚人节版.Margin = new Padding(6, 5, 6, 5);
            愚人节版.Name = "愚人节版";
            愚人节版.Size = new Size(141, 35);
            愚人节版.TabIndex = 9;
            愚人节版.TabStop = true;
            愚人节版.Text = "愚人节版";
            愚人节版.UseVisualStyleBackColor = true;
            愚人节版.CheckedChanged += 愚人节版_CheckedChanged;
            // 
            // 预览版
            // 
            预览版.AutoSize = true;
            预览版.Location = new Point(142, 5);
            预览版.Margin = new Padding(6, 5, 6, 5);
            预览版.Name = "预览版";
            预览版.Size = new Size(117, 35);
            预览版.TabIndex = 8;
            预览版.TabStop = true;
            预览版.Text = "预览版";
            预览版.UseVisualStyleBackColor = true;
            预览版.CheckedChanged += 预览版_CheckedChanged;
            // 
            // 刷新GameVer
            // 
            刷新GameVer.Location = new Point(520, 117);
            刷新GameVer.Margin = new Padding(6, 5, 6, 5);
            刷新GameVer.Name = "刷新GameVer";
            刷新GameVer.Size = new Size(92, 42);
            刷新GameVer.TabIndex = 9;
            刷新GameVer.Text = "刷新";
            刷新GameVer.UseVisualStyleBackColor = true;
            刷新GameVer.Click += 刷新GameVer_Click;
            // 
            // label3
            // 
            label3.AutoSize = true;
            label3.Location = new Point(24, 190);
            label3.Margin = new Padding(6, 0, 6, 0);
            label3.Name = "label3";
            label3.Size = new Size(158, 31);
            label3.TabIndex = 10;
            label3.Text = "选择加载器：";
            // 
            // ModLoaderPanel
            // 
            ModLoaderPanel.Controls.Add(Optifine);
            ModLoaderPanel.Controls.Add(Fabric);
            ModLoaderPanel.Controls.Add(NeoForge);
            ModLoaderPanel.Controls.Add(Forge);
            ModLoaderPanel.Controls.Add(无加载器);
            ModLoaderPanel.Location = new Point(196, 182);
            ModLoaderPanel.Margin = new Padding(6, 5, 6, 5);
            ModLoaderPanel.Name = "ModLoaderPanel";
            ModLoaderPanel.Size = new Size(716, 46);
            ModLoaderPanel.TabIndex = 11;
            // 
            // Optifine
            // 
            Optifine.AutoSize = true;
            Optifine.Enabled = false;
            Optifine.Location = new Point(542, 5);
            Optifine.Margin = new Padding(6, 5, 6, 5);
            Optifine.Name = "Optifine";
            Optifine.Size = new Size(138, 35);
            Optifine.TabIndex = 14;
            Optifine.TabStop = true;
            Optifine.Text = "Optifine";
            Optifine.UseVisualStyleBackColor = true;
            Optifine.CheckedChanged += Optifine_CheckedChanged;
            // 
            // Fabric
            // 
            Fabric.AutoSize = true;
            Fabric.Enabled = false;
            Fabric.Location = new Point(408, 5);
            Fabric.Margin = new Padding(6, 5, 6, 5);
            Fabric.Name = "Fabric";
            Fabric.Size = new Size(113, 35);
            Fabric.TabIndex = 13;
            Fabric.Text = "Fabric";
            Fabric.UseVisualStyleBackColor = true;
            Fabric.CheckedChanged += Fabric_CheckedChanged;
            // 
            // NeoForge
            // 
            NeoForge.AutoSize = true;
            NeoForge.Enabled = false;
            NeoForge.Location = new Point(226, 5);
            NeoForge.Margin = new Padding(6, 5, 6, 5);
            NeoForge.Name = "NeoForge";
            NeoForge.Size = new Size(160, 35);
            NeoForge.TabIndex = 12;
            NeoForge.TabStop = true;
            NeoForge.Text = "NeoForge";
            NeoForge.UseVisualStyleBackColor = true;
            NeoForge.CheckedChanged += NeoForge_CheckedChanged;
            // 
            // Forge
            // 
            Forge.AutoSize = true;
            Forge.Enabled = false;
            Forge.Location = new Point(94, 5);
            Forge.Margin = new Padding(6, 5, 6, 5);
            Forge.Name = "Forge";
            Forge.Size = new Size(111, 35);
            Forge.TabIndex = 1;
            Forge.TabStop = true;
            Forge.Text = "Forge";
            Forge.UseVisualStyleBackColor = true;
            Forge.CheckedChanged += Forge_CheckedChanged;
            // 
            // 无加载器
            // 
            无加载器.AutoSize = true;
            无加载器.Location = new Point(6, 5);
            无加载器.Margin = new Padding(6, 5, 6, 5);
            无加载器.Name = "无加载器";
            无加载器.Size = new Size(69, 35);
            无加载器.TabIndex = 0;
            无加载器.TabStop = true;
            无加载器.Text = "无";
            无加载器.UseVisualStyleBackColor = true;
            无加载器.CheckedChanged += 无加载器_CheckedChanged;
            // 
            // 扫描文件夹
            // 
            扫描文件夹.Anchor = AnchorStyles.Top | AnchorStyles.Right;
            扫描文件夹.Location = new Point(1438, 55);
            扫描文件夹.Margin = new Padding(6, 5, 6, 5);
            扫描文件夹.Name = "扫描文件夹";
            扫描文件夹.Size = new Size(150, 42);
            扫描文件夹.TabIndex = 12;
            扫描文件夹.Text = "扫描";
            扫描文件夹.UseVisualStyleBackColor = true;
            扫描文件夹.Click += 扫描文件夹_Click;
            // 
            // 开始安装
            // 
            开始安装.Location = new Point(24, 252);
            开始安装.Margin = new Padding(6, 5, 6, 5);
            开始安装.Name = "开始安装";
            开始安装.Size = new Size(150, 42);
            开始安装.TabIndex = 13;
            开始安装.Text = "开始安装";
            开始安装.UseVisualStyleBackColor = true;
            开始安装.Click += 开始安装_Click;
            // 
            // 安装进度
            // 
            安装进度.Dock = DockStyle.Bottom;
            安装进度.Location = new Point(0, 779);
            安装进度.Margin = new Padding(6, 5, 6, 5);
            安装进度.Name = "安装进度";
            安装进度.Size = new Size(1600, 42);
            安装进度.TabIndex = 14;
            // 
            // 加载器版本
            // 
            加载器版本.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right;
            加载器版本.DropDownStyle = ComboBoxStyle.DropDownList;
            加载器版本.FormattingEnabled = true;
            加载器版本.Location = new Point(924, 182);
            加载器版本.Margin = new Padding(6, 5, 6, 5);
            加载器版本.Name = "加载器版本";
            加载器版本.Size = new Size(320, 39);
            加载器版本.TabIndex = 15;
            // 
            // 堆肥桶
            // 
            堆肥桶.Image = Properties.Resources.堆肥桶_empty;
            堆肥桶.Location = new Point(24, 305);
            堆肥桶.Margin = new Padding(6, 5, 6, 5);
            堆肥桶.Name = "堆肥桶";
            堆肥桶.Size = new Size(300, 274);
            堆肥桶.TabIndex = 16;
            堆肥桶.TabStop = false;
            // 
            // timer1
            // 
            timer1.Interval = 600;
            timer1.Tick += timer1_Tick;
            // 
            // 子进度
            // 
            子进度.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right;
            子进度.Location = new Point(336, 536);
            子进度.Margin = new Padding(6, 5, 6, 5);
            子进度.MinimumSize = new Size(300, 42);
            子进度.Name = "子进度";
            子进度.Size = new Size(912, 42);
            子进度.TabIndex = 17;
            // 
            // 日志
            // 
            日志.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right;
            日志.Location = new Point(336, 305);
            日志.Margin = new Padding(6, 5, 6, 5);
            日志.MinimumSize = new Size(296, 217);
            日志.Name = "日志";
            日志.ReadOnly = true;
            日志.Size = new Size(908, 217);
            日志.TabIndex = 18;
            日志.Text = "";
            // 
            // Form1
            // 
            AutoScaleDimensions = new SizeF(14F, 31F);
            AutoScaleMode = AutoScaleMode.Font;
            ClientSize = new Size(1600, 821);
            Font = new System.Drawing.Font("Microsoft YaHei UI", 10F, System.Drawing.FontStyle.Regular, System.Drawing.GraphicsUnit.Point);
            Controls.Add(日志);
            Controls.Add(子进度);
            Controls.Add(堆肥桶);
            Controls.Add(加载器版本);
            Controls.Add(安装进度);
            Controls.Add(开始安装);
            Controls.Add(扫描文件夹);
            Controls.Add(ModLoaderPanel);
            Controls.Add(label3);
            Controls.Add(刷新GameVer);
            Controls.Add(GameVerPanel);
            Controls.Add(GameVers);
            Controls.Add(label2);
            Controls.Add(选择文件夹);
            Controls.Add(输出文件夹);
            Controls.Add(label1);
            Controls.Add(menuStrip1);
            Icon = (Icon)resources.GetObject("$this.Icon");
            MainMenuStrip = menuStrip1;
            Margin = new Padding(6, 5, 6, 5);
            Name = "Form1";
            Text = "QMCD";
            Load += Form1_Load;
            menuStrip1.ResumeLayout(false);
            menuStrip1.PerformLayout();
            GameVerPanel.ResumeLayout(false);
            GameVerPanel.PerformLayout();
            ModLoaderPanel.ResumeLayout(false);
            ModLoaderPanel.PerformLayout();
            ((System.ComponentModel.ISupportInitialize)堆肥桶).EndInit();
            ResumeLayout(false);
            PerformLayout();
        }

        #endregion

        private MenuStrip menuStrip1;
        private ToolStripMenuItem 文件ToolStripMenuItem;
        private Label label1;
        private ComboBox 输出文件夹;
        private Button 选择文件夹;
        private Label label2;
        private ComboBox GameVers;
        private RadioButton 正式版;
        private Panel GameVerPanel;
        private RadioButton 愚人节版;
        private RadioButton 预览版;
        private Button 刷新GameVer;
        private Label label3;
        private Panel ModLoaderPanel;
        private RadioButton Fabric;
        private RadioButton NeoForge;
        private RadioButton Forge;
        private RadioButton 无加载器;
        private RadioButton Optifine;
        private ToolStripMenuItem 退出ToolStripMenuItem;
        private Button 扫描文件夹;
        private Button 开始安装;
        private FolderBrowserDialog folderBrowserDialog1;
        private RadioButton 远古版;
        private ProgressBar 安装进度;
        private ToolStripMenuItem 选项ToolStripMenuItem;
        private ToolStripMenuItem 清除ToolStripMenuItem;
        private ToolStripMenuItem 历史记录ToolStripMenuItem;
        private ToolStripMenuItem 缓存ToolStripMenuItem;
        private ComboBox 加载器版本;
        private ToolStripMenuItem 安装ToolStripMenuItem;
        private ToolStripMenuItem java运行时ToolStripMenuItem;
        private ToolStripMenuItem 整合包ToolStripMenuItem;
        private ToolStripMenuItem 设置ToolStripMenuItem;
        private ToolStripMenuItem CurseForgeApiKeyToolStripMenuItem;
        private ToolStripMenuItem 下载设置ToolStripMenuItem;
        private PictureBox 堆肥桶;
        private System.Windows.Forms.Timer timer1;
        private ProgressBar 子进度;
        private RichTextBox 日志;
    }
}
