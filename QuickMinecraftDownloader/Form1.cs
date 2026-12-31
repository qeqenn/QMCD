using Optifine.Installer;
using QuickMinecraftDownloader.Models;
using QuickMinecraftDownloader.Services;
using System.Diagnostics;
using System.Security.Cryptography;
using System.Text.Json;
using System.Xml.Linq;
//using static System.Net.WebRequestMethods;
using static System.Windows.Forms.VisualStyles.VisualStyleElement;
using static System.Windows.Forms.VisualStyles.VisualStyleElement.Window;


namespace QuickMinecraftDownloader
{
    public partial class Form1 : Form
    {
        private JsonRepository<MemoryItem> _db;
        private List<VersionEntry> _cachedVersions = new();
        private bool _installationInProgress;
        private DownloadSettings _downloadSettings = DownloadSettingsStore.Load();

        private void SetInstallationState(bool installing)
        {
            _installationInProgress = installing;
            下载设置ToolStripMenuItem.Enabled = !installing;
            打开方式管理ToolStripMenuItem.Enabled = !installing;
            右键菜单管理ToolStripMenuItem.Enabled = !installing;
            开始安装.Enabled = 整合包ToolStripMenuItem.Enabled = !installing;
            输出文件夹.Enabled = 选择文件夹.Enabled = 扫描文件夹.Enabled = !installing;
            GameVers.Enabled = GameVerPanel.Enabled = 刷新GameVer.Enabled = !installing;
            ModLoaderPanel.Enabled = !installing;
            UpdateLoaderVersionState();
            Cursor = installing ? Cursors.WaitCursor : Cursors.Default;
        }

        public Form1() : this(null, null)
        {
        }

        internal Form1(InstallationRequest? installation, string? openedModpackPath = null)
        {
            InitializeComponent();
            string dbPath = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
                "QuickMinecraftDownloader", "memories.json");
            _db = new JsonRepository<MemoryItem>(dbPath, x => x.Id);
            if (installation?.Downloads is { } downloads)
                _downloadSettings = downloads.Normalize();
            if (installation is not null)
                Shown += async (_, _) => await ResumeInstallationAsync(installation);
            else if (openedModpackPath is not null)
                Shown += async (_, _) => await HandleOpenedModpackAsync(openedModpackPath);
        }

        private bool RestartForInstallationIfNeeded(InstallationRequest installation)
        {
            if (InstallationElevation.IsAdministrator()) return false;
            try
            {
                AppendLogMessage("正在请求管理员权限，请在 Windows 提示中确认...");
                if (InstallationElevation.TryRestartAsAdministrator(installation))
                    Close();
                else
                    AppendLogMessage("已取消管理员授权，尚未开始安装。可以再次点击安装重试。");
            }
            catch (Exception ex)
            {
                AppendLogMessage("请求管理员权限失败：" + ex.Message);
                MessageBox.Show(this, "请求管理员权限失败：" + ex.Message,
                    "无法开始安装", MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
            return true;
        }

        private async Task ResumeInstallationAsync(InstallationRequest installation)
        {
            // 恢复进程只执行一次；未成功提权时不反复弹出 UAC。
            if (!InstallationElevation.IsAdministrator())
            {
                RestartForInstallationIfNeeded(installation);
                return;
            }
            var folders = 输出文件夹.Items.Cast<string>().ToList();
            if (!folders.Contains(installation.OutputFolder, StringComparer.OrdinalIgnoreCase))
                folders.Add(installation.OutputFolder);
            输出文件夹.DataSource = folders;
            输出文件夹.SelectedItem = folders.First(path =>
                string.Equals(path, installation.OutputFolder, StringComparison.OrdinalIgnoreCase));
            if (installation.ModpackPath is not null)
            {
                await InstallModpackAsync(installation.ModpackPath, installation.OutputFolder);
            }
            else
            {
                await InstallGameAsync(installation);
            }
        }

        private async Task HandleOpenedModpackAsync(string modpackPath)
        {
            if (!File.Exists(modpackPath))
            {
                MessageBox.Show(this, "找不到要打开的整合包文件。",
                    "无法打开整合包", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }

            string? selectedFolder = GetMostRecentInstallDirectory();
            if (selectedFolder is null)
            {
                MessageBox.Show(this,
                    "尚未找到最近使用的安装目录。请选择整合包要安装到的游戏目录。",
                    "选择安装目录", MessageBoxButtons.OK, MessageBoxIcon.Information);
                using var dialog = new FolderBrowserDialog
                {
                    Description = "选择整合包安装目录",
                    RootFolder = Environment.SpecialFolder.MyComputer,
                    ShowNewFolderButton = true
                };
                if (dialog.ShowDialog(this) != DialogResult.OK) return;
                selectedFolder = dialog.SelectedPath;
            }

            输出文件夹.DataSource = null;
            输出文件夹.Items.Clear();
            输出文件夹.Items.Add(selectedFolder);
            输出文件夹.SelectedIndex = 0;

            var installation = new InstallationRequest(
                selectedFolder, ModpackPath: modpackPath, Downloads: _downloadSettings);
            if (RestartForInstallationIfNeeded(installation)) return;
            await InstallModpackAsync(modpackPath, selectedFolder);
        }

        private string? GetMostRecentInstallDirectory()
        {
            return _db.Query(item => item.Name == "LastFolder")
                .OrderByDescending(item => item.CreatedAt)
                .Select(item => item.Value)
                .FirstOrDefault(path => !string.IsNullOrWhiteSpace(path) && Directory.Exists(path));
        }

        private Image[] _frames = Array.Empty<Image>();
        // 当前显示第几帧
        private int _currentFrame = 0;

        private void Form1_Load(object sender, EventArgs e)
        {
            //查询上一次的文件夹
            var history = _db.Query(x => x.Name == "LastFolder")
                     .OrderByDescending(x => x.CreatedAt)
                     .ToList();

            // 去重：同一个路径只保留最近一条
            history = history
                .GroupBy(x => x.Value)
                .Select(g => g.First())
                .ToList();

            // 只把存在的文件夹放进下拉框
            var paths = history
                .Where(x => Directory.Exists(x.Value))
                .Select(x => x.Value)
                .ToList();

            输出文件夹.DataSource = null;          // 先解绑
            输出文件夹.DataSource = paths;

            // 默认选中最近的一条
            if (paths.Count > 0)
                输出文件夹.SelectedIndex = 0;

            // 刷新版本列表
            _ = RefreshGameVersionsAsync();

            ResetLoaderRadios();

            //Animate
            _frames =
    [
        Properties.Resources.堆肥桶_001,
        Properties.Resources.堆肥桶_002,
        Properties.Resources.堆肥桶_003,
        Properties.Resources.堆肥桶_004
        // 有几张写几张
    ];

            // 3. 初始状态先隐藏动画
            //堆肥桶.Visible = false;




        }

        private void 退出ToolStripMenuItem_Click(object sender, EventArgs e)
        {
            Application.Exit();
        }

        private void 选择文件夹_Click(object sender, EventArgs e)
        {
            FolderBrowserDialog dialog = new FolderBrowserDialog();

            // 2. 设置对话框属性
            dialog.Description = "选择输出文件夹"; // 提示文字
            dialog.RootFolder = Environment.SpecialFolder.MyComputer; // 设置起始根目录
            dialog.SelectedPath = @".minecraft"; // 设置默认选中的路径
            dialog.ShowNewFolderButton = true; // 是否显示"新建文件夹"按钮（默认为true）

            // 3. 显示对话框并判断用户操作
            if (dialog.ShowDialog() == DialogResult.OK)
            {
                // 4. 获取用户选择的文件夹路径
                string selectedPath = dialog.SelectedPath;

                // 扫描后下拉框会变成不可编辑的列表样式，且数据源绑定时直接设置 Text 不会生效；
                // 这里把选中的目录加入列表并选中，同时保留已有的历史/扫描结果。
                var existing = 输出文件夹.DataSource is System.Collections.IEnumerable bound
                    ? bound.Cast<object>()
                    : 输出文件夹.Items.Cast<object>();
                var paths = existing
                    .OfType<string>()
                    .Where(path => !string.IsNullOrWhiteSpace(path) &&
                        !path.StartsWith("扫描中：", StringComparison.Ordinal))
                    .Distinct(StringComparer.OrdinalIgnoreCase)
                    .ToList();
                if (!paths.Contains(selectedPath, StringComparer.OrdinalIgnoreCase))
                    paths.Insert(0, selectedPath);
                string chosen = paths.First(path => string.Equals(path, selectedPath, StringComparison.OrdinalIgnoreCase));

                输出文件夹.DataSource = null;
                输出文件夹.Items.Clear();
                foreach (string path in paths)
                    输出文件夹.Items.Add(path);
                输出文件夹.SelectedItem = chosen;
            }

        }

        private async void 扫描文件夹_Click(object sender, EventArgs e)
        {
            //扫描.minecraft

            string keyword = ".minecraft";

            var drives = DriveScanner.GetAllDrives();
            if (drives.Count == 0)
            {
                MessageBox.Show("没有可扫描的磁盘。", "警告", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }

            扫描文件夹.Enabled = 开始安装.Enabled = false;
            Cursor = Cursors.WaitCursor;

            // 用 Items 模式：全程不设 DataSource
            输出文件夹.DataSource = null;
            输出文件夹.Items.Clear();
            输出文件夹.Items.Add($"扫描中：{string.Join(", ", drives)}");
            输出文件夹.SelectedIndex = 0;

            try
            {
                // 每个盘一个后台任务，并行跑
                var tasks = drives.Select(drive => Task.Run(() =>
                {
                    var found = FolderScanner.Scan(drive, keyword, maxDepth: 6, maxResults: 200);
                    // 兼容 XFMCL 等启动器：游戏根目录名可能是 minecraft（不含点号），只保留已有游戏文件的目录
                    found.AddRange(FolderScanner.Scan(drive, "minecraft", exactMatch: true, maxDepth: 6, maxResults: 200)
                        .Where(path => GameDirectoryLayout.HasGameFiles(path)));
                    return found;
                }))
                    .ToArray();

                var resultsPerDrive = await Task.WhenAll(tasks);

                // 合并 → 去重 → 排序
                var allPaths = resultsPerDrive
                    .SelectMany(x => x)
                    .Distinct(StringComparer.OrdinalIgnoreCase)
                    .OrderBy(p => p, StringComparer.OrdinalIgnoreCase)
                    .ToList();

                // 刷新 ComboBox
                输出文件夹.Items.Clear();
                if (allPaths.Count == 0)
                {
                    MessageBox.Show("没有找到MC游戏文件夹。", "提示", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                }
                else
                {
                    foreach (var p in allPaths)
                        输出文件夹.Items.Add(p);

                    输出文件夹.SelectedIndex = 0;
                }
            }
            catch (Exception ex)
            {
                MessageBox.Show("扫描出错：" + ex.Message, "错误", MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
            finally
            {
                输出文件夹.DropDownStyle = ComboBoxStyle.DropDownList;
                扫描文件夹.Enabled = 开始安装.Enabled = !_installationInProgress;
                Cursor = Cursors.Default;
            }
        }

        private async void 刷新GameVer_Click(object sender, EventArgs e)
        {
            await RefreshGameVersionsAsync();
        }

        private async Task RefreshGameVersionsAsync()
        {
            刷新GameVer.Enabled = 开始安装.Enabled = false;
            Cursor = Cursors.WaitCursor;

            GameVers.DataSource = null;
            GameVers.Items.Clear();
            //GameVers.Items.Add("正在获取版本列表...");

            try
            {
                var manifest = await VersionManifestService.GetAsync();
                _cachedVersions = manifest.Versions;
                ApplyVersionFilter();
            }
            catch (HttpRequestException ex)
            {
                MessageBox.Show($"网络请求失败：{ex.Message}", "错误", MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
            catch (JsonException ex)
            {
                MessageBox.Show($"JSON 解析失败：{ex.Message}", "错误", MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
            catch (Exception ex)
            {
                MessageBox.Show($"刷新出错：{ex.Message}", "错误", MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
            finally
            {
                GameVers.DropDownStyle = ComboBoxStyle.DropDownList;
                刷新GameVer.Enabled = 开始安装.Enabled = !_installationInProgress;
                Cursor = Cursors.Default;
            }
        }
        private void ApplyVersionFilter()
        {
            if (_cachedVersions == null) return;

            IEnumerable<VersionEntry> filtered;

            if (正式版.Checked)
            {
                filtered = _cachedVersions.Where(v => v.Type == "release");
            }
            else if (预览版.Checked)
            {
                filtered = _cachedVersions.Where(v => v.Type == "snapshot" && !IsAprilFools(v));
            }
            else if (愚人节版.Checked)
            {
                filtered = _cachedVersions.Where(v => IsAprilFools(v));
            }
            else if (远古版.Checked)
            {
                filtered = _cachedVersions.Where(v => v.Type == "old_alpha" || v.Type == "old_beta");
            }
            else
            {
                filtered = _cachedVersions.Where(v => v.Type == "release");
            }

            var ids = filtered.Select(v => v.Id).ToList();

            GameVers.DataSource = null;
            GameVers.Items.Clear();

            if (ids.Count == 0)
            {
                GameVers.Items.Add("未找到匹配版本");
                return;
            }

            foreach (var id in ids)
                GameVers.Items.Add(id);

            GameVers.SelectedIndex = 0;
        }
        private static bool IsAprilFools(VersionEntry v)
        {
            if (string.IsNullOrEmpty(v.ReleaseTime)) return false;
            if (!DateTimeOffset.TryParse(v.ReleaseTime, out var dto)) return false;

            var utc = dto.UtcDateTime;
            return utc.Month == 4 && utc.Day == 1;
        }

        private void 正式版_CheckedChanged(object sender, EventArgs e)
        {
            if (sender is not RadioButton { Checked: true }) return;
            ApplyVersionFilter();
        }

        private void 预览版_CheckedChanged(object sender, EventArgs e)
        {
            if (sender is not RadioButton { Checked: true }) return;
            ApplyVersionFilter();
        }

        private void 愚人节版_CheckedChanged(object sender, EventArgs e)
        {
            if (sender is not RadioButton { Checked: true }) return;
            ApplyVersionFilter();
        }

        private void 远古版_CheckedChanged(object sender, EventArgs e)
        {
            if (sender is not RadioButton { Checked: true }) return;
            ApplyVersionFilter();
        }

        private void StartAnimate()
        {

        }

        private async void 开始安装_Click(object sender, EventArgs e)
        {
            if (_installationInProgress) return;
            // ---- 校验（不变）----
            if (GameVers.SelectedItem is not string versionId ||
                string.IsNullOrWhiteSpace(versionId) || versionId == "未找到匹配版本")
            {
                MessageBox.Show("请先选择游戏版本。", "提示", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }

            string? selectedFolder = 输出文件夹.Text?.Trim();
            if (string.IsNullOrEmpty(selectedFolder))
            {
                MessageBox.Show("请先选择输出文件夹。", "提示", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }

            var entry = _cachedVersions?.FirstOrDefault(v => v.Id == versionId);
            if (entry == null)
            {
                MessageBox.Show("未找到版本信息，请先点击「刷新游戏版本」。", "提示", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }

            bool useLoader = !无加载器.Checked;
            string loaderName = "";
            string? loaderVersion = null;
            if (useLoader)
            {
                if (加载器版本.SelectedItem is not string selectedLoaderVersion ||
                    string.IsNullOrWhiteSpace(selectedLoaderVersion) || selectedLoaderVersion == "无可用版本")
                {
                    MessageBox.Show("请先选择加载器版本。", "提示", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                    return;
                }

                loaderName = GetSelectedLoaderName() ?? "";
                if (loaderName.Length == 0)
                {
                    MessageBox.Show("请先选择加载器。", "提示", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                    return;
                }

                loaderVersion = selectedLoaderVersion;
            }

            var installation = new InstallationRequest(selectedFolder, MinecraftVersion: versionId,
                LoaderName: loaderName,
                LoaderVersion: loaderVersion ?? "", Downloads: _downloadSettings);
            if (RestartForInstallationIfNeeded(installation)) return;
            await InstallGameAsync(installation);
        }

        private async Task InstallGameAsync(InstallationRequest installation)
        {
            string selectedFolder = installation.OutputFolder;
            string versionId = installation.MinecraftVersion!;
            string selectedLoaderName = installation.LoaderName;
            string loaderVersion = installation.LoaderVersion;
            bool useLoader = selectedLoaderName.Length > 0;
            // 安装期间固定输入，避免异步安装被另一个操作切换目录或版本。
            SetInstallationState(true);
            安装进度.Style = ProgressBarStyle.Blocks;
            安装进度.Value = 0;
            子进度.Visible = false;
            日志.Clear();
            ReplaceLogProgress($"正在准备安装 Minecraft {versionId}...");

            //Animate
            _currentFrame = 0;            // 重置到第一张
                                          // 堆肥桶.Image = _frames[0]; // 立刻显示第一张（避免等 200ms 才有画面）
            timer1.Start();

            try
            {
                var entry = _cachedVersions?.FirstOrDefault(v => v.Id == versionId)
                    ?? (await VersionManifestService.GetAsync()).Versions.FirstOrDefault(v => v.Id == versionId)
                    ?? throw new InvalidOperationException($"无法从 Minecraft 官方版本清单中找到 {versionId}。");
                string mcDir = GameDirectoryLayout.Resolve(selectedFolder);

                // ---- 阶段 1：原版下载，0~70% ----
                await InstallVersionAsync(entry, mcDir, (percent, msg) =>
                {
                    PostToUi(() =>
                    {
                        int v = (int)(Math.Max(0, Math.Min(100, percent)) * 0.7);
                        安装进度.Value = v;
                    });
                }, progress => UpdateDownloadProgress(progress, showSubProgress: false));

                // ---- 阶段 2：加载器安装，70~100% ----
                if (useLoader)
                {
                    string loaderName = selectedLoaderName;

                    // 加载器 installer 下载映射到 70~90
                    const int basePercent = 70;
                    const int downloadRange = 20;   // 70 -> 90

                    await InstallLoaderAsync(loaderName, versionId, loaderVersion, mcDir,
                        (style, percent, msg) =>
                        {
                            this.Invoke(new Action(() =>
                            {
                                安装进度.Style = style;
                                if (style == ProgressBarStyle.Blocks)
                                {
                                    int v = basePercent + (int)(Math.Max(0, Math.Min(100, percent)) * downloadRange / 100.0);
                                    安装进度.Value = Math.Max(0, Math.Min(100, v));
                                }
                                // 如果有状态 Label，可在此更新 msg
                            }));
                        });
                }

                // ---- 完成 ----
                安装进度.Style = ProgressBarStyle.Blocks;
                安装进度.Value = 100;

                string suffix = useLoader ? $" + {selectedLoaderName} {loaderVersion}" : "";
                MessageBox.Show($"版本 {versionId}{suffix} 安装完成！\n位置：{mcDir}", "完成");
            }
            catch (Exception ex)
            {
                MessageBox.Show("安装失败：" + ex.Message, "错误");
                // 👇 添加这两行，让进度条归零并恢复块状样式
                安装进度.Style = ProgressBarStyle.Blocks;
                安装进度.Value = 0;
                子进度.Visible = false;
            }
            finally
            {
                SetInstallationState(false);
                timer1.Stop();
                堆肥桶.Image = Properties.Resources.堆肥桶_full;
                子进度.Visible = false;

                SaveLastFolder();
            }
        }

        /// <summary>
        /// 把当前输出文件夹保存到记忆库：
        /// 已存在则更新时间（让它排到最前），不存在则新增。
        /// </summary>
        private void SaveLastFolder()
        {
            string? folderPath = 输出文件夹.Text?.Trim();
            if (string.IsNullOrEmpty(folderPath)) return;

            var existing = _db.Query(x => x.Name == "LastFolder" && x.Value == folderPath)
                              .FirstOrDefault();

            if (existing != null)
            {
                // 已存在：只更新时间，让它排到最前
                existing.CreatedAt = DateTime.Now;
                _db.Save(existing);
            }
            else
            {
                _db.Add(new MemoryItem
                {
                    Name = "LastFolder",
                    Value = folderPath
                });
            }
        }
        private string? GetSelectedLoaderName()
        {
            if (Forge.Checked) return "Forge";
            if (NeoForge.Checked) return "NeoForge";
            if (Fabric.Checked) return "Fabric";
            if (Optifine.Checked) return "Optifine";
            return null;
        }


        //安装逻辑
        private static readonly HttpClient _http = new HttpClient
        {
            Timeout = TimeSpan.FromMinutes(10)
        };


        private async Task DownloadFileWithFallbackAsync(
    string[] urls, string savePath, Action<int>? progress = null)
        {
            Exception? lastEx = null;

            foreach (var url in urls)
            {
                try
                {
                    System.Diagnostics.Debug.WriteLine($"[Download] 尝试：{url}");
                    await DownloadFileAsync(url, savePath, progress);
                    System.Diagnostics.Debug.WriteLine($"[Download] 成功：{url}");
                    return; // 下载成功就退出
                }
                catch (Exception ex) when (ex is not OperationCanceledException)
                {
                    lastEx = ex;
                    System.Diagnostics.Debug.WriteLine($"[Download] 失败：{url} | {ex.Message}");
                    // 下载器只替换校验成功的文件，失败的临时文件会自动清理。
                }
            }

            throw new Exception($"所有下载源均失败，最后一次错误：{lastEx?.Message}");
        }

        /// <summary>
        /// 下载指定版本到 .minecraft 目录。
        /// </summary>
        /// <param name="entry">版本清单里的条目（含 version json 的 URL）</param>
        /// <param name="mcDir">规范化后的 .minecraft 路径</param>
        /// <param name="report">进度回调（在后台线程调用）</param>
        /// <param name="report">进度回调 (百分比, 文字)，在后台线程调用</param>
        private async Task InstallVersionAsync(
            VersionEntry entry,
            string mcDir,
            Action<int, string> report,
            Action<DownloadProgressInfo>? reportDownloadProgress = null)
        {
            string versionDir = Path.Combine(mcDir, "versions", entry.Id);
            Directory.CreateDirectory(versionDir);

            // ---- 阶段 1：version json（占 0~10%）----
            report(0, $"下载 {entry.Id}.json ...");
            string jsonPath = Path.Combine(versionDir, entry.Id + ".json");
            string versionJson = await _http.GetStringAsync(entry.Url);
            File.WriteAllText(jsonPath, versionJson);
            report(10, $"{entry.Id}.json 下载完成");

            // ---- 解析 client jar 地址 ----
            string clientUrl;
            string? clientHash;
            long? clientSize;
            using (var doc = JsonDocument.Parse(versionJson))
            {
                if (!doc.RootElement.TryGetProperty("downloads", out var downloads) ||
                    !downloads.TryGetProperty("client", out var client) ||
                    !client.TryGetProperty("url", out var urlEl))
                {
                    throw new InvalidOperationException("版本 JSON 中缺少 client 下载地址。");
                }
                clientUrl = urlEl.GetString() ??
                    throw new InvalidOperationException("版本 JSON 中的 client 下载地址为空。");
                if (string.IsNullOrWhiteSpace(clientUrl))
                    throw new InvalidOperationException("版本 JSON 中的 client 下载地址为空。");
                clientHash = client.TryGetProperty("sha1", out var sha1) ? sha1.GetString() : null;
                clientSize = client.TryGetProperty("size", out var size) ? size.GetInt64() : null;
            }

            // ---- 阶段 2：client jar（占 10~100%）----
            report(10, $"下载 {entry.Id}.jar ...");
            string jarPath = Path.Combine(versionDir, entry.Id + ".jar");
            var downloadTimer = Stopwatch.StartNew();
            long lastReportedBytes = 0;
            long lastReportedMilliseconds = 0;
            int highestPercent = 10;

            bool verified = await ModInstaller.DownloadAndVerifyAsync(clientUrl, jarPath, clientHash,
                (readTotal, total) =>
                {
                    long now = downloadTimer.ElapsedMilliseconds;
                    if (readTotal < lastReportedBytes)
                    {
                        lastReportedBytes = readTotal;
                        lastReportedMilliseconds = now;
                    }
                    if (now - lastReportedMilliseconds < 250 && readTotal != total) return;
                    long delta = readTotal - lastReportedBytes;
                    double speed = now > lastReportedMilliseconds
                        ? delta * 1000d / (now - lastReportedMilliseconds) : 0;
                    if (total is > 0)
                    {
                        highestPercent = Math.Max(highestPercent, 10 + (int)(readTotal * 90d / total.Value));
                        report(highestPercent, $"{entry.Id}.jar 下载中");
                    }
                    reportDownloadProgress?.Invoke(new DownloadProgressInfo(entry.Id + ".jar",
                        readTotal, total, speed, 0, 1));
                    lastReportedBytes = readTotal;
                    lastReportedMilliseconds = now;
                }, expectedSize: clientSize, httpClient: _http, downloadSettings: _downloadSettings);
            if (!verified) throw new InvalidDataException("Minecraft 本体文件的大小或 SHA-1 校验失败，请重试。");

            long downloadedJarSize = new FileInfo(jarPath).Length;
            reportDownloadProgress?.Invoke(new DownloadProgressInfo(
                entry.Id + ".jar",
                downloadedJarSize,
                downloadedJarSize,
                0,
                1,
                1,
                IsComplete: true));
            report(100, $"{entry.Id} 下载完成");
        }

        private void PostToUi(Action update)
        {
            if (IsDisposed || !IsHandleCreated)
                return;

            if (InvokeRequired)
                BeginInvoke(update);
            else
                update();
        }

        private void ReplaceLogProgress(string message)
        {
            PostToUi(() =>
            {
                int lineStart = 日志.Text.LastIndexOf('\n') + 1;
                日志.Select(lineStart, 日志.TextLength - lineStart);
                日志.SelectedText = message;
                日志.SelectionStart = 日志.TextLength;
                日志.ScrollToCaret();
            });
        }

        private void AppendLogMessage(string message)
        {
            PostToUi(() =>
            {
                if (日志.TextLength > 0 && 日志.Text[日志.TextLength - 1] != '\n')
                    日志.AppendText(Environment.NewLine);
                日志.AppendText(message + Environment.NewLine);
                日志.SelectionStart = 日志.TextLength;
                日志.ScrollToCaret();
            });
        }

        private void UpdateDownloadProgress(DownloadProgressInfo progress, bool showSubProgress)
        {
            PostToUi(() =>
            {
                if (showSubProgress)
                    子进度.Visible = true;
                else
                    子进度.Visible = false;

                int percent = progress.IsComplete
                    ? 100
                    : progress.TotalBytes is > 0
                    ? (int)Math.Min(100, progress.BytesRead * 100d / progress.TotalBytes.Value)
                    : 0;

                if (showSubProgress)
                {
                    if (progress.TotalBytes is > 0)
                    {
                        子进度.Style = ProgressBarStyle.Blocks;
                        子进度.Value = Math.Clamp(percent, 0, 100);
                    }
                    else
                    {
                        子进度.Style = ProgressBarStyle.Marquee;
                    }
                }

                string fileName = progress.IsAggregate ? progress.FileName : Path.GetFileNameWithoutExtension(progress.FileName);
                string progressText = progress.IsAggregate
                    ? $"已完成 {progress.CompletedFiles}/{progress.TotalFiles}，正在并行下载 {progress.ActiveFiles} 个文件 "
                    : progress.TotalFiles > 0
                    ? $"({Math.Min(progress.CompletedFiles + (progress.IsComplete ? 0 : 1), progress.TotalFiles)}/{progress.TotalFiles}) {fileName} "
                    : $"{fileName} ";
                progressText += progress.IsComplete || progress.TotalBytes is > 0 ? $"{percent}%" : "?%";
                progressText += $" {FormatMegabytes(progress.BytesRead)}/";
                progressText += progress.TotalBytes is >= 0
                    ? $"{FormatMegabytes(progress.TotalBytes.Value)}MB"
                    : "?MB";
                progressText += $" {progress.BytesPerSecond * 8 / 1024 / 1024:0.#}Mbps";

                if (progress.IsComplete)
                {
                    if (showSubProgress)
                    {
                        子进度.Style = ProgressBarStyle.Blocks;
                        子进度.Value = 100;
                    }
                    AppendLogMessage(progressText);
                }
                else
                {
                    ReplaceLogProgress(progressText);
                }
            });
        }

        private static string FormatMegabytes(long bytes) =>
            (bytes / (1024d * 1024d)).ToString("0.#");



        private async Task InstallLoaderAsync(
    string loaderName, string mcVersion, string loaderVersion,
    string mcDir, Action<ProgressBarStyle, int, string> updateUi)
        {
            if (loaderName is "Forge" or "NeoForge")
            {
                // Forge 系安装器要求启动器目录已初始化；不覆盖已有配置。
                var profiles = await ModpackInstance.ReadLauncherProfilesAsync(mcDir);
                string profilesPath = ModpackInstance.GetLauncherProfilesPath(mcDir);
                if (!File.Exists(profilesPath))
                    await ModpackInstance.WriteJsonAsync(mcDir, profilesPath, profiles);
            }
            switch (loaderName)
            {
                case "Forge":
                    await InstallForgeAsync(mcVersion, loaderVersion, mcDir, updateUi);
                    break;
                case "NeoForge":
                    await InstallNeoForgeAsync(mcVersion, loaderVersion, mcDir, updateUi);
                    break;
                case "Fabric":
                case "Quilt":
                    updateUi(ProgressBarStyle.Marquee, 0, $"正在安装 {loaderName} {loaderVersion}...");
                    await InstalledVersionService.InstallLightweightLoaderAsync(mcDir, mcVersion, loaderName, loaderVersion);
                    updateUi(ProgressBarStyle.Blocks, 100, $"{loaderName} {loaderVersion} 安装完成");
                    break;
                case "Optifine":
                    await InstallOptifineAsync(mcVersion, loaderVersion, mcDir, updateUi);
                    break;
                default:
                    throw new ArgumentException($"未知加载器：{loaderName}");
            }
            if (loaderName != "Optifine")
                await InstalledVersionService.FindAsync(mcDir, mcVersion, loaderName, loaderVersion);
        }

        private async Task InstallForgeAsync(
    string mcVersion, string forgeVersion, string mcDir,
    Action<ProgressBarStyle, int, string> updateUi)
        {
            string fullVersion = InstalledVersionService.GetForgeArtifactVersion(mcVersion, forgeVersion);

            string installerName = $"forge-{fullVersion}-installer.jar";

            // 👇 提供多个下载源：BMCLAPI 镜像优先，官方源兜底
            var downloadUrls = new[]
            {
        // 1. BMCLAPI 镜像（国内极速）
        $"https://bmclapi2.bangbang93.com/maven/net/minecraftforge/forge/{fullVersion}/{installerName}",
        // 2. ForgeCDN（你之前验证过能通的官方 CDN）
        $"https://maven.minecraftforge.net/net/minecraftforge/forge/{fullVersion}/{installerName}",
        // 3. 官方 Maven 源
        $"https://files.minecraftforge.net/maven/net/minecraftforge/forge/{fullVersion}/{installerName}"
    };

            updateUi(ProgressBarStyle.Blocks, 0, $"准备下载 Forge {fullVersion} 安装包...");

            string installerPath = Path.Combine(Path.GetTempPath(), $"qmcd-{Guid.NewGuid():N}-{installerName}");

            // 使用多源回退下载
            await DownloadFileWithFallbackAsync(downloadUrls, installerPath, percent =>
            {
                updateUi(ProgressBarStyle.Blocks, percent, $"下载 Forge installer {percent}%");
            });

            updateUi(ProgressBarStyle.Marquee, 0, "正在运行 Forge 安装器...");

            // 注意：新版 Forge 如果依然报错，可以尝试把 "--installClient" 改成 "--install-client"
            await RunJavaInstallerAsync(installerPath, $"--installClient \"{mcDir}\"");

            File.Delete(installerPath);
            updateUi(ProgressBarStyle.Blocks, 100, "Forge 安装完成");
        }

        private async Task InstallNeoForgeAsync(
    string mcVersion, string neoVersion, string mcDir,
    Action<ProgressBarStyle, int, string> updateUi)
        {
            updateUi(ProgressBarStyle.Blocks, 0, "准备 NeoForge 安装包...");

            // NeoForge 1.20.1 仍使用 forge artifact，后续版本才使用 neoforge。
            string artifact = mcVersion == "1.20.1" ? "forge" : "neoforge";
            string artifactVersion = mcVersion == "1.20.1"
                ? InstalledVersionService.GetForgeArtifactVersion(mcVersion, neoVersion) : neoVersion;
            string installerName = $"{artifact}-{artifactVersion}-installer.jar";
            string installerUrl = $"https://maven.neoforged.net/releases/net/neoforged/{artifact}/" +
                                  $"{artifactVersion}/{installerName}";
            string installerPath = Path.Combine(Path.GetTempPath(), $"qmcd-{Guid.NewGuid():N}-{installerName}");

            int lastPercent = -1;
            await DownloadFileAsync(installerUrl, installerPath, percent =>
            {
                if (percent == lastPercent) return;
                lastPercent = percent;
                updateUi(ProgressBarStyle.Blocks, percent, $"下载 NeoForge installer {percent}%");
            });

            updateUi(ProgressBarStyle.Marquee, 0, "正在运行 NeoForge 安装器...");
            await RunJavaInstallerAsync(installerPath, $"--installClient \"{mcDir}\"");

            File.Delete(installerPath);
            updateUi(ProgressBarStyle.Blocks, 100, "NeoForge 安装完成");
        }




        private async Task InstallOptifineAsync(
            string mcVersion, string optifineVersion, string mcDir,
            Action<ProgressBarStyle, int, string> updateUi)
        {
            updateUi(ProgressBarStyle.Marquee, 0, "正在安装 OptiFine，这可能需要几分钟...");

            try
            {
                // 💡 新增：提前清理可能存在的旧文件
                // 假设库下载的文件名格式就是 optifineVersion + ".jar" (或者它内部自己拼的)
                // 我们可以尝试清理整个 Temp 目录下以此命名的文件
                string[] possibleTempFiles = Directory.GetFiles(Path.GetTempPath(), "*OptiFine*.jar");
                foreach (var file in possibleTempFiles)
                {
                    try
                    {
                        // 使用 FileShare.None 尝试独占打开，如果失败说明被占用
                        using (var fs = new FileStream(file, FileMode.Open, FileAccess.ReadWrite, FileShare.None))
                        {
                            fs.Close();
                        }
                        File.Delete(file);
                        System.Diagnostics.Debug.WriteLine($"[Optifine] 成功清理旧临时文件: {file}");
                    }
                    catch (IOException)
                    {
                        // 如果文件被占用（比如杀毒软件），暂时忽略，留给库自己处理（或者弹窗提示）
                        System.Diagnostics.Debug.WriteLine($"[Optifine] 文件被占用，无法清理: {file}");
                    }
                    catch { /* 忽略其他清理错误 */ }
                }

                var installer = new OptifineInstaller(new HttpClient());
                var allVersions = await installer.GetOptifineVersionsAsync();

                var selected = LoaderVersionChecker.SelectOptifineVersion(allVersions, mcVersion, optifineVersion);

                System.Diagnostics.Debug.WriteLine($"[Optifine] 准备安装: {selected.Version}");

                // 调用库的安装方法
                await installer.InstallOptifineAsync(mcDir, selected);

                updateUi(ProgressBarStyle.Blocks, 100, "OptiFine 安装完成");
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"[Optifine] 安装失败: {ex}");
                throw new Exception($"OptiFine 安装失败: {ex.Message}");
            }
        }

        private async Task RunJavaInstallerAsync(string jarPath, string arguments)
        {
            string? javaExe = FindJavaExe();
            if (javaExe == null)
                throw new InvalidOperationException("未找到可用的 Java，请先安装 Java 运行环境。");

            var psi = new ProcessStartInfo
            {
                FileName = javaExe,
                Arguments = $"-jar \"{jarPath}\" {arguments}",
                WorkingDirectory = Path.GetDirectoryName(jarPath)!,
                UseShellExecute = false,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                CreateNoWindow = true
            };

            using var process = Process.Start(psi);
            if (process == null)
                throw new Exception("无法启动 Java 安装器进程。");

            // 同时开始读取，避免缓冲区满导致死锁
            var stdoutTask = process.StandardOutput.ReadToEndAsync();
            var stderrTask = process.StandardError.ReadToEndAsync();

            // 兼容 .NET Framework / .NET 5+
#if NET5_0_OR_GREATER
            await process.WaitForExitAsync();
#else
    await Task.Run(() => process.WaitForExit());
#endif

            string stdout = await stdoutTask;
            string stderr = await stderrTask;

            if (process.ExitCode != 0)
                throw new Exception($"安装器退出码 {process.ExitCode}：{stderr}\n{stdout}");
        }

        private string? FindJavaExe()
        {
            // 简单探测：JAVA_HOME → PATH
            string? javaHome = Environment.GetEnvironmentVariable("JAVA_HOME");
            if (!string.IsNullOrEmpty(javaHome))
            {
                string path = Path.Combine(javaHome, "bin", "java.exe");
                if (File.Exists(path)) return path;
            }

            string? pathEnv = Environment.GetEnvironmentVariable("PATH");
            if (!string.IsNullOrEmpty(pathEnv))
            {
                foreach (var dir in pathEnv.Split(Path.PathSeparator))
                {
                    string candidate = Path.Combine(dir, "java.exe");
                    if (File.Exists(candidate)) return candidate;
                }
            }

            return null;
        }

        private async Task DownloadFileAsync(string url, string savePath, Action<int>? progress = null)
        {
            int highestPercent = -1;
            bool verified = await ModInstaller.DownloadAndVerifyAsync(url, savePath,
                progress: (bytes, total) =>
                {
                    if (total is > 0)
                    {
                        int percent = (int)Math.Min(100, bytes * 100d / total.Value);
                        if (percent <= highestPercent) return;
                        highestPercent = percent;
                        progress?.Invoke(percent);
                    }
                }, httpClient: _http, downloadSettings: _downloadSettings);
            if (!verified) throw new InvalidDataException("下载文件大小校验失败。");
            progress?.Invoke(100);
        }

        private void 历史记录ToolStripMenuItem_Click(object sender, EventArgs e)
        {
            if (MessageBox.Show("确定清除所有历史记录？", "确认",
        MessageBoxButtons.YesNo, MessageBoxIcon.Warning) != DialogResult.Yes)
                return;

            _db.Clear();   // 清空所有记录，文件保留，变成 []

            // 刷新所有相关控件
            输出文件夹.DataSource = null;
            输出文件夹.Items.Clear();
        }

        private void 缓存ToolStripMenuItem_Click(object sender, EventArgs e)
        {
            MessageBox.Show("暂无缓存", "提示", MessageBoxButtons.OK, MessageBoxIcon.Information);
        }

        private CancellationTokenSource _loaderCheckCts = new();
        private Dictionary<string, List<string>> _loaderVersionsCache = new();

        private async void GameVers_SelectedIndexChanged(object sender, EventArgs e)
        {
            _loaderCheckCts?.Cancel();
            _loaderCheckCts = new CancellationTokenSource();
            var token = _loaderCheckCts.Token;

            ResetLoaderRadios();
            加载器版本.DataSource = null;
            加载器版本.Items.Clear();

            if (GameVers.SelectedItem is not string mcVersion ||
                string.IsNullOrWhiteSpace(mcVersion) || mcVersion == "未找到匹配版本")
                return;

            安装进度.Visible = true;
            安装进度.Style = ProgressBarStyle.Marquee;
            安装进度.MarqueeAnimationSpeed = 30;
            Cursor = Cursors.WaitCursor;

            try
            {
                var all = await LoaderVersionChecker.GetAllAsync(mcVersion);
                if (token.IsCancellationRequested) return;

                _loaderVersionsCache = all;

                // 根据版本列表决定 RadioButton 启用/禁用
                Forge.Enabled = all["Forge"].Count > 0;
                NeoForge.Enabled = all["NeoForge"].Count > 0;
                Fabric.Enabled = all["Fabric"].Count > 0;
                Optifine.Enabled = all["Optifine"].Count > 0;

                // 默认选中“无加载器”
                Forge.Checked = false;
                Fabric.Checked = false;
                NeoForge.Checked = false;
                Optifine.Checked = false;
                无加载器.Checked = true;

                // 填充当前加载器的版本列表
                FillLoaderVersions();
            }
            catch (OperationCanceledException) { }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"加载器查询失败：{ex.Message}");
                无加载器.Checked = true;
            }
            finally
            {
                if (!token.IsCancellationRequested && !_installationInProgress)
                {
                    安装进度.Style = ProgressBarStyle.Blocks;
                    安装进度.Value = 0;
                    //安装进度.Visible = false;
                    Cursor = Cursors.Default;
                }
            }
        }

        /// <summary>根据当前选中的加载器 RadioButton，填充“加载器版本”下拉框</summary>
        private void FillLoaderVersions()
        {
            加载器版本.Enabled = false;
            加载器版本.DataSource = null;
            加载器版本.Items.Clear();

            string? key = 无加载器.Checked ? null :
                         Forge.Checked ? "Forge" :
                         NeoForge.Checked ? "NeoForge" :
                         Fabric.Checked ? "Fabric" :
                         Optifine.Checked ? "Optifine" : null;

            if (key == null || !_loaderVersionsCache.TryGetValue(key, out var versions) || versions.Count == 0)
            {
                加载器版本.Items.Add("无可用版本");
                加载器版本.DropDownStyle = ComboBoxStyle.DropDownList;
                return;
            }

            foreach (var v in versions)
                加载器版本.Items.Add(v);

            加载器版本.DropDownStyle = ComboBoxStyle.DropDownList;
            加载器版本.SelectedIndex = 0;   // 默认选最新
            UpdateLoaderVersionState();
        }

        private void UpdateLoaderVersionState()
        {
            string? key = 无加载器.Checked ? null : GetSelectedLoaderName();
            加载器版本.Enabled = !_installationInProgress && key is not null &&
                _loaderVersionsCache.TryGetValue(key, out var versions) && versions.Count > 0 &&
                加载器版本.Items.Cast<string>().Any(versions.Contains);
        }

        private void ResetLoaderRadios()
        {
            _loaderVersionsCache.Clear();
            Forge.Enabled = false;
            NeoForge.Enabled = false;
            Fabric.Enabled = false;
            Optifine.Enabled = false;

            Forge.Checked = false;
            NeoForge.Checked = false;
            Fabric.Checked = false;
            Optifine.Checked = false;

            无加载器.Checked = true;   // 默认选中无加载器
            无加载器.Enabled = true;
            FillLoaderVersions();
        }

        private void Forge_CheckedChanged(object sender, EventArgs e)
        {

            if (sender is not RadioButton { Checked: true }) return;   // 只处理“被选中”那次
            FillLoaderVersions();
        }

        private void Optifine_CheckedChanged(object sender, EventArgs e)
        {

            if (sender is not RadioButton { Checked: true }) return;   // 只处理“被选中”那次
            FillLoaderVersions();

        }

        private void Fabric_CheckedChanged(object sender, EventArgs e)
        {

            if (sender is not RadioButton { Checked: true }) return;   // 只处理“被选中”那次
            FillLoaderVersions();

        }

        private void NeoForge_CheckedChanged(object sender, EventArgs e)
        {

            if (sender is not RadioButton { Checked: true }) return;   // 只处理“被选中”那次
            FillLoaderVersions();

        }

        private void 无加载器_CheckedChanged(object sender, EventArgs e)
        {

            if (sender is not RadioButton { Checked: true }) return;   // 只处理“被选中”那次
            FillLoaderVersions();

        }

        private void timer1_Tick(object sender, EventArgs e)
        {
            if (_frames == null || _frames.Length == 0) return;

            // 2. 如果超出了图片数量，就回到第 0 帧（实现循环播放）
            if (_currentFrame >= _frames.Length)
            {
                _currentFrame = 0;
            }

            // 3. 把对应的图片给 PictureBox
            堆肥桶.Image = _frames[_currentFrame];
            // 1. 索引加 1

            _currentFrame += 1;
        }

        private void DownloadSettingsToolStripMenuItem_Click(object sender, EventArgs e)
        {
            if (_installationInProgress) return;
            using var dialog = new DownloadSettingsDialog(_downloadSettings);
            if (dialog.ShowDialog(this) != DialogResult.OK) return;
            try
            {
                DownloadSettingsStore.Save(dialog.Settings);
                _downloadSettings = dialog.Settings;
            }
            catch (Exception ex)
            {
                MessageBox.Show(this, "保存下载设置失败：" + ex.Message,
                    "设置失败", MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        }

        private void 打开方式管理ToolStripMenuItem_Click(object sender, EventArgs e)
        {
            if (_installationInProgress) return;
            try
            {
                FileAssociationStatus status = ModrinthFileAssociation.GetStatus();
                FileAssociationSettings settings = FileAssociationSettingsStore.Load();
                using var dialog = new FileAssociationDialog(
                    settings.AssociateModrinthPack ?? status.IsAssociated, status);
                if (dialog.ShowDialog(this) != DialogResult.OK) return;

                if (dialog.AssociateModrinthPack)
                    ModrinthFileAssociation.Associate(status.ExecutablePath);
                else
                    ModrinthFileAssociation.Dissociate();

                FileAssociationSettingsStore.Save(settings with
                {
                    AssociateModrinthPack = dialog.AssociateModrinthPack
                });
                MessageBox.Show(this, "文件关联设置已保存。",
                    "打开方式管理", MessageBoxButtons.OK, MessageBoxIcon.Information);
            }
            catch (Exception ex)
            {
                MessageBox.Show(this, "修改文件关联失败：\n" + ex.Message,
                    "打开方式管理", MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        }

        private void 右键菜单管理ToolStripMenuItem_Click(object sender, EventArgs e)
        {
            if (_installationInProgress) return;
            try
            {
                string executable = ModrinthFileAssociation.GetExecutablePath();
                FileAssociationSettings settings = FileAssociationSettingsStore.Load();
                using var dialog = new ContextMenuDialog(settings, executable,
                    ModpackContextMenu.IsRegistered(".mrpack", executable),
                    ModpackContextMenu.IsRegistered(".zip", executable));
                if (dialog.ShowDialog(this) != DialogResult.OK) return;

                ModpackContextMenu.SetEnabled(".mrpack", dialog.MrpackContextMenu, executable);
                ModpackContextMenu.SetEnabled(".zip", dialog.ZipContextMenu, executable);
                var configured = settings with
                {
                    MrpackContextMenu = dialog.MrpackContextMenu,
                    ZipContextMenu = dialog.ZipContextMenu
                };
                FileAssociationSettingsStore.Save(configured);
                MessageBox.Show(this, "右键菜单设置已保存。",
                    "右键菜单管理", MessageBoxButtons.OK, MessageBoxIcon.Information);
            }
            catch (Exception ex)
            {
                MessageBox.Show(this, "修改右键菜单失败：\n" + ex.Message,
                    "右键菜单管理", MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        }

        private void CurseForgeApiKeyToolStripMenuItem_Click(object sender, EventArgs e)
        {
            string currentKey;
            try
            {
                currentKey = CurseForgeApiKeyStore.Load();
            }
            catch (Exception ex)
            {
                MessageBox.Show(this, "无法读取已保存的 CurseForge API 密钥。你仍可在设置窗口中输入新密钥并覆盖旧值。\n" + ex.Message,
                    "密钥读取失败", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                currentKey = "";
            }

            using var dialog = new Form
            {
                Text = "CurseForge API 密钥设置",
                ClientSize = new Size(520, 175),
                FormBorderStyle = FormBorderStyle.FixedDialog,
                StartPosition = FormStartPosition.CenterParent,
                MaximizeBox = false,
                MinimizeBox = false,
                ShowInTaskbar = false
            };
            var description = new Label
            {
                Text = "输入 CurseForge API 密钥。密钥将使用当前 Windows 用户加密保存在本机；留空可禁用 CurseForge ZIP 安装。",
                Location = new Point(16, 14),
                Size = new Size(488, 42)
            };
            var keyBox = new System.Windows.Forms.TextBox
            {
                Location = new Point(16, 62),
                Size = new Size(488, 26),
                UseSystemPasswordChar = true,
                Text = currentKey
            };
            var save = new System.Windows.Forms.Button
            {
                Text = "保存",
                DialogResult = DialogResult.OK,
                Location = new Point(338, 122),
                Size = new Size(78, 28)
            };
            var cancel = new System.Windows.Forms.Button
            {
                Text = "取消",
                DialogResult = DialogResult.Cancel,
                Location = new Point(426, 122),
                Size = new Size(78, 28)
            };
            dialog.Controls.AddRange(new Control[] { description, keyBox, save, cancel });
            dialog.AcceptButton = save;
            dialog.CancelButton = cancel;
            if (dialog.ShowDialog(this) != DialogResult.OK) return;

            try
            {
                CurseForgeApiKeyStore.Save(keyBox.Text);
                MessageBox.Show(this, "CurseForge API 密钥已保存。", "设置", MessageBoxButtons.OK, MessageBoxIcon.Information);
            }
            catch (Exception ex)
            {
                MessageBox.Show(this, "保存 CurseForge API 密钥失败：" + ex.Message,
                    "设置失败", MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        }

        private async void 整合包ToolStripMenuItem_Click(object sender, EventArgs e)
        {
            if (_installationInProgress) return;
            using (OpenFileDialog ofd = new OpenFileDialog())
            {
                ofd.Filter = "Minecraft 整合包/懒人包 (*.mrpack;*.zip)|*.mrpack;*.zip|所有文件 (*.*)|*.*";
                ofd.Title = "请选择整合包、懒人包或嵌套包文件";

                if (ofd.ShowDialog() != DialogResult.OK) return;

                string modpackPath = ofd.FileName;

                string selectedFolder = 输出文件夹.Text.Trim();
                if (string.IsNullOrWhiteSpace(selectedFolder))
                {
                    MessageBox.Show("请先选择输出文件夹。", "提示", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                    return;
                }

                var installation = new InstallationRequest(selectedFolder, ModpackPath: modpackPath, Downloads: _downloadSettings);
                if (RestartForInstallationIfNeeded(installation)) return;
                await InstallModpackAsync(modpackPath, selectedFolder);
            }
        }

        private async Task InstallModpackAsync(string modpackPath, string selectedFolder)
        {
            SetInstallationState(true);
            _currentFrame = 0;
            timer1.Start();
            安装进度.Style = ProgressBarStyle.Blocks;
            安装进度.Value = 0;
            子进度.Visible = false;
            日志.Clear();
            ReplaceLogProgress("正在准备安装整合包...");
            bool installSucceeded = false;

            try
            {
                string mcDir = GameDirectoryLayout.Resolve(selectedFolder);

                string? curseForgeApiKey = Path.GetExtension(modpackPath).Equals(".zip", StringComparison.OrdinalIgnoreCase)
                    ? CurseForgeApiKeyStore.Load()
                    : null;
                var result = await ModpackInstaller.InstallAsync(
                    modpackPath,
                    mcDir,
                    (percent, msg) =>
                    {
                        PostToUi(() =>
                        {
                            安装进度.Style = ProgressBarStyle.Blocks;
                            int v = Math.Max(0, Math.Min(100, percent));
                            安装进度.Value = v;
                        });

                        if (msg.StartsWith("下载并校验完成：", StringComparison.Ordinal) ||
                            msg.StartsWith("已校验，跳过：", StringComparison.Ordinal))
                            AppendLogMessage(msg);
                        else if (!msg.StartsWith("(", StringComparison.Ordinal) &&
                            !msg.Contains("下载中", StringComparison.Ordinal))
                            ReplaceLogProgress(msg);
                    },
                    // 传入游戏本体和加载器的安装委托
                    async (mcVersion, loaderName, loaderVersion, progressCallback) =>
                    {
                        var entry = _cachedVersions?.FirstOrDefault(v => v.Id == mcVersion)
                            ?? (await VersionManifestService.GetAsync()).Versions.FirstOrDefault(v => v.Id == mcVersion);
                        if (entry == null)
                            throw new InvalidOperationException($"无法从 Minecraft 官方版本清单中找到 {mcVersion}。");

                        bool hasLoader = !string.IsNullOrEmpty(loaderName) && !string.IsNullOrEmpty(loaderVersion);
                        await InstallVersionAsync(entry, mcDir, (p, m) =>
                        {
                            progressCallback(hasLoader ? (int)(p * 0.7) : p, m);
                        }, progress => UpdateDownloadProgress(progress, showSubProgress: false));

                        if (hasLoader)
                        {
                            await InstallLoaderAsync(loaderName, mcVersion, loaderVersion, mcDir, (style, p, m) =>
                            {
                                progressCallback(70 + (int)(Math.Clamp(p, 0, 100) * 0.3), m);
                            });
                        }
                    },
                    progress => UpdateDownloadProgress(progress, showSubProgress: true),
                    httpClient: null,
                    curseForgeApiKey: curseForgeApiKey,
                    downloadSettings: _downloadSettings);

                installSucceeded = true;
                安装进度.Value = 100;
                AppendLogMessage($"安装完成：{result.Name} {result.Version}\n游戏目录：{result.GameDirectory}");
                SaveLastFolder();
                if (result.Kind == "lazy")
                {
                    MessageBox.Show($"懒人包 {result.Name} 安装成功！\n" +
                        $"已安装游戏版本：{result.VersionId}\n" +
                        $"游戏目录：{result.GameDirectory}\n" +
                        $"已解压 {result.FileCount} 个文件（保留了你现有的启动器配置）。\n" +
                        "请在启动器中选择上述版本，并将游戏目录指向该目录。",
                        "完成", MessageBoxButtons.OK, MessageBoxIcon.Information);
                }
                else
                {
                    MessageBox.Show($"整合包 {result.Name} {result.Version} 安装成功！\n" +
                        $"Minecraft {result.MinecraftVersion}" +
                        (result.LoaderName.Length > 0 ? $" + {result.LoaderName} {result.LoaderVersion}" : "") +
                        $"\n已处理 {result.FileCount} 个客户端文件。\n游戏目录：{result.GameDirectory}\n" +
                        $"请在启动器选择版本 {result.VersionId}，运行目录使用上面的游戏目录。",
                        "完成", MessageBoxButtons.OK, MessageBoxIcon.Information);
                }
            }
            catch (Exception ex)
            {
                AppendLogMessage("整合包安装失败：" + ex.Message);
                MessageBox.Show("整合包安装失败：" + ex.Message, "错误", MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
            finally
            {
                SetInstallationState(false);
                timer1.Stop();
                堆肥桶.Image = Properties.Resources.堆肥桶_full;
                子进度.Visible = false;
                安装进度.Style = ProgressBarStyle.Blocks;
                if (!installSucceeded)
                    安装进度.Value = 0;
            }
        }
    }
}
