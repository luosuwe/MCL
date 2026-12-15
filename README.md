# MCL — 独立 Minecraft 官方原版下载与启动器

MCL 是一个面向 Windows 10/11 x64 的单文件 Minecraft 启动器：界面与使用方式参考 PCL，但只使用 **Mojang 官方版本清单、官方客户端、官方资源与官方 Java 运行时**。`MCL.exe` 为自包含单文件，不需要预先安装 .NET 或 Java。

![启动页](docs/screenshots/launch.png)

## 功能

- **官方版本目录**：读取 `version_manifest_v2.json`，列出正式版、快照、旧 Beta 与旧 Alpha；支持搜索和分类筛选。
- **完整安装官方游戏文件**：客户端 JAR、全部 Windows 库、旧版本 Natives 提取、资源索引与全部资源对象、日志配置，逐文件校验 SHA-1。
- **自动安装官方 Java 运行时**：根据版本清单里的 `javaVersion.component` 从 Mojang 官方 Java 目录下载对应运行时（如 `jre-legacy`、`java-runtime-delta`、`java-runtime-epsilon`），无需系统预装 Java。
- **自定义游戏目录**：安装和启动目录可在「设置」中自由修改，布局为标准 `.minecraft`（`versions` / `libraries` / `assets`），可与 PCL、官方启动器共用。下载页也提供「更改游戏目录」入口。
- **安装时选择语言**：下载页的「安装语言」默认 **简体中文（中国大陆）**；安装完成时自动写入 `options.txt` 的 `lang:` 项。旧版本（1.10.2 及之前）会自动改用 `zh_CN` 这类旧式语言代码，1.11+ 使用 `zh_cn`。
- **启动游戏**：离线登录（玩家名称 → 离线 UUID）或微软正版登录、自定义内存、旧版虚拟资源与 Natives、版本匹配的 JVM 参数、日志配置参数。
- **微软正版登录与联机**：使用微软设备代码流登录，依次完成 Microsoft / Xbox Live / XSTS / Minecraft Services 认证，读取正版档案名称与 UUID；启动时使用正版访问令牌，可进入正版 online-mode 服务器与 Realms。登录状态使用当前 Windows 用户的 DPAPI 加密保存，令牌到期会自动刷新。
- **邮箱登录（第三方外置认证）**：与 PCL 同类的外置登录方式。填写认证服务器（Yggdrasil API 地址）、邮箱/用户名和密码，启动时自动下载并加载 authlib-injector，可进入使用同一认证服务器的联机服务器。它属于第三方认证，不是微软正版登录，进不了官方正版服务器与 Realms；密码只用于本次登录，不会保存。
- **模组库（全部 Modrinth 模组）**：展示 Modrinth 全部模组并进行关键词搜索；安装时自动识别模组支持的 **Fabric / Quilt / NeoForge / Forge** 加载器，自动安装对应加载器并向模组目录下载模组和必需依赖。支持「导入本地模组」（读取 jar 内的加载器信息，需要时自动准备对应加载器）。操作按钮直接表示状态：未安装为「安装」，安装后为「卸载」。页面显示当前模组目录并可更改，默认 `<游戏目录>/mods`。
- **交互与动画**：页面切换改为轻量的新页面短距离缓出滑入（不生成整页快照、不重新排版）；侧边栏悬停只放大蓝色/暗色按钮底并缓动出现，文字保持原大小、不闪白；圆角按钮悬停/按下颜色缓动、进度条平滑过渡；模组卡片只做短距离滑入（不缩放文字）。
- **键盘与输入法兼容**：Minecraft 26.3/26.4 在 Windows 的 OpenGL 渲染后端下存在原版键盘输入 bug（MC-311297）：没有打开文本框时，WASD 也会被中文输入法捕获并出现候选框。MCL 会自动给 26.3+ 版本添加 `--graphicsBackend vulkan` 规避该问题；游戏窗口出现后会自动切换到游戏并最小化启动器，避免按键继续落在启动器输入框里。
- **版本管理**：查看已安装的官方版本、启动、打开版本目录、安全删除版本目录（不会删除存档、资源和本地库）。
- **设置**：游戏目录、下载线程数（4–64）、官方 Java / 自定义 Java、数据目录。
- **日志**：下载、校验、Java 准备与启动过程全部记录到日志页和日志文件。

## 快速开始

1. 双击运行 `dist\MCL.exe`。
2. 在「设置」① 选择游戏目录（也可以点「下载游戏」页右上角的「更改游戏目录」），然后点右上角「保存设置」。
3. 进入「下载游戏」，选择一个版本（默认选中最新正式版）。
4. 在底部选择「安装语言」（默认简体中文），点击「下载并安装」。
5. 安装完成后会自动回到「启动游戏」页，点击「启动游戏」即可。
6. 要进入正版服务器或 Realms：在左下角账号卡片点「登录账号」（已登录时为「账号管理」），选择「登录微软正版账号」，在浏览器打开的 `https://www.microsoft.com/link` 页面输入窗口中的 8 位代码并登录购买过 Minecraft: Java Edition 的微软账号；登录完成后玩家名称会自动切换为正版档案名称。
7. 要用邮箱登录第三方认证服务器：点击「邮箱登录（外置）」，填写认证服务器地址（如 LittleSkin 的 `https://littleskin.cn/api/yggdrasil`）、邮箱/用户名和密码。该方式可进入使用同一认证服务器的服务器，属于 PCL 同类外置登录，不是 Mojang 正版登录。
8. 要安装模组：在启动页选择一个已安装版本（官方原版或任意加载器实例），进入「模组库」，搜索或直接浏览全部模组，点击「安装」；下滑到接近底部会自动加载下一页，双击模组可以打开详情窗口。若目标是官方原版，MCL 会自动选择并安装模组支持的 Fabric / Quilt / NeoForge / Forge 加载器，再下载模组及必需依赖；也可以点「导入本地模组」选择电脑里的 jar 文件。

> 玩家名称是离线登录名称：1–16 个字符，不能包含空格。MCL 会使用 `OfflinePlayer:<name>` 生成与原版一致的离线 UUID。

### 关于 Windows SmartScreen 提示

发行包中的 EXE 没有购买商业代码签名证书。从聊天、压缩包或网络拿到的新程序第一次运行时，Windows 11 可能弹出「Windows 已保护你的电脑 / Microsoft Defender SmartScreen 阻止了无法识别的应用启动」。这是 **SmartScreen 的发布者信誉拦截，不是病毒或木马检测结果**。

- 双击 `MCL.exe` 后如果出现该窗口：点击窗口左侧的 **「更多信息」**，再点击出现的 **「仍要运行」**（截图中只有「不运行」时，先点文字「更多信息」）。
- 本机 Microsoft Defender 已完成对最终 `MCL.exe` 的自定义扫描，未发现任何威胁。
- 微软文档说明自签名证书与无签名的 SmartScreen 行为相同；自 2024 年起 OV/EV 证书也不再提供即时免提示，信誉按文件哈希随下载/运行量积累（[Microsoft 文档](https://learn.microsoft.com/zh-cn/windows/apps/package-and-deploy/smartscreen-reputation)）。因此新编译的未签名 EXE 第一次运行出现该提示是正常的；本项目没有伪造签名或绕过 Defender。

### 游戏目录

- 默认目录：`MCL.exe` 所在目录下的 `.minecraft`（可写时）；不可写时使用 `%APPDATA%\MCL\minecraft`。
- 修改方式：「设置 → 游戏目录」输入或「浏览…」选择文件夹，点击「保存设置」后立即重新扫描该目录中的已安装版本。
- 若目标目录已有 `.minecraft` 数据（例如 PCL 的版本），把目录指向它即可识别其中没有 `inheritsFrom` 的官方原版版本；缺失的官方文件会在启动前自动补齐。

### 语言

语言选择保存在配置和 `options.txt` 中，因此下次启动仍然生效；游戏内也可以在「选项 → 语言」中再次修改。

- 安装时：会按你选择的语言重写（或创建）`<游戏目录>/options.txt` 中的 `lang:`。
- 直接启动已有安装且没有 `options.txt` 时：使用设置里保存的语言（默认 `zh_cn`）创建 `options.txt`。
- 已有 `options.txt` 时：普通启动不会覆盖你在游戏里改过的语言。

### 正版登录、离线登录与联机

- **离线登录**：只填写 1–16 位玩家名称，启动器用 `OfflinePlayer:<name>` 生成离线 UUID，访问令牌为 `0`。可以玩单人游戏、局域网联机，以及进入 `online-mode=false` 的离线服务器；**无法进入正版验证服务器与 Realms**。
- **微软正版登录**：在左下角账号卡片点「登录账号」/「账号管理」→「登录微软正版账号」，在自动打开的 `https://www.microsoft.com/link` 页面输入窗口中显示的 8 位代码并登录购买过 Minecraft: Java Edition 的微软账号。登录成功后可进入正版 online-mode 服务器与 Realms，玩家名称和 UUID 使用正版档案，无需手动填写。
- **邮箱登录（外置认证）**：在左下角账号卡片点「登录账号」/「账号管理」→「邮箱登录（外置认证）」，填写认证服务器的 Yggdrasil API 根地址以及该服务器上的邮箱/用户名、密码。启动器会验证账号、读取角色名称和 UUID，并在启动时通过 `-javaagent:authlib-injector.jar=认证服务器地址` 加载外置认证；登录令牌保存在 `%APPDATA%\MCL\account-external.dat`（DPAPI 加密），密码不保存。认证服务器地址由服务器提供，例如 LittleSkin 使用 `https://littleskin.cn/api/yggdrasil`。这一方式可以进入使用同一认证服务器的服务器，但不是 Mojang 正版登录，进不了官方正版服务器与 Realms。
- **版本范围**：下载页面仍然只列出和安装 Mojang 官方原版（vanilla）版本；MCL 通过模组库安装 Fabric / Quilt / NeoForge / Forge 后，会将这些加载器实例加入已安装版本列表。其它来源的第三方版本不会显示。正版登录只影响账号会话。
- **账号保存**：微软账号登录状态保存在 `%APPDATA%\MCL\account.dat`（DPAPI 加密）；退出登录会删除该文件。游戏启动日志会隐藏访问令牌。
- **OAuth 客户端 ID**：默认使用开源 Prism Launcher 项目公开的 Microsoft OAuth 公共客户端 ID（`c36a9fb6-4f2a-41ff-90bd-ae7cc92031eb`）进行消费者设备代码流登录。该 ID 为公开客户端标识，不包含客户端密钥；MCL 不包含 Prism Launcher 的代码，也不代表 Prism Launcher 项目。

### Minecraft 26.3+ 键盘输入 / 中文输入法

- **原因**：Minecraft 26.3 起改用 SDL 输入层，在 Windows OpenGL 后端下，游戏窗口没有文本框时会话输入法仍会接收 WASD 等按键，表现为屏幕上弹出输入法候选框、无法正常移动（Mojang 原版 bug MC-311297）；这不是启动器改坏了键盘。Vulkan 后端不受该 bug 影响。
- **MCL 的处理**：启动 26.3、26.4 等 26.x（次版本号 ≥ 3）版本时，MCL 会自动传入 `--graphicsBackend vulkan`，让游戏优先使用 Vulkan 渲染；游戏窗口出现后，启动器会自动最小化并把焦点交给游戏窗口。
- **如果仍出现候选框**：说明显卡不支持 Vulkan、游戏回落到了 OpenGL。可以在启动游戏前把 Windows 输入法切到英文（或微软拼音的英文模式），或在游戏窗口出现后按 `Win+空格` 切到英文输入法。

### 模组库与加载器

- 模组来源是 [Modrinth](https://modrinth.com/) 公共 API。模组库展示的是 Modrinth 的全部模组：空搜索词按下载量列出全部热门模组，输入关键词后按相关度在整个模组库中搜索，不用当前版本/加载器过滤列表。安装时会查找该模组支持且匹配当前 Minecraft 版本的加载器（Fabric / Quilt / NeoForge / Forge）；当前加载器兼容则沿用，否则自动安装对应加载器并切换目标。列表中确实没有当前版本文件的模组仍会在安装阶段给出明确提示。
- 如果模组没有声明当前 Minecraft 版本的文件，会退而安装该模组最新发布的匹配加载器文件，并在安装时放宽其元数据里的 Minecraft 版本依赖（Fabric/Quilt 的 JSON 依赖、Forge/NeoForge 的 `mods.toml`/`neoforge.mods.toml`），使加载器允许尝试加载。安装结果会标注这是跨版本强制安装；模组代码本身若依赖了已变化或不存在的 API，仍可能启动失败。
- 模组卡片只从右侧短距离滑入（不再缩放卡片文字），悬停时卡片边框/背景缓慢过渡；接近列表底部自动加载下一页，不再需要「加载更多」按钮。双击卡片打开模组详情窗口（完整介绍、加载器与支持版本、下载/关注数、打开 Modrinth 页面，也可在详情中安装/卸载）。
- 不在列表里显示「已安装」标签：操作按钮直接表示状态，未安装为「安装」，安装后变为「卸载」，详情窗口同样提供「卸载模组」。卸载时显示进度条和当前文件，实际删除模组文件并更新安装记录；必需依赖如需清理可在列表中单独卸载。
- 「导入本地模组」支持多选 `.jar`，读取 jar 内的 `fabric.mod.json`、`quilt.mod.json`、`META-INF/neoforge.mods.toml` 或 `META-INF/mods.toml` 判断加载器；当前目标不匹配时会自动准备对应加载器。匹配到 Modrinth 的文件会建立安装记录，之后可在列表中对相应项目使用「卸载」。
- 图标统一使用 Modrinth 的 PNG 地址 `/data/{projectId}/icon.png`（避免 GDI+ 无法解码 WebP 导致图标一直不显示），并在内存和 `<游戏目录>/.mcl/cache/modrinth-icons` 中缓存。
- 加载器安装方式：Fabric 使用 [Fabric Meta](https://meta.fabricmc.net/) 的启动配置；Quilt 使用 [Quilt Meta](https://meta.quiltmc.org/)（需要该加载器已支持所选 Minecraft 版本）；Forge 和 NeoForge 使用官方安装器（`--installClient`），安装后把生成的版本配置与官方原版配置合并成可独立启动的版本。Forge 的官方安装源是 maven.minecraftforge.net；NeoForge 默认从 neoforged.forgecdn.net 镜像下载安装器并预取安装库，另保留官方 maven 作为回退。
- 自动依赖解析：下载模组时按其 Modrinth 版本的 `required` 依赖递归下载必需前置；已有且 SHA-512/SHA-1 一致的文件直接跳过。
- 安装时底部显示进度条：分析模组加载器、安装加载器或解析依赖阶段为滚动进度和阶段文字，下载阶段显示当前文件、完成文件数和字节进度；已安装的模组记录在模组目录的 `.mcl-installed.json`，重启启动器后对应按钮仍为「卸载」，文件被删除时会自动取消标记。
- 模组库顶部显示当前模组目录，并可点「更改目录」重新选择。默认目录是 `<游戏目录>/mods`；使用 Fabric 启动时会通过 `-Dfabric.modsFolder=<模组目录>` 让游戏加载这个目录。
- 支持自动安装和启动 **Fabric、Quilt、NeoForge、Forge**。整合包/`.mrpack` 暂未提供一键安装。模组放在当前模组目录中，Forge/NeoForge 游戏默认读取 `<游戏目录>/mods`；切换不同 Minecraft 版本时需要注意模组兼容性。
- 旧版创建的 Fabric 实例如果库列表不完整（例如缺少 LWJGL natives 导致 `Failed to locate library: lwjgl.dll`），启动时会自动按新的合并方式重建版本 JSON 并补回原版平台库。

### 数据位置

| 内容 | 路径 |
| --- | --- |
| 配置、日志 | `%APPDATA%\MCL`（不可写时回退到 `MCL.exe` 同级的 `data`） |
| 缓存、官方 Java 运行时 | `%LOCALAPPDATA%\MCL`（不可写时回退到 `data\local`） |
| 游戏文件（默认） | `MCL.exe` 同级 `.minecraft`（不可写时为 `%APPDATA%\MCL\minecraft`） |
| 模组库 | `<模组目录>`（默认 `<游戏目录>/mods`；模组、下载临时文件、`.mcl-installed.json` 已安装记录）；`<游戏目录>/.mcl/cache/modrinth-icons`（图标缓存） |

## 官方下载源

MCL 不内置、不镜像任何游戏文件；所有内容都在安装/启动时从 Mojang 官方地址获取：

- 版本清单：`https://piston-meta.mojang.com/mc/game/version_manifest_v2.json`
- 版本 JSON / 资源索引 / 日志配置：清单中给出的 `piston-meta.mojang.com` 或 `piston-data.mojang.com` 地址
- 客户端与库：`piston-data.mojang.com`、`libraries.minecraft.net`
- 资源对象：`https://resources.download.minecraft.net/<hash前2位>/<hash>`
- Java 运行时目录：`https://launchermeta.mojang.com/v1/products/java-runtime/2ec0cc96c44e5a76b9c8b7c39df7210883d12871/all.json`

下载器会校验每个文件的 SHA-1 与大小；失败的请求最多重试 4 次，并带响应头 45 秒、单次读取 35 秒的防卡死超时。

## 当前范围

- 下载和版本列表只包含 **Mojang 官方原版（vanilla）**；MCL 安装的 Fabric / Quilt / NeoForge / Forge 实例会加入已安装列表，其它带 `inheritsFrom` 的第三方版本不会显示。
- 图形界面支持微软正版登录、PCL 同类外置邮箱登录与离线登录；命令行版本目前仍使用离线账号。
- 构建与发布目标为 Windows x64；其他平台未提供可执行文件。

## 命令行版本（可选，供验证与自动化）

源码包含 `Mcl.Cli`，共享同一套下载、Java 与启动核心：

```powershell
dotnet run --project src/Mcl.Cli -- manifest
dotnet run --project src/Mcl.Cli -- install 1.21.5 --game-dir "D:\Games\.minecraft" --lang zh_cn
dotnet run --project src/Mcl.Cli -- installed --game-dir "D:\Games\.minecraft"
dotnet run --project src/Mcl.Cli -- launch 1.21.5 --game-dir "D:\Games\.minecraft" --username Steve --memory 4096
```

`install` 支持 `--no-java`；`launch` 支持 `--java <可执行文件>`、`--verify`。

## 从源码构建

需要 .NET 8 SDK（Windows）：

```powershell
.\scripts\build.ps1
```

或手动执行：

```powershell
dotnet publish src\Mcl.App\Mcl.App.csproj -c Release -r win-x64 --self-contained true `
  -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true `
  -p:EnableCompressionInSingleFile=true -p:DebugType=None -p:DebugSymbols=false -o dist
```

输出是单个 `dist\MCL.exe`（约 64 MB）。`scripts\screenshot.ps1` 与 `scripts\ui-click.ps1` 是本地验证用的截图/UI 自动化辅助脚本，不参与程序运行。

如果已有受信任的代码签名证书，可以在构建时直接签名（不带证书时不会签名）：

```powershell
.\scripts\build.ps1 -PfxPath "C:\keys\codesign.pfx" -PfxPassword "PFX密码"
# 或使用当前用户证书存储中的证书：
.\scripts\build.ps1 -CertThumbprint "证书指纹"
```

签名是解决“未知发布者”提示的程序侧正途；但这台机器上没有可用的受信任代码签名证书，因此当前发布的 EXE 仍未签名。

签名状态与后续步骤见 [SIGNING.md](SIGNING.md)。

## 目录结构

```
src/Mcl.Core/    版本清单、下载器、资源/本地库、Java 运行时、语言、启动参数
src/Mcl.App/     WinForms 界面（启动、下载、版本、设置、日志）
src/Mcl.Cli/     命令行工具
assets/          应用图标
scripts/         构建与验证脚本
dist/            发布目录（MCL.exe）
```

## 验证记录

- Minecraft **1.7.10**：完整安装（710 个去重文件 / 133.1 MB）、Mojang 官方 `jre-legacy` Java 8 下载、离线参数启动；命令行与 WinForms 界面都成功进入游戏标题界面（窗口标题 `Minecraft 1.7.10`）。
- 语言：对 1.7.10 安装 `zh_cn` 后，依据资源索引正确写入 `options.txt` 的 `lang:zh_CN`。
- Minecraft **26.4**（验证时的最新正式版，2026-12-08 发布）：完整安装 5482 个任务 / 589.2 MB 游戏文件（客户端 42.6 MB、全部资源对象与本地库），自动下载 `java-runtime-epsilon` / Java 25（411 个文件 / 101.2 MB）；`options.txt` 写入 `lang:zh_cn`。使用 Java 25 离线参数启动成功，Vulkan 后端初始化、窗口标题 `Minecraft 26.4`、正常进入主菜单后退出码 0。（离线模式下 Realms 登录报错属于预期，不影响单人游戏或局域网。）
- 下载器：删除一个已校验的资源对象后重新安装，能够只补下缺失文件并通过 SHA-1 校验。
- 自定义游戏目录：经界面设置为包含中文和空格的路径（`我的世界 测试目录`）并保存，配置写入、已安装版本重新扫描均正常。
- 干净首次启动：无配置文件、无游戏目录、无 Java 运行时的情况下启动最终单文件 EXE，自动生成默认配置（默认活动目录为 EXE 同级 `.minecraft`，默认语言 `zh_cn`），界面正常显示「尚未安装」引导。
- 安全扫描：2026-12-15 使用 Windows Defender 对最终 `dist\MCL.exe` 执行自定义扫描，扫描完成且没有新增任何威胁检测。
- 键盘输入修复：为 26.3+ 版本自动添加 `--graphicsBackend vulkan`；参数测试确认 1.7.10、26.2 不添加，26.3、26.3-snapshot-9、26.4、26.4.1-rc-1 添加。启动后会尝试把游戏窗口切到前台并最小化启动器。
- 微软登录基础设施：设备代码请求、账号 DPAPI 加密保存/读取、在线启动参数（`msa`、XUID、clientId、访问令牌）以及启动日志令牌脱敏均已通过本地测试；实际微软账号的浏览器授权需要真实账号完成。
- 外置邮箱登录：使用本地模拟 Yggdrasil 服务器验证了 `/api/yggdrasil` 自动补全、登录、校验、错误密码提示、账号 DPAPI 保存；authlib-injector 已从官方发布源下载并通过 SHA-256 校验，启动参数中已确认包含 `-javaagent:<jar>=<认证服务器>`。真实账号登录需要用户自己的认证服务器账号。
- 模组库：Modrinth 全库约 80,761 个模组、搜索结果不再按版本/加载器过滤；Forge 26.4-67.0.5 和 NeoForge 26.4.0.34-beta 的安装器、合并配置与启动参数构建测试通过（Forge 152 个库、NeoForge 141 个库），NeoForge 安装器库预下载测试通过；Fabric 0.20.1 + Minecraft 26.4 合并与旧版本自动修复测试通过；已安装记录持久化、真卸载文件与记录、全部加载器本地识别逻辑和安装结构已实现；界面已通过启动、全库热门列表、图标显示、模组目录显示、安装/卸载按钮和页面滑入检查。

---

MCL 与 Mojang / Microsoft 没有关联，也不分发任何 Minecraft 游戏文件。

## 许可证

本项目使用 MIT License，详见 [LICENSE](LICENSE)。
