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
            if (args.Length > 0 && args[0] == OptifineInstallation.WorkerArgument)
            {
                Environment.ExitCode = OptifineInstallation.RunWorkerAsync(args).GetAwaiter().GetResult();
                return;
            }

            ApplicationConfiguration.Initialize();

            try
            {
                // 首次使用自动注册；以后只检查并修复用户没有禁用的文件关联和右键菜单。
                FileAssociationStartup.EnsureConfiguredAssociation();
            }
            catch (FileNotFoundException)
            {
                // 无法确定程序自身的 EXE（例如以 dotnet dll 方式运行），跳过自动关联。
            }
            catch (Exception ex)
            {
                MessageBox.Show("无法设置或修复文件关联及右键菜单：\n" + ex.Message +
                    "\n你仍可在“选项 → 设置”中的“打开方式管理...”或“右键菜单管理...”中重试。",
                    "文件关联与右键菜单", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            }

            InstallationRequest? installation = null;
            string? openedModpackPath = null;
            try
            {
                openedModpackPath = InstallationRequest.ParseOpenedModpackPath(args);
                if (openedModpackPath is null)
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
