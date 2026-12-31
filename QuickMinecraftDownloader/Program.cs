using QuickMinecraftDownloader.Services;

namespace QuickMinecraftDownloader
{
    internal static class Program
    {
        /// <summary>
        ///  The main entry point for the application.
        /// </summary>
        [STAThread]
        static void Main(string[] args)
        {
            ApplicationConfiguration.Initialize();

            try
            {
                // 首次使用自动关联；以后只要用户没有禁用，启动时就检查并修复失效关联。
                FileAssociationStartup.EnsureConfiguredAssociation();
            }
            catch (FileNotFoundException)
            {
                // 无法确定程序自身的 EXE（例如以 dotnet dll 方式运行），跳过自动关联。
            }
            catch (Exception ex)
            {
                MessageBox.Show("无法设置或修复 .mrpack 文件关联：\n" + ex.Message +
                    "\n你仍可在“选项 → 设置 → 打开方式管理”中重试。",
                    "文件关联", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            }

            InstallationRequest? installation = null;
            string? openedModpackPath = null;
            try
            {
                if (args.Length == 1 &&
                    string.Equals(Path.GetExtension(args[0]), ".mrpack", StringComparison.OrdinalIgnoreCase))
                {
                    openedModpackPath = Path.GetFullPath(args[0]);
                    if (!File.Exists(openedModpackPath))
                        throw new ArgumentException("找不到要打开的 Modrinth 整合包文件。", nameof(args));
                }
                else
                {
                    installation = InstallationRequest.ParseArguments(args);
                }
            }
            catch (Exception ex) when (ex is ArgumentException or IOException or NotSupportedException)
            {
                MessageBox.Show(ex.Message, "无法打开文件", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }
            Application.Run(new Form1(installation, openedModpackPath));
        }
    }
}