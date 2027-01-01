# QuickMinecraftDownloader（QMCD）

适用于 Windows 的 Minecraft Java 版下载与安装工具，使用 C#、.NET 8 和 Windows Forms 开发。通过图形界面选择游戏版本、安装加载器，或导入 Modrinth / CurseForge 整合包。

> QMCD 负责下载和安装。账号登录、游戏启动，以及原版资源文件、原生库等内容的补全仍需由 Minecraft 启动器处理。

## 功能

- **游戏版本下载**：从 Mojang 官方版本清单获取版本，按正式版、预览版、愚人节版和远古版筛选，下载版本 JSON 与客户端 JAR。
- **加载器安装**：手动选择 Forge、NeoForge、Fabric 或 OptiFine，并查询对应游戏版本的可用版本。
- **整合包导入**：支持 Modrinth `.mrpack` 和 CurseForge `.zip`，按清单安装 Minecraft、精确加载器版本、模组和配置；整合包依赖支持 Fabric、Quilt、Forge、NeoForge。
- **懒人包安装**：自动识别内含现成 `.minecraft` 的 ZIP，把已装好的游戏直接解压到所选游戏目录。
- **嵌套包安装**：自动识别压缩包内嵌套的 `.mrpack` / CurseForge `.zip` / 懒人包，解压后调用对应安装流程。
- **独立整合包实例**：为不同整合包版本建立独立游戏目录，并写入启动器配置。
- **目录查找与历史记录**：手动选择输出目录、扫描磁盘中的 `.minecraft`，记住最近使用的目录。
- **并行下载**：本体、模组与 Forge / NeoForge 安装包支持单文件分段下载，Forge 安装依赖及 Modrinth / CurseForge 整合包支持多个文件同时下载，可在“选项 → 设置 → 下载设置”中调整。
- **.mrpack 文件关联**：首次使用自动关联，双击 `.mrpack` 即可用最近使用的游戏目录安装该整合包；Explorer 中显示“Modrinth整合包”类型与 QMCD 图标。
- **安装进度**：显示下载进度、速度和安装日志；整合包下载显示总体字节进度、已完成文件数和当前并行数。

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

**输出目录规则**：选择的目录本身已经是游戏根目录时（目录名为 `.minecraft` 或 `minecraft`，或已包含 `versions` / `libraries` 文件夹，例如 XFMCL 默认的 `%APPDATA%\XFMCL\minecraft`），直接安装到该目录；选择其他目录时，会在其下创建或使用 `.minecraft`。

例如，选择 `D:\Games\MC`，实际游戏根目录为 `D:\Games\MC\.minecraft`；选择 `%APPDATA%\XFMCL\minecraft` 时直接安装到该目录，XFMCL 可以直接识别安装的版本。「扫描」也会找出已有 `versions` 或 `libraries` 的 `minecraft` 目录。

### 调整下载速度与并发

打开“选项 → 设置 → 下载设置”：

- **单文件下载线程数**：默认 32，范围 1–512。本体 JAR、模组和 Forge / NeoForge 安装包可使用多个 HTTP 分段连接下载；设置为 1 时使用单连接。
- **同时下载文件数**：默认 32，范围 1–512。控制 Forge 安装依赖及 Modrinth / CurseForge 整合包同时下载的文件数量；设置为 1 时逐个下载。

保存后供后续安装使用，重启程序后保留；安装过程中下载设置暂时不可修改。配置保存在 `%APPDATA%\QuickMinecraftDownloader\download-settings.json`，可用“恢复默认”重置窗口中的数值后保存。

小文件不会强制拆分，实际分段数会根据文件大小减少。下载源不支持 HTTP Range 或分段响应异常时，自动使用单连接重新下载；仍校验文件大小和清单中的哈希，失败不会替换已有目标文件。可根据网络情况调整并发，速度也受下载源和本机带宽限制。Forge / NeoForge 的 Java 安装器及 OptiFine 库内部下载由各自组件管理。

### 导入 Modrinth 整合包

1. 准备 `.mrpack` 文件，并选择输出目录。
2. 打开“安装 → 整合包”，选择该文件。
3. 确认管理员授权，等待程序读取清单、安装依赖并下载文件。
4. 安装完成后，按提示中的实例版本 ID 和实际游戏目录配置启动器。

### 导入 CurseForge 整合包

1. 在“选项 → 设置 → CurseForge API 密钥”中保存有效密钥。
2. 选择输出目录，打开“安装 → 整合包”，选择根目录含 `manifest.json` 的 CurseForge `.zip` 文件。
3. 确认管理员授权，等待安装完成，再按提示配置启动器的实例版本和游戏目录。

清单中的整合包名称或版本缺失、为 `null` 或只有空白时，也可以导入：名称使用 ZIP 文件名（不含扩展名），版本使用根据整个 ZIP 的 SHA-256 生成的 `local-…` 标识。回退信息会显示在安装日志中；同一 ZIP 重复导入使用同一实例，ZIP 内容变化时会生成不同的本地版本。清单已提供的名称和版本会保留，Minecraft 版本、加载器和文件列表仍须有效。

**整合包安装以清单为准，不使用界面上手动选择的游戏或加载器版本。** Quilt 目前通过整合包依赖安装，主界面没有单独的 Quilt 选项。

### 导入懒人包

懒人包是已经装好游戏的 ZIP：里面带有现成的 `.minecraft` 目录，其中的 `versions/<版本>/` 已包含该版本的 `.json` 和 `.jar`。

1. 选择输出目录，打开“安装 → 整合包”，选择该 ZIP 文件。
2. 程序自动识别包内的 `.minecraft` 目录（也兼容 `versions/` 直接位于压缩包根部的布局），并把其中的 `versions`、`mods`、`config`、`assets`、`libraries` 等内容解压到所选游戏目录。
3. 安装完成后按提示在启动器中选择已安装的版本。

懒人包安装不下载游戏本体，也不建立独立的 `qmcd-…` 整合包实例：文件直接落到目标 `.minecraft` 中，同名文件会被懒人包中的版本覆盖。压缩包中 `.minecraft` 之外的文件（例如说明文档）不会安装；已有的 `launcher_profiles.json` 会被保留，不会被懒人包覆盖，以免丢失你的账号和其他实例配置。

### 右键安装整合包

首次启动会为 `.mrpack` 和 `.zip` 添加“安装整合包”右键菜单。右键选择该菜单后，与原有“打开方式”共用安装流程：使用最近一次安装的游戏目录，没有可用目录时提示选择，然后请求管理员授权并安装。ZIP 原有的默认打开方式不变，普通 ZIP 会由现有安装器识别并提示不支持。

可在“选项 → 设置 → 右键菜单管理...”中分别控制 `.mrpack` 和 `.zip` 的右键菜单。保存启用项可修复缺失菜单；关闭后启动时不会再自动修复该项。Windows 11 的经典菜单项可能需要在“显示更多选项”中查看。

### 双击 .mrpack 自动安装（文件关联）

QMCD 首次运行时会自动为 `.mrpack` 建立文件关联（无需管理员权限，仅写入当前用户的注册表），并在每次启动时检查并修复失效的关联（例如程序移动了位置）。此后双击 `.mrpack` 文件即可用 QMCD 打开，并自动使用最近一次安装使用的游戏目录安装该整合包；双击时会先请求管理员授权（安装与其它方式一致）。

- 在资源管理器中，`.mrpack` 文件的“类型”显示为“Modrinth整合包”，图标为 QMCD 图标。
- 可在“选项 → 设置 → 打开方式管理...”中启用或关闭该关联；关闭后启动时不会再自动修复。
- 若最近没有可用安装目录（例如首次使用），双击后会先弹出目录选择框。
- 仅支持 `.mrpack`；CurseForge `.zip` 因为扩展名与普通压缩包冲突，不做自动关联。

### 导入嵌套包

嵌套包是“压缩包里再装压缩包”：外层 ZIP 内部包含 `.mrpack` 或 CurseForge `.zip` 整合包。

1. 选择输出目录，打开“安装 → 整合包”，选择外层 ZIP 文件。
2. 程序会扫描外层包中的嵌套文件，识别出其中的 Modrinth / CurseForge 整合包（必要时也会识别嵌套的懒人包），解压后交给对应的现成安装流程继续安装。
3. 安装完成后的提示与直接导入该整合包一致。

多个嵌套包同时存在时，优先安装层级最浅的一个。嵌套层级最多 3 层；无法识别任何类型的压缩包会给出明确错误，不会解压其中内容。

## 整合包安装说明

### 安装内容

- 清单指定的 Minecraft 与精确加载器版本；安装加载器后核对实际生成的版本配置。
- Modrinth 清单中的客户端模组、资源包等文件：跳过 `env.client = unsupported` 的文件，默认包含 `optional` 文件。
- Modrinth 先应用 `overrides`，再应用优先级更高的 `client-overrides`，包括 `config`、`options.txt`、脚本等；客户端不应用 `server-overrides`。
- CurseForge 根据 `projectID` / `fileID` 查询并校验下载模组，跳过 `required = false` 的文件，再应用清单指定的覆盖目录（默认 `overrides`）。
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
- Modrinth 文件只有大小和哈希均符合清单时才会跳过下载，下载失败会尝试清单中的备用地址。CurseForge 文件优先使用 API 提供的官方地址；地址缺失或下载失败时，根据文件 ID 和文件名依次尝试官方 CDN，每次下载仍校验 SHA-1 和文件大小。API 与 CDN 请求均携带设置中的密钥，全部下载失败时会显示文件 ID 及鉴权或下载错误。
- 下载文件先暂存，校验全部通过后才应用到实例。系统临时目录不可写时，会改用游戏根目录下的独立暂存目录，结束后自动清理。
- 不支持的依赖、多加载器冲突、危险路径、重复文件或无效清单会在安装前报错。启动器配置损坏时会保留原文件并报错。

### 支持范围

- 支持 Modrinth `.mrpack` 和 CurseForge 导出的 `.zip`；CurseForge 包需要有效 API 密钥，文件须提供有效的文件名、大小和 SHA-1，并能从官方 CDN 下载。不支持其他启动器的私有包格式。
- 另外支持懒人包（内含现成 `.minecraft` 的 ZIP）和嵌套包（ZIP 内再包含 `.mrpack` / CurseForge `.zip` / 懒人包）。
- Fabric / Quilt 使用官方精确版本元数据，并安装相应加载器库；Forge / NeoForge 需要本机 Java 执行安装器。
- 未声明的内存、Java 参数等不会自动推测；包自带的游戏配置按覆盖文件应用。

## 常见问题

**版本列表加载失败，或加载器不可选？**

先检查网络并尝试刷新。游戏版本列表来自 Mojang 官方服务，加载器版本依赖各自的元数据服务及部分镜像；查询失败或该游戏版本没有对应加载器时，选项可能不可用。

NeoForge 的版本列表、安装包及安装时来自 NeoForged Maven 的依赖按“BMCLAPI 镜像 → NeoForge CDN → 官方 Maven 源”的顺序下载，连接失败、超时或文件校验失败时自动切换下一个源；单独安装和整合包安装共用此策略，兼容 Minecraft 1.20.1 的旧版 NeoForge。依赖按安装器清单校验 SHA-1 和大小，已有且校验通过的文件会直接复用。

Forge 的版本列表、安装包及新版安装器清单中的 Maven / Minecraft 依赖也优先使用 BMCLAPI 镜像，失败后回退官方源。依赖按“同时下载文件数”并行下载，小于 4 MiB 的依赖使用单连接以减少分段开销；按清单校验 SHA-1 和大小，已有有效文件直接复用，适用于单独安装和整合包安装。连接及等待响应头最多 8 秒，文件单次下载最多 2 分钟后换源。旧版内嵌 `versionInfo` 安装器继续使用原有 Java 安装流程。补丁处理及处理器自行发起的下载仍由 Java 安装器执行。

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
