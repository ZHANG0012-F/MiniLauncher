# MiniLauncher

第三方 Minecraft 启动器，C# WinForms，深色界面照 PCL2 的样子做。
装版本、补 Java、下 Mod / 资源包 / 光影、正版登录、LittleSkin 外置登录、直接开游戏，一个 exe 全包。

![启动页](界面截图.png)

- 单文件，双击就能跑（Windows x64，.NET 6 自带，不用另装环境），启动时不弹黑色控制台
- 第一次启动自动把 `%APPDATA%\.minecraft` 建好（versions / libraries / assets / mods / …），一个版本都没有就自动装最新正式版
- 启动时静默检查更新，有新版就在顶栏挂个「新版本」提示，点一下直达下载页
- 安装版本时自动补 Java 17 和 25；要求 Java 21 的实例，用更高版本也能跑
- 下载走 Modrinth，装到当前游戏目录的 `mods / resourcepacks / shaderpacks`
- 正版登录用微软设备码：弹窗显示大字验证码并自动复制，网页里同意后自己登录
- 高 DPI 适配到 125% / 150%，文字不会挤在一起

## 下载 / 安装

到 **[Releases](https://github.com/ZHANG0012-F/MiniLauncher/releases/latest)** 下最新版，三个文件挑一个：

| 文件 | 用法 |
| --- | --- |
| `MiniLauncher-1.4.0.msi` | **MSI 安装包**。Windows Installer 标准流程，安装向导里有使用协议页、可以自选安装目录；卸载在「设置 → 应用」里，企业/批量分发用这个 |
| `MiniLauncher-1.4.0-setup.exe` | **EXE 安装版**。中文向导，安装前先看使用协议；不用管理员权限，自动建开始菜单项和桌面快捷方式 |
| `MiniLauncher.exe` | 免安装版。单个 exe，丢哪都能跑，换电脑直接拷走 |

三者装的是同一个程序（exe 哈希一致），默认装到 `%LocalAppData%\Programs\MiniLauncher`。
配置存 `%APPDATA%\MiniLauncher`（`account.json` / `settings.json` / `clientid.txt` / `repo.txt`）。
**卸载会先问一次，确认后把整个安装目录删掉**；存档、mods 和配置在游戏目录里，不受影响。
游戏目录默认 `%APPDATA%\.minecraft`，也可以在「版本设置」里改成别的（比如 PCL2 那份）。

## 更新日志

### v1.4.0
- 启动时自动检测更新，顶栏出现「新版本 vX.Y.Z」提示（版本号按数字比较，不再把 1.10 当小于 1.4）
- 首次启动自动创建 `.minecraft` 及常用子目录，并补 `options.txt`、`launcher_profiles.json`
- 没有任何版本时自动安装清单里的最新正式版，装完自动选中
- 安装包加入使用协议页；MSI 可选安装目录；卸载前确认并清空整个安装目录
- 重画应用图标（蓝紫圆角 + 等距方块），顶栏角标与 exe/快捷方式图标一致
- 下载页空状态重画：图标 + 自适应换行说明，不再被右边缘切掉

### v1.3.0
- 首个公开版本：五页界面、高 DPI 修复、微软设备码登录、Modrinth 下载、Inno Setup 安装包

## 常见故障

| 现象 | 怎么处理 |
| --- | --- |
| 点启动后窗口闪没、游戏不出现 | 先看窗口底部控制台的红字，多数是缺运行时：点「安装 Java」后重试 |
| 有画面没声音、方块全是紫黑格 | 这个实例没下资源文件，重装时勾上「同时下载资源文件」 |
| 正版登录报 `AADSTS700016` / `invalid_client` | 自己的 Azure 应用要在「身份验证」里打开「允许公共客户端流」，并把重定向 URI 留空 |
| 界面文字错位、按钮被切一半 | 说明缩放没吃到，升级到最新版；仍复现请带截图开 Issue |
| 下载 Mod 很慢 / 打不开网页 | Modrinth 和 GitHub 在国内都不稳，换网络或开代理再试 |

## 反馈与投票

- 遇到 Bug：启动器里「更多 → 反馈问题 → 打开 GitHub 提 Issue」，会自动带上版本、系统、游戏目录、Java、账号等环境信息
- 想加功能：去 [Issues](../../issues?q=is%3Aissue+label%3Avote) 里找带 `vote` 标签的，给那条点 👍；同一件事不要重复开

## 截图

| 下载 | 账号 | 版本 | 更多 |
| --- | --- | --- | --- |
| ![](界面截图-下载.png) | ![](界面截图-账号.png) | ![](界面截图-版本.png) | ![](界面截图-更多.png) |

## 构建

```bash
dotnet build -c Release
dotnet publish -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -p:EnableCompressionInSingleFile=true -o 发布

# 安装包（需要 Inno Setup 6，脚本在 installer/MiniLauncher.iss）
ISCC.exe installer\MiniLauncher.iss
```

推送代码后 GitHub Actions 会自动编出 exe 和安装包，产物在 Actions 页面的 Artifacts 里。

---

## 实现说明

C#（net6.0-windows）写的小启动器，命令行和图形界面共用同一套逻辑。

- 不带参数运行、或双击 exe → 打开窗口（`WinExe`，不会带一个黑色控制台窗口）
- 带参数运行 → 走命令行，自动挂到父进程控制台上输出

## 图形界面

![界面](界面截图.png)

照着 PCL2 的结构做的深色界面：

- 顶部一条横栏：logo + 启动 / 下载 / 账号 / 版本，全部在这一条里切页
- 启动页左右两卡（和 PCL2 一样）：
  - 左卡：正版 / 离线切换（按当前账号自动高亮）、圆形头像、账号名、管理账号、大号「启动游戏」按钮（下面写着当前选中的版本）、版本选择、版本设置
  - 右卡：当前版本名、Java / 客户端 / 运行时三个状态胶囊、深色信息块（游戏目录、库文件数、资源索引、用的哪个 Java、内存）、刷新版本 / 安装 Java / 打开目录 / 启动游戏
- 版本页：单列版本卡片列表，卡片直接写清缺什么
- 下载页：Modrinth 搜索，类型分段 + 游戏版本 + 加载器（深色下拉，点开是自绘列表）
- 账号页：当前账号、微软正版（设备码）、LittleSkin 外置登录
- 底部控制台：所有 `Console.WriteLine` 都接进来，装版本、装 Java、下载进度能直接看

微软登录会弹自己的对话框，把验证码大字显示出来并自动复制，提供「重新打开网页 / 复制代码 / 取消」，和 PCL2 一样不用去日志里翻代码。

界面全部自绘（`Theme.cs` + `Ui.cs`）：圆角卡片、1px 描边、悬停高亮、主按钮蓝紫渐变、胶囊标签、圆形头像、深色下拉框和输入框——不依赖任何图片资源。

其他三页：

![下载](界面截图-下载.png)
![账号](界面截图-账号.png)
![版本](界面截图-版本.png)

## 版本设置

「版本设置」里能改两项，存在 `%APPDATA%\MiniLauncher\settings.json`：

| 项 | 说明 |
|---|---|
| 最大内存 | 启动时用的 `-Xmx`，默认 4096 MB |
| Java 路径 | 指定某个 `javaw.exe`；留空就按版本要求自动找 |

## 现在能做什么

**安装**
- 查 Mojang 版本清单，按类型或版本号筛选
- 全新安装指定版本：版本 json → client jar → libraries（含老版 natives 包）→ assets（可选）
- 每个文件都校验 sha1 和大小，文件已在且校验通过就跳过，重装不会重下
- 16 并发下载，单文件失败重试三次

**Java 运行时**
- 按版本 json 的 `javaVersion.component` 从 Mojang 下对应 Java，装到 `.minecraft\runtime\<component>\`
- 版本装完会自动补装 Java 17（`java-runtime-gamma`）和索引里最新的 Java 25（`java-runtime-epsilon`），已装的跳过
- 启动时按「版本号完全一致 → 已装的更高版本 → JAVA_HOME → PATH」顺序找 javaw
- 高版本 Java 可以直接跑低版本游戏（比如用 25 跑 1.20.1），只有低于要求时才拦下来提示

**资源下载（Modrinth）**
- 搜索模组 / 资源包 / 光影，按游戏版本和加载器过滤，默认填当前装的最新版本
- 装的时候直接落到 `mods\` `resourcepacks\` `shaderpacks\`，同名旧文件顶掉
- 也支持导入本地文件

**账号**
- 微软正版：设备码流程，密码只在微软网页输，三跳换票（Microsoft → XBL → XSTS → Minecraft），过期自动用 refresh_token 续
- LittleSkin 外置登录：`littleskin.cn` 验证，自动下 authlib-injector，启动时以 `-javaagent` 加到 jvm 参数
- 两种登录都存 `%APPDATA%\MiniLauncher\account.json`，没登录就退离线模式（`--userType legacy`）

**启动**
- 读取 `versions\<id>\<id>.json`，沿 `inheritsFrom` 自动合并父版本
- 按 `rules` 过滤掉 macOS、32 位、演示模式才需要的库
- 解压老版本需要的 natives dll
- 拼 jvm 参数、mainClass、游戏参数，替换全部 `${...}` 占位符

## 怎么跑

```powershell
cd MiniLauncher
dotnet build -c Release

# 开界面
dotnet run -c Release

# 看有哪些正式版
dotnet run -c Release -- --list --filter release

# 装一个干净版本到自己指定的目录（装完自动补 Java 17 + 25）
dotnet run -c Release -- --install 1.20.1 --mc "D:\mc"
dotnet run -c Release -- --install 1.20.1 --mc "D:\mc" --assets   # 连资源文件一起下，约 500MB

# 装 Java：auto 表示读版本 json 自己要哪个，也可以直接写组件名
dotnet run -c Release -- --java-install auto --version 1.20.1 --mc "D:\mc"
dotnet run -c Release -- --java-install java-runtime-gamma --mc "D:\mc"

# 只看启动命令
dotnet run -c Release -- --version 1.20.1 --mc "D:\mc" --player Steve --dry-run

# 真启动
dotnet run -c Release -- --version 1.20.1 --mc "D:\mc" --player Steve --mem 4096

# 正版登录（设备码，先在 Azure 注册应用拿 client_id）
dotnet run -c Release -- --login --client-id <你的 client_id>

# 把某个页面渲染成 PNG（离屏，不弹窗口，用来自测排版）
dotnet run -c Release -- --shot "$env:TEMP\ui.png" 0
```

| 参数 | 说明 |
|---|---|
| `--version <id>` | 启动已安装版本 |
| `--list` | 查版本清单，配 `--filter release` 或 `--filter 1.20` |
| `--install <id>` | 全新安装，配 `--assets` 连资源一起下 |
| `--java-install <组件\|auto>` | 装 Java 运行时，`auto` 配合 `--version` 读组件名 |
| `--login` | 正版登录，必须先配 `--client-id` |
| `--client-id <id>` | 自己在 Azure 注册的应用程序 ID |
| `--mc` | `.minecraft` 路径，默认 `C:\Users\bayi\Desktop\PCL2\minecraft` |
| `--player` | 离线玩家名，默认 Steve（登录后自动用账号名） |
| `--java` | 手动指定 `javaw.exe` |
| `--mem` | 最大内存 MB，默认 4096 |
| `--dry-run` | 只打印命令 |
| `--shot <png> [页]` | 离屏渲染某个页面，0 启动 / 1 下载 / 2 账号 / 3 版本 |

只有登录这一步需要注册 client_id，其它都不用。填错或没注册程序会直接说清是哪种错。

## Mojang 运行时索引里现在有什么

| 组件 | Java 版本 |
|---|---|
| `java-runtime-alpha` | 16 |
| `java-runtime-beta` / `gamma` | 17 |
| `java-runtime-delta` | 21 |
| `java-runtime-epsilon` | 25 |
| `jre-legacy` | 8 |

索引里最高是 **25**，Java 26 还没上。等 Mojang 放了，把 `JavaManager.Bundled` 里加一行就行。

## 实测记录

| 测试 | 结果 |
|---|---|
| `--list --filter release` | 拿到清单，最新为 26.4.1 |
| `--install 1.20.1` 到空目录 | 9–14 秒完成，libraries 64 个，失败 0 |
| `--java-install java-runtime-epsilon` | 411 个文件，36 秒装完 Java 25，失败 0 |
| 装完 epsilon 后看版本列表 | 要求 Java 21 的实例也显示「运行时就绪」（走高版本回退） |
| 已有 Forge/NeoForge 实例 `--dry-run` | 类路径 93 / 101 条，缺失 0，自动选对应 Java |
| 无 account.json | `--userType legacy`，`--accessToken 0`，uuid 走离线算法 |
| 放一份 account.json | `--userType msa`，用户名/uuid/token 全部取自账号 |
| `--login` 配无效 client_id | 1 秒内报「这个 client_id 微软不认」，不会卡在轮询 |
| `--shot` 离屏出图 | 不弹窗口，直接落 PNG，用于检查排版 |

登录环节没法在这台机器上跑通，它需要你的微软账号真的在网页上点同意；LittleSkin 同理，需要你自己的账号。代码路径和错误分支都实测过，缺的只是真实登录的一次点击。

## 注册 client_id 的步骤

1. `portal.azure.com` → 搜索「应用注册」→ 新注册
2. 名称随便填，受支持的账户类型选 **仅此组织目录中的账户**（Azure AD only），重定向 URI 留空
3. 进应用 → **身份验证** → 到底部「高级设置」 → **允许公共客户端流** → 是 → 保存
4. 概览页复制 **应用程序(客户端) ID**，就是 `--client-id` 后面那串

注意：老的官方启动器 ID `00000000402b5328` 现在已经被微软停用（实测返回 AADSTS700016），必须自己注册一个。

## 打包成单文件 exe

已经打好了：`发布\MiniLauncher.exe`，69 MB，目标机器不用装 .NET，双击就开，也不会出现黑窗口。

自己重打：

```powershell
dotnet publish -c Release -r win-x64 --self-contained true `
  -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true `
  -p:EnableCompressionInSingleFile=true -o ..\发布
```

四个参数：单文件、自带运行时、把原生 dll 一起塞进去、压缩（不压约 160MB，压完 69MB）。首次启动会解压到临时目录，慢一两秒。

## 三条红线

1. **不要打包游戏本体、assets、forge 安装包**。这些是 Mojang 的版权内容，启动器只能放下载链接。
2. **不要代收微软账号密码**。必须走官方 OAuth 页面，代收会被封号，也违反微软条款。
3. **离线模式只能自用**。公开分发带绕过正版验证的启动器，会被 Mojang 处理。

## 还没做的

- 整合包（`.mrpack`）安装与版本隔离
- 光影 / 资源包的本地预览
- 版本重命名、复制、删除等实例管理

## 代码结构

| 文件 | 职责 |
|---|---|
| `Program.cs` | 命令行参数、java 定位与版本回退、拼启动命令、拉起进程、`--shot` |
| `Version.cs` | versions json 解析、inheritsFrom 合并、rules 规则判定 |
| `Installer.cs` | 版本清单、并发下载、sha1 校验、安装流程、装完补 Java |
| `JavaManager.cs` | 运行时索引、并发下载、`EnsureBundled`（17 + 最新）、`ResolveJavaw`（允许高版本） |
| `Auth.cs` | 设备码登录、XBL/XSTS/Minecraft 三跳换票、token 存续 |
| `LittleSkin.cs` | 外置登录、authlib-injector 下载 |
| `Modrinth.cs` | 搜索、版本查询、下载安装到 mods/resourcepacks/shaderpacks |
| `Theme.cs` | 色板字体、圆角卡片、按钮、胶囊、深色下拉框、自绘滚动列表、图标 |
| `Ui.cs` | WinForms 窗口（顶部横栏 + 启动/下载/账号/版本四页 + 控制台），把上面几个类当服务调 |

界面只是壳，装版本、装 Java、下载资源、登录、启动五件事一行代码都没在界面里重写，改逻辑只改一处。

## 高 DPI 与「更多」页（本轮）

**缩放只留一套**：窗体 `AutoScaleMode = None`，所有尺寸/坐标统一走 `S(v) = 设计值 × DeviceDpi/96`（`Theme.ForceScale` 可强制指定，自测用）。之前 WinForms 自动缩放和手排坐标两套叠加，才会出现按钮被二次放大、文字压在一起、卡片被切一半。

- 启动页左右两卡改成自上而下按固定间距排，不再用卡片高度反推；主卡 `Padding=0`，去掉会打架的 `Anchor`。
- 下载页搜索条（两行）、版本卡、Modrinth 结果卡、账号页三张卡全部走 `S()`。
- 自测：`MiniLauncher.exe --shot 输出.png 页码`，页序 0 启动 / 1 下载 / 2 账号 / 3 版本 / 4 更多；先设 `ML_SHOT_SCALE=1.25` 即按 125% 出图（1000×660 → 1250×825）。

**更多页（对齐 PCL2 那一栏）**

| 卡片 | 内容 |
| --- | --- |
| 关于 | 版本号、.NET 版本、「检查更新」（读 GitHub Releases 最新 tag 比对）、「GitHub」、仓库地址（存 `%APPDATA%\MiniLauncher\repo.txt`） |
| 反馈问题 | 文本框 + 「复制环境信息」（版本/系统/运行时/游戏目录/版本数/内存/Java/账号）+ 「打开 GitHub 提 Issue」，自动带上 `labels=bug` 和环境信息 |
| 新功能投票 | 四个候选单选，去投票前弹和 PCL 一样的「是否要打开新功能投票网页？…请使用 VPN」确认框，跳到 `issues?q=is:issue+label:vote` |
| 帮助 | 三条常见故障（缺运行时 / 缺资源文件 / 正版登录 Azure 需开「允许公共客户端流」）+ 打开 README / 游戏目录 |

页面用自绘 `ScrollPanel` 滚动（滚轮 + 右侧细指示条），不弹系统白色滚动条。



- 窗口改为 `AutoScaleMode.Dpi`，所有文字高度用 `Theme.LineH()` 实测行高，125% 缩放下不再重叠、不再被切一半。
- 启动页「正版」= PCL 那种一键登录：弹 PCL 风格验证码窗（大字体验证码 + 自动复制 + 重新打开网页），首次需要填一次 Azure 应用客户端 ID；「离线」只改玩家名。
- 版本卡片高 96、胶囊按实际宽度顺排；账号页三张卡紧凑排布，不再出系统滚动条。
