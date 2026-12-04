# QuickMinecraftDownloader（QMCD）

适用于 Windows 的 Minecraft Java 版下载与安装工具，使用 C#、.NET 8 和 Windows Forms 开发。通过图形界面选择游戏版本、安装加载器，或导入 Modrinth 整合包。

> QMCD 负责下载和安装。账号登录、游戏启动，以及原版资源文件、原生库等内容的补全仍需由 Minecraft 启动器处理。

## 功能

- **游戏版本下载**：从 Mojang 官方版本清单获取版本，按正式版、预览版、愚人节版和远古版筛选，下载版本 JSON 与客户端 JAR。
- **加载器安装**：手动选择 Forge、NeoForge、Fabric 或 OptiFine，并查询对应游戏版本的可用版本。
- **整合包导入**：支持 Modrinth `.mrpack`，按清单安装 Minecraft、精确加载器版本、模组和配置；整合包依赖支持 Fabric、Quilt、Forge、NeoForge。
- **独立整合包实例**：为不同整合包版本建立独立游戏目录，并写入启动器配置。
- **目录查找与历史记录**：手动选择输出目录、扫描磁盘中的 `.minecraft`，记住最近使用的目录。
- **安装进度**：显示下载进度、速度和安装日志。

## 下载与运行

在仓库的 [GitHub Actions](https://github.com/qeqenn/QMCD/actions/workflows/build.yml) 中打开一次成功的构建，在 **Artifacts** 区域下载适合当前系统的压缩包，解压后运行 `QuickMinecraftDownloader.exe`。下载 Actions 构建产物通常需要登录 GitHub。

| 构建产物 | 适用环境 | 是否需要另装 .NET |
| --- | --- | --- |
| `QuickMinecraftDownloader-x64` | 64 位 Intel / AMD Windows | 否，自带运行时 |
| `QuickMinecraftDownloader-x86` | x86 Windows 环境 | 否，自带运行时 |
| `QuickMinecraftDownloader-arm64` | ARM64 Windows | 否，自带运行时 |
| `QuickMinecraftDownloader-AnyCPU` | 已安装相应运行时的 Windows | 是，需 .NET 8 Desktop Runtime |

运行前请确认：

- 使用支持 .NET 8 的 Windows 系统，并能访问 Mojang、加载器及整合包文件的下载服务。
- 使用 AnyCPU 构建时，安装 [.NET 8 Desktop Runtime](https://dotnet.microsoft.com/zh-cn/download/dotnet/8.0)（桌面运行时）。
- 安装 Forge / NeoForge 时，准备与安装器兼容的 Java。程序依次从 `JAVA_HOME\bin\java.exe` 和 `PATH` 查找；Java 版本应按对应 Minecraft / 加载器的要求选择。
- 开始安装时，程序会请求 Windows UAC 管理员授权。确认后会保留所选目录、整合包或游戏与加载器版本，并自动继续安装；取消后停留在原窗口。

## 快速上手

### 安装游戏与加载器

1. 启动程序，等待版本列表加载；需要重新获取时点击“刷新”。
2. 点击“选择文件夹”设置输出目录，也可以点击“扫描”查找已有的 `.minecraft` 目录。
3. 选择版本分类与具体的 Minecraft 版本。
4. 选择“无”安装原版，或选择 Forge、NeoForge、Fabric、OptiFine，再选择对应版本。加载器是否可选取决于版本查询结果。
5. 点击“开始安装”，确认管理员授权，等待完成提示。
6. 在启动器中选择同一个游戏根目录及已安装版本，补全运行所需文件后启动游戏。

**输出目录规则**：选择的目录名为 `.minecraft` 时，直接安装到该目录；选择其他目录时，会在其下创建或使用 `.minecraft`。

例如，选择 `D:\Games\Minecraft`，实际游戏根目录为 `D:\Games\Minecraft\.minecraft`。

### 导入 Modrinth 整合包

1. 准备 `.mrpack` 文件，并选择输出目录。
2. 打开“安装 → 整合包”，选择该文件。
3. 确认管理员授权，等待程序读取清单、安装依赖并下载文件。
4. 安装完成后，按提示中的实例版本 ID 和实际游戏目录配置启动器。

**整合包安装以清单为准，不使用界面上手动选择的游戏或加载器版本。** Quilt 目前通过整合包依赖安装，主界面没有单独的 Quilt 选项。

## 整合包安装说明

### 安装内容

- 清单指定的 Minecraft 与精确加载器版本；安装加载器后核对实际生成的版本配置。
- 清单中的客户端模组、资源包等文件：跳过 `env.client = unsupported` 的文件，默认包含 `optional` 文件。
- 先应用 `overrides`，再应用优先级更高的 `client-overrides`，包括 `config`、`options.txt`、脚本等；客户端不应用 `server-overrides`。
- 独立实例版本及启动配置，保留启动器已有的其他配置和未知字段。

每个整合包按名称、整合包版本和依赖生成稳定的实例 ID，目录结构如下（加载器目录按实际依赖生成）：

```text
.minecraft/
├── versions/
│   ├── <Minecraft 版本>/
│   ├── <加载器版本>/
│   └── qmcd-<包名>-<标识>/
│       ├── qmcd-<包名>-<标识>.json
│       ├── qmcd.modpack.json
│       ├── mods/
│       ├── config/
│       └── resourcepacks/
├── libraries/
└── launcher_profiles.json
```

安装完成后会显示实例版本 ID 和实际游戏目录。官方启动器配置的 `lastVersionId` 和 `gameDir` 会指向对应实例；其他启动器请选择该实例版本，并将运行目录设为提示的游戏目录，通常即该版本的独立目录。

### 校验与重复安装

- 重新导入同名同版本、依赖相同的包会复用同一实例；不同整合包版本使用不同目录，不覆盖公共游戏目录中的模组或配置。
- 只有大小和哈希均符合清单的文件才会跳过下载。下载失败会尝试清单中的备用地址。
- 下载文件先暂存，校验全部通过后才应用到实例。系统临时目录不可写时，会改用游戏根目录下的独立暂存目录，结束后自动清理。
- 不支持的依赖、多加载器冲突、危险路径、重复文件或无效清单会在安装前报错。启动器配置损坏时会保留原文件并报错。

### 支持范围

- 当前支持 Modrinth `.mrpack`，不支持 CurseForge `.zip` 或其他启动器的私有包格式。
- Fabric / Quilt 使用官方精确版本元数据，并安装相应加载器库；Forge / NeoForge 需要本机 Java 执行安装器。
- 未声明的内存、Java 参数等不会自动推测；包自带的游戏配置按覆盖文件应用。

## 常见问题

**版本列表加载失败，或加载器不可选？**

先检查网络并尝试刷新。游戏版本列表来自 Mojang 官方服务，加载器版本依赖各自的元数据服务及部分镜像；查询失败或该游戏版本没有对应加载器时，选项可能不可用。

**提示“未找到可用的 Java”？**

安装对应版本的 Java，并配置 `JAVA_HOME` 或将 Java 的 `bin` 目录加入 `PATH`，重启 QMCD 后重试。可在终端运行 `java -version` 检查 `PATH` 中的 Java；程序会优先使用 `JAVA_HOME` 指定的 Java。

**显示安装完成，但启动器仍在下载文件？**

原版安装主要下载版本 JSON 与客户端 JAR，启动器仍需补全资源文件、依赖库和原生库。整合包安装也需要由启动器完成登录与游戏启动所需的补全。

**整合包启动后没有模组或配置？**

检查启动器是否选择了完成提示中的 `qmcd-…` 实例版本，并将游戏运行目录设置为该实例目录。只选择基础 Minecraft 或加载器版本，可能不会使用整合包的独立文件。

**历史记录保存在哪里？**

输出目录历史记录保存在 `%APPDATA%\QuickMinecraftDownloader\memories.json`，可通过“选项 → 清除 → 历史记录”清除。磁盘扫描有深度与结果数量限制，未找到目录时可手动选择。

## 开发与构建

开发环境：Windows、支持 .NET 8 的 SDK。仓库使用 `.slnx` 解决方案格式，构建整个解决方案需要支持该格式的 SDK；可参照当前 CI 配置，同时安装 .NET 8 与 .NET 10 SDK。

在仓库根目录执行：

```powershell
# 构建解决方案
dotnet build QuickMinecraftDownloader.slnx -c Release

# 启动桌面程序
dotnet run --project QuickMinecraftDownloader/QuickMinecraftDownloader.csproj

# 运行整合包回归测试
dotnet run --project tests/QuickMinecraftDownloader.Tests/QuickMinecraftDownloader.Tests.csproj -c Release
```

仅使用 .NET 8 SDK 时，可直接构建应用项目：

```powershell
dotnet build QuickMinecraftDownloader/QuickMinecraftDownloader.csproj -c Release
```

回归测试为可执行测试程序，使用 `dotnet run` 执行。测试不调用真实 Java 安装器或下载真实游戏，使用临时整合包、模拟 HTTP 响应和版本配置，检查精确版本传递、模组下载校验、覆盖优先级、重复安装、错误恢复与启动配置。

### 发布

以 Windows x64 自带运行时的单文件版本为例：

```powershell
dotnet publish QuickMinecraftDownloader/QuickMinecraftDownloader.csproj -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true -o publish/x64
```

将 `win-x64` 改为 `win-x86` 或 `win-arm64` 可发布其他架构。GitHub Actions 会在推送到 `master` 或手动触发后运行回归测试，并生成 x64、x86、ARM64 和 AnyCPU 构建产物。

### 项目结构

```text
QuickMinecraftDownloader.slnx         解决方案
QuickMinecraftDownloader/
├── Form1.cs                          主界面与安装调度
├── Program.cs                        程序入口
├── Data/                             路径与 JSON 数据存储
├── Models/                           版本、加载器与整合包模型
├── Services/                         版本查询、下载、加载器与整合包安装
├── Resources/                        界面图片资源
└── res/                              应用图标
tests/QuickMinecraftDownloader.Tests/ 整合包回归测试
.github/workflows/build.yml           多架构构建与产物上传
```

## 反馈与贡献

欢迎通过 [Issues](https://github.com/qeqenn/QMCD/issues) 报告问题，或提交 Pull Request。报告安装问题时，请附上 Windows 版本、QMCD 版本、Minecraft / 加载器版本、相关日志和复现步骤；整合包问题请同时提供包名与版本。

## 许可证与致谢

本项目使用 [GNU GPL v3](LICENSE.txt) 许可证。

感谢 Mojang 提供版本元数据，Forge、NeoForge、Fabric、Quilt、OptiFine、Modrinth 及相关镜像服务提供的生态支持。OptiFine 安装功能使用 [Optifine.Installer](https://www.nuget.org/packages/Optifine.Installer) 库。
