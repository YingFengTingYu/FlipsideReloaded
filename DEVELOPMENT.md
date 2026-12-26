# 源码构建与测试

## 应用信息和存档

除 OpenHarmony 外，各入口由 WindEngine.Build 根据 [共享配置](platforms/Directory.Build.props) 生成图标、本地化标题和 `AppInfo`。制作名单显示 `AppInfo.DisplayVersion`，对应 `ApplicationDisplayVersion`。`ApplicationVersion` 是独立的整数构建号。OpenHarmony 暂时只共用图标，应用信息由 DevEco 工程维护。

Windows 和 Windows Legacy 共用 `%LOCALAPPDATA%\org.windengine.flipside`。Linux 默认使用 `~/.local/share/org.windengine.flipside`，遵循 `XDG_DATA_HOME`。macOS 使用 `~/Library/Application Support/org.windengine.flipside`。这些目录下的 `userdata/flipside.bin` 保存游戏进度。旧目录不会自动迁移。

## Windows 客户端

安装 .NET 10 SDK 或兼容的较新 SDK。项目通过 `Directory.Build.props` 中的 `*-*` 从 NuGet.org 还原最新的 WindEngine 包，包含预览版。[CI 引擎依赖](scripts/ci/windengine.md)

在仓库根目录运行。

```powershell
./run.ps1
./run.ps1 --backend=Vulkan
```

默认使用 `--backend=Auto`，由 WindEngine 按设备能力和已有偏好尝试图形后端。Windows 10 及以上没有偏好时优先尝试 Direct3D12。可指定 Direct3D11、Direct3D12、Vulkan 或 OpenGL，指定后只尝试该后端。

Windows NativeAOT 打包需要 Visual Studio C++ 工具链和 PowerShell 7.2 或更新版本。下面的命令生成 `outputs/Windows-x64`。其他平台的发布入口见 [`scripts/publish.ps1`](scripts/publish.ps1)。

```powershell
./scripts/package-windows.ps1 -Component Client -ClientProject platforms/Flipside.Windows/Flipside.Windows.csproj -OutputDirectory outputs
```

## Windows.Legacy 客户端

在 64 位 Windows 上准备 .NET 10 SDK、PowerShell 7、.NET Framework 3.5 及其引用程序集。首次运行时脚本会下载尚未打包的旧版宿主源码。

```powershell
./run.ps1 -Legacy
```

可传入 `--data-root <路径>` 指定独立存档目录，或传入 `--frames <正整数>` 限制运行帧数。默认 `--backend=Auto` 依次尝试 Direct3D10、Direct3D9、OpenGL，32 位进程还会尝试 Direct3D8。可用 `./run.ps1 -Legacy --backend=Direct3D9` 指定原来的后端。运行时需要音频输出。支持键鼠、IMM32 文本输入、XInput 手柄和 Windows 多点触摸。输入法候选窗和实体设备的行为需在相应硬件上检查。

开发构建从 `wind-assets` 加载资源。发布时用以下命令生成 AnyCPU 版本，可加 `-p:PlatformTarget=x86` 或 `-p:PlatformTarget=x64` 固定位数。

```powershell
./scripts/ci/bootstrap-windengine.ps1
dotnet publish platforms/Flipside.Windows.Legacy -c Release -o artifacts/Flipside.Legacy
```

在已启用 .NET Framework 3.5 的 Windows 上复制整个发布目录并运行 `Flipside.exe`。保留 `Flipside.exe.config`、DLL、`Game.content` 和许可证。图标与现代 Windows 版共用 `platforms/app-icon` 下的图层，由 WindPack 生成并嵌入 EXE，WinForms 自动加载。

入口和 WinForms 宿主直接面向 net35。现代构建使用原版 WindPack 和游戏项目。NuGet 的 `ILBackport.Build 0.1.0-preview.22` 在单独的构建目录转换 Core、Direct3D9、Game、Network、Client 及其依赖。CLR 2 版本保留原生指针和 D3D9 调用。游戏入口直接创建 `FlipsideApp`。

运行 `pwsh ./tests/Test-WindowsLegacy.ps1` 分别发布 x86 和 x64，核对转换报告、程序集、图标和资源，再从独立存档目录启动仅带 `Game.content` 的各自版本并检查 CLR。此测试只跑启动帧。手动检查比赛时，点 **Play → 1 Player → 1**，按 Esc 暂停，修改平滑显示后重启检查存档。

## Windows Phone 7.1 客户端

在 Windows 上准备 .NET 10 SDK。打包脚本会自动下载 WP7 宿主源码。安装 PowerShell 7，将 Windows Phone 7.1 SDK 和手机端 XNA 4 的引用程序集放在同一个目录，所需文件见引擎的 `src/platforms/WindEngine.Platforms.WP7/Phone.props`。

在 Flipside 根目录运行以下命令。若引擎位于其他目录，可在脚本后加 `-WindEngine <引擎根目录>`。

```powershell
$env:WP71ReferenceAssemblies = 'C:\sdk\wp71\refs'
pwsh ./platforms/Flipside.WP7/Build-Xap.ps1
```

脚本在独立的中间目录构建原版 .NET 10 客户端，使用 NuGet 的 `ILBackport.Build 0.1.0-preview.22` 分别转换 Game、Network 和 Client。手机入口直接创建 `FlipsideApp`。脚本检查转换报告、SDK 引用和资源包哈希，把原版资源目录和对应的 bundle 打进 `artifacts/wp7/Flipside-Full.xap`。

可用 WPR 0.2.21 在隔离的离线环境中安装 XAP，点 **Play**，从主菜单进入设置并返回。WPR 会改写程序集以适配 Windows。此检查只覆盖本地启动和菜单交互，尚未验证联机、微软官方模拟器或真机。

## iPhone 高刷新率

现代 iOS 包在 `Info.plist` 中启用 `CADisableMinimumFrameDurationOnPhone`，允许 WindEngine 在支持 ProMotion 的 iPhone 上请求高刷新率。打包脚本检查 IPA 内的布尔值。真机验收时关闭低电量模式和限制帧速率，分别检查跟随屏幕、60 和 120 FPS 的回调频率。系统仍可动态调整实际刷新率。

## iOS Legacy 客户端

在 Apple 芯片 Mac 上使用 Xcode 27.2、同一目录下的 arm64 .NET 10 SDK 和 11.0.100 SDK、Python 3.9+ 及 PowerShell 7.2+。目标是 `net11.0-ioslegacy`，部署下限为 iOS 7.0。旧版模拟器不受支持。保留现有 iOS 项目用于现代系统。

在 Flipside 根目录执行以下命令。安装脚本校验 [9.3.7 Preview 1](https://github.com/YingFengTingYu/NativeAOT_Apple/releases/tag/ioslegacy-9.3.7-preview.1) 的 SHA-256，再创建独立 CLI。CI 使用已在 iPhoneOS 9.3 上编译的原生对象和受限的系统导入表。修改原生源码或扩展系统接口时，按 SDK 文档用自己的 iPhoneOS9.3.sdk 安装完整工具链。项目和 CI 均从 NuGet.org 还原固定版本。

```sh
kit="$PWD/artifacts/ioslegacy"
bash scripts/ci/setup-ioslegacy.sh "$kit/cli"
source "$kit/cli/activate.sh"
```

上面的安装只需执行一次，输出目录应使用新路径。后续构建可在新终端运行以下命令。

```sh
kit="$PWD/artifacts/ioslegacy"
source "$kit/cli/activate.sh"
app=platforms/Flipside.iOS.Legacy
dotnet build "$app"
dotnet publish "$app"
dotnet publish "$app" -c Release -r ioslegacy-arm
dotnet publish "$app" -c Release -r ioslegacy-arm64
```

在分支推送、拉取请求和非标签的手动构建中，iOS Legacy 任务对三个 RID 分别运行 `bash scripts/ci/package-ioslegacy.sh <rid> dist`，检查 IPA 的架构、部署版本、签名、资源和 NativeAOT 代码，上传 `package-ioslegacy-arm`、`package-ioslegacy-arm64` 和 `package-ioslegacy-universal`。推送 `v*` 标签时，iOS Legacy 只构建并发布 `Flipside-ioslegacy-universal-unsigned.ipa`，内含 ARMv7 和 ARM64。

也可用 `pwsh -File scripts/publish.ps1 iOS.Legacy -RuntimeIdentifier ioslegacy-arm` 在 `artifacts/player/iOS.Legacy/ioslegacy-arm` 下出包。普通构建默认选择 ARM64 真机，发布默认生成 ARMv7 和 ARM64 通用 IPA。安装前需要自行签名。使用工作负载 9.3.7 时，APP 保留在构建目录，发布目录包含 IPA 和 dSYM 副本。`-p:BuildIpa=false` 关闭 IPA 打包，`-p:CopyDSYMToPublishDirectory=false` 关闭符号复制。

旧版入口与现代 iOS 版默认共用应用标识。需要在同一设备上并排安装多个版本时，给各自的发布命令加上不同的 `-p:ApplicationId=...` 和 `-p:ApplicationTitle=...`。在设备上检查标题、Play → 1 Player → 1、触屏摇杆、跳跃、声音和后台恢复，再检查双人分屏。

## visionOS 客户端

在 Apple 芯片 Mac 上安装 Git、PowerShell 7.2+、Python 3.9+、Xcode 27.3（含 visionOS 27.3 SDK）、arm64 .NET 10 SDK 和 11.0.101 SDK。两个 .NET SDK 装在同一个目录，资源工具使用 .NET 10 运行时。用 `xcode-select -p` 检查当前 Xcode。运行游戏还需要 Xcode 的 visionOS 模拟器运行时。

在仓库根目录用 Bash 或 zsh 执行。安装脚本从 [NativeAOT_Apple 27.3.295 Preview 1](https://github.com/YingFengTingYu/NativeAOT_Apple/releases/tag/visionos-27.3.295-preview.1) 下载并校验离线 ZIP，在新目录创建独立 CLI。安装只需执行一次，输出目录必须是新的。

```sh
kit="$PWD/artifacts/visionos"
bash scripts/ci/setup-visionos.sh "$kit/dotnet"
source "$kit/dotnet/activate.sh"
```

在仓库根目录激活上述 CLI。切换终端后重新执行这些命令。

```sh
kit="$PWD/artifacts/visionos"
source "$kit/dotnet/activate.sh"
```

与 Actions 相同的打包入口会生成未签名的模拟器 ZIP 和真机 IPA。CI 从 NuGet.org 还原 WindEngine 预览包。当前平台包需要 visionOS 27.3，旧版 27.2 即使还原成功也无法引用宿主程序集。普通分支构建将两者保存为工作流产物，推送 `v*` 标签时才会将它们与校验清单一起发布。

```sh
bash scripts/ci/package-apple.sh visionossimulator-arm64 artifacts/packages
bash scripts/ci/package-apple.sh visionos-arm64 artifacts/packages
```

先启动一个 Apple Vision Pro 模拟器。在 `xcrun simctl list devices booted` 中找到它的 UDID 并设置 `VISION_SIM`。对 Actions 下载项先解开外层压缩包，再将下面的路径指向内层 ZIP。

```sh
work=$(mktemp -d)
ditto -x -k artifacts/packages/Flipside-visionossimulator-arm64-unsigned.zip "$work"
app="$work/Flipside.visionOS.app"
codesign --force --sign - "$app"
xcrun simctl install "$VISION_SIM" "$app"
xcrun simctl launch --terminate-running-process "$VISION_SIM" "$(plutil -extract CFBundleIdentifier raw "$app/Info.plist")"
```

本地迭代可用 `pwsh -File scripts/publish.ps1 visionOS`，默认生成 `artifacts/player/visionOS/visionossimulator-arm64/Flipside.visionOS.app`。也可以直接运行 `dotnet build platforms/Flipside.visionOS -c Release -r visionossimulator-arm64`。这两个入口默认生成带临时签名的模拟器应用。

真机用 `dotnet publish`。工作负载默认开启签名，需提供与应用标识匹配的 `CodesignKey`、`CodesignProvision` 和 `CodesignEntitlements`。没有签名材料时，可以显式关闭签名。

```sh
pwsh -File scripts/publish.ps1 visionOS -RuntimeIdentifier visionos-arm64 -Property EnableCodeSigning=false
```

此命令在 `artifacts/player/visionOS/visionos-arm64/` 生成 `Flipside.visionOS.ipa` 和 `Flipside.visionOS.app.dSYM`。真机 `.app` 留在构建目录，IPA 内的应用位于 `Payload/Flipside.visionOS.app`。CI 保留 SDK 生成的 IPA，归档名为 `Flipside-visionos-arm64-unsigned.ipa`。未签名 IPA 需要开发签名和描述文件才能安装到头显。

## PS4 客户端

GitHub Actions 在 Windows x64 上构建普通版 PKG。CI 检查 OpenOrbis 静态审计结果、包哈希、Title ID、可执行文件、图标和资源目录，再将 `Flipside-ps4-x64.pkg` 上传到 `package-ps4-x64`。标签发布时，同一文件会加入 Release 和 `SHA256SUMS`。

Windows x64 使用 [NativeAOT_OpenOrbis 11.0.1-preview.4](https://github.com/YingFengTingYu/NativeAOT_OpenOrbis/releases/tag/v11.0.1-preview.4)。准备 PowerShell 7.3 以上、.NET 8 和 10 的引用包、.NET 11.0.101 SDK。项目默认从 NuGet.org 还原 `WindEngine.Platforms.PS4.Homebrew` 和 GNM 驱动。

已安装系统 workload 时，直接在普通 PowerShell 里从 Flipside 根目录运行下方命令。首次安装请按[系统安装说明](https://github.com/YingFengTingYu/NativeAOT_OpenOrbis/tree/v11.0.1-preview.4#readme)在管理员 PowerShell 运行发布包的 `./install-openorbis.ps1 -System`。该版本的 `dotnet workload list` 显示 `openorbis 11.0.1/11.0.100`，实际 SDK 包版本为 `11.0.1-preview.4`。

也可以用独立版。在解压目录中运行 `./install.ps1 -Root $Sdk -WithEmulator`，其中 `$Sdk` 为自行选择的安装目录。每个新终端先运行 `. "$Sdk/activate.ps1"`。

```powershell
./scripts/publish.ps1 PS4 -ArtifactsPath ./artifacts
```

如果新版宿主还没发布到 NuGet.org，可从相邻的 WindEngine 仓库打包，在本次发布中指定本地源和独立版本号。

```powershell
$version = "0.1.0-ps4.local.$(Get-Date -Format yyyyMMddHHmmss)"
$feed = [IO.Path]::GetFullPath("../WindEngine/artifacts/packages", $PWD.Path)
../WindEngine/build/pack-local.ps1 -Platforms PS4 -Version $version -OutputDirectory $feed
./scripts/publish.ps1 PS4 -ArtifactsPath ./artifacts -Property "RestoreAdditionalProjectSources=$feed","WindEngineVersion=$version"
```

也可以直接执行 `dotnet publish platforms/Flipside.PS4.Homebrew -c Release -o artifacts/player/PS4`。目标为社区工作负载的 `net11.0-openorbis`，不用指定 RID。首次编译精灵特效时，GNM 包会自动下载并校验 [Python 和 LLVM 工具](https://github.com/YingFengTingYu/WindEngine/tree/main/src/graphics/WindEngine.Graphics.Gnm#windfx)。原资源保持不变，可传 `FlipsideGnmEffects=false` 关闭自定义特效。

默认输出 `artifacts/player/PS4/Flipside.PS4.Homebrew.pkg`，包含 `eboot.bin`、`wind-assets`、512 × 512 图标和中英文标题。开发用 Title ID 为 `FLIP00001`。按[模拟器验收说明](tests/Flipside.PS4.Replay/README.md)选择系统或独立版运行器，可以验证包、解包并启动普通客户端。日常直接用模拟器玩时，可以发布独立文件。

```powershell
./scripts/publish.ps1 PS4 -ArtifactsPath ./artifacts -Property "OpenOrbisFormat=Eboot"
```

使用 shadPS4 打开 `artifacts/player/PS4/eboot.bin`，保留同目录中的 `wind-assets`。两种格式默认共用输出目录。如需保留两份，请分别指定不同的 `-ArtifactsPath`。

默认沿用共用资源清单的 RGBA8 图集。首次制作压缩图集时可以在 PS4 发布命令里加 `-p:FlipsidePS4TextureFormat=bc7` 或 `-p:FlipsidePS4TextureFormat=bc3`。这些选项对应 `assets/wind.profiles.json` 中的 PS4 配置，共用清单与其他平台保持原样。首次编码 BC7 较慢。已有缓存时只用下方的复用选项，同时指定两项会报错。

已有相同素材、资源 ID 和 GNM 特效的 PS4 构建时，可直接复用自己生成的 `Flipside.Game` 中间目录，避免重新编码 BC7。将 `$assets` 指向**上一次构建**的绝对路径。默认目录为 `wind/platform-ps4`，显式指定格式时使用 `wind/profile-ps4-bc7`、`wind/profile-ps4-bc3` 或 `wind/profile-ps4-rgba8888`。该目录必须含 `flipside.pack.g.cs`、`assets/Flipside.catalog`、`assets/Flipside.catalog.files` 清单和相应的资源包。构建会编译其中的 C# 代码，逐个核对资源包哈希，缺失或损坏时报错。只使用可信目录。源素材或特效变化后应去掉这个参数重新构建。

```powershell
$assets = (Resolve-Path ./artifacts/obj/Flipside.Game/release/wind/profile-ps4-bc7).Path
./scripts/publish.ps1 PS4 -ArtifactsPath ./artifacts/repack -Property "FlipsidePS4PackedAssets=$assets"
```

游戏默认使用 GNM 双缓冲输出 1280 × 720，有声，设置写入 `/data/org.windengine.flipside`。模拟器默认将键盘映射为第一只手柄，用方向键移动，N 确认或跳跃，B 返回，Enter 暂停。[完整按键说明](https://github.com/YingFengTingYu/WindEngine/blob/main/src/platforms/WindEngine.Platforms.PS4.Homebrew/Input.md)。

下列启动参数都可选，放在 `--host` 或 `--join` 前。通过 SDK 运行器时，将游戏参数放到 `-GameArguments` 数组中。

| 启动参数 | 效果 |
| --- | --- |
| `--1080p` | 输出 1920 × 1080，游戏逻辑分辨率不变 |
| `--hid` | 开启键盘和鼠标，运行器也需传 `-Keyboard -Mouse`。键盘按美式布局输入 ASCII |
| `--ime` | 使用手柄操作系统软键盘，和 `--hid` 互斥。模拟器可能记录输入内容，请勿输入敏感信息 |
| `--touchpad` | 将触摸板接触点映射到屏幕，显示触控按钮 |
| `--savedata` | 使用当前用户的 `org_windengine_flipside` SaveData 槽，与 `/data` 存档相互独立，不自动迁移 |
| `--frames N` | 静音运行指定绘制帧数后退出，用于自动验收 |

### 在本机验证 PS4 联机

仅在可信的 Windows 主机上使用自己构建的游戏和 SDK 运行器。WebSocket 握手和客户端帧掩码需要安全随机数。shadPS4 的独立 GUI 启动不会提供该来源，运行器的 `-HostEntropy` 选项会在本机为这次运行提供 Windows 随机源。这个选项只用于模拟器测试，请勿用于线上服务。已验证的是回环地址上的明文 `ws://`，未验证公网或真机，当前不支持 `wss://`，也不会自动降级。

从 Flipside 根目录在一个终端启动中继，第二个终端运行游戏。默认中继只监听 `127.0.0.1`。

```powershell
./run-relay.ps1 --urls http://127.0.0.1:5088
```

```powershell
# 系统版用验收说明中设置的 $runner，独立版激活后设 $runner = "$Sdk/run-shadps4.ps1"
$player = './artifacts/player/PS4/Flipside.PS4.Homebrew.pkg'
$room = @('--host','ws://127.0.0.1:5088/race','Flipside-01','2')
& $runner $player -HostEntropy -GameArguments $room -TimeoutSeconds 1800
```

示例由 PS4 创建房间并选第 2 条赛道。用同一台电脑上的桌面版进入联机大厅，填写相同的中继地址和房间码后加入。PS4 也可传 `@('--join','ws://127.0.0.1:5088/race','Flipside-01')` 以客人身份加入。创建房间可省略赛道编号，默认第 1 条，允许 0 到 15。房间码允许 1 到 24 个英文字母、数字、连字符或下划线。

只传 `-HostEntropy` 并省略 `-GameArguments` 时，从主菜单的 Play → Online 进入大厅。PS4 预填 `Flipside-01`，用 L1 / R1（默认 Q / U）在 01 到 99 之间切换，不需要键盘输入房间码。选择创建或加入后即可比赛。测试脚本会另外检查逐秒状态、重赛、断线返回和模拟器退出码，见[PS4 验收记录](tests/Flipside.PS4.Replay)。两个实体手柄、音响听感和 PS4 真机仍未验证。

## Linux 客户端

在 X11 或 Wayland 桌面上运行 `dotnet run --project platforms/Flipside.Linux`。窗口系统由当前会话决定。可以用 `--backend=OpenGLES`、`--backend=OpenGL` 或 `--backend=Vulkan` 指定图形后端。

## 启动联机中继

中继可以独立运行。在一台双方都能访问的电脑上安装 .NET 10 SDK，然后在项目源码目录用 PowerShell 运行以下命令。打包后的中继也可以通过 `Relay-Windows-x64/Start-Relay.cmd` 启动。

```powershell
./run-relay.ps1 --urls http://0.0.0.0:5088
```

同一 Wi-Fi 下，玩家填写 `ws://192.168.1.20:5088/race` 这样的地址，把示例 IP 换成中继电脑的局域网 IP。在中继电脑上玩可以填 `ws://127.0.0.1:5088/race`。跨网络游玩时，双方都需要能访问该中继。

如需生成可直接双击的 Windows 中继，运行以下命令。输出目录为 `outputs/Relay-Windows-x64`。

```powershell
./scripts/package-windows.ps1 -Component Relay -OutputDirectory outputs
```

## 资源构建

本地与联机比赛共用开场预载。游戏按实际视口收集各分屏的可见精灵、HUD 字形和可用的特效定义，优先级为 High。启用音频时还以 Normal 优先级准备比赛音乐、倒计时和起跑提示。预载共享每帧 3 ms 的软预算，单个资源上传可能超过预算。联机在预载完成后才发送 Ready。首帧绘制后释放临时租约，常用资源由正常的精灵、音乐和声音缓存接管。

准备持续约 200 毫秒后，本地过场、联机大厅和重赛界面显示加载状态。构造赛道只显示文字，资源阶段按去重后的目标资源计进度，未完成目标用 WindEngine 已完成的依赖步骤占比折算。调整视口时新增目标会改变分母。联机就绪后单独显示等待对手的提示。

每次绘制前读取 WindEngine 汇总的内存压力。Normal、High 和 OverBudget 下，软件合成的精灵像素缓存上限分别为 32、16 和 8 MiB，闲置精灵的保留时间分别为 12、3 和 0.75 秒。压力升高时清理整页回读缓存，保留前一帧使用的精灵。压力恢复正常后按需重新填充。

倒计时 `threetwoone` 和起跑提示 `go` 使用优先级 1，普通音效保持默认的 0。声音实例已满时，混音器只允许提示音替换较低优先级、播放后自动释放的实例。

倒计时期间，按赛道实际包含的加速、力场、激光和按钮机关，以 Background 优先级预载对应音效。它们共享每帧预算，不影响联机 Ready。内存超预算时暂停预载，起跑时取消未完成的批次，首次使用时仍可按需加载。关闭声音、换场或结束比赛时释放临时租约。

各平台将资源平台名传给 `Flipside.Game`。共享配置位于 `assets/wind.profiles.json`，未匹配时沿用清单默认值。可用 `-p:WindEngineResourceProfile=<名称>` 显式选择配置。构建后检查游戏项目中间目录 `wind/platform-<平台>/inputs.list` 或 `wind/profile-<名称>/inputs.list` 中的打包参数。使用外部素材目录时请一起复制共享配置。

直接维护 [WindEngine 资源清单](assets/flipside.pack.json)。构建 `Flipside.Game` 时，WindEngine.Build 会生成 `Flipside.catalog`、bundle 和 `FlipsideResources`。可用 `-p:FlipsideContentRoot=<目录>` 指定其他包含同名清单的资源目录。旧版清单和已打包目录需要一起更新。[着色器构建](assets/effects/README.md)

- 图片按用途存入 `images/`，在 `atlases[].images` 中登记相对路径。用去掉扩展名的文件名作为包内唯一 ID，例如 `images/bikes/bike0Wheel.png` 对应 `bike0Wheel`。普通单帧图直接按 ID 取用，整数偏移写在图集条目的 `offsetX`、`offsetY` 中，默认均为 0。
- [sprites.json](assets/sprites.json) 只补充多帧序列、历史名称和小数偏移。每帧写成 `[图片 ID, x, y]`，按数组顺序从第 0 帧开始。偏移为图片左上角相对注册点的位置，直接覆盖图集偏移。重复帧和不同精灵可以共享同一张图。例如 `#180` 和 `#181` 都会用到 `dialogButtonNormal`。
- 音效放在 `audio/sfx/`，音乐放在 `audio/music/`，分别按 `wind.sound` 和 `wind.music` 登记。文件名同样与 ID 对齐。游戏用 `nameof(FlipsideResources.SoundCountdown)` 等生成的成员名直接定位资源。只移动文件时更新清单里的 `source` 即可。

修改后可运行 `dotnet run -c Release --project tests/Flipside.Checks -- atlas` 检查图集、偏移和序列，再用 `audio-priority` 检查音频。

菜单文案在 `assets/locale/en.txt` 和 `zh-Hans.txt` 中成对维护。`menu.json` 用 `labelKey` 指定文字，用 `accessKey` 给图形按钮命名。原图自带英文说明时，`caption` 指定中文替换文字的位置与缩放。英文版保留原图，分数、姓名和字母键沿用原版字图。

主菜单使用青色按钮图 `#258`，设置、语言选择和触屏布局使用白边按钮图 `#180`，普通帧为 0，悬停帧为 10。`width` 指定点击宽度，按钮中段按左右对称的整数像素调整，两端各保留 12 像素的圆角。中文沿用 `menu-type.json` 的亮青字面和深青描边，英文沿用原版字图。字图库缺少的勾号、百分号等单独用描边字体补齐。只有文字超出圆角内侧的可用宽度时才收窄字形，字高保持不变。

过关、挑战失败和本地及联机暂停页使用原版白边按钮。按钮图宽 338 像素，右侧补齐了与左侧对称的一列像素。按钮中心间距为 40 像素。挑战失败和两种暂停对话框的背景纵向放大到 1.16 倍。

单人和双人选关共用按钮图 `#230`，普通、悬停和锁定帧分别为 0、10、20。三个状态的底边均由顶边镜像补齐。按钮图为 80 × 23 像素，定位点对齐整数像素以保持细边清晰。

## 发布

在 Windows x64 上，Linux x64 从 NuGet.org 还原发布 SDK。其他 Linux 目标使用 CI 脚本准备对应的交叉发布工具。Switch 端使用 .NET 11 libnx 工作负载，默认输出带 RomFS 的 `Flipside.Switch.Homebrew.nro`。安装 [预编译 workload](https://github.com/YingFengTingYu/NativeAOT_libnx/releases/tag/v11.0.1-preview.4) 后，系统版直接用 `dotnet`。独立版在 PowerShell 里执行 `. D:/libnx/dotnet/activate.ps1` 激活对应 CLI。[Switch 回放说明](tests/SwitchReplay/README.md)

```powershell
./scripts/ci/build-linux.ps1 -RuntimeIdentifier linux-musl-riscv64 -OutputDirectory dist
./scripts/publish.ps1 Switch
```

Switch 的 OpenGL 和 Deko3D 入口都在启动时选择输出尺寸，逻辑画布保持 550 × 400。默认输出 1280 × 720，在 SD 卡的 `switch/org.windengine.flipside/` 下创建空文件 `1080p.flag` 即可改为 1920 × 1080。支持传参的启动器可用 `--1080p` 或 `--720p` 临时覆盖文件设置，最后一个分辨率参数生效。真机回放包使用各自的数据目录，详见 [双后端分辨率检查](tests/SwitchReplay/README.md#输出分辨率)。

Linux 支持 `linux-x64`、`linux-arm64`、`linux-riscv64`、`linux-loongarch64` 以及对应的 `linux-musl-*`。脚本会为 RISC-V64 和 LoongArch64 准备对应的 .NET 目标包。 [WindEngine 发布 SDK](https://github.com/YingFengTingYu/WindEngine/blob/main/tools/WindEngine.Publish/README.md)

推送 `v` 开头的标签会在各平台构建成功、Android 签名完成后发布 GitHub Release，并附上 `SHA256SUMS`。Windows Legacy 以单个 AnyCPU 包 `Flipside-win-legacy.zip` 支持 x86 和 x64。WP7 和 PS Vita 分别提供 XAP 和 VPK。带连字符的标签发布为预览版。普通提交、拉取请求和手动运行的下载包随构建上传。网页版由 Pages 工作流独立部署。 [构建工作流](.github/workflows/nativeaot.yml)

Android 在 `main` 和 `v*` 标签的构建中使用 `android-signing` 环境。签名作业读取 `ANDROID_SIGNING_KEYSTORE_BASE64` 和 `ANDROID_SIGNING_PASSWORD` 两个 Secret，以及 `ANDROID_SIGNING_CERT_SHA256` 变量。密钥库格式为 PKCS#12，别名为 `flipside`。密码同时用于密钥库和密钥，证书摘要为 64 个十六进制字符。后续版本使用同一签名证书才能覆盖安装。

## 测试

```powershell
dotnet run -c Release --project tests/Flipside.Checks -- replay
dotnet run -c Release --project tests/Flipside.Checks -- course-replays
dotnet run -c Release --project tests/Flipside.Checks -- tracks
dotnet run -c Release --project tests/Flipside.Checks -- numerics
dotnet run -c Release --project tests/Flipside.Checks -- toi
dotnet run -c Release --project tests/Flipside.Checks -- ai
dotnet run -c Release --project tests/Flipside.Checks -- atlas
dotnet run -c Release --project tests/Flipside.Checks -- player
dotnet run -c Release --project tests/Flipside.Checks -- layout
dotnet run -c Release --project tests/Flipside.Checks -- scores
dotnet run -c Release --project tests/Flipside.Checks -- languages
dotnet run -c Release --project tests/Flipside.Checks -- motion
dotnet run -c Release --project tests/Flipside.Checks -- frame-rate
dotnet run -c Release --project tests/Flipside.Checks -- gamepad
dotnet run -c Release --project tests/Flipside.Checks -- opening
dotnet run -c Release --project tests/Flipside.Checks -- pressure
dotnet run -c Release --project tests/Flipside.Checks -- audio-priority
dotnet run -c Release --project tests/Flipside.Gpu.Checks
```

- 车辆轨迹、AI 和机关的同输入测试。 [原版对照](tools/reference/README.md)
- 同一比赛帧的画面对照。 [截图测试](tools/reference_images/README.md)
- 本机双端、延迟和断线测试。 [联机测试](tests/Flipside.Checks/ONLINE.md)
- Windows 真窗口截图和显存用量。 [实机检查](tests/Flipside.Residency.Checks/README.md)
- `languages` 检查语言切换、重启恢复与跟随系统，覆盖菜单按钮、图中文字替换、比赛提示和排名、联机大厅和无障碍名称。
- `scores` 还检查进度、触屏布局和成绩的备份恢复、损坏保护及提示。启动时的通知在进入菜单后依次显示，写入失败时优先提示。
- `frame-rate` 在无窗口环境中点击设置按钮，以模拟时间验证绘制上限、固定逻辑步长、后台更新和重启后恢复偏好。设备上的实际刷新率需要单独测量。
- `gamepad` 用两个模拟手柄验证死区边界、设置保存、设备顺序、起跳、重撞、断开与暂停。`online` 另测客机驾驶第二辆车时仅本机第一只手柄收到起跳反馈。震动强度和触感需用实体手柄确认。
- `opening` 在极小预算下验证取消、调整视口、超预算时继续准备必需资源及首帧释放。联机测试 `online` 另外检查 Ready 的发送时机。
- `pressure` 在无窗口驱动上检查 CPU 缓存收缩和恢复，同时确认只在 CPU 上加载的图集不会计入设备驻留量。
- `audio-priority` 检查按赛道预载、压力暂停和换场释放，再用真实游戏音频和仅允许一个音效实例的立体声混音器检查抢占、保护及 PCM 输出。无需扬声器。

### 比赛性能对照

```powershell
dotnet run -c Release --project tests/Flipside.Checks -- perf
dotnet run -c Release --project tests/Flipside.Checks -- perf 6 13
```

`perf` 默认测第 1、6、9、13、15 条赛道，包含有大量活动机关的第 9 条赛道。也可指定 1 到 15 的任意赛道编号。每条赛道用相同的回放输入和种子分别运行单人和双人分屏，预热 200 个逻辑帧，再统计 1,000 帧。单人保留三辆 AI 车。每帧按 712 像素宽、插值比例 0.5 生成全部玩家视图。

- `Tick` 包括比赛更新和取出声音事件。`Draw` 统计绘制指令的生成，未计入图形驱动和 GPU 时间。
- 两列时间分别给出平均值和第 95 百分位，单位为毫秒。`B/tick` 和 `B/draw` 为当前线程每次操作平均分配的托管字节数。
- 对比版本时，在同一台机器上使用相同的运行时设置，交替运行多次。先核对最后一列 `State` 的比赛校验值，再比较各场景耗时与分配量。真机帧率还需在目标设备上测量。
