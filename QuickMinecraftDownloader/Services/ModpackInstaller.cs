using System;
using System.IO;
using System.Threading.Tasks;

namespace QuickMinecraftDownloader.Services
{
    public static class ModpackInstaller
    {
        /// <summary>
        /// 安装整合包的总入口。
        /// </summary>
        /// <param name="modpackFilePath">整合包文件路径（如 .mrpack）</param>
        /// <param name="mcDir">目标 .minecraft 目录</param>
        /// <param name="reportProgress">进度回调 (百分比, 提示文本)</param>
        /// <param name="installGameAndLoader">用于安装游戏本体和加载器的委托（需传入具体的 MC 版本和加载器信息）</param>
        public static async Task<ModpackInstallResult> InstallAsync(
            string modpackFilePath,
            string mcDir,
            Action<int, string> reportProgress,
            Func<string, string, string, Action<int, string>, Task> installGameAndLoader,
            Action<DownloadProgressInfo>? reportFileProgress = null,
            HttpClient? httpClient = null)
        {
            if (!File.Exists(modpackFilePath))
                throw new FileNotFoundException("找不到整合包文件", modpackFilePath);

            string extension = Path.GetExtension(modpackFilePath).ToLowerInvariant();

            switch (extension)
            {
                case ".mrpack":
                    return await ModrinthPackInstaller.InstallAsync(
                        modpackFilePath, mcDir, reportProgress, installGameAndLoader, reportFileProgress, httpClient);

                // 未来可以在这里继续添加：
                // case ".zip":
                //     await CurseForgePackInstaller.InstallAsync(...);
                //     break;

                default:
                    throw new NotSupportedException($"暂不支持该整合包格式：{extension}");
            }
        }
    }
}