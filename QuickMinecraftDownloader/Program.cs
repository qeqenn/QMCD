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
            InstallationRequest? installation;
            try
            {
                installation = InstallationRequest.ParseArguments(args);
            }
            catch (ArgumentException ex)
            {
                MessageBox.Show(ex.Message, "无法恢复安装", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }
            Application.Run(new Form1(installation));
        }
    }
}